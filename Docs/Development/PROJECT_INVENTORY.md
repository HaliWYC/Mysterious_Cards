# 接手盘点与配置说明

2026 年 12 月 13 日，工程 `Mysterious_Cards`。以下“接手时”指 `main` 的 `da668aa`（V0.0.1 Build 2）。盘点开始时工作树干净，分支与 `origin/main` 一致。先只读核对工程，再开发 M1 和 M2。开发后的操作步骤、实际测试结果和未决项见[开发报告](DEVELOPMENT_REPORT.md)。

本页的旧路径用于追溯接手时的工程。当前管理器在 `Scripts/Manager`，场景与手动调试入口见[场景管理与人工调试](SCENE_MANAGEMENT.md)。

## 接手时的范围与入口

工程根目录的 `README.md` 说明了题材和多人方向。未发现适用的 `AGENTS.md` 或根目录同名开发手册。本次完整阅读的是用户附上的 `~/Desktop/MYSTERY_CARDS_DEVELOPMENT_MANUAL.md` 第 1.0 版，含附录 A 至 C。交付范围以本次请求为准，采用手册 D-01 至 D-06。

- 编辑器为 Unity `6000.6.0f1`（`f7f8ed4d1e24`），验证环境为 macOS、Apple Silicon。原工程只有 `Assets/Scenes/SampleScene.unity`，既是构建列表唯一启用项，也是最后一次记录的活动场景。该场景只有 Main Camera、Directional Light 和 Global Volume。没有棋盘、业务脚本、卡牌实例、交互组件或场景生成菜单。
- `Packages/manifest.json` 列出 45 项依赖，`packages-lock.json` 解析出 61 项，其中 50 项内置、11 项来自包注册表。无本地路径包、嵌入包或自写包。Unity 包含 URP 17.6.0、Input System 1.20.1、Localization 1.5.13、Addressables 2.11.2、uGUI 2.6.0 和 Test Framework 1.8.0。工程能引用 TextMeshPro，原场景没有文字组件，也未发现自备字体。
- `GraphicsSettings.asset` 的全局渲染管线字段为空，桌面实际使用 `QualitySettings.asset` 的 PC 档，索引 1。PC 和 Mobile 分别连到自己的渲染管线与渲染器，均引用 `SampleSceneProfile`。URP 全局设置引用 `DefaultVolumeProfile`。
- `ProjectSettings.asset` 的 `activeInputHandler = 1`，使用新输入系统。`InputSystem_Actions.inputactions` 有 Player 与 UI 两组动作，后者包括 Point、Click、Cancel。没有生成 C# 包装类，也没有把输入转换为棋盘坐标的自写代码。
- `EditorSettings.asset` 使用文本序列化，`m_EnterPlayModeOptionsEnabled = 1`、`m_EnterPlayModeOptions = 3`，跳过域和场景重载。对局数据和显示对象需要各自清理，不能依赖静态事件随域重载自动清空。
- 检查了根目录、全部受版本控制的路径及磁盘上的自写文件。原有 14 个 C# 脚本均在 `Assets/Scripts`，没有用户的 `.asmdef`、`.asmref`、Editor 工具或测试。原脚本由 `Assembly-CSharp` 编译。没有发现联网、存档、战斗随机、对局级加载服务或现成对象池。
- `Assets` 原有 47 个 `.asset`、1 个场景、1 个输入动作文件和 89 个 `.meta`。25 个配置资产属于 Addressables，15 个属于本地化，另外 7 个在 Settings 下。没有业务卡牌、能力、效果或序列实例，也没有 Prefab、独立材质、插画、音频和动画资源。
- 生成缓存 `Library`、`Temp`、`obj`、日志、IDE 工程与 Git 内部数据仅用于确认场景、构建环境或版本。包源码按使用边界核对，例如本地化序列化结构。没有把这些文件统计为自写业务代码。

## 逐文件阅读记录

