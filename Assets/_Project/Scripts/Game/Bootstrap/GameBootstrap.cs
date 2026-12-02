#nullable enable

using System;
using UnityEngine;

namespace BluffHouse.Game.Bootstrap
{
    /// <summary>游戏运行时入口组件：持有唯一 AppFlow 实例并在主线程按帧轮询驱动网络层。</summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        private AppFlow? _flow;

        /// <summary>当前应用流程控制器。</summary>
        public AppFlow Flow
        {
            get
            {
                if (_flow == null)
                {
                    _flow = new AppFlow();
                }

                return _flow;
            }
        }

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            if (_flow == null)
            {
                _flow = new AppFlow();
            }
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
