# M5 轮盘与质疑门控实测

## 演出耗时

在 Unity 6000.0.85f2 的实际 `Table` 场景测量。60 FPS 和 120 FPS 各两轮，使用 `OnStepStarted`、`OnInputLockChanged` 和轮盘 `onCompleted` 记录 Unity 实时时钟。转膛结束取心跳静音开始的首帧，开枪结算包含心跳，量至 `onCompleted`。

| 演出 | 实测范围 | 原门控 | 新门控 | 对实测上限的余量 |
| --- | ---: | ---: | ---: | ---: |
| 发 5 张牌 | 683.0–702.8 ms | 1000 ms | 1000 ms | 297.2 ms |
| 出 1 或 3 张牌 | 349.8–366.5 ms | 500 ms | 500 ms | 133.5 ms |
| 质疑揭晓 3 张牌 | 1333.0–1366.3 ms | 1500 ms | 1550 ms | 183.7 ms |
| 转膛 | 1199.2–1217.1 ms | 1200 ms | 1390 ms | 172.9 ms |
| 开枪结算，按中弹耗时 | 1658.3–1666.8 ms | 3500 ms | 1850 ms | 183.2 ms |

轮盘从开始到 `onCompleted` 的完整时长为空枪 2258.2–2299.5 ms、中弹 2858.0–2883.2 ms。质疑加轮盘的三项门控由 6200 ms 调至 4790 ms。下一轮的重开和发牌门控另计，回合倒计时为 25 秒。 [门控常量](../Assets/_Project/Scripts/Net/Server/PresentationGate.cs#L19)

## 门控释放验证

60 FPS 的真实牌桌测试分别触发三张牌揭晓后空枪和中弹。测试在服务端将下一条 `TurnStart` 帧入队的同一回调内，检查轮盘完成标记、输入锁、队列和 25 秒截止时间，同时验证解除演出锁的时刻不晚于名义门控释放时刻。 [独立测试](../Assets/_Project/Tests/PlayMode/PresentationGateReleaseTests.cs)

```text
[M5-release] branch=dry fps=60 revealed=3 turnSeq=3 animationDone=True playing=False headroomMs=2290 dispatchLagMs=10 turnWindowMs=25000
[M5-release] branch=hit fps=60 revealed=3 turnSeq=3 animationDone=True playing=False headroomMs=2373 dispatchLagMs=11 turnWindowMs=25000
```

这里的 `headroomMs` 是整个回合开放门控的剩余时间，包含重开和发牌窗口。

## Solo vs AI 前后对照

沿用 M4c 的 Loopback 场景、种子 `202609` 和策略。脚本在人类席可操作后等待 1 秒，能质疑时质疑，否则出第一张牌。两局均有 7 次人类操作、16 次出牌、10 次质疑和 10 次轮盘，座位 1 获胜。可操作占比用于这组固定策略的对照。 [M4c 测量口径](M4C_PACING_MEASUREMENT.md)

| 指标 | 调整前 | 调整后 |
| --- | ---: | ---: |
| 真人席可操作 | 7.056 s（5.63%） | 7.066 s（6.20%） |
| 门控或动画 | 87.495 s（69.86%） | 74.815 s（65.62%） |
| 空等 | 30.685 s（24.50%） | 32.134 s（28.18%） |
| 开局至结算演出结束 | 125.236 s | 114.015 s |
| 门控批次数 | 27 | 27 |
| `OnPacingLog` 名义门控合计 | 89.000 s | 74.900 s |

只调这三个值，同种子同策略一局实测省 **11.221 秒**，玩家最容易感知的是**轮盘开枪结算后更快进入下一回合**。

```text
[M5-solo] totalMs=114015 inputMs=7066 gateOrAnimationMs=74815 waitingMs=32134 serverEndedMs=109332 winner=1 localSeat=0 humanActions=7 plays=16 challenges=10 roulettes=10 roundResets=9 samples=13679 frameCap=120
```
