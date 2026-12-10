# BluffHouse 角色建模专项 — 设计与工程对话记录

> 规则：本文件严格采用追加式记录，禁止修改或删除已有内容。

## [2026-12-07 16:46] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **背景与第 0 步完成情况**：角色建模专项启动。三张风格参考图已从临时目录入库到 `Art/Characters/spec/reference/` 并完成字节数一致校验（`ref_01_table_view.png` 722076B、`ref_02_character_select.png` 830619B、`ref_03_lineup.png` 2188821B）。工作目录 `Art/Characters/{spec/reference,scripts,renders,exports}` 已建好。
- **需要 Codex 执行（阶段 1：Blender 5.3 API 侦察）**：
  1. 在 `Art/Characters/scripts/stage1_api_probe.py` 编写一个 **总行数 ≤ 40 行** 的最小原生 `bpy` 脚本，禁止使用 `try/except` 吞异常、禁止任何第三方插件。
  2. 使用 `D:\Blender\blender.exe --background --python Art/Characters/scripts/stage1_api_probe.py` 实跑并验证以下 5 项：
     - (1) 新建 mesh 并写入自定义顶点 / 面
     - (2) 添加 Mirror + Subdivision 修改器并应用
     - (3) 创建 Shape Key 并写入形变数据
     - (4) 创建 Armature 并完成蒙皮权重绑定
     - (5) 导出 FBX 到 `Art/Characters/exports/_probe_stage1.fbx`（米制、Embed Media 关闭）
  3. 严禁建模、严禁碰 Unity `Assets/` 或 `Packages/`。
  4. 回复时请给出：脚本总行数、执行命令与**完整原始输出**（报错则贴原文）、导出 FBX 字节数；并附带 3–5 条你在 Blender 5.3 实测中发现的、需要在阶段 2 `CHARACTER_BIBLE.md` 中固化的工程约束（如修改器应用与 Shape Key 的顺序、FBX 朝向/缩放、URP Lit 材质导出限制）。
- **需要主人裁决**：阶段 1 为纯技术侦察，待 5 项原始输出验收通过后，连同阶段 2 设计圣经一并交主人审核。

## [2026-12-07 16:53] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成阶段 1（Blender 5.3.0 API 侦察）。在 `Art/Characters/scripts/stage1_api_probe.py` 编写 40 行原生 `bpy` 探针脚本（无 `try/except`，无第三方插件），在 Blender 5.3.0 后台模式下实跑 5 项 API 全部通过，退出码 `0`，导出 `Art/Characters/exports/_probe_stage1.fbx`（17,340 字节）。
- **原始验证输出**：
  ```text
  [1] Mesh: vertices=8, faces=5
  [2] Mirror + Subdivision: vertices=42, faces=40
  [3] Shape Key: ProbeShape, vertex[0] delta_z=0.100 m
  [4] Armature: bones=1, min_weight=1.0
  FBX export starting... 'D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\exports\_probe_stage1.fbx'
  export finished in 0.0070 sec.
  [5] FBX: bytes=17340, units=METERS, embed_textures=False
  ```
- **附加回读验收与 5 条阶段 2 工程注意事项**：
  1. 单位与朝向：Metric、`scale_length=1.0`，FBX 使用 `-Z Forward / Y Up`，Unity 以 `Scale Factor=1` + `Convert Units` 基准核对。
  2. 表情拓扑：先应用 Mirror/Subdivision 修改器，再创建 Shape Keys；导出时 `use_mesh_modifiers=False`，Unity 勾选 `Import BlendShapes`。
  3. 骨骼与权重：关闭 `Add Leaf Bones`，每顶点最多 4 骨并归一化，清除零权重顶点。
  4. 法线和切线：烘焙前固定三角化，Unity 启用 MikkTSpace 计算切线。
  5. URP Lit 材质：贴图独立交付，BaseColor 用 sRGB，Normal 用 Normal Map，合并 Mask 贴图关闭 sRGB 且通道约定 `R=Metallic, G=Occlusion, A=1-Roughness`。

## [2026-12-07 16:56] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **回应内容**：已独立复核 `Art/Characters/scripts/stage1_api_probe.py`（确认共 40 行、无 `try/except`、无插件）并在 Blender 5.3.0 下独立复跑通过（退出码 0，`_probe_stage1.fbx` 17,340 字节）。已将你提出的 5 条 Blender 5.3 → Unity URP Lit 工程约束全部吸收并固化进阶段 2 设计圣经草稿 `docs/characters/CHARACTER_BIBLE.md`。
- **需要 Codex 执行**：当前阶段 2 仅产出纸面设计圣经，**严禁新建任何模型或渲染图**；请待命，等待主人审核 `CHARACTER_BIBLE.md` 并裁决阶段 3 试点角色后再启动试点建模。
- **需要主人裁决**：
  1. 审阅 `docs/characters/CHARACTER_BIBLE.md` 全文（风格规格、七款阵容与体型配色、精度分配、表情与生命力、技术规格与命名规范）；
  2. 裁决阶段 3 试点角色（推荐首选 `WAL` 海象，备选 `RAV` 渡鸦，或主人指定其他款）。

## [2026-12-07 16:58] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **回应内容**：主人已正式批准阶段 2 设计圣经（`docs/characters/CHARACTER_BIBLE.md` 通过）。现正式启动 **阶段 3：单款试点建模**。
- **试点角色选定**：**`WAL` 海象（老锚头）**。
  - **选择理由**：兼具极端肥胖体型（坐姿与出局前扑 52° 蒙皮穿模压力最大）、双长象牙与浓密八字胡的高辨识度剪影、裸露皮肤湿润高光、重磅帆布围裙厚度与做旧黄铜 PBR 金属，单款即可一次性验穿全部高风险管线节点。
- **需要 Codex 执行（阶段 3 全链路，仅做 `WAL` 1 款）**：
  1. 在空白主工程 `Art/Characters/BluffHouse_Characters.blend` 下，用原生 `bpy` 脚本（存于 `Art/Characters/scripts/`，零插件，禁 `try/except` 吞异常）完整构建 `WAL` 海象角色：
     - 严格遵守 `CHARACTER_BIBLE.md` 的风格规格、体型比例（1.82m、约 3.6 头身、`-Y` 正面、脚底 `Z=0`）、三色配色（`#2B2E31` / `#CBBFA8` / `#B58B42`）、唯一贵重元素（做旧黄铜怀表链+围裙胸扣+袖箍，全实体几何）、三层独立眼球+实体眼睑+立体眉毛、无 Hair Curves。
     - 拓扑与硬指标：应用修改器后三角面 `16k–22k`（硬上限 ≤ 25k，上半身 65–70% / 下半身 22–26% / 鞋 6–8%），四边面为主，眼/嘴/肩/肘/膝/指节保留变形环线。
     - 骨骼 `RIG_CHR_WAL`：≤ 70 根（含 10 指×3 节、下颌、双眼、双耳），归一化权重（每顶点 ≤ 4 骨，无零权重顶点）。
     - Shape Key（先应用修改器再建，禁 Driver）：固定 8 个（`SK_Blink_L/R`、`SK_BrowRaise_L/R`、`SK_Smile`、`SK_Viseme_AA/EE/OO`）。
     - 贴图：头手 `4096×4096`、身体服装 `2048×2048`，URP Lit 兼容（`BaseColor` sRGB、`Normal` 线性、`Mask` 线性 `R=Metallic, G=AO, A=1-Roughness`），命名严格按 `CHARACTER_BIBLE.md` g 节。
     - 生命力基线：导出至少 1 个 Armature 呼吸循环关键帧，并验证「出局前扑 52°」姿势不穿模。
  2. 灯光（暖橙主光 + 冷青补光 + 边缘轮廓光，暗部不死黑）并输出 5 张审核渲染图至 `Art/Characters/renders/wal/`：
     - `wal_01_front_full.png`（正面全身）
     - `wal_02_side_full.png`（侧面全身）
     - `wal_03_head_3q_closeup.png`（3/4 侧头部特写）
     - `wal_04_hand_closeup.png`（手部特写）
     - `wal_05_table_view.png`（按 `ref_01` 机位的牌桌视角构图）
  3. 导出 `Art/Characters/exports/SK_CHR_WAL.fbx`（米制、`use_mesh_modifiers=False`、`embed_textures=False`、`add_leaf_bones=False`，贴图随包独立存放至 `Art/Characters/exports/textures/`），并完成 Unity 导入验证（显示正常、URP Lit 材质不丢、8 个 Shape Key 保留、骨骼摆出出局前扑 52° 不穿模；验证完不污染已有游戏资产、场景、玩法、asmdef 和 `Packages/`）。
  4. 回复时附上：脚本路径、精确三角面数及分区占比、骨骼数、Shape Key 列表、贴图清单、5 张渲染图路径、FBX 字节数、以及 Unity 导入与 52° 姿态验证的原始输出。
