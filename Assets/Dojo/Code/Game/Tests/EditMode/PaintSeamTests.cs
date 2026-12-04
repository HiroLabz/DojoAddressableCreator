using Dojo.Game.Placement;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// Painted floor tiles meet edge to edge (Bob's review of #256): the 4.89m office slab has a
    /// 20-cell (5m) footprint, and placing each copy at the grid's centre left an 11cm seam.
    /// </summary>
    public sealed class PaintSeamTests
    {
        static readonly Vector3 Across = new Vector3(5f, 0f, 0f);
        static readonly Vector3 Down = new Vector3(0f, 0f, 5f);

        [Test]
        public void TheOfficeSlab_IsSpacedByItsOwnWidth()
        {
            var third = InventoryPainter.EdgeToEdge(Vector3.zero, Across, Down, 2, 0, 4.89f, 4.89f);
            Assert.AreEqual(9.78f, third.x, 0.0001f, "two slabs on, not 10m");
            Assert.AreEqual(0f, third.z, 0.0001f);

            var corner = InventoryPainter.EdgeToEdge(Vector3.zero, Across, Down, 1, 1, 4.89f, 4.89f);
            Assert.AreEqual(new Vector3(4.89f, 0f, 4.89f), corner);
        }

        [Test]
        public void TheFirstTile_StaysOnTheGrid()
        {
            var anchor = new Vector3(1.5f, 0f, -2.5f);
            Assert.AreEqual(anchor, InventoryPainter.EdgeToEdge(anchor, Across, Down, 0, 0, 4.89f, 4.89f));
        }

        [Test]
        public void ASlabThatFillsItsCells_KeepsTheGridSpacing()
        {
            Assert.AreEqual(new Vector3(10f, 0f, 0f), InventoryPainter.EdgeToEdge(Vector3.zero, Across, Down, 2, 0, 5f, 5f));
        }

        [Test]
        public void NeverWiderThanTheGridStep()
        {
            // A slab a hair over its cells (float error) must not push tiles over each other's footprints.
            Assert.AreEqual(new Vector3(10f, 0f, 0f), InventoryPainter.EdgeToEdge(Vector3.zero, Across, Down, 2, 0, 5.01f, 5.01f));
        }

        [Test]
        public void TheCount_SaysWhenABoxIsOverTheLimit()
        {
            Assert.AreEqual("Choose an item", Dojo.Game.UI.InventoryHud.PieceCountText(-1));
            Assert.AreEqual("1 piece", Dojo.Game.UI.InventoryHud.PieceCountText(1));
            Assert.AreEqual("500 pieces", Dojo.Game.UI.InventoryHud.PieceCountText(500));
            Assert.AreEqual("first 500 of 676", Dojo.Game.UI.InventoryHud.PieceCountText(676));
        }

        [Test]
        public void AnOblongSlab_UsesTheSideAlongEachStep()
        {
            // A 4.8 x 2.4 slab on 5m x 2.5m footprints.
            var p = InventoryPainter.EdgeToEdge(Vector3.zero, Across, new Vector3(0f, 0f, 2.5f), 1, 1, 4.8f, 2.4f);
            Assert.AreEqual(4.8f, p.x, 0.0001f);
            Assert.AreEqual(2.4f, p.z, 0.0001f);
        }
    }
}
