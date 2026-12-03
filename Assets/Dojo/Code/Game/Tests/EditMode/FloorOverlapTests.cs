using System.Collections.Generic;
using Dojo.Game.Placement;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// A floor tile may not be put down half over floor already laid (Yuri's 14ze67xgq45: light-gray
    /// tiles on 2F beside the elevator's landing showed steps and uneven seams). Tiles that meet
    /// edge to edge, or sit on another floor, are fine.
    /// </summary>
    public sealed class FloorOverlapTests
    {
        const float Cell = 0.3f;
        const float Tile = 1.2f;

        readonly List<GameObject> made = new List<GameObject>();
        FurniturePlacementService service;

        [SetUp]
        public void SetUp()
        {
            var holder = Make("Grid");
            holder.AddComponent<Grid>().cellSize = new Vector3(Cell, Cell, Cell);
            holder.AddComponent<PlacementGrid>();
            service = holder.AddComponent<FurniturePlacementService>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var thing in made)
            {
                if (thing != null)
                {
                    Object.DestroyImmediate(thing);
                }
            }

            made.Clear();
        }

        GameObject Make(string name)
        {
            var thing = new GameObject(name);
            made.Add(thing);
            return thing;
        }

        /// <summary>A 1.2m tile, 5cm thick, standing on the ground floor with its centre at x, z.</summary>
        FurniturePiece TileAt(float x, float z, float y = 0f)
        {
            var thing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(thing);
            thing.transform.localScale = new Vector3(Tile, 0.05f, Tile);
            thing.transform.position = new Vector3(x, y + 0.025f, z);

            var piece = thing.AddComponent<FurniturePiece>();
            piece.SetFootprint(new Vector2Int(4, 4));
            piece.SetFloor(true);
            return piece;
        }

        static Bounds Slab(float x, float z, float size = Tile)
            => new Bounds(new Vector3(x, 0.025f, z), new Vector3(size, 0.05f, size));

        [Test]
        public void TilesThatMeetEdgeToEdge_DoNotOverlap()
        {
            Assert.IsFalse(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(Tile, 0f), FurniturePlacementService.FloorOverlapTolerance), "side by side");
            Assert.IsFalse(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(Tile, Tile), FurniturePlacementService.FloorOverlapTolerance), "corner to corner");
            Assert.IsFalse(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(3f, 0f), FurniturePlacementService.FloorOverlapTolerance), "apart");
        }

        [Test]
        public void TilesOnDifferentPatterns_Overlap()
        {
            // One grid cell (0.3m) off the pattern, as an elevator's landing can be: a 0.9m overlap.
            Assert.IsTrue(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(0.9f, 0f), FurniturePlacementService.FloorOverlapTolerance));

            // Half a tile off on both axes.
            Assert.IsTrue(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(0.6f, 0.6f), FurniturePlacementService.FloorOverlapTolerance));

            // The same spot.
            Assert.IsTrue(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(0f, 0f), FurniturePlacementService.FloorOverlapTolerance));
        }

        [Test]
        public void ACentimetreOrTwo_StillCountsAsMeeting()
        {
            // An old slab a little over its nominal width, or float error.
            Assert.IsFalse(FurniturePlacementService.Overlaps(Slab(0f, 0f), Slab(Tile - 0.02f, 0f), FurniturePlacementService.FloorOverlapTolerance));
        }

        [Test]
        public void Validate_RefusesATileHalfOverAnother_AndTakesOneEdgeToEdge()
        {
            TileAt(0f, 0f);
            var held = TileAt(0.9f, 0f);

            Assert.AreEqual(PlacementRejection.FloorOverlaps, service.Validate(held, Vector3Int.zero, new Vector2Int(4, 4)));

            held.transform.position = new Vector3(Tile, 0.025f, 0f);
            Assert.AreEqual(PlacementRejection.None, service.Validate(held, Vector3Int.zero, new Vector2Int(4, 4)));
        }

        [Test]
        public void Validate_DoesNotCountTheTileItself_OrATileOnAnotherFloor()
        {
            var held = TileAt(0f, 0f);
            Assert.AreEqual(PlacementRejection.None, service.Validate(held, Vector3Int.zero, new Vector2Int(4, 4)), "alone");

            // Right above it, on the next floor up.
            TileAt(0f, 0f, service.Grid.StoreyBase(1));
            Assert.AreEqual(PlacementRejection.None, service.Validate(held, Vector3Int.zero, new Vector2Int(4, 4)), "the tile upstairs is not alongside");
        }

        /// <summary>
        /// Bob's review of #257: a loose tile carrying a wall on its edge (re-parented under it for
        /// the drag) could not go back beside the next tile, because the wall widened its bounds.
        /// </summary>
        [Test]
        public void AWallRidingOnTheTile_DoesNotWidenIt()
        {
            TileAt(Tile, 0f);
            var held = TileAt(0f, 0f);

            // A wall standing on the held tile's east edge, carried as its child, poking over the seam.
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(wall);
            wall.transform.localScale = new Vector3(0.2f, 2.5f, Tile);
            wall.transform.position = new Vector3(Tile * 0.5f, 1.3f, 0f);
            wall.AddComponent<FurniturePiece>().SetFootprint(new Vector2Int(1, 4));
            wall.transform.SetParent(held.transform, true);

            Assert.IsTrue(FurniturePlacementService.TrySlabBounds(held, out var slab));
            Assert.AreEqual(Tile, slab.size.x, 0.001f, "only the tile is measured");
            Assert.AreEqual(PlacementRejection.None, service.Validate(held, Vector3Int.zero, new Vector2Int(4, 4)), "back in its own spot, beside the next tile");
        }

        [Test]
        public void TheSlab_StillCountsTheTilesOwnParts()
        {
            var held = TileAt(0f, 0f);

            // A trim strip that belongs to the tile itself (no FurniturePiece of its own).
            var trim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(trim);
            trim.transform.localScale = new Vector3(Tile + 0.2f, 0.02f, 0.1f);
            trim.transform.position = new Vector3(0f, 0.06f, 0f);
            trim.transform.SetParent(held.transform, true);

            Assert.IsTrue(FurniturePlacementService.TrySlabBounds(held, out var slab));
            Assert.AreEqual(Tile + 0.2f, slab.size.x, 0.001f);
        }
    }
}
