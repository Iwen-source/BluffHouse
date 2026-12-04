#nullable enable

using System;
using BluffHouse.Game.Audio;

namespace BluffHouse.Game.Meta
{
    /// <summary>第一局 3 步新手引导状态机（看牌 → 出牌 → 质疑），支持随时跳过并持久化至 settings.json。</summary>
    public sealed class TutorialService
    {
        private static readonly string[] StepKeys =
        {
            "ui.tut.step1",
            "ui.tut.step2",
            "ui.tut.step3"
        };

        private readonly string? _settingsPathOverride;
        private int _currentStep = -1;
        private bool _completed;

        /// <summary>全局唯一新手引导服务实例。</summary>
        public static TutorialService Instance { get; } = new TutorialService(null);

        /// <summary>当前引导是否处于展示中。</summary>
        public bool IsActive => !_completed && _currentStep >= 0 && _currentStep < StepKeys.Length;

        /// <summary>引导是否已经完成或跳过。</summary>
        public bool IsCompleted => _completed;

        /// <summary>当前步骤索引（0..2；未激活为 -1）。</summary>
        public int CurrentStepIndex => _currentStep;

        /// <summary>当前步骤对应的本地化文案 key。</summary>
        public string CurrentStepKey => IsActive ? StepKeys[_currentStep] : string.Empty;

        /// <summary>当前是否为最后一步（第 3 步）。</summary>
        public bool IsLastStep => _currentStep == StepKeys.Length - 1;

        /// <summary>引导状态或步骤变化通知。</summary>
        public event Action? OnChanged;

        /// <summary>初始化新手引导服务并从 settings.json 读取已完成标记。</summary>
        public TutorialService(string? settingsPathOverride)
        {
            _settingsPathOverride = settingsPathOverride;
            _completed = AudioSettingsStore.Load(_settingsPathOverride).tutorialCompleted;
        }

        /// <summary>进入牌桌时调用：若尚未完成引导，则启动第 1 步气泡。</summary>
        public void TryStartForMatch()
        {
            if (_completed) return;
            if (_currentStep < 0)
            {
                _currentStep = 0;
                OnChanged?.Invoke();
            }
        }

        /// <summary>在当前会话中重新激活新手引导（不改写磁盘持久化标记，供重播引导与验收使用）。</summary>
        public void RestartForSession()
        {
            _completed = false;
            _currentStep = 0;
            OnChanged?.Invoke();
        }

        /// <summary>玩家点击“我知道了”推进至下一步，第 3 步后标记完成并持久化。</summary>
        public void Advance()
        {
            if (!IsActive) return;
            _currentStep++;
            if (_currentStep >= StepKeys.Length)
            {
                CompleteAndPersist();
            }
            else
            {
                OnChanged?.Invoke();
            }
        }

        /// <summary>玩家点击“跳过引导”，立即关闭并持久化，后续不再弹出。</summary>
        public void Skip()
        {
            CompleteAndPersist();
        }

        private void CompleteAndPersist()
        {
            _completed = true;
            _currentStep = -1;
            AudioSettingsData data = AudioSettingsStore.Load(_settingsPathOverride);
            data.tutorialCompleted = true;
            AudioSettingsStore.Save(data, _settingsPathOverride);
            OnChanged?.Invoke();
        }
    }
}
