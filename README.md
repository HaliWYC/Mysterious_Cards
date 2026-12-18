# Mysterious_Cards
A multiplayer cards game bases on the novel Lord of Mystery

## 选择玩法

启动游戏直接进入[大厅](Docs/Development/Screenshots/PrayerHall.png)。点击下方的「档案馆」可管理本机收藏和套牌。右上角问号打开「灰雾档案」查看玩法说明，齿轮菜单可选择「退出游戏」。

在[商店](Docs/Development/Screenshots/PrayerShop.png)用 100 金币购买一根标准祈祷仪式蜡烛，进入[祈祷](Docs/Development/LOBBY_DATA.md#商店与祈祷本地试玩)点燃蜡烛，在纸上画一笔即可获得五份档案。首次祈祷后可勾选「跳过动画」，下次点蜡烛直接进入赐予页。每次赐予均从五张卡背开始，可以逐张翻牌，也可以点[「全部翻开」](Docs/Development/Screenshots/PrayerFlipRemaining.png)翻开剩余档案。全部翻开且特写结束后，下方会出现下一根蜡烛。收藏保存在本机。自组套牌按实际持有量构筑，未拥有的牌可通过祈祷或[编纂](Docs/Development/LOBBY_DATA.md#编纂和拆解)获得。

- **[单人模式](Docs/Development/Screenshots/HallSingle.png)** 可选「人机对战」或「训练模式」。训练模式沿用原来的[教学对局](Docs/Development/Screenshots/RoomsTutorial.png)，从拖出斥候开始，完成第一次普攻后可以继续与电脑对战。两种玩法都能离线进行，由玩家先手，双方均不限时。剧情模式暂未开放。
- **[多人模式](Docs/Development/Screenshots/HallVersus.png)** 选「本地对战」可在同一台电脑上离线轮流操作，换手时棋盘随之转动。与异地好友对战时，房主和加入方都点「创建房间」卡片，进入[好友房间](Docs/Development/Screenshots/HallRoom.png)页。匹配暂未开放。

**多人回合**　本地双人和好友房间每局随机决定先手。双方的起始能力都确定后才开始计时。联机时你始终在下方，开局会显示「己方先手」或「敌方先手」。本地双人按「后手方」「先手方」的顺序选能力，随后按回合横幅下方的先后手标识换手。

棋盘每换手一次，回合数加 1。第 1–6 回合每回合 60 秒，第 7–14 回合 70 秒，第 15 回合起 80 秒。点击右侧齿轮秒表可提前结束回合。秒针和进度环顺时针转动，最后 20 秒整只发条表逐渐变红，到时自动换手。菜单和占卜不暂停计时。占卜亮牌后未猜就超时按失败结算，已猜则保留结果，未确认的封禁或排序不执行。联机由服务器计时，确认掉线后暂停，重连后继续使用剩余时间。

Mac 本机联调可在 Finder 双击 [Tests/LocalRooms.command](Tests/LocalRooms.command)，或在项目根目录执行 `./Tests/LocalRooms.command`。它会启动独立服务和两个临时客户端。更多操作见 [房间、服务器部署与调试](Server/README.md)。

**异地试玩**　双方完整解压各自系统的同版 Host 试玩包。Windows x64 和 Mac 都能当房主。

1. 房主在「好友房间」页按「创建房间」才会启动本机服务。等游戏连好 Cloudflare，点「[复制邀请](Docs/Development/Screenshots/HostedLobby.png)」，把整段文字私发给朋友。只发六位码无法找到临时服务器。
2. 朋友在同一页点「[粘贴邀请](Docs/Development/Screenshots/HostedJoin.png) → 加入房间」。房主关闭房间或退出游戏后邀请失效。
3. 双方各自在房间里选择套牌，再点「准备对战」。**自组套牌使用已保存的 24 张初始牌和占卜能力，默认测试牌组有 36 张，开局再选能力。** 两种牌组可以混用，原房再战沿用各自的选择。旧版房间服务只支持测试牌组。

已有服务器地址时，可在「好友房间」页选择「自定义服务器」。详见[开房、故障排查和打包](Server/README.md#游戏内开房)。旧版[主菜单](Docs/Development/Screenshots/RoomsHome.png)从「多人游戏」进入[联机页](Docs/Development/Screenshots/HostedHostMenu.png)，此前的 Seer 试玩包没有联机功能。

## 套牌构筑

进入[档案馆](Docs/Development/Screenshots/DeckLibrary.png)，左侧列出已保存的套牌和草稿，右侧展示全部序列的收藏。即使没有套牌，也能点击卡面查阅、编纂或拆解。点「标准」左边的文稿按钮可批量拆解多余副本。点击左侧套牌即可编辑，进入编辑和返回列表时，右侧保留搜索词、筛选、排序和滚动位置。

**新建套牌**　依次选择「低序列」和「愚者途径」，查看[按序列分组的能力](Docs/Development/Screenshots/DeckAbilityChoices.png)。点击任一能力可在右侧查看效果、关键词、衍生物和[相关档案](Docs/Development/LOBBY_DATA.md#在-unity-配置能力的相关档案)。选中高亮的占卜家初始能力后，点「开始构筑」确认。暗淡的[晋升能力](Docs/Development/Screenshots/DeckPromotionGallery.png)在对局中晋升时再选，带锁的能力属于当前模式以外的序列。

**[编辑套牌](Docs/Development/Screenshots/DeckCollection.png)**　左侧切换编辑阶段，右上方独立筛选序列。可搜索卡名、标签或关键词，例如「共鸣」，也可同时筛选费用、稀有度、卡牌类型、拥有情况、模式或途径。左键点卡图加一张，点左侧清单减一张。右键点卡图或点击卡名打开[卡牌档案](Docs/Development/Screenshots/DeckTrade.png)。

本机可保存多套未完成的草稿，旧版草稿会自动迁移。**好友房只需配齐占卜家的 24 张合法初始牌并选好能力。** 点「小丑」可从 [10 种序列 8 卡牌](Docs/Encyclopedia/Fool8Clown.md#小丑备牌)中选 0 至 12 张晋升备牌。单人和本地对战沿用 36 张测试初始牌，另备 12 张小丑牌。魔术师尚未开放。详见[构筑操作和 Unity 配置](Docs/Development/LOBBY_DATA.md#套牌构筑)。

[序列模式与英雄构筑](Docs/Development/SEQUENCE_MODES.md)记录了四种模式的能力继承、完全消化、晋升牌组和[卡池解锁规则](Docs/Development/SEQUENCE_MODES.md#卡池与随机候选)。当前试玩版局内可晋升至小丑。

[大厅、套牌与玩家存档](Docs/Development/LOBBY_DATA.md)说明了当前好友房间使用的卡表、本机草稿和未来的藏品、金币与卡包存储方案。

## Unity 调试

使用 Unity 6000.6.0f1，打开 [Boot](Assets/Scenes/Boot.unity) 后按 Play。联调时用 **Mysterious Cards → Scenes → Open Debug Workspace** 同时打开启动、管理器、UI 与战斗地图。右上角三线菜单可切换地图、重载界面、查看结算记录和重开对局。点菜单右下角的 **退出游戏** 会直接关闭试玩版。在 Unity 编辑器中只停止 Play。

**开局选择占卜术**　双方都用测试牌组时，后手先选，先手后选。联机使用自组套牌的一方跳过选择。需要选择的玩家从[卡牌占卜、灵摆占卜、梦境占卜法](Docs/Development/Screenshots/DreamOpening.png)中点选一项并确认，可以选同一项。随后进入先手玩家的回合。要试梦境占卜法，让先手选它，右键己方头像，[预测对手的下一张牌](Docs/Development/Screenshots/DreamPrediction.png)后结束回合。若猜对，双方会看到[反制撕牌](Docs/Development/Screenshots/DreamTear.png)。

**查看占卜提示**　对手发动占卜后，中央提醒约 3.2 秒后移到发条表上方，保留至结算。[金镑占卜和梦境占卜法可以同时显示](Docs/Development/Screenshots/DivinationWarnings.png)，预测内容保密。最终结果在战场中央逐条展示，每条约 3 秒。此时战场动画、操作和回合计时暂停。联机时双方看完后自动继续，之后仍可悬停左侧日志回看[占卜成败和启示使用情况](Docs/Encyclopedia/Fool9Seer.md#占卜提示)。

**愚者途径 · 序列 8 · [小丑](Assets/GameData/Sequences/Fool8Clown.asset)**　占卜家消化达到 10/10 后锁满。己方回合英雄清醒时点击左下角药瓶，查看[魔药配方](Docs/Development/Screenshots/MaterialRecipe.png)，支付 3 金镑寻找材料。药瓶上方会显示[收集进度](Docs/Development/Screenshots/MaterialProgress.png)。集齐后再次点击药瓶，[免费选择一项新能力](Docs/Development/Screenshots/CrisisChoice.png)并开始晋升。英雄休眠，其他单位和手牌照常使用。第二次进入己方回合时完成晋升。[百科 · 小丑魔药](Docs/Encyclopedia/Fool8Clown.md)

- **身手敏捷**　永久增加 1 格步幅，每回合可分两次移动，两次共享总步幅。
- **纸牌飞刀**　在场内右键选取，每个己方回合可消耗 1 灵性生成轻、重飞刀各一张。直接拖向英雄射程 4 格内的敌人，分别造成 1、2 点伤害，不占普攻。未使用的飞刀在己方回合结束时消逝。
- **危机感知**　被动，先于护罩判定。每次将受到伤害或负面效果时有 25% 概率规避，成功后冷却 2 个己方回合。伤害和附带减益只判定一次。规避成功时一并免除伤害和减益，保留护罩。未触发或冷却中，护罩只挡伤害，减益仍生效。

晋升时保留占卜术与剩余冷却，洗入选好的小丑备牌，己方疲劳次数归零，已损失的生命不会恢复。灵性上限变为 8，当前灵性不额外增加。小丑消化从 **0/12** 开始，每两个己方回合增长 1 点，占卜结果不再改变进度。[有惊无险、分毫不差和刀尖起舞](Docs/Encyclopedia/Fool8Clown.md#扮演法则)分别增加 1、1、2 点消化，每条守则每回合各限一次。

**英雄资源**　头像旁依次为紫色魔药瓶（消化进度）、叠放金币（金镑）、青绿色脑形（灵性）。药瓶和脑形由下向上填充，图标下方显示当前值和上限。悬停可查看资源名称。[半满实机](Docs/Development/Screenshots/ResourceHalf.png) · [诡秘卡牌风格](Docs/Development/COURT_ART.md#诡秘卡牌风格)

**战斗反馈**　[普攻](Docs/Development/Screenshots/FXMelee.png)和[技能](Docs/Development/Screenshots/FXShot.png)只跳出数值。红色是实际掉血，蓝色是护甲变化，紫色是减益，青绿色是治疗、增益或净化数量。[护甲耗尽](Docs/Development/Screenshots/FXBlock.png)时蓝盾消失。按 Shift 查看当前属性和状态，悬停左侧战斗日志图标查看技能名与目标。

**45° 透视战场**　默认是[暮庭观星台](Docs/Development/Screenshots/NocturneDusk.png)，从[战斗菜单](Docs/Development/Screenshots/BattleMenu.png)点 **切换地图** 进入[青庭海底工坊](Docs/Development/Screenshots/NocturneTide.png)。两张地图共享本局。[棋盘与卡面](Docs/Development/Screenshots/RanksP2.png)一起近大远小。靠近玩家的两排稍微加高，换手时跟随视角调整。点选、部署、拖拽与瞄准共用棋盘坐标。可以在 CombatSetup 开启 Use Placement，重开后直接查看十名单位。[美术资产和原始提示词](Docs/Development/COURT_ART.md)

**敌我识别**　青绿粗框代表己方，珊瑚红粗框代表敌方。英雄头像、场外行、占卜结果与战斗日志按观看者标注「己方」或「敌方」。同屏换手会切换视角，联机和人机对战始终以本机玩家为己方。[同一次占卜的发动者视角](Docs/Development/Screenshots/DivinationHistory.png) · [另一方视角](Docs/Development/Screenshots/DivinationOpposite.png)

**[己方行动提示](Docs/Development/Screenshots/CompactActions.png)**　左上角的青色短靴表示移动，金色短剑表示普攻（含走近普攻）。只剩一项时，底板收窄，图标贴回左上角。右上角的紫星表示主动技能。图标亮起时可以立即执行，灰色表示还有次数但当前条件不足，用掉后图标消失。所有行动用完时立绘变暗。刚部署的单位显示 **Zz**，下个己方回合醒来。[瞄准时](Docs/Development/Screenshots/DepthAim.png)暂时隐藏这些图标，已行动或休眠的合法目标也会亮起。

**选择目标**　金色四角表示当前可选，白框表示鼠标正指向可选角色。右上角的准星、十字和菱形分别表示可选敌军、友军和施法者。多选时，按左上角编号查看已选顺序。施法者和已选角色保持亮度，当前无法选择的其他立绘暂时变暗。场外英雄按合法列点亮。[汲取第一步](Docs/Development/Screenshots/TeamsEnemy.png) · [汲取第二步](Docs/Development/Screenshots/TeamsAlly.png) · [射线遮挡](Docs/Development/Screenshots/TeamsBlocked.png)。这些实机截图来自自动验收的临时布阵。

**悬停查看**　鼠标在己方手牌、场上角色或英雄头像上停留约 0.45 秒，显示[本牌的具体效果](Docs/Development/Screenshots/InspectHandTooltip.png)。例如[秘术师](Docs/Development/Screenshots/InspectTooltip.png)的两项驱动会分别列出名称、费用、目标和效果。换牌重新计时，移开或拖动即收起。未选中角色时，右键点击己方角色可使用主动能力。

**战场档案**　指向一张可见的牌，或点选己方角色后移到空格，按一下 **Shift** 即可查看[完整立绘、属性、技能和状态](Docs/Development/Screenshots/CombatArchive.png)。正文和右侧关键词栏可分别滚动。右键、点击档案外空白处或按 **Esc** 返回战场，保留原有选择。查阅档案期间联机倒计时继续。

**夜巡角色**　[四人同场](Docs/Development/Screenshots/NocturneBattle.png) · [常规比例设定](Docs/Development/Art/NocturneCast.png) · [Q 版立绘](Assets/Art/Cards/NocturneChibi.png) · [上版对照](Docs/Development/Screenshots/CombatTest.png)。

**诊断临时内存警告**　正常开局仍用 Hub。若要跟踪 JobTempAlloc，保存关闭本项目后双击 [DiagnoseEditor.command](Tests/DiagnoseEditor.command)。[测试范围与日志位置](Docs/Development/DEVELOPMENT_REPORT.md#夜巡立绘和临时内存警告)

**第一局**　开局只有两位场外英雄。默认测试牌组为 36 张，联机自组套牌为 24 张。双方各抽 4 张起手牌，先手在首回合再抽 1 张，手上共有 5 张牌。本地换手后相机转到对面，当前玩家的阵地、场外英雄和手牌始终在下方，上方只露出对手牌背。[同一局 P2 视角](Docs/Development/Screenshots/ViewP2.png) · [切换到 P1](Docs/Development/Screenshots/ViewP1.png)。左侧角落跟随手牌显示资源，右侧角落显示手牌数和剩余牌库。[满手十张](Docs/Development/Screenshots/DeckFull.png)时也能看到左上金色菱形内的金镑和右上青色圆环内的灵性。两者都是一次性出牌费用，落地后只保留攻击、生命和护甲。移入后整排升起。停在同一张牌上 0.45 秒，牌面上方显示[角色与技能](Docs/Development/Screenshots/HandTooltipUnit.png)或[魔法效果](Docs/Development/Screenshots/HandTooltipSpell.png)，不可用时列出[具体原因](Docs/Development/Screenshots/HandTooltipBlocked.png)。换牌重新计时，移开或按下鼠标就收起，左侧继续显示战斗日志。拖牌时其他手牌变暗、柔焦，松手或取消后恢复清晰。

**抽牌**　起手、回合开始和法术抽牌时，新牌从右侧牌库飞入手牌最右端。己方的牌在途中翻面，对手的牌全程朝下。连抽时依次入手，移入手牌区或按下手牌可直接操作。手牌满 10 张时，额外抽到的牌会公开翻面，再沿中线[撕开并消失](Docs/Development/Screenshots/HandOverflow.gif)。已有手牌保持原顺序。空库只结算疲劳。

**拖拽出牌**　从下方按住手牌拖到棋盘。守卫、斥候部署在己方前排，秘术师部署在后排。单位牌始终浮在指针旁。青色表示可部署，金色格的四角和中心菱形标出松手后的落点。把「庇护」拖给一名己方单位或己方场外行任一宝石或王冠，松手给该角色加 3 点护甲。单击手牌不会出牌。松在非法位置、拖回手牌、按 Esc 或右键均不扣牌或费用。

[浮牌与落点](Docs/Development/Screenshots/DualCostDrag.png) · [双费用测试说明](Docs/Development/DEVELOPMENT_REPORT.md#本轮实机检查) · [部署预览](Docs/Development/Screenshots/DeployPreview.png) · [松手后](Docs/Development/Screenshots/DeployReleased.png) · [指定友军](Docs/Development/Screenshots/DeployEvent.png) · [指定场外英雄](Docs/Development/Screenshots/DeployEventHero.png) · [配置多目标和施法者](Docs/Development/DEVELOPMENT_REPORT.md#拖拽出牌与魔法配置)

**试危机占卜**　在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 开启 Shuffle 和 Fixed Seed，填入 `6171661`，重置本地双人对局。双方起手都有斥候、秘术师、黄水晶吊坠和[危机占卜](Docs/Development/Screenshots/DangerTooltip.png)。第一轮双方各在同列前排部署斥候，第二轮各打出吊坠并让斥候向前走一格。到先手方的第三个回合，把危机占卜拖给己方场外英雄，使用启示再选己方斥候，然后结束回合。让对手用斥候走近普攻这名斥候，就能看到[普攻暂停、占卜命中和反击](Docs/Development/Screenshots/DangerDivination.gif)。

**试启示与金镑占卜**　在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 打开 Shuffle 和 Fixed Seed，填入 `86947614`，重置本地双人对局。双方起手都有黄水晶吊坠、卜杖寻物、解梦人和金镑占卜。攒够 2 金镑后打出吊坠，就能点亮一枚水晶。将金镑占卜拖到战场，先[选奇偶](Docs/Development/Screenshots/SeerGoldChoice.png)，再决定是否使用启示。对手花光金镑时算偶数。猜对后，下个己方回合开始时[点选高亮敌人](Docs/Development/Screenshots/SeerGoldTarget.png)。

也可以把启示留给[卜杖寻物](Docs/Development/Screenshots/SeerDowsingOffer.png)，选中的牌会直接加入手牌。启示点跨回合保留，上限 3 点。[查看占卜家卡牌规则](Docs/Encyclopedia/Fool9Seer.md#启示点)

**试应验**　在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 开启 Shuffle 和 Fixed Seed，填入 `26148333` 并重置本地双人对局。双方起手都有斥候和三张[占卜家单位](Docs/Encyclopedia/Fool9Seer.md#应验)。将新单位部署到后排，再让己方占卜成功。每张命运的解读者抽 1 张牌，每张占卜俱乐部接待员提供 1 点临时金镑，每张神秘学爱好者给自身加 2 点护甲。[查看战斗画面](Docs/Development/Screenshots/Fulfillment.png)

**试火弹术**　在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 开启 Shuffle 和 Fixed Seed，用 `64060018` 重置本地双人对局。双方起手都有[火弹术](Docs/Development/Screenshots/FireballHand.png)、斥候、雾行者和隐秘帷幕。

花 2 金镑拖到任意战区格，松手点燃[高亮区域](Docs/Development/Screenshots/FireballAim.png)。双方接下来各有两个回合，在自己的回合开始时，站在[火中](Docs/Development/Screenshots/FireballBurning.gif)的己方单位各受 2 点伤害，隐匿也会受伤。火焰重叠只取最高伤害。悬停地格可看[双方剩余次数](Docs/Development/Screenshots/FireballStealth.png)。己方召出的灰山羊只在己方回合开始时受到己方火焰的伤害。

**试渗透和隐匿**　在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 保持 Shuffle 开启，勾选 Fixed Seed，使用 `562642` 重置本地双人对局。双方起手都有雾行者、隐秘帷幕、斥候和秘术师。

- [雾行者](Assets/GameData/Cards/TestMistwalker.asset)消耗 3 金镑，5 攻 3 血。可以拖到[任一方的前排空格](Docs/Development/Screenshots/MistwalkerDeploy.png)，始终由出牌方控制。落地时正常休眠，获得 2 回合隐匿。
- [隐秘帷幕](Assets/GameData/Cards/TestConceal.asset)消耗 1 金镑。拖到友军或己方场外英雄行，使其隐匿 1 回合。闭眼图标旁的数字在所属玩家的回合开始时减一。
- [隐匿中的单位](Docs/Development/Screenshots/MistwalkerTooltip.png)无法被敌方指定，仍然占格、挡住敌方射线，也会受到范围效果。移动和受伤不显形。普攻、发动主动能力或成功为手牌法术施法时显形。守卫在隐匿期间暂停守望，显形时立即恢复。[详细规则与配置](Docs/Development/DEVELOPMENT_REPORT.md#渗透与隐匿)

**试月露、占卜和雾幕**　默认随机洗牌。在 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 里保持 Shuffle 开启，勾选 Fixed Seed，用 `9156821` 重置对局。双方[起手](Docs/Development/Screenshots/SupportOpening.png)都有斥候和这三种魔法。关闭 Fixed Seed 后重置即可恢复随机洗牌。

| 魔法 | 金镑 | 操作与效果 |
|---|---:|---|
| [月露](Assets/GameData/Cards/TestMend.asset) | 1 | 拖到友方单位或英雄，恢复最多 3 点生命，不超过生命上限。 |
| [占卜](Assets/GameData/Cards/TestInsight.asset) | 3 | 拖入战区松手，自己抽 2 张。先移除打出的占卜，再按手牌上限和疲劳规则结算。 |
| [雾幕](Assets/GameData/Cards/TestVeil.asset) | 1 | 拖到友方单位或英雄，获得一层[淡紫色护罩](Docs/Development/Screenshots/MistShield.png)。护罩先于护甲挡下一次正伤害，不叠加，负面效果仍生效。 |

月露和雾幕都可以拖到己方场外英雄行。悬停受保护的角色能看到护罩说明。[效果资产与测试步骤](Docs/Development/DEVELOPMENT_REPORT.md#月露占卜和雾幕)

**回合结算**　每个己方回合开始时，金镑上限从 1 逐回合增长至 10 并回满。灵性以 6 点开局，每次恢复 2，占卜家上限 6，小丑上限 8。然后抽 1 张，手牌已满 10 张时只弃置新牌。空库再抽产生疲劳伤害，双方各自从 1 点起每次递增 1，直接扣英雄生命，护甲与护罩不变。危机感知可以规避这次伤害，疲劳仍会递增。

[默认开局](Docs/Development/Screenshots/DeckOpening.png) · [悬停手牌](Docs/Development/Screenshots/InspectHandTooltip.png) · [满手弃置](Docs/Development/Screenshots/DeckOverflow.png) · [疲劳与护甲](Docs/Development/Screenshots/DeckArmor.png)

**调整步幅与技能**　打开 [CombatSetup](Assets/GameData/Combat/CombatSetup.asset)，在「双方英雄」分别展开 P1 英雄或 P2 英雄，修改「基础步幅」。普通单位在各自卡牌资产上调整「基础步幅」与 Card Abilities。删除列表条目只解除这张卡的绑定，模板与效果可以留给其他卡使用。

在卡牌或序列 Inspector 顶部点「保存所选资产及关联改动」，再开新局。保存会包括关联效果、模板与共享语言表。月露与秘术师的治疗共用 [TestHeal3](Assets/GameData/Effects/TestHeal3.asset)，修改它会同时改变两处治疗量。卡面描述由客户端从语言表读取，需要与效果数值一起调整。

联机时选择 **Mysterious Cards → 导出联机对战配置**，将规则数值写入 [game.json](Server/game.json) 并更新已准备的编辑器建房配置。控制台会说明规则有无变化。只改描述时规则文件可保持不变。在编辑器中首次建房前，以及每次导出配置或更新服务端代码后，在项目根目录运行 `./Server/prepare-host.sh` 刷新编辑器的房间服务缓存，然后重新建房。已发出的试玩包须重新打包才包含新规则和文案。

在 [P1 牌组](Assets/GameData/Decks/TestDeckP1.asset) 和 [P2 牌组](Assets/GameData/Decks/TestDeckP2.asset) 修改默认测试牌组。双方目前均为 18 种牌各 2 张。[CombatSetup](Assets/GameData/Combat/CombatSetup.asset) 控制洗牌、起手、每回合抽取和资源。默认测试牌组关闭了同名限制，联机自组套牌仍按稀有度检查副本数。本地双人开启 Fixed Seed 可复现牌序与先手。调试后关闭 Fixed Seed 并重新开启「随机先手」。

**愚者途径 · 序列 9 · [占卜家](Docs/Encyclopedia/Fool9Seer.md)**　未选中角色时，右键己方头像、场外英雄行或已进场的英雄，发动起始占卜术。每次消耗 1 灵性，场内外均可发动，与进退场互斥。卡牌占卜和灵摆占卜可与移动和普攻穿插使用。亮牌后必须猜一次，猜错不公布答案。

| 能力 | 猜对 | 猜错 |
| --- | --- | --- |
| 卡牌占卜 · 找出对手的一张手牌 | [可选封禁](Docs/Development/Screenshots/SeerSeal.png)这张副本，对方下回合不能打出。冷却 2 | 不封禁。冷却 3 |
| 灵摆占卜 · [找出自己的原牌顶](Docs/Development/Screenshots/SeerCards.png) | [依抽牌顺序点击三张牌](Docs/Development/Screenshots/SeerOrder.png)，可以撤回，确认后生效。冷却 3 | 将这三张与全部余牌重新洗混。冷却 2 |
| 梦境占卜法 · 英雄未行动时入睡，预测单位牌或法术牌 | 反制对手打出的这张牌 | 自己下一张**预测类型**的牌被反制 |

**梦境与反制**　选定类型才付费入睡。下个己方回合开始时英雄苏醒，此时开始冷却 2 回合，猜对猜错都一样。对手没出牌时预测一直保留，结算前不能再预测。被反制的牌照常付费，直接移除，不进场、不触发效果、不进弃牌堆。

**冷却**　每个己方回合开始时，已有冷却各减 1。卡牌占卜和灵摆占卜的冷却 2 表示跳过下个己方回合，冷却 3 表示跳过两个。灵摆占卜要求牌库至少有三张牌，同名卡按副本判定。卡牌占卜要求对手有手牌，且能凑齐两种不在其手中的干扰牌。

**消化进度**　双方各从 0/10 开始，每逢自己的第 2、4、6…个回合开始时增加 1 点。卡牌占卜和灵摆占卜猜对增加 1 点并清零连错次数，首次猜错不变，连续猜错从第二次起每次扣 1 点。梦境占卜法猜对增加 2 点，猜错和连续猜错都不扣点。达到 10/10 后锁满。原有 3 金镑魔法「占卜」仍会抽 2 张。[序列配置与复测方法](Docs/Development/DEVELOPMENT_REPORT.md#愚者途径序列-9-占卜家)

**修改描述**　在 Unity 选中 [Fool9Seer.asset](Assets/GameData/Sequences/Fool9Seer.asset)，展开 Inspector 里的 `Candidates`。在 `Entry Id` 为 `readHand`、`pendulum` 或 `dream` 的条目下，直接编辑 `Description`、`Success Description`、`Failure Description` 的简体中文或英文。普通卡牌有自己的 `Description`，单项能力的说明在 `Card Abilities` 下。若只想修改某一处共享文案，先点击「独立副本」。[编辑说明和关键词](Docs/Development/DEVELOPMENT_REPORT.md#编辑卡牌和能力描述)

**击败敌方英雄获胜**。双方英雄在场外开局，各有 30 生命、0 护甲和 2 攻击。场外行的七个王冠共用一位英雄。拖拽普攻或用技能瞄准某列时，从实际位置量到该列，场外距对应后排一格。场外英雄不反击，仍可受到治疗和净化。

**英雄进退场**　在自己的回合把左下角头像拖到己方最后一排的[高亮空格](Docs/Development/Screenshots/HeroFirstEntry.png)。本地双人换手后下一位玩家也在屏幕下方，联机时保持各自视角。将最后一排的英雄拖到[己方场外行](Docs/Development/Screenshots/HeroWithdrawDrag.png)退场。下次从头像拖回[离场原格](Docs/Development/Screenshots/HeroReturnDrag.png)，被占时需先腾空。进退场均要求本回合尚未行动，并用完英雄本回合的全部行动。

[首次进场](Docs/Development/Screenshots/HeroFirstEntry.png) · [射线受阻](Docs/Development/Screenshots/HeroReserveBlocked.png) · [原格被占](Docs/Development/Screenshots/HeroReturnBlocked.png) · [原格返场](Docs/Development/Screenshots/HeroReturned.png)

英雄阵亡立即结束对局，同时阵亡判平局。点右侧 **查看棋盘** 可查看终局，点 **再来一局** 重新开局。切图或重载界面会保留结果。可到 **Mysterious Cards → Scenes → Select Combat Setup** 查看两位英雄的开局配置。

[调试布阵](Docs/Development/Screenshots/CombatTest.png) · [英雄互攻](Docs/Development/Screenshots/HeroAim.png) · [对局结果](Docs/Development/Screenshots/HeroResult.png) · [平局测试](Docs/Development/Screenshots/HeroDraw.png)

当前测试战区为 **7×7**，上下各一行玩家位，共 9×7。双方各两排，中央三排留空。每个角色每回合基础移动 **1 次**。守卫、斥候和秘术师的基础步幅为 **1 格**，英雄为 **2 格**。秘术师的主动技能与普攻共用该单位的 **1 次出手机会**，可以先移动再出手，也可以先出手再移动。相邻普攻只花出手机会，走近普攻同时花掉两项行动。

**共鸣**　[斥候](Assets/GameData/Cards/TestScout.asset)部署时有 0 点共鸣。此后每打出一张己方牌，场上每名己方斥候各获得 1 点。被反制的牌也计入。点数独立、跨回合保留、无上限，睡眠期间可以积攒。右上角的[四芒星和数字](Docs/Development/Screenshots/ScoutResonance.png)表示余额，归零后隐藏。

斥候醒来后，**右键点一次斥候，左键连续点[高亮的敌人](Docs/Development/Screenshots/ScoutResonanceAim.png)**。可以连续点同一目标，也可以[换目标](Docs/Development/Screenshots/ResonanceRepeat.png)。每次消耗 1 点共鸣，造成 1 点伤害。右键或 Esc 退出瞄准，保留剩余点数。点数耗尽或没有合法目标时自动退出。射程 3 格，遵循八方向射线和遮挡，不消耗移动次数、普攻次数或灵性。

**配置守望**　在 Project 里选中任意一张单位卡，打开 Inspector 顶部的「自带关键词」，点「添加关键词」选[守望](Assets/GameData/Keywords/守望.asset)。点该行的「移除」只解除这张卡的绑定。当前只有[守卫](Assets/GameData/Cards/TestGuard.asset)默认带守望。

要让法术或能力在战斗中改变目标的守望，展开 Card Abilities 中的对应能力。例如单体友方增益，在 Targets 的第一个槽选 Ally，在 Effects 中添加一条，Target Index 填 0，Effect 拖入[赋予守望](Assets/GameData/Effects/赋予守望.asset)。移除效果可用[移除守望](Assets/GameData/Effects/移除守望.asset)。重复赋予不叠加，移除也能去掉自带守望。效果只改变选中的场上单位。

点「保存所选资产及关联改动」后重新开局。联机测试还需执行「Mysterious Cards → 导出联机对战配置」，运行 `./Server/prepare-host.sh` 后新建房间。

**守望**　[守卫](Assets/GameData/Cards/TestGuard.asset)牌框上沿的[金色堡垒](Docs/Development/Screenshots/VigilCastle.png)表示守望生效。守卫保护**同排左右各一格和身后相邻三格**的友军。身后指朝向守卫所属方英雄行的方向。站在守卫正前方或斜前方的友军仍可被普攻。悬停守卫时，它保护的友军牌框和场外英雄入口会一起亮起。换手后仍然保护相同的格子。[己方守卫](Docs/Development/Screenshots/WatchOwn.png) · [敌方守卫](Docs/Development/Screenshots/WatchOther.png)悬停受保护的目标时，[提供保护的守卫](Docs/Development/Screenshots/VigilGuarded.png)会同时亮起。法术和共鸣瞄准时暂时隐藏关联高亮。

守望在部署时立即生效，休眠时也生效。即使攻击者够不到守卫，也不能普攻受保护的角色。守望者之间不互相保护。后排守卫只保护场外英雄行中与它相邻的入口。能力、法术和反击照常结算。

**秘术师**　[秘术师](Assets/GameData/Cards/TestAdept.asset)拥有治疗和虚弱两项主动能力，均消耗 1 灵性，射程 3 格。治疗为一名友军恢复最多 3 点生命，虚弱使一名敌军的攻击力降低 1 点，持续 1 回合。

**移动与普攻**　左键点己方单位，再点高亮空格[移动](Docs/Development/Screenshots/ClickMove.png)，或点敌人[普攻](Docs/Development/Screenshots/ClickAttack.png)。距离允许时按金线走近再攻击。也可直接拖动。再次点自己、右键或 Esc 取消选中。完成[移动](Docs/Development/Screenshots/AfterClickMove.png)、普攻或结束拖动后自动取消选中。拖回原位、松在无效格或棋盘外都不消耗行动。

**键盘规划**　左键选中后按 WASD 逐步指定[移动路线](Docs/Development/Screenshots/KeyboardPath.png)。W 朝屏幕上方，换边后方向跟随视角。W 和 D 同按向右上走一格，步幅足够时，依次按下则先向上再向右走两格。反向一步撤回，空格提交当前路线。空路线按空格只取消选择。

**选择能力**　未选中时右键点己方单位，再用左键选能力和目标。已经选中角色时，第一次右键只取消选中。只有一个主动能力时直接进入选目标，免选目标的立即发动。两个[居中并排](Docs/Development/Screenshots/AbilityPair.png)，三个[同时展示](Docs/Development/Screenshots/AbilityTrio.png)，更多时用滚轮、左右箭头或横向拖动[轮换查看](Docs/Development/Screenshots/AbilityChoice.png)。数量按拥有的主动能力计算，不可用的保留并标出原因。点完最后一个目标即结算，右键或 Esc 取消。[施法结束](Docs/Development/Screenshots/AfterAbility.png)或取消后，可直接右键点下一个角色开技能。若正在连续使用共鸣，先右键退出。

**战斗日志**　左侧只显示[一列图标](Docs/Development/Screenshots/JournalIcons.png)，悬停可看[出牌与目标](Docs/Development/Screenshots/JournalTargets.png)、[普攻双方](Docs/Development/Screenshots/JournalAttack.png)或[能力和施法者](Docs/Development/Screenshots/JournalAbility.png)。悬停时还能查看[单位的费用、属性和能力](Docs/Development/Screenshots/JournalUnitDetails.png)、[法术说明与关键词](Docs/Development/Screenshots/JournalSpellDetails.png)及[英雄能力详情](Docs/Development/Screenshots/JournalDetails.png)。即使卡牌被反制，仍可查阅原卡。滚轮翻阅早先行动。移动、伤害和触发顺序保留在菜单结算记录里。

**坐标**　菜单结算记录和 Inspector 沿用 P2 视角，左上为 (0,0)。从 P1 视角看，画面左上对应 (6,6)，右下对应 (0,0)。

**试预置战斗**　在 CombatSetup 中勾选 Use Placement，关闭随机先手并设为 P2 先手，重新开局。先手将斥候从 (5,2) 移到 (4,2)，再将秘术师从 (6,3) 移到 (5,2)。后手将斥候从 (1,3) 移到 (2,2)。此时斥候在 (1,1) 守卫的斜前方，若直接结束回合，先手斥候可以走近普攻它。若后手先将守卫移到 (2,1) 再结束回合，斥候与守卫同排相邻，不能被普攻。两种情况下先手秘术师都能对这名斥候施放「虚弱」。

[镜像路径左侧](Docs/Development/Screenshots/MirrorLeft.png) · [镜像路径右侧](Docs/Development/Screenshots/MirrorRight.png) · [拖拽近战](Docs/Development/Screenshots/DragAttack.png) · [技能指向](Docs/Development/Screenshots/SkillAim.png)

棋盘卡面左下金色星芒是攻击，右下红心是生命，只有护甲大于 0 时，红心上方才会显示蓝盾和护甲值。按 **Shift** 打开档案查看实时数值、休眠和标记等状态。给卡牌的 Artwork 指定矩形 Sprite 即可预览卡图。[旧布局](Docs/Development/Screenshots/BoardBefore.png) · [战场档案](Docs/Development/Screenshots/CombatArchive.png)

拖拽普攻和从单位发出的法术用抛物线连接双方牌心，整格仍可选取。金底数字表示已选顺序，描边数字表示当前目标。[竖版布阵](Docs/Development/Screenshots/CombatTest.png) · [斜向接敌](Docs/Development/Screenshots/ParabolicAttack.png) · [多选预览](Docs/Development/Screenshots/CombatTargetsZh.png) · [贴身近战](Docs/Development/Screenshots/AdjacentAttack.png)

[场景分工与 Inspector 定位](Docs/Development/SCENE_MANAGEMENT.md) · [规则与验证报告](Docs/Development/DEVELOPMENT_REPORT.md) · [接手盘点](Docs/Development/PROJECT_INVENTORY.md)
