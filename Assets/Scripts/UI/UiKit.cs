using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// Builds the menus' pieces in code, all in one look: dark, worn paper edged with old gold, written in SongMyung.
    /// </summary>
    public static class UiKit
    {
        public static Font Font;
        public static Font TitleFont;

        public static readonly Color Ink = new Color(0.93f, 0.88f, 0.76f);
        public static readonly Color Faded = new Color(0.93f, 0.88f, 0.76f, 0.45f);
        public static readonly Color Gold = new Color(0.86f, 0.69f, 0.38f);
        public static readonly Color Blood = new Color(0.55f, 0.1f, 0.09f);
        public static readonly Color Panel = new Color(0.07f, 0.06f, 0.055f, 0.93f);
        public static readonly Color Slot = new Color(0.16f, 0.13f, 0.11f, 0.95f);
        public static readonly Color Shade = new Color(0f, 0f, 0f, 0.55f);

        static Sprite s_round;

        /// <summary>A rounded white square that stretches without blurring its corners.</summary>
        public static Sprite Round
        {
            get
            {
                if (s_round != null) return s_round;
                const int size = 32, radius = 10;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius))),
                        dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float a = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                texture.Apply();
                s_round = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(radius, radius, radius, radius));
                return s_round;
            }
        }

        /// <summary>A screen-filling canvas drawn over the game, with its own event system if the scene has none.</summary>
        public static Canvas Screen(string name, int order, Transform parent = null)
        {
            var canvas = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            if (parent != null) canvas.transform.SetParent(parent, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
                UnityEngine.Object.DontDestroyOnLoad(events);
            }
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        public static RectTransform Fill(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
            return rect;
        }

        public static RectTransform Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static Image Box(string name, Transform parent, Color color, bool rounded = true)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            if (rounded)
            {
                image.sprite = Round;
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        /// <summary>A dark panel edged with a thin gold line.</summary>
        public static Image Frame(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image edge = Box(name, parent, new Color(Gold.r, Gold.g, Gold.b, 0.55f));
            Place(edge.rectTransform, anchor, position, size);
            Image inside = Box("Inside", edge.transform, Panel);
            Fill(inside.rectTransform, 2f);
            return inside;
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, Font font = null)
        {
            var label = Rect(name, parent).gameObject.AddComponent<Text>();
            label.font = font != null ? font : Font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>A word on a dark bar that lights up gold under the pointer.</summary>
        public static Button Button(string name, Transform parent, string text, Vector2 position, Vector2 size, UnityAction onClick, Vector2? anchor = null)
        {
            Image back = Box(name, parent, new Color(0.12f, 0.1f, 0.085f, 0.9f));
            Place(back.rectTransform, anchor ?? new Vector2(0.5f, 0.5f), position, size);
            var button = back.gameObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.6f, 1.25f, 0.8f);
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.65f, 0.45f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.colorMultiplier = 1.6f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(onClick);
            Text label = Label("Text", back.transform, text, 30, Ink);
            Fill(label.rectTransform);
            return button;
        }

        /// <summary>A labelled slider row: name on the left, the bar, the value on the right.</summary>
        public static Slider Slider(Transform parent, string text, float y, float min, float max, float value, Func<float, string> show, UnityAction<float> changed)
        {
            RectTransform row = Place(Rect(text, parent), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(760f, 50f));
            Text name = Label("Name", row, text, 26, Ink, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(220f, 40f));
            Text shown = Label("Value", row, show(value), 24, Gold, TextAnchor.MiddleRight);
            Place(shown.rectTransform, new Vector2(1f, 0.5f), new Vector2(-50f, 0f), new Vector2(100f, 40f));

            RectTransform bar = Place(Rect("Bar", row), new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(380f, 20f));
            Image track = Box("Track", bar, Slot);
            Fill(track.rectTransform);
            RectTransform fillArea = Fill(Rect("Fill Area", bar));
            Image fill = Box("Fill", fillArea, new Color(Gold.r, Gold.g, Gold.b, 0.75f));
            fill.rectTransform.sizeDelta = Vector2.zero;
            RectTransform handleArea = Fill(Rect("Handle Area", bar));
            Image handle = Box("Handle", handleArea, Ink);
            handle.rectTransform.sizeDelta = new Vector2(18f, 30f);

            var slider = bar.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;
            slider.onValueChanged.AddListener(v =>
            {
                shown.text = show(v);
                changed(v);
            });
            return slider;
        }

        /// <summary>A labelled on/off row.</summary>
        public static Toggle Toggle(Transform parent, string text, float y, bool value, UnityAction<bool> changed)
        {
            RectTransform row = Place(Rect(text, parent), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(760f, 50f));
            Text name = Label("Name", row, text, 26, Ink, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(220f, 40f));
            Image box = Box("Box", row, Slot);
            Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-150f + 20f, 0f), new Vector2(36f, 36f));
            Image check = Box("Check", box.transform, Gold);
            Fill(check.rectTransform, 7f);
            var toggle = box.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            toggle.isOn = value;
            toggle.onValueChanged.AddListener(changed);
            return toggle;
        }

        /// <summary>A row that steps through choices with arrows either side.</summary>
        public static void Choice(Transform parent, string text, float y, string[] choices, int value, UnityAction<int> changed)
        {
            RectTransform row = Place(Rect(text, parent), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(760f, 50f));
            Text name = Label("Name", row, text, 26, Ink, TextAnchor.MiddleLeft);
            Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(220f, 40f));
            Text shown = Label("Value", row, choices[Mathf.Clamp(value, 0, choices.Length - 1)], 24, Gold);
            Place(shown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(300f, 40f));
            int current = value;
            UnityAction step(int by) => () =>
            {
                current = (current + by + choices.Length) % choices.Length;
                shown.text = choices[current];
                changed(current);
            };
            Button(text + " Left", row, "‹", new Vector2(-170f, 0f), new Vector2(46f, 40f), step(-1));
            Button(text + " Right", row, "›", new Vector2(250f, 0f), new Vector2(46f, 40f), step(1));
        }
    }
}
