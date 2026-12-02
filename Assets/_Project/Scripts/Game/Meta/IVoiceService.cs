#nullable enable

using System.Collections.Generic;
using UnityEngine;

namespace BluffHouse.Game.Meta
{
    /// <summary>牌桌语音服务抽象接口（隔离 Steam Voice 实现，支持按键说话 V / 自由麦 / 单人音量 / 静音 / 说话指示）。</summary>
    public interface IVoiceService
    {
        /// <summary>当前语音服务是否可用。</summary>
        bool IsAvailable { get; }
        /// <summary>当前是否启用自由麦（false 为按键说话 V）。</summary>
        bool IsFreeMic { get; set; }
        /// <summary>当前是否在牌桌场景中激活语音。</summary>
        bool IsTableActive { get; }
        /// <summary>本地玩家当前是否正在采集发声。</summary>
        bool IsLocalSpeaking { get; }

        /// <summary>仅在牌桌阶段开启语音，回主菜单自动关闭。</summary>
        void SetTableActive(bool active);
        /// <summary>设置指定座位的独立收听音量（0..1）。</summary>
        void SetSeatVolume(int seat, float volume);
        /// <summary>获取指定座位的独立收听音量（0..1）。</summary>
        float GetSeatVolume(int seat);
        /// <summary>查询指定座位当前是否正在说话（用于头像亮绿框）。</summary>
        bool IsSeatSpeaking(int seat);
        /// <summary>主线程每帧更新按键采集与回放。</summary>
        void Tick();
    }

    /// <summary>无 Steam 环境下的静默降级语音实现，保证无异常并支持单人音量记录。</summary>
    public sealed class NullVoiceService : IVoiceService
    {
        private readonly Dictionary<int, float> _volumes = new Dictionary<int, float>();

        /// <summary>全局当前激活的语音服务（平台层启动后可替换为 SteamVoiceService）。</summary>
        public static IVoiceService Active { get; set; } = new NullVoiceService();

        /// <summary>不可用（静默降级）。</summary>
        public bool IsAvailable => false;
        /// <summary>自由麦配置项。</summary>
        public bool IsFreeMic { get; set; }
        /// <summary>牌桌激活状态。</summary>
        public bool IsTableActive { get; private set; }
        /// <summary>按键说话模式下本地测试按键反馈（仅 UI 指示，不采集音频）。</summary>
        public bool IsLocalSpeaking => IsTableActive && !Application.isBatchMode && (IsFreeMic || Input.GetKey(KeyCode.V));

        /// <summary>更新牌桌语音激活状态。</summary>
        public void SetTableActive(bool active) => IsTableActive = active;

        /// <summary>设置座位独立音量。</summary>
        public void SetSeatVolume(int seat, float volume) => _volumes[seat] = Mathf.Clamp01(volume);

        /// <summary>查询座位独立音量。</summary>
        public float GetSeatVolume(int seat) => _volumes.TryGetValue(seat, out float v) ? v : 1f;

        /// <summary>无远端语音流，仅对本地座位返回说话指示。</summary>
        public bool IsSeatSpeaking(int seat) => false;

        /// <summary>空轮询。</summary>
        public void Tick() { }
    }
}
