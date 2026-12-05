# BluffHouse 项目状态记录

## M0（已完成）
- 完成内容：在 D 盘完成 Unity 6000.0.85f2 LTS URP 工程初始化，交付纯 C# 9 规则内核 `BluffHouse.Core`（`noEngineReferences=true`）、16 条 EditMode 单元测试与 `SimRunner` 批量模拟器。
- 验收结果：编译 0 error / 0 warning；EditMode 测试 `16/16 Passed`；SimRunner 1000 局 `OK games=1000 avgTurns=85.85 avgRoulette=18.38 p95Turns=183`；额外 10000 局 `OK games=10000 avgTurns=84.37 avgRoulette=17.89 p95Turns=173`。
- 遗留问题：Unity 6 `-runTests` 命令行不可与 `-quit` 同用（否则会提前退出跳过测试执行），后续验收统一不加 `-quit`。
- 下一步：进入 M1（落地 R01–R20 边界规则、3 个 AI 大脑、FNV-1a 回放校验与 10000 局平衡报告 `docs/BALANCE.md`）。
- 改动文件：`AGENTS.md`, `.gitignore`, `Packages/manifest.json`, `ProjectSettings/**`, `Assets/_Project/Scripts/Core/**`, `Assets/_Project/Tests/EditMode/**`, `Assets/_Project/Tools/SimRunner/**`, `docs/**`。

## M1（已完成）
- 完成内容：落地 R01–R20 全部边界规则（拆出 `RouletteService` 与 `RoundResolver` 保持单文件 ≤ 400 行）、实现 `RandomBrain`/`GreedyBrain`/`BayesianBrain` 与 `AiPlayer`、实现 FNV-1a `StateHash` 与 `ReplayRunner`、扩展 `SimRunner` 生成 `Logs/balance.csv` 与 `docs/BALANCE.md`。
- 验收结果：编译 0 error / 0 warning；EditMode 测试 `44/44 Passed`（16 条旧测试未改 + 28 条新测试）；10000 局 mixed 压测 `OK games=10000 fails=0 avgTurns=75.58 avgRoulette=17.98 p95Turns=152 firstWin=24.40% replayOk=100/100`，最强最弱单席胜率差 19.27 个百分点（< 25%）。
- 遗留问题：无。
- 下一步：进入 M2（安装 FishNet 4.7.4；实现协议层、LoopbackSession/FishNetSession、MatchServer、MatchClient、灰盒 UI 与 6 条 PlayMode 测试）。
- 改动文件：`Assets/_Project/Scripts/Core/{Ai,Replay,Rules,State,Events}/**`, `Assets/_Project/Tests/EditMode/{EdgeCaseTests,AiBrainTests,ReplayTests}.cs`, `Assets/_Project/Tools/SimRunner/SimRunner.cs`, `docs/{BALANCE,STATE}.md`。

## M2（已完成）
- 完成内容：引入 FishNet 4.7.4 至 `Assets/ThirdParty/FishNet`；实现手写小端二进制协议与 `MessageSpy` 抓包钩子、`INetworkSession`（`LoopbackSession` 与 `FishNetSession`）、Host 权威 `MatchServer`/`ClientRegistry`/`TurnTimer`/`ServerEventDispatcher`、客户端 `MatchClient`/`ClientStateMirror`、启动流 `GameBootstrap`/`AppFlow`、四屏纯色 uGUI 灰盒界面及 `Boot.unity` 启动场景。
- 验收结果：编译 `Assets/_Project` 0 error / 0 warning；EditMode 回归 `44/44 Passed`；PlayMode 联机验收 `6/6 Passed`（四端完整对局、越权拒收、防冒充座位且不断线、`DealPrivate` 严格单播、`PlayAccepted` 10 字节无牌面、断线 5s 重连恢复手牌与 TurnSeq）；`Core/` 相对 `m1-done` 零改动。
- 遗留问题：实机多开（编辑器 + Build 127.0.0.1:7777）人工联机体验待用户本机打开 `Boot.unity` 实测。
- 下一步：按需进入 M3（Steamworks.NET 20.2.0+、Steam Lobby、SteamNetworkingSockets SDR 中继与无 Steam 回落直连），或先进入 M4（3D 酒吧包间、第一人称坐姿、3D 手牌与轮盘演出、音频与 UI 精修）。
- 改动文件：`Assets/ThirdParty/FishNet/**`, `Assets/_Project/Scripts/{Net,Game,UI}/**`, `Assets/_Project/Tests/PlayMode/**`, `Assets/_Project/Scenes/Boot.unity`, `Assets/_Project/Tools/SimRunner/GreyboxSceneBuilder.cs`, `docs/STATE.md`。

