# BluffHouse（《吹牛酒馆》）

基于 Unity 6（URP）+ FishNet + Steamworks.NET 开发的 4 人第一人称在线「吹牛 + 俄罗斯轮盘」桌面博弈游戏。

> [!WARNING]
> **关于美术与 3D 建模的特别说明（先打预防针）**
> 本项目的**建模建得很不好**！开发重心放在纯 C# 规则内核、Host 权威联机同步、AI 策略与自动化测试架构上；角色、场景道具和贴图多为程序化生成或 Blender 早期灰模/半成品，造型粗糙、比例与材质细节都比较拉胯，距离商用或精致独立游戏美术水准差得很远。如果冲着精美 3D 建模来的，请做好心理准备，也欢迎替换为更优质的资产。

## 核心玩法

- **暗牌吹牛**：每轮公布目标点数，轮到自己时打出 1～3 张暗牌并声称全为目标点数，可诚实出牌也可虚张声势。
- **拍桌质疑**：下家可选择跟牌或质疑上家撒谎；翻开暗牌后，撒谎则出牌者受罚，全为真牌则质疑者受罚。
- **左轮惩罚**：受罚者面对装有 1 发实弹的 6 膛左轮扣下扳机，幸存则进入下一轮，中弹即淘汰，最后存活者获胜。
- **多模式支持**：支持 1 人对抗 3 名 AI（`RandomBrain` / `GreedyBrain` / `BayesianBrain`）练手，以及多人在线联机（Steam Lobby + SDR 中继 / 局域网直连回落）。

## 工程架构与技术栈

| 维度 | 说明 |
| --- | --- |
| 引擎与语言 | Unity `6000.0.x` LTS（URP）、C# 9、.NET Standard 2.1 |
| 网络与平台 | FishNet 4.x（Transport 层）、Steamworks.NET 20.x（Lobby / P2P / 语音 / 成就） |
| 测试与压测 | Unity Test Framework（EditMode 62+ / PlayMode 38+）、`SimRunner` 10000 局自动平衡压测 |
| UI 与本地化 | uGUI + TextMeshPro、中英双语实时切换 |

### 强制分层（asmdef 约束）

```text
UI / Game  ──▶  Net  ──▶  Core (noEngineReferences = true)
```

- **`Assets/_Project/Scripts/Core`**：纯 C# 规则内核，零 `UnityEngine` 依赖，内置状态机、边界规则、3 种 AI 大脑、FNV-1a 状态哈希与确定性回放校验。
- **`Assets/_Project/Scripts/Net`**：Host 权威服务端（`MatchServer`）、客户端状态镜像（`ClientStateMirror`）与小端二进制协议；服务端严格隔离私有手牌，下行消息绝不泄露他人牌面。
- **`Assets/_Project/Scripts/Platform/Steam`**：独立 Steam 平台程序集，无 Steam 环境时自动降级为直连模式。
- **`Assets/_Project/Scripts/Game` & `UI`**：第一人称牌桌表现、音频混音、成就/引导/举报脱敏与双语界面。

## 目录概览

- `Assets/_Project/Scripts/`：核心源码（`Core` / `Net` / `Platform` / `Game` / `UI`）
- `Assets/_Project/Tests/`：EditMode 单元测试与 PlayMode 联机/表现集成测试
- `Assets/_Project/Art/` & `Art/`：游戏内美术资源与 Blender 源文件（由 Git LFS 管理；**再次提醒：建模质量较差，仅供占位与机制验证**）
- `Tools/`：Windows IL2CPP 发布构建脚本（`BuildRelease.ps1` / `PackageRelease.ps1`）
- `docs/`：架构设计、GDD、平衡性压测报告与里程碑状态记录

## 本地运行

1. 克隆仓库（项目使用 Git LFS 管理 `.blend` / `.fbx` / `.png` 等美术资产，请确保已安装 `git-lfs`）：
   ```bash
   git lfs install
   git clone https://github.com/Iwen-source/BluffHouse.git
   ```
2. 使用 **Unity 6000.0.x LTS** 打开项目根目录，打开 `Assets/_Project/Scenes/Boot.unity` 即可运行单人 AI 或本地联机测试。
3. 如需本地联调 Steamworks，请在仓库根目录自行放置 `steam_appid.txt`（测试可填 `480`，该文件已在 `.gitignore` 中忽略）。
