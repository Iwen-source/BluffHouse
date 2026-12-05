# BluffHouse 美术欠账与延后事项（Backlog）

> **说明**：B1 / B2 / B2.5 完成后美术阶段已冻结，以下美术欠账统一在此建档追踪，后续单独排期处理，不混入 P0/P1 功能修复批次。

| 编号 | 事项 | 现状与问题 | 相关资源 / 参考 | 状态 |
| :--- | :--- | :--- | :--- | :---: |
| **ART-01** | 角色重塑（原 B3 计划） | 当前 4 名牌桌角色模型无五官、无腿，仅由基础圆柱/方块堆叠而成，缺乏面部朝向与心理博弈辨识度 | `Assets/_Project/Art/`、原 B3 计划 | 待排期 |
| **ART-02** | 贴图接入 | 已有 4 张 albedo 贴图落盘但尚未接入酒馆场景材质 | `docs/art/textures/brick_albedo.png`（砖墙）<br>`docs/art/textures/wood_albedo.png`（木地板）<br>`docs/art/textures/poster_vintage.png`（旧海报）<br>`docs/art/textures/carpet_albedo.png`（地毯） | 待排期 |
| **ART-03** | 枪械模型替换 | 当前左轮手枪为简单方块拼接，缺乏真实机械轮廓与金属质感 | `RevolverView` / `M4AssetBuilder` | 待排期 |
| **ART-04** | 桌面发色与对手逆光剪影 | 桌面绿色仍偏荧光，与目标深绿绒布质感有差距；对手席位在逆光角度下呈纯黑剪影（见 `docs/evidence/a4/` 验收截图） | `docs/evidence/a4/`、`Table.unity` 灯光与桌布材质 | 待排期 |
| **POST-01** | 大厅房主踢人入口与 AI 难度切换 | C5 范围裁剪移出：大厅 UI 房主踢人按钮与 AI 难度选择（Random / Greedy / Bayesian），解锁条件：核心玩法验收通过后 | `LobbyScreen.cs`、`MatchServer.cs`、`Core/Ai/` | 延后（核心玩法验收后） |
| **PATCH-01** | FishNet 4.7.4 第三方源码消警告补丁 | C6 为消除 Unity 6000.0 LTS 下的第三方 `CS0618` / `CS0162` / `CS0414` 警告，修改了 FishNet 8 个 `.cs` 源码文件与 2 个 `.asmdef` 排除约束；升级 FishNet 时须核对并按需重新应用 | `Assets/ThirdParty/FishNet/**`（详见下方台账） | 升级时复核 |
| **PATCH-02** | 试玩版临时验收探针（正式发布前必须删除） | 为在非交互桌面环境下驱动 Release 包跨进程验收，`ReleaseVerifyRunner` 未加 `#if DEVELOPMENT_BUILD` 守卫（仅命令行 `-c6-verify=` / `-d1-verify=` 激活，正常启动零介入）；正式发布前必须删除或加编译守卫 | `Assets/_Project/Scripts/UI/Screens/ReleaseVerifyRunner.cs`、`ReleaseVerifyRunner.D1.cs` | 正式发布前删除 |
| **TEST-01** | PlayMode 测试未隔离本机 `persistentDataPath/settings.json` | 本机 `persistentDataPath/settings.json` 若存在 `targetFrameRate=60`，`GameBootstrap.Awake()` 会将帧率锁在 60 FPS，导致 `FishNetUdp_HostSoloVs3Ai_CompletesFullMatch` 与 `Should_WaitOverEightWallClockSeconds_When_HeadlessServerAndClientStartMatch` 2 条帧步进/墙钟用例失败。复现：在 `settings.json` 写入 `"targetFrameRate": 60` 后直接运行 PlayMode。建议：在测试基类 `SetUp` 中显式重置 `Application.targetFrameRate` 与测试专用持久化路径，彻底隔离本机存档 | `Assets/_Project/Tests/PlayMode/{FishNetUdpTests,PacingAndFastForwardTests}.cs`、`AudioSettingsStore.cs` | 待排期 |

## 第三方源码补丁台账（PATCH-01）

为在 Unity `6000.0.85f2` 下不使用 `#pragma warning disable` 达成 C# 编译阶段 0 `CS` 警告，C6（基线 `c5-passed` → `c6-passed`）对 `Assets/ThirdParty/FishNet/` 应用了以下最小补丁：

### 1. 修改的 FishNet 源码文件（8 个 `.cs`）