## M3（自动化已验收，待双机人工验收后打 tag `m3-done`）
- 完成内容：引入官方 `Steamworks.NET 2025.165.0`（SDK 1.65）至 `Assets/ThirdParty/Steamworks.NET/`；交付独立平台程序集 `BluffHouse.Platform.Steam`（`SteamConfig`、`SteamLobbyMember`、`SteamService`、`SteamPresence`、`SteamLobbyService`、`SteamInviteHandler`、`SteamSocketDriver`、`SteamTransport`、`SteamFlowBridge`）；集成 `AppFlow`/`GameBootstrap`/主菜单与大厅 UI 的 Steam P2P 接管与无 Steam 自动回落直连模式；`Core/`、`MatchServer.cs`、`ClientStateMirror.cs` 及既有 4 个业务 asmdef 零改动。
- 验收结果：编译 `Assets/_Project` 0 error / 0 warning；全项目 `.cs` 单文件均 ≤ 400 行；无硬编码 AppID（`480`）；EditMode 全量 `47/47 Passed`（含 `Steam_LobbyKeys_AreStable` 等 3 条新增）；PlayMode 全量 `9/9 Passed`（M2 6 条 + 真 Tugboat UDP 2 条 + `Steam_Transport_FallsBack_WhenUnavailable` 1 条）。
- 待人工实机验收项（`docs/13-P3-Steam接入.md` §5.2）：① 两台机器 Steam 好友邀请进房 ② 不同网络（手机热点）SDR 中继连通 ③ 4 人满员拒绝第 5 人 ④ 对局中断网 10s 自动重连 ⑤ 房主关游戏全员回主菜单 ⑥ 不开 Steam 启动回落直连模式。
- 下一步：完成上述双机 Steam 人工验收后打 `m3-done`，或直接推进 M4（3D 酒吧场景、第一人称牌桌与轮盘演出、音效与 UI 精修）。
- 改动文件：`Assets/ThirdParty/Steamworks.NET/**`, `Assets/_Project/Scripts/Platform/Steam/**`, `Assets/_Project/Scripts/Game/Bootstrap/{AppFlow,GameBootstrap}.cs`, `Assets/_Project/Scripts/UI/Screens/{GreyboxUiFactory,MainMenuScreen,LobbyScreen}.cs`, `Assets/_Project/Tests/{EditMode/SteamLobbyKeyTests,PlayMode/SteamFallbackTests,PlayMode/FishNetUdpTests}.cs`, `docs/STATE.md`。

