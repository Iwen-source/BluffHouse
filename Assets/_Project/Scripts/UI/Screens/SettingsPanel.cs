#nullable enable

using System.Globalization;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Localization;
using BluffHouse.Game.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>设置弹窗：三条音量（拖动零写盘、松手/关闭单次写盘）+ 中英语言即时切换 + 语音模式 + 打开日志目录。</summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private TextMeshProUGUI? _titleLabel;
        private TextMeshProUGUI? _masterLabel;
        private TextMeshProUGUI? _musicLabel;
        private TextMeshProUGUI? _sfxLabel;
        private TextMeshProUGUI? _langLabel;
        private TextMeshProUGUI? _voiceLabel;
        private TextMeshProUGUI? _voiceModeBtnLabel;
        private TextMeshProUGUI? _voiceHintLabel;
        private TextMeshProUGUI? _openLogsBtnLabel;
        private TextMeshProUGUI? _closeBtnLabel;
        private Slider? _masterSlider;
        private Slider? _musicSlider;
        private Slider? _sfxSlider;
        private Button? _langZhBtn;
        private Button? _langEnBtn;
        private TextMeshProUGUI? _masterVal;
        private TextMeshProUGUI? _musicVal;
        private TextMeshProUGUI? _sfxVal;
        private AudioSettingsData _cachedSettings = AudioSettingsData.CreateDefault();
        private float _lastSavedMaster = -1f;
        private float _lastSavedMusic = -1f;
        private float _lastSavedSfx = -1f;
        private string _lastSavedLang = string.Empty;
        private bool _lastSavedFreeMic;
        private bool _updatingUi;
        private bool _freeMic;
        private bool _hasPendingDiskSave;

        /// <summary>构建设置面板控件。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "SettingsBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.80f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "SettingsCard", Vector2.zero, new Vector2(624f, 520f), new Color(0.14f, 0.11f, 0.10f, 0.98f));

            _titleLabel = GreyboxUiFactory.CreateLabel(card, "Title", string.Empty, 28f, TextAlignmentOptions.Center, new Vector2(0f, 216f), new Vector2(540f, 44f));

            CreateSliderRow(card, "Master", 148f, out _masterLabel, out _masterSlider, out _masterVal);
            CreateSliderRow(card, "Music", 96f, out _musicLabel, out _musicSlider, out _musicVal);
            CreateSliderRow(card, "Sfx", 44f, out _sfxLabel, out _sfxSlider, out _sfxVal);

            _langLabel = GreyboxUiFactory.CreateLabel(card, "LangLabel", string.Empty, 18f, TextAlignmentOptions.MidlineLeft, new Vector2(-196f, -20f), new Vector2(180f, 36f));
            _langZhBtn = GreyboxUiFactory.CreateButton(card, "LangZhBtn", GreyboxUiFactory.TextOf("ui.settings.lang_zh"), new Vector2(12f, -20f), new Vector2(132f, 38f), new Color(0.24f, 0.36f, 0.52f, 1f), () => SelectLanguage(Localizer.LangZhHans));
            _langEnBtn = GreyboxUiFactory.CreateButton(card, "LangEnBtn", GreyboxUiFactory.TextOf("ui.settings.lang_en"), new Vector2(160f, -20f), new Vector2(132f, 38f), new Color(0.24f, 0.36f, 0.52f, 1f), () => SelectLanguage(Localizer.LangEn));

            _voiceLabel = GreyboxUiFactory.CreateLabel(card, "VoiceLabel", string.Empty, 18f, TextAlignmentOptions.MidlineLeft, new Vector2(-196f, -80f), new Vector2(180f, 36f));
            var voiceBtn = GreyboxUiFactory.CreateButton(card, "VoiceModeBtn", string.Empty, new Vector2(86f, -80f), new Vector2(280f, 38f), new Color(0.32f, 0.28f, 0.20f, 1f), ToggleVoiceMode);
            _voiceModeBtnLabel = voiceBtn.GetComponentInChildren<TextMeshProUGUI>();
            _voiceHintLabel = GreyboxUiFactory.CreateLabel(card, "VoiceHint", string.Empty, 14f, TextAlignmentOptions.Center, new Vector2(0f, -124f), new Vector2(560f, 32f));

            var logsBtn = GreyboxUiFactory.CreateButton(card, "OpenLogsBtn", string.Empty, new Vector2(-120f, -196f), new Vector2(216f, 44f), new Color(0.28f, 0.24f, 0.22f, 1f), () => PrivacyMask.OpenLogDirectory());
            _openLogsBtnLabel = logsBtn.GetComponentInChildren<TextMeshProUGUI>();
            var closeBtn = GreyboxUiFactory.CreateButton(card, "CloseBtn", string.Empty, new Vector2(120f, -196f), new Vector2(216f, 44f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
            _closeBtnLabel = closeBtn.GetComponentInChildren<TextMeshProUGUI>();

            Localizer.OnLanguageChanged += HandleLanguageChanged;
            RefreshTexts();
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Localizer.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(string _) => RefreshTexts();

        /// <summary>打开设置弹窗并回填最新设置值。</summary>
        public void Show()
        {
            _cachedSettings = AudioSettingsStore.Load();
            if (AudioDirector.Active != null)
            {
                _cachedSettings.masterVolume = AudioDirector.Active.MasterVolume;
                _cachedSettings.musicVolume = AudioDirector.Active.MusicVolume;
                _cachedSettings.sfxVolume = AudioDirector.Active.SfxVolume;
            }

            _freeMic = _cachedSettings.voiceFreeMic;
            _lastSavedMaster = _cachedSettings.masterVolume;
            _lastSavedMusic = _cachedSettings.musicVolume;
            _lastSavedSfx = _cachedSettings.sfxVolume;
            _lastSavedLang = Localizer.CurrentLanguage;
            _lastSavedFreeMic = _freeMic;
            _hasPendingDiskSave = false;
            _updatingUi = true;
            if (_masterSlider != null) _masterSlider.value = _cachedSettings.masterVolume;
            if (_musicSlider != null) _musicSlider.value = _cachedSettings.musicVolume;
            if (_sfxSlider != null) _sfxSlider.value = _cachedSettings.sfxVolume;
            _updatingUi = false;

            RefreshValueLabels(_cachedSettings.masterVolume, _cachedSettings.musicVolume, _cachedSettings.sfxVolume);
            RefreshTexts();
            gameObject.SetActive(true);
        }

        /// <summary>保存未落盘的设置并关闭弹窗。</summary>
        public void Hide()
        {
            FlushPendingSettingsToDisk();
            gameObject.SetActive(false);
        }

        /// <summary>松手或测试结束拖动时将挂起的设置一次性落盘（若值相对上次已保存未变化则不重复写盘）。</summary>
        public void FlushPendingSettingsToDisk()
        {
            if (!_hasPendingDiskSave) return;
            _hasPendingDiskSave = false;
            ApplyVolumesInMemory();
            _cachedSettings.languageCode = Localizer.CurrentLanguage;
            _cachedSettings.voiceFreeMic = _freeMic;
            bool changed =
                Mathf.Abs(_cachedSettings.masterVolume - _lastSavedMaster) > 0.0001f ||
                Mathf.Abs(_cachedSettings.musicVolume - _lastSavedMusic) > 0.0001f ||
                Mathf.Abs(_cachedSettings.sfxVolume - _lastSavedSfx) > 0.0001f ||
                !string.Equals(_cachedSettings.languageCode, _lastSavedLang, System.StringComparison.Ordinal) ||
                _cachedSettings.voiceFreeMic != _lastSavedFreeMic;
            if (!changed) return;

            AudioSettingsStore.Save(_cachedSettings);
            _lastSavedMaster = _cachedSettings.masterVolume;
            _lastSavedMusic = _cachedSettings.musicVolume;
            _lastSavedSfx = _cachedSettings.sfxVolume;
            _lastSavedLang = _cachedSettings.languageCode;
            _lastSavedFreeMic = _cachedSettings.voiceFreeMic;
        }

        /// <summary>按当前语言刷新全部设置面板标签，并高亮当前激活语言按钮、灰化另一按钮。</summary>
        public void RefreshTexts()
        {
            if (_titleLabel != null) _titleLabel.text = GreyboxUiFactory.TextOf("ui.settings.title");
            if (_masterLabel != null) _masterLabel.text = GreyboxUiFactory.TextOf("ui.settings.master");
            if (_musicLabel != null) _musicLabel.text = GreyboxUiFactory.TextOf("ui.settings.music");
            if (_sfxLabel != null) _sfxLabel.text = GreyboxUiFactory.TextOf("ui.settings.sfx");
            if (_langLabel != null) _langLabel.text = GreyboxUiFactory.TextOf("ui.settings.language");
            if (_voiceLabel != null) _voiceLabel.text = GreyboxUiFactory.TextOf("ui.settings.voice_mode");
            if (_voiceModeBtnLabel != null) _voiceModeBtnLabel.text = GreyboxUiFactory.TextOf(_freeMic ? "ui.settings.voice_free" : "ui.settings.voice_ptt");
            if (_voiceHintLabel != null) _voiceHintLabel.text = GreyboxUiFactory.TextOf("ui.settings.voice_hint");
            if (_openLogsBtnLabel != null) _openLogsBtnLabel.text = GreyboxUiFactory.TextOf("ui.settings.open_logs");
            if (_closeBtnLabel != null) _closeBtnLabel.text = GreyboxUiFactory.TextOf("ui.settings.close");

            bool isZh = string.Equals(Localizer.CurrentLanguage, Localizer.LangZhHans, System.StringComparison.OrdinalIgnoreCase);
            ApplyLangButtonStyle(_langZhBtn, isZh);
            ApplyLangButtonStyle(_langEnBtn, !isZh);
        }

        private static void ApplyLangButtonStyle(Button? btn, bool active)
        {
            if (btn == null) return;
            Color baseColor = active ? new Color(0.24f, 0.56f, 0.82f, 1f) : new Color(0.24f, 0.24f, 0.26f, 0.72f);
            ColorBlock cb = btn.colors;
            cb.normalColor = baseColor;
            cb.highlightedColor = Color.Lerp(baseColor, Color.white, 0.16f);
            cb.selectedColor = baseColor;
            btn.colors = cb;
            TextMeshProUGUI? txt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (txt != null) txt.color = active ? Color.white : new Color(0.68f, 0.68f, 0.70f, 1f);
        }

        private void CreateSliderRow(
            RectTransform card,
            string id,
            float y,
            out TextMeshProUGUI label,
            out Slider slider,
            out TextMeshProUGUI valueLabel)
        {
            label = GreyboxUiFactory.CreateLabel(card, id + "Label", string.Empty, 18f, TextAlignmentOptions.MidlineLeft, new Vector2(-196f, y), new Vector2(180f, 36f));
            slider = GreyboxUiFactory.CreateSlider(card, id + "Slider", new Vector2(40f, y), new Vector2(240f, 28f), 0.8f, _ => OnSliderChanged());
            BindSliderReleaseSave(slider.gameObject);
            valueLabel = GreyboxUiFactory.CreateLabel(card, id + "Val", "80%", 17f, TextAlignmentOptions.MidlineRight, new Vector2(224f, y), new Vector2(80f, 36f));
        }

        private void BindSliderReleaseSave(GameObject sliderGo)
        {
            EventTrigger trigger = sliderGo.GetComponent<EventTrigger>();
            if (trigger == null) trigger = sliderGo.AddComponent<EventTrigger>();

            EventTrigger.Entry pointerUp = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            pointerUp.callback.AddListener(_ => FlushPendingSettingsToDisk());
            trigger.triggers.Add(pointerUp);

            EventTrigger.Entry endDrag = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
            endDrag.callback.AddListener(_ => FlushPendingSettingsToDisk());
            trigger.triggers.Add(endDrag);
        }

        private void OnSliderChanged()
        {
            if (_updatingUi) return;
            // P2-06：拖动期间严禁同步写盘，仅实时更新音频与标签，松手或关闭面板时单次落盘
            ApplyVolumesInMemory();
            _hasPendingDiskSave = true;
        }

        private void SelectLanguage(string langCode)
        {
            Localizer.SetLanguage(langCode);
            _hasPendingDiskSave = true;
            FlushPendingSettingsToDisk();
        }

        private void ToggleVoiceMode()
        {
            _freeMic = !_freeMic;
            NullVoiceService.Active.IsFreeMic = _freeMic;
            RefreshTexts();
            _hasPendingDiskSave = true;
            FlushPendingSettingsToDisk();
        }

        private void ApplyVolumesInMemory()
        {
            float m = _masterSlider != null ? _masterSlider.value : _cachedSettings.masterVolume;
            float mu = _musicSlider != null ? _musicSlider.value : _cachedSettings.musicVolume;
            float s = _sfxSlider != null ? _sfxSlider.value : _cachedSettings.sfxVolume;
            _cachedSettings.masterVolume = m;
            _cachedSettings.musicVolume = mu;
            _cachedSettings.sfxVolume = s;
            RefreshValueLabels(m, mu, s);

            if (AudioDirector.Active != null)
            {
                AudioDirector.Active.SetVolumes(m, mu, s, saveToDisk: false);
            }
        }

        private void RefreshValueLabels(float m, float mu, float s)
        {
            if (_masterVal != null) _masterVal.text = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(m * 100f));
            if (_musicVal != null) _musicVal.text = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(mu * 100f));
            if (_sfxVal != null) _sfxVal.text = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(s * 100f));
        }
    }
}
