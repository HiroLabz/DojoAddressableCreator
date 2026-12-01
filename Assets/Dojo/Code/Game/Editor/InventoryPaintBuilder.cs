using Dojo.Game.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Dojo.Game.Editor
{
    /// <summary>
    /// Builds PAINT into the inventory panel (ClickUp 14ze67xgq25): the PAINT button in the header
    /// beside the item count, and BRUSH | BOX with the piece count above the grid.
    /// </summary>
    /// <remarks>
    /// The creator has no <c>Inventory.prefab</c>: its inventory is built into
    /// <c>RuntimeMVP.unity</c> (<c>GameCanvas/InGameUI/Inventory</c>), so this changes that scene
    /// and saves it, as <see cref="FloorEditorBuilder"/> does. Safe to run again - what an earlier
    /// run made is replaced, never doubled. Every look is borrowed: the buttons are copies of the
    /// Areas panel's + NEW AREA (the creator's Areas panel has no BRUSH | BOX row to copy, as the
    /// game's does) with the label at the game's tool size and the tool face, the piece count a
    /// copy of the header's item count. The lit and unlit faces are the Areas panel's tool faces
    /// when it has them, else the same two sprites the game's Areas panel uses.
    /// <see cref="InventoryHud"/>'s paint fields are wired to them.
    /// </remarks>
    public static class InventoryPaintBuilder
    {
        const string ScenePath = "Assets/Scenes/RuntimeMVP.unity";
        const string InGameUIPath = "GameCanvas/InGameUI";
        const string InventoryPath = InGameUIPath + "/Inventory";

        // The game's tool faces (its Areas panel's toolIdle and toolSelected), used when the
        // creator's Areas panel has none of its own.
        const string IdleFacePath = "Assets/Dojo/Art/2D/UI/btn/dojo_btn_ghost_9slice_idle_base@3x.png";
        const string SelectedFacePath = "Assets/Dojo/Art/2D/UI/btn/dojo_btn_iconplate_9slice_selected_base@3x.png";

        // The game's BRUSH and BOX labels.
        const float ToolFontSize = 13f;

        const string PaintName = "Paint";
        const string ToolsName = "PaintTools";

        // The header: PAINT sits left of the item count, which is narrowed to make room.
        const float CountWidth = 72f;
        const float CountRight = 64f;
        const float PaintWidth = 72f;
        const float PaintHeight = 24f;
        const float Gap = 8f;

        // The tools: where the grid starts, the grid moving down under them while they show.
        const float ToolsTop = 213f;
        const float ToolsHeight = 36f;
        const float ToolWidth = 120f;

        [MenuItem("Tools/Dojo/Build Inventory Paint")]
        public static void Build()
        {
            var scene = EditorSceneManager.GetActiveScene();

            if (scene.path != ScenePath)
            {
                if (!EditorUtility.DisplayDialog("Build Inventory Paint", "PAINT is built into " + ScenePath
                        + ". Open it now? Unsaved changes in the open scene are kept by Unity's own prompt.", "Open", "Cancel"))
                {
                    return;
                }

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }

                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            // Found through InGameUI rather than by the whole path: GameObject.Find skips an
            // inactive object, and the inventory is shut until it is opened.
            var inGameUI = GameObject.Find(InGameUIPath);
            var root = inGameUI != null ? inGameUI.transform.Find("Inventory") : null;

            var hud = root != null ? root.Find("Hud") : null;
            var header = hud != null ? hud.Find("Header") : null;
            var count = header != null ? header.Find("Count") : null;
            var grid = hud != null ? hud.Find("Grid") : null;
            var template = root != null ? root.Find("Areas/NewArea") : null;
            var areas = root != null ? root.Find("Areas") : null;
            var display = hud != null ? hud.GetComponent<InventoryHud>() : null;
            var areasDisplay = areas != null ? areas.GetComponent<AreasDisplayUI>() : null;

            if (display == null || header == null || count == null || grid == null || template == null || areasDisplay == null)
            {
                Debug.LogError("[InventoryPaintBuilder] " + ScenePath + " does not have " + InventoryPath + " with the Hud "
                    + "(with InventoryHud, Header/Count and Grid) and the Areas panel's NewArea this builder copies. Nothing was changed.");
                return;
            }

            Remove(header, PaintName);
            Remove(hud, ToolsName);

            // The item count, narrowed and right-aligned where it was.
            var countRect = (RectTransform)count;
            countRect.anchoredPosition = new Vector2(-CountRight, countRect.anchoredPosition.y);
            countRect.sizeDelta = new Vector2(CountWidth, countRect.sizeDelta.y);

            var countText = count.GetComponent<TextMeshProUGUI>();
            if (countText != null)
            {
                countText.alignment = TextAlignmentOptions.Right;
            }

            // PAINT, left of it.
            var paint = Copy(template.gameObject, header, PaintName, "PAINT");
            Place(paint, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-(CountRight + CountWidth + Gap), countRect.anchoredPosition.y),
                new Vector2(PaintWidth, PaintHeight));

            // BRUSH | BOX and the piece count, above the grid, switched off until PAINT is on.
            var tools = new GameObject(ToolsName, typeof(RectTransform));
            tools.layer = hud.gameObject.layer;
            tools.transform.SetParent(hud, false);
            tools.transform.SetSiblingIndex(grid.GetSiblingIndex());
            Place(tools, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -ToolsTop), new Vector2(400f, ToolsHeight));

            var brushTool = Copy(template.gameObject, tools.transform, "Brush", "BRUSH");
            Place(brushTool, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(ToolWidth, ToolsHeight));

            var boxTool = Copy(template.gameObject, tools.transform, "Box", "BOX");
            Place(boxTool, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(ToolWidth + Gap, 0f), new Vector2(ToolWidth, ToolsHeight));

            var pieces = Object.Instantiate(count.gameObject, tools.transform);
            pieces.name = "PaintCount";
            Place(pieces, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero,
                new Vector2(400f - 2f * (ToolWidth + Gap), ToolsHeight));

            var piecesText = pieces.GetComponent<TextMeshProUGUI>();
            if (piecesText != null)
            {
                piecesText.text = "Choose an item";
                piecesText.alignment = TextAlignmentOptions.MidlineRight;
            }

            tools.SetActive(false);

            // The faces: the Areas panel's tool in use and not in use, or the game's when the
            // creator's panel has none.
            var faces = new SerializedObject(areasDisplay);
            var lit = faces.FindProperty("toolSelected").objectReferenceValue;
            var unlit = faces.FindProperty("toolIdle").objectReferenceValue;

            if (lit == null)
            {
                lit = AssetDatabase.LoadAssetAtPath<Sprite>(SelectedFacePath);
            }

            if (unlit == null)
            {
                unlit = AssetDatabase.LoadAssetAtPath<Sprite>(IdleFacePath);
            }

            if (lit == null || unlit == null)
            {
                Debug.LogWarning("[InventoryPaintBuilder] A tool face is missing (" + SelectedFacePath + ", " + IdleFacePath
                    + "): PAINT, BRUSH and BOX keep the + NEW AREA face and do not light up.");
            }

            // Copied from + NEW AREA, so they wear the unlit tool face until InventoryHud lights one.
            foreach (var tool in new[] { paint, brushTool, boxTool })
            {
                var image = tool.GetComponent<Image>();
                if (image != null && unlit is Sprite idle)
                {
                    image.sprite = idle;
                }
            }

            var wiring = new SerializedObject(display);
            Set(wiring, "paintButton", paint.GetComponent<Button>());
            Set(wiring, "paintOn", lit);
            Set(wiring, "paintOff", unlit);
            Set(wiring, "paintTools", tools);
            Set(wiring, "brushButton", brushTool.GetComponent<Button>());
            Set(wiring, "boxButton", boxTool.GetComponent<Button>());
            Set(wiring, "paintCountLabel", piecesText);
            Set(wiring, "gridArea", grid);
            wiring.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[InventoryPaintBuilder] Built PAINT into " + InventoryPath + " in " + ScenePath
                + ": the button beside the item count, and BRUSH | BOX with the piece count above the grid. Saved.");
        }

        static void Remove(Transform parent, string name)
        {
            var old = parent.Find(name);

            while (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
                old = parent.Find(name);
            }
        }

        /// <summary>A copy of a button with none of its original's clicks and a new caption.</summary>
        static GameObject Copy(GameObject template, Transform parent, string name, string caption)
        {
            var copy = Object.Instantiate(template, parent);
            copy.name = name;
            copy.SetActive(true);

            var button = copy.GetComponent<Button>();
            if (button != null)
            {
                button.onClick = new Button.ButtonClickedEvent();
            }

            var element = copy.GetComponent<LayoutElement>();
            if (element != null)
            {
                Object.DestroyImmediate(element);
            }

            var label = copy.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = caption;
                label.fontSize = ToolFontSize;
            }
            else
            {
                Debug.LogWarning("[InventoryPaintBuilder] The button copied for " + caption + " has no label to write on.", copy);
            }

            return copy;
        }

        static void Place(GameObject go, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static void Set(SerializedObject wiring, string field, Object value)
        {
            var property = wiring.FindProperty(field);

            if (property == null)
            {
                Debug.LogError("[InventoryPaintBuilder] InventoryHud has no " + field + " field.");
                return;
            }

            property.objectReferenceValue = value;
        }
    }
}