以下路径相对 `Assets/Scripts/`。每行都已全文阅读，成员与接入状态均按修改前记录。命名空间列用 `Cards`、`Ability`、`Effects` 分别简写 `Mysterious_Cards.Cards`、`Mysterious_Cards.Ability`、`Mysterious_Cards.Effects`。

| 路径 | 命名空间与类型 | 主要成员、职责与依赖 | 原接入状态 |
|---|---|---|---|
| `Cards/Data/CardData_SO.cs` | Cards，抽象 `CardData_SO : ScriptableObject`、`ResourceCost`、`CardAffiliation`、抽象 `CardDefinition` | `cardId`、`CardType`、`cardRarity`、`LocalizedString`、`Sprite`、费用、构筑归属和 `List<Ability_SO>`。`RangeAbilities` 暴露通用列表。纯定义校验 ID 和能力集合并防御性复制。 | `UnitCardData_SO` 和能力、事件签名引用。无资产、费用读取入口和构建调用。 |
| `Cards/Data/UnitCardData_SO.cs` | Cards，`UnitCardData_SO : CardData_SO`、`UnitStatModifiers`、`UnitTurnState`、`UnitDefinition : CardDefinition` | `BaseMaxHealth`、`BaseAttack`、`BaseArmor`、移动范围、行动次数、`AbilityRange`、`HasCreatureType`。定义构造检查数值。 | 可创建编辑资产，`UnitState` 引用。无已配置单位、行动类型或回合刷新实现。 |
| `Cards/Logic/UnitState.cs` | Cards，普通 `UnitState` | `Definition` 直接持有 `UnitCardData_SO`。以 `modifiers` 计算生命上限、攻击、移动范围及次数。 | 定义和回合未初始化，暂无创建者、扣血、死亡及通知。 |
| `Ability/Ability_SO.cs` | Ability，抽象 `Ability_SO : ScriptableObject`、抽象 `AbilityDefinition` | `abilityId`、关键词、描述、`allowedTargetType` 和模板级 `effects`。`OnEnable` / `OnDisable` 订阅和解除 `EventHandler`。定义有字符串 ID 与效果副本。 | 无模板资产及发布入口。订阅只收到共享卡牌数据，不能识别对局和实例。 |
| `Ability/Unseal/UnsealAbility_SO.cs` | Ability，`UnsealAbility_SO : Ability_SO` | `OnAfterCardUsedEvent` 遍历 `Effects`，调用留在注释中。`OnAfterCardDestroyedEvent` 为空。 | 菜单可创建，未执行效果。 |
| `Effects/EffectData_SO.cs` | Effects，抽象 `EffectData_SO : ScriptableObject`、抽象 `EffectDefinition` | `Create` 接受来源与目标的 `PlayerCombatData`、`CardData_SO`，另有 `Execute`、`Stop`。 | 抽象接口，纯定义无成员。 |
| `Effects/OnceDamage/OnceDamageEffectData_SO.cs` | Effects，`OnceDamageEffectData_SO : EffectData_SO`、`OnceDamageEffectDefinition : EffectDefinition` | 三个重写方法为空，定义的 `Amount` 校验非负。 | 未接伤害入口，无资产。 |
| `Combat/CombatManager.cs` | 全局，`CombatManager : MonoBehaviour` | 模板 `Start`、`Update`。 | 方法为空，场景未挂载。 |
| `Player/Data/PlayerCombatData.cs` | 全局，`PlayerCombatData : MonoBehaviour` | 空 `Start`、`Update`，供旧效果签名引用。 | 无资源、玩家实例和回合逻辑。 |
| `Player/Data/PlayerData.cs` | 全局，`PlayerData : MonoBehaviour` | 空 `Start`、`Update`。 | 无调用或挂载。 |
| `Sequence/Data/SequenceData_SO.cs` | 全局，`SequenceData_SO : ScriptableObject` | `Pathway`、`Rank`、`SequenceName`，依赖途径枚举及 `LocalizedString`。 | 可创建，未有资产和成长流程。 |
| `Utilities/DefinitionBuilder.cs` | 全局，`DefinitionBuilder : MonoBehaviour` | 模板 `Start`、`Update`。 | 未挂载，未转换任何定义。 |
| `Utilities/Enums.cs` | 全局，枚举 | 卡牌类型、物品、生物、稀有度、归属、`AbilityTargetType.Self`、22 条途径与 `SequenceRank`。 | 数据类已使用。中立与途径分开，序列 0 有效。无构筑或晋升引擎。 |
| `Utilities/EventHandler.cs` | 全局，静态 `EventHandler` | `AfterCardUsedEvent`、`AfterCardDestroyedEvent` 及对应 `Call...` 方法，参数为 `CardData_SO`。 | 唯一订阅来自模板，未找到发布方，无对局隔离或触发顺序。 |

