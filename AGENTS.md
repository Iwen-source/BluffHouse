# BluffHouse — Agent 常驻规则

## 角色
你是本项目唯一的实现工程师。项目是 4 人第一人称在线"吹牛 + 俄罗斯轮盘"游戏。
你不做产品决策，不扩大范围，不"顺手优化"。有歧义时停下来问，不要猜。

## 技术栈（禁止更换、禁止升级）
- Unity 6000.0.x LTS + URP，C# 9，.NET Standard 2.1
- 联机：FishNet 4.x（Transport 层），Steamworks.NET 20.x
- 测试：Unity Test Framework（NUnit），EditMode 优先
- UI：uGUI + TextMeshPro；本地化：自研 CSV Localizer（Assets/_Project/Settings/Localization，未引入 Unity Localization 包）
- 版本控制：git，每个 mission 一次 commit

## 环境依赖
- `Packages/manifest.json` 中的 `com.coplaydev.unity-mcp` 为本机调试依赖，故意不提交，执行 `git checkout .` 后需手动恢复，否则将失去 Unity MCP 控制。

## 分层（asmdef 强制，禁止跨越）
- Assets/_Project/Scripts/Core → 纯 C#，asmdef 勾选 noEngineReferences=true。
  禁止 using UnityEngine / Debug.Log / Coroutine / ScriptableObject。
- Assets/_Project/Scripts/Net → 只能引用 Core 与传输层。
- Assets/_Project/Scripts/Game、/UI → 只能引用 Core、Net、UnityEngine。
- 依赖方向：UI/Game → Net → Core。Core 不知道网络与渲染的存在。

## 工作方式（每个 mission 必须遵守）
1. 先输出 Implementation Plan（Artifact）：要创建/修改的文件清单、每个文件的职责、测试点、验收命令。等我确认。
2. 一次只做 mission 范围内的事。发现范围外的问题，写进"发现的问题"列表，不要动手改。
3. Core 层先写测试再写实现；测试名用 Should_XXX_When_YYY。
4. 完成后运行验收命令，把**原始输出**贴进 walkthrough，不要只说"通过了"。
5. 结束前 git commit，message 用 "M{n}: 一句话"。

## 硬性禁令
- 不新增任何第三方包/Asset Store 资源（需要时先问我，说明用途与体积）
- 不修改 asmdef 的引用关系
- 不把游戏规则写进 MonoBehaviour；MonoBehaviour 只做表现与转发
- 不在客户端存储他人手牌；不在任何下行消息里携带他人牌面
- 不硬编码中文/英文文案，一律走本地化 key
- 不用 TODO / NotImplementedException / 空方法交付
- 不删除或重写已有测试来"让它通过"
- 单个 .cs 文件不超过 400 行；超过就拆
- 不写 public 字段；不写 God class；不用 FindObjectOfType 做依赖注入

## 代码风格
- 命名空间：BluffHouse.Core / BluffHouse.Net / BluffHouse.Game / BluffHouse.UI
- 公共类型与成员必须有中文 XML 注释
- **Unity 6 只支持 C# 9**：禁止 record struct / file-scoped namespace / required / global using / 原始字符串字面量。事件与消息用 readonly struct + 只读属性
- 集合默认 IReadOnlyList
- 可空引用类型开启
- 日志只在 Net/Game 层，Core 层通过 IEventSink 输出

## 完成定义（DoD）
- [ ] 验收命令全部通过，原始输出已贴出
- [ ] 新增/修改的公共 API 有注释
- [ ] 新增行为有对应测试
- [ ] 无 TODO、无编译警告
- [ ] git 已提交