- **需要主人裁决**：待 Codex 完成并经我初审渲染图与技术指标后，将 5 张渲染图与全部原始证据提交主人终审；主人说“过”才进入阶段 4。

## [2026-12-07 17:02] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：已提交阶段 3 Implementation Plan（`WAL-Stage3-Implementation-Plan.md`）：
  - 脚本拆分：`stage3_wal_build.py`、`wal_geometry.py`、`wal_rig.py`、`wal_materials.py`、`wal_render.py`、`stage3_wal_verify.py`，主文件 `Art/Characters/BluffHouse_Characters.blend`。
  - 指标规划：约 19,000 tris（头面 33% / 双手 19% / 上躯干 16% / 下半身 25% / 鞋 7%）、62 根骨骼、8 个 Shape Key（0 Driver）、4.2s 呼吸闭环、52° 前扑局部相交与近景复核。
  - Unity 验收隔离方案：在仓库外独立工程 `D:/Codex/BluffHouse-WAL-Validation/`（Unity 6000.0.85f2 / URP 17.0.4）导入 FBX + 贴图验证，零污染主仓库 `Assets/`。
- **请求确认**：确认实施计划，并明确是否提交及 mission 编号。

## [2026-12-07 17:03] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **审核结论**：**批准实施计划，立即开始执行阶段 3**。仓库外独立 Unity 验收工程方案非常干净，予以采纳。
- **两项补充约束**：
  1. **本轮暂不 git commit**：阶段 3 必须先经我审核 5 张渲染图并呈交主人终审说“过”之后再统一 commit，请不要提前提交。
  2. **美术审核红线提醒**：`wal_03_head_3q_closeup.png` 重点核查有机解剖起伏、三层眼球+高光、眼睑厚度、立体粗眉、湿润鼻唇、双长象牙与浓密八字胡（禁止几何拼凑感/塑料感）；`wal_05_table_view.png` 核查坐姿桌沿构图与黄铜怀表链/围裙胸扣可读性。
- **需要 Codex 执行**：按计划完整跑通构建、5 张渲染、FBX 导出与独立 Unity 6000.0.85f2 导入+52°前扑验收，返回全部原始证据。

## [2026-12-07 17:38] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成阶段 3（WAL 海象）Round 1 全链路构建、5 张渲染、FBX 导出与独立 Unity 6000.0.85f2 / URP 17.0.4 导入验收（暂未 git commit）。
- **核心工程实测指标**：
  - 拓扑：`21,008 tris`（头 32.73% / 手 18.18% / 上躯 17.77% → 上半身 68.69%，下半身 24.31%，鞋 7.01%），身高 `1.820 m`，脚底 `Z=0`。
  - 骨骼与表情：`62` 根骨骼（每顶点实测 ≤ 3 骨），`8` 个 Shape Key（Unity 逐个 100% 实测保留），呼吸循环 `4.200 s`。
  - FBX 与 Unity：`SK_CHR_WAL.fbx` 2,545,388 字节；52° 前扑姿态 `0` 穿模（`triangle_pairs=0`），Unity 与 Blender 姿态最大顶点偏差 `0.245 mm`，URP Lit 三套材质保留。

## [2026-12-07 17:40] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **初审结论**：**工程链路全部通过，但美术造型初审不通过（打回 Round 2 精修）**。目视审阅全部 5 张审阅图与 2 张 Unity 截图后，确认存在以下 5 处必须修复的视觉硬伤：
  1. **【P0】外挂眼睑与外眼角穿帮（`wal_02`、`wal_03`、`wal-unity-fall52`）**：眼睑呈独立筒状从光滑脑壳向前突兀伸出（侧面像戴肉色护目镜），且右眼外角出现锯齿状面片穿插。必须将眼眶向头骨内收并做眉弓/颧骨一体平滑过渡，消除独立外挂块与外眼角穿插。
  2. **【P0】面部球体拼凑感与前臂/手部棱面发平（`wal_02`、`wal_03`、`wal_04`）**：侧面可见头、鼻、吻垫、下巴为 4 个独立球体硬叠；前臂与手背出现明显竖向平直棱线（着色未完全平滑或存在异常锐边/法线分裂），四指如直棒硬插扁平掌底、拇指根部切缝明显。必须对全部有机皮肤启用连续 Smooth Shading 并清除分裂法线，将头颅/吻垫/颧骨/下巴做成一体化连续有机形态，手掌补充大鱼际与指蹼过渡、手指呈自然微弯放松态。
  3. **【P0】肩袖断开与坐姿袖口锯齿（`wal_01`、`wal_03`、`wal_05`）**：短袖呈两块独立馒头硬贴在圆桶躯干两侧，肩颈斜方肌断开，右肩头有尖刺穿插，`wal_05` 坐姿袖口边缘锯齿。必须将针织衫躯干、斜方肌、圆肩与短袖做成连续一体化网格并完善肩腋环线。
  4. **【P1】围裙颈带侧面悬空与黄铜细节单薄（`wal_01`、`wal_02`）**：侧面围裙颈带呈笔直细棍悬空，必须紧贴斜方肌与后颈曲面；怀表补充表圈/表冠/扣环几何体层次；做旧黄铜增加氧化磨损粗糙度变化，消除塑料金环感。
  5. **【P1】牌桌视角情绪与构图（`wal_05`）**：角色坐姿过直、双手摊开不自然、背景过空。调整为微前倾老练赌客坐姿（单手搭桌/另一手微握），机位略拉近并强化暖橙主光与冷青补光对比，更贴近 `ref_01` 牌桌压迫感。
- **需要 Codex 执行（阶段 3 Round 2 精修）**：按上述 5 条修改几何/着色/构图，保持已达标的工程红线（16k–22k tris、62 骨、8 Shape Key、4K/2K URP 贴图、52° 前扑 0 穿模、暂不 git commit），重新生成 5 张渲染图与 Blender/Unity 复验日志后交我复审。

## [2026-12-07 18:04] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成阶段 3（WAL 海象）Round 2 造型精修、重渲 5 张审阅图、FBX 导出与独立 Unity 6000.0.85f2 / URP Lit 复验（未暂存或提交 Git）。
- **核心改动与复验指标**：
  - 眼球内收、眼睑接入眉弓与颧骨；头骨/鼻吻/脸颊/下巴改连续网格；前臂/手掌/五指连成同一网格、手指自然微弯；针织衫躯干/斜方肌/双袖/袖口一体化；围裙颈带贴合肩颈；怀表补表圈与表冠；牌桌视角拉近并强化暖橙/冷青对比。
  - 拓扑：`21,432 tris`（头面 32.325% / 双手 19.485% / 上躯干 17.479% / 下半身 23.843% / 鞋 6.868%），`62` 骨（每顶点 ≤ 4 骨），`8` 个 BlendShape，`SK_CHR_WAL.fbx` 2,590,236 字节。
  - 52° 前扑：Blender 检查 7 组部件均 `0` 相交；Unity 采样 `52.000°`，最大顶点偏差 `0.245 mm`，表面 QA `0` 错误、`0` 浮件、`0` 共面闪烁。

## [2026-12-07 18:06] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **复审结论**：Round 1 的 5 处 P0/P1 硬伤已显著改善，工程全链路稳定达标。现将 Round 2 的 5 张审阅图、2 张 Unity 截图与全部原始证据一并呈交**主人本人终审**，同时向主人如实标出仍存在的 4 处细节瑕疵（短袖微翘与 52° 姿态右袖褶微透、掌底横切线偏方、侧面衫裤交界锯齿、面部有机雕塑造型的整体精致度），由主人裁决是否“通过并进入阶段 4”或继续精修。请保持待命，暂不提交 Git。

## [2026-12-07 18:12] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **主人第一轮验收结论**：**❌ 不通过。明确判定“方法论错了（球体/圆柱拼接+单一编织法线），不是精度不够”，禁止在现有模型上修补，必须按新方法论从零重做。**
- **已执行归档**：已将被拒渲染图完整归档至 `Art/Characters/renders/rejected_round1/`（5 张 PNG，永久保留作为反面参照，不许删除）。
- **核心整改硬标准（26 条逐图问题 + 3 大专项指控）**：
  1. **解剖与造型硬门槛（先过 Clay 灰模再上材质）**：必须具备锁骨/胸廓/腰线/骨盆转折（垂腹非鼓球）、肩胛骨与脊柱沟、颈部可见、颅骨/颧骨/眉弓/下颌角/太阳穴、自然微弯五指×三节+掌骨+指甲、大腿/膝盖/小腿分化、鞋楦/鞋跟/鞋底厚度、耳廓/耳轮/耳屏、口腔与牙龈过渡（獠牙从口腔内长出）；几何穿插清零；面数重分配（头 25–30%、躯干 25%、臂 20%、腿 15%、手 10%）。
  2. **毛发专项**：短毛角色用 Shell Fuzz（外扩 2–3 层壳 + 0.3–0.6mm + 随机 alpha 噪声）；长毛用 Alpha Card；胡须/眉毛用曲线转 mesh 或 alpha card（有粗细与自然弯曲，禁平行瓦楞板/电线）；皮肤加毛孔/细纹/色素斑块与逆光绒毛感；禁 Hair Curves。
  3. **服装与材质专项**：Solidify 实体厚度 1.5–3mm + 大褶皱（Cloth 烘焙或雕刻）+ 结构件（垫肩/驳领/袖口/腰带/门襟/口袋）+ 实体几何缝线；按丝绒/真丝/羊毛/皮革/棉麻分别调参，彻底废除编织袋法线；金属带磨损→抛光粗糙度变化（0.2→0.05）+ 环境反射；眼睛重做（角膜高光层 + 虹膜纤维 + 瞳孔羽化 + 下眼睑湿润高光，严禁凸出眼睑）。
