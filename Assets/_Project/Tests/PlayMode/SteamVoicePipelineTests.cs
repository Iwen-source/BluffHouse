#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using BluffHouse.Game.Meta;
using BluffHouse.Platform.Steam;
using NUnit.Framework;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>在本地内存回环中验证 Steam 语音路由、解码与远端播放。</summary>
    public sealed class SteamVoicePipelineTests
    {
        private const ulong LocalSteamId = 101UL;
        private const ulong RemoteSteamId = 202UL;
        private const ulong OtherSteamId = 303UL;
        private const int VoiceChannel = 7;
        private const int SampleRate = 24000;

        /// <summary>验证本机发声只投递到已绑定的其他真人席位，并丢弃越界长度。</summary>
        [Test]
        public void Should_BroadcastToOtherHumanSeatsOnly_When_LocalVoicePacketEmitted()
        {
            using Pipeline local = new Pipeline(LocalSteamId);
            local.Relay.BindSeat(0, LocalSteamId);
            local.Relay.BindSeat(1, RemoteSteamId);
            local.Relay.BindSeat(2, 0UL);
            local.Relay.BindSeat(3, OtherSteamId);

            byte[] packet = { 1, 2, 3 };
            local.Voice.EmitLocalVoicePacketForTest(packet, packet.Length);
            local.Voice.EmitLocalVoicePacketForTest(packet, 0);
            local.Voice.EmitLocalVoicePacketForTest(packet, packet.Length + 1);
            local.Voice.EmitLocalVoicePacketForTest(new byte[8193], 8193);

            CollectionAssert.AreEqual(new[] { RemoteSteamId, OtherSteamId }, local.Transport.SentTargets);
        }

        /// <summary>验证远端采集事件通过回环和语音轮询，解码并创建对应席位的流式播放源。</summary>
        [Test]
        public void Should_DecodeAndEnqueuePlayback_When_RemoteVoicePacketReceived()
        {
            bool decoded = false;
            byte[] packet = { 5, 6, 7 };
            using Pipeline local = new Pipeline(LocalSteamId, DecodeRemote);
            using Pipeline remote = new Pipeline(RemoteSteamId);
            local.Relay.BindSeat(0, LocalSteamId);
            local.Relay.BindSeat(1, RemoteSteamId);
            remote.Relay.BindSeat(0, LocalSteamId);
            remote.Transport.Peer = local.Transport;

            local.Transport.QueueIncoming(LocalSteamId, new byte[] { 8 });
            local.Transport.QueueIncoming(OtherSteamId, new byte[] { 9 });
            remote.Voice.EmitLocalVoicePacketForTest(packet, packet.Length);
            Assert.IsFalse(local.Playback.HasPlaybackSource(1));
            local.Voice.Tick();

            Assert.IsTrue(decoded);
            Assert.IsTrue(local.Playback.HasPlaybackSource(1));
            Assert.IsFalse(local.Playback.HasPlaybackSource(0));

            bool DecodeRemote(int seat, byte[] payload, int length, out float[] pcm, out int rate)
            {
                Assert.AreEqual(1, seat);
                Assert.AreEqual(3, length);
                CollectionAssert.AreEqual(packet, payload);
                decoded = true;
                return DecodePcm(seat, payload, length, out pcm, out rate);
            }
        }

        /// <summary>验证已静音的同桌发送方在解码前被过滤，且不会创建播放源。</summary>
        [Test]
        public void Should_DropRemoteVoice_When_SenderIsMuted()
        {
            using Pipeline local = new Pipeline(LocalSteamId, FailIfDecoded);
            local.Relay.BindSeat(1, RemoteSteamId);

            // 只修改运行时静音集合，避免测试写入玩家的持久化设置。
            FieldInfo? field = typeof(ModerationService).GetField("_muted", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            HashSet<ulong> muted = (HashSet<ulong>)field!.GetValue(ModerationService.Instance)!;
            bool added = muted.Add(RemoteSteamId);
            try
            {
                Assert.IsTrue(ModerationService.Instance.IsMuted(RemoteSteamId));
                local.Transport.QueueIncoming(RemoteSteamId, new byte[] { 3 });
                local.Relay.PollAndDispatch();
                Assert.IsFalse(local.Playback.HasPlaybackSource(1));
                Assert.AreEqual(0, local.Playback.GetQueuedSampleCount(1));
            }
            finally
            {
                if (added) muted.Remove(RemoteSteamId);
            }
        }

        /// <summary>验证离桌事件停止已有播放，并让采集轮询停止分发排队语音。</summary>
        [Test]
        public void Should_StopPlaybackAndClearBuffers_When_TableDeactivated()
        {
            using Pipeline local = new Pipeline(LocalSteamId);
            local.Relay.BindSeat(1, RemoteSteamId);
            local.Transport.QueueIncoming(RemoteSteamId, new byte[] { 3 });
            local.Relay.PollAndDispatch();
            Assert.IsTrue(local.Playback.HasPlaybackSource(1));

            local.Transport.QueueIncoming(RemoteSteamId, new byte[] { 4 });
            local.Voice.SetTableActive(false);
            local.Voice.Tick();
            local.Relay.PollAndDispatch();

            Assert.IsFalse(local.Playback.HasPlaybackSource(1));
            Assert.AreEqual(0, local.Playback.GetQueuedSampleCount(1));
            Assert.AreEqual(1, local.Transport.PendingCount);
        }

        /// <summary>验证 Steam 不可用时，原生传输的初始化、收发和释放均安全返回。</summary>
        [Test]
        public void Should_DegradeSilently_When_SteamUnavailable()
        {
            Assert.DoesNotThrow(() =>
            {
                using SteamNetworkingVoiceTransport transport = new SteamNetworkingVoiceTransport(_ => true, () => false);
                transport.SendUnreliable(RemoteSteamId, VoiceChannel, new byte[] { 1 }, 1);
                transport.PollIncoming(VoiceChannel, (_, _, _) => Assert.Fail("Steam 不可用时不应收到语音包。"));
            });
        }

        private static bool DecodePcm(int seat, byte[] payload, int length, out float[] pcm, out int rate)
        {
            pcm = new[] { payload[0] / 255f, 0f };
            rate = SampleRate;
            return true;
        }

        private static bool FailIfDecoded(int seat, byte[] payload, int length, out float[] pcm, out int rate)
        {
            pcm = Array.Empty<float>();
            rate = SampleRate;
            Assert.Fail("静音语音不应进入解码器。");
            return false;
        }

        private sealed class Pipeline : IDisposable
        {
            internal Pipeline(ulong steamId, SteamVoiceRelay.RemoteVoiceDecoder? decoder = null)
            {
                Transport = new LoopbackTransport(steamId);
                Relay = new SteamVoiceRelay(Voice, Playback, Transport, decoder ?? DecodePcm);
                Relay.SetLocalSteamId(steamId);
                Voice.OnTicked += Relay.PollAndDispatch;
                Voice.OnTableActiveChanged += OnTableActiveChanged;
                Voice.SetTableActive(true);
            }

            internal SteamVoiceService Voice { get; } = new SteamVoiceService();
            internal SteamVoicePlayback Playback { get; } = new SteamVoicePlayback();
            internal LoopbackTransport Transport { get; }
            internal SteamVoiceRelay Relay { get; }

            /// <summary>清理回环链路及其播放资源。</summary>
            public void Dispose()
            {
                Voice.OnTicked -= Relay.PollAndDispatch;
                Voice.OnTableActiveChanged -= OnTableActiveChanged;
                Relay.Dispose();
                Playback.Dispose();
                Voice.Dispose();
            }

            private void OnTableActiveChanged(bool active)
            {
                if (!active) Playback.StopAll();
            }
        }

        private sealed class LoopbackTransport : ISteamVoiceTransport
        {
            private readonly ulong _steamId;
            private readonly Queue<(ulong Sender, byte[] Payload)> _incoming = new Queue<(ulong, byte[])>();

            internal LoopbackTransport(ulong steamId) => _steamId = steamId;

            internal List<ulong> SentTargets { get; } = new List<ulong>();
            internal LoopbackTransport? Peer { get; set; }
            internal int PendingCount => _incoming.Count;

            /// <summary>记录发送目标，同步将压缩帧复制到回环对端。</summary>
            public void SendUnreliable(ulong targetSteamId, int channel, byte[] payload, int length)
            {
                Assert.AreEqual(VoiceChannel, channel);
                SentTargets.Add(targetSteamId);
                if (Peer == null || Peer._steamId != targetSteamId) return;

                byte[] copy = new byte[length];
                Array.Copy(payload, copy, length);
                Peer.QueueIncoming(_steamId, copy);
            }

            /// <summary>在语音通道消费内存中的待接收语音包。</summary>
            public void PollIncoming(int channel, Action<ulong, byte[], int> onPacket)
            {
                Assert.AreEqual(VoiceChannel, channel);
                while (_incoming.TryDequeue(out var packet)) onPacket(packet.Sender, packet.Payload, packet.Payload.Length);
            }

            internal void QueueIncoming(ulong sender, byte[] packet) => _incoming.Enqueue((sender, packet));

            /// <summary>清理回环对端和剩余数据。</summary>
            public void Dispose()
            {
                Peer = null;
                _incoming.Clear();
            }
        }
    }
}
