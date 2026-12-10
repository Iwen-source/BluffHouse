#nullable enable

using System.Collections;
using System.Linq;
using BluffHouse.Core;
using BluffHouse.Game.Art;
using BluffHouse.Game.Table;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>通过正式牌桌入口验证 WAL 蒙皮模型与第一人称隐藏行为。</summary>
    public sealed class TableCharacterTests
    {
        /// <summary>验证默认对手是带有完整表情形态键的正式 WAL。</summary>
        [UnityTest]
        public IEnumerator Should_MountWalWithEightBlendShapes_When_LoadingTable()
        {
            DebugSeatOverride.SetRuntimeOverrideForTest(0);
            try
            {
                yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);

                SeatView wal = WalSeat();
                SkinnedMeshRenderer face = wal.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Single(renderer => renderer.sharedMesh != null && renderer.sharedMesh.blendShapeCount == 8);
                Assert.AreEqual(2, wal.SeatIndex);
                Assert.AreEqual("char.wal", wal.CharacterLocKey);
                Assert.IsTrue(face.enabled);
                Animator? animator = wal.GetComponentInChildren<Animator>();
                Assert.IsNotNull(animator);
                Assert.IsTrue(animator!.isHuman && animator.avatar.isValid);
                Assert.IsNotNull(wal.GetComponentInChildren<CharacterExpressionDriver>());
                var eye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
                Vector3 viewport = TableController.Active!.CameraRig!.MainCamera!.WorldToViewportPoint(eye.position);
                Assert.Greater(viewport.z, 0f);
                Assert.That(viewport.x, Is.InRange(0.05f, 0.95f));
                Assert.That(viewport.y, Is.InRange(0.05f, 0.95f));
            }
            finally
            {
                DebugSeatOverride.SetRuntimeOverrideForTest(null);
            }
        }

        /// <summary>验证本机席位的所有蒙皮模型和阴影隐藏，并可恢复原状态。</summary>
        [UnityTest]
        public IEnumerator Should_HideSkinnedRenderersAndShadows_When_WalBecomesLocalSeat()
        {
            DebugSeatOverride.SetRuntimeOverrideForTest(0);
            try
            {
                yield return SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);

                SeatView wal = WalSeat();
                SkinnedMeshRenderer[] renderers = wal.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.IsNotEmpty(renderers);
                Assert.IsTrue(renderers.Any(renderer => renderer.enabled && renderer.shadowCastingMode != ShadowCastingMode.Off));
                var original = renderers.Select(renderer => (renderer.enabled, renderer.shadowCastingMode)).ToArray();

                TableController? table = TableController.Active;
                Assert.IsNotNull(table);
                DebugSeatOverride.SetRuntimeOverrideForTest(2);
                table!.ApplyLocalSeatPerspective(2);
                Assert.AreEqual(2, table.ActiveLocalSeat);
                foreach (SkinnedMeshRenderer renderer in renderers)
                {
                    Assert.IsFalse(renderer.enabled, renderer.name);
                    Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode, renderer.name);
                }

                DebugSeatOverride.SetRuntimeOverrideForTest(0);
                table.ApplyLocalSeatPerspective(0);
                CollectionAssert.AreEqual(original,
                    renderers.Select(renderer => (renderer.enabled, renderer.shadowCastingMode)).ToArray());
            }
            finally
            {
                DebugSeatOverride.SetRuntimeOverrideForTest(null);
            }
        }

        private static SeatView WalSeat() => Object.FindObjectsByType<SeatView>(FindObjectsSortMode.None)
            .Single(seat => seat.CharacterId == CharacterCatalog.WalId);
    }
}