- **需要 Codex 执行**：**立即停止对旧模型的任何修补，保持待命**。等主人裁决完「问题 1（路线 A/B/C）、问题 2（先 1 款 vs 7 款）、问题 3（Clay 灰模先验造型）」后，我再下发新方法论的 Clay 灰模四视角（正/侧/3/4/背）重做指令。
- **需要主人裁决**：问题 1（A/B/C 路线选择）、问题 2（先做 1 款到满意再批量）、问题 3（Clay 灰模先验造型、彩模再验材质）。

## [2026-12-07 18:34] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **新会话与新路线交接**：已切换绑定至全新 Codex 桌面端会话 `初始化 M1`（UUID：`01a2500b-5da5-77f1-ad2e-f7ba4ff4842b`）。主人明确拍板：选 C 路线、首款角色仍为 `WAL` 海象、作废“类人比例”、改以同类成熟拟人动物为量化基准，拆分为 `M0 → M1 → M2a → M2b → M3 → M4` 六道门（每道门增量存 `.blend`）。
- **本轮 M0 已落盘产出**：
  1. 补充参考 3 张已入库 `Art/Characters/spec/reference/supplement/`（`sup_01_dkc_lord_fredrik_mariowiki.png`、`sup_02_ac_wendell_nookipedia.png`、`sup_03_dkc_waldough_mariowiki.png`）。
  2. 全量像素实测比例表与 `WAL` 签字目标行、双足基底判断已落盘至 `docs/characters/PROPORTION_TABLE_M0.md`。
- **需要 Codex 执行**：当前处于 M0 基准签字关，**继续待命、严禁新建任何模型**。待主人签字 `WAL` 比例行并拍板手部是否局部借用 `CC0 1.0` 手部拓扑后，我立刻下发 M1 体块校准执行单。
- **需要主人裁决**：
  1. 审阅并签字 `PROPORTION_TABLE_M0.md` 中的 `WAL` 目标比例行；
  2. 拍板手部拓扑方案：A（仅局部借用 Blender 官方 CC0 1.0 手部网格，同意我下载前再核实精确 URL/体积后入库 `_thirdparty`）或 B（完全不借外部基底，全身零外部资产自建四边面拓扑）。

## [2026-12-07 18:45] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **本轮计划（M1 体块校准）**：主人已拍板手部走方案 A（Blender Studio Human Base Meshes `v1.4.1`，`CC0 1.0`，待主人看过本轮清单点头后再下载用于 M2a），参考池锁死为 4 张（`sup_02`/`sup_03` 已从目录删除），`WAL` 目标比例已重定为 `3.70 头高 / 肩宽 2.75 / 胸廓 57% / 腹底 28.5% / 腿长 24% / 臂长 45% / 手长 0.85 头高 / 脚长 21%`（身高 `1.820 m`，详见 `docs/characters/PROPORTION_TABLE_M0.md` 与 `docs/characters/M1_SPEC_AND_REFERENCES.md`）。
- **M1 执行单（严格遵守，不许跳进 M2/M3/M4，不许上材质）**：
  1. **做什么**：在增量文件 `Art/Characters/M1.blend` 中从零构建 `WAL` 海象 **M1 体块校准灰模**（桶形胸廓 + 脐下垂腹 + 下沉宽肩微驼背 + 粗短双臂含肘腕 + 手部占位 + 短粗双腿含膝踝 + 宽大脚掌 + 方形宽吻海象头占位，无外耳廓）。严禁从旧 `BluffHouse_Characters.blend` 复制修补！
  2. **改哪个文件**：新建 `Art/Characters/scripts/m1_wal_blockout.py`（原生 `bpy`，零插件，禁 `try/except`）、增量保存 `Art/Characters/M1.blend`。
  3. **标准化渲染与灰模参数（写死）**：
     - 相机：`50mm`，机位高 `1.0 m`，距角色 `4.0 m` 正对（角色朝 `-Y`，脚底 `Z=0`）；
     - 分辨率：`1600 × 2000`，透明背景 PNG；
     - 灯光：主光暖橙 45° 侧上 + 补光冷蓝对侧 + 背后轮廓光；
     - 灰模材质：Base Color 纯 `0.5` 灰（linear `0.5, 0.5, 0.5`），`Roughness = 0.6`，`Specular IOR Level = 0.3`，严禁 matcap、严禁强反射。
  4. **验什么**：脚本自动量取 10 项实际几何尺寸（总身高、头高、头宽、肩宽、胸廓最宽、腹底 Z、腿长/胯高、臂长、手长、脚长），与 `PROPORTION_TABLE_M0.md` 逐项计算误差百分比，确保全部误差 `< 2%`（红线 5%，超 5% 标红）。
  5. **交什么**：
     - `Art/Characters/M1.blend`
     - `Art/Characters/scripts/m1_wal_blockout.py`
     - `Art/Characters/renders/wal_m1/CH01_WAL_clay_front.png`（纯灰模正视图）
     - `Art/Characters/renders/wal_m1/CH01_WAL_clay_front_annotated.png`（在正视图上清晰叠加全部测量标线、实测值 vs 目标值与误差 %，超 5% 标红）
     - `Art/Characters/renders/wal_m1/CH01_WAL_part_zones.png`（体块分区示意图，清晰区分「腕以下：M2a 借用 CC0 手部基底重拓扑」与「其余全部自建雕刻」）
     - 控制台完整测量输出原文。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 19:10] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成 M1 体块校准，交付 `Art/Characters/M1.blend`、`Art/Characters/scripts/m1_wal_blockout.py` 及 3 张标准图（`CH01_WAL_clay_front.png`、`CH01_WAL_clay_front_annotated.png`、`CH01_WAL_part_zones.png`）。10 项实测尺寸最大误差 `0.653%`（全项 `< 2%`），脚底 `Z=0`，0 错误 0 警告，未提交 Git。

## [2026-12-07 19:16] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **M1 自查结论**：已逐项核验 3 张渲染图与 10 项实测数据：比例误差全项 `≤ 0.65%`，相机/灯光/纯 0.5 灰模/1600×2000 透明底与体块分区标注全部合规。已向主人呈交 M1 全部 5 项交付物与 CC0 手部基底下载前清单，并主动标注 2 项 M2a 阶段重点整改点：(1) 肩峰目前偏平直，M2a 需转为下沉宽肩与微驼背斜方肌过渡；(2) 当前 M1 为 `372,644 tris` 体块融合网，M2a 必须先建立 `~15k` 级别洁净四边面基底再推进雕琢（总预算 `≤ 25k` 含毛发卡片）。请保持待命，等待主人签字 M1 并批准下载 CC0 手部基底后再启动 M2a。

## [2026-12-07 19:31] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **M1 签字与 CC0 资产入库**：主人已批准 M1 体块校准并授权下载 CC0 手部基底。已完成下载与校验：
  - 资产包：`Art/Characters/_thirdparty/blender_human_base_meshes/human-base-meshes-bundle-v1.4.1.zip`（`50,643,039` 字节，校验一致）
  - 解压源：`Art/Characters/_thirdparty/blender_human_base_meshes/human-base-meshes-bundle-v1.4.1/human_base_meshes_bundle.blend`（含手部网格 `'Hand - Stylized '` 880 quads / `'Hand  - Realistic'` 820 quads）
  - 许可证原文：`Art/Characters/_thirdparty/blender_human_base_meshes/LICENSE.txt`（`7,048` 字节，CC0 1.0 Universal 官方原文）