## M4（自动化已验收，待实机画质与录屏人工验收后打 tag `m4-done`）
- 完成内容：绑定 URP 管线资产（`BluffHouse_URP_Asset`、`BluffHouse_URP_Renderer`）与后处理 `TablePostProcessProfile`（Bloom / Vignette / ColorAdjustments）；生成 2048×2048 扑克牌图集（52 面 + 1 复古酒馆牌背）、酒吧环境贴图、4 个原创半身角色 Prefab（酒保/赌徒/女郎/老头）与 20 个合成 WAV 音效资产及 `AudioBank`；交付 `Localizer`、`Loc_zh-Hans.csv`、`AudioDirector`（支持轮盘 12dB 压低、0.5s 扣扳机静音窗与 `settings.json` 持久化）、`CameraRig`（1.15m 坐姿、`yaw ±70°`/`pitch ±25°`）、`CardView`/`HandView`（1.2mm 3D 扇形手牌）、`SeatView`、`RevolverView`、`EventPlayer`、`TableController`、`Table.unity` 6×6×3m 封闭酒吧包间及全本地化 8px 栅格 4px 圆角三态 UI 重做；`Core/` 与 `Net/` 零改动。
- 验收结果：编译 `Assets/_Project` 0 error / 0 warning；单文件行数全 ≤ 400；0 非 URP 材质；EditMode 全量 `50/50 Passed`（含 M4 资产/URP/本地化/音量持久化 3 条新增）；PlayMode 全量 `10/10 Passed`（含 `TableScene_PlaysFullPresentationSequence_WithoutErrors` 完整发牌→出牌→质疑翻牌→轮盘→中弹→结算演出流）。
- 待人工实机验收项（`docs/14-P4-表现层与发布.md` §4）：1080p 与 720p 帧率/Draw Call/SetPass 面板核验、肉眼确认无粉色材质/占位文案、录制 60 秒对局演示视频。
- 下一步：人工验收 M4 视觉与手感后进入 M5（Steam Voice 语音、举报/屏蔽、8 个成就统计、新手引导、中英双语本地化与一键构建/上传管线）。
- 改动文件：`Assets/_Project/Art/**`, `Assets/_Project/Audio/**`, `Assets/_Project/Settings/{URP,Localization}/**`, `Assets/_Project/Scenes/{Boot,Table}.unity`, `Assets/_Project/Scripts/Game/{Audio,Localization,Presentation,Table}/**`, `Assets/_Project/Scripts/UI/Screens/**`, `Assets/_Project/Tools/SimRunner/{M4AssetBuilder,M4TableSceneBuilder}.cs`, `Assets/_Project/Tests/{EditMode/M4AssetAndLocTests,PlayMode/TablePresentationTests}.cs`, `ProjectSettings/{EditorBuildSettings,GraphicsSettings,QualitySettings}.asset`, `docs/STATE.md`。

## M5（自动化与独立 IL2CPP 出包全部实测通过，待主人统一人工审核后打 tag `m5-rc`）
- 完成内容：
  - **双语本地化**：交付 `Loc_zh-Hans.csv`、`Loc_en.csv`、`StringTable.settings.asset` 与实时切换 `Localizer`（100% 双向 key 对齐，切换即时刷新全界面并持久化至 `settings.json`）。
  - **8 成就与统计**：交付 `AchievementId`、`AchievementService`（`FIRST_WIN` / `WIN_WITHOUT_LYING` / `CALLED_THREE_IN_A_ROW` / `SURVIVE_FIVE_SPINS` / `WIN_WITH_ONE_CARD` / `FULL_HOUSE` / `NIGHT_OWL` / `COMEBACK`，支持 `ach_test <id>` 命令与 `achievements.json` 持久化）及 `SteamAchievementSync`。
  - **举报与屏蔽**：交付 `PrivacyMask`（SteamID 仅输出后 4 位）、`ModerationService`（`moderation.json` 持久化 + `reports.jsonl` 追加记录 + 复制举报 ID）与牌桌席位弹窗 `ModerationPanel`。
  - **语音系统**：交付 `IVoiceService` / `NullVoiceService` 与 `SteamVoiceService`（基于 Steamworks.NET 2025.165.0 `SteamUser.GetVoice` / `DecompressVoice`，默认按键说话 `V`，支持切换自由麦、单人音量、静音屏蔽过滤、说话头像亮绿框、离桌自动关闭与无 Steam 静默降级）。
  - **新手引导与合规入口**：交付 3 步气泡引导 `TutorialService` / `TutorialOverlay`（看牌→出牌→质疑，支持跳过且持久化不再弹出）、`PrivacyPanel`、`AchievementsPanel` 与打开日志目录按钮。
  - **一键构建与发布管线**：交付 `M5BuildTool.cs`、`Tools/build.ps1`、`Tools/upload_steam.ps1`、`Tools/app_build.vdf`、`Tools/depot_build.vdf`、`docs/StorePage.md`、`docs/Playtest.md`；PlayerSettings 已配置 IL2CPP + .NET Standard 2.1 + Managed Stripping Level = Low + `0.5.0`。