## 现有代码约定

1. 文件夹先按领域，再按 `Data`、`Logic` 或具体能力和效果拆分。例如 `Cards/Data` 与 `Ability/Unseal`。文件与主类同名，编辑数据以 `_SO` 结尾。已有一个文件放多个紧密相关类型的习惯。菜单用 `Mysterious_Cards/...`。
2. 类型、方法、公开属性及枚举用 PascalCase，例如 `UnitDefinition`、`HasCreatureType`、`BaseMovesPerTurn`。Inspector 常用 `[SerializeField] private` 加无前缀的小驼峰字段，配合 `[Header]`、`[Min]`，只读访问器多用表达式体。纯类多用构造传参和只读属性，局内状态用私有写入。
3. 局部推断有 `var copy` 和 `foreach (var effect ...)`，成员声明用显式类型，集合初始化可用 `new()`。参数通常为 `cardId`、`baseAttack`，旧效果抽象签名另有 `p_from`、`c_target`。静态事件以 Event 结尾，发布方法以 Call 开头。原脚本缺少业务常量和自写接口样本，不能据此推断特殊前缀。
4. 大括号另起一行，常见四空格，旧事件文件略有差异。注释以中文解释数据语义，生成的组件留有英文模板注释。枚举和事件用 `#region` 分组。既有字段、属性、构造与行为通常依次排列。
5. 简单有效性用 `IsValid` 或布尔查询，非法构造参数抛出 `ArgumentException`、`ArgumentNullException` 和 `ArgumentOutOfRangeException`，包含中文原因或 `nameof`。纯定义已使用复制后 `AsReadOnly()`。原有脚本没有形成协程、异步、测试命名、日志或对象池的专用约定。

## 资产和引用核验

原始 `.meta` 中读出 89 个不同的 GUID。按文本中资产 GUID、分组 GUID、表引用和默认设置引用扫描并排除 `.meta` 对自身的声明，共找到 83 次指向这些本地 GUID 的引用。原有场景和资产没有指向 14 个业务脚本的序列化引用。这个数字不含包和 Unity 内置对象，无法代替编辑器导入验证。

| 引用源 | 目标 | GUID |
|---|---|---|
| 构建场景 | `Assets/Scenes/SampleScene.unity` | `99c9720ab356a0642a771bea13969a05` |
| 构建配置 | `Assets/AddressableAssetsData/DefaultObject.asset` | `f006d435d221e44b382a21636aec0f3c` |
| 构建配置 | `Assets/Settings/InputSystem_Actions.inputactions` | `052faaac586de48259a63d0c4782560b` |
| 构建配置 | `Assets/Locallization/Localization Settings.asset` | `c9b1f080d46f24a35abc73beeca35d9b` |
| Global Volume、两份管线配置 | `Assets/Settings/SampleSceneProfile.asset` | `10fc4df2da32a41aaa32d77bc913491c` |
| 中英文关键词表 | `AbilityName Shared Data.asset` | `a5079a9b8ab91405ca0df7b0342cc402` |
| 中英文效果表 | `EffectName Shared Data.asset` | `a910979a4823f41f08caee5a70d65457` |
| 中英文词条表 | `GameTerms Shared Data.asset` | `3d10e115ca3e84d84909ed35765d637e` |

