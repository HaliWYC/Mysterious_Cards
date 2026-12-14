# 核心框架与交互测试报告

2026 年 12 月 13 日 · Unity 6000.6.0f1 · 基线 `da668aa`

## 打开与操作

从 [Boot.unity](../../Assets/Scenes/Boot.unity) 进入 Play，或在 **Mysterious Cards → Scenes → Open Debug Workspace** 打开四场景联调组合。运行时会留下 Persistent、UI 和一张战斗地图。菜单 **Mysterious Cards → Check Combat Test** 独立检查五个已保存场景、引用和样例数值。不会保存当前场景。

场景职责、Inspector 定位表、开局配置、太虚道藏录实测记录和新增地图步骤见[场景管理与人工调试](SCENE_MANAGEMENT.md)。

- 上下两端对应对手和当前玩家。左侧角落显示英雄生命、护甲、金镑和灵性。右侧角落显示手牌数和牌库余量。右上角三线按钮打开[战斗菜单](Screenshots/BattleMenu.png)，提供日志、重置、语言、重绑视图、跳过反馈、切换地图和重载界面。换图与重载均保留本局和已选目标，清除仍按住的拖拽。
- 零基行列固定以 P2 视角左上为 (0,0)。换到 P1 时该格映射到右下。P1 用珊瑚色，P2 用青绿色。P2 先手，默认战区留空，悬停单位查看详情，左侧默认展示战斗日志。双方英雄在场外开局，点各自场外行的皇冠或任一宝石即可选中。金边是选中或已选目标，白边是悬停，红杠标出射线阻挡者。休眠、剩余行动和标记层数可在悬停详情中查看。
- **移动**　左键点己方单位，再点[高亮空格](Screenshots/ClickMove.png)移动，或直接拖到该格松手。点其他己方单位可以切换选择。右键取消当前选中和规划。
- **近战**　左键选中己方单位再点[可攻击的敌人](Screenshots/ClickAttack.png)，或直接拖到敌人身上松开。若需要走近，先按金线走到落脚格再攻击。场内目标互伤，场外英雄不反击。无效目标不消耗行动。
- **主动技能**　未选中时右键点有主动能力的己方单位，用左键选能力和目标。最后一选立即结算，无手选目标的技能直接发动。已经选中单位时，第一次右键只取消。选能力或选目标期间按右键或 Esc 放弃本次指令，已经选了第一个目标也不扣费。
- **英雄**　拖左下角头像到己方后排空格进场，拖后排英雄到己方场外行退场，再次进场只能拖回原格。
- **出牌**　从下方拖手牌，按下后移动 8 个逻辑像素开始预览。合法位置松手就部署或施放，选多个目标时在最后一选结算。单击手牌不会出牌。右侧圆形 **结束回合** 交给另一方并走真实刷新入口。**重置** 创建全新测试局。**重绑视图**、**跳过反馈** 和语言切换只影响显示。
- 推荐横向窗口。地图等比铺满，牌面按实际相机投影，角落信息和手牌随窗口缩放。测试文字依赖设备提供的中文字体。菜单内显示最近四条结算记录。

## 战斗日志与角色操作

- **日志**　[左侧图标列](Screenshots/JournalIcons.png)显示最近六次行动，最新在上，阵营色表示行动方。叠牌、交叉线和星芒分别表示出牌、普攻和主动能力。悬停可看回合、行动方、[打出的牌与依次选中的目标](Screenshots/JournalTargets.png)、[普攻双方](Screenshots/JournalAttack.png)或[施法者、能力与目标](Screenshots/JournalAbility.png)，移开就收起。滚轮可[回看旧记录](Screenshots/JournalHistory.png)。[BattleJournal](../../Assets/Scripts/Combat/View/BattleJournal.cs) 对每次成功指令最多记录一次。纯移动、进退场、反击、启封、遗响、取消和失败均不单列。菜单保留结算明细。换图和重载保留记录，重开清空。
- **键盘**　左键选中后按 WASD 逐步规划。W 始终朝屏幕上方，对照 [P2](Screenshots/KeyboardPath.png) 与 [P1](Screenshots/KeyboardPathP1.png)。按住一个方向，在 75 毫秒内按下垂直方向算一次斜走。先松 W 再按 D 会预览两步折线，按 A 撤回最后一步。长按不会连续走格。友军、敌军均挡路，允许斜穿角。越界、占位或超出步幅会提示原因并保留此前的合法路径。空格一次提交整条原路线，空路线不消耗行动。右键清空选择和路线，重新左键点格改用鼠标预览。失焦、打开菜单或重载界面也会清除未提交路线。
- **选择能力**　[CombatOrders](../../Assets/Scripts/UI/Combat/CombatOrders.cs) 处理左键选中、WASD 规划、右键选技、头像拖动和选择层输入。[AbilityCarousel](../../Assets/Scripts/Combat/View/AbilityCarousel.cs) 只统计角色拥有的主动能力。两项[绕中线排开](Screenshots/AbilityPair.png)，三项[全部展示](Screenshots/AbilityTrio.png)。秘术师有五项，每次[显示三张](Screenshots/AbilityChoice.png)，使用滚轮、方向键、左右箭头或横拖[循环轮转](Screenshots/AbilityRotated.png)。轮转中经过指针的卡不会被误选。配图复用现有法术图集和角色立绘，图案与印章只用于识别能力。
- **可用性**　[条件不满足](Screenshots/AbilityBlocked.png)的能力仍显示费用、目标、效果和原因。即使[两项里只有一项可用](Screenshots/AbilityOneReady.png)，也需玩家选择。天生只有一个主动能力时，免选目标就发动，需手选则直接开始指向，不可用时显示原因。被动效果沿用原触发时机。选择层使用只读预览，翻看和取消不花费资源、不占手牌、不记行动。
- **验证方式**　[本轮输入验收摘录](Verification/Controls.txt)覆盖三种窗口尺寸。[键盘测试](../../Assets/Tests/CombatControlsChecks.cs)对两个视角逐帧输入按键，并检查预览、撤回、取消和提交。使用 Input System 虚拟鼠标和键盘操作实际 Player，在临时角色副本上测试一至三技能和特殊近战。普通对局的单位、牌组、规则、场景和已有资产引用保持原样。保留场景内旧按钮的序列化引用，运行时隐藏旧操作并撤掉事件绑定。手牌详细预览和 Shift 放大仍可临时使用左侧。

首次启动测试发现中英文表中已有 `test.clickMove`，重名导致界面初始化失败。已复用原词条，并为[场景检查](../../Assets/Tests/Editor/CombatSceneChecks.cs)增加重复键检查。最终签名版三个尺寸各通过 1,168 条断言，未复现过期临时分配或无效字体引用。日志仍有退出时的线程提示和未使用的 URP 景深、Panini 投影着色器裁剪提示。测试在隔离工程执行，未操作正在编辑的窗口。

## 45° 全屏战场

### 角色悬停详情

[秘术师](Screenshots/Tooltip.png) · [受伤与标记](Screenshots/TooltipStatus.png) · [新入场的守卫](Screenshots/TooltipSleeping.png) · [场内英雄](Screenshots/TooltipHero.png) · [英文界面](Screenshots/TooltipEn.png)

- **悬停**　鼠标停在战区同一单位或已进场英雄的牌面 **0.45 秒** 后显示详情。牌内小幅移动继续计时，移到另一张牌重新等待。卡牌以外的格边、空格、场外行和手牌不触发这张提示。手牌保留原有预览。按住 Shift 时改用原大图。
- **内容**　显示角色名、编号、所属玩家、类别、当前生命及上限、攻击、护甲、行动剩余与上限、步幅和射程。主动技显示目标顺序、费用和效果，自动触发的技能显示触发名、目标与效果。标记显示修正值、来源编号与剩余回合，相同来源和时长的同类效果合并计数。休眠与行动耗尽分开显示。
- **交互**　[CombatUI](../../Assets/Scripts/UI/Combat/CombatUI.cs) 按单位实例计时。按下鼠标即收起，拖牌、拖动单位和拖拽瞄准期间保持关闭。菜单、切图、重载和行动更新时清理旧内容。[BoardGeometry](../../Assets/Scripts/Combat/View/BoardGeometry.cs) 按牌片顶面高度反投影。[UnitTooltip](../../Assets/Scripts/Combat/View/UnitTooltip.cs) 在当前牌左右两侧选位置，紧贴牌边并尽量少遮住其他单位。密集布阵时仍可能覆盖相邻牌，提示自身不接受点击，离开当前牌即消失。
- **接入范围**　沿用原有角色数据、视角和绘制层。中英文 GameTerms 各追加 8 项。没有修改卡牌定义、资源结算、场景文件或战斗规则。默认开局仍为空战区，部署单位或让英雄进场即可查看。

### 部署与费用

[双费用手牌](Screenshots/DualCostHand.png) · [浮牌与落点](Screenshots/DualCostDrag.png) · [落地后](Screenshots/DualCostOnBoard.png) · [错排](Screenshots/DeployInvalid.png) · [满手十张](Screenshots/DeckFull.png) · [编辑器重载后](Screenshots/ReloadEditor.png)

