using System.Collections.Generic;
using System.Linq;
using Dojo.Game.Placement;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// PAINT in the inventory (ClickUp 14ze67xgq25): where copies of an item go in a painted patch,
    /// packed by its size.
    /// </summary>
    public sealed class PaintLayoutTests
    {
        static List<Vector2Int> Rect(int x, int y, int width, int height)
        {
            var cells = new List<Vector2Int>();

            for (var i = 0; i < width; i++)
            {
                for (var j = 0; j < height; j++)
                {
                    cells.Add(new Vector2Int(x + i, y + j));
                }
            }

            return cells;
        }

        static HashSet<Vector2Int> Covered(IEnumerable<PaintLayout.Spot> spots)
        {
            var covered = new HashSet<Vector2Int>();

            foreach (var spot in spots)
            {
                for (var x = 0; x < spot.Size.x; x++)
                {
                    for (var y = 0; y < spot.Size.y; y++)
                    {
                        Assert.IsTrue(covered.Add(new Vector2Int(spot.Origin.x + x, spot.Origin.y + y)), "two spots overlap");
                    }
                }
            }

            return covered;
        }

        [Test]
        public void NineByNineCells_OfAOneCellPiece_GiveEightyOnePieces()
        {
            var spots = PaintLayout.Pack(Rect(0, 0, 9, 9), Vector2Int.one, 0, null);

            Assert.AreEqual(81, spots.Count);
        }

        [Test]
        public void ThirtySixByThirtySixCells_OfAFourCellTile_GiveEightyOneTiles()
        {
            var spots = PaintLayout.Pack(Rect(0, 0, 36, 36), new Vector2Int(4, 4), 0, null);

            Assert.AreEqual(81, spots.Count);
            Assert.AreEqual(36 * 36, Covered(spots).Count);
        }

        [Test]
        public void TenByTen_OfAFourByFour_GivesFour_AndTheLeftoverCellsStayEmpty()
        {
            var spots = PaintLayout.Pack(Rect(0, 0, 10, 10), new Vector2Int(4, 4), 0, null);

            Assert.AreEqual(4, spots.Count);

            var covered = Covered(spots);
            Assert.AreEqual(64, covered.Count);
            Assert.IsFalse(covered.Contains(new Vector2Int(9, 9)));
            Assert.IsFalse(covered.Contains(new Vector2Int(8, 0)));
        }

        [Test]
        public void ATurnedPiece_IsLaidOutByItsTurnedSize()
        {
            var turned = PlacementGrid.Rotated(new Vector2Int(2, 3), 1);
            Assert.AreEqual(new Vector2Int(3, 2), turned);

            var spots = PaintLayout.Pack(Rect(0, 0, 6, 4), turned, 1, null);

            Assert.AreEqual(4, spots.Count);
            Assert.IsTrue(spots.All(s => s.Size == new Vector2Int(3, 2) && s.Steps == 1));
        }

        [Test]
        public void BlockedCells_AreSkipped_AndPiecesPackAroundThem()
        {
            var blocked = new HashSet<Vector2Int> { new Vector2Int(0, 0), new Vector2Int(3, 1) };

            var spots = PaintLayout.Pack(Rect(0, 0, 4, 2), Vector2Int.one, 0, blocked.Contains);

            Assert.AreEqual(6, spots.Count);
            var covered = Covered(spots);
            Assert.IsFalse(covered.Contains(new Vector2Int(0, 0)));
            Assert.IsFalse(covered.Contains(new Vector2Int(3, 1)));

            // A two-cell piece moves along past the blocked cell rather than giving up on the row.
            var pairs = PaintLayout.Pack(Rect(0, 0, 5, 1), new Vector2Int(2, 1), 0, blocked.Contains);
            Assert.AreEqual(2, pairs.Count);
            Assert.AreEqual(new Vector2Int(1, 0), pairs[0].Origin);
            Assert.AreEqual(new Vector2Int(3, 0), pairs[1].Origin);
        }

        [Test]
        public void AnLShapedPatch_IsFilledOnlyWhereThePieceFits()
        {
            // A 4x2 bar with a 2x2 leg up from its left end.
            var cells = Rect(0, 0, 4, 2).Concat(Rect(0, 2, 2, 2)).ToList();

            var spots = PaintLayout.Pack(cells, new Vector2Int(2, 2), 0, null);

            Assert.AreEqual(3, spots.Count);
            Assert.AreEqual(12, Covered(spots).Count);
        }

        [Test]
        public void NothingPainted_PlacesNothing()
        {
            Assert.AreEqual(0, PaintLayout.Pack(null, Vector2Int.one, 0, null).Count);
            Assert.AreEqual(0, PaintLayout.Pack(new List<Vector2Int>(), Vector2Int.one, 0, null).Count);
            Assert.AreEqual(0, PaintLayout.Edge(null, new Vector2Int(4, 1), false, null).Count);
        }

        [Test]
        public void OnlyCellsOnTheViewedFloor_AreKept()
        {
            var ground = PlacementGrid.KeyFor(0, PlacementGrid.FloorLevel);
            var upstairs = PlacementGrid.KeyFor(1, PlacementGrid.FloorLevel);

            var cells = new List<Vector3Int>
            {
                new Vector3Int(0, 0, ground),
                new Vector3Int(1, 0, ground),
                new Vector3Int(0, 0, upstairs),
            };

            var kept = PaintLayout.OnFloor(cells, upstairs);

            Assert.AreEqual(1, kept.Count);
            Assert.AreEqual(Vector2Int.zero, kept[0]);
            Assert.AreEqual(2, PaintLayout.OnFloor(cells, ground).Count);
        }
    }
}
