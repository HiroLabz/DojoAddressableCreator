using System.Collections.Generic;
using Dojo.Game.Placement;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// A painted floor never puts two tiles on one place or a tile over another (Bob's review of
    /// creator #40): with ground already inside the BOX, PaintLayout.Pack's spots don't all line up
    /// with the first tile, and rounding their steps stacked tiles and left gaps. Fed with Pack's
    /// real output and laid the way InventoryPainter lays them.
    /// </summary>
    public sealed class PaintOverlapTests
    {
        const float Cell = 0.3f;

        static Vector3 GridCentre(Vector2Int origin, Vector2Int size, float cell = Cell)
            => new Vector3((origin.x + size.x / 2f) * cell, 0f, (origin.y + size.y / 2f) * cell);

        static Rect CellsRect(Vector2Int origin, Vector2Int size, float cell = Cell)
            => new Rect(origin.x * cell, origin.y * cell, size.x * cell, size.y * cell);

        /// <summary>
        /// The painter's floor fill on a plain grid: its own plan (PlanFloorCentres), then each tile
        /// laid unless it would overlap what is down, as TryPlace's guard does.
        /// </summary>
        static List<Rect> Lay(List<PaintLayout.Spot> spots, Vector2 slab, List<Rect> ground, float cell = Cell)
        {
            var laid = new List<Rect>();

            if (spots.Count == 0)
            {
                return laid;
            }

            var anchor = spots[0].Origin;
            foreach (var spot in spots)
            {
                anchor = Vector2Int.Min(anchor, spot.Origin);
            }

            var grids = new Vector3[spots.Count];
            var drawn = new Vector3?[spots.Count];
            var slabs = new Vector2[spots.Count];

            for (var i = 0; i < spots.Count; i++)
            {
                var size = spots[i].Size;
                grids[i] = GridCentre(spots[i].Origin, size, cell);
                slabs[i] = slab;
                var across = new Vector3(size.x * cell, 0f, 0f);
                var down = new Vector3(0f, 0f, size.y * cell);

                if (InventoryPainter.WholeStepsFrom(anchor, spots[i].Origin, size, out var a, out var d))
                {
                    drawn[i] = InventoryPainter.EdgeToEdge(GridCentre(anchor, size, cell), across, down, a, d, slab.x, slab.y);
                }
            }

            // The painter's own plan, not a copy of it.
            var centres = InventoryPainter.PlanFloorCentres(grids, drawn, slabs, r => Hits(r, new List<Rect>(), ground));

            foreach (var centre in centres)
            {
                var footprint = InventoryPainter.SlabRect(centre, slab);
                if (!Hits(footprint, laid, ground))
                {
                    laid.Add(footprint);
                }
            }

            return laid;
        }

        static bool Hits(Rect footprint, List<Rect> laid, List<Rect> ground)
        {
            foreach (var other in laid)
            {
                if (InventoryPainter.Overlap(footprint, other, InventoryPainter.OverlapSlack)) return true;
            }

            foreach (var other in ground)
            {
                if (InventoryPainter.Overlap(footprint, other, InventoryPainter.OverlapSlack)) return true;
            }

            return false;
        }

        static List<PaintLayout.Spot> Pack(int fromX, int toX, int rows, Vector2Int tile, RectInt groundCells)
        {
            var cells = new List<Vector2Int>();
            for (var x = fromX; x <= toX; x++)
            {
                for (var y = 0; y < rows; y++)
                {
                    cells.Add(new Vector2Int(x, y));
                }
            }

            return PaintLayout.Pack(cells, tile, 0, c => groundCells.Contains(c));
        }

        /// <summary>Bob's stepped brush: row 0 over x <paramref name="firstRowFrom"/>..<paramref name="to"/>, rows 1..<paramref name="lastRow"/> over x 0..<paramref name="to"/>.</summary>
        static List<PaintLayout.Spot> PackStepped(int firstRowFrom, int to, int lastRow, Vector2Int tile)
        {
            var cells = new List<Vector2Int>();
            for (var x = firstRowFrom; x <= to; x++)
            {
                cells.Add(new Vector2Int(x, 0));
            }

            for (var y = 1; y <= lastRow; y++)
            {
                for (var x = 0; x <= to; x++)
                {
                    cells.Add(new Vector2Int(x, y));
                }
            }

            return PaintLayout.Pack(cells, tile, 0, c => false);
        }

        static void AssertNoOverlap(List<Rect> laid, List<Rect> ground)
        {
            var centres = new HashSet<Vector2>();

            for (var i = 0; i < laid.Count; i++)
            {
                Assert.IsTrue(centres.Add(laid[i].center), "two tiles on the same place at " + laid[i].center);

                for (var j = i + 1; j < laid.Count; j++)
                {
                    Assert.IsFalse(InventoryPainter.Overlap(laid[i], laid[j], InventoryPainter.OverlapSlack),
                        "tiles " + laid[i] + " and " + laid[j] + " overlap");
                }

                foreach (var other in ground)
                {
                    Assert.IsFalse(InventoryPainter.Overlap(laid[i], other, InventoryPainter.OverlapSlack),
                        "tile " + laid[i] + " lies over the ground " + other);
                }
            }
        }

        [Test]
        public void BobsExample_ATileAt10To13_NoTwoOnOnePlace_AndEverySpotUsed()
        {
            var tile = new Vector2Int(4, 4);
            var groundCells = new RectInt(10, 0, 4, 4);
            var ground = new List<Rect> { CellsRect(groundCells.position, groundCells.size) };
            var spots = Pack(0, 29, 4, tile, groundCells);

            var laid = Lay(spots, new Vector2(1.2f, 1.2f), ground);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count, "a 1.2m tile fills its cells: every packed spot gets one");
        }

        [Test]
        public void ATileAt9To12_TheSpotAt13_DoesNotGoHalfOverIt()
        {
            var tile = new Vector2Int(4, 4);
            var groundCells = new RectInt(9, 0, 4, 4);
            var ground = new List<Rect> { CellsRect(groundCells.position, groundCells.size) };
            var spots = Pack(0, 29, 4, tile, groundCells);

            var laid = Lay(spots, new Vector2(1.2f, 1.2f), ground);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count);
        }

        [Test]
        public void TheOfficeSlab_WithGroundInTheBox_NeverOverlaps()
        {
            // 4.89m slab on a 17-cell (5.1m) footprint, a hand-laid one at cells 20-36.
            var tile = new Vector2Int(17, 17);
            var groundCells = new RectInt(20, 0, 17, 17);
            var ground = new List<Rect> { InventoryPainter.SlabRect(GridCentre(groundCells.position, tile), new Vector2(4.89f, 4.89f)) };
            var spots = Pack(0, 120, 17, tile, groundCells);

            var laid = Lay(spots, new Vector2(4.89f, 4.89f), ground);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count, "every packed spot gets its tile");
        }

        /// <remarks>
        /// Bob's review of #256: the anchor (0,0) has no tile; (34,0) drawn in reached into
        /// (17,1)'s cells, which then overlapped it, was refused, and left a hole.
        /// </remarks>
        [Test]
        public void TheOfficeSlab_SteppedBrush_EverySpotGetsItsTile()
        {
            var tile = new Vector2Int(17, 17);
            var spots = PackStepped(34, 50, 21, tile);
            var ground = new List<Rect>();

            var laid = Lay(spots, new Vector2(4.89f, 4.89f), ground);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count, "no hole where Pack had a spot");
        }

        [Test]
        public void TheOfficeSlab_On20CellsOf25cm_SteppedBrush_EverySpotGetsItsTile()
        {
            const float cell = 0.25f;
            var tile = new Vector2Int(20, 20);
            var spots = PackStepped(40, 59, 25, tile);
            var ground = new List<Rect>();

            var laid = Lay(spots, new Vector2(4.89f, 4.89f), ground, cell);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count, "no hole where Pack had a spot");
        }

        [Test]
        public void TheOfficeSlab_PlainBox_StillMeetsEdgeToEdge()
        {
            var tile = new Vector2Int(17, 17);
            var spots = Pack(0, 67, 34, tile, new RectInt(0, 0, 0, 0));
            var ground = new List<Rect>();

            var laid = Lay(spots, new Vector2(4.89f, 4.89f), ground);

            AssertNoOverlap(laid, ground);
            Assert.AreEqual(spots.Count, laid.Count);

            // Each tile's right neighbour starts where it ends: no 21cm seams.
            foreach (var a in laid)
            {
                foreach (var b in laid)
                {
                    if (Mathf.Abs(a.yMin - b.yMin) < 0.001f && b.xMin > a.xMin && b.xMin - a.xMax < 1f)
                    {
                        Assert.AreEqual(a.xMax, b.xMin, 0.001f, "seam between " + a + " and " + b);
                    }
                }
            }
        }

        [Test]
        public void WholeSteps_OnlyForSpotsInLineWithTheAnchor()
        {
            Assert.IsTrue(InventoryPainter.WholeStepsFrom(Vector2Int.zero, new Vector2Int(8, 4), new Vector2Int(4, 4), out var a, out var d));
            Assert.AreEqual(2, a);
            Assert.AreEqual(1, d);
            Assert.IsFalse(InventoryPainter.WholeStepsFrom(Vector2Int.zero, new Vector2Int(14, 0), new Vector2Int(4, 4), out _, out _),
                "14 cells is 3.5 tiles: no rounding onto a neighbour's place");
        }

        [Test]
        public void TouchingTiles_DoNotCountAsOverlapping()
        {
            Assert.IsFalse(InventoryPainter.Overlap(new Rect(0f, 0f, 1.2f, 1.2f), new Rect(1.2f, 0f, 1.2f, 1.2f), InventoryPainter.OverlapSlack));
            Assert.IsTrue(InventoryPainter.Overlap(new Rect(0f, 0f, 1.2f, 1.2f), new Rect(0.6f, 0f, 1.2f, 1.2f), InventoryPainter.OverlapSlack));
        }
    }
}