保留 `Locallization` 目录拼写。Addressables 的本地化组连到两个 Locale、三份共享数据和两种语言的各三张字符串表。项目语言为 `zh-Hans`，另有 `en`，启动顺序为命令行、系统语言和指定语言。原 `AbilityName` 已有 `cardAbility.Unseal`、`cardAbility.Echoes`、`cardAbility.Activate`，分别为启封、遗响、驱动。原有 `effect.Posion`、`effect.bleed`、`ratity.Grade3`、`ratity.Grade2` 保留原键和原 ID。中毒、流血只有翻译，未据此增加持续伤害规则。

## 手册职责与开发后的接入点

| 手册章节 | 原有基础 | 本轮对应入口 |
|---|---|---|
| 6、8、9，配置与定义 | 通用卡、单位、费用、归属和部分纯定义 | `CardData_SO.CardAbilities` → `DefinitionBuilder.Build` → 按 `CardId` 索引的只读 `CardDefinition` / `UnitDefinition`。图像、名称与描述留在编辑数据中。 |
| 4、5，位置与行动 | 只有基础属性及部分计算 | `BattleRules` 管理实例与操作方，`CardState` 记录身份和本地条目次数，`UnitState` 管理数值及状态，`UnitTurnState` 管理本回合次数和锁，`BoardState` 统一占用、路径和射线。 |
| 7、12，资源与提交 | 两个玩家组件为空 | `PlayerState` 在单局中持有资源。`BattleAction` 表示意图，`BattleRules.Preview`、`Execute`、`BeginTurn` 承担预览、提交和真实回合刷新。 |
| 10 至 12，能力与事件 | 模板携带效果并监听静态事件，伤害类没有执行体 | 模板给出 `AbilityTrigger`。本地 `AbilityDefinition` 保留有序目标和效果。规则按实例收集触发，`ActionResult` 携带原因和 `BattleEvent` 事实，界面据此刷新。 |
| 13 至 15，视图与交互 | 有输入动作和本地化表，无棋盘和卡牌视图 | `CombatManager` 协调场景，`BoardView` 管理格子、命中和显示池，`UnitView` 绑定已有实例。只读规则定义不引用视图、字体或本地化对象。 |
| 16、17，验证 | 安装 Test Framework，未发现自写测试 | `Tests/run.sh` 独立编译规则和 `Tests/CombatTests.cs`、`Tests/ApproachTests.cs`。场景测试、验证范围和限制另见开发报告。 |

## 配置示例与迁移边界

`Assets/GameData/` 下有四张测试卡、三份共享模板和七份共享效果。下表只描述测试数据。开局布置与正式打出使用不同入口，只有实际打出才发动启封。

| 编辑资产与卡牌 ID | 打出金镑 | 基础生命、护甲、近战攻击 | 入口与配置 |
|---|---:|---|---|
| `TestGuard.asset` / `guard` | 2 | 10、3、4 | 近战。启封给自身 2 甲，遗响给首个存活友军 2 甲。 |
| `TestScout.asset` / `scout` | 1 | 6、0、3 | 近战。遗响给首个存活友军 2 甲。 |
| `TestAdept.asset` / `adept` | 2 | 10、0、2 | 远程。启封给自身 1 甲，另有五条驱动。 |
| `TestWard.asset` / `ward` | 1 | 无单位属性 | 事件。启封给首个存活友军 3 甲。 |

三个单位均为中立、人类、常规，每回合一次移动、每次最多两格、两次攻击，基础能力范围为 3。驱动每次另付 1 灵性。`shot` 对一个敌人先伤害 3 再添加标记，`mark` 只添加标记，`heal` 治疗友军 5，`cleanse` 清除测试状态，`link` 对敌人伤害 3 并治疗友军 5。测试状态 `mark` 为攻击减 1，持续目标方两个回合。首个友军指存活友军中实例 ID 最小者。

**增加测试内容时**，可从以下位置调整。

