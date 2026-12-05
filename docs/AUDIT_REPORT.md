# 《吹牛酒馆 / BluffHouse》Unity 运行态实测与全量问题诊断报告

> **检测时间**：2026-12-03  
> **检测方式**：通过 Unity MCP 接入 `Unity 6000.0.85f2` 编辑器，加载 `Boot.unity` 进入真实 Play Mode，完整走查主菜单 → 设置（中/英切换）→ 成就 → 隐私 → 单人试玩大厅 → `Table.unity` 3D 牌桌 → 教程 → 玩家管理面板 → 离开牌桌全流程，结合 Game View 截屏、3D 俯视巡检、Console 日志、运行时对象/性能探针与源码逐行审计。  
> **说明**：本次仅执行只读运行检测与问题归档，**未修改任何项目代码、场景或配置资产**。

---

## 一、总览与优先级分布

本次实测与源码深挖共定位 **24 项明确问题**，截至 `c6-passed` 已修复 **22 项**（`P0-01` ~ `P0-06`、`P1-01` ~ `P1-04`、`P1-06` ~ `P1-10`、`P2-01` ~ `P2-07`），剩余 **2 项**待修（`P0-07`、`P1-05`）：

| 严重级别 | 总数 / 已修 | 核心影响范围 |
| :--- | :---: | :--- |
| **P0（致命阻断 / 严重破坏可玩性）** | **7 项 / 已修 6 项** | ~~全局中文变豆腐块与青色花屏~~、~~窗口失焦秒断连~~、~~切英文后进牌桌词表被中文覆写~~、~~3D 扑克牌 UV 颠倒且正反透视~~、~~服务端 0.25s AI 极速推进与表现层演出队列时空错乱~~、~~多人联机非 0 号位相机/角色全错位~~、Steam 语音传输与播放链路未接通（待后续批次处理） |
| **P1（严重体验与逻辑缺陷）** | **10 项 / 已修 9 项** | ~~3D 手牌与 2D 按钮重叠遮挡且射线穿透 UI~~、~~鼠标绝对坐标控制镜头导致点击 UI 时猛甩头~~、~~宽屏下 HUD 上下被裁切~~、~~牌桌横幅旧消息永久遮蔽新事件~~、~~超时自动出牌产生幽灵手牌~~、~~重开对局场景加载/卸载竞态~~、~~双 AudioDirector 冲突与 36 个 AudioSource 泄漏~~、霓虹灯倒挂/桌面过曝/出局穿模/牌堆贴图错乱、~~静音/屏蔽/举报使用伪造 ID~~、~~新手教程期间牌局不停表~~ |
| **P2（细节体验 / 合规 / 工程卫生）** | **7 项 / 已修 7 项** | ~~正式版 UI 暴露 `ach_test` 作弊输入框~~、~~成就页缺少统计且非房主错算真人局~~、~~质疑防误触 0.3s 间隔缺失~~、~~英文按钮溢出与语言选中态无区分~~、~~大厅/弹窗布局偏斜（踢人/AI 难度已裁剪登记 `POST-01`）~~、~~静态事件未退订与滑条高频写盘~~、~~`targetFrameRate=-1` 空转高占用与 FishNet Demos 冗余警告~~ |

---

## 二、P0 致命问题（必须优先修复）

### [已修 · `6312837` / `a1-passed`] P0-01：全局中文渲染为豆腐块（`□□□`），且导致弹窗 TMP 文字出现青色实心花屏

- **实测现象**：
  - 启动 `Boot.unity` 进入主菜单，全部中文字体均显示为方框 `□□□□`；
  - 点击「设置」打开 `SettingsPanel` 时，整个弹窗所有文字（甚至包括数字 `85%` 和英文 `English`）渲染为青蓝色实心色块；
  - Console 报错：`Unable to load font face for [Noto Sans SC]. Make sure "Include Font Data" is enabled in the Font Import Settings.`，运行时检测 `fallbackFontAssetTable[0]` 的 `atlasTexture` 尺寸为 `0x0`。
