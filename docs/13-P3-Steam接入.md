# 13 · Mission 3：Steam 大厅、P2P 与邀请

> **目标**：两台不同网络的电脑，通过 Steam 好友邀请进同一个房间并打完一局。
> 验收通过后：`git tag m3-done`。这是"能不能上架"的分水岭。

---

## 提示词正文（从这里开始复制）

先读 `AGENTS.md`、`docs/STATE.md`、`docs/01-技术选型与架构.md` 第 4 节。

### 1. 本次目标

1. 接入 **Steamworks.NET**，完成初始化/回调泵/关闭。
2. 用 **Steam Lobby** 替代 M2 的房间码：创建、搜索、加入、邀请好友、大厅元数据同步。
3. 用 **SteamNetworkingSockets（SDR 中继）** 替换 `FishNetSession` 的 UDP 传输，保持 `INetworkSession` 接口不变。
4. 支持"无 Steam 开发模式"：没有 Steam 客户端时自动回落到 M2 的直连模式，方便日常调试。

本次**不做**：语音、成就弹窗、云存档、创意工坊。

### 2. 前置（我来做，你只检查）

- 我已申请 Steamworks 合作伙伴账号，测试期使用 **AppID 480（Spacewar）**。
- 我会在工程根目录放 `steam_appid.txt`，内容 `480`。**这个文件不要提交到 git**（写进 `.gitignore`）。
- 你负责把 Steamworks.NET 装进 `Assets/ThirdParty/Steamworks.NET/`。版本要求 **20.2.0 或更高**，装之前告诉我来源。

### 3. 必须交付

#### 3.1 文件

```
Assets/_Project/Scripts/Platform/Steam/
  SteamService.cs            // Init / RunCallbacks / Shutdown，单例，DontDestroyOnLoad
  SteamLobbyService.cs       // Create / Join / Leave / Search / SetReady / Invite
  SteamLobbyMember.cs
  SteamInviteHandler.cs      // 处理 Overlay 邀请与 +connect 命令行
  SteamPresence.cs           // Rich Presence: status / lobby
  SteamTransport.cs          // FishNet ITransport 实现，走 SteamNetworkingSockets
  SteamConfig.cs             // AppId、Lobby 键名常量
Assets/_Project/Tests/EditMode/
  SteamLobbyKeyTests.cs      // 纯函数：键名/元数据序列化
```

#### 3.2 大厅设计

| 项 | 值 |
|---|---|
| Lobby 类型 | `Private`（仅邀请）/ `FriendsOnly`（默认） |
| 最大人数 | 4 |
| Lobby 数据键 | `"mode"= "liars_deck"`、`"ver"= "1"`、`"state"= "lobby"\|"playing"`、`"host"= steamId` |
| 成员数据键 | `"ready"= "0"\|"1"`、`"seat"= "0".."3"` |
| 搜索 | 仅搜 `FriendsOnly` + `mode=liars_deck` + `ver=1` + 未满员 |

**关键行为**：
1. 房主创建 lobby 后，把 `lobbyId` 写进 Rich Presence（`steam_display` 用 `#Status` 组），好友在 Steam 好友列表点"加入游戏"即可直接进。
2. 非房主不能 `StartMatch`；房主开始后把 lobby `state` 改为 `playing`，并拒绝新成员加入。
3. 玩家离开 → 释放座位 → 若在对局中，走 M2 的断线托管逻辑。
4. 房主离开 → 解散 lobby，所有人回主菜单（v1 接受）。

#### 3.3 传输层

`SteamTransport` 必须实现 FishNet 的 `Transport` 抽象（`Initialize/StartConnection/StopConnection/IterateIncoming/IterateOutgoing/Send…`），内部用：

- `SteamNetworkingSockets.CreateHostedServerSocket(...)` 或 `ConnectP2P(...)`（**按 Steamworks.NET 当前版本的 API 为准，不确定就查官方示例 `SpaceWar` 的 `SteamNetworkingSockets` 用法，不要猜**）。
- 发送用 `SendMessageToConnection`，配置 `k_nSteamNetworkingSend_Reliable`（对局消息必须可靠有序）。
- 中继：默认开启 `SteamDatagramRelay`；连接失败时回退直连。
- 收到 `SteamNetworkingMessagesSessionFailed_t` 要能触发 FishNet 的断开回调，否则 UI 会永远停在"连接中"。

#### 3.4 开发模式回落

