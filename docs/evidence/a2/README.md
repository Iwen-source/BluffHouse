# A2 验收证据（P0-04：3D 双面扑克牌与翻牌朝向）

## 测试 XML 原始行
- Pre-check PlayMode（`Logs/playmode_a2_pre.xml`）：
  ```xml
  <test-run id="2" testcasecount="11" result="Passed" total="11" passed="11" failed="0" inconclusive="0" skipped="0" asserts="0" engine-version="3.5.0.0" clr-version="4.0.30319.42000" start-time="2026-12-03 08:33:34Z" end-time="2026-12-03 08:33:36Z" duration="2.369837">
  ```
- Post-fix EditMode（`Logs/editmode_a2.xml`）：
  ```xml
  <test-run id="2" testcasecount="54" result="Passed" total="54" passed="54" failed="0" inconclusive="0" skipped="0" asserts="0" engine-version="3.5.0.0" clr-version="4.0.30319.42000" start-time="2026-12-03 08:39:20Z" end-time="2026-12-03 08:39:21Z" duration="0.2256216">
  ```
- Post-fix PlayMode（`Logs/playmode_a2.xml`）：
  ```xml
  <test-run id="2" testcasecount="11" result="Passed" total="11" passed="11" failed="0" inconclusive="0" skipped="0" asserts="0" engine-version="3.5.0.0" clr-version="4.0.30319.42000" start-time="2026-12-03 08:39:38Z" end-time="2026-12-03 08:39:40Z" duration="2.3314497">
  ```

## 实机截图
- `a2_hand_front.png`：持牌玩家第一人称手牌（`A♣ / 2♦ / 3♥ / 6♠ / 9♠` 正向无镜像无倒置）
- `a2_table_reveal.png`：桌面扣牌（牌背朝上）+ 摊牌翻开 180°（`3♥ / 9♠` 正面朝上且字朝玩家）
- `a2_opponent_view_back.png`：对手视角看向玩家手牌（5 张全部为酒红金纹第 52 格牌背，零透视）