- **手牌费用**　左上金色菱形显示一次性金镑，右上青色圆环显示一次性灵性。读取卡牌的 `BaseCost`，主动技能的灵性在能力卡和悬停提示中显示。数字相对各自角标水平、垂直居中，在扇形两端依然正放。十张时收窄牌宽，将右侧数字留在露出的区域。悬停大图与拖拽浮牌共用角标，牌背和场上单位不显示费用。
- **部署**　拖动单位牌经过合法格与错误排时都保持浮空。青色是可部署空格，金色是当前落点。四角沿实际牌面投影绘制，中心菱形便于对准。拖动中不会创建场上单位或扣费，松手时复查位置。手选魔法命中后依旧让出目标。瞄准、换边、对局和卡牌数据都沿用原规则。
- **数值验证**　当前七种样卡的出牌灵性都是 0。验收在内存里复制秘术师，临时使用 2 金镑和 3 灵性，验证预览、取消不扣费，合法松手恰好扣一次。该牌只出现在双费用测试画面中。测试读取角标内部像素，以字形外接框中心核对位置，保留像素取整余量。金镑与灵性均不占用场上数值位。
- **脚本重载**　原日志中的 `Deleting invalid font reference.` 来自编辑器恢复文字缓存时的 `InitializeFontReferenceLookup`。五场景检查未发现缺失引用。原界面会将本局动态字体交给 IMGUI，UI 销毁时又释放该字体。现在编辑器 IMGUI 用皮肤字体，费用数字用内置字体，uGUI 和独立版中文仍用系统字体。隔离副本的图形编辑器执行进入 Play、重载 UI、退出 Play、连续两次脚本重载。旧字体路径复现 2 条，新路径 0 条。没有关闭日志或清缓存。已打开的原窗口未接管，首次重载仍可能清理修改前的旧条目。[对照记录](Verification/FloatDiagnostics.txt)

### 透视与换边

[四角布阵 · P1](Screenshots/PerspectiveCardsP1.png) · [同局 P2](Screenshots/PerspectiveCardsP2.png) · [拖到右下角](Screenshots/PerspectiveDeploy.png) · [瞄准边列](Screenshots/PerspectiveAimEdge.png) · [1280 × 720](Screenshots/PerspectiveCardsP11280.png) · [1920 × 1114](Screenshots/PerspectiveCardsP1Wide.png)

已落地的卡牌和数字都平铺在 3D 地砖上。去掉了桌面外框、常驻牌名、休眠字母及状态数字。战区牌面只显示攻击、生命和护甲。保留阵营色细边以及操作时的选取顺序和结算反馈。悬停或 Shift 大图均可查看角色名。

验收进程在临时布阵中填入三个角，实际拖动手牌到最后一角的靠外位置，验证预览、提交、换边及边列治疗瞄准。默认对局仍仅有场外英雄。两张地图、两方视角都检查了全部 49 张牌的理论牌心与 196 个角点，实际出场单位另查世界画布四角、相机绑定、三个数字与鼠标穿透。

### 操作与回归

[同一局换手前](Screenshots/ViewP2.png) · [换手后](Screenshots/ViewP1.png) · [P1 悬停](Screenshots/HandExpandedP1.png) · [P2 悬停](Screenshots/HandExpandedP2.png) · [庇护选场外英雄](Screenshots/DeployEventHero.png)

[暮庭开局](Screenshots/TableDuskWide.png) · [青庭开局](Screenshots/TableMist1280.png) · [满手十张](Screenshots/DeckFull.png) · [悬停预览](Screenshots/HandFan.png) · [双目标技能](Screenshots/CombatTargetsZh.png) · [资源及完整提示词](COURT_ART.md)

- **视角**　[BoardGeometry](../../Assets/Scripts/Combat/View/BoardGeometry.cs) 保持 45° 俯视。本地换手时 Persistent 的相机在 0° 和 180° 两个水平朝向间直接切换。场上牌片跟随相机换向，资源和手牌始终正放，背景两侧的道具互换，粒子继续向屏幕上方漂移。棋盘阵地和场外七个入口随观察者换边，地砖与战斗数据保留原行列。
- **同局对照**　将斥候移到 (3,1) 后，分别从 [P2](Screenshots/ViewP2.png) 与 [P1](Screenshots/ViewP1.png) 看同一局。斥候从屏幕左数第二列转到右数第二列。卡牌、部署、普通移动、近战和法术瞄准共用投影及反投影。切图和重载 UI 都保留本局观察方向。当前按本地行动方选择视角，联机身份与网络通信尚未接入。
- **手牌**　[HandFan](../../Assets/Scripts/Combat/View/HandFan.cs) 让对手的牌背和己方的卡图分别收在两端。底部整排显示卡图和两种费用，悬停时整手上移，指向的牌单独显示名称、费用、数值及说明。逆旋转命中从最上层开始，按下时锁定手牌实例。[十张收起](Screenshots/DeckFull.png) · [悬停放大](Screenshots/DeckFullExpanded.png) · [拖牌回缩](Screenshots/HandSelection.png) · [松手后](Screenshots/HandConfirmed.png)。移开鼠标或拖出手牌即收起。拖牌时对整手卡图做四向采样柔化并压暗，被拖出的位置更淡。松手或取消后恢复清晰。多选目标尚未选完时保持收起，为英雄行留出位置。资源、牌库和回合按钮由 [TableDisplay](../../Assets/Scripts/Combat/View/TableDisplay.cs) 绘制。
- **操作**　选中单位、英雄或拖出手牌才展开相关操作。多目标选择中打开菜单会隐藏瞄准线并隔离棋盘输入，关闭后继续选择。调试按钮和详细结算记录收进菜单，终局可直接复盘或重开。手牌上限、回合、战斗与胜负规则未改动。
- **验收**　[签名版记录](Verification/Unity.txt) 包含三个窗口尺寸各 1,168 条断言、五场景检查与 12 次编辑器会话。对地砖世界包围盒做实际相机投影，1440 × 900 下暮庭近边 664.4、远边 481.6 像素，两图和两方的比值均约为 1.38。测试还覆盖收起与升起时的十个手牌位置、同名副本、拖牌第一帧、连续打出守卫和庇护、场外英雄选取及取消。额外使用五种虚拟窗口计算像素取整后的命中，实际启动的窗口尺寸见下表。
- **诊断**　上一版曾因测试点碰到重载按钮、后台悬停和地砖着色器缺少颜色函数而中断，已分别调整菜单测试落点、失焦处理和着色器引用。另一次移动后点技能的断言曾失败，同构建复跑通过，未确认原因。中断退出时有临时分配警告。最终测试未发现 JobTempAlloc 或超四帧释放，日志仍有退出线程提示和未使用的 URP 后处理裁剪提示。详见[重载和费用记录](Verification/FloatDiagnostics.txt)、[牌面记录](Verification/TabletopDiagnostics.txt)和[视角记录](Verification/SeatDiagnostics.txt)，尚未证实原始警告已根治。

## 夜巡立绘和临时内存警告

[四人图集](../../Assets/Art/Cards/VigilPortraits.png) · [新版棋盘](Screenshots/CombatTest.png) · [初版对照](Screenshots/PortraitsFirst.png) · [角色设计和提示词](COURT_ART.md) · [诊断记录](Verification/TempJob.txt)

四张角色插画改用冷暖侧光、硬边阴影和维多利亚服装，保留 Q 版头身比。原图集及切片仍在。卡牌配置只调整三张单位牌和共用英雄的插画字段，两张地图、魔法原图、牌面数值和出牌规则沿用上版。

**画面校对**　首轮实机中深色衣料偏灰。确认运行时图集为 sRGB、项目为 Linear 后，在 [CardPortrait](../../Assets/Scripts/Combat/View/CardPortrait.cs) 改用 Unity 共享 UI 材质，仅在重绘时绘制。手牌、拖拽、棋盘与放大图沿用同一裁切逻辑，魔法也共用该显示路径。[调整前](Screenshots/VigilBeforeColor.png) · [调整后](Screenshots/CardZoom.png) · [四名角色同场](Screenshots/HeroReturned.png)

