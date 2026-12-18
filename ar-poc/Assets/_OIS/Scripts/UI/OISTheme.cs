using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OIS.UI
{
    /// <summary>
    /// Shared OIS ("Oriented In Silence") visual design system: warm ivory palette, forest-sage accents,
    /// procedurally generated anti-aliased 9-slice rounded-rect/circle sprites, and crisp uGUI builders.
    /// </summary>
    public static class OISTheme
    {
        public static readonly Color BgIvory = Hex("#FAF8F4");
        public static readonly Color BgIvoryTranslucent = new Color(0.980f, 0.973f, 0.957f, 0.94f);
        public static readonly Color SurfaceCream = Hex("#F2EFE9");
        public static readonly Color CardWhite = Color.white;
        public static readonly Color CardWhiteTranslucent = new Color(1f, 1f, 1f, 0.94f);
        public static readonly Color BorderWarm = Hex("#E7E3DC");
        public static readonly Color ForestGreen = Hex("#43594A");
        public static readonly Color ForestDark = Hex("#34473A");
        public static readonly Color SageTint = Hex("#E6ECE7");
        public static readonly Color SageText = Hex("#2F4536");
        public static readonly Color Charcoal = Hex("#22292A");
        public static readonly Color MutedGray = Hex("#6E7473");
        public static readonly Color LightHintGray = Hex("#929795");
        public static readonly Color CoralDanger = Hex("#C85A4A");

        private static readonly Dictionary<int, Sprite> RoundedSpriteCache = new Dictionary<int, Sprite>();
        private static Sprite _circleSprite;
        private static Font _cachedFont;

        public static Font DefaultFont
        {
            get
            {
                if (_cachedFont == null)
                    _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_cachedFont == null)
                    _cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 16);
                return _cachedFont;
            }
        }

        public static Color Hex(string html)
        {
            return ColorUtility.TryParseHtmlString(html, out Color c) ? c : Color.white;
        }

        /// <summary>
        /// Generates a crisp 9-sliced rounded rectangle sprite with anti-aliased edges.
        /// </summary>
        public static Sprite GetRoundedSprite(int radiusPx = 14)
        {
            int r = Mathf.Clamp(radiusPx, 2, 26);
            if (RoundedSpriteCache.TryGetValue(r, out Sprite existing) && existing != null)
                return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = $"OIS_Rounded_{r}"
            };

            var pixels = new Color32[size * size];
            float innerMin = r;
            float innerMax = size - 1 - r;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = 0f;
                    if (x < innerMin) dx = innerMin - x;
                    else if (x > innerMax) dx = x - innerMax;

                    float dy = 0f;
                    if (y < innerMin) dy = innerMin - y;
                    else if (y > innerMax) dy = y - innerMax;

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r + 0.5f - dist);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            float border = r + 1f;
            var sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));

            RoundedSpriteCache[r] = sprite;
            return sprite;
        }

        public static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "OIS_Circle"
            };

            var pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f - 1.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float alpha = Mathf.Clamp01(radius + 0.5f - dist);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            _circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _circleSprite;
        }

        public static RectTransform CreatePanel(
            Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Color bg)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = bg;
            var rt = go.GetComponent<RectTransform>();
            SetRect(rt, anchorMin, anchorMax, pivot, pos, size);
            return rt;
        }

        public static RectTransform CreateRoundedPanel(
            Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Color bg, int radiusPx = 16)
        {
            RectTransform rt = CreatePanel(parent, name, anchorMin, anchorMax, pivot, pos, size, bg);
            var img = rt.GetComponent<Image>();
            img.sprite = GetRoundedSprite(radiusPx);
            img.type = Image.Type.Sliced;
            return rt;
        }

        public static (RectTransform Outer, RectTransform Inner) CreateOutlinedCard(
            Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Color bg, Color borderColor, int radiusPx = 16, float borderPx = 1.5f)
        {
            RectTransform outer = CreateRoundedPanel(parent, name, anchorMin, anchorMax, pivot, pos, size, borderColor, radiusPx);
            RectTransform inner = CreateRoundedPanel(outer, "Surface", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero, bg, Mathf.Max(2, radiusPx - 1));
            Stretch(inner, borderPx, borderPx, borderPx, borderPx);
            return (outer, inner);
        }

        public static Text CreateText(
            Transform parent, string name, string content,
            int fontSize, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.font = DefaultFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.color = color;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            return txt;
        }

        public static Button CreatePillButton(
            Transform parent, string name, string label,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size,
            Color bg, Color textColor, int fontSize, int radiusPx, Action onClick, FontStyle style = FontStyle.Bold)
        {
            RectTransform rt = CreateRoundedPanel(parent, name, anchorMin, anchorMax, pivot, pos, size, bg, radiusPx);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            if (!string.IsNullOrEmpty(label))
            {
                Text txt = CreateText(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, textColor, style);
                Stretch(txt.rectTransform, 10, 2, 10, 2);
            }
            return btn;
        }

        public static Button CreateCircleButton(
            Transform parent, string name, string glyph,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, float diameter, Color bg, Color textColor, int fontSize, Action onClick)
        {
            RectTransform rt = CreatePanel(parent, name, anchorMin, anchorMax, pivot, pos, new Vector2(diameter, diameter), bg);
            var img = rt.GetComponent<Image>();
            img.sprite = GetCircleSprite();
            img.type = Image.Type.Simple;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            if (!string.IsNullOrEmpty(glyph))
            {
                Text txt = CreateText(rt, "Glyph", glyph, fontSize, TextAnchor.MiddleCenter, textColor, FontStyle.Bold);
                Stretch(txt.rectTransform, 2, 2, 2, 2);
            }
            return btn;
        }

        public static RectTransform CreateCircleBadge(
            Transform parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, float diameter, Color bg, Color textColor, int fontSize = 13)
        {
            RectTransform rt = CreatePanel(parent, name, anchorMin, anchorMax, pivot, pos, new Vector2(diameter, diameter), bg);
            var img = rt.GetComponent<Image>();
            img.sprite = GetCircleSprite();
            img.type = Image.Type.Simple;

            Text t = CreateText(rt, "BadgeText", text, fontSize, TextAnchor.MiddleCenter, textColor, FontStyle.Bold);
            Stretch(t.rectTransform, 2, 2, 2, 2);
            return rt;
        }

        public static (RectTransform Root, Text Label) CreateBadgePill(
            Transform parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Color bg, Color textColor, int fontSize = 11)
        {
            RectTransform rt = CreateRoundedPanel(parent, name, anchorMin, anchorMax, pivot, pos, size, bg, Mathf.RoundToInt(size.y * 0.5f));
            Text t = CreateText(rt, "Label", text, fontSize, TextAnchor.MiddleCenter, textColor, FontStyle.Bold);
            Stretch(t.rectTransform, 10, 2, 10, 2);
            return (rt, t);
        }

        public static InputField CreateStyledInputField(
            Transform parent, string name, string defaultText, string placeholderText,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size)
        {
            var card = CreateOutlinedCard(parent, name, anchorMin, anchorMax, pivot, pos, size, CardWhite, BorderWarm, 18, 1.5f);
            Text txt = CreateText(card.Inner, "Text", "", 14, TextAnchor.MiddleLeft, Charcoal);
            txt.supportRichText = false;
            Stretch(txt.rectTransform, 16, 4, 16, 4);

            Text ph = CreateText(card.Inner, "Placeholder", placeholderText, 14, TextAnchor.MiddleLeft, LightHintGray);
            Stretch(ph.rectTransform, 16, 4, 16, 4);

            var input = card.Outer.gameObject.AddComponent<InputField>();
            input.textComponent = txt;
            input.placeholder = ph;
            input.text = defaultText ?? "";
            return input;
        }

        public static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        public static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }
    }
}
