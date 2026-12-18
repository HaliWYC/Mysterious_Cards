# 场景管理与人工调试

2026 年 12 月 14 日 · Mysterious_Cards · Unity 6000.6.0f1

**正常启动**　双击 [Boot.unity](../../Assets/Scenes/Boot.unity) 后按 Play。默认进入暮庭。右上角三线按钮打开[战斗菜单](Screenshots/BattleMenu.png)，查看最近四条结算、切换地图、重载界面或重开。右键、Esc 和右上角关闭按钮可以返回战场。右下角「退出游戏」在独立版调用 `Application.Quit()`，Editor 中只结束 Play。运行中的 Hierarchy 应有 Persistent、UI 和一张激活的战斗地图。

**联调**　打开 Boot，使用 **Mysterious Cards → Scenes → Open Debug Workspace**。编辑时会同时打开 Boot、Persistent、UI 和一张地图，激活 Boot。重复执行只补齐缺少的场景。若已打开青庭则沿用青庭。菜单不保存、关闭或覆盖其他已打开的场景。请避免在同一工作区额外运行带相机或 EventSystem 的示例场景。

如果 Unity 仍显示重构前的单场景层级，先保留自己的未保存修改，再从磁盘重新打开 Boot。原 CombatTest 的场景 GUID 沿用，文件内容已改成青庭地图。

![默认开局的双方资源、手牌和空战区](Screenshots/DeckOpening.png)

## 要改什么，去哪里找