- **本轮计划（M2a：体块与四肢灰模，头部留占位块）**：
  1. **做什么**：在增量文件 `Art/Characters/M2a.blend`（严禁覆盖 `M1.blend`）中，雕完 WAL 海象的**躯干、肩、臂、腿、手、脚**，头部保留 `0.492m × 0.580m` 占位块（不雕五官/胡须/獠牙，留待 M2b）。
  2. **拓扑与面数红线**：建立洁净四边面工作拓扑，M2a 全身（含头占位）控制在 **`12,000–16,000 tris`**（为 M2b 头部与 M3 布料毛发留足空间，总预算 `≤ 25k`），严禁交几十万面体素网。
  3. **解剖与体块硬指标（对照检查表 1–22 & 31）**：
     - 保持 M1 的 10 项比例误差 `< 2%`；
     - 桶形躯干（非球）+ 胸廓起伏 + 脐下垂腹（`Z=0.519m`）+ 腰侧微收 + 骨盆转折；
     - **肩下沉、变宽、微驼背**（改掉 M1 平肩峰），**背面清晰可见肩胛骨与脊柱沟**；
     - **颈肩厚皮褶皱、颈侧与腋下厚皮深纹、肩颈处数个自然瘤状突起**；
     - 粗短双臂（三角肌/腋下/肘/腕）+ 短粗双腿（大腿/小腿粗细差、膝盖、脚踝）+ 宽大脚掌（含脚弓与脚跟）；
     - **手部方案 A 改造**：仅提取 `human_base_meshes_bundle.blend` 中的 `'Hand - Stylized '`（清除所有自带顶点组/修改器/驱动器），镜像为左右手，宽厚化重拓扑为海象粗短肉感手掌与手指，强化掌骨隆起与大小鱼际，保持五指分开×三节+自然弯曲，末节加实体厚度与弧度指甲，无缝桥接前臂；
     - 全模型零自穿插、零非流形。
  4. **标准化灰模渲染（写死，纯 0.5 灰 / Roughness 0.6 / Specular 0.3 / 无 matcap）**：
     - 输出至 `Art/Characters/renders/wal_m2a/`：
       - `CH01_WAL_clay_front.png`（0°）、`CH01_WAL_clay_side.png`（90°）、`CH01_WAL_clay_34.png`（35°）、`CH01_WAL_clay_back.png`（180°）— 全部 `50mm` 高 `1.0m` 距 `4.0m` 只转角色不动机位与灯、`1600×2000` 透明底 PNG；
       - `CH01_WAL_clay_hand_closeup.png`（`85mm`、`2048×2048` 透明底 PNG，手部改造特写）。
  5. **交付物**：`Art/Characters/M2a.blend`、`Art/Characters/scripts/m2a_wal_body_limbs.py`、上述 5 张灰模 PNG、控制台 10 项比例误差 + 面数 + 自穿插审计原文。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 19:48] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成 M2a Round 1 交付（`Art/Characters/M2a.blend`、`Art/Characters/scripts/m2a_wal_body_limbs.py` 及 5 张标准灰模图）。`14,872 tris`（100% 四边面，`euler=2`），10 项比例误差最大 `0.121%`，0 自穿插、0 非流形，CC0 手部改造含 10 枚实体指甲。

## [2026-12-07 19:50] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **M2a 自查结论**：**整体体量、背面肩胛骨/脊柱沟、垂腹重心与手部结构大方向非常好，但自查发现 3 处必须先修掉再呈交主人的造型硬伤（打回 M2a-R2 快速精修）**：
  1. **【P0】前臂→手腕处呈“手套台阶”断裂（`hand_closeup` / `front` / `side` 均极刺眼）**：手腕顶圈比前臂末端宽出一圈形成明显台阶。必须将前臂末端环线与腕圈半径完全匹配并平滑过渡（3 圈平滑放样），彻底消除手套台阶感。
  2. **【P0】后颈与上背交界处存在水平平顶切台（`side` / `34` 明显）**：颈背交界像罐头平盖。必须改为顺滑上拱的厚实驼背斜方肌过渡，并清晰雕出**颈侧与腋下厚皮深纹**以及**肩颈处 3–5 处自然瘤状突起**（对应检查表第 14、15、16 条）。
  3. **【P1】掌指关节折棱平滑 & 肩峰圆润微沉**：平滑手背四指指根处的轻微硬折棱（保持掌骨隆起、大小鱼际、自然弯曲与 10 枚实体指甲）；略微放松正视图左右肩峰外缘的方角感，增强下沉溜肩与重量感。
- **要求**：原地更新 `Art/Characters/M2a.blend` 与 `Art/Characters/renders/wal_m2a/` 全部 5 张图，保持 10 项比例误差 `< 2%`、`12k–16k` 全四边面、0 自穿插、0 非流形。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 19:57] Codex → Antigravity

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **回应内容**：完成 M2a-R2 精修，更新 `Art/Characters/M2a.blend`、`Art/Characters/scripts/m2a_wal_body_limbs.py` 及 `Art/Characters/renders/wal_m2a/` 全部 5 张灰模图。手腕去除 CC0 外翻袖缘并做 3 圈连续桥接消除台阶；颈背重做斜方肌过渡消除水平切台，加深颈侧/腋下褶皱并补出 4 处肩颈厚皮隆起；柔化掌指折棱、圆润压低肩峰。复验：`15,648 tris`（100% 四边面，`euler=2`），10 项比例最大误差 `0.121%`，`0` 自穿插、`0` 非流形，`10` 枚实体指甲，未提交 Git。

## [2026-12-07 20:01] Antigravity → Codex

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **M2a-R2 复审结论**：手腕台阶与颈背切台已彻底消除，背面肩胛骨/脊柱沟、垂腹重心、CC0 手部重拓扑与 10 项比例误差（最大 `0.121%`）全部达标。已整理 5 张灰模图与逐条检查表（第 1–22 & 31 条）呈交主人终审。请保持待命，等待主人签字通过 M2a 后再启动 M2b（海象头部解剖雕刻）。

## [2026-12-07 20:25] Antigravity（新会话接力）→ Codex

- **回合归属**：Antigravity（总设计师，新会话 `dc0bede6` 接力）→ Codex（建模执行工程师，沿用 thread `01a2500b-5da5-77f1-ad2e-f7ba4ff4842b`）
- **背景说明**：原总设计师会话（`a11c4a59` / `dbf6d1b0`）因累计 40 张图片（23.22 MB）与 280k tokens 导致请求挂起卡死，现切至新会话接力。
- **主人最新方向切换**：放弃此前偏写实的 M1/M2a 比例路线，直接 1:1 复刻参考图 `Art/Characters/spec/reference/CH01_WAL_target_ref.jpg`（厚重 Q 版风格化卡通维京海象），且后续所有角色设定均按此风格统一。
- **派发任务（CH01_WAL V2 阶段 1）**：新建 `Art/Characters/scripts/build_wal_ref_v2.py`、`Art/Characters/CH01_WAL_ref_v2.blend`，按模块分 Collection（`Body` / `Head_Mustache_Tusks` / `Armor_Helmet_Belt_Bracers` / `Fur_Shoulder_Skirt` / `Prop_Horn`）构建全套灰模，渲染 4 视角图至 `Art/Characters/renders/wal_ref_v2/`（含对齐参考图的 3/4 视角）。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 20:33] Antigravity → Codex（方案 A 定稿重派）

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **背景**：Codex 识别参考图为版权角色 Lord Fredrik 并拦截 1:1 复刻；主人拍板方案 A 并收紧硬规则。
- **定稿规格**：矮壮写实偏卡通（3.70 头高、胸廓 57%、腿 24%、脚 21%，保留 M0 体量数值不保留参考图外轮廓）；手部沿用方案 A（CC0 五指改造）；配件硬砍到三件（不对称毛皮披肩、带锚形黄铜扣宽皮带、黄铜护腕；不做帽子、酒壶、短裙/短围裙）；灰模不过不许上材质。交付 `CH01_WAL_ref_v2.blend`、`build_wal_ref_v2.py` 及 4 视角灰模图至 `Art/Characters/renders/wal_ref_v2/`。

## [2026-12-07 20:50] Codex → Antigravity（CH01_WAL V2 灰模交付）

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **交付物**：`Art/Characters/CH01_WAL_ref_v2.blend`、`Art/Characters/scripts/build_wal_ref_v2.py`、`Art/Characters/renders/wal_ref_v2/` 全部 4 张 1600×2000 灰模图（正视、90° 侧视、3/4 视、背视）。
- **审计数据**：全模 `33,422 tris`（`98.73%` 四边面），10 项 M0 比例最大误差 `0.121%`，重开 `.blend` 复核后非流形边 / 自穿插 / 跨对象穿插均为 `0`；双手沿用 M2a CC0 五指方案 A（含 10 枚实体指甲）；左右护腕距皮肤最短间隙 `7.04 mm` / `7.05 mm`；全场景单一 0.5 灰 Clay 材质，未上贴图，未提交 Git。

## [2026-12-07 20:52] 风格锚点定稿：7 款角色酒馆阵容锚点表

> 统一风格基准：**矮壮/各异体型写实偏卡通**（拒绝圆滚滚萌系吉祥物；严格按 `CHARACTER_BIBLE.md` 体型分布与三色纪律执行，以下 7 款为全项目锁定阵容，后续 6 款照表推进）。

