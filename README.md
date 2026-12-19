<div align="center">

# BluffHouse（《吹牛酒馆》）

**4 人第一人称在线「吹牛 + 俄罗斯轮盘」桌面博弈游戏**

![Unity](https://img.shields.io/badge/Unity-6000.0%20LTS%20(URP)-000000?style=flat-square&logo=unity&logoColor=white)
![C#](https://img.shields.io/badge/C%23-9.0%20%7C%20.NET%20Standard%202.1-239120?style=flat-square&logo=csharp&logoColor=white)
![Networking](https://img.shields.io/badge/Net-FishNet%204.x%20%2B%20Steamworks.NET%2020.x-1B2838?style=flat-square&logo=steam&logoColor=white)
![Tests](https://img.shields.io/badge/Tests-62%20EditMode%20%7C%2038%20PlayMode-2F81F7?style=flat-square)

</div>

> [!WARNING]
> **关于美术与 3D 建模的特别说明（先打预防针）**
>
> 本项目的**建模建得很不好**！开发重心放在纯 C# 确定性规则内核、Host 权威联机同步、私有手牌防作弊隔离、AI 策略与自动化测试架构上；角色、场景道具和贴图多为程序化生成或 Blender 早期灰模/半成品，造型粗糙、比例与材质细节都比较拉胯，距离商用或精致独立游戏美术标准差得很远。如果冲着精美 3D 建模来的，请做好心理准备，也欢迎直接替换美术资产。

---

## 核心玩法与特性

- **暗牌吹牛**：每轮公布目标点数，轮到自己时打出 1～3 张暗牌并声称全为目标点数——可诚实出牌，也可虚张声势。
- **拍桌质疑**：下家可选择继续跟牌，或质疑上家撒谎；逐张翻开暗牌后，撒谎则出牌者受罚，全为真牌则质疑者受罚。
- **6 膛左轮惩罚**：受罚者面对装有 1 发实弹的 6 膛左轮扣下扳机，触发环境音压低与 0.5s 静音悬念窗；幸存则重开新轮，中弹即淘汰，最后存活者获胜。
- **单人 AI & 多人联机**：
  - 单人模式内置 3 种差异化 AI 大脑（`RandomBrain` / `GreedyBrain` / `BayesianBrain`）；
  - 多人模式支持 Steam Lobby 好友邀请 + SDR 中继联机，无 Steam 环境时自动降级为局域网直连。
- **外围系统与社交安全**：中英双语实时切换、8 项成就统计与 Steam 同步、按键说话（`V`）Steam P2P 语音、单人音量/静音/屏蔽与 SteamID 脱敏举报日志。

---

## 项目架构图

### 1. 分层架构与强制依赖方向（`asmdef` 约束）

项目通过 Unity Assembly Definition（`.asmdef`）强制隔离依赖方向，规则内核 `BluffHouse.Core` 勾选 `noEngineReferences = true`，零 `UnityEngine` 依赖，可直接用于无头批量压测与确定性回放。

```mermaid
flowchart TB
    classDef ui fill:#1E3A8A,stroke:#60A5FA,color:#FFFFFF,stroke-width:1.5px
    classDef steam fill:#4C1D95,stroke:#A78BFA,color:#FFFFFF,stroke-width:1.5px
    classDef net fill:#7C2D12,stroke:#FDBA74,color:#FFFFFF,stroke-width:1.5px
    classDef core fill:#0F766E,stroke:#5EEAD4,color:#FFFFFF,stroke-width:1.5px

    subgraph Presentation["表现与交互层 (UnityEngine)"]
        UI["BluffHouse.UI<br/>主菜单 / 大厅 / 牌桌 HUD / 弹窗 / 设置"]:::ui
        Game["BluffHouse.Game<br/>第一人称相机 / 3D 手牌与轮盘 / 混音 / 本地化 / 成就"]:::ui
    end

    subgraph Platform["平台适配层 (可选解耦)"]
        Steam["BluffHouse.Platform.Steam<br/>Steam Lobby / SDR Transport / P2P 语音 / 成就同步"]:::steam
    end

    subgraph Network["网络与权威同步层"]
        Net["BluffHouse.Net<br/>Host 权威 MatchServer / ClientStateMirror<br/>小端二进制协议 / FishNet &amp; Loopback Session"]:::net
    end

    subgraph Kernel["纯 C# 规则内核 (noEngineReferences = true)"]
        Core["BluffHouse.Core<br/>MatchStateMachine / RuleValidator / RouletteService<br/>3 种 AI 大脑 / FNV-1a StateHash / ReplayRunner"]:::core
    end

    UI --> Game
    UI --> Net
    UI --> Core
    Game --> Net
    Game --> Core
    Steam --> Net
    Steam --> Game
    Net --> Core
```

### 2. 对局核心状态机

```mermaid
stateDiagram-v2
    [*] --> Dealing: 开始对局 / 发牌 (每席私有手牌)
    Dealing --> TurnPlay: 公布本轮目标点数
    TurnPlay --> TurnDecision: 玩家出 1~3 张暗牌 (超时自动出牌)
    TurnDecision --> TurnPlay: 下家选择跟牌
    TurnDecision --> ChallengeReveal: 下家拍桌质疑
    ChallengeReveal --> RouletteSpin: 翻牌裁决 (撒谎→出牌者 / 全真→质疑者)
    RouletteSpin --> Dealing: 空枪幸存 (进入下一轮)
    RouletteSpin --> Eliminated: 实弹中弹 (席位淘汰)
    Eliminated --> Dealing: 存活人数 > 1
    Eliminated --> MatchOver: 仅剩 1 名存活者
    MatchOver --> [*]
```

### 3. 联机防作弊与私有手牌隔离时序

```mermaid
sequenceDiagram
    participant C0 as 客户端 A (出牌者)
    participant S as Host 权威 MatchServer
    participant C1 as 客户端 B (其他席位)

    S-->>C0: DealPrivate (严格单播：仅含 A 的手牌)
    S-->>C1: DealPrivate (严格单播：仅含 B 的手牌)
    C0->>S: PlayCardsReq (提交所选手牌 ID)
    S->>S: Core RuleValidator 校验合法性 & 更新权威状态
    S-->>C0: SnapshotMsg (私有刷新手牌与回合态)
    S-->>C1: PlayAccepted (仅 10 字节，绝不携带牌面)
    C1->>S: ChallengeReq (拍桌质疑)
    S->>S: 翻牌裁决 + 权威 RouletteService 结算
    S-->>C0: ChallengeResult + RouletteOutcome (同步演出)
    S-->>C1: ChallengeResult + RouletteOutcome (同步演出)
```

> 更多原始架构图与设计文档可查阅：`docs/assets/架构总览.png`、`docs/assets/对局状态机.png`、`docs/assets/网络时序.png`。

---

## 核心目录结构

```text
BluffHouse/
├── Assets/
│   ├── _Project/
│   │   ├── Scripts/
│   │   │   ├── Core/                  # 纯 C# 规则内核（noEngineReferences=true）
│   │   │   │   ├── Ai/                # RandomBrain / GreedyBrain / BayesianBrain / AiPlayer
│   │   │   │   ├── Appearance/        # 角色外观与席位元数据模型
│   │   │   │   ├── Cards/             # 牌组、牌面与发牌逻辑
│   │   │   │   ├── Events/            # 领域事件定义与 IEventSink 接口
│   │   │   │   ├── Replay/            # FNV-1a StateHash 与确定性 ReplayRunner
│   │   │   │   ├── Rng/               # 可复现随机数抽象
│   │   │   │   ├── Rules/             # R01–R20 边界规则校验、RoundResolver、RouletteService
│   │   │   │   └── State/             # MatchStateMachine 与权威对局状态
│   │   │   ├── Net/                   # 权威联机与同步层
│   │   │   │   ├── Protocol/          # 手写小端二进制协议与 MessageSpy 抓包钩子
│   │   │   │   ├── Session/           # INetworkSession（LoopbackSession / FishNetSession）
│   │   │   │   ├── Server/            # MatchServer / ClientRegistry / TurnTimer / PresentationGate
│   │   │   │   └── Client/            # MatchClient / ClientStateMirror
│   │   │   ├── Platform/
│   │   │   │   └── Steam/             # Steam Lobby / SDR Transport / P2P 语音 / 成就同步
│   │   │   ├── Game/                  # Unity 表现与系统层
│   │   │   │   ├── Art/MeshKit/       # 程序化网格与场景辅助组件
│   │   │   │   ├── Audio/             # AudioDirector、BluffHouse.mixer 混音与静音窗
│   │   │   │   ├── Bootstrap/         # GameBootstrap / AppFlow 启动与场景流转
│   │   │   │   ├── Localization/      # Localizer 中英双语实时切换
│   │   │   │   ├── Meta/              # 8 成就、新手引导、举报脱敏与设置持久化
│   │   │   │   ├── Presentation/      # CameraRig（坐姿视差与环顾）、EventPlayer 演出编排
│   │   │   │   └── Table/             # TableController / HandView / CardView / SeatView / RevolverView
│   │   │   └── UI/
│   │   │       └── Screens/           # 主菜单、大厅、牌桌 HUD、结算、设置、成就与举报面板
│   │   ├── Scenes/                    # Boot.unity（启动）/ Table.unity（牌桌）/ ArtPreview.unity
│   │   ├── Settings/                  # URP 管线资产、中英 CSV 词表、CharacterRegistry
│   │   ├── Audio/                     # BluffHouse.mixer、AudioBank 与合成 WAV 音效
│   │   ├── Art/                       # 扑克图集、环境贴图、角色与道具 Prefab（建模较粗糙）
│   │   ├── Tests/
│   │   │   ├── EditMode/              # 62 条规则、AI、回放、本地化与脱敏单元测试
│   │   │   └── PlayMode/              # 38 条联机同步、UDP 压测、演出流与生命周期集成测试
│   │   └── Tools/SimRunner/           # 10000 局平衡性压测器与自动化出包/场景构建工具
│   └── ThirdParty/                    # FishNet 4.x、Steamworks.NET 20.x
├── Art/                               # Blender 角色/道具源文件与导出产物（Git LFS 管理）
├── Tools/                             # BuildRelease.ps1 / PackageRelease.ps1 / Steam VDF 脚本
├── docs/                              # GDD、架构文档、平衡报告、审计记录与里程碑状态
└── ProjectSettings/                   # Unity 6 项目与构建配置
```

---

## 技术栈与质量指标

| 维度 | 说明 |
| --- | --- |
| **引擎与语言** | Unity `6000.0.x` LTS（URP）、C# 9、`.NET Standard 2.1` |
| **联机与平台** | FishNet 4.x（Transport 层）、Steamworks.NET 20.x（Lobby / SDR / P2P 语音 / 成就） |
| **UI 与本地化** | uGUI + TextMeshPro（含动态 CJK 字体回退）、中英双语实时切换 |
| **自动化测试** | Unity Test Framework：EditMode `62/62` + PlayMode `38/38`（含真 UDP 联机与断线重连） |
| **平衡性压测** | `SimRunner` 10,000 局混合压测：`fails=0`、`avgTurns=75.58`、`avgRoulette=17.98`、`firstWin=24.40%`、`replayOk=100/100` |
| **工程约束** | 业务 `.cs` 单文件 ≤ 400 行；C# 编译 0 error / 0 warning；Release 体积 ~47 MB（zip） |

---

## 本地运行与构建

### 1. 克隆仓库

项目使用 Git LFS 管理 `.blend` / `.fbx` / `.png` 等美术资产，克隆前请先安装 `git-lfs`：

```bash
git lfs install
git clone https://github.com/Iwen-source/BluffHouse.git
```

### 2. 在 Unity 中运行

1. 使用 **Unity 6000.0.x LTS** 打开项目根目录。
2. 打开场景 `Assets/_Project/Scenes/Boot.unity` 并点击 Play，即可体验单人 AI 对局或本地联机。
3. 如需本地联调 Steamworks，请在仓库根目录自行创建 `steam_appid.txt`（开发测试可填 `480`，该文件已在 `.gitignore` 中忽略，不会提交）。

### 3. Windows Release 自动化出包

```powershell
# IL2CPP Release 构建（自动校验干净工作区并清理调试符号目录）
.\Tools\BuildRelease.ps1

# 打包为可分发压缩包并输出 SHA256
.\Tools\PackageRelease.ps1
```

---

## 文档导航

| 文档 | 内容 |
| --- | --- |
| [`docs/01-技术选型与架构.md`](docs/01-技术选型与架构.md) | 架构分层、网络同步与防作弊协议设计 |
| [`docs/02-游戏设计规格-GDD.md`](docs/02-游戏设计规格-GDD.md) | 完整玩法规则（R01–R20）与数值设计 |
| [`docs/BALANCE.md`](docs/BALANCE.md) | 10,000 局 `SimRunner` 自动平衡性压测报告 |
| [`docs/STATE.md`](docs/STATE.md) | M0–M8、审计修复 A1–D1 里程碑状态与验收记录 |
| [`docs/PLAYTEST_GUIDE.md`](docs/PLAYTEST_GUIDE.md) | 试玩指南与联机操作说明 |
| [`docs/BACKLOG.md`](docs/BACKLOG.md) | 已知美术欠账与后续排期 |