| # | 文件路径（均在 `Assets/ThirdParty/FishNet/` 下） | 修改内容 | 修改原因 |
| :-: | :--- | :--- | :--- |
| 1 | `Runtime/Generated/Component/Prediction/RigidbodyState.cs` | 将 2 处 `#if UNITY_6000_1_OR_NEWER` 改为 `#if UNITY_6000_0_OR_NEWER` | Unity 6000.0 LTS 已将 `Rigidbody2D.isKinematic` 标为 `[Obsolete]`，启用上游已写好的 `rb.bodyType` 分支消除 2 条 `CS0618` |
| 2 | `Runtime/Generated/Component/Prediction/RigidbodyPauser.cs` | 将 5 处 `#if UNITY_6000_1_OR_NEWER` 改为 `#if UNITY_6000_0_OR_NEWER` | 同上，改用 `Rigidbody2D.bodyType` 消除 5 条 `CS0618` |
| 3 | `Runtime/Generated/Component/NetworkTransform/NetworkTransform.cs` | 将 1 处 `#if UNITY_6000_1_OR_NEWER` 改为 `#if UNITY_6000_0_OR_NEWER` | 同上，改用 `Rigidbody2D.bodyType` 消除 1 条 `CS0618` |
| 4 | `Runtime/Editor/Configuring/ConfigurationEditor.cs` | 将 3 处 `#if UNITY_6000_1_OR_NEWER` 改为 `#if UNITY_6000_0_OR_NEWER` | Unity 6000.0 LTS 已废弃 `GetScriptingDefineSymbolsForGroup` / `SetScriptingDefineSymbolsForGroup`，启用上游 `NamedBuildTarget` 分支消除 2 条 `CS0618` |
| 5 | `Upgrading/UpgradeFromMirrorMenu.cs` | 将 2 处 `#if UNITY_6000_1_OR_NEWER` 改为 `#if UNITY_6000_0_OR_NEWER` | 同上，启用上游 `NamedBuildTarget` 分支消除 2 条 `CS0618` |
| 6 | `Runtime/Transporting/Transports/Tugboat/Core/CommonSocket.cs` | 将 `StopSocket()` 中 `const bool threaded = false;` 改为 `bool threaded = false;` | 保持运行时行为不变的同时消除常量条件引发的 `CS0162`（Unreachable code detected） |
| 7 | `Runtime/Object/NetworkObject/NetworkObject.LevelOfDetail.cs` | 为 `[SerializeField] private bool _useRootLevelOfDetail` 增加 `internal bool UseRootLevelOfDetail => _useRootLevelOfDetail;` | 保留序列化字段兼容性的同时消除 `CS0414`（字段已赋值但从未读取） |
| 8 | `Runtime/Managing/Observing/ObserverManager.LevelOfDetail.cs` | 为 `[SerializeField] private float _maximumLevelOfDetailInterval` 增加 `internal float MaximumLevelOfDetailInterval => _maximumLevelOfDetailInterval;` | 同上，消除 `CS0414` |

### 2. 配套排除未使用的第三方 `.asmdef`（2 个）
- `Demos/FishNet.Demos.asmdef`：新增 `"defineConstraints": ["FISHNET_DEMOS_ENABLED"]`（排除未使用的官方示例程序集）。
- `Runtime/Transporting/Transports/Synapse/Synapse.asmdef`：新增 `"defineConstraints": ["FISHNET_SYNAPSE_ENABLED"]`（工程仅使用 `Tugboat` / `SteamTransport`，排除未引用的 Synapse 传输层）。

### 3. 升级 FishNet 时的重新应用流程
1. 升级导入新版 FishNet 后，先跑一次 `Tools/BuildRelease.ps1` 检查 `Logs/build_release_c6.log` 中的 `warning CS` 列表；
2. 若上游已将 `UNITY_6000_1_OR_NEWER` 修正为 `UNITY_6000_0_OR_NEWER` 并清理上述 `CS0162`/`CS0414`，则跳过对应项；
3. 对仍残留的项，导出基线补丁并三方合并应用：
   ```powershell
   git diff c5-passed..c6-passed -- Assets/ThirdParty/FishNet/ > fishnet_patch01.patch
   git apply --check fishnet_patch01.patch && git apply fishnet_patch01.patch
   ```
   若因上游行号变化冲突，按上表 8 个 `.cs` 与 2 个 `.asmdef` 逐项手动复核应用即可。

## 试玩版临时验收探针台账（PATCH-02）

- **定位**：试玩版临时验收探针，**正式发布前必须删除**（或整段包入 `#if UNITY_EDITOR || DEVELOPMENT_BUILD`）。
- **激活方式**：仅当启动命令行显式传入 `-c6-verify=<dir>` 或 `-d1-verify=<mode>|<dir>` 时由 `[RuntimeInitializeOnLoadMethod]` 挂载；正常双击启动不传该参数时零实例创建、零 UI 介入。
- **涉及文件清单**：
  1. `Assets/_Project/Scripts/UI/Screens/ReleaseVerifyRunner.cs`
  2. `Assets/_Project/Scripts/UI/Screens/ReleaseVerifyRunner.D1.cs`
