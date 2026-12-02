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
- 下一步：进入 M2（安装 FishNet 4.x 需先确认版本来源；实现协议层、LoopbackSession/FishNetSession、MatchServer、MatchClient、灰盒 UI 与 6 条 PlayMode 测试）。
- 改动文件：`Assets/_Project/Scripts/Core/{Ai,Replay,Rules,State,Events}/**`, `Assets/_Project/Tests/EditMode/{EdgeCaseTests,AiBrainTests,ReplayTests}.cs`, `Assets/_Project/Tools/SimRunner/SimRunner.cs`, `docs/{BALANCE,STATE}.md`。
