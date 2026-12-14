# Mysterious_Cards
A multiplayer cards game bases on the novel Lord of Mystery

## Unity 调试

使用 Unity 6000.6.0f1，打开 [Boot](Assets/Scenes/Boot.unity) 后按 Play。联调时用 **Mysterious Cards → Scenes → Open Debug Workspace** 同时打开启动、管理器、UI 与战斗地图。右上角三线菜单可切换地图、重载界面、查看结算记录和重开对局。

**45° 俯视战场**　默认是[暮庭观星台](Docs/Development/Screenshots/TableDusk.png)，从[战斗菜单](Docs/Development/Screenshots/BattleMenu.png)点 **切换地图** 进入[青庭海底工坊](Docs/Development/Screenshots/TableMist.png)。两张地图共享本局，49 块地砖和牌片由同一台透视相机拍摄。各排按相机距离调整纵深，远近卡图保持相同比例。点选、部署、拖拽与射线均按透视落格。珊瑚色牌边代表 P1，青绿色代表 P2。可以在 CombatSetup 开启 Use Placement，重开后直接查看十名单位。[美术资产和原始提示词](Docs/Development/COURT_ART.md)

[四角布阵 · P1](Docs/Development/Screenshots/PerspectiveCardsP1.png) · [换边 · P2](Docs/Development/Screenshots/PerspectiveCardsP2.png) · [右下角试放](Docs/Development/Screenshots/PerspectiveDeploy.png) · [边列瞄准](Docs/Development/Screenshots/PerspectiveAimEdge.png)。这些实机截图来自自动验收的临时布阵。

**悬停查看**　把鼠标停在战区单位或已进场英雄的牌面上约 0.45 秒，会出现[角色详情](Docs/Development/Screenshots/Tooltip.png)。可查看数值、行动余量、技能目标与消耗，以及[标记来源和剩余回合](Docs/Development/Screenshots/TooltipStatus.png)。无需点击，原来的选中单位和指令保持不变。换牌重新计时，离开牌面或拖动立即关闭。

**夜巡角色**　[当前实机](Docs/Development/Screenshots/CombatTest.png) · [上版对照](Docs/Development/Screenshots/PortraitsFirst.png) · [四人原画](Assets/Art/Cards/VigilPortraits.png)。按住 Shift 并悬停棋盘单位，左侧可放大查看。

