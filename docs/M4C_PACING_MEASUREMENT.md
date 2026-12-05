# M4c Solo vs AI 节奏实测

Unity 6000.0.85f2 PlayMode，Loopback 1 真人 + 3 AI，种子 `202609`，服务端与实际牌桌演出均按默认倍率。用真实墙钟从客户端收到 `MatchStart` 量到结算演出播完。真人席按固定策略在可操作后等 1000 ms 再提交，能质疑则质疑，否则打出第一张牌，空手则过牌。这一局真人席提交 7 次，座位 1 获胜。

每帧只计入一类。服务端仍处于 `OnPacingLog` 中的门控窗口，或本地 `EventPlayer` 正锁定操作时，计入门控或动画。其余时间若处于真人席未超时的行动回合，计入可操作。剩余为等待 AI 和调度的空等。真人可操作占比受本次固定决策策略影响。

| 分类 | 累计时间 | 占比 |
| --- | ---: | ---: |
| 真人可操作 | 7.056 s | 5.63% |
| 门控或动画占用 | 87.495 s | 69.86% |
| 空等 | 30.685 s | 24.50% |
| 从开局到结算演出完毕 | 125.236 s | 100.00% |

占比独立取两位小数。服务端在 120.542 s 发出 `MatchEnded`，最后 4.694 s 为剩余结算演出。`OnPacingLog` 共记录 27 批门控，名义累计 89.000 s，含终局完整预留窗口。19 次 AI 思考名义累计 27.623 s，从 `AI_ThinkStart` 到 `AI_Act` 实测累计 30.275 s。全局有 16 次出牌、10 次质疑、10 次轮盘，真人没有触发自动超时出牌。

## 调参建议

M5 复核将质疑和轮盘列为优先项。本局 10 次质疑揭晓对应 15 s 名义门控，10 次轮盘对应 47 s，合计 62 s。表中可操作的 5.63% 只用于固定决策策略的前后对照，真人体验需要另取样本。 [M5 实测对照](M5_PACING_TUNING.md)

1. **优先试 `RouletteShotWindowMs`。** 当前 3500 ms，本局前九枪之后继续进行下一轮。保持事件序列相同并同步末段表现时，每次下调或上调 500 ms，下一轮开始前的名义累计等待约少或多 4.5 s。终局片段按实际演出结束计时。 [门控常量](../Assets/_Project/Scripts/Net/Server/PresentationGate.cs#L25)
2. **整体平移 AI 思考区间。** `AiThinkMinMs` 和 `AiThinkMaxMs` 当前为 1000–1800 ms，两个端点等量移动可保留区间宽度。每次思考平移 250 ms，在本局 19 次 AI 行动中对应约 4.75 s 名义变化，实际还受 250 ms 检查节拍影响。 [AI 区间](../Assets/_Project/Scripts/Net/Server/PresentationGate.cs#L31) · [检查节拍](../Assets/_Project/Scripts/Net/Server/TurnTimer.cs#L11)
3. **微调 `PlayWindowMs`。** 当前 500 ms，本局出现 16 次出牌。每次门控减少或增加 100 ms，保持事件序列相同时约对应 1.6 s 名义变化。缩短时同时核对客户端出牌演出能否及时结束。 [出牌门控](../Assets/_Project/Scripts/Net/Server/PresentationGate.cs#L16) · [出牌演出](../Assets/_Project/Scripts/Game/Presentation/EventPlayer.cs#L122)

## 原始计时摘要

```text
[M4c] totalMs=125236 inputMs=7056 gateOrAnimationMs=87495 waitingMs=30685 serverEndedMs=120542 winner=1 localSeat=0 humanActions=7 plays=16 challenges=10 roulettes=10 roundResets=9 samples=15024 frameCap=120
```

完整 `OnPacingLog` 轨迹为 `m4c-pacing-trace.log`，91 行。SHA-256 为 `532b4cd47e4f8bb67e35bfbdec9f534e7745deb0e6ca5811f700e014c7edd7d4`。
