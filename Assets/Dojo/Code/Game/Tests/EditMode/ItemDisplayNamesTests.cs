using Dojo.Game.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Dojo.Game.Tests.EditMode
{
    /// <summary>
    /// ItemDisplayNames keeps a typed name per 3D item of one pack across scans, matched on the
    /// prefab's GUID; every folder in Assets/Process is a pack with its own asset
    /// (ClickUp 14ze67xh8wj).
    /// </summary>
    public sealed class ItemDisplayNamesTests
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
        static ItemDisplayNames.Found Desk => new ItemDisplayNames.Found("guid-desk", "default_desk");
        static ItemDisplayNames.Found Berry => new ItemDisplayNames.Found("guid-berry", "berry_sofa");

        [Test]
        public void AScan_ListsEveryItem_WithAnEmptyDisplayName()
        {
            var result = names.Merge(new[] { Desk, Berry, Chair });

            Assert.That(result.Added, Is.EqualTo(3));
            Assert.That(result.Unnamed, Is.EqualTo(3));
            Assert.That(names.Entries.Count, Is.EqualTo(3));

            foreach (var entry in names.Entries)
            {
                Assert.That(entry.displayName, Is.Empty, entry.prefabName + " starts unnamed: names are typed, not made up");
            }
        }

        [Test]
        public void TheList_IsByPrefabName()
        {
            names.Merge(new[] { Desk, Berry, Chair });

            Assert.That(names.Entries[0].prefabName, Is.EqualTo("berry_sofa"));
            Assert.That(names.Entries[1].prefabName, Is.EqualTo("default_chair_red"));
            Assert.That(names.Entries[2].prefabName, Is.EqualTo("default_desk"));
        }

        [Test]
        public void ATypedName_SurvivesAnotherScan()
        {
            names.Merge(new[] { Chair, Desk });
            names.Find("guid-chair").displayName = "Red Chair";

            var result = names.Merge(new[] { Chair, Desk });

            Assert.That(names.DisplayNameFor("guid-chair"), Is.EqualTo("Red Chair"));
            Assert.That(result.Added, Is.Zero);
            Assert.That(result.Unnamed, Is.EqualTo(1));
        }

        [Test]
        public void ATypedName_FollowsItsPrefab_WhenTheFileIsRenamed()
        {
            names.Merge(new[] { Chair });
            names.Find("guid-chair").displayName = "Red Chair";

            var result = names.Merge(new[] { new ItemDisplayNames.Found("guid-chair", "default_chair_crimson") });

            Assert.That(result.Renamed, Is.EqualTo(1));
            Assert.That(names.Find("guid-chair").prefabName, Is.EqualTo("default_chair_crimson"));
            Assert.That(names.DisplayNameFor("guid-chair"), Is.EqualTo("Red Chair"));
        }

        [Test]
        public void AnItemTakenOutOfTheFolder_IsFlagged_NotForgotten()
        {
            names.Merge(new[] { Chair, Desk });
            names.Find("guid-desk").displayName = "Desk";

            var result = names.Merge(new[] { Chair });

            Assert.That(result.Missing, Is.EqualTo(1));
            Assert.IsTrue(names.Find("guid-desk").missing);
            Assert.That(names.DisplayNameFor("guid-desk"), Is.EqualTo("Desk"), "the typed name is kept in case it comes back");

            names.Merge(new[] { Chair, Desk });
            Assert.IsFalse(names.Find("guid-desk").missing, "back in the folder, back in the list");
        }

        [Test]
        public void RemoveMissing_TakesOutOnlyTheMissing()
        {
            names.Merge(new[] { Chair, Desk });
            names.Merge(new[] { Chair });

            Assert.That(names.RemoveMissing(), Is.EqualTo(1));
            Assert.That(names.Entries.Count, Is.EqualTo(1));
            Assert.That(names.Entries[0].prefabGuid, Is.EqualTo("guid-chair"));
        }

        [Test]
        public void ADisplayName_IsGivenTrimmed_AndEmptyForNoneOrUnknown()
        {
            names.Merge(new[] { Chair, Desk });
            names.Find("guid-chair").displayName = "  Red Chair ";
            names.Find("guid-desk").displayName = "   ";

            Assert.That(names.DisplayNameFor("guid-chair"), Is.EqualTo("Red Chair"));
            Assert.That(names.DisplayNameFor("guid-desk"), Is.Empty);
            Assert.That(names.DisplayNameFor("guid-nobody"), Is.Empty);
            Assert.That(names.DisplayNameFor(null), Is.Empty);
        }

        [Test]
        public void EveryFolderInTheProcessFolder_IsAPack()
        {
            var packs = ItemDisplayNames.Packs();

            Assert.That(packs, Does.Contain("default"));
            Assert.That(packs, Does.Contain("strawberry"));
        }

        [TestCase("default")]
        [TestCase("strawberry")]
        public void EachPack_HasItsOwnAsset_ListingOnlyItsOwnPrefabs(string pack)
        {
            Assert.That(ItemDisplayNames.AssetPathFor(pack), Is.EqualTo("Assets/Dojo/ScriptableObject/ItemDisplayNames_" + pack + ".asset"));

            var found = ItemDisplayNames.FindPrefabs(pack);
            Assert.That(found.Count, Is.GreaterThan(0), pack + " has prefabs");

            foreach (var prefab in found)
            {
                Assert.That(UnityEditor.AssetDatabase.GUIDToAssetPath(prefab.Guid), Does.StartWith("Assets/Process/" + pack + "/Prefabs/"),
                    prefab.Name + " is in " + pack + "'s own folder");
            }
        }

        [Test]
        public void AScan_ListsOnlyThePacksOwnPrefabs()
        {
            names.Pack = "strawberry";
            names.Merge(ItemDisplayNames.FindPrefabs(names.Pack));

            Assert.That(names.Entries.Count, Is.EqualTo(ItemDisplayNames.FindPrefabs("strawberry").Count));
            foreach (var entry in names.Entries)
            {
                Assert.That(UnityEditor.AssetDatabase.GUIDToAssetPath(entry.prefabGuid), Does.StartWith("Assets/Process/strawberry/"));
            }
        }
    }
}
