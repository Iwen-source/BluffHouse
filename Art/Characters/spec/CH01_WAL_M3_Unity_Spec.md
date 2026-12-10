# M3 · CH01 海象（CH01_WAL）Unity 接入与验收规范（七款统一模板）

- **日期**：2026-12-08
- **源资产（只读，禁止修改）**：`Art/Characters/approved/CH01_WAL_M2_approved_v1.blend` + `Art/Characters/textures/CH01_WAL/r3/`（12 张外部 PNG，8.362 MB）
- **引擎基线**：Unity `6000.0.x` LTS + URP，C# 9，不改 `asmdef` 引用关系，不新增第三方包。

---

## 1. FBX 导出规范（Blender 5.3 后台脚本可复用）

- **导出脚本**：`Art/Characters/scripts/export_character_fbx.py`（支持 7 角色复用）。
- **导出路径**：`Assets/_Project/Art/Characters/CH01_WAL/SK_CH01_WAL.fbx`。
- **导出参数**：
  - 应用所有非 Armature 修改器（`use_mesh_modifiers=True`，保留 Armature 修改器）；
  - 朝前轴 `-Z`（`axis_forward='-Z'`，Up 轴 `Y`：`axis_up='Y'`），确保进 Unity 后角色正脸朝向 `+Z`（或与 `SeatView` 面朝桌心约定一致，实测验证）；
  - 缩放 `global_scale=1.0`，`apply_unit_scale=True`，`apply_scale_options='FBX_SCALE_ALL'`（1 单位 = 1 米）；
  - 保留 `Armature`（62 根 `JNT_` 骨骼，禁加 Leaf Bones：`add_leaf_bones=False`）与全部 8 个 `SK_` Shape Key；
  - 烘焙基础动作：至少导出呼吸循环（`Idle_Breath`）与坐姿/转身关键帧动画片段（Armature 关键帧，不依赖 Blender 驱动器）；
  - 贴图 **不内嵌**（`path_mode='AUTO'`, `embed_textures=False`），单独复制到 `Assets/_Project/Art/Characters/CH01_WAL/Textures/`。

---

## 2. 七款统一命名规范（一次定死，CH01–CH07 照抄）

- **目录**：`Assets/_Project/Art/Characters/CH0X_XXX/`
  - `SK_CH0X_XXX.fbx`（骨骼网格）
  - `PF_CH0X_XXX.prefab`（角色预制体）
  - `Materials/`：`M_CHR_XXX_HeadHand.mat`、`M_CHR_XXX_BodyOutfit.mat`、`M_CHR_XXX_Eye.mat`、`M_CHR_XXX_FurCard.mat`
  - `Textures/`：`T_CHR_XXX_{Set}_{BaseColor|Mask|Normal}.png`（Set = `HeadHand` / `BodyOutfit` / `Eye` / `FurCard`）
  - `Animations/`：`AC_CH0X_XXX.controller`、`Anim_CH0X_XXX_SeatedIdle.anim`、`Anim_CH0X_XXX_TurnLook.anim`

---

## 3. URP Lit 材质映射表（明确“烤进贴图” vs “参数复刻”）

| 材质 | Shader | BaseMap（烤进） | Metallic / Smoothness（Mask 通道） | Normal（OpenGL Y+） | 参数复刻项 |
|---|---|---|---|---|---|
| `M_CHR_WAL_HeadHand` | `Universal Render Pipeline/Lit` | `T_CHR_WAL_HeadHand_BaseColor` (sRGB) | `Mask`（R=Metallic, G=AO, A=Smoothness；若用标准 URP Lit MetallicGlossMap，请用脚本打包或拆分对应通道并注明实测映射） | `T_CHR_WAL_HeadHand_Normal` (NormalMap) | `Metallic=0`, `Smoothness=1`（由贴图 A 控制）, `OcclusionStrength=1.0` |
| `M_CHR_WAL_BodyOutfit` | `Universal Render Pipeline/Lit` | `T_CHR_WAL_BodyOutfit_BaseColor` (sRGB) | `Mask`（R=Metallic 驱动黄铜/铁箍，A=Smoothness） | `T_CHR_WAL_BodyOutfit_Normal` (NormalMap) | `Metallic=1`（由 R 遮罩控制）, `Smoothness=1`（由 A 控制）, `OcclusionStrength=1.0` |
| `M_CHR_WAL_Eye` | `Universal Render Pipeline/Lit` | `T_CHR_WAL_Eye_BaseColor` (sRGB) | `Mask`（A=Smoothness 0.88–0.92） | `T_CHR_WAL_Eye_Normal` (NormalMap) | `ClearCoat` 启用（若 URP Lit 仅标准 Lit 无 ClearCoat，用 Complex Lit 或高 Smoothness 0.95 + Specular 复刻角膜高光，写明实选 Shader） |
| `M_CHR_WAL_FurCard` | `Universal Render Pipeline/Lit` | `T_CHR_WAL_FurCard_BaseColor` (sRGB + Alpha) | `Mask`（A=Smoothness） | `T_CHR_WAL_FurCard_Normal` (NormalMap) | **Surface=Opaque**, **Alpha Clipping=On (`Cutoff=0.45`)**, **Render Face=Both**（双面不穿帮） |

