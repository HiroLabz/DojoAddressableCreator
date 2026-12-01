using System.Collections.Generic;
using System.Reflection;
using Dojo.Framework.Events;
using Dojo.Framework.Inventory;
using Dojo.Game.Placement;
using Dojo.Game.UI;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// PAINT in the inventory (ClickUp 14ze67xgq25): which tabs paint, what the brush does with the
    /// buttons in a fill, and the controls line for it.
    /// </summary>
    /// <remarks>
    /// A real <see cref="PlacementController"/> with no grid or placement service. The game's
    /// room-editor tests are left out: the creator's room editor swaps the world rather than
    /// pointing placement at a space of its own, so there is no guard here to test.
    /// </remarks>
    public sealed class InventoryPainterTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        EventHub hub;
        WorldRoot world;
        PlacementController placement;
        AreaPainter brush;
        InventoryPainter paint;

        [SetUp]
        public void SetUp()
        {
            hub = new EventHub();
            world = Make("DynamicWorld").AddComponent<WorldRoot>();

            placement = Make("Placement").AddComponent<PlacementController>();
            placement.Construct(null, world, null, null, hub, null);

            brush = Make("Painter").AddComponent<AreaPainter>();

            // Awake does not run outside Play: hand it the placement it would find beside it.
            typeof(AreaPainter).GetField("placement", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(brush, placement);

            paint = new InventoryPainter(placement, null, brush, null, hub, null, world);
        }

        [TearDown]
        public void TearDown()
        {
            paint.Dispose();

            foreach (var thing in made)
            {
                if (thing != null)
                {
                    Object.DestroyImmediate(thing);
                }
            }

            made.Clear();
            hub.Dispose();
        }

        GameObject Make(string name)
        {
            var thing = new GameObject(name);
            made.Add(thing);
            return thing;
        }

        [TestCase(ItemCategories.Floors)]
        [TestCase(ItemCategories.Walls)]
        [TestCase(ItemCategories.Tables)]
        [TestCase(ItemCategories.Drawers)]
        [TestCase(ItemCategories.Appliances)]
        [TestCase(ItemCategories.Furnitures)]
        [TestCase(ItemCategories.Others)]
        [TestCase("WALLS")]
        public void TheSevenItemTabs_Paint(string category)
        {
            Assert.IsTrue(InventoryPainter.Paints(category));
        }

        [TestCase("you")]
        [TestCase("agents")]
        [TestCase("areas")]
        [TestCase("departments")]
        [TestCase("rooms")]
        [TestCase("")]
        [TestCase(null)]
        public void TheOtherTabs_DoNotPaint(string category)
        {
            Assert.IsFalse(InventoryPainter.Paints(category));
        }

        [Test]
        public void InAFill_TheRightButtonCancels_ButAnAreaStillCommitsOnIt()
        {
            Assert.IsFalse(AreaPainter.RightClickCancels(null), "an area session commits on the right button");
            Assert.IsFalse(AreaPainter.RightClickCancels(new AreaPaintOptions()));
            Assert.IsTrue(AreaPainter.RightClickCancels(new AreaPaintOptions { ReleaseFills = true }));
        }

        [Test]
        public void LettingGo_FillsOnlyInAFill_AndOnlyAfterAStrokeOnTheWorld()
        {
            var fill = new AreaPaintOptions { ReleaseFills = true };

            Assert.IsTrue(AreaPainter.ReleaseFills(fill, true));
            Assert.IsFalse(AreaPainter.ReleaseFills(fill, false), "the tile click that chose the item fills nothing");
            Assert.IsFalse(AreaPainter.ReleaseFills(null, true), "an area keeps painting until the right button");
        }

        [Test]
        public void AFill_NeedsGround_UnlessToldOtherwise()
        {
            Assert.IsTrue(new AreaPaintOptions().NeedsGround);
        }

        [Test]
        public void PaintMode_TurnsOnAndOff_AndIsOffered()
        {
            string problem;

            Assert.IsTrue(paint.Available);
            Assert.IsTrue(paint.Toggle(out problem));
            Assert.IsTrue(paint.PaintMode);
            Assert.IsTrue(paint.Toggle(out problem));
            Assert.IsFalse(paint.PaintMode);
        }

        [Test]
        public void AClickWithPaintOff_ChoosesNothing()
        {
            string problem;

            Assert.IsFalse(paint.Select(null, "desk", "default/desk", "Desk", out problem));
            StringAssert.Contains("PAINT", problem);
        }

        [Test]
        public void TheControlsLine_HasItsOwnLineForAFill()
        {
            Assert.AreEqual(ControlsHint.Context.Filling, ControlsHint.Pick(true, false, true, true));
            Assert.AreEqual(ControlsHint.Context.Painting, ControlsHint.Pick(true, false, true));
            Assert.AreEqual(ControlsHint.Context.Play, ControlsHint.Pick(false, false, true, true));
        }
    }
}