- 验收结果：
  - 静态审计：`Assets/_Project` 编译 0 error / 0 warning；全项目 `.cs` 单文件均 ≤ 400 行；`Core/` 与 `Net/` 零改动。
  - 自动化测试：EditMode 全量 `54/54 Passed`（含 M5 双语对齐、8 成就逻辑与 `ach_test`、举报脱敏、引导跳过 4 条新增）；PlayMode 全量 `11/11 Passed`（含 M5 语音降级 1 条新增）。
  - 独立出包实测：`Tools/build.ps1` 一次性构建成功，纯净发布目录 `Build/Windows/BluffHouse.exe` 体积 **110.23 MB**（< 500 MB），分发包 `Build/BluffHouse-Windows-0.5.0.zip` 体积 **37.1 MB**；真机冷启动 `BluffHouse.exe` 5s 稳定运行且 `Player.log` **0 错误**。
- 待主人统一人工审核项：双机 Steam 联机与语音实测、编辑器 1080p/720p 帧率/Draw Call 实测、中英界面肉眼复核与 60s 演示录屏；全部满意后可依次打 `m3-done` / `m4-done` / `m5-rc` tag。
- 改动文件：`Assets/_Project/Settings/Localization/**`, `Assets/_Project/Scripts/Game/{Audio,Localization,Meta,Table}/**`, `Assets/_Project/Scripts/Platform/Steam/{SteamVoiceService,SteamAchievementSync,SteamFlowBridge}.cs`, `Assets/_Project/Scripts/UI/Screens/**`, `Assets/_Project/Tools/SimRunner/M5BuildTool.cs`, `Assets/_Project/Tests/{EditMode/M5MetaAndLocalizationTests,PlayMode/M5VoiceAndUiTests}.cs`, `Tools/{build.ps1,upload_steam.ps1,app_build.vdf,depot_build.vdf}`, `docs/{StorePage,Playtest,STATE}.md`, `ProjectSettings/ProjectSettings.asset`。