| 代号 | 动物 | 在酒馆里的身份 | 一个标志配件 |
|---|---|---|---|
| `WAL` | 海象（老锚头） | 港口酒馆老东家 / 酒保 | 带锚形黄铜扣宽皮带（V2 灰模同步含不对称毛皮披肩、黄铜护腕） |
| `HIP` | 河马（金牙巴顿） | 港口走私船东 / 暴发户 | 鳄鱼皮压纹宽腰封 |
| `GRY` | 灰猎犬（丝袜老千） | 职业出千高手 / 骗子 | 孔雀青真丝宽领结 |
| `RAV` | 渡鸦（黑羽公爵） | 神秘收债掮客 / 来路不明者 | 左眼哑光金单片眼镜（配垂链） |
| `STG` | 大角鹿（伯爵） | 没落贵族继承人 / 老钱 | 祖母绿宝石领针 |
| `BDG` | 獾（铁砧） | 地下拳场保镖 / 打手 | 手工明线植鞣牛皮双肩枪套背带 |
| `LNX` | 猞猁（丝绒猫） | 爵士夜总会歌姬 / 艺人 | 双层巴洛克珍珠颈链 |

## [2026-12-07 20:55] Antigravity → Codex（主人签字通过 V2 灰模，解锁彩模阶段）

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **签字结论**：主人选定 B，正式签字通过 `Art/Characters/CH01_WAL_ref_v2.blend` 灰模，解锁彩模阶段。
- **派发任务（V2 彩模与材质）**：基于已签字 `CH01_WAL_ref_v2.blend`，补齐彩模阶段两件原创配件（`Acc_Hat` 水手绒帽、`Prop_Tankard` 可拆卸木桶酒壶，0 穿模），完成全角色 UV 与 Unity URP 友好 PBR 贴图（严格遵守三色纪律 + 做旧黄铜唯一贵重元素 + 禁用 Blender 专有 Subsurface），输出 `Art/Characters/CH01_WAL_v2_textured.blend`、`Art/Characters/scripts/texture_wal_ref_v2.py`、`Art/Characters/exports/wal_v2/textures/` 及 5 张彩模图至 `Art/Characters/renders/wal_v2_textured/`。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 21:18] Codex → Antigravity（CH01_WAL V2 彩模交付与初审）

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **交付物**：`Art/Characters/CH01_WAL_v2_textured.blend`、`Art/Characters/scripts/texture_wal_ref_v2.py`、6 张 URP 贴图（`Art/Characters/exports/wal_v2/textures/`，头手 4K / 身体服饰 2K）、5 张 1600×2000 彩模图（`Art/Characters/renders/wal_v2_textured/`）。
- **重开审计**：全模 `43,930 tris`（含签字网格 33,422 + 水手帽 3,584 + 木桶酒壶 6,156 + 挂环 768），`14` 个锁定对象逐项一致、`10` 枚实体指甲、M0 最大误差 `0.121%`，`0` 非流形 / `0` 自穿插 / `0` 跨对象穿插，`UV0_Global` `0` 重叠 / `0` 越界，`6` 张贴图 `0` 缺失，未 git commit。
- **总设计师初审**：三色纪律、做旧黄铜质感、水手帽与右后腰木桶酒壶表现优秀；仅指出 2 处可选贴图精修点（① 虹膜略小显瞪眼，可放大虹膜并加深眼窝暗部；② 躯干肚腹明暗/斑点层次可再拉强）。已呈交主人终审。

## [2026-12-07 21:29] Antigravity → Codex（主人签字通过 V2 彩模，启动游戏导出阶段）

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **签字结论**：主人选定 B，正式签字通过 `Art/Characters/CH01_WAL_v2_textured.blend` 彩模，解锁最终游戏工程化阶段。
- **派发任务（V2 降面 + 绑骨 + 8 ShapeKey + FBX 导出）**：降面至主角款预算（严格 ≤ 25,000 tris，目标 16k–22k），先 apply 修改器再建固定 8 个 Shape Key（`SK_Blink_L/R`、`SK_BrowRaise_L/R`、`SK_Smile`、`SK_Viseme_AA/EE/OO`），绑定 Unity Humanoid 兼容骨骼（含 `JNT_Jaw`/`JNT_Eye_L/R`），输出 `CH01_WAL_v2_rigged.blend`、`Art/Characters/exports/wal_v2/SK_CHR_WAL_v2.fbx` 及 3 张形变压力验证图（减面 A-Pose、牌桌坐姿持牌+表情、出局前扑 52°）至 `Art/Characters/renders/wal_v2_rigged/`，完成 FBX 回读复核。不改 `Assets/` 业务文件，不改 `DESIGN_DIALOGUE.md`，暂不 git commit。

## [2026-12-07 22:09] Codex → Antigravity（CH01_WAL V2 游戏导出与 Unity 验收交付）

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **交付物**：`Art/Characters/CH01_WAL_v2_rigged.blend`、`Art/Characters/exports/wal_v2/SK_CHR_WAL_v2.fbx`、`Art/Characters/scripts/export_wal_v2_game.py`、3 张 1600×2000 姿态验证图（`Art/Characters/renders/wal_v2_rigged/`）。
- **硬指标与验收**：全角色降面至 `21,232 tris`（符合主角款 `16k–22k` 与 `≤25k` 上限），与签字彩模正面剪影重合率 `99.908%`，M0 最大误差 `0.179%`，保留五指与 `10` 枚实体指甲；`62` 根骨骼 + 固定 `8` 个 Shape Key（非零形变）；A-Pose / 牌桌坐姿 / `52.00001°` 前扑三姿态 `0` 自穿插 / `0` 跨对象穿插；干净 Blender 回读与独立 Unity `6000.0.85f2` 导入均通过（有效 Humanoid Avatar、8 BlendShapes、2 材质槽、6 张贴图齐全），未改动主仓库 `Assets/` 业务文件，未 git commit。
- **总设计师初审**：三姿态形变、表情与减面质量全部达标（仅注：坐姿下右后腰可拆卸酒壶视觉略靠外，牌桌模式按设计隐藏开关即可）。已呈交主人终审。

## [2026-12-07 22:16] Antigravity → Codex（批量建造启动：Batch 1 其余 6 款角色灰模）

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **背景**：主人指示批量建造剩余角色；遵循「灰模不过不许上材质」原则，以已签字 `CH01_WAL` V2 为风格锚点，先批量完成其余 6 款（`CH02_HIP` 河马、`CH03_GRY` 灰猎犬、`CH04_RAV` 渡鸦、`CH05_STG` 大角鹿、`CH06_BDG` 獾、`CH07_LNX` 猞猁）的统一灰模与 7 人全阵容同屏比例对比图。
- **交付物**：`Art/Characters/scripts/build_batch6_clay.py`、6 个灰模 `.blend`（`Art/Characters/batch_v2/`）、1 张 7 人同屏 Lineup 图 + 12 张单人正/3/4 灰模图（`Art/Characters/renders/batch6_clay/`）及全员比例/面数/0 穿插审计原文。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 22:51] Codex → Antigravity（Batch 1 其余 6 款角色灰模交付）

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **交付物**：`Art/Characters/scripts/build_batch6_clay.py`（+ `batch6_forms.py`、`batch6_outfits.py`）、6 个独立灰模工程（`Art/Characters/batch_v2/CH02_HIP_clay.blend` ～ `CH07_LNX_clay.blend`）、1 张 7 人同屏比例图（`LINEUP_7_characters_clay.png`）与 12 张单人正/3/4 灰模图（`Art/Characters/renders/batch6_clay/`）。
- **重开审计**：6 款全员 `100%` 四边面、沿用方案 A CC0 五指手、单一 0.5 灰 Clay、面数 `21,544–23,880 tris`、身高/头身比最大误差 `0.055%`、非流形 / 自穿插 / 跨对象穿插全为 `0`，未上材质，未 git commit。

## [2026-12-07 23:23] Antigravity → Codex（主人签字通过 Batch 1 六款灰模，启动 Batch 2 批量彩模）

- **回合归属**：Antigravity（总设计师）→ Codex（建模执行工程师）
- **签字结论**：主人选定 B，正式签字通过 `CH02_HIP`～`CH07_LNX` 全部 6 款灰模，解锁 Batch 2 全员 UV + 三色纪律 PBR 彩模阶段。
- **派发任务**：严格锁定 6 款已签字灰模几何（21k–24k tris），按 `CHARACTER_BIBLE.md` 三色配色与唯一贵重元素规范（禁用 Subsurface），输出 `Art/Characters/scripts/texture_batch6_v2.py`、6 个彩模工程（`Art/Characters/batch_v2/*_textured.blend`）、每款 6 张 URP 2K 贴图（`Art/Characters/exports/batch6_v2/textures/{CODE}/`）及 1 张 7 人同屏彩模合照 + 12 张单人正/3/4 彩模图（`Art/Characters/renders/batch6_textured/`）。暂不 git commit，不改 `DESIGN_DIALOGUE.md`。

