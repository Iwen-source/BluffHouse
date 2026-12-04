#nullable enable

using System.Collections;
using System.Collections.Generic;
using System.IO;
using BluffHouse.Game.Bootstrap;
using BluffHouse.Game.Presentation;
using BluffHouse.Game.Table;
using BluffHouse.UI.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BluffHouse.Tests.PlayMode
{
    /// <summary>C1(P1-01/P1-02/P1-03) 3D手牌安全区、四分辨率边缘锚点、UI防穿透与双模式相机验收测试。</summary>
    public sealed class UiLayoutAndCameraTests
    {
        [UnityTest]
        public IEnumerator Should_Hide2DHandButtons_And_KeepAll20CardCornersAboveBottomSafeZone_When_TableSceneLoaded()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Table", LoadSceneMode.Additive);
            while (loadOp != null && !loadOp.isDone) yield return null;

            GameObject canvasGo = CreateTestCanvas(new Vector2(1280f, 720f));
            using AppFlow flow = new AppFlow();
            try
            {
                TableController? ctrl = TableController.Active;
                Assert.IsNotNull(ctrl, "TableController.Active 不应为空");
                Assert.IsNotNull(ctrl!.HandView, "HandView 不应为空");
                Assert.IsNotNull(ctrl.CameraRig, "CameraRig 不应为空");

                Camera? cam = ctrl.CameraRig!.MainCamera;
                Assert.IsNotNull(cam, "TableMainCamera 不应为空");

                TableHud hud = CreateHud(canvasGo.transform, flow);
                hud.SetHas3DSceneBackground(true);
                for (int i = 0; i < 5; i++)
                {
                    Transform? cardBtn = hud.transform.Find("TableHudRoot/Card_" + i);
                    Assert.IsNotNull(cardBtn, $"应存在 Card_{i}");
                    Assert.IsFalse(cardBtn!.gameObject.activeSelf, $"3D 模式下 Card_{i} 必须隐藏");
                }

                HandView hand = ctrl.HandView!;
                hand.SyncHandImmediate(new[] { 0, 13, 26, 39, 5 });
                yield return null;

                Transform? anchor = hand.HandAnchor;
                Assert.IsNotNull(anchor, "HandAnchor 不应为空");

                // 测量改动前坐标的 20 角点投影
                Vector3 oldLocalPos = new Vector3(0.14f, -0.22f, 0.44f);
                Quaternion oldLocalRot = Quaternion.Euler(14f, 0f, 0f);
                anchor!.localPosition = oldLocalPos;
                anchor.localRotation = oldLocalRot;
                yield return null;
                Measure20CardCorners(cam!, hand.HandCards, out float oldMinX, out float oldMaxX, out float oldMinY, out float oldMaxY);
                Vector3 oldAnchorVp = cam!.WorldToViewportPoint(anchor.position);

                // 恢复改动后坐标并测量 20 角点投影
                hand.ApplyDefaultHandAnchorPose();
                yield return null;
                Measure20CardCorners(cam, hand.HandCards, out float newMinX, out float newMaxX, out float newMinY, out float newMaxY);
                Vector3 newAnchorVp = cam.WorldToViewportPoint(anchor.position);

                string summary =
                    $"[C1-HandProjection]\n" +
                    $"Before: localPos={oldLocalPos}, localEuler=(14,0,0), anchorVP=({oldAnchorVp.x:F4},{oldAnchorVp.y:F4}), 20Corners X=[{oldMinX:F4},{oldMaxX:F4}] Y=[{oldMinY:F4},{oldMaxY:F4}]\n" +
                    $"After : localPos={anchor.localPosition}, localEuler={HandView.DefaultHandAnchorLocalEuler}, anchorVP=({newAnchorVp.x:F4},{newAnchorVp.y:F4}), 20Corners X=[{newMinX:F4},{newMaxX:F4}] Y=[{newMinY:F4},{newMaxY:F4}]";
                string logDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs");
                Directory.CreateDirectory(logDir);
                File.WriteAllText(Path.Combine(logDir, "c1_hand_projection.log"), summary);
                Debug.Log(summary);

                Assert.GreaterOrEqual(newMinY, 0.14f, $"5 张牌 20 角点最低 viewportY={newMinY:F4} 必须 >= 0.14（高于底部 12% 安全区）");
                Assert.LessOrEqual(newMaxY, 0.55f, "手牌最高点不应遮挡桌面中央");
                Assert.GreaterOrEqual(newMinX, 0.05f, "最左牌不应出左屏");
                Assert.LessOrEqual(newMaxX, 0.95f, "最右牌不应出右屏");
            }
            finally
            {
                Object.Destroy(canvasGo);
            }

            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync("Table");
            while (unloadOp != null && !unloadOp.isDone) yield return null;
        }

        [Test]
        public void Should_KeepZeroOverlapAndInBounds_AcrossFourCanvasSizes()
        {
            // 方案 A：按 Expand(1280x720) 规则直接给测试 Canvas RectTransform 设四组目标尺寸 + ForceUpdateCanvases 实测包围盒
            (string label, float w, float h)[] cases =
            {
                ("1920x1080", 1280f, 720f),
                ("1600x900", 1280f, 720f),
                ("979x498", 720f * (979f / 498f), 720f),
                ("2560x1080", 720f * (2560f / 1080f), 720f)
            };

            using AppFlow flow = new AppFlow();
            GameObject canvasGo = CreateTestCanvas(new Vector2(1280f, 720f));
            try
            {
                // 使用独立 ViewportFrame 模拟四组 Expand 等效画布尺寸，避免 Overlay Canvas 被编辑器 GameView 覆写
                GameObject frameGo = new GameObject("ViewportFrame", typeof(RectTransform));
                frameGo.transform.SetParent(canvasGo.transform, false);
                RectTransform frameRt = frameGo.GetComponent<RectTransform>();
                frameRt.anchorMin = new Vector2(0.5f, 0.5f);
                frameRt.anchorMax = new Vector2(0.5f, 0.5f);
                frameRt.pivot = new Vector2(0.5f, 0.5f);
                frameRt.anchoredPosition = Vector2.zero;

                TableHud hud = CreateHud(frameGo.transform, flow);
                hud.SetHas3DSceneBackground(true);

                string[] mustInBounds =
                {
                    "TableHudRoot/TopBar",
                    "TableHudRoot/BannerBar",
                    "TableHudRoot/SelfPlate",
                    "TableHudRoot/VoicePlate",
                    "TableHudRoot/SettingsBtn",
                    "TableHudRoot/LeaveTableBtn",
                    "TableHudRoot/SeatPlate_0",
                    "TableHudRoot/SeatPlate_3",
                    "TableHudRoot/BottomBar/ActionBar",
                    "TableHudRoot/BottomBar/ControlsHint"
                };

                for (int idx = 0; idx < cases.Length; idx++)
                {
                    string label = cases[idx].label;
                    float w = cases[idx].w;
                    float h = cases[idx].h;
                    frameRt.sizeDelta = new Vector2(w, h);
                    Canvas.ForceUpdateCanvases();

                    Rect canvasRect = new Rect(-w * 0.5f, -h * 0.5f, w, h);
                    foreach (string path in mustInBounds)
                    {
                        RectTransform? rt = hud.transform.Find(path) as RectTransform;
                        Assert.IsNotNull(rt, $"缺少控件 {path}");
                        Rect b = GetBoundsInCanvas(rt!, frameRt);
                        Assert.GreaterOrEqual(b.xMin, canvasRect.xMin - 1f, $"{label} {path} 左越界");
                        Assert.LessOrEqual(b.xMax, canvasRect.xMax + 1f, $"{label} {path} 右越界");
                        Assert.GreaterOrEqual(b.yMin, canvasRect.yMin - 1f, $"{label} {path} 下越界");
                        Assert.LessOrEqual(b.yMax, canvasRect.yMax + 1f, $"{label} {path} 上越界");
                    }

                    Rect actionRect = GetBoundsInCanvas((RectTransform)hud.transform.Find("TableHudRoot/BottomBar/ActionBar")!, frameRt);
                    Rect hintRect = GetBoundsInCanvas((RectTransform)hud.transform.Find("TableHudRoot/BottomBar/ControlsHint")!, frameRt);
                    float actionTopNorm = (actionRect.yMax - canvasRect.yMin) / h;
                    Assert.LessOrEqual(actionTopNorm, 0.12f, $"{label} ActionBar 顶边归一化高度 {actionTopNorm:F4} 必须 <= 0.12");
                    Assert.GreaterOrEqual(actionRect.yMin, hintRect.yMax - 0.5f, $"{label} ActionBar 不得压住 ControlsHint");
                }
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void Should_LimitParallaxAndSupportRightDragReturn_When_CameraRigUpdated()
        {
            GameObject rigGo = new GameObject("C1_TestCameraRig");
            GameObject camGo = new GameObject("Cam");
            camGo.transform.SetParent(rigGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            CameraRig rig = rigGo.AddComponent<CameraRig>();
            try
            {
                rig.Configure(cam, new Vector3(0f, CameraRig.SeatedEyeHeight, -0.95f), new Vector3(0f, 0.75f, 0f));

                // 默认模式猛移鼠标：必须限幅在 ±8° / ±5°
                for (int i = 0; i < 20; i++)
                {
                    rig.StepLookInput(10f, 10f, rightHeld: false, rightDown: false, middleDown: false, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                }

                Assert.LessOrEqual(Mathf.Abs(rig.CurrentYaw), CameraRig.ParallaxMaxYawDegrees + 0.05f, "默认模式 Yaw 必须 <= 8°");
                Assert.LessOrEqual(Mathf.Abs(rig.CurrentPitch - CameraRig.BasePitchDegrees), CameraRig.ParallaxMaxPitchDegrees + 0.05f, "默认模式 Pitch 偏移必须 <= 5°");

                // 指针在 UI 上移动鼠标：角度应回落且不继续甩动
                float yawBeforeUi = Mathf.Abs(rig.CurrentYaw);
                for (int i = 0; i < 15; i++)
                {
                    rig.StepLookInput(15f, -15f, rightHeld: false, rightDown: false, middleDown: false, keyYawAxis: 0f, pointerOverUi: true, deltaTime: 0.02f);
                }

                Assert.Less(Mathf.Abs(rig.CurrentYaw), yawBeforeUi, "指针位于 UI 上时不应继续累加甩头");

                // 右键拖拽大幅环顾
                rig.StepLookInput(0f, 0f, rightHeld: true, rightDown: true, middleDown: false, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                for (int i = 0; i < 25; i++)
                {
                    rig.StepLookInput(5f, 0f, rightHeld: true, rightDown: false, middleDown: false, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                }

                Assert.Greater(rig.CurrentYaw, 35f, "按住右键拖拽应支持大幅环顾");

                // 松开右键 0.35s 平滑回正
                for (int i = 0; i < 20; i++)
                {
                    rig.StepLookInput(0f, 0f, rightHeld: false, rightDown: false, middleDown: false, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                }

                Assert.AreEqual(0f, rig.CurrentYaw, 0.2f, "松开右键 0.35s 后应回正到 0°");
                Assert.AreEqual(CameraRig.BasePitchDegrees, rig.CurrentPitch, 0.2f, "松开右键 0.35s 后俯仰应回正");

                // 再次环顾后按中键立刻回正
                for (int i = 0; i < 10; i++)
                {
                    rig.StepLookInput(-6f, 0f, rightHeld: true, rightDown: false, middleDown: false, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                }

                Assert.Less(rig.CurrentYaw, -15f);
                rig.StepLookInput(0f, 0f, rightHeld: false, rightDown: false, middleDown: true, keyYawAxis: 0f, pointerOverUi: false, deltaTime: 0.02f);
                Assert.AreEqual(0f, rig.CurrentYaw, 0.01f, "按中键应立刻回正");
            }
            finally
            {
                Object.DestroyImmediate(rigGo);
            }
        }

        [Test]
        public void Should_DisableCameraLook_When_ModalPanelOpens()
        {
            GameObject rigGo = new GameObject("C1_TestCameraLock");
            Camera cam = rigGo.AddComponent<Camera>();
            CameraRig rig = rigGo.AddComponent<CameraRig>();
            try
            {
                rig.Configure(cam, new Vector3(0f, CameraRig.SeatedEyeHeight, -0.95f), new Vector3(0f, 0.75f, 0f));
                rig.SetLookEnabled(false);
                Quaternion before = rig.transform.rotation;

                for (int i = 0; i < 15; i++)
                {
                    rig.StepLookInput(8f, -6f, rightHeld: true, rightDown: false, middleDown: false, keyYawAxis: 1f, pointerOverUi: false, deltaTime: 0.02f);
                }

                Assert.AreEqual(0f, Quaternion.Angle(before, rig.transform.rotation), 0.01f, "SetLookEnabled(false) 时相机必须完全锁定");
                rig.SetLookEnabled(true);
                Assert.IsTrue(rig.IsLookEnabled);
            }
            finally
            {
                Object.DestroyImmediate(rigGo);
            }
        }

        [UnityTest]
        public IEnumerator Should_Ignore3DCardClick_When_PointerOverUiButton()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Table", LoadSceneMode.Additive);
            while (loadOp != null && !loadOp.isDone) yield return null;

            try
            {
                TableController? ctrl = TableController.Active;
                Assert.IsNotNull(ctrl);
                ctrl!.ApplyLocalSeatPerspective(0);
                HandView hand = ctrl.HandView!;
                Camera cam = ctrl.CameraRig!.MainCamera!;

                hand.SetInteractionLocked(false);
                hand.SyncHandImmediate(new[] { 0, 13, 26, 39, 5 });
                yield return new WaitForFixedUpdate();
                Physics.SyncTransforms();

                Vector3 cardCenter = hand.HandCards[2].transform.position;
                Vector3 dir = (cardCenter - cam.transform.position).normalized;
                Ray ray = new Ray(cam.transform.position, dir);

                // 指针在 UI 上：必须拦截，选中数量 = 0
                bool clickedOverUi = hand.TryProcessPointerClick(ray, pointerOverUi: true);
                Assert.IsFalse(clickedOverUi, "指针在 UI 上时不得穿透选中 3D 牌");
                Assert.AreEqual(0, hand.SelectedCardIds.Count, "UI 遮挡点击后选中数量必须为 0");

                // 指针不在 UI 上：正常选中 1 张牌
                bool clickedCard = hand.TryProcessPointerClick(ray, pointerOverUi: false);
                Assert.IsTrue(clickedCard, "直接点击 3D 手牌应成功选中");
                Assert.AreEqual(1, hand.SelectedCardIds.Count);
            }
            finally
            {
            }

            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync("Table");
            while (unloadOp != null && !unloadOp.isDone) yield return null;
        }

        private static GameObject CreateTestCanvas(Vector2 size)
        {
            GameObject go = new GameObject("C1_TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            return go;
        }

        private static TableHud CreateHud(Transform parent, AppFlow flow)
        {
            GameObject go = new GameObject("TableHud", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            TableHud hud = go.AddComponent<TableHud>();
            hud.Initialize(flow);
            return hud;
        }

        private static void Measure20CardCorners(Camera cam, IReadOnlyList<CardView> cards, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = float.MaxValue;
            maxX = float.MinValue;
            minY = float.MaxValue;
            maxY = float.MinValue;
            float hw = CardView.CardWidth * 0.5f;
            float hh = CardView.CardHeight * 0.5f;
            Vector3[] localCorners =
            {
                new Vector3(-hw, -hh, 0f),
                new Vector3(hw, -hh, 0f),
                new Vector3(-hw, hh, 0f),
                new Vector3(hw, hh, 0f)
            };

            for (int i = 0; i < cards.Count; i++)
            {
                Transform t = cards[i].transform;
                for (int c = 0; c < localCorners.Length; c++)
                {
                    Vector3 vp = cam.WorldToViewportPoint(t.TransformPoint(localCorners[c]));
                    if (vp.x < minX) minX = vp.x;
                    if (vp.x > maxX) maxX = vp.x;
                    if (vp.y < minY) minY = vp.y;
                    if (vp.y > maxY) maxY = vp.y;
                }
            }
        }

        private static Rect GetBoundsInCanvas(RectTransform rt, RectTransform canvasRt)
        {
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = canvasRt.InverseTransformPoint(corners[i]);
                if (local.x < minX) minX = local.x;
                if (local.x > maxX) maxX = local.x;
                if (local.y < minY) minY = local.y;
                if (local.y > maxY) maxY = local.y;
            }

            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }
    }
}
