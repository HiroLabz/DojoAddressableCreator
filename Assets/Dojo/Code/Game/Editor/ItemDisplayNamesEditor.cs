using System;
using UnityEditor;
using UnityEngine;

namespace Dojo.Game.Editor
{
    /// <summary>
    /// The ItemDisplayNames inspector: a Scan button, then every 3D item in the pack's process
    /// folder with its picture, its prefab name and a text input for the name the player sees.
    /// </summary>
    [CustomEditor(typeof(ItemDisplayNames))]
    public sealed class ItemDisplayNamesEditor : UnityEditor.Editor
    {
        const float PictureSize = 56f;

        string filter = string.Empty;
        bool onlyUnnamed;
        string lastScan = string.Empty;

        public override void OnInspectorGUI()
        {
            var names = (ItemDisplayNames)target;
            serializedObject.Update();

            EditorGUILayout.PropertyField(serializedObject.FindProperty("pack"));
            EditorGUILayout.HelpBox(
                "Type the name the player sees for each item in " + names.PrefabFolder + ". The Addressable "
                + "Generator writes it into the pack's items.json as displayName when the pack is processed; "
                + "an empty name shows the prefab's name in the game. Is Stackable is written as isStackable: "
                + "ticked, the item may stand on other furniture; unticked, it is never stacked.",
                MessageType.Info);

            if (!AssetDatabase.IsValidFolder(names.PrefabFolder))
            {
                EditorGUILayout.HelpBox("There is no folder at " + names.PrefabFolder + ".", MessageType.Warning);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Scan " + names.PrefabFolder, GUILayout.Height(24)))
                {
                    serializedObject.ApplyModifiedProperties();
                    lastScan = names.Scan().ToString();
                    serializedObject.Update();
                }

                using (new EditorGUI.DisabledScope(!HasMissing(names)))
                {
                    if (GUILayout.Button("Remove missing", GUILayout.Width(120), GUILayout.Height(24)))
                    {
                        lastScan = names.RemoveMissing() + " missing item(s) removed.";
                        serializedObject.Update();
                    }
                }
            }

            EditorGUILayout.LabelField(string.IsNullOrEmpty(lastScan) ? Count(names) : lastScan, EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                filter = EditorGUILayout.TextField("Filter", filter);
                onlyUnnamed = GUILayout.Toggle(onlyUnnamed, "Unnamed only", GUILayout.Width(110));
            }

            var list = serializedObject.FindProperty("entries");
            for (var i = 0; i < list.arraySize && i < names.Entries.Count; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                if (Shown(element))
                {
                    DrawEntry(names, names.Entries[i], element);
                }
            }

            serializedObject.ApplyModifiedProperties();

            // Pictures made by AssetPreview arrive a few frames later.
            if (AssetPreview.IsLoadingAssetPreviews())
            {
                Repaint();
            }
        }

        bool Shown(SerializedProperty element)
        {
            var display = element.FindPropertyRelative("displayName").stringValue ?? string.Empty;
            if (onlyUnnamed && !string.IsNullOrWhiteSpace(display))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(filter))
            {
                return true;
            }

            var prefab = element.FindPropertyRelative("prefabName").stringValue ?? string.Empty;
            var wanted = filter.Trim();
            return prefab.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0
                || display.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void DrawEntry(ItemDisplayNames names, ItemDisplayNames.Entry entry, SerializedProperty element)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                var rect = GUILayoutUtility.GetRect(PictureSize, PictureSize, GUILayout.Width(PictureSize), GUILayout.Height(PictureSize));
                var picture = Picture(names, entry);
                if (picture != null)
                {
                    GUI.DrawTexture(rect, picture, ScaleMode.ScaleToFit);
                }
                else
                {
                    EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.2f));
                }

                using (new EditorGUILayout.VerticalScope())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(entry.prefabName, EditorStyles.linkLabel))
                        {
                            Ping(entry);
                        }

                        if (entry.missing)
                        {
                            GUILayout.Label("not in the process folder", EditorStyles.miniBoldLabel);
                        }
                    }

                    EditorGUILayout.PropertyField(element.FindPropertyRelative("displayName"), new GUIContent("Display Name"));
                    EditorGUILayout.PropertyField(element.FindPropertyRelative("isStackable"), new GUIContent("Is Stackable"));
                }
            }
        }

        static Texture Picture(ItemDisplayNames names, ItemDisplayNames.Entry entry)
        {
            var thumbnail = names.ThumbnailOf(entry);
            if (thumbnail != null)
            {
                return thumbnail;
            }

            var prefab = Prefab(entry);
            return prefab == null ? null : (AssetPreview.GetAssetPreview(prefab) ?? AssetPreview.GetMiniThumbnail(prefab));
        }

        static GameObject Prefab(ItemDisplayNames.Entry entry)
        {
            var path = AssetDatabase.GUIDToAssetPath(entry.prefabGuid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        static void Ping(ItemDisplayNames.Entry entry)
        {
            var prefab = Prefab(entry);
            if (prefab != null)
            {
                EditorGUIUtility.PingObject(prefab);
            }
        }

        static bool HasMissing(ItemDisplayNames names)
        {
            foreach (var entry in names.Entries)
            {
                if (entry != null && entry.missing) return true;
            }

            return false;
        }

        static string Count(ItemDisplayNames names)
        {
            int total = 0, named = 0;
            foreach (var entry in names.Entries)
            {
                if (entry == null || entry.missing) continue;
                total++;
                if (!string.IsNullOrWhiteSpace(entry.displayName)) named++;
            }

            return named + " of " + total + " item(s) named";
        }
    }
}