| 目标 | 在 Unity 中的位置 | 数据与脚本 |
|---|---|---|
| 改默认战斗地图、查看加载状态 | [Persistent](../../Assets/Scenes/Persistent.unity) → #Manager → TransitionManager。Maps 第一项为默认地图。Play 时可切图、重载 UI、重置测试 | [TransitionManager.cs](../../Assets/Scripts/Manager/TransitionManager.cs) |
| 看双方回合和资源、确认相机 | Persistent → #Manager → CombatManager。Main Camera 和 Directional Light 在同场景 | [CombatManager.cs](../../Assets/Scripts/Manager/CombatManager.cs) 持有一局数据、选中对象、手牌实例、施法者、目标槽和结算记录 |
| 调金镑、灵性、先手、容量和初始位置 | **Scenes → Select Combat Setup**。预览按入场顺序编号，悬停看阵营和坐标，点格定位卡牌 | [CombatSetup.asset](../../Assets/GameData/Combat/CombatSetup.asset) 由两图共用。placement 直接引用卡牌，ownerId 0 为 P1，1 为 P2 |
| 调试拖拽 | 悬停手牌 0.45 秒查看详情，按下即收起。拖出后只提示落点或目标，左侧保留日志图标。按 Esc 或右键取消 | [CombatUI](../../Assets/Scripts/UI/Combat/CombatUI.cs) 区分单击与拖动。[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 的 PlayingCopy、Legal 和 TargetCells 分别表示手牌、合法落点与已选目标。UI 场景的 Confirm 保留引用并停用 |
| 试危机占卜 | CombatSetup → Shuffle 和 Fixed Seed 开启，设为 9388190 并重置。双方起手都有危机占卜、斥候、秘术师和黄水晶吊坠 | [卡牌](../../Assets/GameData/Cards/TestDangerDivination.asset)内配置费用、友方目标和 SecondAlly 启示，[效果资产](../../Assets/GameData/Effects/TestPredictHarm.asset)内配置命中护甲。[实测步骤](DEVELOPMENT_REPORT.md#危机占卜与临时移动力) |
| 按牌名筛选占卜牌 | 选中单位或法术资产，中文牌名含「占卜」时勾选「占卜牌」。改名后同步更新此项 | 本地与联机都读取 CardDefinition.IsDivination，场景检查会核对中文牌名。只按牌名归类，接待员等单位不会因此触发占卜结算 |
| 试启示 | CombatSetup → Shuffle 和 Fixed Seed 开启，设为 24941322 并重置 | 双方起手都有卜杖寻物、解梦人、金镑占卜和黄水晶吊坠 |
| 试应验 | CombatSetup → Shuffle 和 Fixed Seed 开启，设为 11397927 并重置。双方起手都有三种应验单位和斥候 | 在单位的能力条目引用[应验模板](../../Assets/GameData/Ability/Fulfillment.asset)。抽牌和临时金镑选 Owner 目标槽，给自身加甲选 Self。见[应验测试](DEVELOPMENT_REPORT.md#占卜家的应验) |
| 试火弹术 | CombatSetup → Shuffle 开启，勾选 Fixed Seed，用 10512833 重置。双方起手都有火弹术、斥候、雾行者和隐秘帷幕 | [火弹术](../../Assets/GameData/Cards/TestFireball.asset)配置费用、描述和立绘。[火焰](../../Assets/GameData/Effects/TestFire.asset)配置每次伤害、每方持续回合数和半径。[实测步骤](DEVELOPMENT_REPORT.md#火弹术与燃烧地格) |
| 试渗透和隐匿 | CombatSetup → Shuffle 开启，勾选 Fixed Seed，使用 20395294 重置。双方起手都有雾行者、隐秘帷幕、斥候和秘术师 | 在[雾行者](../../Assets/GameData/Cards/TestMistwalker.asset)的「部署与共鸣」中切换「渗透」。[隐匿 1 回合](../../Assets/GameData/Effects/TestStealth1.asset)和[隐匿 2 回合](../../Assets/GameData/Effects/TestStealth2.asset)可在效果槽复用。[实测步骤](DEVELOPMENT_REPORT.md#渗透与隐匿) |
| 快速拿到月露、占卜、雾幕 | CombatSetup → Shuffle 开启，勾选 Fixed Seed，设为 14468934 后重置。关闭 Fixed Seed 再重置恢复随机牌序 | 双方起手都含这三张魔法和斥候。[受击、破盾与治疗流程](DEVELOPMENT_REPORT.md#月露占卜和雾幕) |
| 调整护罩 | 打开 [MistShield 材质](../../Assets/Art/Combat/MistShield.mat)，通过 Mist、Film opacity 和 Rim opacity 调整底色、中央透明薄膜和边沿反光 | CombatSetup 的 Shield Material 同时用于战场卡牌、英雄头像和放大预览。护罩状态属于本局单位 |
| 配置自带守望 | 在 Project 选任意一张单位卡，如[守卫](../../Assets/GameData/Cards/TestGuard.asset) → 自带关键词 → 添加关键词 → [守望](../../Assets/GameData/Keywords/守望.asset)。点该行「移除」解除绑定 | 保护同排左右各一格和身后相邻三格的友军。身后朝向守卫所属方英雄行，场外英雄按入口分别判断。守望者之间不互保。隐匿时暂停，休眠时生效。 |
| 战斗中增减守望 | Card Abilities → 具体能力 → Effects → Effect 引用[赋予守望](../../Assets/GameData/Effects/赋予守望.asset)或[移除守望](../../Assets/GameData/Effects/移除守望.asset) | 单体友方效果可将 Targets 第一个槽设为 Ally，Target Index 填 0。保存后重开，联机需重新导出配置并建房。Play 时在 UnitView 查看当前单位的守望状态。 |
| 调整共鸣 | [斥候](../../Assets/GameData/Cards/TestScout.asset) → 部署与共鸣 → 共鸣获取规则、共鸣上限。Card Abilities → resonance → 共鸣消耗、效果 | [ChargeOnPlay](../../Assets/GameData/Ability/ChargeOnPlay.asset) 决定何时加点。Play 中选择 UnitView 可查看余额。[配置与复测](DEVELOPMENT_REPORT.md#斥候与共鸣) |
| 调试魔法 | [TestWard](../../Assets/GameData/Cards/TestWard.asset) 使用 Ally，直接拖给友方。需要施法者时在事件牌上勾选 Requires Caster，配置 Spell Range | 先拖给己方战区内可行动者，再点目标。查看 SpellCaster 和 Preview 的 blocker。多目标和自动施放见[配置说明](DEVELOPMENT_REPORT.md#拖拽出牌与魔法配置) |
| 编辑两副牌 | [P1 牌组](../../Assets/GameData/Decks/TestDeckP1.asset) 和 [P2 牌组](../../Assets/GameData/Decks/TestDeckP2.asset) 的 Entries 分别填写 Card 和 Count。开局预览显示两副牌的种类及张数 | [DeckData_SO.cs](../../Assets/Scripts/Cards/Data/DeckData_SO.cs) 检查牌组引用必须来自同一份 Cards 卡表。默认双方开局各 36 张，18 种各 2 张。晋升小丑时洗入 CombatSetup 的 Clown Deck，默认 12 张。自组套牌按各自实际选入的备牌结算，最多 12 张，衍生牌不参与构筑 |
| 重现牌序和回合 | CombatManager Inspector 记录本局种子、各方己方回合数、资源、弃牌和疲劳。复制种子到 CombatSetup → Seed，勾选 Fixed Seed，保持 Shuffle 开启，再重新开局 | [DeckRules.cs](../../Assets/Scripts/Combat/Logic/DeckRules.cs) 独立洗牌。[PlayerState.cs](../../Assets/Scripts/Combat/Logic/PlayerState.cs) 记录每方牌序、手牌和资源。关闭 Shuffle 时按 Entries 顺序抽取。开启 Use Placement 才加载原有十人布阵 |
| 查英雄起点和属性 | **Scenes → Select Combat Setup**，H1、H2 可悬停看英雄编号和场外列 | p1Hero 和 p2Hero 配置生命、攻击和护甲。双方在场外开局，首次进场自选己方后排空格。两位英雄按序列 9 登记，不在可打出卡表内。修改将在重置测试局后生效 |
| 查英雄进退场 | 拖下方头像到己方后排，或从己方后排拖英雄到场外行。Inspector 查看英雄实例和 ReturnCell | [CombatOrders](../../Assets/Scripts/UI/Combat/CombatOrders.cs) 处理头像输入。[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 的 BeginHeroEntry 和 BeginWithdrawal 预检候选格，后者只在本次拖动中提供己方七个退场入口。旧场景里的进退场按钮保留引用并隐藏 |
| 查能力选择 | 未选中时右键点己方秘术师，左键确认能力和目标，滚轮、左右箭头或横向拖动轮换 | [AbilityCarousel](../../Assets/Scripts/Combat/View/AbilityCarousel.cs) 按主动能力总数布局。PreviewAbility 检查费用、行动及选取范围。只有提交合法目标或发动免选目标能力才结算 |
| 查伤害和状态反馈 | CombatSetup → Combat Symbols 控制两张地图的[共用图集](../../Assets/Art/Combat/CombatSymbols.png)。用菜单「跳过反馈」清除当前动画 | [CombatFeedback](../../Assets/Scripts/Combat/View/CombatFeedback.cs) 按单位汇总一次成功结算的事件，只绘制数值并给牌面立绘短暂染色。动作名和技能名见左侧战斗日志。图案切片位置见 [CombatSymbols](../../Assets/Scripts/Combat/View/CombatSymbols.cs)。[实机示例](Screenshots/FXShot.png) |
| 查战斗日志 | 在左侧图标列悬停查看行动，滚动回看。菜单中保留详细结算事件 | [BattleJournal](../../Assets/Scripts/Combat/View/BattleJournal.cs) 属于 CombatManager，每次成功执行最多追加一项。切图、换语言与重载 UI 保留本局记录，重开时清空 |
| 查终局与剩余生命 | Play 中查看 CombatManager 或当前 CombatScene 的 Inspector。UI 场景下 Battlefield → Battle Menu → Gilt → Session → Player 1 / Player 2 → Hero Health Track | [BattleResolution](../../Assets/Scripts/Combat/Logic/BattleResolution.cs) 判定死亡与结果，[PlayerHud](../../Assets/Scripts/UI/Layout/PlayerHud.cs) 显示双方状态。Battlefield → Review Result 在终局启用 |
| 调棋盘外观 | [Combat](../../Assets/Scenes/Combat.unity) 暮庭或 [CombatTest](../../Assets/Scenes/CombatTest.unity) 青庭 → CombatScene。开启 Scene 窗口 Gizmos 看布局、单位位置和编号 | [CombatScene.cs](../../Assets/Scripts/Combat/CombatScene.cs) 的 Board Artwork 配底图，Court Shader 配地面材质，Mote Shader 配环境粒子。Bubbles 控制气泡与星火。Cell Size 配世界格宽与深，Upper、Common、Lower 为区域颜色，Board Shader 用于箭身与牌底。战区 7 行 7 列，另有 2 行玩家位 |
| 查当前角色状态 | Play 中选 **Scenes → Select Combat Scene**，点 Inspector 的场上单位。也可展开 Units → P1 或 P2，按实例 ID 与坐标找单位 | [UnitView](../../Assets/Scripts/Combat/View/UnitView.cs) 显示生命、攻击、护甲、移动与攻击剩余次数、能力使用次数、状态来源及剩余回合。Pool 下是回收的显示对象 |
| 调玩家信息 | [UI](../../Assets/Scenes/UI.unity) → @Main Canvas → Battlefield → Battle Menu → Gilt → Session → Player 1 或 Player 2 → Hand and Deck | [PlayerHud.cs](../../Assets/Scripts/UI/Layout/PlayerHud.cs) 绑定当前金镑、灵性与上限、手牌数、牌库余量。三张卡背是图标，实际数量看右侧数字 |
| 调实际手牌 | Battlefield → Hand Fan → Hand Slot 1 至 10 和 Empty Hand。牌背在 @Main Canvas → CombatHud → Card Back | [HandFan.cs](../../Assets/Scripts/Combat/View/HandFan.cs) 控制牌位、旋转、命中与悬停。对手牌背只读取数量。左侧角落的玩家摘要和右侧牌库见 [TableDisplay.cs](../../Assets/Scripts/Combat/View/TableDisplay.cs) |
| 改按钮、日志、选择区 | Battlefield 下的 Selected Unit、Action Hint、Battle Menu 与 Toggle Menu | [CombatHud.cs](../../Assets/Scripts/UI/Layout/CombatHud.cs) 引用控件，[CombatUI.cs](../../Assets/Scripts/UI/Combat/CombatUI.cs) 处理交互，[CombatText.cs](../../Assets/Scripts/UI/Combat/CombatText.cs) 读取六张语言表 |
| 查键盘路线 | 左键选己方角色，依次按 W、D，看两段预览。按 A 回退。右键取消，空格提交 | [CombatOrders.cs](../../Assets/Scripts/UI/Combat/CombatOrders.cs) 的 DiagonalDelay 控制双键合并窗口，按 ViewerId 转换方向。CombatManager 的 PlannedPath 和 PathError 分别显示已规划的格子和失败原因。[两方输入测试](../../Assets/Tests/CombatControlsChecks.cs) |
| 查移动路线与拖拽接敌 | Play 中从己方单位拖到红框敌人。浮层显示逐格路径和攻击对象。也可左键选己方角色再点敌人普攻 | [BoardState.cs](../../Assets/Scripts/Combat/Logic/BoardState.cs) 查找路径，CombatManager 的 `PreviewCells` 缓存指令，`SelectCell` 处理点击，`DropOnCell` 处理拖放。[BattleRules.cs](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 提交前复核路径与行动次数 |
| 查拖拽和施法箭头 | 当前 Combat 地图的棋盘根节点 → Board → Target Arrow → Ribbon。按住拖向敌方单位，或点技能后移入棋盘，在 Inspector 看两层 LineRenderer | [AimCurve.cs](../../Assets/Scripts/Combat/View/AimCurve.cs) 计算牌心之间的飞行高度与投影，[TargetArrow.cs](../../Assets/Scripts/Combat/View/TargetArrow.cs) 负责投影、颜色和线宽，[BoardOverlay.cs](../../Assets/Scripts/Combat/View/BoardOverlay.cs) 绘制牌心箭尖、起点和牌顶序号 |
| 查多目标顺序 | 使用汲取选中敌军后指向友军。浮层的 [1] 为已选敌人，[2] 为当前预览。切图时 [1] 保留，取消时清空 | CombatManager 的 `TargetCells` 按手选次序保存格号，`Chosen` 只负责高亮。界面的 `ShowTargets` 同时列出技能、序号与单位 ID |
| 调悬停详情 | [CombatUI.cs](../../Assets/Scripts/UI/Combat/CombatUI.cs) 的 TooltipDelay 控制等待秒数，默认 0.45。悬停不触发选择 | [UnitTooltip.cs](../../Assets/Scripts/Combat/View/UnitTooltip.cs) 读取本局单位数据，复用棋盘卡图和语言表。BoardGeometry.ContainsCard 检查实际牌面，技能按钮仍由原操作面板管理 |
| 预览竖版卡图 | [GameData/Cards](../../Assets/GameData/Cards) → 测试卡 → Artwork。指定矩形 Sprite 后进入 Play，英雄图在 CombatSetup → 英雄立绘 | [CardPortrait.cs](../../Assets/Scripts/Combat/View/CardPortrait.cs) 按显示比例裁切图集，[BoardCard.cs](../../Assets/Scripts/Combat/View/BoardCard.cs) 负责地砖上的卡图、左下攻击、右下生命和生命上方的护甲。护甲为零时隐藏蓝盾和数字。未指定图片时保留深色底和可见数值。名称见悬停详情 |
| 改卡和能力 | [GameData/Cards](../../Assets/GameData/Cards)、[Ability](../../Assets/GameData/Ability)、[Effects](../../Assets/GameData/Effects) | 保留原资产及 .meta。运行数据已移出 Tests。结算在 [Combat/Logic](../../Assets/Scripts/Combat/Logic)，表现与对象池在 [Combat/View](../../Assets/Scripts/Combat/View) |

**Mysterious Cards → Scenes** 还提供 Select Transition Manager、Select Combat Manager 和 Select UI。选中地图后，从 Inspector 展开 Setup 即可找到本图引用。Inspector 中的资源与单位信息来自当前对局，修改开局资产会影响之后新开的对局。不要靠改 Pool 对象保存角色信息。

## 生命周期与扩展

1. [StartGame](../../Assets/Scripts/Transition/Logic/StartGame.cs) 从 Boot 补齐 Persistent。从 UI 或战斗地图直接 Play 也会走补齐入口。编辑时已经打开的场景复用。Persistent 内的两个管理器处于同一个真实父节点下。
2. TransitionManager 加载 UI 与目标地图，CombatManager 只在开局时构建定义和对局。地图接到本局后成为 Active Scene，Boot 退出。常驻依靠一直保留 Persistent，业务对象没有移入 DontDestroyOnLoad。主相机仅一台，输入事件系统仅在 UI。
3. 点击 **切换地图** 后，先禁止重复切换和界面操作。新地图以 Additive 打开，验证 setup 后绑定同一个 BattleRules 和同一批 UnitState。创建的格子与单位归属新地图，切换激活场景后按旧地图句柄清理视图并卸载旧图。UI 和管理器常驻。换图不会触发开局、回合刷新或重复结算。瞬时飘字随旧视图清理。
4. **重载界面** 单独卸载 UI，再加载并绑定控件与事件系统。保留地图、语言、状态和日志。切换时清除按压，仍在拖动的手牌回到手中，松开旧拖拽不会出牌。已松手选定的施法者、魔法目标与技能目标由 Persistent 保管，下一目标在当前棋盘重新瞄准。**重置** 才会在当前地图重新开局。每次退出再进 Play 也重新开局。
5. 需要增加地图时，复制已有地图，保留同一个 Setup、Board 和 Units，调整格子长宽、配色和[地图底图](COURT_ART.md)，给 mapKey 增加双语 GameTerms 条目。把场景加进启用的 Build Settings，再拖到 Persistent 的 Maps 列表。列表存场景路径，移动或改名后需重新指定。Boot、Persistent 和 UI 路径集中在 [GameScenes.cs](../../Assets/Scripts/Transition/Logic/GameScenes.cs)。新增地图还需补充构建验收列表和相应验证用例。
6. CanvasScaler 使用 1440 × 900 和 Expand。主相机俯角固定 45°，地面等比铺满窗口。换回合时相机绕棋盘中心转 180°，己方阵地和场外入口始终在下方。下方一排最多十张手牌，静息时显示插图和居中的费用数字。卡牌资产的 Base Cost 决定左上金镑与右上灵性，主动技能的消耗单独配置。悬停时整排升起，拖牌时收回。松手或选定最后一个目标时按手牌编号校验和扣费。
7. 在已部署的单位或英雄上停留 0.45 秒显示[悬停详情](Screenshots/Tooltip.png)，换牌重新计时，移开或按下鼠标时关闭。按住 Shift，左侧显示[卡图与实时数值](Screenshots/DepthShift.png)。单位和英雄每回合可移动一次，另有一次普攻或常规主动技能。占卜和共鸣单独结算。靴子、剑、紫星分别提示移动、普攻和主动技能，睡眠时显示 Zz。左键先选己方角色，再点空格移动或点敌人攻击。也可以直接拖动。选中后 WASD 逐格规划，空格提交。移动、普攻、拖动或普通施法结束后，检查 Selected 和 Mode 都为空，再右键应直接打开技能。右键先取消当前选择，空闲时右键点己方角色打开[能力选择](Screenshots/AbilityChoice.png)，天生单技能直接进入施法流程。[查看各行动状态](Screenshots/CompactActions.png) · [瞄准目标](Screenshots/DepthAim.png)
8. 让已苏醒的斥候积攒至少 2 点共鸣，确保射程内有可连续命中的敌军。右键点斥候，左键点高亮目标。第一击结算后应继续瞄准，余额减少 1 点。再点同一目标或另一名高亮敌军，检查每次命中只结算一次。右键或 Esc 退出时不再扣点。点数耗尽或没有合法目标时应自动退出。
9. 检查守望者的金色堡垒是否居中跨在牌框上沿，框内外各占一半。上下紧邻时，城垛可以接触邻牌底框中央，不能遮住邻牌立绘或数值。分别悬停守望者和受保护者，确认相关牌框及实际受保护的场外入口同时亮起。瞄准法术或共鸣时关联高亮应消失。守望者隐匿后堡垒应消失。

### 英雄与结果复查

[开局](Screenshots/DeckOpening.png)将左下角头像拖到己方后排空格，P2 对应[第 6 行](Screenshots/HeroFirstEntry.png)，P1 对应第 0 行。从己方最后一排将英雄拖到[己方场外行](Screenshots/HeroWithdrawDrag.png)可退场。下次从头像拖回[退场原格](Screenshots/HeroReturnDrag.png)。[原格已占](Screenshots/HeroReturnBlocked.png)时需先腾空。每次进退都要求英雄本回合尚未行动，并用完其本回合所有行动。

**排查瞄准**　查看 [BoardState](../../Assets/Scripts/Combat/Logic/BoardState.cs) 的 `Reserve(ownerId, column)` 与 `TargetAt`。场外入口有 14 个，始终不进入 49 个战区格，也不会生成独立卡牌。指令中 `Targets` 保存实例编号，`TargetCells` 对应玩家指定的每一列。场外按虚拟行 −1 与 7 判断射程、射线及走近终点，近战不反击。[斜射被挡](Screenshots/HeroReserveBlocked.png)时不能改用同一英雄的其他入口。[双目标预览](Screenshots/HeroReserveLink.png)可中途切图、重载界面。英雄受伤和状态计时继续作用于原实例。

任一英雄死亡时，当前死亡批次结束便锁定胜负，双方英雄同步死亡则平局。右侧 **查看棋盘** 只读复盘，切换地图和重载界面保留结果。右侧 **再来一局** 才会创建新的开局英雄。[获胜](Screenshots/HeroResult.png) · [平局](Screenshots/HeroDraw.png) · [完整复现步骤](DEVELOPMENT_REPORT.md)

### 复查换手与投影

1. 启用 Use Placement 重开，让 P2 的左翼斥候从 (5,0) 走到 (4,1)。对照[换手前](Screenshots/ViewP2.png)和[换手后](Screenshots/ViewP1.png)，同一斥候会从左侧转到右侧。P1 屏幕从左到右对应逻辑列 6 到 0。菜单中的结算明细和 Inspector 始终显示原坐标。
2. 在 Persistent 的 Main Camera 检查俯角 45°，P2 的水平朝向为 0°，P1 为 180°。地图切换和界面重载都沿用当前回合的朝向。场外七列入口也随之换边。选择技能后可用己方王冠两侧的宝石检查吸附与遮挡。
3. [BoardGeometry](../../Assets/Scripts/Combat/View/BoardGeometry.cs) 在 Play 时将主相机切到 45° 透视投影。CombatScene 的 Cell Size 控制格宽和平均纵深，运行时按玩家视角分配各排纵深。每端留 32 个逻辑单位给场外英雄行。在 1440 × 900 窗口，最近排卡牌约 88 × 122，最远排约 68 × 90。换手后，[四角的卡牌](Screenshots/RanksP1.png)应贴合格子，靠近当前玩家的两排稍微加高。Scene 编辑预览以 P2 为准。Play 时在地图的 Board → Board → Row 下查看地砖，在 Units → P1 或 P2 → 单位 → Card Surface 下查看世界空间画布。
   在右下角试放单位，部署后换边检查同一张牌。按住时由 HandFan 和 CardPortrait 画出带双费用的浮牌，BoardView.HeldBounds 记录牌面范围。BoardView.LandingCell 为 -1 时没有落点，合法空格则显示金色地砖和牌面四角。实战状态和视图池只在松手成功后改变。四角示例由 CombatPlayChecks 临时布阵，默认场景没有预放四角单位。
4. 在底部[展开手牌](Screenshots/HandExpandedP2.png)，停在同一张牌上 0.45 秒检查[浮层](Screenshots/HandTooltipUnit.png)。两张同名牌相互切换时重新计时。将一张可用牌向上拖出，检查[手牌回缩并变暗](Screenshots/HandSelection.png)。此时可直接瞄准己方场外英雄，右键取消或松手后牌堆恢复清晰。普通单击场外英雄时，先让指针离开升起的扇面。

### 快速复查一次换图

固定 P2 先手，连续结束两个回合。第 3 回合 P2 有 2 金镑、6 张手牌、42 张牌库。把一张单位牌拖到高亮的空格松手，再切换地图并重载界面。检查剩余 5 张、只扣一次费用、牌库仍为 42 张。第 5 回合 P2 应有 3 金镑、6 张手牌、41 张牌库。若想保证起手有斥候，可以在测试开始前使用上面的固定种子。

在开局配置启用 Use Placement，关闭随机先手并设为 P2 先手后重开。先手将 (5,2) 斥候移到 (4,2)，将 (6,3) 秘术师移到 (5,2)，结束回合。后手把 (1,3) 斥候移到 (2,2)，悬停 (1,1) 守卫时斥候不应亮起。将守卫移到 (2,1)，此时悬停守卫应点亮斥候。结束回合后，先手斥候走近普攻 (2,2) 会被守望阻止，秘术师仍可对该目标施放「虚弱」。切换地图、重载界面后守望保护、虚弱和灵性应保留。更多案例见[回归测试说明](DEVELOPMENT_REPORT.md)。

[暮庭对局画面](Screenshots/CombatMap.png) · [青庭同局画面](Screenshots/CombatTestMap.png) · [1280 × 720 双目标选择](Screenshots/CombatTargets1280.png)

## 太虚道藏录对照

对照本机 TaiXuDaoCangLu 工作区版本 baebeca。读取脚本、场景、Build Settings、Addressables 分组、Unity 保存的场景组合及窗口布局。在隔离副本用 Unity 6000.4.8f1 打开场景，遍历层级、序列化组件与资源引用。再进 Play 触发工程自己的传送事件，观察当前激活场景和所有已加载场景。原工程未写入。参考项目中有编辑时就会写地图数据的脚本，隔离副本也避免影响原始数据。

| 场景 | 根节点 / 对象数 | 在 Unity 中观察到的分工 |
|---|---|---|
| Boot | 1 / 1 | StartGame 指向 Persistent 及 UI |
| Persistent | 17 / 18 | Main Camera、CinemachineCamera、GameManager、TransitionManager、GridMapManager、CombatManager、对象池和玩家。#Manager 与 ///Player 用于分隔同级对象 |
| UI | 3 / 376 | @Main Canvas 参考分辨率 3840 × 2160，含战斗、时间和背包界面。另设 EventSystem 与 Fade Canvas |
| Forest | 6 / 32 | Tilemap 分层、GridProperty、角色生成配置、传送到 House 的入口 |
| House | 4 / 27 | 独立网格、角色生成配置和返回 Forest 的入口 |
| Template | 1 / 24 | 地图模板 |

六个场景遍历时均无丢失脚本。StartGame 通过 Addressables 进入 Persistent 并叠加 UI。TransitionManager 首次加载 Forest。传送事件触发离场、卸载、叠加加载、设置 Active 和到达通知。实测 **Forest → House → Forest**，两次中间状态只剩 Persistent 和 UI。没有模拟角色走入传送点。

保存的工作区中 Boot 激活，Persistent 与 UI 已加载，Forest 和 House 在 Hierarchy 中保留为未加载。保存的窗口布局为左上 Scene/Game、左下 Console、中间上方 Hierarchy 和下方 Project、右侧 Inspector。卡牌工程提供菜单打开联调组合，直接显示一张地图的 Gizmos。窗口停靠与个人 UserSettings 保留原样。

本项目采用内置 SceneManager 加载已登记的本地场景，现有本地化及 Addressables 设置保留。参考工程的层级分隔在此改为可折叠父节点。切换按已登记的战斗场景操作，即使调试时手动将 UI 设为 Active，也能保留 UI。没有移植参考工程的插件、地图、角色或玩法系统。

## 已执行验证与边界

| 检查 | 实测结果 |
|---|---|
| [月露、占卜、雾幕](Verification/SupportSpells.txt) | 129 项规则测试、12 次 Play、两个分辨率下的实机拖拽测试通过。见[操作流程和可复用效果](DEVELOPMENT_REPORT.md#月露占卜和雾幕) |
| [太虚场景探测与实际传送记录](Verification/TaiXu.txt) | 6 个场景均能打开，传送往返成功 |
| [工程与资产比对](Verification/Assets.txt) | 保留 202 个已有 GUID 和对应的 .meta，新增 1 个测试脚本 GUID。中英文 GameTerms 各追加 7 个条目。原卡图、场景、玩法配置与项目设置未变。 |
| [规则回归](Verification/Rules.txt) | 117/117。包含 13 项魔法与施法者、 18 项牌组与资源、15 项场外选列、进退场、原格占用和状态延续测试。含等步直线优先、左右镜像、绕障、走近后互伤、提交前阻挡复核。保留八方向、允许穿角、敌友挡移动、主动技能射线和资源校验，新增双远程残局与攻移穿插验证，以及之前确认的治疗、上限、失效目标和同死测试顺序 |
| [12 月 14 日悬停与解除选中](Verification/Hover.txt) | 5 场景和 12 次 Play 进出通过。三个尺寸各 1,200 条断言，覆盖双视角、同名手牌、取消拖拽、连续施法与键盘确认。Windows 只做构建和包校验 |
| [12 月 13 日 Unity 与 Player 记录](Verification/Unity.txt) | 5 场景验收和 macOS 构建通过。5 个单场景加 1 个工作区各进出 Play 两次，共 12 次换图、12 次重载界面及 12 次编辑现场恢复。三种分辨率各 1,168 条断言通过，含重复检查 |
| [输入与连续性](Verification/Controls.txt) | 虚拟鼠标和键盘通过 Input System 检查手牌拖放、点选移动与攻击、双视角键盘选路、日志悬停和右键选技。按住手牌时切图或重载会取消这次拖放。重新拖放仍可打出同一副本。多目标魔法和汲取已选的第一个目标在重载 UI 或换图测试中保留，最后一选才扣费。另检查切换期间再次请求被拒绝、唯一相机与事件系统、对象池归属 |

验证使用与交付脚本和场景一致的隔离副本，未接管用户正在编辑的 Unity 窗口。自动化覆盖场景菜单和运行逻辑，未逐项手动拖拽或点击 Inspector。未进行真人长局、外部自定义场景任意卸载、其他平台、存档恢复或联机测试。两张地图的主题、环境粒子、配色与地砖尺寸各自配置，两图共用更新后的 49 个规则格，场外 14 个入口仅在对应英雄位于场外时可选。macOS Player 报告未启用的景深及 Panini 后处理着色器被裁剪，主相机关闭后处理。中文测试文字仍依赖系统字体。

在空闲的工程副本根目录复跑多场景回归。该入口自动退出 Unity，命令无需加 `-quit`。

```bash
unity=/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity
"$unity" -batchmode -projectPath "$PWD" -executeMethod CombatSessionChecks.Begin \
  -logFile "$TMPDIR/MysteriousCardsSessions.log"
```

编辑器菜单 **Mysterious Cards → Check Combat Test** 可以只检查磁盘上的场景资产。完整检查流程、规则说明与 macOS Player 构建命令见[开发报告](DEVELOPMENT_REPORT.md)。
