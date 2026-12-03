#nullable enable

using System;
using UnityEngine;

namespace BluffHouse.Game.Bootstrap
{
    /// <summary>游戏运行时入口组件：持有唯一 AppFlow 实例并在主线程按帧轮询驱动网络层。</summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        /// <summary>当运行时创建新的 AppFlow 时通知平台桥接层挂载。</summary>
        public static event Action<AppFlow>? OnFlowCreated;

        private AppFlow? _flow;
        private bool _notifiedFlow;

        /// <summary>当前应用流程控制器。</summary>
        public AppFlow Flow
        {
            get
            {
                if (_flow == null)
                {
                    _flow = new AppFlow();
                }

                NotifyFlowCreatedOnce();
                return _flow;
            }
        }

        private void Awake()
        {
            Application.runInBackground = true;
            DontDestroyOnLoad(gameObject);
            if (_flow == null)
            {
                _flow = new AppFlow();
            }

            NotifyFlowCreatedOnce();
        }

        private void NotifyFlowCreatedOnce()
        {
            if (_notifiedFlow || _flow == null) return;
            _notifiedFlow = true;
            OnFlowCreated?.Invoke(_flow);
        }

        private void Update()
        {
            if (_flow != null)
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                _flow.Tick(nowMs);
            }
        }

        private void OnDestroy()
        {
            _flow?.Dispose();
            _flow = null;
        }
    }
}
