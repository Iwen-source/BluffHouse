#nullable enable

using System.Collections;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using BluffHouse.Net.Protocol;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>A4(P0-06) 多人联机非 Seat 0 第一人称相机、隐藏本机模型无阴影与轮盘/翻牌相机基准验收测试。</summary>
    public sealed class SeatPerspectiveTests
    {
        [UnityTest]
        public IEnumerator Should_PositionCameraAndHideLocalModelWithoutShadow_When_SeatChangesFrom0To3()
        {
            AsyncOperation? loadOp = SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp);
            while (!loadOp!.isDone) yield return null;
            yield return null;

            TableController? controller = TableController.Active;
            Assert.IsNotNull(controller);
            CameraRig? rig = controller!.CameraRig;
            Assert.IsNotNull(rig);

            Vector3[] seatPositions = controller.GetSeatPositions();
            Assert.AreEqual(4, seatPositions.Length);
            for (int a = 0; a < 4; a++)
            {
                for (int b = a + 1; b < 4; b++)
                {
                    Assert.Greater(Vector3.Distance(seatPositions[a], seatPositions[b]), 1.0f, $"Seat {a} 与 Seat {b} 锚点不能重合");
                }
            }

            Vector3 tableCenter = new Vector3(0f, 0.76f, 0f);
            SeatView[] seatViews = Object.FindObjectsByType<SeatView>(FindObjectsSortMode.None);

            try
            {
                for (int seat = 0; seat < 4; seat++)
                {
                    DebugSeatOverride.SetRuntimeOverrideForTest(seat);
                    controller.SimulateMessageForTest(new HelloAckMsg(true, (byte)seat, "tok", "seat_remap"), localSeat: seat);
                    yield return null;

                    Assert.AreEqual(seat, controller.ActiveLocalSeat);
                    Vector3 expectedPos = new Vector3(seatPositions[seat].x, CameraRig.SeatedEyeHeight, seatPositions[seat].z);
                    Assert.Less(Vector3.Distance(rig!.transform.position, expectedPos), 0.05f, $"Seat {seat} 相机位置应位于对应座位锚点");

                    Vector3 toCenter = tableCenter - expectedPos;
                    toCenter.y = 0f;
                    float dot = Vector3.Dot(rig.LocalForward.normalized, toCenter.normalized);
                    Assert.Greater(dot, 0.99f, $"Seat {seat} 相机 LocalForward 必须指向桌心");

                    // 校验仅本机模型隐藏且关闭阴影投射，其余 3 名对手可见
                    int hiddenCount = 0;
                    int visibleCount = 0;
                    for (int i = 0; i < seatViews.Length; i++)
                    {
                        MeshRenderer[] mrs = seatViews[i].GetComponentsInChildren<MeshRenderer>(true);
                        if (seatViews[i].SeatIndex == seat)
                        {
                            hiddenCount++;
                            for (int r = 0; r < mrs.Length; r++)
                            {
                                Assert.IsFalse(mrs[r].enabled, $"Seat {seat} 本机模型必须隐藏");
                                Assert.AreEqual(ShadowCastingMode.Off, mrs[r].shadowCastingMode, $"Seat {seat} 本机模型隐藏时必须关闭阴影投射");
                            }
                        }
                        else
                        {
                            visibleCount++;
                            for (int r = 0; r < mrs.Length; r++)
                            {
                                Assert.IsTrue(mrs[r].enabled, $"Seat {seat} 视角下对手 Seat {seatViews[i].SeatIndex} 必须可见");
                            }
                        }
                    }

                    Assert.AreEqual(1, hiddenCount);
                    Assert.AreEqual(3, visibleCount);
                }
            }
            finally
            {
                DebugSeatOverride.SetRuntimeOverrideForTest(null);
            }
        }

        [UnityTest]
        public IEnumerator Should_AimRevolverAwayFromLocalSeat2_When_Seat0IsTarget()
        {
            AsyncOperation? loadOp = SceneManager.LoadSceneAsync("Table", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp);
            while (!loadOp!.isDone) yield return null;
            yield return null;

            TableController? controller = TableController.Active!;
            RevolverView? revolver = Object.FindFirstObjectByType<RevolverView>();
            Assert.IsNotNull(revolver);

            try
            {
                DebugSeatOverride.SetRuntimeOverrideForTest(2);
                controller.ApplyLocalSeatPerspective(2);
                yield return null;

                Vector3[] seatPos = controller.GetSeatPositions();
                // Seat 2 视角下，左轮静止姿态与瞄准 Seat 0 时枪口均不能指向 Seat 2 自己
                Vector3 toSeat2 = (seatPos[2] - revolver!.transform.position);
                toSeat2.y = 0f;
                float restDotToSelf = Vector3.Dot(revolver.BarrelForward.normalized, toSeat2.normalized);
                Assert.Less(restDotToSelf, 0.25f, "Seat 2 视角下静止左轮枪口不应指向自己");

                yield return revolver.CoAimAndSpin(seatPos[0], 0.15f, controller.CameraRig!.LocalForward);
                Vector3 toSeat0 = seatPos[0] - revolver.transform.position;
                toSeat0.y = 0f;
                float aimDotToTarget = Vector3.Dot(revolver.BarrelForward.normalized, toSeat0.normalized);
                Assert.Greater(aimDotToTarget, 0.90f, "Seat 2 视角下轮盘指向 Seat 0 时枪口必须对准 Seat 0（背离自己）");
            }
            finally
            {
                DebugSeatOverride.SetRuntimeOverrideForTest(null);
            }
        }
    }
}