## 审计修复阶段（A1 ~ A4、B1 ~ B2.5 已完成）
- **A1（`6312837`，tag `a1-passed`）**：修复 `P0-01`（接入 `BluffHouse_CJK_Fallback_SDF` 动态中文字体回退，消除豆腐块与青色花屏）、`P0-02`（开启 `runInBackground` 消除失焦断连）、`P0-03`（修复进牌桌时中文 CSV 覆盖英文词表）。
- **A2（`659835a` + `4caf888`，tag `a2-passed`）**：修复 `P0-04`（3D 扑克牌双面正向网格与独立牌背 UV，消除翻转镜像与牌背透视，补齐验收截图与测试证据）。
- **B1 / B2 / B2.5（`7548e60` / `f7c297a` / `f7fc609`）**：完成酒馆光照/桌布材质/法线/ACES 后处理、MeshKit 程序化网格与 L 形酒馆重建、陈设补全与背景氛围人群。**美术在此冻结**，原 B3 角色重塑及剩余美术欠账统一登记至 `docs/BACKLOG.md`（`ART-01` ~ `ART-04`）。
- **A3（`d373203`，tag `a3-passed` + 墙钟复验）**：修复 `P0-05`（服务端 `PresentationGate` 权威演出门控、AI 1.0~1.8s 思考节奏、移除全局 `Time.timeScale` 改局部慢放曲线、客户端队列积压 `>= 4` 合并快进）；并补齐真实 UDP headless 服务端 + 客户端墙钟实测 `Should_WaitOverEightWallClockSeconds_When_HeadlessServerAndClientStartMatch`（从 `StartMatch` 到人类按钮首次可点击真实耗时 `8029ms`，日志见 `Logs/a3_wallclock_verify.log`）。
- **A4（`342b0f6`，tag `a4-passed`）**：修复 `P0-06`（按 `MySeat` 动态配置 `CameraRig.Configure(cam, seatPosition, tableCenter)`、隐藏本机模型并同步关闭 `shadowCastingMode` 消除残留人形阴影、构建期去硬编码、所有方位基准改用相机 `localForward/localRight`、新增仅 Editor/Development 生效的 `DebugSeatOverride`）。验收：`editmode_a4.xml` `54/54`、`playmode_a4.xml` `16/16`、`docs/evidence/a4/` 6 张截图齐全。
- **C1（tag `c1-passed`）**：修复 `P1-01` / `P1-02` / `P1-03`（3D 模式下隐藏 2D 灰盒选牌按钮；`HandAnchor` 移至 `(-0.035, -0.140, 0.56)` / `Euler(10°,0,0)`，5 张牌 20 角点最小 `viewportY = 0.1714` 严格高于 12% 底部安全区；右下独立 `ActionBar` 顶边 ≤ `10.6%` 零重叠；`HandView` 增加 `IsPointerOverGameObject()` 防穿透且右键专职环顾、`Esc` 清空选牌；`CameraRig` 改增量阻尼轻视差 `±8°/±5°` + 右键/键盘 `±70°/±25°` 环顾与 `0.35s` 回正、中键/双击立刻回正，4 类弹窗打开自动锁定镜头；`CanvasScaler` 改 `Expand`，`TableHud` 全边缘锚点）。验收：`Logs/editmode_c1.xml` `54/54`、`Logs/playmode_c1.xml` `22/22`、`docs/evidence/c1/` 10 张截图齐全。
- **C2（tag `c2-passed`）**：修复 `P1-06`（`TableHud` 改为订阅 `ClientStateMirror.OnStateChanged`，战局事件即时抢占横幅 + `3.5s` 自动淡出，`RoundResetMsg` 强制清空，`ErrorMsg` 独立 `2.5s` Toast 不覆盖横幅）、`P1-07`（`MatchServer` 超时自动出牌后立刻向超时玩家单播私有 `SnapshotMsg`，`MatchClient.SubmitPlayCards` 本地校验 `MyHandIds` 拦截幽灵牌）、`P1-10`（`AppFlow.IsSoloMatch` 严格区分单人/多人：单人教程暂停服务端逻辑时钟且绝不动 `Time.timeScale`、关闭后重算 deadline，多人绝不暂停且切为左上角非阻塞提示条）；并顺手修复中英 CSV `Esc` 取消文案、`Seat -1` 兜底「未知玩家」与 `ControlsHint` 上移 8px。验收：`Logs/editmode_c2.xml` `54/54`、`Logs/playmode_c2.xml` `27/27`、`docs/evidence/c2/` 15 张截图齐全。
- **C3（tag `c3-passed`）**：修复 `P1-04`（全局唯一 `DontDestroyOnLoad` `AudioDirector`、移除 `Table.unity` 与 `M4TableSceneBuilder` 冗余 `AudioDirector` 与 12 个序列化子 `AudioSource`、生成真实 `Assets/_Project/Audio/BluffHouse.mixer` 含 `Master/Music/SFX/Voice` 4 组与 `Default/Roulette` 2 个 Snapshot、`SceneManager.sceneLoaded` 同帧精准切换 `AudioListener` 达成全程 0 警告、`SetTriggerSilence(true)` 立即静音非心跳 `_sfxPool`、离桌恢复主菜单音频与滑条）与 `P1-09`（`LobbyPlayerInfo` 向后兼容扩展 `AccountId` + `IsBot` 同步至 `ClientStateMirror`、清除全部 `900000+seat` 伪 ID、座位卡片展示「玩家昵称（角色名）」、AI 席位灰显禁举报并提示「AI 托管席位」、Steam 持久化与直连单局内存隔离降级、`reports.jsonl` 追溯 `targetNickname / targetMaskedId / targetSource`）。验收：`Logs/editmode_c3.xml` `56/56`、`Logs/playmode_c3.xml` `30/30`、`Logs/c3_audio_cycle.log`、`Logs/c3_reports_sample.jsonl`、`docs/evidence/c3/` 5 张截图齐全。
- **C4（tag `c4-passed`）**：修复 `P2-06`（`SnapshotMsg` 向后兼容补齐 `LastPlaySeat` + `DeadlineMs`，开局/重连首帧即下发 `LobbyStateMsg` + 初始 `SnapshotMsg`，4 条进桌路径首帧 HUD 均显示真实回合数/真实昵称/非 0 秒；全部 9 个 UI 面板改为具名 `OnLanguageChanged` 并在 `OnDestroy` 退订；`SettingsPanel` 滑条拖动 3s 零写盘、松手单次写盘）、`P1-08`（`ResultScreen.OnClickPlayAgain` 移除 `ReturnToLobby` 改为表内直接 `StartMatch(0)` 且 5 连点幂等；`GreyboxAppRoot` 建立 `TableSceneState` 串行互斥状态机），并收口 C3 5 项界面回归（右上贴边中性色 AI 轻提示不阻挡出牌、机器人全中文昵称无 `Bot_`、左上角移除「座位 0（存活）」改角色名、合并「上一手」与战局/错误横幅为 `TopBar` 下唯一单行横条）。验收：`Logs/editmode_c4.xml` `58/58`、`Logs/playmode_c4.xml` `34/34`、`docs/evidence/c4/` 7 张截图与 `Logs/c4_*.log` 齐全。
- **C5（tag `c5-passed`）**：根治 C4 手牌计数矛盾（新增服务端/客户端 `[INVARIANT]` 断言复现 `handCounts=0 vs myCards=5`、修复淘汰席位未清 `MyHandIds`、出牌受理立即下发私有 `SnapshotMsg`、`ClientStateMirror` 防同回合重复扣减与 `MatchClient` 同回合防重发，重连后 `visual == myCards == handCounts` 且零 `[INVARIANT]` 触发）、修复 `P2-01`（`#if UNITY_EDITOR || DEVELOPMENT_BUILD` 彻底移除 Release 成就作弊框，实测 Release 构建运行验证 `hasCmdInput=False, hasRunCmdBtn=False`）、`P2-02`（成就页顶部真实局数/胜场/胜率统计条，`MatchStartMsg` 向后兼容追加 `HumanPlayerCount` 权威判定 `FULL_HOUSE`）、`P2-03`（质疑 `0~0.3s` `unscaledTime` 防抖）、`P2-04`（按钮内边距与自适应字号防折行、设置页语言按钮高亮）、`P2-05`（大厅/举报底部改 `HorizontalLayoutGroup(MiddleCenter)`、进出大厅重置 Ready、直连展示局域网 IP:端口并一键复制；踢人/AI 难度登记 `docs/BACKLOG.md` 为 `POST-01`），并收口 C4 遗留（5 面板销毁退订用例、滑条未变不写盘、全 `IsBot` 席位常显 `[AI]` 徽标 + `2.5s` 说明条）。验收：`Logs/editmode_c5.xml` `59/59`、`Logs/playmode_c5.xml` `38/38`、`docs/evidence/c5/` 9 张截图齐全。
- **C6（tag `c6-passed`）**：修复 `P2-07`（`GameBootstrap.ApplyFrameRateCap` 全局默认 120 FPS 并关闭 `vSyncCount=0` 消除冲突，`AudioSettingsData` 与 `SettingsPanel` 暴露 60/120/144 三档持久化与中英词条；`FishNet.Demos.asmdef` 与 `Synapse.asmdef` 通过 `defineConstraints` 排除未使用代码编译，并按 Unity 6 标准 API 修复 `FishNet` 源码编译警告，零 `#pragma warning disable` 达成 C# 编译阶段 0 条 `CS` 警告 / 0 错误）、补齐出包脚本化（新增 `Tools/BuildRelease.ps1` 与 `C6ReleaseBuilder.cs`，严格 `BuildOptions.None` + IL2CPP 输出 `Builds/Release/` 并自动清理 `*_ButDontShipItWithYourGame` 与 `*_DoNotShip` 目录后保留产物供复核）、修复 Release 成就页隐藏调试行后空洞（`VerticalLayoutGroup` + `ContentSizeFitter` 自适应高度 `530px`、最后一行与关闭按钮间隙 `8px`），并完成清空 `persistentDataPath` 后的真机 Release 首次安装 + 帧率 + 完整一局统计累加验收（主菜单 `119.9 FPS`、牌桌 `119.9 FPS`、首次启动 `0 局 0 胜 / 8 成就全未解锁`、完赛后 `1 局 0 胜` 准确累加）。
  - **构建警告口径说明（`Logs/build_release_c6.log` L6988）**：全过程 `BuildSummary` 为 `warnings=3 errors=0`（C# 脚本编译阶段 `CS` 警告为 0，3 条均来自 IL2CPP 阶段 Bee 后处理对 Unity 自带包 `[Unity.TextMeshPro]` 3 个大方法——`TMPro.TMP_TextParsingUtilities::.cctor()`、`TMPro.TextMeshPro::GenerateTextMesh()`、`TMPro.TextMeshProUGUI::GenerateTextMesh()`——因方法体较大而拆分独立 `.cpp` 文件的提示，见 L4891 / L4913 / L4935）。该 3 条属于 Unity 官方包内 IL2CPP 编译期拆分提示，不影响运行时功能与性能，**无需业务侧处理**。
  - 验收：`Logs/editmode_c6.xml` `62/62`、`Logs/playmode_c6.xml` `38/38`、`Logs/build_release_c6.log`（`BuildSummary: warnings=3 errors=0`，C# `CS` 诊断 0 警告 0 错误）、`Logs/c6_release_run.log`、`docs/evidence/c6/` 5 张截图与盘上清理后的 `Builds/Release/` 产物齐全。