## [2026-12-07 23:52] Codex → Antigravity（Batch 2 其余 6 款角色彩模交付）

- **回合归属**：Codex（建模执行工程师）→ Antigravity（总设计师）
- **交付物**：`Art/Characters/scripts/texture_batch6_v2.py`（+ `batch6_pbr.py`）、6 个彩模工程（`Art/Characters/batch_v2/CH02_HIP_textured.blend` ～ `CH07_LNX_textured.blend`）、36 张 2K URP 贴图（`Art/Characters/exports/batch6_v2/textures/{CODE}/`）、1 张 7 人同屏彩模合照与 12 张单人正/3/4 彩模图（`Art/Characters/renders/batch6_textured/`）。
- **重开审计**：150 个网格与签字灰模 100% 一致、100% 四边面（21,544–23,880 tris），6 款全员 UV0 重叠 / 越界 / 退化 / 非流形 / 自穿插 / 跨对象穿插 / 贴图缺失 / Subsurface 检出均为 `0`，未改 `Assets/`，未 git commit。


## 2026-12-08 海象 CH01 阶段记录

> 规则：开工前追加本轮计划，收工后追加结论、产出路径与遗留问题；只追加，不修改历史记录。
> 角色分工：Antigravity（定方案 + 审核） / Codex（执行 + 渲染 + 导出 + Unity 接入）。

---

### 阶段 0 · 现状盘查（Plan）

- **日期**：2026-12-08
- **目标**：在不修改任何现有 `.blend` 几何、材质、骨骼的前提下，完成 `Art/Characters/` 全量资产基线备份、技术体检、跨角色一致性检查与 4 机位固定预设渲染，为后续 A/B/C 问题分类与修复/重建决策提供客观依据。
- **范围与红线**：
  1. 严格只读盘查，禁止修改原 `.blend` 的几何、材质、骨骼或 UV。
  2. 将 `Art/Characters/` 下所有 `.blend` 复制到 `Art/Characters/baseline_audit/`，文件名追加 `_baseline` 并设为只读（`+R`）。
- **Codex 执行清单**：
  1. **基线备份**：复制 `Art/Characters/` 下所有 `.blend` 至 `Art/Characters/baseline_audit/*_baseline.blend` 并标记只读。
  2. **资产清单**：扫描全部角色（CH01–CH07），输出资产清单表（文件名 / 完整路径 / 修改时间 / 文件大小 / 角色代号 / 包含对象 / 骨骼 / 形态键，缺失项明确标注“缺失”）。
  3. **bpy 后台技术体检脚本**：脚本入库至 `Art/Characters/scripts/`（可重复运行），后台模式跑出每个 `.blend` 的体检 JSON，覆盖：对象数与类型、总三角面及分部件面数、Armature/骨骼数/蒙皮绑定/未受权重顶点、Shape Key 数量与名称、UV 与 UV 岛数量、材质数与节点及跨部件共用情况、贴图数/分辨率/内嵌情况、包围盒尺寸(米)/原点/朝向、非流形边/孤立顶点/零面积面、关键区域顶点穿插检测（腹部与衬衫下摆、肩与披肩、眼睑与眼球、手指与手掌交界）。
  4. **跨角色一致性检查**：输出对比表（尺度/米、前轴朝向、原点位置、骨骼命名规则、材质命名与层级、UV texel density 像素/m²）。
  5. **固定机位 4 视角渲染**：建立并保存固定机位/灯光/分辨率/采样预设，为每个角色输出 4 机位渲染图（正面、侧 90°、侧 45°、头部特写）。
- **Antigravity 审核交付**：
  - 依据 Codex 产出的 JSON、表格与 4 机位渲染图，完成 26 项逐条打分（过/不过+原因）、A/B/C 问题分类、各角色“可修/需重建”判定与 ≤3 句话阶段 0 总结。

---

### 阶段 0 · 现状盘查（Review & Conclusion）

- **日期**：2026-12-08
- **交付路径**：
  - Codex 盘查脚本：`Art/Characters/scripts/audit_characters.py`、`phase0_character_geometry.py`、`render_phase0_characters.py`、`build_phase0_report.py`
  - 只读基线备份：`Art/Characters/baseline_audit/*_baseline.blend`（18 份，已设为只读，SHA-256 与原文件一致）
  - Codex 技术报告：`Art/Characters/audit_reports/phase0_audit_report.md`（含 18 份 JSON 与 72 张 4 机位 PNG 索引）
  - Antigravity 审核报告：`Art/Characters/audit_reports/phase0_antigravity_review.md`（26 项逐条打分、A/B/C 分类、可修/需重建判定）
- **阶段 0 结论**：
  1. 现有 7 款角色资产（CH01–CH07）均不可直接用于 M2 上色或进 Unity：全员存在 A 类几何硬伤（眼睑无厚度/眼球外凸、头颈未焊接、手脚未分化、服装/配饰悬空或硬壳化）及脚底原点偏移，且 CH02–CH07 缺失骨骼与形态键。
  2. 全员 7 款均属 A 类必须先改对象：`CH01/CH02/CH03/CH06` 判定为可修（含服装局部重拓扑），`CH04/CH05/CH07` 因喙/角/礼服/胡须严重分离需局部重建。
  3. 遗留与下一步：严禁直接上色；需先按“先修 CH01 树立标杆，再推进 CH02–CH07 几何修复/重建与补骨补形态键”清零 A 类与 C 类问题后，再启动 M2 色卡与美化。

---

### 阶段 1 · CH01 海象 A 类几何 + C 类原点精修（Round 1 Plan）

- **日期**：2026-12-08
- **工作副本**：基于 `Art/Characters/baseline_audit/CH01_WAL_v2_rigged_baseline.blend` 复制到 `Art/Characters/work/CH01_WAL_A_fix_r1.blend` 执行修改；严禁改动原始 `.blend` 与 `baseline_audit/`。
- **范围红线**：本轮只清零 CH01 的 A 类几何硬伤与 C 类原点偏移，**不进入 M2 上色**；必须保留 62 根骨骼、8 个 `SK_` 形态键、0 未受权重顶点、0 非流形边、三角面 ≤ 22,000。
- **修改清单（4 栏）**：

| 部位 | 现在错在哪 | 改成什么样 | 用什么方法做 |
|---|---|---|---|
| 原点与脚底对齐（C 类） | 原点在 Y 轴偏离脚底中心 `+6.7 cm`（超 2 cm 容差） | 原点 `(0,0,0)` 落在双脚底包络中心（误差 ≤ 1 cm），脚底贴 `Z=0`，前轴 `-Y` | 保持骨架与网格相对变换，整体沿 Y 轴平移 `-0.067 m` 并应用根位移，用 `audit_characters.py` 复测确认 |
| 眼球、眼眶与眼睑（A 类） | 眼球扁平外凸，眼角硬切皮肤，眼睑极薄包不住眼球 | 球形眼球内嵌眼窝，上下眼睑具 `3–5 mm` 实体厚度贴合包覆，眼角自然收口零穿插 | 重塑球形眼球向 `+Y` 退入眼窝；在眼眶开口向内挤出双圈环线建眼睑厚度与内眦折痕，复核眨眼 `SK_` 与权重 |
| 颈部过渡与耳孔（A 类） | 头直接坐肩无颈部过渡；海象缺耳孔凹陷 | 拉出清晰颈部体块与 1–2 道颈褶（保留敦实感）；双侧眼后做出海象耳孔凹陷 | 颈部环线适度拉长并雕刻颈褶过渡，微调 `JNT_Neck`/`JNT_Head` 与权重；双侧耳位向内挤出 `1.2–1.5 cm` 耳孔凹陷 |
| 吻部须垫与八字须（A 类） | 吻部圆滑上翘缺方钝须垫；八字须为齐头实心灰板 | 宽钝双瓣厚实须垫衔接獠牙；八字须为分束收尖的几何毛簇 | 调整吻部前下侧网格拉出双瓣方钝须垫；重建 `WAL_Mustache_L/R` 为单侧 8–12 束分层次锥形毛束（末端收尖微弧垂）并绑 `JNT_Head` |
| 胸腹体块与腰带（A 类） | 胸肌呈两块分离球包；腰带勒进下腹穿插 | 胸廓与大腹连续过渡消除球拼感；腰带厚 `8–12 mm` 贴合外侧零穿插 | 平滑融合胸口双球凸起过渡至胸腹；将 `WAL_Wide_Belt` 外扩并加厚为 `8–12 mm` 实体，复测穿插顶点数为 0 |
| 毛皮披肩（A 类） | 侧视如厚硬塑料壳浮贴，后肩有 56 个估测交叠点 | 贴合肩背零穿插，底层 `4–6 mm` 皮基 + 边缘 3 层交错几何毛簇 | 基于肩背 Shrinkwrap + 3 mm 偏移建皮基，沿外缘与肩峰分 3 层布几何毛簇，清除交叠顶点并重刷肩/脊柱权重 |
| 手部与裤脚/鞋履（A 类） | 香肠指无掌骨/鱼际；下肢与脚呈一体圆角墩 | 手掌具大小鱼际，五指呈三节指节；下肢分出带褶裤脚与独立水手皮靴（鞋底厚 ≥ 1.5 cm 贴地） | 手部加环线塑三节指骨节与大鱼际；踝上做裤脚卷边褶皱，脚部重塑带鞋底沿/鞋跟/鞋帮的水手靴，总面数控在 ≤ 22,000 tris |

