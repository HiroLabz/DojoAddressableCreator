using System;
using System.Collections.Generic;
using Dojo.Framework.Events;
using Dojo.Framework.Inventory;
using Dojo.Game.Components;
using Dojo.Game.Events;
using Dojo.Game.InGame.Agents;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using VContainer;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace Dojo.Game.Placement
{
    /// <summary>
    /// PAINT in the inventory (ClickUp 14ze67xgq25): with paint mode on, the item chosen in the
    /// inventory is placed across a patch painted with the area brush - packed by its size, or,
    /// for a wall, around the edge - each copy a normal piece.
    /// </summary>
    /// <remarks>
    /// The brush is <see cref="AreaPainter"/>, started with <see cref="AreaPaintOptions"/>: letting
    /// go of a stroke or a box hands its cells here and the brush stays up, so the next drag paints
    /// the same item again; the right button or Esc ends it. Where the copies go is
    /// <see cref="PaintLayout"/>. Each is put down the way a piece from the drawer is put down
    /// (<see cref="PlacementController.BeginDragFromInventory"/> and its commit), then the world
    /// is told once for the whole fill, as a room is.
    /// <para>
    /// A spot is skipped when anything is in its way - ground already laid for a floor, a piece
    /// already standing, no floor under furniture. Nothing already in the world is moved or removed.
    /// Only the floor being viewed is painted.
    /// </para>
    /// <para>
    /// While dragging, a ghost of the item is drawn at every spot it would fill, straight from its
    /// meshes (<see cref="Graphics.RenderMesh"/>): no objects, no colliders, nothing for navigation
    /// to carve around.
    /// </para>
    /// </remarks>
    public sealed class InventoryPainter : ITickable, IDisposable
    {
        /// <summary>The most pieces one fill places, and the most ghosts drawn.</summary>
        public const int MostPieces = 500;

        // Where the item's template is built, out of sight, before it is switched off.
        static readonly Vector3 FarAway = new Vector3(0f, -10000f, 0f);

        static readonly string[] PaintedCategories =
        {
            ItemCategories.Floors, ItemCategories.Walls, ItemCategories.Tables, ItemCategories.Drawers,
            ItemCategories.Appliances, ItemCategories.Furnitures, ItemCategories.Others,
        };

        /// <summary>One mesh of the item, measured from the item's own root.</summary>
        struct GhostPart
        {
            public Mesh Mesh;
            public int Submesh;
            public Material Material;
            public Matrix4x4 Local;
        }

        readonly PlacementController placement;
        readonly FurniturePlacementService service;
        readonly AreaPainter painter;
        readonly Storeys storeys;
        readonly IEventHub hub;
        readonly IObjectResolver resolver;
        readonly WorldRoot world;

        // The item chosen: its prefab and what it saves as, and one copy of it built and switched
        // off, to measure, to check spots with, and to draw the ghosts from.
        GameObject prefab;
        string itemId;
        string itemResource;
        string itemName;
        FurniturePiece template;
        bool isFloor;
        bool isWall;
        readonly List<GhostPart> ghost = new List<GhostPart>();
        Vector3 ghostScale = Vector3.one;

        // The brush session this started, while it runs.
        AreaPaintOptions options;
        bool session;

        // The spots of the stroke being painted, and what they were worked out from.
        readonly List<Vector3Int> previewCells = new List<Vector3Int>();
        List<PaintLayout.Spot> spots = new List<PaintLayout.Spot>();
        int spotsRevision = -1;
        int spotsTurns = -1;
        int spotsFloor = -1;
        int lastViewed = -1;

        // Whether a cell is in the way, worked out once per cell: a floor lookup scans every slab.
        readonly Dictionary<Vector2Int, bool> blockedCache = new Dictionary<Vector2Int, bool>();

        /// <summary>
        /// The viewed floor's cells that already have ground, worked out once from the floor list.
        /// Asking the service cell by cell went through every tile in the world for each of up to
        /// ten thousand cells, which showed as lag while dragging a big box and as part of the
        /// freeze when it was let go (Jacob by hand, 1 Dec). Null until needed; Forget drops it.
        /// </summary>
        HashSet<Vector2Int> groundCells;

        public InventoryPainter(
            PlacementController placement,
            FurniturePlacementService service,
            AreaPainter painter,
            Storeys storeys,
            IEventHub hub,
            IObjectResolver resolver,
            WorldRoot world)
        {
            this.placement = placement;
            this.service = service;
            this.painter = painter;
            this.storeys = storeys;
            this.hub = hub;
            this.resolver = resolver;
            this.world = world;
        }

        /// <summary>True while PAINT is on: a tile click chooses the item to paint rather than picking it up.</summary>
        public bool PaintMode { get; private set; }

        /// <summary>Raised when paint mode goes on or off, or the item chosen changes.</summary>
        public event Action ModeChanged;

        /// <summary>True while an item is chosen and the brush is up for it.</summary>
        public bool HasSelection => template != null && session;

        /// <summary>The name of the item chosen, or null.</summary>
        public string SelectedName => HasSelection ? itemName : null;

        /// <summary>How many pieces the stroke being painted would place.</summary>
        public int PreviewCount => HasSelection ? spots.Count : 0;

        /// <summary>
        /// Quarter turns the R key has given the item, for the whole fill. A wall only flips: 0 or 2.
        /// </summary>
        public int Turns { get; private set; }

        /// <summary>The brush the painting is done with.</summary>
        public AreaPainter Painter => painter;

        /// <summary>
        /// Whether PAINT is offered at all: there is a world to paint in. (The game also hides it
        /// while its room editor has placement pointed at a space of its own; the creator's room
        /// editor swaps the world instead, so there is no such space to stay out of.)
        /// </summary>
        public bool Available => placement != null && painter != null;

        /// <summary>
        /// Whether an inventory category is one that paints: Floor, Walls, Tables, Drawers,
        /// Appliances, Furnitures and Others. Not You, Agents, Areas, Departments or Rooms.
        /// </summary>
        public static bool Paints(string category)
        {
            if (string.IsNullOrEmpty(category))
            {
                return false;
            }

            foreach (var painted in PaintedCategories)
            {
                if (string.Equals(painted, category, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether <paramref name="id"/> is the item chosen to paint.</summary>
        public bool IsSelected(string id) => HasSelection && !string.IsNullOrEmpty(id) && id == itemId;

        /// <summary>Turns paint mode on or off.</summary>
        public bool Toggle(out string problem)
        {
            return SetPaintMode(!PaintMode, out problem);
        }

        /// <summary>
        /// Turns paint mode on or off. Off drops the item chosen and any stroke being painted.
        /// </summary>
        public bool SetPaintMode(bool on, out string problem)
        {
            problem = null;

            if (on == PaintMode)
            {
                return true;
            }

            if (!on)
            {
                Deselect();
            }

            PaintMode = on;
            Raise();
            return true;
        }

        /// <summary>
        /// Chooses the item to paint and puts the brush up for it. With the brush already up for
        /// another item, the item is swapped and the brush stays. False, with the reason, when it
        /// cannot be painted now.
        /// </summary>
        public bool Select(GameObject itemPrefab, string id, string resource, string name, out string problem)
        {
            problem = null;

            if (!PaintMode)
            {
                problem = "Turn PAINT on first.";
                return false;
            }

            if (!CanPaint(out problem))
            {
                Debug.LogWarning("[Paint] " + problem);
                return false;
            }

            if (itemPrefab == null)
            {
                problem = "That item has nothing to place.";
                return false;
            }

            if (IsSelected(id))
            {
                return true;   // already chosen: the brush stays as it is
            }

            ClearItem();

            if (!BuildTemplate(itemPrefab, id, resource, name))
            {
                problem = "'" + name + "' could not be made into a piece.";
                Debug.LogWarning("[Paint] " + problem);

                // With the brush up, it would otherwise stay live with no item and place nothing
                // on every release (Bob's review of #256): it is put away, as Deselect does.
                if (session && painter != null && painter.IsActive)
                {
                    painter.Cancel();   // OnEnded clears the rest and says so
                }
                else
                {
                    session = false;
                    options = null;
                    ClearItem();
                    Raise();
                }

                return false;
            }

            if (session && options != null)
            {
                // The brush is up already: only what it may paint on changes.
                options.NeedsGround = !isFloor;
                painter.ClearCells();
            }
            else
            {
                options = new AreaPaintOptions
                {
                    ReleaseFills = true,
                    NeedsGround = !isFloor,
                    Filled = OnFilled,
                    Ended = OnEnded,
                };

                if (!painter.Begin(null, options))
                {
                    options = null;
                    ClearItem();
                    problem = "The brush could not start. The console says why.";
                    return false;
                }

                session = true;
            }

            Turns = 0;
            lastViewed = storeys != null ? storeys.Viewed : 0;
            Forget();
            Raise();
            return true;
        }

        /// <summary>Drops the item chosen and puts the brush away. Paint mode stays as it is.</summary>
        public void Deselect()
        {
            if (session && painter != null && painter.IsActive)
            {
                painter.Cancel();   // OnEnded does the rest
                return;
            }

            session = false;
            options = null;
            ClearItem();
            Raise();
        }

        /// <summary>
        /// Whether anything else has the mouse: a piece, a room or a floor plan in hand, a side view.
        /// </summary>
        bool CanPaint(out string problem)
        {
            problem = null;

            if (placement == null || service == null || painter == null || service.Grid == null)
            {
                problem = "There is nowhere to paint in this scene.";
                return false;
            }

            // Here a room or a floor plan in hand is the controller's own gesture, so IsBusy covers
            // both: there is no room carried elsewhere as there is in the game.
            if (placement.IsBusy)
            {
                problem = "Put down what is in hand first.";
                return false;
            }

            if (painter.Blocked)
            {
                problem = "Items can't be painted from a side view. Switch the view cube to Top or Perspective first.";
                return false;
            }

            return true;
        }

        // ── Each frame ────────────────────────────────────────────────────────────────────

        public void Tick()
        {
            if (!HasSelection)
            {
                return;
            }

            // Another floor chosen: what was painted belongs to the one left.
            var viewed = storeys != null ? storeys.Viewed : 0;
            if (viewed != lastViewed)
            {
                lastViewed = viewed;
                painter.ClearCells();
                Forget();
            }

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame && !Typing())
            {
                Turns = PlacementGrid.Normalise(Turns + (isWall ? 2 : 1));
            }

            if (painter.Revision != spotsRevision || Turns != spotsTurns || viewed != spotsFloor)
            {
                painter.PreviewInto(previewCells);
                spots = Layout(previewCells);
                ghostCentres = isFloor
                    ? PlanFloor(spots.GetRange(0, Mathf.Min(spots.Count, MostPieces)), GroundRects(FloorKey))
                    : new Vector3[0];
                spotsRevision = painter.Revision;
                spotsTurns = Turns;
                spotsFloor = viewed;
            }

            DrawGhosts();
        }

        /// <summary>True while a text box has the keyboard: R is a letter there, not a turn.</summary>
        static bool Typing()
        {
            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            var field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return field != null && field.isFocused;
        }

        // ── Where the copies go ───────────────────────────────────────────────────────────

        int FloorKey => PlacementGrid.KeyFor(storeys != null ? storeys.Viewed : 0, PlacementGrid.FloorLevel);

        List<PaintLayout.Spot> Layout(List<Vector3Int> cells)
        {
            var key = FloorKey;
            var flat = PaintLayout.OnFloor(cells, key);
            Func<Vector2Int, bool> blocked = cell => Blocked(cell, key);

            return isWall
                ? PaintLayout.Edge(flat, template.Footprint, Turns >= 2, blocked)
                : PaintLayout.Pack(flat, PlacementGrid.Rotated(template.Footprint, Turns), Turns, blocked);
        }

        /// <summary>
        /// Whether a cell is in the way: for a floor, ground already there; for anything else, no
        /// ground, or a piece already standing on it.
        /// </summary>
        bool Blocked(Vector2Int cell, int key)
        {
            bool known;
            if (blockedCache.TryGetValue(cell, out known))
            {
                return known;
            }

            var at = new Vector3Int(cell.x, cell.y, key);
            var ground = isFloor ? GroundCells(key).Contains(cell) : service.IsGroundUnder(at, Vector2Int.one);
            var blocked = isFloor ? ground : !ground || service.HolderOf(at) != null;

            blockedCache[cell] = blocked;
            return blocked;
        }

        /// <summary>Forgets every answer worked out from the world as it was.</summary>
        void Forget()
        {
            blockedCache.Clear();
            groundCells = null;
            spotsRevision = -1;
        }

        // ── Placing ───────────────────────────────────────────────────────────────────────

        void OnFilled(List<Vector3Int> cells)
        {
            if (template == null || cells == null || cells.Count == 0)
            {
                return;
            }

            string problem;
            if (!CanPaint(out problem))
            {
                Debug.LogWarning("[Paint] Nothing was placed: " + problem);
                return;
            }

            Forget();
            var wanted = Layout(cells);

            if (wanted.Count > MostPieces)
            {
                Debug.LogWarning("[Paint] That would be " + wanted.Count + " pieces; only the first " + MostPieces
                    + " are placed. Paint a smaller patch for the rest.");
                wanted.RemoveRange(MostPieces, wanted.Count - MostPieces);
            }

            if (isFloor && wanted.Count > 0)
            {
                // What a tile of this fill must not overlap: the ground already laid on this
                // floor, and the tiles this fill lays (the ground cells are worked out once, so
                // they don't see those) (Bob's review of creator #40).
                laidThisFill.Clear();
                groundBefore = GroundRects(FloorKey);

                // Where every tile goes, worked out for the whole fill before any is laid, so a
                // tile drawn in can't take a place a later spot needs (Bob's review of #256).
                floorCentres = PlanFloor(wanted, groundBefore);
            }

            var placed = 0;
            var laidGround = false;
            var anyWall = false;
            var anyChair = false;

            for (var i = 0; i < wanted.Count; i++)
            {
                var piece = TryPlace(wanted[i], i);

                if (piece == null)
                {
                    continue;
                }

                placed++;
                laidGround |= piece.IsFloor || piece.IsWalkway;
                anyWall |= isWall;
                anyChair |= piece.GetComponent<Chair>() != null;
            }

            Forget();

            var skipped = wanted.Count - placed;
            var floorLabel = Storeys.LabelFor(storeys != null ? storeys.Viewed : 0);

            Debug.Log("[Paint] Placed " + placed + " '" + itemName + "' on " + floorLabel
                + (skipped > 0 ? "; " + skipped + " spot(s) were in the way and skipped." : "."));

            if (placed == 0)
            {
                return;
            }

            // Once for the whole fill, as a room is put down.
            Physics.SyncTransforms();

            if (anyWall && world != null)
            {
                RoomWalls.Reconsider(world.Root, service);
            }

            if (laidGround)
            {
                service.RefreshFloors();
            }

            placement.RefreshAfterBulkPlacement();

            if (anyChair)
            {
                foreach (var routine in Object.FindObjectsByType<AgentRoutine>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    routine.RescanChairs();
                }
            }

            if (hub != null)
            {
                hub.Publish(new WorldChanged("painted " + placed + " x '" + itemName + "'"));
            }
        }

        /// <summary>
        /// Puts one copy down at <paramref name="spot"/> as a piece from the drawer is put down, or
        /// returns null and changes nothing when the spot is in the way.
        /// </summary>
        FurniturePiece TryPlace(PaintLayout.Spot spot, int index)
        {
            var grid = service.Grid;
            var origin = new Vector3Int(spot.Origin.x, spot.Origin.y, FloorKey);
            var size = spot.Size;
            var centre = grid.CentreOf(origin, size);
            float height;

            if (isFloor)
            {
                // Ground holds no cells, so "taken" is ground already under any part of it.
                if (AnyGroundIn(origin, size))
                {
                    return null;
                }

                // Floors keep their own height, as one dragged from the drawer does.
                height = storeys != null ? storeys.ViewedBase : centre.y;

                if (HasSlab(size) && index < floorCentres.Length)
                {
                    // Where the plan put it; the check against what is down is only a guard.
                    centre = floorCentres[index];
                    var slabFootprint = SlabRect(centre, SlabOf(spot));
                    if (OverlapsFloor(slabFootprint))
                    {
                        return null;
                    }

                    pendingRect = slabFootprint;
                }
                else
                {
                    // No measured slab: its cells, which must not overlap either.
                    var cells = CellsRect(origin, size);
                    if (OverlapsFloor(cells))
                    {
                        return null;
                    }

                    pendingRect = cells;
                }
            }
            else
            {
                template.SetRotationSteps(spot.Steps);

                if (!service.IsGroundUnder(origin, size))
                {
                    return null;
                }

                float surface;
                FurniturePiece support;
                bool anySurface;
                service.TrySupportUnder(template, origin, size, out surface, out support, out anySurface);

                // On the floor only, never on another piece: a fill is a layout, not a stack.
                if (support != null)
                {
                    return null;
                }

                if (service.Validate(template, origin, size) != PlacementRejection.None)
                {
                    return null;
                }

                float floorTop;
                height = anySurface ? surface : service.TryFloorTopAt(centre, out floorTop) ? floorTop : centre.y;
            }

            var position = new Vector3(centre.x, height, centre.z);
            var parent = storeys != null ? storeys.Floor(storeys.Viewed) : world != null ? world.Root : null;

            var piece = FurnitureSpawner.Spawn(
                prefab, grid, position, placement.PlacedLayer, service.MaxFootprintCells, parent, resolver);

            if (piece == null)
            {
                return null;   // the spawner has already said why
            }

            var placed = piece.GetComponent<PlacedPiece>();
            if (placed != null)
            {
                placed.Set(itemId, itemResource);
            }

            piece.SetRotationSteps(spot.Steps);
            piece.Lift();
            piece.transform.position = position;

            if (!service.TryClaim(piece, origin, piece.RotatedFootprint))
            {
                Object.Destroy(piece.gameObject);
                return null;
            }

            piece.SetSupportedBy(null);
            piece.Settle();

            if (isFloor)
            {
                laidThisFill.Add(pendingRect);
            }

            return piece;
        }

        /// <summary>The ground on this floor before the fill, as rectangles on the ground (x, z).</summary>
        List<Rect> groundBefore = new List<Rect>();

        /// <summary>The tiles this fill has laid so far, as rectangles on the ground (x, z).</summary>
        readonly List<Rect> laidThisFill = new List<Rect>();

        /// <summary>The footprint of the tile being put down, kept once it is placed.</summary>
        Rect pendingRect;

        /// <summary>The planned tile centres of the fill being laid, one per spot.</summary>
        Vector3[] floorCentres = new Vector3[0];

        /// <summary>The planned tile centres of the spots the ghosts show, one per spot.</summary>
        Vector3[] ghostCentres = new Vector3[0];

        bool HasSlab(Vector2Int size) => slabSize.x > 0f && slabSize.y > 0f && size.x > 0 && size.y > 0;

        /// <summary>The slab's width and depth as <paramref name="spot"/> is turned.</summary>
        Vector2 SlabOf(PaintLayout.Spot spot)
            => (spot.Steps & 1) == 1 ? new Vector2(slabSize.y, slabSize.x) : slabSize;

        /// <summary>
        /// Where each floor tile of <paramref name="list"/> goes (see <see cref="PlanFloorCentres"/>),
        /// with the fill's lowest corner as the anchor the tiles in line with it are drawn from.
        /// </summary>
        Vector3[] PlanFloor(List<PaintLayout.Spot> list, List<Rect> ground)
        {
            var count = list.Count;
            var grids = new Vector3[count];
            var drawn = new Vector3?[count];
            var slabs = new Vector2[count];

            if (count == 0)
            {
                return grids;
            }

            var grid = service.Grid;
            var key = FloorKey;
            var anchorCell = list[0].Origin;
            foreach (var spot in list)
            {
                anchorCell = Vector2Int.Min(anchorCell, spot.Origin);
            }

            for (var i = 0; i < count; i++)
            {
                var spot = list[i];
                var size = spot.Size;
                grids[i] = grid.CentreOf(new Vector3Int(spot.Origin.x, spot.Origin.y, key), size);

                if (!HasSlab(size))
                {
                    continue;   // no measured slab: its cells, at the grid centre
                }

                var anchor = new Vector3Int(anchorCell.x, anchorCell.y, key);
                var anchorCentre = grid.CentreOf(anchor, size);
                var stepAcross = grid.CentreOf(anchor + new Vector3Int(size.x, 0, 0), size) - anchorCentre;
                var stepDown = grid.CentreOf(anchor + new Vector3Int(0, size.y, 0), size) - anchorCentre;
                var slab = SlabOf(spot);
                slabs[i] = slab;

                // Which of the slab's sides lies along each step, in the world.
                var slabAcross = Mathf.Abs(stepAcross.x) >= Mathf.Abs(stepAcross.z) ? slab.x : slab.y;
                var slabDown = Mathf.Abs(stepDown.x) >= Mathf.Abs(stepDown.z) ? slab.x : slab.y;

                int across, down;
                if (WholeStepsFrom(anchorCell, spot.Origin, size, out across, out down))
                {
                    drawn[i] = EdgeToEdge(anchorCentre, stepAcross, stepDown, across, down, slabAcross, slabDown);
                }
            }

            return PlanFloorCentres(grids, drawn, slabs, r =>
            {
                foreach (var other in ground)
                {
                    if (Overlap(r, other, OverlapSlack))
                    {
                        return true;
                    }
                }

                return false;
            });
        }

        /// <summary>
        /// Where each tile of a floor fill goes, worked out for the whole fill before any is laid.
        /// A spot in line with the fill's first tile, a whole number of tiles away, is drawn in
        /// edge to edge (<paramref name="drawn"/>); any other spot keeps its
        /// <paramref name="gridCentres"/> entry, inside its own cells. A drawn tile that would lie
        /// over <paramref name="overGround"/> or over a tile kept at its grid centre goes back to
        /// its own grid centre too, and that one is checked in turn until nothing changes. So no
        /// two tiles overlap and every spot gets its tile: a drawn tile no longer pushes a later
        /// spot out (Bob's review of #256: the office slab left a hole with a stepped brush). The
        /// one plan TryPlace, the ghosts and the tests share.
        /// </summary>
        public static Vector3[] PlanFloorCentres(IList<Vector3> gridCentres, IList<Vector3?> drawn, IList<Vector2> slabs,
            System.Func<Rect, bool> overGround)
        {
            var count = gridCentres.Count;
            var centres = new Vector3[count];
            var isDrawn = new bool[count];
            var kept = new Queue<int>();

            for (var i = 0; i < count; i++)
            {
                centres[i] = gridCentres[i];

                if (drawn[i].HasValue && !overGround(SlabRect(drawn[i].Value, slabs[i])))
                {
                    centres[i] = drawn[i].Value;
                    isDrawn[i] = true;
                }
                else
                {
                    kept.Enqueue(i);
                }
            }

            // Drawn tiles meet edge to edge and kept ones stay in their own cells, so only a drawn
            // tile over a kept one can overlap. Each one sent back is kept, and checked in turn.
            while (kept.Count > 0)
            {
                var k = kept.Dequeue();
                var keptRect = SlabRect(centres[k], slabs[k]);

                for (var j = 0; j < count; j++)
                {
                    if (isDrawn[j] && Overlap(SlabRect(centres[j], slabs[j]), keptRect, OverlapSlack))
                    {
                        isDrawn[j] = false;
                        centres[j] = gridCentres[j];
                        kept.Enqueue(j);
                    }
                }
            }

            return centres;
        }

        /// <summary>
        /// The whole steps from <paramref name="anchor"/> to <paramref name="origin"/>, in tiles of
        /// <paramref name="size"/> cells; false when the spot does not line up with the anchor.
        /// </summary>
        public static bool WholeStepsFrom(Vector2Int anchor, Vector2Int origin, Vector2Int size, out int across, out int down)
        {
            across = 0;
            down = 0;

            if (size.x < 1 || size.y < 1)
            {
                return false;
            }

            var dx = origin.x - anchor.x;
            var dy = origin.y - anchor.y;

            if (dx % size.x != 0 || dy % size.y != 0)
            {
                return false;
            }

            across = dx / size.x;
            down = dy / size.y;
            return true;
        }

        /// <summary>A slab of <paramref name="size"/> (x, z) centred on <paramref name="centre"/>, on the ground.</summary>
        public static Rect SlabRect(Vector3 centre, Vector2 size)
            => new Rect(centre.x - size.x / 2f, centre.z - size.y / 2f, size.x, size.y);

        /// <summary>
        /// How far two footprints may cross before they count as overlapping: room for a slab's
        /// measured bounds (bevels, trims) and float error between tiles laid edge to edge.
        /// </summary>
        public const float OverlapSlack = 0.02f;

        /// <summary>Whether two footprints overlap by more than <paramref name="slack"/>; touching edges don't.</summary>
        public static bool Overlap(Rect a, Rect b, float slack)
            => a.xMin < b.xMax - slack && b.xMin < a.xMax - slack
            && a.yMin < b.yMax - slack && b.yMin < a.yMax - slack;

        /// <summary>Whether a tile at <paramref name="footprint"/> would lie over ground already there or over this fill's tiles.</summary>
        bool OverlapsFloor(Rect footprint)
        {
            var slack = OverlapSlack;

            foreach (var other in laidThisFill)
            {
                if (Overlap(footprint, other, slack))
                {
                    return true;
                }
            }

            foreach (var other in groundBefore)
            {
                if (Overlap(footprint, other, slack))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The cells a footprint covers, as a rectangle on the ground.</summary>
        Rect CellsRect(Vector3Int origin, Vector2Int size)
        {
            var grid = service.Grid;
            var a = grid.CellCentre(origin);
            var b = grid.CellCentre(origin + new Vector3Int(size.x - 1, size.y - 1, 0));
            var half = grid.CellSize / 2f;
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) - half, Mathf.Min(a.z, b.z) - half,
                Mathf.Max(a.x, b.x) + half, Mathf.Max(a.z, b.z) + half);
        }

        /// <summary>The floor slabs already on the storey <paramref name="key"/> stands for, as rectangles on the ground.</summary>
        List<Rect> GroundRects(int key)
        {
            var rects = new List<Rect>();
            var grid = service.Grid;
            var storey = PlacementGrid.StoreyOfKey(key);

            foreach (var slab in service.FloorBounds)
            {
                if (grid.StoreyAt(slab.max.y) == storey)
                {
                    rects.Add(Rect.MinMaxRect(slab.min.x, slab.min.z, slab.max.x, slab.max.z));
                }
            }

            return rects;
        }

        bool AnyGroundIn(Vector3Int origin, Vector2Int size)
        {
            var ground = GroundCells(origin.z);

            for (var x = 0; x < size.x; x++)
            {
                for (var y = 0; y < size.y; y++)
                {
                    if (ground.Contains(new Vector2Int(origin.x + x, origin.y + y)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Every cell of the floor <paramref name="key"/> stands for whose centre lies on a patch of
        /// ground, as <see cref="FurniturePlacementService.IsGroundUnder"/> would answer cell by cell.
        /// </summary>
        HashSet<Vector2Int> GroundCells(int key)
        {
            if (groundCells != null)
            {
                return groundCells;
            }

            groundCells = new HashSet<Vector2Int>();
            var grid = service.Grid;
            var storey = PlacementGrid.StoreyOfKey(key);
            var slack = FurniturePlacementService.SeamTolerance;

            foreach (var slab in service.FloorBounds)
            {
                if (grid.StoreyAt(slab.max.y) != storey)
                {
                    continue;
                }

                var low = grid.WorldToCell(new Vector3(slab.min.x, slab.center.y, slab.min.z));
                var high = grid.WorldToCell(new Vector3(slab.max.x, slab.center.y, slab.max.z));

                for (var x = Mathf.Min(low.x, high.x) - 1; x <= Mathf.Max(low.x, high.x) + 1; x++)
                {
                    for (var y = Mathf.Min(low.y, high.y) - 1; y <= Mathf.Max(low.y, high.y) + 1; y++)
                    {
                        var centre = grid.CellCentre(new Vector3Int(x, y, key));
                        if (centre.x >= slab.min.x - slack && centre.x <= slab.max.x + slack
                            && centre.z >= slab.min.z - slack && centre.z <= slab.max.z + slack)
                        {
                            groundCells.Add(new Vector2Int(x, y));
                        }
                    }
                }
            }

            return groundCells;
        }

        void OnEnded()
        {
            session = false;
            options = null;
            ClearItem();
            Raise();
        }

        // ── The item and its ghost ────────────────────────────────────────────────────────

        bool BuildTemplate(GameObject itemPrefab, string id, string resource, string name)
        {
            var piece = FurnitureSpawner.Spawn(
                itemPrefab, service.Grid, FarAway, placement.GhostLayer, service.MaxFootprintCells, null, resolver);

            if (piece == null)
            {
                return false;
            }

            piece.name = "Paint template: " + name;
            piece.gameObject.hideFlags = HideFlags.DontSave;

            var placed = piece.GetComponent<PlacedPiece>();
            if (placed != null)
            {
                placed.Set(id, resource);
            }

            prefab = itemPrefab;
            itemId = id;
            itemResource = resource;
            itemName = name;
            template = piece;
            isFloor = piece.IsFloor;
            isWall = RoomWalls.IsWall(piece);

            // Measured with no turn, from the root, so a ghost can be drawn at any spot and turn.
            piece.SetRotationSteps(0);
            var toRoot = piece.transform.worldToLocalMatrix;
            ghostScale = piece.transform.lossyScale;
            ghost.Clear();

            foreach (var filter in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;

                if (renderer == null || mesh == null || !renderer.enabled)
                {
                    continue;
                }

                var materials = renderer.sharedMaterials;
                var local = toRoot * filter.transform.localToWorldMatrix;

                for (var i = 0; i < mesh.subMeshCount && i < materials.Length; i++)
                {
                    if (materials[i] != null)
                    {
                        ghost.Add(new GhostPart { Mesh = mesh, Submesh = i, Material = materials[i], Local = local });
                    }
                }
            }

            // The slab's real size, unturned: a floor's footprint rounds up to whole cells (the
            // 4.89m office slab is 20 cells, 5m), so tiles are spaced by this, not by the grid.
            slabSize = Vector2.zero;
            if (isFloor && TryMeasure(piece, out var slab))
            {
                slabSize = new Vector2(slab.size.x, slab.size.z);
            }

            // Kept only to measure and check spots with: never seen, never in the way.
            piece.gameObject.SetActive(false);
            return true;
        }

        /// <summary>The template's renderers, all together: it carries nothing, so this is its slab.</summary>
        static bool TryMeasure(FurniturePiece piece, out Bounds bounds)
        {
            bounds = new Bounds();
            var found = false;

            foreach (var renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer)
                {
                    continue;
                }

                if (!found) { bounds = renderer.bounds; found = true; }
                else { bounds.Encapsulate(renderer.bounds); }
            }

            return found;
        }

        /// <summary>The floor slab's measured width and depth, unturned; zero for anything else.</summary>
        Vector2 slabSize;

        /// <summary>
        /// Where a floor tile goes so that it meets the tiles before it edge to edge: the grid's
        /// centre for the spot, drawn back towards the fill's first tile by what the footprint's
        /// rounding added per tile (Bob's review of #256: 11cm seams with the 4.89m slab).
        /// </summary>
        public static Vector3 EdgeToEdge(Vector3 anchorCentre, Vector3 stepAcross, Vector3 stepDown,
            int across, int down, float slabAcross, float slabDown)
        {
            var a = stepAcross.magnitude;
            var d = stepDown.magnitude;
            var fitAcross = a > 0f && slabAcross > 0f ? Mathf.Min(1f, slabAcross / a) : 1f;
            var fitDown = d > 0f && slabDown > 0f ? Mathf.Min(1f, slabDown / d) : 1f;
            return anchorCentre + stepAcross * (across * fitAcross) + stepDown * (down * fitDown);
        }

        void ClearItem()
        {
            if (template != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(template.gameObject);
                }
                else
                {
                    Object.DestroyImmediate(template.gameObject);
                }
            }

            template = null;
            prefab = null;
            itemId = null;
            itemResource = null;
            itemName = null;
            isFloor = false;
            isWall = false;
            ghost.Clear();
            slabSize = Vector2.zero;
            spots = new List<PaintLayout.Spot>();
            ghostCentres = new Vector3[0];
            previewCells.Clear();
            Turns = 0;
            Forget();
        }

        void DrawGhosts()
        {
            if (ghost.Count == 0 || spots.Count == 0)
            {
                return;
            }

            var grid = service.Grid;
            var key = FloorKey;
            var drawn = Mathf.Min(spots.Count, MostPieces);

            for (var s = 0; s < drawn; s++)
            {
                var spot = spots[s];
                var origin = new Vector3Int(spot.Origin.x, spot.Origin.y, key);

                // A floor's ghost stands where its tile will land (Bob's review of #256).
                var centre = isFloor && s < ghostCentres.Length ? ghostCentres[s] : grid.CentreOf(origin, spot.Size);

                float top;
                var height = isFloor
                    ? (storeys != null ? storeys.ViewedBase : centre.y)
                    : service.TryFloorTopAt(centre, out top) ? top : centre.y;

                var root = Matrix4x4.TRS(
                    new Vector3(centre.x, height, centre.z),
                    Quaternion.Euler(0f, spot.Steps * 90f, 0f),
                    ghostScale);

                foreach (var part in ghost)
                {
                    var rp = new RenderParams(part.Material)
                    {
                        layer = placement.PlacedLayer,
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = false,
                    };

                    Graphics.RenderMesh(rp, part.Mesh, part.Submesh, root * part.Local);
                }
            }
        }

        void Raise()
        {
            var handler = ModeChanged;
            if (handler != null)
            {
                handler();
            }
        }

        public void Dispose()
        {
            if (session && painter != null && painter.IsActive)
            {
                painter.Cancel();
            }

            session = false;
            options = null;
            ClearItem();
        }
    }
}