1. 在 `Assets/GameData/Cards/` 复制一张测试卡，或用 `Create > Mysterious_Cards > Cards` 创建单位或事件。填写唯一 `cardId`、费用、归属和稀有度。单位还需设置 `actionType`、基础属性与标签。未配置归属不能通过资产转换。当前样例的 `cardId` 也作为同卡身份，尚无构筑计数。
2. 在 `GameTerms` 中配置中英文卡名与说明，沿用 `test.<id>` 和 `test.<id>.desc` 的命名。将卡牌 `cardName` 与 `description` 引用指向这些条目。给新模板分配正整数 ID 和本地化关键词。模板类型决定触发语义，名称翻译不影响结算。
3. 在 `cardAbilities` 中配置唯一的本地 `entryId`、共享 `template`、主动费用、`targets` 和有序 `effects`。目标索引从 0 开始。两个效果引用同一槽只需选一次。比如 `link` 的槽 0 选敌人、槽 1 选友军，`shot` 两个效果均使用槽 0。自动触发仅支持自动解析目标。
4. 编辑 `Effects/TestDamage3.asset` 会同时改变 `shot` 和 `link`。只调整一条时，复制效果资产并仅替换该条引用。两个条目共用同一标记定义时，应引用同一状态资产。需要不同的状态时另给唯一 `statusId`。
5. 将卡加入 `Assets/GameData/Combat/CombatSetup.asset` 的 cards 列表，再由 `DefinitionBuilder.Build` 校验和转换。定义构建与编辑器加载相互独立。检验新卡时还需确认场景可选入口、目标提示与两种语言显示。当前 UI 有四个测试卡按钮，扩容还需在 UI 场景补齐控件与绑定。

**原有字段的兼容性**。保留原脚本及其 GUID，单独提取了已有的纯定义和回合状态。原 `CardData_SO.cardAbilities` 的元素由 `Ability_SO` 改为 `CardAbilityEntry`，只读入口由 `RangeAbilities` 改为 `CardAbilities`。原模板级 `allowedTargetType`、`effects` 改由本地条目的目标槽和效果绑定表达。旧的模板级静态订阅退出战斗链，空的效果 `Create/Execute/Stop` 改为 `Build(targetIndex)`，空的 `DefinitionBuilder` 组件改为运行时静态转换入口。`AbilityDefinition` 使用模板原有整数 ID，另保留本地条目字符串 ID。`UnitState.Definition` 指向只读 `UnitDefinition`。保留原 `AbilityTargetType.Self = 0` 和全部旧枚举编号。

本次在库资产无旧业务实例可搬迁。若以后导入未纳入盘点的旧资产，应先在隔离副本按 `da668aa` 读出原模板及效果引用，逐卡生成本地条目并指定目标槽，再对比每条引用。列表元素类型改变无法依赖字段改名自动恢复。回查原文件可用 `git show da668aa:Assets/Scripts/Cards/Data/CardData_SO.cs`，无需重置当前工作树。

## 基线与验证边界

接手时从 Unity 的 `Assembly-CSharp.rsp` 复用引用和编译选项，把输出定向至临时目录，以编辑器内置 .NET SDK 8.0.318 的 Roslyn 编译原有脚本，退出码 0。原工程有 `Temp/UnityLockfile`，未关闭用户的编辑器。在隔离副本另用同一版本的 Unity 执行 `-batchmode -projectPath <副本> -logFile <基线日志> -quit`，返回 0，未见 C# 编译错误。基线日志包含授权刷新、网络和退出阶段的诊断。没有旧业务测试可执行。

新定义与编辑数据模块已单独通过同一 Unity 引用集的编译。临时 .NET 纯定义探针通过 17 项检查，覆盖集合副本、非法费用、重复本地条目、缺失槽、无效类别和状态等。14 个新配置资产中的 47 次 GUID 引用静态解析均唯一。临时探针不随项目交付，复跑入口和实际场景验证见[开发报告](DEVELOPMENT_REPORT.md)。