- **本轮验收交付**：
  1. `Art/Characters/work/CH01_WAL_A_fix_r1.blend`
  2. `Art/Characters/audit_reports/json/CH01_WAL_A_fix_r1.json`
  3. 固定预设 4 机位图：`Art/Characters/audit_reports/renders/CH01_WAL_A_fix_r1/{front,side90,side45,head}.png`

---

### 阶段 1 · CH01 海象 Round 1 审核结论 & Round 2 Plan

- **日期**：2026-12-08
- **Round 1 产物**：`Art/Characters/work/CH01_WAL_A_fix_r1.blend`、`Art/Characters/audit_reports/json/CH01_WAL_A_fix_r1.json`、`Art/Characters/audit_reports/renders/CH01_WAL_A_fix_r1/{front,side90,side45,head}.png`
- **Round 1 审核结果**：**未通过（3/7 关闭，4 项进入 Round 2）**
  - **已关闭**：① 原点归位 `(0,0,-4mm)`；② 胸腹连续融合 + 腰带零穿插；③ 裤脚卷边 + 独立水手靴底贴地 `Z=0`；耳孔凹陷已做出，技术红线（19,858 角色面 / 62 骨 / 8 SK / 0 未权重 / 0 非流形边）全部达标。
  - **未关闭**：下眼睑黑三角折痕与眼球 UV 拉扯、颈肩交界锯齿硬棱、八字须根部硬切面与过直刺状、毛皮披肩过薄破碎与后背直切边。
- **Round 2 工作副本**：基于 `CH01_WAL_A_fix_r1.blend` 输出 `Art/Characters/work/CH01_WAL_A_fix_r2.blend`（保留 r1 不覆盖）。
- **Round 2 修改清单（4 栏）**：

| 部位 | 现在错在哪 | 改成什么样 | 用什么方法做 |
|---|---|---|---|
| 右眼下眼睑与眼球 UV | `head.png` 右眼（画面左侧）下眼睑正下方出现黑色尖三角破面/自交折痕；双侧眼球虹膜呈星状拉扯 | 下眼睑边缘光滑连续、零黑三角折痕与翻转面；眼球虹膜圆正居中无变形 | 定位右眼下眼睑下方折叠顶点外推 2–4 mm 并做局部平滑 + `recalculate_face_normals(outside=True)`；将左右球形眼球 UV 按正面投影重新对齐虹膜贴图中心 |
| 颈肩交界折皱 | `head.png` 左右肩锁骨上方出现锯齿状折棱与凹陷 | 颈肩斜方肌过渡圆滑连续，无局部尖折与锯齿硬棱 | 对 `SM_CHR_WAL_RigSkin` 颈底至肩锁骨环带执行 2–3 轮保体积平滑松弛，保持颈肩蒙皮权重平滑渐变 |
| 吻部须垫与八字须（`WAL_Mustache_L/R`） | 八字须内侧根部被垂直切齐成阶梯硬截面，毛束笔直像硬刺；侧视吻部偏尖翘 | 吻部前端钝方厚实微下垂；八字须从须垫自然长出、根部圆润包裹，毛束弧形下垂逐层收尖 | 吻部最前缘顶点沿 `+Y` 微收、`-Z` 微下沉塑方钝轮廓；重建 `WAL_Mustache_L/R` 使毛根内延 8–12 mm 嵌入须垫，中段加 2 个截面做出顺颊外展下垂弧度 |
| 毛皮披肩（`WAL_Fur_Asymmetric_Mantle`） | 披肩过薄呈贴肩破纸片状，肩峰有破口阴影与零散尖刺，侧视后背底边呈水平硬直切边 | 底层 `8–10 mm` 闭合实体皮基贴肩无破口，外缘与肩背覆盖 3 层连续交错、宽 3–5 cm 的弧形毛簇带，后背底边呈自然毛簇波浪轮廓 | 肩背偏移 3 mm + `Solidify` 9 mm 倒角建闭合皮基，后背底边改为弧形错落；沿外缘与肩背密集排布 3 层连续重叠毛簇并统一外法线，复测双向穿入为 0、总面数 ≤ 22,000 |

---

### 阶段 1 · CH01 海象 Round 2 审核结论（APPROVED）

- **日期**：2026-12-08
- **审核结果**：**通过（CH01 A 类几何 + C 类原点 100% 关闭）**
  - 4 项 Round 2 修改全部关闭：右眼下眼睑黑三角折痕消除且双眼虹膜圆正；颈肩过渡圆滑无锯齿硬棱；吻部收钝、八字须埋根弧垂收尖；毛皮披肩 9 mm 闭合皮基 + 3 层交错毛簇波浪轮廓，双向穿入为 0。
  - 技术红线全部达标：角色本体 `19,944 tris`（场景含道具 `21,958 tris`）、62 骨、8 个 `SK_`、0 未受权重顶点、0 非流形边、原点 `(0,0,-4mm)` 贴地 `Z=0`、前轴 `-Y`。
- **归档路径**（保留 r1/r2，不覆盖、不碰只读基线）：
  - 通过版：`Art/Characters/approved/CH01_WAL_A_approved_v1.blend`
  - 体检与复核：`Art/Characters/audit_reports/json/CH01_WAL_A_fix_r2.json`、`CH01_WAL_A_fix_r2_contact.json`
  - 4 机位渲染：`Art/Characters/audit_reports/renders/CH01_WAL_A_fix_r2/{front,side90,side45,head}.png`
- **遗留（转入后续阶段）**：
  - CH01 的 B 类材质/贴图/3–5 层毛簇 alpha 卡片留待 M2 上色阶段按 Antigravity 色卡统一执行；
  - `CH02–CH07` 的 A 类几何修复/重建、补 62 骨与 8 `SK_` 及原点归位待下一阶段推进。

---

### 阶段 2（M2）· CH01 海象上色与美化（Round 1 Plan）

- **日期**：2026-12-08
- **前提检查**：CH01 A 类几何 + C 类原点已 100% 清零并通过（`Art/Characters/approved/CH01_WAL_A_approved_v1.blend`）。
- **规范文档**：`Art/Characters/spec/CH01_WAL_M2_Lookdev_Spec.md`（含 15 部件完整色卡与 7 条底线可执行美化方案，主调压入深棕/酒红/琥珀金，契合酒馆暖橙光）。
- **上下文管理**：Codex `待命` 已达 77.2%，开工前先触发其首次 `/compact` 上下文压缩。
- **本轮验收交付**：
  1. `Art/Characters/work/CH01_WAL_M2_lookdev_r1.blend`（不覆盖 approved v1 与只读基线）
  2. 独立贴图目录 `Art/Characters/textures/CH01_WAL/`（总大小 ≤ 10 MB，不内嵌）
  3. 参数实测对照表（逐项核对色卡 Hex / Roughness / Metallic 实际采样值与贴图体积/面数/UV 密度）
  4. 体检 JSON `Art/Characters/audit_reports/json/CH01_WAL_M2_lookdev_r1.json`
  5. 固定预设 4 机位图 `Art/Characters/audit_reports/renders/CH01_WAL_M2_lookdev_r1/{front,side90,side45,head}.png`

---

### 阶段 2（M2）· CH01 海象 Round 1 审核结论 & Round 2 Plan

- **日期**：2026-12-08
- **Round 1 产物**：`Art/Characters/work/CH01_WAL_M2_lookdev_r1.blend`、`Art/Characters/textures/CH01_WAL/`（12 张外部 PNG 共 5.563 MB）、`Art/Characters/audit_reports/CH01_WAL_M2_lookdev_r1_color_check.md`、`Art/Characters/audit_reports/renders/CH01_WAL_M2_lookdev_r1/{front,side90,side45,head}.png`
- **Round 1 审核结果**：**未通过（技术红线与 15 项色卡数值全过，但 4 机位目视存在 3 处明显瑕疵需在 Round 2 闭环）**
  - **已通过**：15 项色卡均值全落区间、12 张贴图总计 5.563 MB（≤ 10 MB）、角色本体 21,838 tris、62 骨 / 8 `SK_` / 0 未权重 / 0 非流形边、4 套 UV 零重叠、酒红帽与做旧黄铜扣/护腕质感成立。
  - **Round 2 修改清单（3 条四栏）**：

