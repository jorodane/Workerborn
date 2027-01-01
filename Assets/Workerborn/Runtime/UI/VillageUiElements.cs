using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // Runtime panels share the same authored typeface and bubble surface as
    // the inventory. Layout coordinates are in the HUD's design space.
    internal static class VillageUiElements
    {
        internal static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Place(rect, x, y, width, height);
            return rect;
        }

        internal static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static T AddGraphic<T>(RectTransform rect) where T : Graphic
        {
            // Runtime-created graphics must have their native renderer
            // before OnEnable registers them with the GraphicRaycaster.
            // Do not depend on a custom Graphic inheriting RequireComponent
            // from a Unity UI base class.
            if (rect.GetComponent<CanvasRenderer>() == null)
                rect.gameObject.AddComponent<CanvasRenderer>();
            return rect.gameObject.AddComponent<T>();
        }

        internal static Image Panel(string name, Transform parent, float x, float y, float width, float height, Color color, bool raycast = true)
        {
            var rect = Rect(name, parent, x, y, width, height);
            var image = AddGraphic<Image>(rect);
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        internal static TMP_Text Label(string name, Transform parent, TMP_Text template, float x, float y, float width, float height,
            float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft, bool wrap = false)
        {
            var rect = Rect(name, parent, x, y, width, height);
            var label = AddGraphic<TextMeshProUGUI>(rect);
            label.font = template.font;
            label.fontSharedMaterial = template.fontSharedMaterial;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.richText = true;
            return label;
        }

        internal static UiActionView Button(VillageHud hud, Transform parent, string name, float x, float y, float width, float height)
        {
            var view = Object.Instantiate(hud.Library.ActionButton, parent);
            view.name = name;
            Place((RectTransform)view.transform, x, y, width, height);
            var button = view.GetComponent<Button>();
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            return view;
        }

        internal static void WorkPanel(Image image, VillageUiLibrary library)
        {
            image.sprite = library.workPanel;
            image.type = Image.Type.Sliced;
            image.color = Color.white;
        }

        internal static void Bubble(Image image, VillageUiLibrary library)
        {
            foreach (var source in library.Find("inventory").GetComponentsInChildren<Image>(true))
                if (source.name == "Bubble background")
                {
                    image.sprite = source.sprite;
                    image.type = source.type;
                    image.color = source.color;
                    return;
                }
        }
    }
}
