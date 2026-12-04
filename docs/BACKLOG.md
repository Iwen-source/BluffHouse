# BluffHouse 美术欠账与延后事项（Backlog）

> **说明**：B1 / B2 / B2.5 完成后美术阶段已冻结，以下美术欠账统一在此建档追踪，后续单独排期处理，不混入 P0/P1 功能修复批次。

| 编号 | 事项 | 现状与问题 | 相关资源 / 参考 | 状态 |
| :--- | :--- | :--- | :--- | :---: |
| **ART-01** | 角色重塑（原 B3 计划） | 当前 4 名牌桌角色模型无五官、无腿，仅由基础圆柱/方块堆叠而成，缺乏面部朝向与心理博弈辨识度 | `Assets/_Project/Art/`、原 B3 计划 | 待排期 |
| **ART-02** | 贴图接入 | 已有 4 张 albedo 贴图落盘但尚未接入酒馆场景材质 | `docs/art/textures/brick_albedo.png`（砖墙）<br>`docs/art/textures/wood_albedo.png`（木地板）<br>`docs/art/textures/poster_vintage.png`（旧海报）<br>`docs/art/textures/carpet_albedo.png`（地毯） | 待排期 |
| **ART-03** | 枪械模型替换 | 当前左轮手枪为简单方块拼接，缺乏真实机械轮廓与金属质感 | `RevolverView` / `M4AssetBuilder` | 待排期 |
| **ART-04** | 桌面发色与对手逆光剪影 | 桌面绿色仍偏荧光，与目标深绿绒布质感有差距；对手席位在逆光角度下呈纯黑剪影（见 `docs/evidence/a4/` 验收截图） | `docs/evidence/a4/`、`Table.unity` 灯光与桌布材质 | 待排期 |
| **POST-01** | 大厅房主踢人入口与 AI 难度切换 | C5 范围裁剪移出：大厅 UI 房主踢人按钮与 AI 难度选择（Random / Greedy / Bayesian），解锁条件：核心玩法验收通过后 | `LobbyScreen.cs`、`MatchServer.cs`、`Core/Ai/` | 延后（核心玩法验收后） |
