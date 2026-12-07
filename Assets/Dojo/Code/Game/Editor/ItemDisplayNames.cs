using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Dojo.Game.Editor
{
    /// <summary>
    /// The name the player sees for every 3D item in one pack, typed by hand. The Addressable
    /// Generator writes it into that pack's <c>items.json</c> as <c>displayName</c>, and the game
    /// shows it in place of the prefab's name (ClickUp 14ze67xh8wj). Each item also says whether
    /// it may be stacked, written as <c>isStackable</c> (ClickUp 14ze67xhw9b).
    /// </summary>
    /// <remarks>
    /// One asset per pack, one pack per folder in <c>Assets/Process</c>:
    /// <c>Assets/Dojo/ScriptableObject/ItemDisplayNames_default.asset</c> for
    /// <c>Assets/Process/default</c>, and so on. <see cref="Scan"/> lists what is in the pack's
    /// <c>Prefabs</c> folder - the same prefabs a pack run renders - and keeps what has been typed:
    /// an entry is matched to its prefab by GUID, so renaming the prefab file keeps its display
    /// name, and a prefab taken out of the folder is flagged rather than forgotten, in case it
    /// comes back.
    /// <para>
    /// Editor-only. The game never reads these assets: the names travel inside the packs' own
    /// manifests, which the game already loads.
    /// </para>
    /// </remarks>
    public sealed class ItemDisplayNames : ScriptableObject
    {
        /// <summary>The folder the assets live in, one per pack.</summary>
        public const string AssetFolder = "Assets/Dojo/ScriptableObject";

        /// <summary>The folder holding one folder per pack, as the Addressable Builder reads it.</summary>
        public const string ProcessRoot = "Assets/Process";

        /// <summary>The folder inside a pack holding its 3D items.</summary>
        const string PrefabsFolderName = "Prefabs";

        /// <summary>The folder inside a pack the generator renders the item pictures into.</summary>
        const string ThumbnailsFolderName = "Thumbnails";

        /// <summary>One 3D item and the name typed for it.</summary>
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("The prefab's GUID. What the entry is matched on, so a renamed prefab keeps its name.")]
            public string prefabGuid;

            [Tooltip("The prefab's file name when it was last scanned. Shown, not edited.")]
            public string prefabName;

            [Tooltip("What the player sees, e.g. 'Red Chair'. Empty shows the prefab's name.")]
            public string displayName;

            [Tooltip("The item may stand on other furniture (the game decides by size). Off: never stacked. "
                + "Written into the pack's items.json as isStackable.")]
            public bool isStackable = true;

            [Tooltip("The prefab was not in the pack's Prefabs folder at the last scan.")]
            public bool missing;
        }

        /// <summary>A prefab found by a scan.</summary>
        public struct Found
        {
            public string Guid;
            public string Name;

            public Found(string guid, string name)
            {
                Guid = guid;
                Name = name;
            }
        }

        /// <summary>What a scan changed.</summary>
        public struct ScanResult
        {
            public int Total;
            public int Added;
            public int Renamed;
            public int Missing;
            public int Unnamed;

            public override string ToString()
            {
                return Total + " item(s): " + Added + " new, " + Renamed + " renamed, " + Missing
                    + " missing from the folder, " + Unnamed + " without a display name";
            }
        }

        [Tooltip("The pack this asset names: the folder's name in Assets/Process, e.g. 'default'.")]
        [SerializeField] string pack;

        [SerializeField] List<Entry> entries = new List<Entry>();

        /// <summary>The pack this asset names, e.g. <c>default</c>.</summary>
        public string Pack
        {
            get => pack;
            set => pack = value;
        }

        /// <summary>Every item, by prefab name.</summary>
        public IReadOnlyList<Entry> Entries => entries;

        /// <summary>The pack's own folder of 3D items.</summary>
        public string PrefabFolder => PrefabFolderOf(pack);

        /// <summary>Where the asset for <paramref name="packName"/> lives.</summary>
        public static string AssetPathFor(string packName) => AssetFolder + "/ItemDisplayNames_" + packName + ".asset";

        /// <summary>The folder of 3D items for <paramref name="packName"/>.</summary>
        public static string PrefabFolderOf(string packName) => ProcessRoot + "/" + packName + "/" + PrefabsFolderName;

        /// <summary>The display name typed for a prefab, trimmed; empty when there is none.</summary>
        public string DisplayNameFor(string prefabGuid)
        {
            var entry = Find(prefabGuid);
            return entry != null && !string.IsNullOrWhiteSpace(entry.displayName) ? entry.displayName.Trim() : string.Empty;
        }

        /// <summary>
        /// Whether the item may be stacked (ClickUp 14ze67xhw9b). An item never scanned counts as
        /// stackable, the same as a new scan starts it.
        /// </summary>
        public bool IsStackableFor(string prefabGuid)
        {
            var entry = Find(prefabGuid);
            return entry == null || entry.isStackable;
        }

        /// <summary>The entry for a prefab, or null when it has never been scanned.</summary>
        public Entry Find(string prefabGuid)
        {
            if (string.IsNullOrEmpty(prefabGuid))
            {
                return null;
            }

            foreach (var entry in entries)
            {
                if (entry != null && entry.prefabGuid == prefabGuid)
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>
        /// Lists every prefab in the pack's <c>Prefabs</c> folder, adding new ones with an empty
        /// display name and flagging the ones no longer there. Typed names are never touched.
        /// </summary>
        public ScanResult Scan()
        {
            Undo.RecordObject(this, "Scan Item Display Names");
            var result = Merge(FindPrefabs(pack));
            EditorUtility.SetDirty(this);
            return result;
        }

        /// <summary>
        /// Brings the list in line with <paramref name="found"/>: the scan itself, without the
        /// AssetDatabase, so it can be tested on its own.
        /// </summary>
        public ScanResult Merge(IEnumerable<Found> found)
        {
            var result = new ScanResult();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            entries.RemoveAll(e => e == null || string.IsNullOrEmpty(e.prefabGuid));

            foreach (var prefab in found)
            {
                if (string.IsNullOrEmpty(prefab.Guid) || !seen.Add(prefab.Guid))
                {
                    continue;
                }

                var entry = Find(prefab.Guid);
                if (entry == null)
                {
                    entries.Add(new Entry { prefabGuid = prefab.Guid, prefabName = prefab.Name, displayName = string.Empty, isStackable = true });
                    result.Added++;
                    continue;
                }

                if (!string.Equals(entry.prefabName, prefab.Name, StringComparison.Ordinal))
                {
                    result.Renamed++;
                }

                entry.prefabName = prefab.Name;
                entry.missing = false;
            }

            foreach (var entry in entries)
            {
                entry.missing = !seen.Contains(entry.prefabGuid);
                if (entry.missing) result.Missing++;
                if (!entry.missing && string.IsNullOrWhiteSpace(entry.displayName)) result.Unnamed++;
            }

            entries.Sort((a, b) => string.CompareOrdinal(a.prefabName, b.prefabName));

            result.Total = entries.Count;
            return result;
        }

        /// <summary>Takes out every entry whose prefab was missing at the last scan.</summary>
        public int RemoveMissing()
        {
            Undo.RecordObject(this, "Remove Missing Item Display Names");
            var removed = entries.RemoveAll(e => e != null && e.missing);
            EditorUtility.SetDirty(this);
            return removed;
        }

        /// <summary>The picture the generator rendered for an item: the same one the inventory shows.</summary>
        public Texture2D ThumbnailOf(Entry entry)
        {
            if (entry == null || string.IsNullOrEmpty(pack) || string.IsNullOrEmpty(entry.prefabName))
            {
                return null;
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(
                ProcessRoot + "/" + pack + "/" + ThumbnailsFolderName + "/" + entry.prefabName + ".png");
        }

        /// <summary>The packs: every folder in <c>Assets/Process</c>, e.g. <c>default</c> and <c>strawberry</c>.</summary>
        public static List<string> Packs()
        {
            var packs = new List<string>();

            if (AssetDatabase.IsValidFolder(ProcessRoot))
            {
                foreach (var folder in AssetDatabase.GetSubFolders(ProcessRoot))
                {
                    packs.Add(Path.GetFileName(folder));
                }
            }

            packs.Sort(StringComparer.Ordinal);
            return packs;
        }

        /// <summary>Every prefab in a pack's <c>Prefabs</c> folder, subfolders included, as a pack run finds them.</summary>
        public static List<Found> FindPrefabs(string packName)
        {
            var found = new List<Found>();
            var folder = PrefabFolderOf(packName);

            if (string.IsNullOrEmpty(packName) || !AssetDatabase.IsValidFolder(folder))
            {
                return found;
            }

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                found.Add(new Found(guid, Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid))));
            }

            return found;
        }

        /// <summary>The asset for a pack, or null when nobody has made it yet.</summary>
        public static ItemDisplayNames Load(string packName)
        {
            return string.IsNullOrEmpty(packName) ? null : AssetDatabase.LoadAssetAtPath<ItemDisplayNames>(AssetPathFor(packName));
        }

        /// <summary>The asset for a pack, made and scanned the first time it is asked for.</summary>
        public static ItemDisplayNames LoadOrCreate(string packName)
        {
            var names = Load(packName);
            if (names != null)
            {
                return names;
            }

            if (!AssetDatabase.IsValidFolder(AssetFolder))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(AssetFolder).Replace('\\', '/'), Path.GetFileName(AssetFolder));
            }

            names = CreateInstance<ItemDisplayNames>();
            names.pack = packName;
            names.Merge(FindPrefabs(packName));
            AssetDatabase.CreateAsset(names, AssetPathFor(packName));
            AssetDatabase.SaveAssets();
            return names;
        }

        /// <summary>
        /// Makes the asset for every pack that has none yet and scans every one, so each folder in
        /// <c>Assets/Process</c> has its own up-to-date list.
        /// </summary>
        /// <returns>One line per pack, for the console.</returns>
        public static List<string> EnsureEveryPack()
        {
            var report = new List<string>();

            foreach (var packName in Packs())
            {
                var existed = Load(packName) != null;
                var names = LoadOrCreate(packName);
                var result = names.Scan();
                report.Add(packName + (existed ? "" : " (new)") + ": " + result);
            }

            AssetDatabase.SaveAssets();
            return report;
        }

        [MenuItem("Tools/Dojo/Addressables/Item Display Names", false, 3)]
        static void Open()
        {
            var report = EnsureEveryPack();
            Debug.Log("[ItemDisplayNames] " + string.Join("\n", report.ToArray()));

            var first = Load(DefaultPackName());
            if (first != null)
            {
                Selection.activeObject = first;
                EditorGUIUtility.PingObject(first);
            }
        }

        static string DefaultPackName()
        {
            var packs = Packs();
            return packs.Contains(AddressableGenerator.DefaultPackName) ? AddressableGenerator.DefaultPackName
                : packs.Count > 0 ? packs[0] : string.Empty;
        }
    }
}