> 注：严禁让 URP 把 Blender 打包的 Mask 通道误读（例如 URP Lit 的 `_MetallicGlossMap` 默认读 R=Metallic、A=Smoothness，`_OcclusionMap` 读 G=AO）。脚本中必须显式绑定 `_MetallicGlossMap` 与 `_OcclusionMap` 并在验收报告列出每个材质的 Shader、贴图槽与关键浮点值。

---

## 4. 尺度与 `SeatAnchorY` 对齐规范

- **尺度**：1 单位 = 1 米；CH01 站高约 `1.45–1.55 m`（与基线一致）。
- **入座对齐**：对接 `B2TavernGeometryBuilder.SeatAnchorY = 0.48f` 与牌桌高度/半径：
  - 坐姿状态下双脚脚底贴合酒馆地面（Y ≈ 0.00 m，不悬空不穿地）；
  - 膝盖与大腿不穿牌桌底面与桌沿；
  - 头部高度与第一人称相机安全距离匹配，不切相机近裁剪面、不挡手牌视野。
- 在验收报告中输出入座实测数值（脚底 Y、膝盖到桌底/桌沿间隙、眼高 Y、到桌心水平距离）。

---

## 5. 预算硬红线

- 单角色三角面 ≤ `25,000`（当前 `22,364` char tris / `24,378` 含可拆配件）。
- 贴图磁盘总大小 ≤ `10 MB`（当前 `8.362 MB`；贴图导入设置合理，不内嵌进 FBX）。

---

## 6. 骨骼动画与 Unity 侧 Shape Key 驱动

- **骨骼**：呼吸（`SeatedIdle`）与左右看/微转身（`TurnLook`）走 Armature 关键帧动画。
- **Shape Key（8 个 `SK_`）**：导出后在 Unity 侧通过 `SkinnedMeshRenderer.sharedMesh.blendShapeCount` 验证 8 个形态键全部保留且名称完整。
- **Unity 侧驱动组件**：在 `Assets/_Project/Scripts/Game/Art/` 新增轻量化组件 `CharacterExpressionDriver.cs`（遵循 C# 9、≤ 400 行、无 public 字段、中文 XML 注释、不改 asmdef），负责驱动：
  - 自动眨眼（随机间隔 + 平滑曲线驱动眨眼 `SK_`）；
  - 挑眉 / 说话口型接口（供上层玩法或测试调用驱动对应 `SK_`）。
- 新增 EditMode 单元测试验证 `CharacterExpressionDriver` 的眨眼/口型/挑眉权重输出边界（0–100）。

---

## 7. M3 最终验收门槛（缺一不可）

1. **FBX 导入自检报告**（`Art/Characters/audit_reports/CH01_WAL_M3_unity_report.md`）：面数、骨骼数、8 个 `SK_` 实测清单、贴图总大小、URP 材质参数表、`SeatAnchorY` 实测间隙、EditMode 测试结果 XML 路径。
2. **Unity 内酒馆实拍截图**（存 `Art/Characters/audit_reports/renders/CH01_WAL_M3_unity/`）：
   - `tavern_fpv.png`：**酒馆暖橙光、真实牌桌距离、第一人称视角**（主验收图，必须清晰看到对面座位的 CH01 海象）；
   - `tavern_seated_side.png`：入座侧视图（证明脚掌落地、膝盖不穿桌、臀部坐实 `SeatAnchorY=0.48`）；
   - `tavern_closeup.png`：酒馆暖橙光下的面部与披肩特写（验证 URP 皮肤/眼睛/毛卡/黄铜材质表现）。
3. **测试门禁**：运行 EditMode 测试并落盘 XML 到 `Logs/`，无新增编译警告，不破坏既有测试。