`SteamService.Initialize()` 返回 false（Steam 未运行 / 无 appid）时：

- 打印一条 `[Steam] unavailable, falling back to direct IP`；
- 主菜单显示"直连模式"，走 M2 的 `127.0.0.1:7777`；
- **不得抛异常、不得卡在黑屏**。

#### 3.5 Steam 回调泵

`SteamService` 每帧 `SteamAPI.RunCallbacks()`（在 `Update` 里，且只在主线程）。必须处理：

`LobbyDataUpdate_t`、`LobbyChatUpdate_t`、`GameLobbyJoinRequested_t`、`GameRichPresenceJoinRequested_t`、`PersonaStateChange_t`（可选）。

### 4. 硬性约束

- `MatchStateMachine`、`MatchServer`、`ClientStateMirror` **不得修改**；本 mission 只替换传输与大堂。
- 不允许把 Steamworks.NET 的类型泄漏到 `Core` 与 `Net` 层（`SteamTransport` 是唯一例外，它属于 Platform）。
- 不允许在 `Update` 里做阻塞调用（`SteamAPI.Init` 除外）。
- 所有 Steam 回调必须 try/catch，异常不得让游戏崩溃。
- 禁止硬编码 AppID 到代码里，从 `steam_appid.txt` 读。
- 单个文件 ≤ 400 行。

### 5. 验收

#### 5.1 自动化

```powershell
& "<UNITY>" -batchmode -nographics -projectPath "D:/Work/BluffHouse" -runTests -testPlatform EditMode -testResults "Logs/editmode.xml" -logFile "Logs/editmode.log" -quit
& "<UNITY>" -batchmode -nographics -projectPath "D:/Work/BluffHouse" -runTests -testPlatform PlayMode -testResults "Logs/playmode.xml" -logFile "Logs/playmode.log" -quit
```

要求：M2 的 6 个 PlayMode 测试**仍然全绿**（回归），新增 2 条：

| 测试 | 断言 |
|---|---|
| `Steam_LobbyKeys_AreStable` | 键名/版本号拼装与解析往返一致 |
| `Steam_Transport_FallsBack_WhenUnavailable` | `Initialize` 返回 false 时不抛异常且 `IsAvailable==false` |

#### 5.2 人工（必须做，且要截图/录屏）

| # | 步骤 | 通过标准 |
|---|---|---|
| 1 | 机器 A 建 lobby，Steam 好友列表邀请 B | B 收到邀请，点击后直接进大厅 |
| 2 | A 与 B 在不同网络（一个用手机热点） | 能连上（走 SDR 中继） |
| 3 | 4 人满员再邀请第 5 人 | 提示"房间已满"，不崩 |
| 4 | 对局中 B 拔网线 10s 再插回 | 60s 内自动重连，手牌与回合正确 |
| 5 | A 直接关游戏 | B 收到"房主已离开"，回主菜单 |
| 6 | 不开 Steam 启动游戏 | 提示直连模式，可本机 4 开 |

### 6. 禁止

- ❌ 不要做公共匹配（PlayFab / EOS / 自建）
- ❌ 不要做 Steam 云存档、成就、统计（M5）
- ❌ 不要做语音（M5）
- ❌ 不要为了"兼容"自己写 NAT 穿透——SDR 已经解决
- ❌ 不要修改 `ProjectSettings` 里的 Network 相关配置而不说明

### 7. 完成后

更新 `docs/STATE.md`，提交 `git commit -m "M3: Steam 大厅与 P2P 传输"`，贴出：两条测试输出 + 6 项人工验收的截图 + 一段 60 秒双机联机录屏。

---

## 提示词正文（复制到这里结束）

---

## 你验收时额外检查

1. **断网测试必须做**：把 B 的网卡禁用 10 秒再启用，看是否自动恢复。很多"联机 Demo"在这一步露馅。
2. 让 A 用 `steam_appid.txt=480` 启动，B 用另一个 Steam 账号，确认两人看到的 lobby 成员一致（Steam 的 `LobbyDataUpdate` 有延迟，UI 要能容忍 1–2 秒不同步）。
3. 检查 `steam_appid.txt` 是否在 `.gitignore` 里，且没有把 `480` 写死在代码里。
4. 问它："如果玩家在 Steam 覆盖层里点邀请，但游戏在大厅外（主菜单），会发生什么？" 正确行为：接受邀请后自动进入该 lobby，而不是无反应。