- **根因定位**：
  - [GreyboxUiFactory.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxUiFactory.cs#L231-L253)：使用 `Font.CreateDynamicFontFromOSFont(...)` 创建的动态 OS `Font` 不包含原始字体文件缓冲，Unity 6 TMP 的 `TMP_FontAsset.CreateFontAsset(Font)` 要求项目资产勾选 `Include Font Data`，直接传入 OS 动态字体必然失败并产生一张 `0x0` 损坏图集的 fallback，污染未激活弹窗首次渲染时的 SDF 采样。
- **解决方法**：
  1. **首选方案（打包开源免费字体，跨平台 100% 稳定）**：将 OFL 协议开源中文字体（如 `NotoSansSC-Regular.ttf` 或 `SourceHanSansSC-Regular.otf`）放入 `Assets/_Project/Fonts/`，通过 Editor 工具生成 `Atlas Population Mode = Dynamic` 的 `TMP_FontAsset`（如 `BluffHouse_CJK_Fallback_SDF.asset`，图集 `1024x1024` 或 `2048x2048`，Multi Atlas 勾选），并将其挂载到 `TMP_Settings.fallbackFontAssets` 或默认字体的 `fallbackFontAssetTable`。
  2. **兜底方案（若暂不打包字体）**：改用 `Font.GetPathsToOSFonts()` 查找本机真实 `.ttf/.ttc` 文件路径（优先匹配 `msyh.ttc` / `simhei.ttf` / `NotoSansSC`），调用 `TMP_FontAsset.CreateFontAsset(string fontFilePath, int faceIndex, int samplingPointSize, ...)` 创建动态图集，并在挂载前校验 `atlasTexture != null && atlasTexture.width > 0`，防止损坏 fallback 污染 TMP。

---

### [已修 · `6312837` / `a1-passed`] P0-02：窗口失焦数秒即触发 `Disconnected from host`，房主/玩家切屏直接全房掉线

- **实测现象**：
  - 在 Play Mode 点击「单人试玩（vs 3 AI）」进入大厅，当 Unity 窗口不处于前台焦点（例如弹出 Steam Overlay 邀请好友、切窗口看消息）仅数秒，自动断线并退回主菜单，状态栏显示 `Disconnected from host`。
  - 探针实测 `Application.runInBackground == False`；临时设为 `true` 后断连问题立刻消失。
- **根因定位**：
  - [ProjectSettings.asset](file:///D:/Gemini/Antigravity/workspace/BluffHouse/ProjectSettings/ProjectSettings.asset#L86)：`runInBackground: 0`；
  - 联机游戏的主机（`MatchServer`）与客户端（`MatchClient`）都在 Unity `Update()` 主循环驱动 `FishNetSession.Poll`（[GameBootstrap.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Bootstrap/GameBootstrap.cs#L50-L57)）。失焦停帧导致 LiteNetLib 心跳超时直接断连。
- **解决方法**：
  1. 在 `ProjectSettings -> Player -> Resolution and Presentation` 中开启 `Run In Background = true`（`runInBackground: 1`）。
  2. 同时在 [GameBootstrap.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Bootstrap/GameBootstrap.cs#L32-L41) 的 `Awake()` 中显式设置 `Application.runInBackground = true;` 作为双保险。

---

### [已修 · `6312837` / `a1-passed`] P0-03：切换到英文模式后进入牌桌，英文词表被中文 CSV 覆盖污染

- **实测现象**：
  - 在主菜单设置中切换为 `English`，主菜单和大厅正常显示英文；但一旦点击「开始对局」加载 `Table.unity`，牌桌中全部动态刷新的文案（目标点数、回合计时、座位列表、上一手出牌、事件横幅、质疑按钮、新手教程、玩家管理弹窗）瞬间全部变回中文（方块），只有静态按钮仍留着英文，形成中英混杂。
- **根因定位**：
  - [TableController.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/TableController.cs#L106-L111)：`Awake()` 中无条件调用了 `Localizer.LoadFromAsset(_localizationCsv)`（场景里序列化绑定的是 `Loc_zh-Hans.csv`）；
  - [Localizer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Localization/Localizer.cs#L43-L47)：`LoadFromAsset` 竟然把传入的 CSV 写进当前 `_currentLanguage` 对应的字典！因此当 `_currentLanguage == "en"` 时，中文 CSV 直接覆盖了整个英文词表 `Tables["en"]`。
- **解决方法**：
  1. 修改 [Localizer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Localization/Localizer.cs#L43-L47)：废弃往 `_currentLanguage` 盲写的设计，要求明确指定语言码 `LoadLanguageAsset(LangZhHans, csv)`，或在 `StringTableSettings` 已加载时不再重复覆盖。
  2. 修改 [TableController.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/TableController.cs#L109)：仅在 `Localizer.EntryCount == 0`（例如单独打开 `Table.unity` 调试时）才作为兜底加载 `StringTableSettings`（同时载入中英双表），不覆盖已在 `Boot.unity` 加载的双语表。

---

### [已修 · `659835a` + `4caf888` / `a2-passed`] P0-04：3D 扑克牌贴图上下颠倒且左右镜像，单 Cube 结构导致牌背透视真牌

- **实测现象**：
  - `Table.unity` 实机截图中，手牌左上角的点数与花色全部上下倒置且镜像（如 `DA` 显示为倒 `V`、`S9` 显示为倒 `6`、`S6` 显示为倒 `9`、`H3` 倒立）；
  - 牌背与牌面完全一致，从背面视角可直接看穿手牌真实点数。
- **根因定位**：
  - [HandView.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/HandView.cs#L250-L267)：直接用 `PrimitiveType.Cube` 作为单张卡牌网格，所有 6 个面共用同一个 `CardAtlasMaterial` 和同一套 `_BaseMap_ST`；
  - Unity 内置 `Cube` 面向玩家相机（`-Z` 面）的 UV 方向与 `CardAtlas.png` 图集朝向相反，且正背面无法独立贴牌面/牌背。
- **解决方法**：
  1. 在 Editor 资产构建器（`M4AssetBuilder`）中生成一个极简双面自定义牌面 `Mesh`（或由 1 个薄牌身 + 正面 Quad + 背面 Quad 组成的 `CardPrefab`）：正面 Quad 面向 `-Z`（持牌玩家视角），UV 严格校准正向；背面 Quad 面向 `+Z`，固定映射图集第 52 格（酒红金纹牌背），彻底杜绝透视和 UV 翻转。
  2. 同步修正桌面摊牌 `CoFlipReveal`（[CardView.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/CardView.cs#L147-L181)）与 `CoPlayCardsToTable` 的初始旋转，使扣牌时背面朝上、翻牌 180° 后正面朝上且字朝玩家。

---

### [已修 · `d373203` / `a3-passed`，已补真实墙钟实测 `8029ms`] P0-05：服务端 AI 0.25s 极速推进与客户端表现层演出队列彻底失步（时空错乱 + 锁死输入）

- **实测现象**：
  - 开局 40 秒内玩家未做任何操作，对局已疯狂推进到第 18 回合甚至第 41 回合；
  - 服务端在不到 1 秒内就跑完「AI 出牌 → AI 质疑 → 翻牌 → 轮盘 → 重开新一轮 → 轮到人类」，导致客户端 HUD 已经显示未来十几回合的状态，3D 动画却在播旧回合，且 `EventPlayer.IsPlaying` 持续锁死人类输入按钮，玩家思考倒计时在看动画期间就被耗尽超时。
- **根因定位**：
  - [MatchServer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Server/MatchServer.cs#L315-L326) + [TurnTimer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Server/TurnTimer.cs#L11)：`TurnTimer` 每 `250ms` 触发一次，轮到 AI 时零延迟直接执行 `ai.Act(...)`；
  - 服务端在触发质疑翻牌、左轮转膛/开枪、轮次发牌后，**未设置任何权威演出冷却窗口（Presentation Delay）**，立刻下发下一回合 `TurnStartMsg` 并开始扣减 25s 回合超时；
  - [EventPlayer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Presentation/EventPlayer.cs#L178-L191)：中弹时修改全局 `Time.timeScale = 0.35f`，拖慢本地 `Time.deltaTime` 动画，而服务端按真实系统时间前进，加剧脱节。
- **解决方法**：
  1. 在 `MatchServer` 增加服务端节奏调度（仅在 `Net/Server` 层加等待计时，不破坏 `Core` 纯确定性，且对单元测试保留可配置 `PresentationDelayScale = 0` 加速选项）：
     - AI 行动增加真实感思考延迟（如 `1.0s ~ 1.8s` 确定性伪随机）；
     - 每次产生 `ChallengeResolved` / `RouletteResult` / `RoundReset` 时，服务端按固定演出时长窗口（例如发牌 `1.0s`、出牌 `0.5s`、质疑翻牌 `1.5s`、左轮轮盘 `3.5s`）推迟下一次 AI 行动与下一个回合的 `DeadlineUnixMs` 起算时刻；
  2. 客户端移除全局 `Time.timeScale = 0.35f` 修改，改用 `Time.unscaledDeltaTime` 与局部动画速度曲线实现中弹顿帧/慢放，避免干扰网络与物理。
  3. 当 `EventPlayer` 队列积压超过阈值（如 `>= 4` 条或收到 `SnapshotMsg`）时支持快进/合并旧演出，保证声画与 HUD 始终同步。

---

### [已修 · `342b0f6` / `a4-passed`] P0-06：多人联机时非房主（Seat 1/2/3）第一人称相机与角色席位完全错位

- **实测现象 & 代码实锤**：
  - `Table.unity` 的相机永久锁死在 `Seat 0` 坐标 `(0, 1.15, -0.98)`，且永久隐藏 `Seat 0` 的 3D 角色网格；
  - 当客户端以 `Seat 1/2/3` 加入联机对局时，玩家视角仍坐在 `Seat 0` 的椅子上、看不见 `Seat 0` 房主、却在对面或侧面看到“自己”的 3D 模型，且桌面发牌/左轮瞄准方向与玩家第一人称空间方位完全错乱。
- **根因定位**：
  - [M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L75) & [M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L216-L223)：构建期硬编码 `CameraRig` 在 0 号位、硬编码 `if (i == 0)` 隐藏 0 号模型；
  - [TableController.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/TableController.cs#L70-L83)：`BindFlow` 时未根据 `_boundMirror.MySeat` 动态定位 `CameraRig` 与切换隐藏对应 `SeatView` 模型。
- **解决方法**：
  1. 在 `TableController.SyncFromCurrentState`（及收到 `HelloAckMsg` 座位重映射后）读取 `int mySeat = mirror.MySeat;`：
     - 将 `CameraRig.Configure(cam, seatPositions[mySeat], tableCenter)` 移动到本机座位对应的位置并朝向桌心；
     - 遍历 `_seatViews`，仅隐藏 `seatView.SeatIndex == mySeat` 的角色渲染器，确保其余 3 位对手全部可见；
     - 挂在 `CameraRig` 下的 `HandAnchor` 会自动随本机座位旋转对准正确方向。

---

### P0-07：Steam 语音系统未接通网络传输与播放链路（单机自嗨，双机听不到声音）

- **实测现象 & 代码实锤**：
  - 全仓检索发现：`BindSeatSteamId` 现已在 [SteamFlowBridge.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Platform/Steam/SteamFlowBridge.cs#L199) 中完成真实调用，但 `OnLocalVoicePacket`（发送订阅）与 `TryDecodeRemoteVoice`（接收解码播放）仍无业务调用；
  - 当前按住 `V` 键仅能本地采集压缩数据并让本地头像亮绿框，尚未把压缩语音包发送给房间内其他玩家，也没有接收远端语音包与 `AudioSource` 流式播放解码后的 PCM。
- **根因定位**：
  - [SteamVoiceService.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Platform/Steam/SteamVoiceService.cs#L40-L43) 与 [SteamFlowBridge.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Platform/Steam/SteamFlowBridge.cs#L85-L86)：仅实例化并挂载了服务对象，未接入网络通道与播放端。
- **解决方法**：
  1. 在 `SteamTransport` / `SteamSocketDriver` 分配独立不可靠通道（Unreliable Channel，例如 `nChannel = 1`，与游戏协议 `nChannel = 0` 隔离）专用于转发 Steam 压缩语音帧，不触碰 `Core` 与游戏协议帧；
  2. 在 `SteamFlowBridge` 中订阅 `_voiceService.OnLocalVoicePacket`，通过 P2P 向大厅内其他成员广播语音包；收到 `nChannel = 1` 语音包时按发送者 SteamID 映射座位并调用 `TryDecodeRemoteVoice`；
  3. 为每个远端席位（最多 3 个）在 `SeatView` 头部挂一个 3D `AudioSource` + 环形缓冲 `AudioClip`（或 `OnAudioFilterRead` 环形队列播放器），将解码后的 `pcmSamples` 实时送入播放，同时接入 `BindSeatSteamId` 让单人音量与静音/屏蔽真实生效。

---

## 三、P1 严重体验与逻辑缺陷

### [已修 · `c1-passed`] P1-01：3D 手牌与底部 2D 手牌按钮、操作按钮三层严重重叠，且 3D 射线穿透 UI

- **实测现象**：
  - 实机截图（`06_table_start.png` / `07_table_gameplay.png`）中，画面底部同时存在三套重叠元素：最底部的 `Play Selected / 质疑 / Pass` 按钮、上方 5 个灰盒 2D 选牌按钮（`DQ/DA/S4/H3/C3`）、以及背后的 5 张 3D 扇形扑克牌，三者叠成一团互相遮挡，完全看不清牌面；
  - 鼠标悬停/点击底部 UI 按钮时，射线直接穿透点击到后面的 3D 扑克牌。
- **根因定位**：
  - [TableHud.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/TableHud.cs#L93-L109)：M2 灰盒时期的 5 个 2D 手牌按钮（`y = -216`）在 M4 接入 3D 手牌后未隐藏/移除，且操作按钮位置（`y = -296`）直接盖在 `HandAnchor`（`localPosition = (0, -0.22, 0.44)`）的屏幕投影区域上；
  - [HandView.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/HandView.cs#L185-L219)：`Update()` 中未检测 `EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()`。
- **解决方法**：
  1. 当 3D `Table.unity` 已加载（`has3D == true`）时，隐藏 M2 遗留的 5 个 2D 灰盒选牌按钮（仅在无 3D 场景的纯灰盒测试模式下显示）；
  2. 调整 3D `HandAnchor` 位置/仰角（适当抬高或拉远，避开屏幕最底 12% 的安全区），并将 `Play / Challenge / Pass` 按钮下移收紧贴近底边或移至右侧操作栏，确保 3D 手牌与按钮零重叠；
  3. 在 `HandView.Update()` 开头加入 `if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;` 防止点击 UI 误选牌。

---

### [已修 · `c1-passed`] P1-02：`CameraRig` 直接按屏幕鼠标绝对坐标驱动镜头，点击 UI 时镜头猛烈甩头歪斜

- **实测现象**：
  - 实机运行时 `TableMainCamera` 旋转角度经常停在 `rot=(25.00, 18.95, 0.00)`，桌面偏左、右侧 NPC 被切半、正面 NPC 头被顶部 UI 挡死；
  - 每次移鼠标去点右上角「设置」或底部「出牌」，视角立刻甩向角落或死盯桌面边缘；打开「设置/举报/教程」弹窗时，背后 3D 镜头仍在跟着鼠标乱转。
- **根因定位**：
  - [CameraRig.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Presentation/CameraRig.cs#L79-L87)：无条件用 `Input.mousePosition` 归一化映射到 `±70° Yaw / ±25° Pitch`，幅度过大且不区分是否在操作 UI 或弹窗。
- **解决方法**：
  1. 改为**「温和视差 + 右键拖拽环顾」**双模式：
     - 平时仅施加极轻微的沉浸视差（例如 `±8° Yaw / ±5° Pitch`），保持 3 位对手与圆桌始终居中入画；
     - 按住鼠标右键拖拽（或按 `Q/E`、`A/D`）时才允许 `±70° Yaw / ±25° Pitch` 大幅环顾四周，松开右键可平滑回正（或保持视角并按中键/双击回正）；
  2. 当任意模态弹窗（`SettingsPanel` / `ModerationPanel` / `TutorialOverlay` / `ResultScreen`）打开时，自动调用 `CameraRig.SetLookEnabled(false)` 暂停视角转动。

---

### [已修 · `c1-passed`] P1-03：`CanvasScaler` 未配置自适应比例，宽屏视口下顶部 HUD 被截断、底部提示被挤出屏幕

- **实测现象**：
  - 在 `979x498`（约 1.97:1 宽屏）下，顶部 `TargetRank` 文字上半截贴边被切，底部 `ControlsHint`（`Mouse Look | Click 1-3 Cards...`）完全掉出屏幕可见区域。
- **根因定位**：
  - [GreyboxAppRoot.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxAppRoot.cs#L235-L238)：`CanvasScaler` 未设置 `matchWidthOrHeight`（默认 `0`，纯按宽度缩放），导致宽于 `16:9` 的窗口等效高度小于 `720px`，而 [TableHud.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/TableHud.cs#L64-L110) 所有组件均使用中心锚点 + 固定像素偏移（`+312` 到 `-336`）。
- **解决方法**：
  1. 将 `CanvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand`（或 `matchWidthOrHeight = 0.5f` 并配合锚点布局）；
  2. 将 `TableHud` 各边缘面板改用正确的**边缘锚点**：顶部栏锚定顶部中心 `(0.5, 1)`、左上状态板锚定 `(0, 1)`、右上按钮与座位列表锚定 `(1, 1)`、底部操作栏与提示锚定 `(0.5, 0)`，确保 `16:9`、`16:10`、`21:9`、`720p`、`1080p` 下均完整不裁切。

---

### [已修 · `c3-passed`] P1-04：双重 `AudioDirector` 冲突、`AudioListener` 重复警告、36 个 `AudioSource` 泄漏及离桌后主菜单永久静音

- **实测现象**：
  - 进入 `Table.unity` 时 Console 报错：`There are 2 audio listeners in the scene.`；
  - 运行时探针检测到场景内同时存在 `MenuAudioDirector`（`DontDestroyOnLoad`）和 `TableController` 两个 `AudioDirector`，且 `AudioSource` 总数高达 **36 个**（3 套 `MusicSource` / `AmbientSource` / `SfxVoice_0..9`）；
  - 离开牌桌卸载 `Table.unity` 后，`AudioDirector.Active` 变为 `null`，主菜单/大厅从此完全失去音效且设置滑条失效。
- **根因定位**：
  - [GreyboxAppRoot.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxAppRoot.cs#L168-L173)：先 `LoadSceneAsync(Table, Additive)` 再关闭 `_bootCamera`，造成加载完成瞬间双 `AudioListener` 并发；
  - [M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L99-L100)：在编辑期调用 `audioDir.Configure(...)` 生成并序列化了 12 个子 `AudioSource` 存盘，运行时 `Awake()` 因 `_initialized == false` 又额外建了 12 个；
  - [AudioDirector.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Audio/AudioDirector.cs#L127-L136)：无真正单例去重逻辑，且 `OnDestroy()` 清空静态 `Active` 后未回退到常驻的 `MenuAudioDirector`；此外 `_mixer` 与 Snapshot 未实际创建资产、`SetTriggerSilence` 未静音已播放的 SFX 池。
- **解决方法**：
  1. **统一为全局唯一常驻 `AudioDirector`**（由 `Boot.unity` 创建 `DontDestroyOnLoad` 单例），移除 `Table.unity` 上多余的 `AudioDirector` 组件和序列化的 12 个子 `AudioSource`；`TableController` 直接复用 `AudioDirector.Active`；
  2. 在 `GreyboxAppRoot.CoLoadTableScene` 中，可在加载前临时禁用 `_bootCamera` 上的 `AudioListener`（卸载恢复时再启用），消除 `2 audio listeners` 报错；
  3. 创建真实的 `BluffHouse.mixer`（含 `Master / Music / SFX / Voice` 组及 `Default / Roulette` Snapshot）并绑定到 `AudioDirector`，`SetTriggerSilence(true)` 同时将所有活跃 `_sfxPool`（非心跳）设为静音。

---

### P1-05：牌桌 3D 场景多项视觉穿帮（霓虹灯倒挂、绿桌死白过曝、出局倒地穿模、牌堆贴整张图集、0 阴影透光）

- **实测现象**（见 `07_table_gameplay.png`、`09_tavern_overview.png`）：
  1. 吧台墙上霓虹灯牌 `BLUFF HOUSE / LIARS' BAR` **整个上下倒挂**；
  2. 桌面中央在 `intensity=18` 的聚光灯 + Bloom 下**惨白过曝**，几乎看不清桌面的牌和纹路；
  3. 吊灯关闭阴影（`shadows=None`），光束直接穿透圆桌桌面照亮桌底地板，空间悬浮感强；
  4. 左侧中枪出局的赌徒模型向前倾倒 `52°`，**上半身直接穿模插进圆桌桌面**；
  5. 桌上的牌堆道具 `DeckStack` 表面直接缩印了整张 53 格扑克图集，而不是单张牌背；
  6. 4 位 NPC 模型由纯圆柱+方块拼凑，缺乏面部朝向（眼/鼻/帽檐辨识度弱），难以判断对方在看谁。
- **根因定位**：
  - 霓虹灯：[M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L126) 用 `PrimitiveType.Cube` 贴图，面向房间的 `-Z` 面 UV 倒立；
  - 过曝与透光：[M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L164-L167) `spot.intensity = 18f`、`shadows = None`；
  - 出局穿模：[SeatView.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/SeatView.cs#L156-L158) 向前扑 `Euler(52f, 0f, 18f)` + `z + 0.08f`；
  - 牌堆贴图：[M4TableSceneBuilder.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Tools/SimRunner/M4TableSceneBuilder.cs#L231-L241) 直接赋全图集材质未设牌背 UV 偏移。
- **解决方法**：
  1. 霓虹灯改为 `Quad`（朝 `-Z` 旋转 `180°` 或在纹理构建时校准朝向），验证 `BLUFF HOUSE` 正向可读；
  2. 将主吊灯 `intensity` 降至 `6~8`，调低绒布材质 `Smoothness` 至 `0.05~0.1`、降低 Bloom 强度，并为主吊灯开启低开销软阴影（或烘焙 Lightmap + 桌面假投影圆片 Blob Shadow），消除桌底透光并营造暗调暖光酒馆氛围；
  3. 修改 `SeatView.CoEliminateFall()` 为**向后仰靠椅背或侧倒**（如 `Euler(-24f, 0f, 32f)` + `new Vector3(0.06f, -0.08f, -0.06f)`），严禁侵入圆桌半径 `0.62m` 内部；
  4. 为 `DeckStack` 使用独立的单牌背材质（或通过 `MaterialPropertyBlock` 锁定第 52 格牌背 UV）；
  5. 为 4 个角色模型增加简易风格化五官/面具/领结/帽檐剪影与手部持牌姿态，提升角色辨识度与“读表情”心理博弈感。

---

### [已修 · `c2-passed`] P1-06：牌桌事件横幅 `EventBanner` 被旧错误/旧轮盘结果永久霸占，后续关键信息被吞没

- **实测现象**：
  - 实测进行到第 22 回合时，横幅里仍死死显示第 18 回合的「赌徒 扣下扳机……咔哒，空枪逃生！」，其后发生的新质疑翻牌结果完全无法显示。
- **根因定位**：
  - [ClientStateMirror.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Client/ClientStateMirror.cs#L134-L166)：`LastError`、`LastChallenge`、`LastRoulette` 一旦赋值，在后续 `TurnStartMsg` / `RoundResetMsg` 时从未清空；
  - [TableHud.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/TableHud.cs#L242-L266)：按固定 `if (LastError) -> if (LastRoulette) -> if (LastChallenge)` 优先级覆盖显示，导致一旦触发一次 `LastError` 就永久覆盖本局剩余全部事件，触发一次 `LastRoulette` 就永久覆盖后续所有 `LastChallenge`。
- **解决方法**：
  1. 在 `ClientStateMirror` 或 `TableHud` 中改为**按时间顺序记录最新一条事件横幅 + 自动淡出计时器（如 3.5 秒）**，或在 `RoundResetMsg` / 新动作事件到来时及时清理过期 `LastError`/`LastRoulette`/`LastChallenge`；
  2. 将错误提示（`ErrorMsg`）独立成一条短暂 Toast（2.5s 自动消失），不与战局播报横幅混用。

---

### [已修 · `c2-passed`] P1-07：玩家回合超时被系统自动出牌时，本地残留“幽灵手牌”长达 10 秒

- **实测现象 & 代码实锤**：
  - 玩家 25 秒超时未操作时，服务端自动打出一张牌并广播 `PlayAcceptedMsg`，但玩家手里的 2D/3D 手牌依然显示着那张已打出的牌；玩家随后若点击这张“幽灵牌”出牌，会收到服务端 `CardNotInHand` 报错。
- **根因定位**：
  - [MatchClient.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Client/MatchClient.cs#L161-L165)：仅在客户端主动调用 `SubmitPlayCards` 缓存了 `_lastPendingPlayedIds` 时才移除本地手牌；服务端超时自动出牌时 `_lastPendingPlayedIds == null`，因此 `MyHandIds` 直到最多 10 秒后的周期 `SnapshotMsg` 才被纠正。
- **解决方法**：
  1. 当服务端为超时玩家自动出牌时，在广播 `PlayAcceptedMsg` 后立刻向该超时玩家单播一次私有 `SnapshotMsg`（或 `DealPrivateMsg` 同步剩余手牌），实现毫秒级精准同步且无需改动协议结构。

---

### [已修 · `c4-passed`] P1-08：结算页点击「再来一局（Play Again）」存在 `Table.unity` 卸载与加载并发竞态

- **实测现象 & 代码实锤**：
  - 房主在结算界面点击「再来一局」时，可能出现 3D 牌桌被突然卸载变黑屏、或两个 `Table.unity` 叠加/回调丢失。
- **根因定位**：
  - [ResultScreen.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/ResultScreen.cs#L69-L73)：连续调用 `_flow.ReturnToLobby(); _flow.Client.StartMatch(0);`；
  - `ReturnToLobby()` 立即把界面切为 `Lobby`，触发 [GreyboxAppRoot.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxAppRoot.cs#L158-L161) 启动异步卸载 `CoUnloadTableScene()` 并把 `_tableSceneLoaded = false`；紧接着收到 `MatchStartMsg` 切回 `Table`，在卸载协程尚未结束时又并发触发 `CoLoadTableScene()`，引发场景踩踏。
- **解决方法**：
  1. `ResultScreen.OnClickPlayAgain()` **不要调用 `ReturnToLobby()`**，直接由房主向服务端发送 `StartMatch(0)`，保持在 `Table.unity` 内无缝开新局（`TableController` 收到 `MatchStartMsg` 本就已实现重置手牌、桌堆与角色状态）；
  2. 在 `GreyboxAppRoot` 中为 `Table.unity` 增加 `_tableSceneUnloading` 互斥状态机，确保卸载完成前绝不并发启动加载，反之亦然。

---

### [已修 · `c3-passed`] P1-09：静音 / 屏蔽 / 举报使用硬编码伪造 ID（`900000 + seat`），且支持对 AI 机器人举报/调音量

- **实测现象 & 代码实锤**：
  - 实测在单人 AI 局点击右侧「赌徒」座位卡片，直接弹出「玩家语音音量 / 静音 / 屏蔽 / 举报言语辱骂、作弊、挂机」弹窗；
  - [TableHud.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/TableHud.cs#L224) 与 [GreyboxAppRoot.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxAppRoot.cs#L133) 均使用 `(ulong)(900000 + seat)` 作为目标账号 ID，导致：
    1. 屏蔽 1 号位后，下一局换了其他好友坐在 1 号位也会被误屏蔽；
    2. `reports.jsonl` 里记录的目标账号永远是 `****0001`，完全无法追溯真实被举报玩家；
    3. 牌桌座位卡片丢失了真实玩家昵称，全部只显示固定角色名（`酒保/赌徒/女郎/老头`），多人联机分不清谁是哪个好友。
- **解决方法**：
  1. 在 `LobbyPlayerInfo` 或 `MatchStartMsg` 中同步每个座位的真实 `Name`、脱敏/真实 `AccountId` 与 `IsBot` 标记至 `ClientStateMirror`；
  2. 牌桌座位卡片显示 `玩家昵称 (角色名)`（如 `Player1 (酒保)`），对 `IsBot == true` 的座位点击时不弹出举报/语音管理弹窗（或灰显提示“AI 托管席位”）；
  3. 静音、屏蔽、举报全部绑定目标座位真实的 `SteamId/AccountId`（直连模式下则按当前会话临时 ID 处理并不持久化跨局误杀）。

---

### [已修 · `c2-passed`] P1-10：首局新手引导弹窗遮挡屏幕期间，对局与倒计时未暂停（玩家看教程直接丢 6 个回合）

- **实测现象**：
  - 实测首次进入 `Table.unity` 时，`TutorialOverlay` 正盖在屏幕中央提示“第一步·看牌”，此时背后牌桌已默默打完第 1~6 回合，甚至已经触发开枪，玩家看完 3 步教程可能直接超时或错过首轮操作。
- **根因定位**：
  - [TableController.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/TableController.cs#L81) 在 `MatchStart` 后才弹出 `TutorialOverlay`，而服务端 `MatchServer` 已立即开始推进回合与倒计时。
- **解决方法**：
  1. **单人试玩模式（Solo vs AI）**：当本地教程激活时，暂停 `MatchServer` 的 AI 推进与超时计时（或让教程以不遮挡中心牌桌的顶部/角落轻气泡展示，直到玩家点“跳过/完成”再解锁首回合计时）；
  2. **多人联机模式**：避免在开局时用大弹窗盖住牌桌，改为在**大厅界面**或牌桌角落以非阻塞小提示条展示 3 步引导，不遮挡视野与出牌操作。

---

## 四、P2 细节体验、安全合规与工程质量问题

### [已修 · `c5-passed`] P2-01：正式发布版 UI 直接暴露 `ach_test` 成就作弊输入框

- **实测现象**：`03_achievements_en.png` 中，「成就与统计」弹窗底部直接常驻 `ach_test FIRST_WIN` 输入框和 `Run Cmd` 按钮，正式玩家可直接一键刷满全部 8 个 Steam 成就。
- **根因定位**：[AchievementsPanel.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/AchievementsPanel.cs#L35-L38) 未用编译宏隔离调试入口。
- **解决方法**：用 `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 包裹 `_cmdInput` 和 `RunCmdBtn` 的创建与逻辑（或改为隐藏快捷键 `~` 仅在开发版呼出）。

---

### [已修 · `c5-passed`] P2-02：「成就与统计」页无任何统计数据展示，且非房主客户端错误解锁 `FULL_HOUSE` 成就

- **实测现象 & 代码实锤**：
  - `AchievementService` 已经持久化保存了 `TotalMatches` 和 `TotalWins`，但 [AchievementsPanel.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/AchievementsPanel.cs#L26-L77) 完全没有渲染任何统计数字；
  - [TableController.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Game/Table/TableController.cs#L234)：非房主客户端因 `_flow.Server == null`，直接用 `_boundMirror.PlayerCount` 当作人类玩家数，导致跟 AI 打满 4 人局也会误解锁“4 名真人局（`FULL_HOUSE`）”；
  - 此外，之前自动化测试/试玩写入了 `Application.persistentDataPath/achievements.json`，需确认所有单元测试均强制传入临时目录路径，绝不污染真实玩家存档。
- **解决方法**：
  1. 在 `AchievementsPanel` 顶部增加统计条（累计局数、胜场、胜率）；
  2. 在 `MatchStartMsg` 或 `MatchEndedMsg`（或大厅成员 `IsBot` 列表）中由权威服务端同步真实 `humanPlayerCount`，客户端不再靠本地猜测。

---

### [已修 · `c5-passed`] P2-03：质疑按钮缺少 0.3s 防手抖最小间隔（连续快速双击会直接误触发）

- **根因定位**：[TableHud.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/TableHud.cs#L351-L363) 仅记录了窗口截止时间 `_challengeConfirmUntil = Time.unscaledTime + 1.5f`，未记录首次点击后的最小冷却期 `0.3s`，玩家手抖双击会直接发包质疑。
- **解决方法**：增加 `_challengeConfirmReadyAt = Time.unscaledTime + 0.3f;`：首次点击后 `0~0.3s` 内的重复点击直接忽略，`0.3s ~ 1.5s` 内的二次点击才真正提交质疑。

---

### [已修 · `c5-passed`] P2-04：英文模式多处按钮文字折行撑爆按钮边界，且语言选中态无视觉高亮

- **实测现象**：
  - `02_settings_en.png`：`Voice Mode` 按钮 `Push-to-Talk (V, Recommended)` 折成两行贴边溢出；`简体中文` 与 `English` 两个按钮颜色完全相同，看不出当前选中哪种语言；
  - `04_privacy_en.png` / `05_lobby_en.png`：主菜单底行 `Open Logs Folder`、`Privacy & Safety` 英文折行顶死按钮上下边缘，`Achievements & Stats` 左右贴边。
- **根因定位**：[GreyboxUiFactory.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/GreyboxUiFactory.cs#L129) 按钮统一写死 `fontSize = 20f` 且未开启 `enableAutoSizing` 与左右内边距（Padding）；[SettingsPanel.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/SettingsPanel.cs#L48-L49) 未给当前激活语言按钮切换高亮底色。
- **解决方法**：
  1. 在 `GreyboxUiFactory.CreateButton` 中为按钮 `Label` 设置左右内边距（如 `offsetMin=(8,2), offsetMax=(-8,-2)`），开启 `enableAutoSizing = true`（`fontSizeMin = 12f, fontSizeMax = 20f`），单行或优雅换行不贴边；
  2. 在 `SettingsPanel.RefreshTexts()` 中按 `Localizer.CurrentLanguage` 高亮当前语言按钮（如金色/高亮绿），另一按钮降暗灰化。

---

### [已修 · `c5-passed`（踢人/AI 难度裁剪至 `POST-01`）] P2-05：大厅与举报弹窗按钮未居中留白，且服务端已有踢人/AI 难度能力未在 UI 暴露

- **实测现象**：
  - `05_lobby_stable.png`：非 Steam 模式下隐藏「添加 AI」「邀请好友」后，剩下的 `Ready` 和 `Start Match` 偏居左侧，右边一大片空洞；
  - `08_moderation.png`：隐藏「复制举报 ID」按钮后，「关闭」按钮偏居右下角；
  - `MatchServer` 已实现 `KickPlayerMsg`（踢人）和 `RandomBrain`/`GreedyBrain`/`BayesianBrain` 三档 AI，但大厅 UI 无踢人入口，且 [MatchServer.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Server/MatchServer.cs#L234) 将全部 AI 写死为 `GreedyBrain`；
  - 非 Steam 直连模式下大厅显示的 `Room Code: ACBP` 无实际加入作用且无复制 IP/房码功能；
  - 断线退回主菜单后重进大厅时，[LobbyScreen.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/LobbyScreen.cs#L29) 的 `_localReady` 状态未重置。
- **解决方法**：
  1. 将大厅底部按钮栏和 `ModerationPanel` 底部按钮栏改为 `HorizontalLayoutGroup`（`childAlignment = MiddleCenter`），隐藏按钮时剩余按钮自动居中；
  2. 在大厅中为房主提供各席位踢出/移除 AI 按钮，以及 AI 难度切换（简单 Random / 普通 Greedy / 困难 Bayesian）；直连模式下展示本机局域网 IP 与端口并支持一键复制；
  3. 监听进入大厅或断开事件重置 `_localReady = false`。

---

### [已修 · `c4-passed`] P2-06：静态事件未退订引发内存泄漏风险、设置滑条拖拽每帧同步写盘、重连快照缺字段

- **根因定位**：
  1. `MainMenuScreen`、`LobbyScreen`、`TableHud`、`ResultScreen`、`SettingsPanel`、`AchievementsPanel`、`ModerationPanel`、`TutorialOverlay`、`PrivacyPanel` 全部使用匿名 lambda 订阅了静态事件 `Localizer.OnLanguageChanged += _ => ...`，均未在 `OnDestroy()` 中退订；
  2. [SettingsPanel.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/UI/Screens/SettingsPanel.cs#L124-L163)：`OnSliderChanged()` 每次拖动微调都会执行 `AudioSettingsStore.Load()` + `AudioSettingsStore.Save()` 同步文件读写；
  3. [ClientStateMirror.cs](file:///D:/Gemini/Antigravity/workspace/BluffHouse/Assets/_Project/Scripts/Net/Client/ClientStateMirror.cs#L167-L181)：`SnapshotMsg` 未携带 `LastPlaySeat` 和 `DeadlineMs`，导致断线重连后若立即点质疑可能目标座位号错误、倒计时短时间显示 `0s`。
- **解决方法**：
  1. 将所有 UI 面板的 `Localizer.OnLanguageChanged` 改为具名方法订阅，并在 `OnDestroy()` 中统一 `-=` 退订；
  2. 滑条拖动仅即时更新 `AudioDirector.Active.SetVolumes(..., saveToDisk: false)` 与文本显示，只在关闭设置弹窗（`Hide()`）或松手（`IPointerUpHandler`）时写一次盘；
  3. 后续协议小版本演进时在 `SnapshotMsg` 补齐 `LastPlaySeat` 与 `DeadlineMs`（或在服务端重连时紧跟 `SendCurrentTurnStart` 已补发 `DeadlineMs`，额外补齐 `LastPlaySeat`）。

---

### [已修 · `c6-passed`] P2-07：无帧率上限导致纯黑主菜单空转 ~900 FPS，且第三方 `FishNet/Demos` 产生 50+ 编译警告

- **实测现象**：
  - 探针测得主菜单纯黑界面 `58s` 跑了 `52,076` 帧（约 **897 FPS**），`targetFrameRate = -1` 且低画质档 `vSyncCount = 0`，显卡无意义满载空转；
  - 编辑器 Console 启动即出现 **50+ 条** `Assets/ThirdParty/FishNet` 警告（`CS0618 Rigidbody2D.isKinematic`、`CS8632`），且 `FishNet/Demos/Benchmarks` 未清理；
  - 运行时因绕过 `NetworkManager` 直接挂 `Tugboat`，Console 打印 `NetworkManager not found in any open scenes.`；
  - 主菜单与大厅背景为纯暗色平面，缺乏酒馆氛围视觉（可考虑在主菜单加载慢镜头酒馆背景或暖光纹理图）。
- **解决方法**：
  1. 在 `GameBootstrap.Awake()` 启用垂直同步或设置合理帧率上限（如 `QualitySettings.vSyncCount = 1;` 或无 VSync 时 `Application.targetFrameRate = 120;`）；
  2. 移除未使用的 `Assets/ThirdParty/FishNet/Demos` 目录以减小工程扫描/编译开销与警告噪声，并在 `FishNet` 所在 `asmdef` 或 `csc.rsp` 仅对第三方目录抑制 `CS0618;CS8632`（不动业务代码警告检查）；
  3. （可选视觉加分项）在主菜单将 `Table.unity` 作为虚化景深/缓慢旋转背景，或替换一张高质感暗调酒馆立绘底图。

---

## 五、建议修复执行顺序（已按 A/B/C 阶段执行完毕）

> **执行状态**：本节规划已按 A（`a1-passed` ~ `a4-passed`）、B（`B1/B2/B2.5`）、C（`c1-passed` ~ `c6-passed`）阶段执行完毕，累计完成 22/24 项（P2 全部清零）；仅剩 `P0-07`（Steam 语音传输播放）与 `P1-05`（牌桌视觉细节，美术已冻结）留待后续独立批次处理。

1. **阶段 A（核心可玩性抢修，解决全部 P0）**：
   - 接入开源动态中文字体修复豆腐块与青色花屏（P0-01）
   - 开启 `runInBackground` + 合理帧率限制（P0-02, P2-07）
   - 修复 `TableController` 覆盖英文词表（P0-03）
   - 重做 3D 双面正向扑克牌网格与 UV（P0-04）
   - 增加 `MatchServer` AI 思考与演出冷却节奏，解耦全局 `timeScale`（P0-05）
   - 支持 Seat 0~3 动态第一人称视角与本机模型隐藏（P0-06）
   - 打通 Steam Voice P2P 通道传输与 3D 音频播放（P0-07）
2. **阶段 B（3D 表现、交互与 UI 重构，解决全部 P1）**：
   - 隐藏 3D 模式下的 2D 灰盒牌按钮 + 调整手牌与操作栏位置 + 防 UI 穿透（P1-01）
   - 改造 `CameraRig` 为轻视差 + 右键自由环顾 + 弹窗锁视角（P1-02）
   - 修正 `CanvasScaler` 宽屏适配与边缘锚点（P1-03）
   - 统一全局单例 `AudioDirector`、消除双 `AudioListener` 与 36 个 `AudioSource` 泄漏（P1-04）
   - 修正霓虹灯倒挂、降吊灯光强防过曝、修正出局向后倒伏防穿模、修正牌堆贴图（P1-05）
   - 修复横幅事件覆盖、超时幽灵手牌、PlayAgain 场景竞态、真实账号 ID 绑定与新手教程暂停（P1-06 ~ P1-10）
3. **阶段 C（合规、细节打磨与回归，解决全部 P2）**：
   - 隔离 `ach_test`、补齐统计展示与真人局计数、补齐质疑 0.3s 防手抖、修复英文按钮自适应与语言高亮、清理静态事件泄漏与 `FishNet/Demos`（P2-01 ~ P2-07）
   - 全量重跑 EditMode + PlayMode 测试、Unity MCP 真机截图复验并重新打出 Windows IL2CPP 发布包。
