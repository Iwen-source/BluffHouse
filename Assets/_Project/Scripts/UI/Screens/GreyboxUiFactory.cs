#nullable enable

using System;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>统一 UI 控件构建工厂：8px 栅格、4px 圆角精灵、三态按钮、中文动态回退字体与本地化 key 解析。</summary>
    public static class GreyboxUiFactory
    {
        private static Sprite? _roundedSprite;
        private static TMP_FontAsset? _chineseFallback;
        private static bool _fallbackRegistered;

        /// <summary>注入由场景序列化持有的 4px 圆角 9-slice 精灵与本地化 CSV。</summary>
        public static void ConfigureTheme(Sprite? roundedSprite, TextAsset? localizationCsv)
        {
            _roundedSprite = roundedSprite;
            if (localizationCsv != null)
            {
                Localizer.LoadFromAsset(localizationCsv);
            }

            EnsureChineseFontFallback();
        }

        /// <summary>按本地化键获取显示文本。</summary>
        public static string TextOf(string key) => Localizer.Get(key);

        /// <summary>按本地化键格式化带参数文本。</summary>
        public static string FormatOf(string key, params object[] args) => Localizer.Format(key, args);

        /// <summary>创建铺满父节点的背景面板（支持透明叠层）。</summary>
        public static RectTransform CreatePanel(Transform parent, string name, Color color, bool raycastTarget = true)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycastTarget;
            return rt;
        }

        /// <summary>创建 4px 圆角卡片面板（按 8px 栅格尺寸排布）。</summary>
        public static RectTransform CreateCardPanel(Transform parent, string name, Vector2 anchoredPos, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            Image img = go.GetComponent<Image>();
            ApplyRoundedSprite(img, color);
            return rt;
        }

        /// <summary>创建 TextMeshPro 文本组件。</summary>
        public static TextMeshProUGUI CreateLabel(
            Transform parent,
            string name,
            string text,
            float fontSize,
            TextAlignmentOptions align,
            Vector2 anchoredPos,
            Vector2 size)
        {
            EnsureChineseFontFallback();
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = new Color(0.95f, 0.92f, 0.86f, 1f);
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>创建 4px 圆角三态按钮（常态 / 悬停 / 按下 / 禁用）并接入统一点击音效。</summary>
        public static Button CreateButton(
            Transform parent,
            string name,
            string labelText,
            Vector2 anchoredPos,
            Vector2 size,
            Color bgColor,
            Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Image img = go.GetComponent<Image>();
            ApplyRoundedSprite(img, Color.white);

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock colors = btn.colors;
            colors.normalColor = bgColor;
            colors.highlightedColor = Color.Lerp(bgColor, Color.white, 0.16f);
            colors.pressedColor = Color.Lerp(bgColor, Color.black, 0.24f);
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(bgColor.r * 0.45f, bgColor.g * 0.45f, bgColor.b * 0.45f, 0.55f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            btn.onClick.AddListener(() =>
            {
                AudioDirector.Active?.PlayUi(SfxId.ButtonClick);
                onClick();
            });

            TextMeshProUGUI label = CreateLabel(go.transform, "Label", labelText, 20f, TextAlignmentOptions.Center, Vector2.zero, size);
            label.enableAutoSizing = true;
            label.fontSizeMin = 12f;
            label.fontSizeMax = 20f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(8f, 2f);
            lrt.offsetMax = new Vector2(-8f, -2f);
            return btn;
        }

        /// <summary>创建圆角 TMP 输入框。</summary>
        public static TMP_InputField CreateInputField(
            Transform parent,
            string name,
            string defaultValue,
            Vector2 anchoredPos,
            Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            ApplyRoundedSprite(go.GetComponent<Image>(), new Color(0.14f, 0.12f, 0.12f, 0.96f));

            GameObject area = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(go.transform, false);
            RectTransform areaRt = area.GetComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(12f, 4f);
            areaRt.offsetMax = new Vector2(-12f, -4f);

            TextMeshProUGUI textComp = CreateLabel(area.transform, "Text", string.Empty, 20f, TextAlignmentOptions.MidlineLeft, Vector2.zero, size);
            textComp.rectTransform.anchorMin = Vector2.zero;
            textComp.rectTransform.anchorMax = Vector2.one;
            textComp.rectTransform.offsetMin = Vector2.zero;
            textComp.rectTransform.offsetMax = Vector2.zero;

            TMP_InputField input = go.GetComponent<TMP_InputField>();
            input.textViewport = areaRt;
            input.textComponent = textComp;
            input.text = defaultValue;
            return input;
        }

        /// <summary>创建风格化音量滑动条。</summary>
        public static Slider CreateSlider(Transform parent, string name, Vector2 anchoredPos, Vector2 size, float initialValue, Action<float> onValueChanged)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            RectTransform bg = CreateCardPanel(go.transform, "Background", Vector2.zero, size, new Color(0.16f, 0.14f, 0.14f, 1f));
            bg.anchorMin = new Vector2(0f, 0.35f);
            bg.anchorMax = new Vector2(1f, 0.65f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;

            GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.35f);
            faRt.anchorMax = new Vector2(1f, 0.65f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            RectTransform fill = CreateCardPanel(fillArea.transform, "Fill", Vector2.zero, Vector2.zero, new Color(0.76f, 0.56f, 0.24f, 1f));
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;

            GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            RectTransform haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            RectTransform handle = CreateCardPanel(handleArea.transform, "Handle", Vector2.zero, new Vector2(18f, 26f), new Color(0.94f, 0.88f, 0.72f, 1f));

            Slider slider = go.GetComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = Mathf.Clamp01(initialValue);
            slider.onValueChanged.AddListener(v => onValueChanged(v));
            return slider;
        }

        private static void ApplyRoundedSprite(Image img, Color color)
        {
            img.color = color;
            if (_roundedSprite != null)
            {
                img.sprite = _roundedSprite;
                img.type = Image.Type.Sliced;
            }
        }

        private static void EnsureChineseFontFallback()
        {
            if (_fallbackRegistered || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            _fallbackRegistered = true;
            try
            {
                TMP_FontAsset? defaultFont = TMP_Settings.defaultFontAsset;
                if (defaultFont == null) return;
                _chineseFallback = Resources.Load<TMP_FontAsset>("Fonts/BluffHouse_CJK_Fallback_SDF");
                if (_chineseFallback == null || _chineseFallback.atlasTexture == null || _chineseFallback.atlasTexture.width <= 0)
                {
                    Debug.LogWarning("[UI] Chinese fallback TMP_FontAsset missing or has invalid atlasTexture.");
                    return;
                }

                if (defaultFont.fallbackFontAssetTable != null && !defaultFont.fallbackFontAssetTable.Contains(_chineseFallback))
                {
                    defaultFont.fallbackFontAssetTable.Add(_chineseFallback);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UI] Chinese fallback font init skipped: " + ex.Message);
            }
        }
    }
}
