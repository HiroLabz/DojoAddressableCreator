using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dojo.Game.Placement
{
    /// <summary>
    /// Where copies of one item go in a painted patch of cells: packed across it by the item's
    /// size (<see cref="Pack"/>), or, for walls, laid around its edge (<see cref="Edge"/>).
    /// </summary>
    /// <remarks>
    /// Pure arithmetic on grid cells, so it can be tested without a scene. The cells are the
    /// grid's own (x, y) on one floor; the caller puts the floor's key back on and does the
    /// placing. <c>blocked</c> says which cells may not be used - ground already laid, or a
    /// piece already standing there - and a spot needing any of them is skipped, never moved
    /// onto: what is already in the world is left exactly as it was.
    /// </remarks>
    public static class PaintLayout
    {
        /// <summary>One copy of the item: its lowest-corner cell, its turn, and the cells it covers.</summary>
        public struct Spot
        {
            /// <summary>Lowest-corner cell of the block.</summary>
            public Vector2Int Origin;

            /// <summary>Quarter turns, 0 to 3.</summary>
            public int Steps;

            /// <summary>The footprint as turned, in cells.</summary>
            public Vector2Int Size;

            public Spot(Vector2Int origin, int steps, Vector2Int size)
            {
                Origin = origin;
                Steps = steps;
                Size = size;
            }
        }

        /// <summary>
        /// Packs the item across the painted cells, row by row from the lowest corner. Each free
        /// cell is tried as a corner, and the item goes there when every cell it would cover is
        /// painted, not used yet and not blocked. Cells too few for a whole item stay empty.
        /// </summary>
        /// <param name="cells">The painted cells. Duplicates are ignored.</param>
        /// <param name="rotatedFootprint">The item's size as it is turned for this fill.</param>
        /// <param name="steps">The turn, carried onto every spot.</param>
        /// <param name="blocked">Cells that may not be used. Null blocks nothing.</param>
        public static List<Spot> Pack(IEnumerable<Vector2Int> cells, Vector2Int rotatedFootprint, int steps,
            Func<Vector2Int, bool> blocked)
        {
            var spots = new List<Spot>();
            var painted = ToSet(cells);

            if (painted.Count == 0 || rotatedFootprint.x < 1 || rotatedFootprint.y < 1)
            {
                return spots;
            }

            var used = new HashSet<Vector2Int>();

            foreach (var cell in Sorted(painted))
            {
                if (used.Contains(cell))
                {
                    continue;
                }

                if (Fits(cell, rotatedFootprint, painted, used, blocked))
                {
                    Use(cell, rotatedFootprint, used);
                    spots.Add(new Spot(cell, PlacementGrid.Normalise(steps), rotatedFootprint));
                }
            }

            return spots;
        }

        /// <summary>
        /// Lays walls around the edge of the painted cells, not across the inside. The south and
        /// north edges go first and keep the corners; the west and east edges fill what is left
        /// between them. Along each edge a wall is tried at every cell and laid where it fits, so
        /// walls pack around anything in the way.
        /// </summary>
        /// <param name="footprint">The wall's own size, unturned. Its long side runs along the edge.</param>
        /// <param name="flip">Turns every wall half round, so the other face points inward.</param>
        public static List<Spot> Edge(IEnumerable<Vector2Int> cells, Vector2Int footprint, bool flip,
            Func<Vector2Int, bool> blocked)
        {
            var spots = new List<Spot>();
            var painted = ToSet(cells);

            if (painted.Count == 0 || footprint.x < 1 || footprint.y < 1)
            {
                return spots;
            }

            var length = Mathf.Max(footprint.x, footprint.y);
            var thickness = Mathf.Min(footprint.x, footprint.y);
            var alongX = footprint.x >= footprint.y;
            var extra = flip ? 2 : 0;

            var south = PlacementGrid.Normalise((alongX ? 0 : 1) + extra);
            var north = PlacementGrid.Normalise(south + 2);
            var west = PlacementGrid.Normalise((alongX ? 1 : 0) + extra);
            var east = PlacementGrid.Normalise(west + 2);

            var across = new Vector2Int(length, thickness);
            var upright = new Vector2Int(thickness, length);
            var used = new HashSet<Vector2Int>();

            // South: painted cells with nothing painted below them, in runs along each row.
            foreach (var run in Runs(painted, c => !painted.Contains(new Vector2Int(c.x, c.y - 1)), true))
            {
                LayAlong(run, true, across, 0, south, painted, used, blocked, spots);
            }

            // North: nothing painted above, the wall reaching down into the patch.
            foreach (var run in Runs(painted, c => !painted.Contains(new Vector2Int(c.x, c.y + 1)), true))
            {
                LayAlong(run, true, across, -(thickness - 1), north, painted, used, blocked, spots);
            }

            // West and east: only what the south and north walls left, which is why they come second.
            foreach (var run in Runs(painted, c => !used.Contains(c) && !painted.Contains(new Vector2Int(c.x - 1, c.y)), false))
            {
                LayAlong(run, false, upright, 0, west, painted, used, blocked, spots);
            }

            foreach (var run in Runs(painted, c => !used.Contains(c) && !painted.Contains(new Vector2Int(c.x + 1, c.y)), false))
            {
                LayAlong(run, false, upright, -(thickness - 1), east, painted, used, blocked, spots);
            }

            return spots;
        }

        /// <summary>
        /// The cells on one floor, by its storey key, with the key taken off. Cells keyed to any
        /// other floor are dropped: a fill only ever reaches the floor being viewed.
        /// </summary>
        public static List<Vector2Int> OnFloor(IEnumerable<Vector3Int> cells, int key)
        {
            var kept = new List<Vector2Int>();

            if (cells == null)
            {
                return kept;
            }

            foreach (var cell in cells)
            {
                if (cell.z == key)
                {
                    kept.Add(new Vector2Int(cell.x, cell.y));
                }
            }

            return kept;
        }

        // ── Helpers ───────────────────────────────────────────────────────────────────────

        static HashSet<Vector2Int> ToSet(IEnumerable<Vector2Int> cells)
        {
            return cells != null ? new HashSet<Vector2Int>(cells) : new HashSet<Vector2Int>();
        }

        /// <summary>Row by row from the bottom, left to right: the same order every time.</summary>
        static List<Vector2Int> Sorted(IEnumerable<Vector2Int> cells)
        {
            var list = new List<Vector2Int>(cells);
            list.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return list;
        }

        static bool Fits(Vector2Int origin, Vector2Int size, HashSet<Vector2Int> painted, HashSet<Vector2Int> used,
            Func<Vector2Int, bool> blocked)
        {
            for (var x = 0; x < size.x; x++)
            {
                for (var y = 0; y < size.y; y++)
                {
                    var cell = new Vector2Int(origin.x + x, origin.y + y);

                    if (!painted.Contains(cell) || used.Contains(cell) || (blocked != null && blocked(cell)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        static void Use(Vector2Int origin, Vector2Int size, HashSet<Vector2Int> used)
        {
            for (var x = 0; x < size.x; x++)
            {
                for (var y = 0; y < size.y; y++)
                {
                    used.Add(new Vector2Int(origin.x + x, origin.y + y));
                }
            }
        }

        /// <summary>
        /// The cells passing <paramref name="edge"/>, grouped into runs of neighbours: along rows
        /// when <paramref name="rows"/> is true, else down columns. Each run is in order.
        /// </summary>
        static List<List<Vector2Int>> Runs(HashSet<Vector2Int> painted, Func<Vector2Int, bool> edge, bool rows)
        {
            var picked = new List<Vector2Int>();

            foreach (var cell in painted)
            {
                if (edge(cell))
                {
                    picked.Add(cell);
                }
            }

            picked.Sort((a, b) => rows
                ? (a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x))
                : (a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)));

            var runs = new List<List<Vector2Int>>();
            List<Vector2Int> current = null;

            foreach (var cell in picked)
            {
                var follows = current != null && (rows
                    ? cell.y == current[current.Count - 1].y && cell.x == current[current.Count - 1].x + 1
                    : cell.x == current[current.Count - 1].x && cell.y == current[current.Count - 1].y + 1);

                if (!follows)
                {
                    current = new List<Vector2Int>();
                    runs.Add(current);
                }

                current.Add(cell);
            }

            return runs;
        }

        /// <summary>
        /// Walls along one run: tried at each cell of it in turn, laid where the whole wall fits,
        /// and the next one tried just past it. <paramref name="inward"/> moves the wall's corner
        /// across the run, so a north or east wall reaches back into the patch rather than out of it.
        /// </summary>
        static void LayAlong(List<Vector2Int> run, bool rows, Vector2Int size, int inward, int steps,
            HashSet<Vector2Int> painted, HashSet<Vector2Int> used, Func<Vector2Int, bool> blocked, List<Spot> spots)
        {
            var length = rows ? size.x : size.y;
            var i = 0;

            while (i + length <= run.Count)
            {
                var start = run[i];
                var origin = rows ? new Vector2Int(start.x, start.y + inward) : new Vector2Int(start.x + inward, start.y);

                if (Fits(origin, size, painted, used, blocked))
                {
                    Use(origin, size, used);
                    spots.Add(new Spot(origin, steps, size));
                    i += length;
                }
                else
                {
                    i++;
                }
            }
        }
    }
}
