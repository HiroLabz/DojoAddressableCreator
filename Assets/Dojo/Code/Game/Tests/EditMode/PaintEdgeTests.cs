using System.Collections.Generic;
using System.Linq;
using Dojo.Game.Placement;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// PAINT in the inventory (ClickUp 14ze67xgq25): walls go around the edge of the painted patch,
    /// not across the inside.
    /// </summary>
    public sealed class PaintEdgeTests
    {
        static readonly Vector2Int Wall = new Vector2Int(4, 1);

        static List<Vector2Int> Rect(int width, int height)
        {
            var cells = new List<Vector2Int>();

            for (var x = 0; x < width; x++)
            {
                for (var y = 0; y < height; y++)
                {
                    cells.Add(new Vector2Int(x, y));
                }
            }

            return cells;
        }

        [Test]
        public void ATwelveByEightPatch_GetsThreeWallsSouthAndNorth_AndOneEachWestAndEast()
        {
            var spots = PaintLayout.Edge(Rect(12, 8), Wall, false, null);

            Assert.AreEqual(8, spots.Count);
            Assert.AreEqual(3, spots.Count(s => s.Origin.y == 0 && s.Size == new Vector2Int(4, 1)));
            Assert.AreEqual(3, spots.Count(s => s.Origin.y == 7 && s.Size == new Vector2Int(4, 1)));
            Assert.AreEqual(1, spots.Count(s => s.Origin.x == 0 && s.Size == new Vector2Int(1, 4)));
            Assert.AreEqual(1, spots.Count(s => s.Origin.x == 11 && s.Size == new Vector2Int(1, 4)));

            // Nothing inside.
            Assert.IsTrue(spots.All(s => s.Origin.y == 0 || s.Origin.y == 7 || s.Origin.x == 0 || s.Origin.x == 11));
        }

        [Test]
        public void TheCorners_BelongToTheSouthAndNorthWalls()
        {
            var spots = PaintLayout.Edge(Rect(12, 8), Wall, false, null);

            var south = spots.First(s => s.Origin == new Vector2Int(0, 0));
            Assert.AreEqual(new Vector2Int(4, 1), south.Size);

            var north = spots.First(s => s.Origin == new Vector2Int(0, 7));
            Assert.AreEqual(new Vector2Int(4, 1), north.Size);

            // The west wall starts above the south-west corner.
            Assert.AreEqual(new Vector2Int(0, 1), spots.First(s => s.Size == new Vector2Int(1, 4) && s.Origin.x == 0).Origin);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EachSide_IsTurnedToRunAlongIt_AndTheFarSidesFaceBack(bool flip)
        {
            var spots = PaintLayout.Edge(Rect(12, 8), Wall, flip, null);
            var extra = flip ? 2 : 0;

            var south = spots.First(s => s.Origin.y == 0).Steps;
            var north = spots.First(s => s.Origin.y == 7).Steps;
            var west = spots.First(s => s.Origin.x == 0 && s.Size.y == 4).Steps;
            var east = spots.First(s => s.Origin.x == 11 && s.Size.y == 4).Steps;

            Assert.AreEqual(PlacementGrid.Normalise(0 + extra), south);
            Assert.AreEqual(PlacementGrid.Normalise(south + 2), north);
            Assert.AreEqual(PlacementGrid.Normalise(1 + extra), west);
            Assert.AreEqual(PlacementGrid.Normalise(west + 2), east);
        }

        [Test]
        public void AWallAuthoredAlongItsDepth_IsTurnedTheOtherWay()
        {
            var spots = PaintLayout.Edge(Rect(12, 8), new Vector2Int(1, 4), false, null);

            Assert.AreEqual(1, spots.First(s => s.Origin.y == 0).Steps);
            Assert.AreEqual(0, spots.First(s => s.Origin.x == 0 && s.Size.y == 4).Steps);
        }

        [Test]
        public void AOneCellStrip_GetsASingleRowOfWalls()
        {
            var cells = Rect(12, 1);

            var spots = PaintLayout.Edge(cells, Wall, false, null);

            Assert.AreEqual(3, spots.Count);
            Assert.IsTrue(spots.All(s => s.Origin.y == 0));
        }

        [Test]
        public void ATakenSlotOnTheEdge_IsSkipped()
        {
            var blocked = new HashSet<Vector2Int> { new Vector2Int(5, 0) };

            var spots = PaintLayout.Edge(Rect(12, 8), Wall, false, blocked.Contains);
            var south = spots.Where(s => s.Origin.y == 0 && s.Size == Wall).ToList();

            Assert.AreEqual(2, south.Count);
            Assert.IsTrue(south.All(s => s.Origin.x + s.Size.x - 1 < 5 || s.Origin.x > 5));
        }
    }
}