**警告含义**　截图中 Unity 报告临时任务分配超过四帧，随后记录释放时的帧龄。[Unity 的临时分配说明](https://docs.unity3d.com/cn/2022.3/Manual/JobSystemNativeContainer.html)规定了四帧期限。原日志中可以看到 `NativeArrayDisposeJob.Execute`，只能定位释放端。新地图导入前就有同类消息。项目脚本没有直接使用 TempJob、NativeArray 或调度 Job。这些记录不能证明内存一直在增长。

**当前处理**　桌面 [PC_RPAsset](../../Assets/Settings/PC_RPAsset.asset) 的 GPU Resident Drawer 从 Instanced Drawing 改为 Disabled。当前棋盘只有 49 块战区地砖，牌面使用世界空间画布。这一改动绕开渲染包中 `InstanceCuller` 的一组临时分配与异步释放。Forward+、移动端渲染设置和控制台输出保持原样。可在同一资产上选回 Instanced Drawing。[Unity 的相关记录 UUM-143179](https://issuetracker.unity.com/issues/22287)针对另一条渲染管线 HDRP，不能据此判定本工程的根因。

**实测边界**　在隔离副本启用 `-diag-job-temp-memory-leak-validation`，两组对照均实际使用 Metal、十人布阵及桌面 PC_RPAsset。批处理对每种配置循环 3,200 步，主动渲染 2,470 帧，执行换图和 UI 重载各 16 次。带窗口编辑器每种配置运行 600 步，交替逐帧和隔帧渲染，各切图和重载 3 次。两组开关状态都没有复现。共享 UI 材质接入后又执行了关闭该选项的 3,200 步复测，结果相同。先前两次带窗口长测超过探针的 100 秒上限，单独列在记录中。尚未捕获最初分配栈，也没有复现原窗口焦点和长时间对局的完整过程。关闭该功能是可撤销的规避措施，不能据此宣称已经根治。临时压力测试不随游戏运行。

**自动验收的异常退出**　一次中间版本在拖拽预览断言中断，同构建复跑通过，没确定中断原因。随后在临时截图目录用同名文件夹模拟手牌拖拽时无法写入 HandSelection.png。[验收代码](../../Assets/Tests/CombatPlayChecks.cs) 用 finally 释放截图纹理，失败时移除虚拟鼠标、停用测试界面和相机、释放地图视图，保留错误和退出码 1。正常试玩不会启用此分支。最终签名版故障注入后，Unity 在退出阶段仍记录一条剩余分配提示。另一个临时构建等到卸载未用资源完成后结果相同，交付版未加这次卸载。正常运行的三组签名版验收和十二次编辑器会话都没有上述提示。这条退出提示与用户截图里的超四帧提示分开计数，未确认两者是否相关。

**需要保留现场时**　保存并关闭本项目窗口后，在 macOS 双击 [Tests/DiagnoseEditor.command](../../Tests/DiagnoseEditor.command)。它使用项目指定的 Hub 版本启动一次带分配诊断的 Unity，不自动进入 Play。按平常方式试玩。完整日志存放在本机 `Logs/JobTemp-日期-时间-进程号.log`，退出后终端分开统计超期、延迟释放和退出时残留分配三类记录。只需查看第一条 JobTempAlloc 前后与分配有关的调用栈，日志可能包含本机路径和许可信息。日常仍可从 Hub 打开。

## 2.5D 俯视棋盘

[暮庭开局](Screenshots/TableDusk.png) · [暮庭布阵](Screenshots/CombatTest.png) · [青庭开局](Screenshots/TableMist.png) · [青庭瞄准](Screenshots/CombatTargetsMap.png) · [拖拽接敌](Screenshots/ParabolicAttack.png) · [美术文件及生成提示词](COURT_ART.md)

- 暮庭是带月相地纹的蒸汽观星台，青庭是带舷窗的水下工坊。两张画分别挂在 Combat 和 CombatTest 的 Board Artwork。两侧的[浮光和气泡](../../Assets/Scripts/Combat/View/CourtMotes.cs)由场景内的粒子系统绘制。两侧道具和小动物画在底图中，不能单独交互。
- Persistent 主相机在运行时切到 45° 俯角。每张地图共享一个[带切角与侧壁的网格](../../Assets/Scripts/Combat/View/CourtTile.cs)，[地面着色器](../../Assets/Art/Maps/CourtSurface.shader)在 49 块砖之间连续采样底图。地砖着色由 [TileFeedback](../../Assets/Scripts/Combat/View/TileFeedback.cs) 写入每块砖的材质属性。合法范围、选中、阻挡和返场格的标记与格面一起投影。角落的英雄、手牌和文字是屏幕叠加层。
- 点击时将鼠标位置沿视线还原到地面。无目标魔法允许落在战区格缝，斜边外的装饰不接受出牌。玩家行保持七列独立瞄准入口。战斗、抽牌、费用和英雄规则未改动。
- 角色使用夜巡立绘，四张魔法使用原测试插画。英雄共用一幅图。P1 的牌边为珊瑚色，P2 为青绿色。按住 Shift 悬停可在左侧查看放大图。开启 CombatSetup 的 Use Placement 并重新开局，可直接观察十名普通单位的远近差别。默认仍只保留场外英雄。

## 三种新魔法实测

默认仍为双方各自随机洗牌。每副在原来的 20 张牌后面追加星幕、双生契、导引术各 2 张，共 26 张。每张新魔法消耗 1 金镑、0 灵性。无需解锁，正常抽到即可拖出使用。

**四回合复现**　在 Unity 菜单 **Mysterious Cards → Scenes → Select Combat Setup** 找到 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset)，保留 Shuffle 开启、Use Placement 关闭，勾选 Fixed Seed，使用预填的 `68020` 后重新开局。双方前四张均包含斥候和三张新魔法。随机开局请取消勾选后重置。此牌序对应当前的牌组顺序和张数。[中文起手](Screenshots/SpellOpening.png) · [英文起手](Screenshots/SpellOpeningEn.png)

| 回合 | 试法 | 预期与实机截图 |
|---|---|---|
| 1、2 | P2 拖斥候到 (5,3)，结束回合。P1 拖斥候到 (1,3)，结束回合 | 两方相距 4 格。刚部署的斥候休眠，导引术暂不可用。 |
| 3 · P2 | [导引术](../../Assets/GameData/Cards/TestChannel.asset)先[拖给己方斥候](Screenshots/SpellSource.png)，再[点击敌方斥候](Screenshots/SpellCaster.png) | 射程 4，[造成 3 点伤害](Screenshots/SpellHit.png)。施法者还可移动 1 次、攻击 2 次，玩家剩 1 金镑。 |
| 3 · P2 | [双生契](../../Assets/GameData/Cards/TestPact.asset)拖到 [P1 场外第 3 列](Screenshots/SpellEnemy.png)，再[点己方斥候](Screenshots/SpellTargets.png)，结束回合 | 首次松手不扣费。金底 1 为首选，描边 2 为第二目标。先扣 P1 英雄 3 点生命，再给 P2 斥候加 2 护甲。[结算结果](Screenshots/SpellPactResult.png) · [切换语言](Screenshots/SpellTargetsEn.png) |
| 4 · P1 | 把[星幕](../../Assets/GameData/Cards/TestAegis.asset)拖入[任意战区格](Screenshots/SpellArea.png)松手 | 不用选人。首位存活友军获得 2 护甲。浮层显示受益人。这个开局中为[场外英雄](Screenshots/SpellAreaResult.png)。 |
| 4 · P1 | 也可继续由 P1 斥候施放导引术，点击对方斥候 | P2 斥候先消耗 2 甲，再损失 1 生命，[剩余 5 生命](Screenshots/SpellReturnHit.png)。 |

两副牌和效果均来自工程资产。以上复现只在验收时复制开局配置来启用固定种子，保留真实抽牌、费用和行动。另在临时布阵验证导引术[被敌人阻挡](Screenshots/SpellBlocked.png)和[穿过友军](Screenshots/SpellThroughAlly.png)。对应代码见 [SpellPlayChecks](../../Assets/Tests/SpellPlayChecks.cs)。

## 拖拽出牌与魔法配置

[拖动守卫](Screenshots/DeployPreview.png) · [部署后](Screenshots/DeployReleased.png) · [错排](Screenshots/DeployInvalid.png) · [远程部署](Screenshots/DeployRanged.png) · [指定守卫](Screenshots/DeployEvent.png) · [加甲后](Screenshots/DeployEventReleased.png) · [指定场外英雄](Screenshots/DeployEventHero.png)

| 牌与条件 | 操作和结算 |
|---|---|
| 守卫、斥候、秘术师 | 从下方拖出，浮层显示该牌的费用、基础值和效果。青色高亮仅覆盖能部署的空格。近战放己方前排，远程放后排。预览跟随指针，当前落点显示金色，松手才扣费、创建单位、触发启封。 |
| [庇护](../../Assets/GameData/Cards/TestWard.asset) | 消耗 1 金镑。拖给任一存活友军，包括刚部署的休眠单位、已进场的英雄和场外英雄的任一王冠。命中时以地砖高亮或场外列的金色边角标明受益人，松手只给该实例加 3 护甲。 |
| [无手选目标的魔法](Screenshots/SpellArea.png) | 无施法者时，拖进 7 × 7 战区松手即发动，允许空格、已占格和格线。两条场外行不算战区。自动目标由牌面规则决定。 |
| [多个手选目标](Screenshots/SpellTargets.png) | 无施法者时，拖给首个合法目标，依次点击其余目标。已选目标有编号。点击非法后续目标不会丢掉已有选择。最后一选复核所有目标并一次付费。 |
| [需要施法者](Screenshots/SpellCaster.png) | 先拖给己方战区内可行动的单位，允许已进场英雄。再从该角色的位置逐个点击法术目标。没有手选槽时，选定施法者即发动。施法者只提供位置，不占目标序号，不消耗其移动或攻击次数。 |

**可行动的判定**沿用 UnitState.HasActionsLeft，并排除死亡、休眠和场外角色。还剩攻击次数，或还可移动，均可作为施法者。施法不会写入该单位的 HasActed。牌的费用、弃牌及效果来源归本次打出的手牌。

**在 Inspector 配置魔法**　[EventCardData_SO](../../Assets/Scripts/Cards/Data/EventCardData_SO.cs) 的 Requires Caster 默认关闭。关闭时按 Ally 或 Enemy 在全场选人，包括对应该阵营的场外英雄，不检查射线。打开后 Spell Range 至少为 1，射程取自魔法牌。主动技能仍读取单位的 Ability Range。沿用原有射线判定，距离为 0 的施法者自身不能作为射线目标。八方向射线穿过友军，可选首个敌军，[敌军身后的目标受阻](Screenshots/SpellBlocked.png)。场外手选按实际列检查，不能自动换列绕过阻挡。

- 在 Card Abilities 的启封条目中按顺序设置 Targets 和 Effects。庇护的验收会核对测试参数，试配其他魔法时可复制事件牌，赋予新 Card ID 和本地化名称，配置 GameTerms 中的 `test.<卡牌ID>.desc`，并在调试副本中登记 Cards 和牌组引用。Ally、Enemy 需要手选，FirstAlly 由规则自动选择。效果的 Target Index 从 0 起，指向所在条目的目标槽。跨条目的手选序号按条目和槽位的顺序连续排列。同一角色可填多个符合条件的槽位。单位自身的启封和遗响继续自动触发。
- [CombatUI](../../Assets/Scripts/UI/Combat/CombatUI.cs) 记录按下的指针与手牌实例，松手按最终位置重新命中。[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 的 DropHand 处理首个落点，SelectCell 只接续已经选定施法者或首个目标的魔法。取消、失焦、丢失指针、切图或重载 UI 都会中断尚未松手的拖拽。选过首个目标后，按 Esc、右键或 **取消** 放弃本次魔法。未提交的牌和资源均保留。
- [BattleRules](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 的 CheckPlay 和 CheckEventTargets 同时用于高亮和提交。先检查后续每个目标槽是否有候选，结算前重新检查实际目标、所选格号和射线。前段效果使普通目标失效时跳过该目标，英雄阵亡则按原胜负规则停止结算。
- 另用临时副本覆盖双友军、非英雄优先入场、友方射线和连续选取期间重载 UI。仅保留在验收中，三张新魔法有各自独立的名称、双语说明、纹章和效果引用。

## 牌组、手牌和回合结算

[默认开局](Screenshots/DeckOpening.png) · [对方首回合](Screenshots/DeckTurn.png) · [手牌悬停](Screenshots/HandFan.png) · [同名牌拖拽预览](Screenshots/HandSelection.png) · [松手后](Screenshots/HandConfirmed.png) · [下回合恢复](Screenshots/HandRecovery.png)

### 配置与操作

- [P1](../../Assets/GameData/Decks/TestDeckP1.asset) 和 [P2](../../Assets/GameData/Decks/TestDeckP2.asset) 各有独立的牌组资产。两方均为守卫、斥候、秘术师、庇护各 5 张，星幕、双生契、导引术各 2 张。共用卡牌定义，洗牌顺序、手牌、弃牌、疲劳和资源按玩家隔离。修改牌组请在 Entries 设置卡牌引用和张数，定义须在 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的 Cards 中。
- 开局双方各拿 4 张，P2 先手并额外抽 1 张。下方 P2 手牌 5、牌库 21，上方 P1 手牌 4、牌库 22。手牌区露出插画和两个费用数字。悬停单张可查看名称和使用限制。
- 拖到非法格会显示拒绝原因，松开后手牌原位保留。斥候遗响等自动目标仍按登记顺序取首位存活友军，包含场外英雄。庇护只作用于指定友军。
- 手牌打完时会分别显示[等待补抽](Screenshots/HandEmpty.png)和[手牌与牌库均空](Screenshots/DeckEmpty.png)。换图、重载界面保留手牌实例及已经选定的目标。重置才会清空上一局记录并重新洗牌。需要复现同一牌序时，将 CombatManager Inspector 的本局种子填入开局配置的 Seed，并开启 Fixed Seed。关闭 Shuffle 可按资产顺序抽取。

### 结算顺序

1. 结算上个玩家回合结束时到期的状态和死亡触发。若已有胜负，下一方不会获得资源或抽牌。
2. 进入下一方回合。金镑在该方第一个回合为 1，之后每个己方回合上限加 1，最高 10，并补满到新上限。灵性初始 6、上限 6，保留剩余量并恢复 2。双方独立计数。灵性扩容接口只提高上限。
3. 当前方抽 1 张。已满 10 张时仍从牌库取走新牌，直接计入弃牌，原 10 张的编号和顺序不变。抽走最后一张牌本身不扣血。下一次空抽时，疲劳从 1 开始，之后每次加 1，绕过护甲直接扣英雄生命。场内、场外规则相同，进退场不重置疲劳。
4. 每次空抽后立即判定英雄死亡。仍存活才进入单位行动刷新、回合开始触发。疲劳致死会阻止剩余抽牌和后续触发。日志显示实际损失的生命，牌库为空时可在 CombatManager Inspector 查看疲劳。

### 实现与手册

| 位置 | 职责 |
|---|---|
| [DeckData_SO](../../Assets/Scripts/Cards/Data/DeckData_SO.cs) 和 [DeckRules](../../Assets/Scripts/Combat/Logic/DeckRules.cs) | 读卡牌引用，验证双方卡表后再发起手牌，按玩家使用独立牌序。手册 §6.3 的标准、3 级、2 级同卡上限为 2，1 级、0 级为 1。构筑按稳定 ID 合并统计。只有这份测试配置关闭 Enforce Copy Limits，以允许每种 5 张。正式构筑需同步更换牌组并恢复校验。 |
| [PlayerState](../../Assets/Scripts/Combat/Logic/PlayerState.cs) 和 [CardState](../../Assets/Scripts/Cards/Logic/CardState.cs) | 每张手牌在局内有独立编号、归属方和抽取回合。打出后保留来源手牌编号。事件在使用时、普通单位在死亡时进入弃牌。预置单位和英雄没有手牌来源。 |
| [BattleRules](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 和 [BattleResolution](../../Assets/Scripts/Combat/Logic/BattleResolution.cs) | 按手册 §7.1 处理双资源。提交时复核所属玩家、手牌编号与定义、部署格、容量和金镑与灵性。任一失败都不扣费、不移牌。未装入牌组的旧单元测试仍可按卡牌 ID 构造指令，所有 Unity 对局均配置真实牌组。 |
| [CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 和 [CombatUI](../../Assets/Scripts/UI/Combat/CombatUI.cs) | 管理选择、扇形手牌与界面重绑。出牌后按剩余数量重新排布。完成出牌前取消和切图均不扣费，费用不足的主动技能不可点击。 |

### 可复查的结果

| 场景 | 观察结果 |
|---|---|
| 双方一直结束回合 | 第 11 回合 P2 [达到 10 张](Screenshots/DeckFull.png)，第 13 回合首次[满手弃置](Screenshots/DeckOverflow.png)。第 43 回合 P2 牌库清空，第 45 回合[首次疲劳](Screenshots/DeckFatigue.png)。第 59 回合 P2 遭遇第 8 次疲劳，剩余 2 生命归零。[P1 以 2 生命获胜](Screenshots/DeckFatigueResult.png)。 |
| 固定六张牌的临时副本 | 拖出第 2 页的斥候，在拖动中分别切换地图和重载 UI，旧拖拽失效。重新拖到合法格松手。只消耗第二张同名牌，原牌重放被拒。P1 使用庇护后首次空抽，[英雄 29 生命、3 护甲](Screenshots/DeckArmor.png)。灵性初值临时设为 1，连续两个己方回合分别恢复至 3 和 5。 |
| 旧战斗回归 | 下方涉及预置单位的案例使用临时布阵副本。启用 Use Placement，金镑固定 8，每方固定持有四种牌各 1 张，每回合抽牌数为 0。只勾选 Use Placement 可恢复十人位置，原本的洗牌和资源配置仍会生效。 |

## 英雄进退场与场外受击

手册 §7.2 与本次答复已接入两张地图。[默认开局](Screenshots/DeckOpening.png)中，P1 英雄 #1 在上方，P2 英雄 #2 在下方。每方场外行一个王冠和六颗宝石共用同一位序列 9 英雄。基础生命 30，护甲 0，攻击 2。英雄不占每方 8 个普通单位名额。[调试布阵](Screenshots/CombatTest.png)中英雄在十名普通单位之后登记，编号为 #11、#12。进退场不改变编号或自动选取顺序。遗响按原顺序选取首位存活友军，庇护改为手选。

| 操作 | 条件与结果 |
|---|---|
| [首次进场](Screenshots/HeroFirstEntry.png) | 从左下角头像拖到己方最后一排高亮空格。P1 为第 0 行，P2 为第 6 行。松在非法格、Esc 或右键取消均不耗行动。 |
| [退场](Screenshots/HeroWithdrawDrag.png) | 拖动己方最后一排的英雄时，己方场外行亮起。松在该行任一入口即可退场，原格立即腾空，记录实际离场行列。 |
| [返场受阻](Screenshots/HeroReturnBlocked.png) | 悬停头像查看返场格。敌我占位都挡住返场，拖到别的空格无法绕过限制。 |
| [返场](Screenshots/HeroReturned.png) | 腾空后从头像[拖回退场原格](Screenshots/HeroReturnDrag.png)。场内英雄不能再通过场外行被选为目标。下一次退场重新记录位置。 |
| 行动消耗 | 进场、退场均要求英雄本回合尚未行动。任一切换都耗尽该英雄的全部移动和攻击次数，不结束玩家回合，也不影响其他单位。主动技能、移动或普攻后都不能退场。 |
| 数值与状态 | 同一实例保留生命、护甲、状态来源与剩余回合、永久修正和技能使用记录。进退场不触发启封。场外仍按原时机计时，可受友方射线治疗、净化和友方加甲，不能主动移动、攻击或施法。 |

**指定列的判定**　[BoardState](../../Assets/Scripts/Combat/Logic/BoardState.cs) 将战区 0 至 48 与场外瞄准入口分开。P1 的入口编号 49 至 55，对应虚拟行 −1。P2 的入口编号 56 至 62，对应虚拟行 7。场外每列距相应后排一格。移动、寻路和部署只接受战区格。场内英雄只按所在格计算，正常反击。

- [走近普攻](Screenshots/HeroReserveMelee.png)仍要在一次移动内找到与指定列相邻的战区落脚格，友军与敌军均挡移动，允许斜向穿角。已相邻时只扣攻击。场外英雄不反击。[场外致命一击](Screenshots/HeroReserveResult.png)会清空七个入口，原格上的其他单位不受影响。
- [主动射线](Screenshots/HeroReserveAim.png)沿原八方向检查射程，穿过友军，遇到第一个敌军即受阻。[双目标](Screenshots/HeroReserveLink.png)为每个手选槽同时记录实例 ID 和实际列，最后一选提交前再次校验，不替玩家换列。无需手选的主动友方目标按同列、两条对角线检查可用射线，至多结算一次。
- **可复现案例**　P2 英雄从 (6,6) 进场，随后横移到 (6,4)，在之后的己方回合带着 27 生命和标记退场。P1 秘术师在 (4,4) 对场外第 1 列施放汲取，[被 (5,3) 的斥候挡住](Screenshots/HeroReserveBlocked.png)。第 5 列不共线，第 4 列正好三格。点第 4 列后换图、重载 UI，选择友军才完成汲取。再用蚀印，场外英雄剩 21 生命。敌方斥候占住 (6,4) 时无法返场。友方治疗至 26，腾空后从场外第 6 列选中并返场，实际回到 (6,4)，标记剩 1 回合，攻击为 1。

### 英雄与胜负

**判定时机**　[BattleResolution](../../Assets/Scripts/Combat/Logic/BattleResolution.cs) 统一移除同次死亡的所有单位。近战同时取值、互伤，双方英雄一起死亡判平局。连续技能每段效果后单独检查，第一名英雄死亡就立即停止，当前技能剩余效果、未执行的遗响及其他排队触发均不继续。死亡和唯一一条 MatchEnded 保留在结算记录中。普通单位全灭不触发胜负。规则层 [BattleRules](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 以 IsFinished 表示本局结束，只有结束后才读取 WinnerId。0 和 1 分别对应 P1 与 P2，-1 代表平局。

**终局操作**　结果显示胜方、原因、回合和两位英雄的最终状态。右侧 **查看棋盘** 与 **查看结果** 切换显示。可以悬停查看幸存单位、按 Shift 查看大图、切换语言或重载地图和界面。后续出牌、移动、攻击、施法和换回合被禁止，保留本局最后一次结算。左下 **再来一局** 在当前地图重建初始局面与两位英雄。

**用十人布阵复现第 11 回合获胜的实机测试**

1. 第 1、2 回合各进场一次，P2 选 (6,5)，P1 选 (0,1)。第 3 回合 P2 英雄从 (6,5) 移至 (4,4)，秘术师从 (6,3) 移至 (4,3)。结束回合。P1 英雄从 (0,1) 移至 (2,3)，结束回合。
2. 第 5 回合从 (4,4) 拖向 (2,3)。P2 英雄走到 (3,3)，双方互伤至 28。秘术师治疗己方英雄至 30，再让英雄普攻一次、秘术师使用一次蚀印。P1 英雄剩 23 生命。
3. P1 后续回合直接结束。第 7 和第 9 回合，P2 英雄各普攻两次，秘术师各发动两次蚀印。第 11 回合对方英雄剩 3 生命。最后一次蚀印击杀 P1，P2 获胜，技能附带的标记不再结算。
4. 平局另用临时开局副本，两位英雄仅在这个测试里设成 2 生命并相邻互攻。原资产保持 30 生命。纯规则还覆盖 P1 获胜、护甲吸收、回合开始触发致死和状态到期致死。

[英雄接敌](Screenshots/HeroAim.png) · [致命一击](Screenshots/HeroLethal.png) · [胜负画面](Screenshots/HeroResult.png) · [英文结果](Screenshots/HeroResultEn.png) · [同步死亡平局](Screenshots/HeroDraw.png)

### 镜像寻路、拖拽近战和技能指向

重置后选中 (5,3) 的斥候。对照如下两条路径，向两侧走会先靠近目标列。首选方向被单位挡住时，改先经过 (4,3)。P1 反向推进也遵守相同规则。

| 悬停位置 | 预览与实际路线 | 屏幕记录 |
|---|---|---|
| 左上 (3,2) | (5,3) → (4,2) → (3,2) | [左侧](Screenshots/MirrorLeft.png) |
| 右上 (3,4) | (5,3) → (4,4) → (3,4) | [右侧](Screenshots/MirrorRight.png) |

1. 重置后让 P2 秘术师从 (6,3) 移到 (5,4)，再让 (5,3) 斥候移到 (3,3)。拖动 (5,2) 斥候，悬停 (3,2)。原算法先发现经 (4,1) 的等长折线。现在[直线预览](Screenshots/StraightPath.png)为 **(5,2) → (4,2) → (3,2)**。在终点松手即走完两步，移动剩 0 次，攻击仍有 2 次。
2. 结束回合。将 P1 的 (1,3) 斥候拖到 P2 的 (3,3) 斥候。[接敌预览](Screenshots/DragAttack.png)显示停在 (2,3)，攻击 #5。松手后，攻击者消耗一次移动和一次攻击，双方各剩 3 点生命。再次从 (2,3) 拖到同一敌人，双方同死并触发遗响。贴身普攻只消耗攻击。
3. 敌友均挡住经过格和落点，斜走允许穿角。一次移动走不到邻格、路径失效或行动受限时，整条指令被拒绝。所有单位都能走近后普攻。已经移动过的单位只能对相邻目标普攻。

[BoardState](../../Assets/Scripts/Combat/Logic/BoardState.cs) 的 `FindPath` 和 `FindApproachPath` 按步数逐层搜索。等步时先比较累计格子代价，再比较各步到起终点连线的累计偏离，仍相同时偏好少转弯的路径。可传入非负的 `cellCost`，目前两张地图均使用默认零代价。它只供等步路线择优，未加入地形效果、额外步耗或自动走更长的绕行路线。

评分仍相同时，先按目标所在左右方向检查邻格。两行一列会先斜走，一行两列先横走。对角和直线路线仍然优先保持笔直。起点终点同列且直行被堵时偏向棋盘内侧。正中列两侧完全等价时沿用左侧优先。

[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 缓存开始拖动时的指令，预览和松手共用该路径。[BattleRules](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 提交时复核路径、目标、次数和技能费用。走近、普攻和反击共用一个结算编号。[接敌测试](../../Tests/ApproachTests.cs) 包含预览后路径被占、穿角、同死及行动次数检查。

### 竖版卡牌、抛物线与多目标指向

[早期布局](Screenshots/BoardBefore.png)与[当前调试布阵](Screenshots/CombatTest.png)均为 1440 × 900 窗口。战区在逻辑画布上从 y=65 延伸到 y=800，上下留给场外英雄入口与手牌。两道细金线分开各方两排阵地和中间三排公共区。

[BoardCard](../../Assets/Scripts/Combat/View/BoardCard.cs) 在单位根节点的薄牌片顶面放置世界空间画布，厚度 0.012，牌宽与纵深分别占格距的 93.8% 和 94.6%。牌面不挂事件射线检测器，图形也关闭鼠标命中。每个 UnitView 复用自身的画布。[浮牌](../../Assets/Scripts/Combat/View/CardPortrait.cs) 由覆盖层绘制，按住时不占格，也不会申请 UnitView。地砖厚 0.067，底图位于棋盘原点下方 0.20。地图外围不生成桌沿、包角或装饰框。

| 地图 | 远排中列 | 中排中列 | 近排中列 | 世界格宽与平均纵深 |
|---|---|---|---|---|
| 暮庭 Combat | 66.19 × 86.12 | 76.02 × 98.90 | 87.30 × 113.59 | 1.15 × 2.08 |
| 青庭 CombatTest | 66.24 × 86.12 | 76.08 × 98.90 | 87.37 × 113.59 | 1.09 × 1.97 |

表中前三组数值来自 1440 × 900 画布中的牌面中线投影，单位为像素。相机俯角保持 45°，战区仍高 735，桌面近边宽度约为远边的 1.38 倍。沿视线将八条行边界的相机深度按等比数列排列，最远一排的实际纵深为平均值的约 114%，最近一排约 87%。屏幕中每排牌面的宽高比都约为 0.77，边列仍随格子向远处收拢。反投影命中也按这些边界查行，规则数据继续使用原坐标。

- **卡面下沿**　已部署单位与拖拽浮牌都保留左下攻击、右下生命和生命上方的护甲。生命沿用受伤和上限变更的颜色。多选序号与短暂结算提示使用上沿。
- **虚化处理**　取消整条不透明数值底板。下沿的半透明渐变在右侧向上延伸，托住护甲值。三个数字加柔和投影。数字本身保持清晰。每张地图共用一张渐变纹理，随 BoardView 释放。下方手牌悬停时展示完整数值与说明。
- 在 [GameData/Cards](../../Assets/GameData/Cards) 给卡牌的 Artwork 指定矩形 Sprite，再进入 Play。[CardPortrait](../../Assets/Scripts/Combat/View/CardPortrait.cs) 按实际画框居中裁切，建议把角色面部放在中上部。七张测试牌和一张共用英雄图已接入。未配置插图时战区牌片显示深色底和数值，手牌与放大详情使用几何纹章。
- 拖拽攻击与主动技能都从己方牌心出发。指向合法单位时固定到对方牌心，指向无效位置时灰色箭头跟随指针。整格可命中。世界空间的 LineRenderer 画出箭身，起点和箭尖按同一条曲线投影。金色折线单独显示实际移动路线。
- [AimCurve](../../Assets/Scripts/Combat/View/AimCurve.cs) 以屏幕上两端的匀速连线为基准，竖直高度按 `4H × t × (1 − t)` 变化。这里 t 是归一化的飞行时间，世界高度 H 按相机俯角和棋盘比例反算，最大屏幕抬升取端点距离的 19% 与 60 逻辑像素的较小值。[TargetArrow](../../Assets/Scripts/Combat/View/TargetArrow.cs) 的两层 LineRenderer 各用 33 个顶点，箭尖沿着落点切线。每个顶点按自己的高度沿相机视线求交。中列竖直瞄准时箭身中央加宽表现高度。这是瞄准预览，伤害仍按既有规则即时结算。
- 汲取先点敌人，金底 **1** 标出已经选定的伤害目标。指向合法友军时描边 **2** 预览治疗目标，点下即结算。操作浮层同步列出名称和编号。取消清空序号，换图保留已选目标并重算瞄准位置。

**快速试拖**　启用十人布阵后将 P2 斥候从 (5,3) 移到 (3,3)，结束回合。按住 P1 的 (1,6) 斥候，拖到刚才的 P2 斥候上。松手会按预览走近并互伤。右键可取消，保留行动次数。

[斜向接敌](Screenshots/ParabolicAttack.png) · [同列接敌](Screenshots/DragAttack.png) · [水平贴身](Screenshots/AdjacentAttack.png) · [斜向贴身](Screenshots/AdjacentDiagonal.png) · [对敌施法](Screenshots/SkillAim.png) · [汲取双目标](Screenshots/CombatTargetsZh.png) · [换图后](Screenshots/CombatTargetsMap.png)

### 所有单位共用行动规则

移动和攻击分别计数。当前三种单位每回合移动一次，最多两格。普攻与所有主动技能合计最多两次，可先移动再发动、先发动再移动或把移动穿插在两次攻击之间。治疗、净化也消耗一次攻击，技能另查灵性、目标和射线。反击、启封和遗响照常自动处理。ActionType 仍用于部署排、显示和卡牌分类，不再决定行动顺序。

- **拖到敌人只普攻**。目标不相邻且能在本次移动内接敌时，松手后同时花一次移动与一次攻击。已经相邻只花一次攻击。即使有可用技能，也不会弹出技能选择或自动消耗灵性。空闲时单击敌人不攻击，选中己方单位后再点合法敌人可普攻。
- **选技能**。未选中时右键点己方多技能角色，左键选择主动技能，再依次点击合法目标。施法会用当前所在格检查射线。无手选目标则直接发动。守卫和斥候的样卡未添加主动技能，测试中用临时副本验证了有主动技能的近战角色。
- **[移动后施法](Screenshots/RangedAdvance.png)**。P2 先手把 (6,3) 的秘术师沿 (5,4) 移至 (4,3)，右键取消当前选中，再右键点秘术师并左键选蚀印，点击 (1,6) 的斥候。目标生命 6 → 3，攻击 3 → 2。P2 灵性 6 → 5，秘术师剩 0 次移动和 1 次攻击。
- **[施法后走近普攻](Screenshots/RangedApproach.png)**。下一回合 P1 让秘术师前进到 (2,3)，再交回 P2。P2 从 (4,3) 先用标记，再拖向敌方秘术师。走近普攻扣掉最后一次攻击和一次移动，只为标记支付灵性。

[双远程残局回归](../../Tests/CombatTests.cs)用两个 10 生命的远程单位验证追击。第一方移动后连发两次，第二方施法后撤，追击者在下一己方回合前进两格再发动两次，击杀对手并清空所在格。这个案例覆盖了旧互锁妨碍追击的情况。这个独立规则用例没有英雄，正常开局以英雄阵亡判定胜负。未设置回合上限或防绕行规则。

### 7×7 战区与十人布阵的首回合接敌

本轮按新的确认试用 **7 行 × 7 列战区**，覆盖手册第一版 5 行的尺寸。最上和最下各一行是玩家场外位置，合计显示 9 行 × 7 列。只有中间 49 格可走、可放单位。上下玩家行在英雄处于场外时可选取。两张图采用同一套坐标和开局配置。

| 从上往下 | 归属与用途 |
|---|---|
| P1 场外 | 英雄在场外时，七列均可瞄准，普通单位不可进入 |
| 第 0、1 行 | P1 后排、前排 |
| 第 2、3、4 行 | 三排公共区，开局全部留空 |
| 第 5、6 行 | P2 前排、后排 |
| P2 场外 | 英雄在场外时，七列均可瞄准，普通单位不可进入 |

十名普通单位保留原顺序，按 180° 旋转对称摆放。守卫、斥候、秘术师均每回合移动一次，每次最多两格。攻击次数仍为两次，秘术师主动能力射程仍为三格。新建单位资产默认使用一次两格，规则层继续支持其他数值与状态修正。

| 场地与移动配置 | 开局至少一名近战已贴邻 | 每方首回合可贴邻的普通近战单位 | 每方可原地命中敌人的秘术师 |
|---|---|---|---|
| 旧 5×7 测试布置，每回合两次两格 | 是 | 4/4 | 1/1 |
| 新 7×7 对称布置，假设仍能移动两次 | 否 | 4/4 | 0/1 |
| 当前 7×7，每回合一次两格 | 否 | 0/4 | 0/1 |

[逐单位距离与射线计算](Verification/Spacing.txt) 按单个单位独自试走、其他单位不动计算。每个单位都从开局位置重新计算，没有把四人同时移动当作一次可行方案。新前排相距四格，走三步才能相邻。前两步不足以贴身，防守方若停在原位，主动推进的一方最早在自己的第二回合接敌。若先手走满两步，后手只需前进一步就能反击。这里的接敌指近战贴邻。解除互锁后，秘术师首回合就有射击机会。P2 走到 (4,3) 可命中 (1,3) 或 (1,6)，走到 (4,4) 可命中 (1,1) 或 (1,4)。

**首回合平衡观察**　上一版尚未加入英雄时，使用 CombatSetup 在 Unity 中独立重开四局，逐一验证上述四组落点和目标。每局对同一目标连用两次蚀印，花费 2 灵性。三个斥候各自在对应的测试局中从 6 生命降至 0，守卫在另一局中耗尽 3 甲，剩 7 生命。先手有机会在对方行动前击杀一名斥候。普通单位配置现由 Use Placement 控制，默认关闭。没有针对这些结果改动任何旧数值。[逐局结果](Verification/Spacing.txt)

[布阵全景](Screenshots/CombatTest.png) · [首回合移动范围](Screenshots/CombatAdvance.png)

### 从重置后的十人布阵复查

先让 P2 的斥候从 (5,3) 走到 (3,3)，秘术师从 (6,3) 走到 (4,3)。结束回合。P1 依次将 (1,3) 斥候走到 (2,3)、(1,4) 斥候走到 (3,4)、(0,3) 秘术师走到 (1,3)，再结束回合。下面各项从这个第 3 回合的局面单独复查。

| 操作 | 预期 |
|---|---|
| (3,3) 斥候移动到 (2,4) | (2,3) 和 (3,4) 有人，仍可一步穿角。移动用尽，仍可近战。 |
| (4,3) 秘术师选蚀印，悬停 (1,3)，再点击 (2,3) | 友军 (3,3) 不拦截。敌军 (2,3) 阻挡后方，自身可以被命中。点击立即造成 3 点伤害并施加标记，扣 1 次攻击和 1 灵性。 |
| 选汲取，先点 (2,3) 的敌军，再点 (3,3) 的友军 | 第一槽后不扣费，第二槽允许满血。第二次点击后敌军损血，实际治疗为 0，剩余一次攻击和一次移动。 |
| 治疗或净化点选 (3,3)，再尝试移动 | 只消耗一次攻击与技能费用。仍可移动，移动后还有一次攻击。 |
| (3,3) 斥候两次拖到 (3,4) | 第一次双方各剩 3 生命。第二次同死，先腾空两个格再按入场顺序发动遗响。双方最早存活的友军各得 2 甲。 |
| 拖守卫到 (5,1)，再拖庇护到这个守卫 | 守卫基础甲 3 加启封 2，入场休眠。庇护给该守卫加 3 甲，合计 8 甲。前后分别花费 2 和 1 金镑。 |
| 蚀印命中 (2,3)，结束回合，P1 秘术师净化该斥候 | 恢复被标记扣去的攻击。切换语言、换图、重载 UI、重绑和跳过反馈均不重置对局。 |

## 本轮交付和决定

[接手盘点](PROJECT_INVENTORY.md) 记录了实际版本、14 个原脚本逐文件阅读清单、编码约定、原有入口、资产图、手册映射、配置步骤与迁移说明。根目录没有同名手册，采用请求中附带的桌面版 1.0。最初接手时的只读阶段未发现未提交改动。此次拖拽出牌开发沿用工作区已有的未提交实现，以动工前的文件快照核对变更。保留包版本、现有资产的 GUID 和既有枚举编号。分场景后更新 EditorBuildSettings，Boot 列为首场景。原 SampleScene 条目已停用，7×7 调整开始时该场景文件已在工作区删除，保留该改动。

| 需求及决策 | 实现和接入情况 |
|---|---|
| D-01 与后续扩展 | 分场景调试、七种测试卡、英雄进退场、场外受击和胜负。后续确认的真实手牌、牌组和回合资源已接入两张地图。 |
| D-02、D-03，按最新确认取消攻移互锁 | `BattleRules.Validate / Execute` 与 `UnitTurnState` 分开记录移动和攻击。普攻与主动技能各耗一次共用攻击次数。被动互伤、启封、遗响不消耗主动次数。 |
| D-04 至 D-06，确认八方向、等步距离、允许穿角 | `BoardState.Index / FindPath / CheckPath / CheckRay`。49 格可行动，上下 14 个场外位独立瞄准。按格计算，寻路、预览及提交共用可进入规则。 |
| Q-01、Q-02，本轮明确答复 | 敌友均挡移动。斜步不查旁格。贴身仍能使用远程，射线只检查真正经过的格。 |
| Q-03，本轮明确答复 | 最大生命增加不回血。上限下降夹紧当前值。伤时红色优先，满血时上限提高绿、原值白、降低橙。生命或上限归零都统一处理死亡。 |
| Q-04，本轮明确答复 | 测试双目标均需选齐，满血友军可选，治疗量由实际缺口决定。普通目标失效则跳过，其余合法效果继续，不重选、不退款。英雄死亡则优先终止结算。 |
| Q-05，本轮确认的测试顺序 | 近战先取双方攻击，再互伤，清空所有同死格后，若没有英雄阵亡，按入场先后收集遗响。同源按条目顺序，后生触发追加队尾。自动目标在收集时确定，已离场的遗响来源可结算。每次清队列最多执行 512 条，超限返回 `TriggerLimit` 并停止接受操作，需重置。正式连锁优先级待定。 |
| 通用能力、状态和资源，已接入 | `DefinitionBuilder` 构建只读定义。模板决定触发语义，卡牌本地条目拥有目标槽、效果顺序和发动费用。实例记录使用次数。事件卡与单位共用打出和效果入口。玩家资源一次校验、一次支付。规则按局隔离，不使用旧静态广播。 |
| 测试表现和本地化，已接入 | `CombatManager` 读取 SO、收集意图并记录结算事实。UI 场景的 CombatUI 更新控件和战斗提示。新输入系统按虚拟画布命中单个格或控件。偏轴透视相机与倒角地砖，`BoardView` 创建并复用 `UnitView`。直接读取场景引用的两种语言 StringTable，切换不修改工程全局语言或共享资产。 |

### 可调的测试参数

在 [CombatSetup_SO](../../Assets/Scripts/Combat/Data/CombatSetup_SO.cs) 的 p1Hero 和 p2Hero 下分别配置生命、攻击和护甲。旧行列字段保留序列化数据并在 Inspector 隐藏。H1 与 H2 各覆盖一条场外行。英雄不进入测试卡表。

从场景的 CombatScene 组件调整格子尺寸。[开局配置](../../Assets/GameData/Combat/CombatSetup.asset) 保存牌组引用、抽牌参数、金镑成长、灵性恢复、每方容量 8 和可选布阵。近战部署己方前排，远程部署后排。修改容量或布置后要保证开局合法。

[测试数据](../../Assets/GameData) 的标记是每次施加一层攻击减 1，按目标方回合结束计时，两回合到期。净化清除所有这些可清除层，保留永久修正。没有从旧表的“中毒”“流血”推导周期伤害。英雄基础数值、标记、资源、部署、先手、样本数量与长宽均为验证参数。更改样卡参数后需要同步修改预期固定的回归断言。

## 验证记录

实际环境为本机 macOS Apple Silicon、Metal。原工程存在 Unity 锁文件，所有 Unity 导入、运行和构建均使用 `Assets`、`Packages` 和 `ProjectSettings` 的隔离副本。没有强制关闭现有 Unity 或改动其打开场景。最后比对了交付脚本、场景、语言表和测试目录与副本的内容，当前重复进入 Play 的检查入口已随项目交付。

| 方式 | 本轮结果 | 证据与范围 |
|---|---|---|
| 无 Unity 程序集的纯 C# 测试 | **117/117 通过** | [逐项结果](Verification/Rules.txt) · [魔法与施法者](../../Tests/EventTests.cs) · [牌组与资源测试](../../Tests/DeckTests.cs) · [基础与路径测试](../../Tests/CombatTests.cs) · [接敌测试](../../Tests/ApproachTests.cs)。使用编辑器自带 .NET SDK 8.0.318、C# 9。直接编译同一份规则源码。 |
| Unity 编译和编辑模式场景检查 | **通过** | [CombatSceneChecks](../../Assets/Tests/Editor/CombatSceneChecks.cs) 通过预览场景读取真实引用，检查 2 位英雄、2 副牌、7 种卡、效果顺序、标签与目标枚举、模板、重复 ID、6 张语言表、初始占用和相机。编辑器批处理退出码 0。 |
| 编辑器 Play 实际运行 | **12/12 通过** | [CombatSessionChecks](../../Assets/Tests/Editor/CombatSessionChecks.cs) 在禁用域和场景重载的原有设置下覆盖 5 个单场景和 1 个工作区各两次。每次换图、重载 UI、退出、还原编辑状态。 |
| 独立 macOS Player | **构建通过，三个尺寸各 1,168 条断言通过** | [结果摘录](Verification/Unity.txt) · [验收代码](../../Assets/Tests/CombatPlayChecks.cs)。1440 × 900、1280 × 720 和 1920 × 1114 均以退出码 0 结束。包含重复的层级检查。使用虚拟鼠标和键盘验证大图、语言、扇形手牌、移动、拖拽和技能选取，其余操作使用按钮回调和选格入口。 |
| 序列化与版本控制 | **检查通过** | [比对结果](Verification/Assets.txt)。原 202 个 GUID 与对应的 .meta 全部保留。新增一个验收脚本及其 GUID，中英文各追加 7 个词条，原语言条目未改动。五个场景文件未改动。原 PNG、GameData、Logic、ProjectSettings 和 Packages 保持不变。 |

### 验收对照

| 手册项 | 实际验证 |
|---|---|
| C-01 至 05 | 纯规则通过。共享定义隔离、消耗护甲、移除护甲、零上限死亡、禁止隐式复活。 |
| C-06 至 13 | 纯规则通过。步幅与次数、穿角、路径阻挡、边界、八向近战、同死互伤、攻移顺序。Player 另执行穿角和两次近战。 |
| C-14 至 24 | 按最新行动规则回归。移动和攻击可先后穿插、攻击次数共享、增益、贴身、辅助耗次、被动方、八条射线、越程、偏斜和阻挡。Player 另执行两次施法后撤退、移动后施法、施法后走近普攻和非法射线。 |
| C-25 至 32 | 纯规则通过。校验失败不扣费，未支持的效果在构造时拒绝。双资源、独立条目、多效果、两槽、失效跳过、非单位来源、启封和遗响。Player 另执行两槽、部署、加甲和死亡。 |
| C-33 至 37 | C-34、37 纯规则通过。C-33、35、36 在 Player 检查启用、隐藏、重绑、同一显示对象换绑死亡后的新实体。当前视图没有异步回调或常驻规则订阅。 |
| C-38 至 41 | Player 核对 10 基础、12 上限的红色 11 和绿色 12，以及减益满血橙色 9。检查切换语言、跳过、取消、49 格中心和 14 个场外位的命中边界及更换格子尺寸后射线和实例不变。C-40 另做连续 50 次预览和状态快照比较。当前没有战斗随机源。 |
| C-42、43 | 两局共享定义不共享状态。Player 检查无效射线、卡牌与底格一次选取、未选齐不扣费、选择完成后只结算一次。 |
| 英雄进退场 | [15 项新增规则回归](../../Tests/ReserveTests.cs)覆盖首次进场、占位、行动消耗、状态、双目标与跨列射线。Player 另验点击、拖拽、取消、阻挡、治疗、切换与场外阵亡。 |
| 牌组和回合 | 18 项规则用例。Player 使用默认洗牌配置跑至疲劳判负，重开后验证实际打出和补抽。临时副本验证同名牌、按住时防止滚轮换牌、空手与空库提示、护甲保留及重新绑定。 |
| 棋盘悬停详情 | [悬停验收记录](Verification/Tooltip.txt)覆盖换牌重新计时、移到空格、Shift 切换、拖动单位、拖手牌与拖拽瞄准。对比等待前和显示后的选中对象、指令模式与行动编号，并核对提示框紧邻原牌且位于屏幕内。实机画面见 [1280 × 720](Screenshots/Tooltip1280.png)、[1440 × 900](Screenshots/Tooltip.png) 和 [1920 × 1114](Screenshots/TooltipWide.png)。 |
| 手牌拖放和魔法 | 13 项魔法纯规则用例。另在双方 26 张真实牌组中验证星幕、双生契、导引术和跨阵营反向施放。Player 通过虚拟鼠标验证单击不出牌、错排、占位、取消、费用不足、同名牌及场外七列。自动魔法覆盖格线和已占格，多目标覆盖首选后重载、误点和取消，施法者覆盖遮挡、射程与行动保留。 |
| 英雄与胜负 | 8 组纯规则用例。Player 使用真实 30 血开局、鼠标模拟与正常行动接口检查英雄移动、互伤、治疗、血条、致命一击和生命归零。终局后验证禁止战斗操作、查看棋盘、切换语言、换图、重载和重开。另验证临时副本的同死平局。 |
| 额外回归 | 纯规则检查部署排与容量、溢出和上限变化、状态按目标方计时，以及主动自动选取友军也受射程和敌方阻挡限制。 |
| 移动与近战 | 纯规则新增 3 组镜像回归，含 1,654 组跨列路径对照。Player 检查未选中时单击敌人不攻击、选中后点敌人走近普攻、点空格移动、双视角键盘选路、拖动到空格、松手走近并互伤、右键中止、拖到按钮上松开、重载 UI 后旧拖拽失效和有主动技能时拖拽仍只执行普攻。 |
| 主动技能 | Player 用虚拟鼠标检查射线阻挡、单目标和双目标即时结算、第一目标后取消、切换地图后保留首个目标且不扣费。投影检查覆盖当前地图两层线条的位置与弯曲。无手选目标技能和近战角色右键选择能力的测试均使用临时克隆。 |
| 透视判定与地图美术 | 检查 63 个位置在格底与牌面高度上的投影、49 个地砖实体的格心、84 条内部格边、两侧战区外缘、两张底图及其着色器引用、各自的两组环境粒子和八张不同的 Sprite。 |
| 竖版布局与卡图 | 检查两张地图的双向视角，49 格与 14 个玩家位不重叠，竖牌四角可命中、静止时所有操作按钮避开战区。Shift 大图松开后恢复，选择和本局状态不变。临时使用带色带的宽图与偏心 Sprite，读取 Player 截图像素，检查卡图居中裁切、上沿中央留白与侧栏同步。验收后恢复原图，不写回资产。 |
| 牌心吸附与抛物线 | 虚拟鼠标经过同一合法目标的四角和中心，检查两端和曲线中点不漂移。对受测轨迹按 129 个时间点核对高度。对场景中两层 LineRenderer 的每个顶点复核世界坐标及相机投影。另用 1 × 1.6 的格子测试八方向、距离 1 和 3 共 16 组。 |

这些编号是不同层级的行为验证。C-38 检查的是视图实际使用的生命值与颜色函数。C-43 覆盖当前 Canvas 和棋盘的点击分流，未模拟任意第三方浮窗。未通过 Unity Test Runner 运行 NUnit 套件，未做真人连续操作、其他平台构建、长局压力或正式联网验证。

### 实机画面

俯视棋盘可查看[小窗口暮庭](Screenshots/CombatTest1280.png)、[小窗口青庭](Screenshots/TableMist1280.png)和[宽屏接敌](Screenshots/ParabolicAttackWide.png)。新卡面可查看[小窗口放大图](Screenshots/CardZoom1280.png)、[小窗口双生契](Screenshots/SpellTargets1280.png)和[宽屏魔法起手](Screenshots/SpellOpeningWide.png)。拖拽出牌可查看[小窗口部署](Screenshots/DeployPreview1280.png)、[小窗口选择场外英雄](Screenshots/DeployEventHero1280.png)与[宽屏魔法射线](Screenshots/SpellCasterWide.png)。截图来自本轮 macOS Player。另有[小窗口默认开局](Screenshots/DeckOpening1280.png)和[宽屏首次疲劳](Screenshots/DeckFatigueWide.png)。下列四张为 1440 × 900，另存了 [1280 × 720 英文双目标](Screenshots/CombatTargets1280.png) 和 [1920 × 1114 中文双目标](Screenshots/CombatTargetsWide.png)。

[调试布阵](Screenshots/CombatTest.png) · [英文双目标选择](Screenshots/CombatTargets.png) · [穿角预览](Screenshots/CombatMove.png) · [同死与遗响](Screenshots/CombatEchoes.png)

### 复跑方式

1. 在工程根执行 `./Tests/run.sh`。也可以把包含 `dotnet`、`sdk` 和 `packs` 的 .NET 8 SDK 目录作为第一个参数。
2. 编辑器中选择 **Mysterious Cards → Check Combat Test**。批处理的等价入口为 `-executeMethod CombatSceneChecks.Check -quit`。
3. 如需复跑 Player 验收，在空闲的 macOS 工程副本上运行以下命令。测试构建单独定义 `COMBAT_CHECKS`，只有传入专用输出参数后才自动操作和退出。不携带临时应用或完整机器日志入库。

```bash
unity=/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity
out=$(mktemp -d)
"$unity" -batchmode -projectPath "$PWD" -executeMethod CombatSceneChecks.Build \
  -combatBuildPath "$out/CombatCheck.app" -logFile "$out/build.log" -quit
for size in 1440x900 1280x720 1920x1114; do
  mkdir -p "$out/$size"
  "$out/CombatCheck.app/Contents/MacOS/Mysterious_Cards" -screen-fullscreen 0 \
    -screen-width "${size%x*}" -screen-height "${size#*x}" \
    -combatCheckOutput "$out/$size" -logFile "$out/$size/player.log"
done
```

### 排查记录与剩余风险

- 此前版本补测中有一次在开局技能无效瞄准检查时中断，同一构建复跑通过，未确定根因。随后将自动验收期间的输入限定为测试指针，并让模拟鼠标在重载界面后从棋盘移到语言按钮。保留原断言，本轮最终本机签名版在三个分辨率下均通过。只有显式指定验收输出目录才会启用这套模拟输入。
- [小窗口进场](Screenshots/HeroFirstEntry1280.png)与[宽屏瞄准](Screenshots/HeroReserveAimWide.png)均沿用当前画布缩放。场外行高度为 25 个逻辑像素，每列可点击整块色带。进场时已有单位的格子不会高亮。场外行的触屏命中体验尚未测试。

- 瞄准线从牌心出发，在牌面上方经过。沿同一列指向远处时，箭身可能短暂掠过中间牌的数字。小窗口会等比缩小，悬停可复核当前单位的数值。本轮使用标准矩形图集，未测试旋转或紧密打包。重复选择同一单位时，显示的序号数量受牌宽限制，操作浮层在目标较多时显示最近三个已选目标及当前目标。
- 本机可直接打开 `Builds/MysteriousCards-Controls.app` 试操作。同目录下的 `MysteriousCards-Controls.zip` 已通过压缩包完整性检查。该 Apple Silicon 构建采用本机临时签名，已通过签名检查，未做公证或发布。直接启动时不会运行自动检查。Builds 按工程现有设置由 Git 忽略。
- 首次 Player 的字体列表以本机不可用的 PingFang SC 开头，产生空白文字。改为枚举可用字体后再创建动态字体，重新截图确认两种语言显示。没有打包中文字体，缺少所列字体的设备仍需验证。测试手牌一排十张，拖动手牌时的说明区仍有六个能力位置，战区主动能力使用轮转选择。
- 早期运行检查在重新选择单位后立即按按钮，早于下一次绘制。另一次虚拟输入检查未稳定切换语言。已等待界面刷新，并在专用验收进程中允许后台测试窗口接收虚拟鼠标事件。三种尺寸复跑通过。对局仍使用项目的新输入系统。
- 复查发现合法悬停曾沿用上次的拒绝提示，已在合法预览时清除。主动能力的自动友军目标也改为经过同一个射线检查。状态显示逐层标注来源和剩余回合。新增了主动自动目标阻挡与距离回归。
- 一次临时编辑器探针在 Unity Search 初始化期间进入 Play，出现引擎 `SearchDatabase` 越界异常。延后探针启动后同设置复跑两次未复现。本轮隔离副本的编辑器日志仍有许可令牌刷新、usbmuxd 和硬件光栅化提示，场景检查、Play 会话与构建均正常结束。Player 提示未使用的景深及 Panini 后处理着色器被裁剪，测试相机已关闭后处理，实测棋盘与文字均可见。
- 原工程 URP 模板有 11 个未在本地 .meta 或包中匹配的旧 GUID，分布于 PC_Renderer 的旧探针资源和 DefaultVolumeProfile 未启用的子对象。保留旧模板，未据此删除资产。上述验证只覆盖本轮引用和运行路径。
- 旧 `EventHandler` 和未接入的玩家组件仍保留。新战斗链没有订阅它们。尚未导入或验证工程外旧卡资产。未来若有此类资产，应按盘点报告先做独立迁移。当前操作入口按本地测试授权，不含联网身份、去重或存档恢复。

## 后续

目前由 Inspector 配置测试牌组，尚未制作面向玩家的构筑、换牌与存档界面。本地双人共用屏幕，换回合直接展示下一方手牌。未加入联机、晋升、其他胜负条件或疲劳以外的空库规则。此次未改样卡平衡。
