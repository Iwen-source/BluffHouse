#nullable enable

using System.Globalization;
using BluffHouse.Game.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BluffHouse.UI.Screens
{
    /// <summary>音频设置弹窗：提供 Master / Music / SFX 三条音量控制，即时生效并写入 settings.json。</summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private Slider? _masterSlider;
        private Slider? _musicSlider;
        private Slider? _sfxSlider;
        private TextMeshProUGUI? _masterVal;
        private TextMeshProUGUI? _musicVal;
        private TextMeshProUGUI? _sfxVal;
        private bool _updatingUi;

        /// <summary>构建音频设置面板控件。</summary>
        public void Initialize()
        {
            RectTransform backdrop = GreyboxUiFactory.CreatePanel(transform, "SettingsBackdrop", new Color(0.04f, 0.03f, 0.03f, 0.78f));
            RectTransform card = GreyboxUiFactory.CreateCardPanel(backdrop, "SettingsCard", Vector2.zero, new Vector2(560f, 360f), new Color(0.14f, 0.11f, 0.10f, 0.98f));

            GreyboxUiFactory.CreateLabel(card, "Title", GreyboxUiFactory.TextOf("ui.settings.title"), 30f, TextAlignmentOptions.Center, new Vector2(0f, 128f), new Vector2(480f, 48f));

            CreateRow(card, "Master", "ui.settings.master", 56f, out _masterSlider, out _masterVal);
            CreateRow(card, "Music", "ui.settings.music", -8f, out _musicSlider, out _musicVal);
            CreateRow(card, "Sfx", "ui.settings.sfx", -72f, out _sfxSlider, out _sfxVal);

            GreyboxUiFactory.CreateButton(card, "CloseBtn", GreyboxUiFactory.TextOf("ui.settings.close"), new Vector2(0f, -136f), new Vector2(200f, 48f), new Color(0.24f, 0.44f, 0.30f, 1f), Hide);
            gameObject.SetActive(false);
        }

        /// <summary>打开设置弹窗并从当前音频配置刷新滑块值。</summary>
        public void Show()
        {
            AudioSettingsData data = AudioDirector.Active != null
                ? new AudioSettingsData
                {
                    masterVolume = AudioDirector.Active.MasterVolume,
                    musicVolume = AudioDirector.Active.MusicVolume,
                    sfxVolume = AudioDirector.Active.SfxVolume
                }
                : AudioSettingsStore.Load();

            _updatingUi = true;
            if (_masterSlider != null) _masterSlider.value = data.masterVolume;
            if (_musicSlider != null) _musicSlider.value = data.musicVolume;
            if (_sfxSlider != null) _sfxSlider.value = data.sfxVolume;
            _updatingUi = false;
            RefreshValueLabels(data.masterVolume, data.musicVolume, data.sfxVolume);
            gameObject.SetActive(true);
        }

        /// <summary>保存设置并关闭弹窗。</summary>
        public void Hide()
        {
            ApplyCurrentVolumes(save: true);
            gameObject.SetActive(false);
        }

        private void CreateRow(
            RectTransform card,
            string id,
            string locKey,
            float y,
            out Slider slider,
            out TextMeshProUGUI valueLabel)
        {
            GreyboxUiFactory.CreateLabel(card, id + "Label", GreyboxUiFactory.TextOf(locKey), 20f, TextAlignmentOptions.MidlineLeft, new Vector2(-176f, y), new Vector2(180f, 40f));
            slider = GreyboxUiFactory.CreateSlider(card, id + "Slider", new Vector2(36f, y), new Vector2(224f, 32f), 0.8f, _ => OnSliderChanged());
            valueLabel = GreyboxUiFactory.CreateLabel(card, id + "Val", "80%", 18f, TextAlignmentOptions.MidlineRight, new Vector2(204f, y), new Vector2(80f, 40f));
        }

        private void OnSliderChanged()
        {
            if (_updatingUi) return;
            ApplyCurrentVolumes(save: true);
        }

        private void ApplyCurrentVolumes(bool save)
        {
            float m = _masterSlider != null ? _masterSlider.value : 0.85f;
            float mu = _musicSlider != null ? _musicSlider.value : 0.60f;
            float s = _sfxSlider != null ? _sfxSlider.value : 0.90f;
            RefreshValueLabels(m, mu, s);

            if (AudioDirector.Active != null)
            {
                AudioDirector.Active.SetVolumes(m, mu, s, saveToDisk: save);
            }
            else if (save)
            {
                AudioSettingsStore.Save(new AudioSettingsData { masterVolume = m, musicVolume = mu, sfxVolume = s });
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