- **D1（交付验证批次，零业务代码改动）**：
  - **代码边界**：零业务逻辑/存档逻辑改动；仅在 `MainMenuScreen.cs` 右下角增加极简版本号戳 `v0.9.0 (c6-wrap)`（读取 `Application.version`），并经授权扩展非业务验收探针 `ReleaseVerifyRunner.cs` / `ReleaseVerifyRunner.D1.cs`（仅 `-d1-verify=` 命令行激活）用于非交互桌面下的跨进程实测。
  - **跨启动持久化实测（7 步 a~g 全部通过，日志见 `Logs/d1_persistence.log`）**：① 设置修改（主 `0.30` / 音乐 `0.40` / 音效 `0.50` / `English` / `60 FPS`）关闭进程并确认 `Get-Process` 为空后重启完整读回，与 `settings.json` 原文完全一致；② 真实打满一整局单人 AI 对局（`winnerSeat=1`, `mySeat=0`，自然解锁 `CALLED_THREE_IN_A_ROW`）关闭并确认退出后重开，统计准确保持 `totalMatches=1, totalWins=0` 且 `CALLED_THREE_IN_A_ROW` 保持已解锁（与 `achievements.json` 一致）；③ 清空 `persistentDataPath` 后首次启动→关闭→二次启动均正常退出无崩溃，统计仍为 `0`。实测零新发现缺陷（无须登记 `FINDINGS.md`）。
  - **可分发包与试玩文档**：新增 `Tools/PackageRelease.ps1`，产出 `Builds/BluffHouse_v0.9.0_win64.zip`（`48,966,349 bytes / 46.7 MB`，SHA256：`0867EB5D6C759BCC0D533874E211616C5DC33196E77D151D2FDA6EE7A6C2253D`）；交付 `docs/PLAYTEST_GUIDE.md` 与 `docs/PLAYTEST.md`（9 项空表）。
  - **资产记账**：`docs/art/textures/` 下 4 张 albedo 贴图（`brick/carpet/poster/wood`）已提交入库并注明尚未接入场景材质（见 `BACKLOG.md` `ART-02`），消除未跟踪悬挂文件。
- **审计缺陷进度（`docs/AUDIT_REPORT.md`）**：24 项已修 **22 项**（`P0-01` ~ `P0-06`、`P1-01` ~ `P1-04`、`P1-06` ~ `P1-10`、`P2-01` ~ `P2-07`），剩余 **2 项**：
  - P0 剩余 1 项：`P0-07`（Steam 语音 P2P 传输与 3D 播放链路，待排期 **A5**）
  - P1 剩余 1 项：`P1-05`
  - P2 全部清零（0 项）
  - 美术欠账 4 项 + 延后功能 1 项：见 `docs/BACKLOG.md`（`ART-01` ~ `ART-04`、`POST-01`）