**诊断临时内存警告**　正常开局仍用 Hub。若要跟踪 JobTempAlloc，保存关闭本项目后双击 [DiagnoseEditor.command](Tests/DiagnoseEditor.command)。[测试范围与日志位置](Docs/Development/DEVELOPMENT_REPORT.md#夜巡立绘和临时内存警告)

**第一局**　默认只有两位场外英雄。P2 先手，双方各洗 26 张牌、起手 4 张。P2 在首回合多抽 1 张，下方能看到 5 张手牌。本地换手后相机转到对面，当前玩家的阵地、场外英雄和手牌始终在下方，上方只露出对手牌背。[同一局 P2 视角](Docs/Development/Screenshots/ViewP2.png) · [切换到 P1](Docs/Development/Screenshots/ViewP1.png)。左侧角落跟随手牌显示资源，右侧角落显示手牌数和剩余牌库。[满手十张](Docs/Development/Screenshots/DeckFull.png)时也能看到左上金色菱形内的金镑和右上青色圆环内的灵性。两者都是一次性出牌费用，落地后只保留攻击、生命和护甲。移入后整排升起，[悬停的牌](Docs/Development/Screenshots/HandFan.png)显示名称、费用、数值和说明，移开或开始拖拽就收起。拖牌时其他手牌变暗、柔焦，松手或取消后恢复清晰。

**拖拽出牌**　从下方按住手牌拖到棋盘。守卫、斥候部署在己方前排，秘术师部署在后排。单位牌始终浮在指针旁。青色表示可部署，金色格的四角和中心菱形标出松手后的落点。把「庇护」拖给一名己方单位或己方场外行任一宝石或王冠，松手给该角色加 3 点护甲。单击手牌不会出牌。松在非法位置、拖回手牌、按 Esc 或右键均不扣牌或费用。

[浮牌与落点](Docs/Development/Screenshots/DualCostDrag.png) · [双费用测试说明](Docs/Development/DEVELOPMENT_REPORT.md#本轮实机检查) · [部署预览](Docs/Development/Screenshots/DeployPreview.png) · [松手后](Docs/Development/Screenshots/DeployReleased.png) · [指定友军](Docs/Development/Screenshots/DeployEvent.png) · [指定场外英雄](Docs/Development/Screenshots/DeployEventHero.png) · [配置多目标和施法者](Docs/Development/DEVELOPMENT_REPORT.md#拖拽出牌与魔法配置)

**试三种新魔法**　每张消耗 1 金镑。默认随机洗牌。想直接体验时，在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 保持 Shuffle 开启，勾选 Fixed Seed，使用预填的 68020，重置对局。双方[起手](Docs/Development/Screenshots/SpellOpening.png)都会有斥候和三种新魔法。取消勾选后重置即可恢复随机牌序。

1. P2 将斥候部署到 (5,3)，结束回合。P1 的斥候部署到 (1,3)，结束回合。
2. P2 将[导引术](Docs/Development/Screenshots/SpellCaster.png)拖给己方斥候，再点对方斥候。射程 4，造成 3 点伤害。
3. 同一回合，将[双生契](Docs/Development/Screenshots/SpellTargets.png)拖到 P1 场外王冠，再点 P2 斥候。P1 英雄受到 3 点伤害，P2 斥候获得 2 护甲。结束回合。
4. P1 把[星幕](Docs/Development/Screenshots/SpellArea.png)拖进战区松开。首位存活友军获得 2 护甲，默认开局中为己方英雄。

**回合结算**　每个己方回合开始时，金镑上限从 1 逐回合增长至 10 并回满。灵性以 6 点开局，每次恢复 2，最多 6。然后抽 1 张，手牌已满 10 张时只弃置新牌。空库再抽会直接扣英雄生命，双方各自从 1 点起每次递增 1，护甲不变。

[默认开局](Docs/Development/Screenshots/DeckOpening.png) · [悬停手牌](Docs/Development/Screenshots/HandFan.png) · [满手弃置](Docs/Development/Screenshots/DeckOverflow.png) · [疲劳与护甲](Docs/Development/Screenshots/DeckArmor.png)

在 [P1 牌组](Assets/GameData/Decks/TestDeckP1.asset) 和 [P2 牌组](Assets/GameData/Decks/TestDeckP2.asset) 修改卡牌及张数。双方均为守卫、斥候、秘术师、庇护各 5 张，星幕、双生契、导引术各 2 张。[CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 控制洗牌、起手、每回合抽取和资源。当前测试局允许同卡 5 张。可开启 Fixed Seed 复现相同牌序。

**击败敌方英雄获胜**。双方英雄在场外开局，各有 30 生命、0 护甲和 2 攻击。场外行的七个王冠共用一位英雄。拖拽普攻或用技能瞄准某列时，从实际位置量到该列，场外距对应后排一格。场外英雄不反击，仍可受到治疗和净化。

**英雄进退场**　P2 先手。把左下角头像拖到己方最后一排的[高亮空格](Docs/Development/Screenshots/HeroFirstEntry.png)。换手后 P1 也在屏幕下方。将最后一排的英雄拖到[己方场外行](Docs/Development/Screenshots/HeroWithdrawDrag.png)退场。下次从头像拖回[离场原格](Docs/Development/Screenshots/HeroReturnDrag.png)，被占时需先腾空。进退场均要求本回合尚未行动，并用完英雄本回合的全部行动。

[首次进场](Docs/Development/Screenshots/HeroFirstEntry.png) · [射线受阻](Docs/Development/Screenshots/HeroReserveBlocked.png) · [原格被占](Docs/Development/Screenshots/HeroReturnBlocked.png) · [原格返场](Docs/Development/Screenshots/HeroReturned.png)

英雄阵亡立即结束对局，同时阵亡判平局。点右侧 **查看棋盘** 可查看终局，点 **再来一局** 重新开局。切图或重载界面会保留结果。可到 **Mysterious Cards → Scenes → Select Combat Setup** 查看两位英雄的开局配置。

[调试布阵](Docs/Development/Screenshots/CombatTest.png) · [英雄互攻](Docs/Development/Screenshots/HeroAim.png) · [对局结果](Docs/Development/Screenshots/HeroResult.png) · [平局测试](Docs/Development/Screenshots/HeroDraw.png)

当前测试战区为 **7×7**，上下各一行玩家位，共 9×7。双方各两排，中央三排留空。每个单位每回合可移动 **1 次，最多 2 格**。普攻与主动技能共用 **2 次攻击**，移动可穿插在任意位置。

**移动与普攻**　左键点己方单位，再点高亮空格[移动](Docs/Development/Screenshots/ClickMove.png)，或点敌人[普攻](Docs/Development/Screenshots/ClickAttack.png)。距离允许时按金线走近再攻击。也可直接拖动。右键或 Esc 取消选中。

**键盘规划**　左键选中后按 WASD 逐步指定[移动路线](Docs/Development/Screenshots/KeyboardPath.png)。W 朝屏幕上方，换边后方向跟随视角。W 和 D 同按向右上走一格，依次按下则先向上再向右走两格。反向一步撤回，空格提交当前路线。

**选择能力**　未选中时右键点己方单位，再用左键选能力和目标。已经选中角色时，第一次右键只取消选中。只有一个主动能力时直接进入选目标，免选目标的立即发动。两个[居中并排](Docs/Development/Screenshots/AbilityPair.png)，三个[同时展示](Docs/Development/Screenshots/AbilityTrio.png)，更多时用滚轮、左右箭头或横向拖动[轮换查看](Docs/Development/Screenshots/AbilityChoice.png)。数量按拥有的主动能力计算，不可用的保留并标出原因。点完最后一个目标即结算，右键或 Esc 取消。

**战斗日志**　左侧只显示[一列图标](Docs/Development/Screenshots/JournalIcons.png)，悬停可看[出牌与目标](Docs/Development/Screenshots/JournalTargets.png)、[普攻双方](Docs/Development/Screenshots/JournalAttack.png)或[能力和施法者](Docs/Development/Screenshots/JournalAbility.png)。滚轮翻阅早先行动。移动、伤害和触发顺序保留在菜单结算记录里。

**坐标**　菜单结算记录和 Inspector 沿用 P2 视角，左上为 (0,0)。从 P1 视角看，画面左上对应 (6,6)，右下对应 (0,0)。

**试预置战斗**　在 CombatSetup 中勾选 Use Placement 后重新开局，恢复此前的 10 名普通单位。P2 开局让秘术师从 (6,3) 走到 (4,3)，右键取消移动选中，再右键点秘术师，左键选蚀印，点 (1,6) 的敌方斥候。此时还可再攻击一次。[移动后施法](Docs/Development/Screenshots/RangedAdvance.png) · [施法后走近普攻](Docs/Development/Screenshots/RangedApproach.png)

[镜像路径左侧](Docs/Development/Screenshots/MirrorLeft.png) · [镜像路径右侧](Docs/Development/Screenshots/MirrorRight.png) · [拖拽近战](Docs/Development/Screenshots/DragAttack.png) · [技能指向](Docs/Development/Screenshots/SkillAim.png)

棋盘卡面左下是攻击，右下是生命，生命上方是护甲。悬停查看牌名、休眠和标记等状态。**按住 Shift 并悬停任意单位**，左侧显示大图和实时数值。松开恢复日志。给卡牌的 Artwork 指定矩形 Sprite 即可预览卡图。[旧布局](Docs/Development/Screenshots/BoardBefore.png) · [新布局](Docs/Development/Screenshots/CombatTest.png) · [大图](Docs/Development/Screenshots/CardZoom.png)

拖拽普攻和从单位发出的法术用抛物线连接双方牌心，整格仍可选取。金底数字表示已选顺序，描边数字表示当前目标。[竖版布阵](Docs/Development/Screenshots/CombatTest.png) · [斜向接敌](Docs/Development/Screenshots/ParabolicAttack.png) · [多选预览](Docs/Development/Screenshots/CombatTargetsZh.png) · [贴身近战](Docs/Development/Screenshots/AdjacentAttack.png)

[场景分工与 Inspector 定位](Docs/Development/SCENE_MANAGEMENT.md) · [规则与验证报告](Docs/Development/DEVELOPMENT_REPORT.md) · [接手盘点](Docs/Development/PROJECT_INVENTORY.md)
