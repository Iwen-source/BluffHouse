# BluffHouse 封测与发布前 Checklist（M5 / E01–E10）

## 1. 自动化与构建门禁
- [ ] `EditMode` 全量测试 100% 通过（含规则内核 A 组、Steam 键名、M4 资产与 URP 校验、M5 中英双向 0 遗漏与 8 成就/举报/引导校验）
- [ ] `PlayMode` 全量测试 100% 通过（含 M2 6 条、真 Tugboat UDP 2 条、Steam 优雅回落、3D 酒吧完整演出、语音降级）
- [ ] 一键构建 `Tools/build.ps1` 在干净机器上一次通过，产出 `Build/Windows/BluffHouse.exe` 与 `.zip`
- [ ] 包体大小核验：`< 500 MB`
- [ ] PlayerSettings 核验：IL2CPP、.NET Standard 2.1、Managed Stripping Level = Low、`Application.version` 正确且不依赖 `steam_appid`

## 2. 功能与合规人工验收（对应 15-验收与测试清单 E 组）
- [ ] **E01 中英本地化**：设置中切换 简体中文 / English，主菜单/大厅/牌桌/设置/成就/举报/新手引导即时刷新，无漏翻或残留
- [ ] **E02 8 个成就**：在「成就与统计」弹窗输入 `ach_test FIRST_WIN` 等逐个触发 8 个成就，本地与 Steam 覆盖层均可同步解锁
- [ ] **E03 举报与屏蔽**：牌桌点击任意对手席位 → 静音/屏蔽/举报；确认 `reports.jsonl` 追加记录且仅保存 SteamID 后 4 位，点击「复制举报 ID」粘贴板内容正确
- [ ] **E04 新手引导**：首次进入牌桌弹出 3 步酒保提示（看牌 → 出牌 → 质疑），全程 < 60 秒；点「跳过引导」或完成后再次开局不再弹出
- [ ] **E05 语音交流**：两台机器进房开局，按住 `V` 说话对方清晰听见、头像亮绿框；回主菜单自动关闭语音采集；支持在设置切自由麦并提示耳机防回声
- [ ] **E06 崩溃与日志定位**：主菜单与设置内点击「打开日志目录」可直达 `AppData/LocalLow/BluffHouseStudio/BluffHouse/` 查看 `Player.log` 与 `reports.jsonl`
- [ ] **E07 隐私政策入口**：主菜单点击「隐私与举报说明」可阅读完整说明

## 3. 封测目标（E10）
- 参与人数：≥ 20 人，累计对局 ≥ 50 局，崩溃率 < 1%
- 重点收集反馈：前 3 分钟规则理解度、轮盘演出紧张感、连续落败后重开意愿、举报路径是否 ≤ 3 次点击