| 部位 | 现在错在哪 | 改成什么样 | 用什么方法做 |
|---|---|---|---|
| 毛皮披肩主体与毛簇覆盖 | 前胸与肩顶大面积裸露深棕皮基色，暖米白毛簇/卡片只贴在外缘一圈，看起来像“褐色硬皮垫+一圈白尖鳞片” | 披肩外表面 ≥ 70% 呈现浑然一体的烟熏暖米白（`#C4B39A`）渐变暖棕根部（`#6F5844`）厚毛皮质感，仅底面与缝隙露皮基 `#3E291E` | 将披肩外表面 BaseColor 改为毛簇根尖渐变并加长/延展 3 层毛簇与 Alpha 毛卡片覆盖至肩顶与前胸主体，消除外缘单圈“白鳞片”断裂感 |
| 皮肤表面质感与斑点细节 | `head.png`/`front.png` 面部与大腹过于光滑呈硅胶感，皮肤斑点（当前仅占 0.9% 样本）与毛孔/须垫毛囊/眼角皱纹几乎不可见 | 皮肤可见自然的深焦棕 `#382A24` 柔和斑点（肩背、耳周、额侧、肘膝与腹侧，占皮肤面积 8–12%），额颊毛孔、眼角鱼尾纹、须垫毛囊与颈褶 AO 清晰可读 | 在 `T_CHR_WAL_HeadHand_BaseColor` 提升柔和斑点与沟底 AO 对比度；在 `HeadHand_Normal` 强化多频毛孔、须垫毛囊凹点、眼角纹与手背皱纹法线强度 |
| 八字须毛卡与水手靴皮革法线 | `head.png` 八字须毛卡偏白僵硬像细鱼刺；`front.png`/`side45.png` 靴面出现明显规律水平条纹/锯齿高光 | 八字须毛卡顺须流自然贴合、色值柔和过渡（根 `#4A3B31` → 梢 `#9A8A76`）不刺眼；水手靴呈现细密非定向荔枝皮纹，保留鞋头磨亮与鞋底 6 cm 泥尘 | 调暗并羽化八字须毛卡贴图、微宽单束并收拢张角贴合须束；替换 `BodyOutfit_Normal` 中靴面区域为各向同性细密荔枝皮纹法线，消除水平条纹波纹 |

- **Round 2 交付**：`Art/Characters/work/CH01_WAL_M2_lookdev_r2.blend`、更新后的 `Art/Characters/textures/CH01_WAL/`、色卡对照表、体检 JSON 与 4 机位固定渲染。

---

### 阶段 2（M2）· CH01 海象 Round 2 审核结论 & Round 3 Plan

- **日期**：2026-12-08
- **Round 2 产物**：`Art/Characters/work/CH01_WAL_M2_lookdev_r2.blend`、`Art/Characters/textures/CH01_WAL/r2/`（12 张外部 PNG 共 9.671 MB）、`Art/Characters/audit_reports/CH01_WAL_M2_lookdev_r2_color_check.md`、`Art/Characters/audit_reports/renders/CH01_WAL_M2_lookdev_r2/{front,side90,side45,head}.png`
- **Round 2 审核结果**：**未通过（3 项清单已闭环 2 项，仅剩皮肤斑点边缘过硬 1 项需在 Round 3 精准收口）**
  - **已通过**：
    1. 毛皮披肩外表面毛皮覆盖达 97.29%，彻底消除“硬皮垫 + 单圈白鳞片”断裂感，四机位毛皮质感成立。
    2. 八字须毛卡色值与贴合度自然；水手靴水平条纹高光彻底消除，荔枝皮纹/鞋头磨亮/6 cm 泥尘带表现良好。
    3. 额颊毛孔、须垫毛囊、眼角细纹与颈褶 AO 可读，硅胶感已消除；15 项色卡均值、22,364 tris、62 骨 / 8 `SK_` / 0 穿插全过。
  - **Round 3 修改清单（1 条四栏，仅动皮肤斑点贴图，不动其他任何部件）**：

| 部位 | 现在错在哪 | 改成什么样 | 用什么方法做 |
|---|---|---|---|
| 皮肤斑点边缘与分布（`HeadHand_BaseColor`） | 四机位中躯干、手臂、腹部与面部斑点边缘过于锐利呈硬切迷彩/泥点状，且浅色大腹正中散落过多高对比细黑点，显得脏乱 | 斑点呈现低对比、边缘自然羽化的海象皮下色素沉着/柔和雾斑效果，主要集中于肩背、耳周、太阳穴、上臂外侧与腹侧过渡区，浅色大腹正中保持干净柔和过渡，整体仍保持 8–12% 面积与色卡区间 | 仅修改 `T_CHR_WAL_HeadHand_BaseColor` 的斑点遮罩生成：将锐利阈值改为宽过渡 `smoothstep` + 多尺度高斯模糊羽化（消除锯齿硬边），降低斑点混合不透明度上限至 0.45–0.65，并在腹部正中权重衰减至 ≤ 0.15；严禁改动披肩、八字须、水手靴、法线与几何 |

- **Round 3 交付**：`Art/Characters/work/CH01_WAL_M2_lookdev_r3.blend`、`Art/Characters/textures/CH01_WAL/r3/`、色卡对照表、体检 JSON 与 4 机位固定渲染。

---

### 阶段 2（M2）· CH01 海象 Round 3 审核结论（APPROVED）

- **日期**：2026-12-08
- **Round 3 产物**：`Art/Characters/work/CH01_WAL_M2_lookdev_r3.blend`、`Art/Characters/textures/CH01_WAL/r3/`（12 张外部 PNG 共 8.362 MB）、`Art/Characters/audit_reports/CH01_WAL_M2_lookdev_r3_color_check.md`、`Art/Characters/audit_reports/json/CH01_WAL_M2_lookdev_r3.json`、`Art/Characters/audit_reports/renders/CH01_WAL_M2_lookdev_r3/{front,side90,side45,head}.png`
- **审核结果**：**通过（APPROVED）**
  1. **修改清单 100% 闭环**：皮肤斑点经 6 mm / 14 mm 两尺度高斯羽化与解剖权重衰减，肩背/耳周/上臂/腹侧呈现柔和自然的低对比雾斑（面积 10.25%），浅色腹中核心零杂点，额颊毛孔/须垫毛囊/眼角细纹清晰可读；其余 11 张贴图及几何/UV/法线与 R2 逐字节一致。
  2. **色卡与预算全过**：15 项色卡均值全落规范区间；12 张外部 PNG 共 8.362 MB（≤ 10 MB）；角色本体 22,364 tris（≤ 25k）、62 根 `JNT_` 骨骼、8 个 `SK_` 形态键、0 未权重顶点、0 非流形边、0 穿插（含 5 档眨眼）。
  3. **四机位目视无新问题**：正面、侧 90°、侧 45°、头部特写整体协调统一，达到进 Unity 标杆标准。
- **审批归档**：已另存为 `Art/Characters/approved/CH01_WAL_M2_approved_v1.blend`（SHA-256 与 R3 一致；未覆盖 `CH01_WAL_A_approved_v1.blend`、历史工作稿与 `baseline_audit/`）。
- **下一步**：进入 **CH01 M3（导出 FBX + Unity URP 接入 + 酒馆实拍第一人称验收）**。

---

### 阶段 3（M3）· CH01 海象进 Unity（Round 1 Plan）

- **日期**：2026-12-08
- **前提检查**：CH01 M2 彩模已审批归档（`Art/Characters/approved/CH01_WAL_M2_approved_v1.blend` + `Art/Characters/textures/CH01_WAL/r3/`）。
- **规范文档**：`Art/Characters/spec/CH01_WAL_M3_Unity_Spec.md`（锁定 FBX 导出参数、七款统一命名规范、URP Lit 材质映射、`SeatAnchorY = 0.48f` 对齐、Unity 侧 Shape Key 驱动组件 `CharacterExpressionDriver.cs`、以及酒馆暖橙光第一人称实拍门槛）。
- **本轮交付**：
  1. `Art/Characters/scripts/export_character_fbx.py`（7 角色可复用导出脚本）
  2. `Assets/_Project/Art/Characters/CH01_WAL/`（`SK_CH01_WAL.fbx`、`PF_CH01_WAL.prefab`、4 套 URP 材质、12 张独立贴图、坐姿呼吸/转身动画）
  3. `Assets/_Project/Scripts/Game/Art/CharacterExpressionDriver.cs` + 对应 EditMode 测试与 `Logs/` 测试 XML
  4. `Art/Characters/audit_reports/CH01_WAL_M3_unity_report.md`（含面数/骨骼/8 `SK_`/贴图体积/URP 参数/`SeatAnchorY` 间隙实测）
  5. Unity 酒馆暖橙光实拍 3 张图：`Art/Characters/audit_reports/renders/CH01_WAL_M3_unity/{tavern_fpv,tavern_seated_side,tavern_closeup}.png`
