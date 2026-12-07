using Dojo.Framework.Inventory;
using Dojo.Game.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// Every item in a pack says whether it may be stacked: an "Is Stackable" box per item in
    /// ItemDisplayNames, ticked for a newly scanned item, written into the pack's items.json as
    /// isStackable (ClickUp 14ze67xhw9b).
    /// </summary>
    public sealed class ItemStackableTests
    {
        ItemDisplayNames names;

        [SetUp]
        public void SetUp()
        {
            names = ScriptableObject.CreateInstance<ItemDisplayNames>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(names);
        }

        static ItemDisplayNames.Found Chair => new ItemDisplayNames.Found("guid-chair", "default_chair_red");
        static ItemDisplayNames.Found Rug => new ItemDisplayNames.Found("guid-rug", "default_rug");

        [Test]
        public void ANewlyScannedItem_StartsStackable()
        {
            names.Merge(new[] { Chair, Rug });

            foreach (var entry in names.Entries)
            {
                Assert.IsTrue(entry.isStackable, entry.prefabName + " starts ticked");
            }
        }

        [Test]
        public void AnUntickedBox_SurvivesAnotherScan_AndARename()
        {
            names.Merge(new[] { Chair, Rug });
            names.Find("guid-rug").isStackable = false;

            names.Merge(new[] { Chair, new ItemDisplayNames.Found("guid-rug", "default_rug_round") });

            Assert.IsFalse(names.IsStackableFor("guid-rug"));
            Assert.IsTrue(names.IsStackableFor("guid-chair"));
        }

        [Test]
        public void TheGenerator_WritesTheBox_AndStackableWhenThereIsNothingToGoOn()
        {
            names.Merge(new[] { Chair, Rug });
            names.Find("guid-rug").isStackable = false;

            Assert.IsTrue(AddressableGenerator.StackableIn(names, "guid-chair"));
            Assert.IsFalse(AddressableGenerator.StackableIn(names, "guid-rug"));
            Assert.IsTrue(AddressableGenerator.StackableIn(names, "guid-never-scanned"), "an item never scanned");
            Assert.IsTrue(AddressableGenerator.StackableIn(null, "guid-rug"), "a pack with no ItemDisplayNames asset");
        }

        [Test]
        public void ItemsJson_CarriesIsStackable_ForEveryItem_AndKeepsTheRest()
        {
            var manifest = new PackManifest
            {
                pack = "default",
                version = 1,
                items = new[]
                {
                    new ItemDefinition { id = "default.chair", category = "furnitures", name = "default_chair_red", displayName = "Red Chair", isStackable = true },
                    new ItemDefinition { id = "default.rug", category = "floors", name = "default_rug", displayName = "Rug", isStackable = false },
                },
            };

            var json = JsonUtility.ToJson(manifest, true);

            Assert.That(json, Does.Contain("\"isStackable\": true"));
            Assert.That(json, Does.Contain("\"isStackable\": false"));
            Assert.That(json, Does.Contain("\"displayName\": \"Red Chair\""));

            var back = PackManifest.Parse(json);
            Assert.IsTrue(back.items[0].isStackable);
            Assert.IsFalse(back.items[1].isStackable);
            Assert.That(back.items[1].displayName, Is.EqualTo("Rug"));
            Assert.That(back.items[1].category, Is.EqualTo("floors"));
        }

        [Test]
        public void AnItemsJsonFromBeforeTheField_ReadsAsStackable()
        {
            const string old = "{\"pack\":\"default\",\"version\":1,\"items\":[{\"id\":\"default.chair\",\"category\":\"furnitures\",\"name\":\"default_chair_red\",\"displayName\":\"Red Chair\"}]}";

            var manifest = PackManifest.Parse(old);

            Assert.IsTrue(manifest.items[0].isStackable, "no field: behaves as before, stacking left to the game");
        }

        [TestCase("default")]
        [TestCase("strawberry")]
        public void EveryItemInThePacksAsset_HasTheBoxSaved(string pack)
        {
            // Saved per entry, not left to a default, so what is in the file is what gets written.
            var text = System.IO.File.ReadAllText(ItemDisplayNames.AssetPathFor(pack));

            var entries = System.Text.RegularExpressions.Regex.Matches(text, @"^\s*- prefabGuid:", System.Text.RegularExpressions.RegexOptions.Multiline).Count;
            var boxes = System.Text.RegularExpressions.Regex.Matches(text, @"^\s*isStackable: [01]\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Count;

            Assert.That(entries, Is.GreaterThan(0), pack + " lists items");
            Assert.That(boxes, Is.EqualTo(entries), pack + ": every item has Is Stackable saved");
        }
    }
}
