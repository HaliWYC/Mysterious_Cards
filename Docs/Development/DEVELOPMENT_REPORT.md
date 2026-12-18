# 核心框架与交互测试报告

2026 年 12 月 14 日 · Unity 6000.6.0f1 · 本次修改基于 `7148ad3`

## 危机占卜与临时移动力

2026 年 12 月 16 日 · [手牌详情](Screenshots/DangerTooltip.png) · [普攻被占卜打断的实机动图](Screenshots/DangerDivination.gif) · [结算规则](../Encyclopedia/Fool9Seer.md#危机占卜)

- 双方测试牌组各加 2 张[危机占卜](../../Assets/GameData/Cards/TestDangerDivination.asset)，现在各 18 种、48 张。调试时勾选 Shuffle 和 Fixed Seed，填入 `6171661` 重开，双方均有斥候、秘术师、黄水晶吊坠和危机占卜。其余演示以[当前固定种子表](SCENE_MANAGEMENT.md)为准。
- 先拖给友军，再选启示和另一名友军。联机时仅公开占卜张数和启示使用情况。伤害触发时先判定预测，命中后保留护罩。启示的两人共用一次判定。没有受击者时，失败奖励延至敌方下个回合开始发给敌方英雄。
- 「占卜牌」按中文牌名在卡牌资产中勾选。场景检查核对名称，客户端和服务器读取同一个标记。占卜、金镑占卜、危机占卜和占卜俱乐部接待员都能通过这个条件筛选。应验仍只监听真实的占卜成功事件。
- 在隔离的 Unity 工程中预置守卫、秘术师和斥候，补足测试金镑，模拟鼠标拖出手牌并选择启示。斥候攻击第二目标秘术师时停在碰撞帧，秘术师保持 10 生命、获得 4 护甲，斥候被反击后从 6 生命降至 4。另测了猜错、补走一格和无人受击后延期到账。
- 通过 278 项规则测试、18 组本机联机测试和 Unity 场景检查。双客户端验证目标保密、撞击时暂停、双方回执和恢复。编辑器回归完成 12 次启动、切图、界面重载、双方阵营框检查与编辑状态恢复。

## 普攻碰撞与归位

2026 年 12 月 16 日 · [Unity 实机动图](Screenshots/CardAttack.gif)

- 需要走近时，攻击者先沿已选路径移动，每格约 0.14 秒。到达攻击格后抬起、后撤蓄力、撞击并归位，约 0.62 秒。攻击和反击共用一次碰撞，护罩、闪避、伤害数字与日志在此时反馈。阵亡者不归位，胜负画面等动作收尾后再出现。
- 本地对局在碰撞时执行普攻。联机由服务器先判定一次，两个客户端各自在撞击帧应用同一份结果。普通动画占用回合时间，时限内发起的普攻会播完再换手。
- 用测试事件在冲刺途中和撞击时分别触发占卜。等待期间卡牌和回合时钟停住，双方确认后从暂停位置继续，伤害和日志只结算一次。现在也可用[危机占卜](#危机占卜与临时移动力)复测撞击时的暂停。

## 占卜结算暂停

2026 年 12 月 16 日 · [金镑占卜命中](Screenshots/ReadingGold.png) · [梦境反制](Screenshots/ReadingCounter.png) · [联机等待](Screenshots/ReadingWait.png)

- 只有最终成败会进入暂停。猜测、启示重猜、封禁或排序仍在回合时间内操作。结果依次展示，每条约 3 秒，联机等待双方播完。先显示结果，再播放反制撕牌、应验抽牌、选人、换手提示或胜负画面。
- 规则和费用只结算一次。战场通过 `CombatManager.Present` 暂存本次行动的表现，恢复时由 `ResumePresentation` 接续。普攻、抽牌和伤害反馈使用 `BoardOverlay.PresentationTime` 计算进度，在触发点停住，解除暂停后接着播放。占卜面板和网络连接继续使用真实时间。
- 回归覆盖连续预言、重猜隐私、解梦人、超时、终局与重连。在隔离 Unity 工程里让两个客户端接入本机房间，一端延后确认，另一端保留结果。第二次结算中断线重连，确认未重播，两端恢复相同的回合余量。

## 自带关键词与战斗中增减守望

- [单位卡的配置入口](SCENE_MANAGEMENT.md)在 Inspector 顶部的「自带关键词」。[守望](../../Assets/GameData/Keywords/守望.asset)提供名称和详细说明。[赋予守望](../../Assets/GameData/Effects/赋予守望.asset)与[移除守望](../../Assets/GameData/Effects/移除守望.asset)可在法术或单位能力的效果槽中复用。
- 单位进场时取得自带关键词，之后独立记录。守望持续至被移除或单位离场，重复赋予不叠加。移除可解除自带守望。隐匿期间只暂停保护，显形后按当前持有的关键词恢复。
- 在隔离工程把守望从守卫移到斥候，验证资产保存和联机卡表导出，再恢复默认配置。Play 回归用临时法术检查堡垒标记的出现和消失。房间测试检查两个座位同步同一个单位的变化。

## 敌我称呼与守望方向

- 英雄标记、单位详情、占卜、战斗日志与胜负都以观看者为准。同屏换手时，即使鼠标留在同一条日志上，内容也会从[己方](Screenshots/DivinationHistory.png)更新为[敌方](Screenshots/DivinationOpposite.png)。联机与单人不会随行动方改变敌我关系。Inspector 和调试信息保留固定座位编号。
- 守望以守卫所属方英雄行为后方，只保护同排左右两格和向后一排相邻三格。八名友军围住守卫时，从[己方视角](Screenshots/WatchOwn.png)和[敌方视角](Screenshots/WatchOther.png)悬停，同样五名友军高亮。法术、反击和隐匿规则保持原样。
- 规则测试与房间测试覆盖两方朝向、正面可攻击、侧后保护和两端预览。Unity 实机演练覆盖同屏换手、固定视角及守望关联高亮。

## 占卜发动与结果提示

2026 年 12 月 15 日 · [金镑占卜提醒](Screenshots/DivinationIncoming.png) · [两种预测同时生效](Screenshots/DivinationWarnings.png) · [连续结算](Screenshots/DivinationResults.png) · [日志回看](Screenshots/DivinationHistory.png)

- 卡牌占卜、灵摆占卜、梦境占卜法、金镑占卜共用提示。对手看到的发动提醒持续到结算，空闲时前 3.2 秒显示在中央。可启示的占卜显示启示使用情况。联机同步公开状态，保留候选牌、答案和预测内容的私密性。
- 旧版角落提示已由[占卜结算暂停](#占卜结算暂停)取代。启示重猜只公布最终结果，解梦人免除惩罚时也显示失败。
- 复测覆盖金镑和梦境同时生效、两次失败、重猜后命中、灵摆失败、命中后选人和悬停回看。截图采用隔离工程的预设局面。

## 启示与占卜家新牌

2026 年 12 月 15 日 · [奇偶与启示](Screenshots/SeerGoldChoice.png) · [选取目标](Screenshots/SeerGoldTarget.png) · [卜杖寻物](Screenshots/SeerDowsingOffer.png) · [发现](Screenshots/SeerDiscover.png) · [再次猜测](Screenshots/SeerRetry.png)

- 新增黄水晶吊坠、卜杖寻物、解梦人、金镑占卜。双方各加每种 2 张，共 17 种、46 张。固定种子 `140836655` 可让双方同时拿到四张新牌。规则和结算顺序见[占卜家百科](../Encyclopedia/Fool9Seer.md#启示点)。
- 启示点从 0 开始，最多 3 点。确认发动时才扣费。房间服务保管奇偶预测、候选副本和正确答案。占卜首次猜错后，只有发动者能看到再次选择的牌面。
- 金镑占卜以对手临时金镑清空前的余额为准。己方回合开始时先回满资源、结算预测和应验，再处理地格火焰。多次预测汇总结果，逐次指定伤害目标。没有可指定的敌人时自动跳过选人。

**Inspector 与导出**　确认早期试玩包的治疗量为 5，后两版为 3。月露和秘术师共用 [TestHeal3](../../Assets/GameData/Effects/TestHeal3.asset)。保存卡牌现在会连同引用的效果、模板和语言表一起保存。Play 中重开时重新读取卡表，正在进行的战斗仍使用开局数值。导出联机配置会更新编辑器已准备的建房服务，包括规则文件内容没变但建房副本过期的情况。卡面文案由客户端语言表提供。

**验证**　256 项规则检查、14 组本机联机测试、5 个场景和 12 次 Play 会话通过。隔离工程单独验证了改动后保存再导出、旧局和新局数值、取消不扣费、启示后重猜、发现抽牌及金镑占卜选人。截图中的预置单位和额外金镑仅用于演练。

## 梦境提醒与战斗日志（旧版，时长已更新）

2026 年 12 月 15 日 · [梦境横幅](Screenshots/DreamWarning.png) · [持续提醒与计时预警](Screenshots/JournalDetails.png) · [被反制的斥候](Screenshots/JournalUnitDetails.png) · [雾幕与护罩](Screenshots/JournalSpellDetails.png)

- 对手发动梦境占卜法后，中央横幅显示约 2.6 秒，随后提示留在发条表上方。拖拽、瞄准或查看详情时只显示侧边提示。英雄苏醒后预测仍然生效，直至下一张牌结算。联机快照只向对手公开有无预测，隐藏预测类型。
- 左侧日志平时保留图标。悬停时可查看事件双方和来源卡牌的费用、基础数值、技能与关键词。牌面说明与手牌共用同一套文本。被反制的牌也能查看。
- 本地双人和联机的三段时限改为 60、70、80 秒，最后 20 秒整只表逐渐变红。单人仍不限时。棋盘列间隙从格宽的 2% 调至 3.5%，行间隙和镜头保持不变。
- 从战斗配置及两副牌组移除星幕、双生契和导引术的失效引用，双方各 38 张、13 种。用 Unity 重新导出联机配置并同步编辑器建房服务。按当前牌组重新核对[固定起手种子](SCENE_MANAGEMENT.md)。

**验证**　243 项规则检查、13 组房间服务测试、5 个 Unity 场景检查和 12 次 Play 会话通过。在隔离工程预置 7 个单位，检查对手施法、换手、苏醒、反制、日志详情与超时换手。正常对局仍空场开局。

## 占卜家的应验

2026 年 12 月 15 日 · [战场与说明](Screenshots/Fulfillment.png) · [梦境占卜命中](Screenshots/FulfillmentDream.png) · [关键词规则](../Encyclopedia/Fool9Seer.md#应验) · [立绘](COURT_ART.md#应验)

1. [战斗配置](../../Assets/GameData/Combat/CombatSetup.asset)开启 Shuffle、Fixed Seed，用 `2965737` 重置本地双人局。双方起手均有三种应验单位和斥候。默认仍随机洗牌。
2. 先部署[命运的解读者](../../Assets/GameData/Cards/TestFateReader.asset)、[占卜俱乐部接待员](../../Assets/GameData/Cards/TestClubReceptionist.asset)和[神秘学爱好者](../../Assets/GameData/Cards/TestMysticEnthusiast.asset)。用灵摆占卜猜对并确认顺序，检查第一张牌进入手牌、金镑加 1、爱好者护甲加 2。结束回合应清除未用的临时金镑。
3. 选择梦境占卜法，命中对方下一张牌的类型。检查对方的牌被反制，抽牌和护甲立即到账。金镑旁先显示灰色角标，下个己方回合回满后再加上奖励。
4. 单位条目共用 [Fulfillment](../../Assets/GameData/Ability/Fulfillment.asset) 模板。玩家目标用 [Draw1](../../Assets/GameData/Effects/TestDraw1.asset) 或 [TemporaryGold1](../../Assets/GameData/Effects/TestTemporaryGold1.asset)，自身目标复用 [Armor2](../../Assets/GameData/Effects/TestArmor2.asset)。数值由效果资产提供，条目描述在 Inspector 中编辑。

**验收**　规则测试 239/239 通过，房间服务测试通过，Unity 检查了 5 个场景、16 种卡牌和 6 张语言表，12 次 Play 会话全部通过。另在隔离工程为双方预置三种应验单位，验证灵摆重排后抽牌、未花奖励到期和梦境占卜的跨回合到账。截图使用预置阵容，正常对局仍为空场开局。

## 守望、共鸣连放与生物火伤

2026 年 12 月 15 日 · [堡垒标记](Screenshots/VigilCastle.png) · [相邻守卫](Screenshots/VigilAdjacent.png) · [两名守卫保护同一目标](Screenshots/VigilGuarded.png) · [共鸣重新瞄准](Screenshots/ResonanceRepeat.png)

1. 守望保护同排左右各一格和身后相邻三格的友军。换手时，保护方向始终朝向守卫所属方的英雄行。把两名守卫放在同一友军两侧，悬停该友军时，两名守卫的外框应同时亮起。将友军向前移一格，确认两名守卫都不再保护它。悬停后排守卫时，只点亮它保护的友军和场外英雄入口。隐匿暂停守望并隐藏堡垒。双视角检查堡垒的位置和尺寸，[八格围满](Screenshots/VigilSpacing.png)时也不应在地砖上绘制守望光环，见[诡秘卡牌风格](COURT_ART.md#守望)。
2. 让斥候积攒 3 点共鸣，在其射线上放置两名敌人，前排剩 1 血。右键斥候，左键击杀前排，检查余额变为 2，后排变为合法目标。误点前排空格不会消耗点数或退出。再点后排，右键退出后剩 1 点。重新开启并用完最后 1 点，瞄准自动结束。联机收到结算后根据单位实例重新检查点数、射线和目标，等待期间取消也会生效。
3. [灰山羊](../../Tests/FireTests.cs)只在所属方回合开始时受所属方的火焰伤害。对手的火不参与比较，也不会重置灰山羊的刷新计时。
4. 可在首回合前用 `BattleRules.SpawnNeutral` 布置没有行动和能力的中立生物。双方回合开始时都取脚下最高火伤。用 P1 的火点燃 5 血生物，P2、P1、P2 三个回合开始后应依次剩 3、1、0 血。伤害来源仍为 P1 的法术，死亡事件和 `DropOwnerId` 记录 P2。直接击杀时归最后一击的来源方。双方镜像都保留归属。本轮只记录归属，默认对局不投放中立生物，没有新增掉落物品或背包。

## 火弹术与燃烧地格

2026 年 12 月 15 日 · [手牌](Screenshots/FireballHand.png) · [拖拽预览](Screenshots/FireballAim.png) · [地格燃烧动图](Screenshots/FireballBurning.gif) · [隐匿受伤](Screenshots/FireballStealth.png) · [卡图与生成提示词](Art/FireballPrompts.md)

双方测试牌组各加 2 张[火弹术](../../Assets/GameData/Cards/TestFireball.asset)，当时每副 38 张。卡面由紫兜帽秘术师施法，出牌只需 2 金镑，无需场上有施法者。使用启封的 `Cell` 目标槽。通过 Create → Mysterious_Cards → Effects → Fire 可新建同类[火焰效果](../../Assets/GameData/Effects/TestFire.asset)。半径 1 包含中心和周围八格，半径 0 只影响中心。

1. 在[战斗配置](../../Assets/GameData/Combat/CombatSetup.asset)开启 Shuffle，勾选 Fixed Seed，填写 `37154664`，关闭随机先手，固定 P2 先手。双方起手均有火弹术、斥候、雾行者、隐秘帷幕。正常对局仍默认随机先手和洗牌。
2. P2 首回合跳过，P1 在 (1,3) 部署斥候。第 5 回合，P2 把雾行者放到 (1,2)。第 6 回合 P1 拖火弹术到角落、边缘和中间，依次亮起 4、6 和 9 格。拖到场外英雄行松手会取消。以雾行者脚下为中心点燃，雾行者依然 3 血，斥候 6 血。
3. 第 7 回合雾行者降到 1 血，仍隐匿 1 回合，斥候仍为 6 血。P2 以斥候脚下为中心再点燃一次。两人均留在原地，第 8 回合斥候只扣 2 血，第 9 回合雾行者阵亡。第 10 回合斥候剩 2 血，第一片火熄灭。第 11 回合第二片熄灭。

每片火焰[独立记录位置、伤害和双方剩余次数](../../Assets/Scripts/Combat/Logic/FireZone.cs)。在当前玩家回合开始、抽牌后，按站位取该方每个单位脚下的最高有效伤害，统一检查死亡，再处理存活者的回合能力。隐匿不阻挡范围效果，危机感知先于护罩，场外英雄不受影响。灰山羊仍只受所属方的火焰伤害。进出格子本身不造成伤害。`IsBurning` 可供后续火焰跳跃查询。

地面和卡面共用 [CourtFire.hlsl](../../Assets/Art/Combat/CourtFire.hlsl) 的焰色、气流与余烬。地面按地砖局部坐标投影，站人时立绘两侧与底部会露出火焰。悬停可查看双方的结算次数。多人房间同步火场状态，视觉动画由各客户端绘制。

[规则及人机测试](../../Tests/FireTests.cs)通过 228 项，房间服务通过 12 组。隔离 Unity 工程检查了 5 个场景，完成 12 次 Play 回归，另用虚拟鼠标在 1920 × 1080 Game 视图复现以上流程。

## 渗透与隐匿

2026 年 12 月 15 日 · [双方前排部署](Screenshots/MistwalkerDeploy.png) · [雾行者详情](Screenshots/MistwalkerTooltip.png) · [对手视角](Screenshots/MistwalkerHidden.png) · [隐秘帷幕](Screenshots/ConcealHand.png) · [卡图与生成提示词](Art/StealthPrompts.md)

两副测试牌组均为 36 张。原牌不变，各加入两张[雾行者](../../Assets/GameData/Cards/TestMistwalker.asset)和两张[隐秘帷幕](../../Assets/GameData/Cards/TestConceal.asset)。本地、联机和人机共用规则。默认继续随机洗牌。牌组扩充后，旧记录里的种子对应旧版牌组。现在用 `2685505` 测月露、雾幕和占卜，`5379702` 测星幕、双生契、导引术和共鸣。

### 在 Unity 中复测

1. [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 保持 Shuffle 开启，勾选 Fixed Seed，填 `5879307`。关闭调试布阵和随机先手，固定 P2 先手，重置本地双人对局。双方起手均有雾行者、隐秘帷幕、斥候、秘术师。
2. P2 跳过首回合，P1 在己方前排 (1,2) 部署斥候。第 5 回合，P2 有 3 金镑。拖雾行者时，双方前排共 13 个空格亮起。松手放到 (1,3)，检查友方边框、入场休眠、3 攻 4 血和闭眼标记旁的 2。
3. 第 6 回合，P1 点选斥候，指向相邻雾行者。界面提示无法指定，点击不消耗攻击。第 7 回合，P2 的雾行者苏醒，剩余 1 回合隐匿。移动到 (2,3) 保持隐匿，普攻斥候后显形。再拖隐秘帷幕给雾行者，花 1 金镑，隐匿至第 9 回合开始。

### 配置与结算

- 单位关键词「渗透」额外开放对面的同类排。近战可选双方前排，远程可选双方后排。消耗出牌方容量，照常休眠和结算启封。没有渗透的单位仍只能在己方部署。
- 在 Create → Mysterious_Cards → Effects → Stealth 创建效果。雾行者用启封、自身和[隐匿 2 回合](../../Assets/GameData/Effects/TestStealth2.asset)，隐秘帷幕用启封、友军和[隐匿 1 回合](../../Assets/GameData/Effects/TestStealth1.asset)。效果时长填 0 表示不会自然到期。再次施加取较长剩余时限。每个目标在所属玩家回合开始时独立计时，场外英雄也适用。
- 隐匿只限制敌方指定。该单位仍占格、阻挡敌方射线，可被友方治疗、加护罩或再次隐匿。范围效果可以命中。新增自动目标槽 `AllEnemies` 可对全部存活敌方角色逐一结算，场外英雄只结算一次，排除晋升材料。测试牌组未额外加入群攻牌。
- 成功普攻、发动主动能力或作为手牌法术施法者成功施法时显形。共鸣和占卜属于主动能力。移动、受伤、被动触发、启封、取消、非法操作和法术被反制均不破隐。隐匿期间暂停嘲讽，显形立即恢复。

[规则测试](../../Tests/StealthTests.cs)和人机对局共通过 220 项，房间服务通过 11 组。另在隔离工程通过 5 个场景检查和 12 次 Play 回归，使用虚拟鼠标在 1920 × 1080 Game 视图实测部署、双方指向提示、移动、攻击、重施隐匿、自然到期及场外英雄。没有生成独立玩家包。

## 斥候与共鸣

2026 年 12 月 15 日 · [牌面与悬浮说明](Screenshots/ScoutResonance.png) · [瞄准和余额预览](Screenshots/ScoutResonanceAim.png)

[斥候](../../Assets/GameData/Cards/TestScout.asset)只保留主动能力 `resonance`。之前关于斥候死亡加甲的记录对应旧版，守卫仍在使用原有的遗响。每名斥候按自己的战场实例保存共鸣。己方单位牌或法术付款后、单位部署或效果结算前，已经在场的斥候各获得 1 点。被反制的牌仍计一次。预览、抽牌、释放能力、取消和非法指令均不加点。睡眠可积攒，苏醒后可连续发动。

### 配置共鸣

在单位卡的「单位关键词」中添加「共鸣获取规则」，可挂多条。共鸣上限填 0 表示不设上限。在 Card Abilities 的主动条目上填「共鸣消耗」，正数表示使用共鸣，独立于普攻次数。仍按该条目的目标、射程、效果和额外金镑或灵性费用校验。斥候沿用 3 格射程，消耗 1 点，引用[单次伤害 1](../../Assets/GameData/Effects/TestDamage1.asset)。同一单位的能力共用该单位的点数。

通过 Create → Mysterious_Cards → Cards → Charge Rule 新建规则资产。只有第一行配置挂在斥候身上。其余配置可在其他单位上复用。

| 获得条件 | 触发时机 | 计数来源 | 生物类型 | 每组数量 | 每次获得 |
|---|---|---|---|---:|---:|
| [己方每打出一张牌](../../Assets/GameData/Ability/ChargeOnPlay.asset) | CardPlayed | Fixed | Unspecified | 1 | 1 |
| [飞刀助手启封](../../Assets/GameData/Ability/ChargeOnDeploy.asset) | Deployed | Fixed | Unspecified | 1 | 1 |
| [飞刀助手的被动，己方若精准击杀](../../Assets/GameData/Ability/ChargeOnPrecision.asset) | PreciseKill | Fixed | Unspecified | 1 | 1 |
| 部署时，初始套牌每有两张人类单位牌 | Deployed | StartingDeck | Human | 2 | 1 |
| 己方回合开始时 | TurnStart | Fixed | Unspecified | 1 | 1 |
| 己方回合结束时 | TurnEnd | Fixed | Unspecified | 1 | 1 |
| 己方回合开始时，每有一名在场人类 | TurnStart | AlliedUnits | Human | 1 | 1 |

按完整组数向下取整。初始套牌按起手抽牌前的单位副本数统计。在场计数包含符合条件的自身和休眠单位，排除场外英雄、已死亡单位及晋升材料。未指定类型时所有单位各计一次。

飞刀助手的启封和被动说明从上表两条固定共鸣规则读取点数。驱动效果在能力条目的 Description 中填写。目标槽 `EnemyCharacter` 可指定敌方单位和英雄，排除材料生物。原有 `Enemy` 伤害槽仍可攻击符合归属规则的材料。改动共享规则会影响所有引用它的单位。联机更新需重新导出 `Server/game.json` 并更新建房服务。

### 复测共鸣

本地双人使用种子 `629464`，固定 P2 先手，不启用预置布阵。双方各在前排中央部署一张斥候。第 3 回合，P2 把斥候移到 (4,3)，打出星幕，再用导引术命中 (1,3) 的敌方斥候。悬停己方斥候显示共鸣 2。右键斥候后再次右键取消，余额不变。再分两次右键斥候、左键敌人，目标生命从 3 降为 1，角标归零隐藏，仍保留一次普攻。

本轮通过 211 项规则检查、10 组房间服务检查、5 个场景资源检查和 12 次隔离工程 Play 回归。另在 1920 × 1080 的 Unity Game 视图用虚拟鼠标验证上述操作。[规则用例](../../Tests/ChargeTests.cs)覆盖组合获取条件、限额、睡眠、反制、护罩、射线、攻移后连发与人机决策。[服务测试](../../Server/Tests/Program.cs)用导出卡表核对双方镜像的独立点数和出手状态。未打包新客户端。

## 12 月 15 日 · 先手、回合提醒和秒表

[联机首回合](Screenshots/TurnAnnouncement.png) · [最后 20 秒](Screenshots/JournalDetails.png) · [自动换手](Screenshots/TurnTimeout.png)

- 教学和人机均由玩家先手，双方不限时。教学保留固定牌序，人机正常洗牌。单人规则集中在 [GameFlow](../../Assets/Scripts/UI/Online/GameFlow.cs)。
- 本地双人和联机使用每局的随机种子决定先手。后手先选开局能力。双方选完，横幅提示当前玩家并显示先手。后续每次换手显示行动方与回合编号。联机由房间统一决定先手及换手，本地双人按 P1、P2 提示交接。
- [回合时长](../../Assets/Scripts/Combat/Logic/TurnClock.cs)按棋盘上显示的回合数分段。第 1–6 回合为 60 秒，第 7–14 回合为 70 秒，从第 15 回合起为 80 秒。开局选技不计时，局内打开菜单、选择能力和占卜都计时。超时清理未提交的指令。占卜已亮牌却未猜按失败处理，已猜则保留结果，不执行未确认的封禁或排序。
- [联机计时](../../Server/README.md#回合计时)以服务器的单调时钟为准，客户端根据最新剩余时长绘制秒表。服务器确认断线后暂停，席位最多保留 90 秒。恢复对局后继续使用原有余量。切图、界面重载及同回合的快照更新都不会重置时长。

**验证**　205 项规则检查、9 组服务测试和 12 次隔离工程 Play 回归通过。另在 Unity 1920 × 1080 的 Game 视图检查了两种单人模式、同屏双人和占卜超时。用编辑器客户端与另一个 WebSocket 连接接入本机房间，实测首回合约 30.08 秒后收到换手消息，双方收到相同的行动方和剩余时长。模拟时钟测试覆盖至第 16 回合。未经过公网隧道，未生成新 Player。

## 12 月 15 日 · 步幅、秘术师与嘲讽

[普通单位](../../Assets/GameData/Cards/)每次移动最多 1 格。双方英雄默认 2 格，在 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的「双方英雄」分别展开 P1 英雄、P2 英雄修改「基础步幅」。小丑的身手敏捷在此基础上加 1 格。对战配置的保存按钮只写入当前配置。卡牌和序列的保存按钮一并保存关联效果、模板及共享语言表。联机导出会保存本局引用的配置与资产，将规则写入 [卡表](../../Server/game.json)，同步已准备的编辑器建房配置。文案随客户端发布。服务程序首次准备或代码更新时运行 `./Server/prepare-host.sh`，调整后重建房间。

- [秘术师](../../Assets/GameData/Cards/TestAdept.asset)只绑定治疗、净化、虚弱，沿用 `heal`、`cleanse`、`mark`。移除启封、蚀印、汲取的条目，保留共享模板和效果。下文包含两格移动、五项主动能力的旧截图和历史验收记录，当前操作步骤见[试玩说明](../../README.md)。
- [守卫](../../Assets/GameData/Cards/TestGuard.asset)的原「嘲讽」已更名为「守望」，保护范围见[守望规则](#守望共鸣连放与生物火伤)。[棋盘](../../Assets/Scripts/Combat/Logic/BoardState.cs)按目标位置实时判定保护。睡眠、耗尽行动不影响保护。守望者之间不互保。场外英雄逐列检查，晋升材料不算友军。法术、主动能力和反击沿用原规则。
- 点击、拖拽、走近普攻和服务端结算共用判定。无法普攻时保留移动和出手次数，悬停提示阻止攻击的守卫。人机绕过受保护者寻找能接敌的目标。

**复测**　[规则测试](../../Tests/TauntTests.cs)在内的 200 项检查通过，7 组本机服务测试通过。隔离副本验证了移除能力条目并保存。Unity 核对 5 个场景、10 张卡和 6 张语言表，12 次 Play 均通过双方守卫徽记、走近普攻、虚弱预览、切图和界面重载检查。联机导出与编辑器建房服务的卡表一致，未生成新 Player。

## 好友房间与内置服务

[创建房间](Screenshots/HostedHostMenu.png) · [启动中](Screenshots/HostedCreating.png) · [创建完成](Screenshots/HostedLobby.png) · [粘贴邀请](Screenshots/HostedJoin.png) · [运行和打包](../../Server/README.md#游戏内开房) · [检查记录](Verification/Hosted.txt)

- Host 版包含 Windows x64 或 Mac 双架构的独立服务端与 cloudflared。游戏在房主点击「创建房间」时启动两个进程。客人粘贴完整邀请即可加入。自定义服务器仍可使用六位码。
- 由房主游戏维持服务生命周期。取消、关闭房间和退出会停止服务。短暂掉线、投降留房和再战沿用当前隧道。
- 两个 Mac 游戏进程完成了真实 Cloudflare WSS 联机。Windows 版完成编译和归档检查，尚未进行 Windows 实机、异地或跨境联机。

## 本地双人、单人和房间联机

[主菜单](Screenshots/RoomsHome.png) · [教学](Screenshots/RoomsTutorial.png) · [房间](Screenshots/RoomsLobby.png) · [P1 视角](Screenshots/RoomsPlayer1.png) · [同一回合的 P2 视角](Screenshots/RoomsPlayer2.png) · [检查记录](Verification/Rooms.txt)

- 联机分开本机视角和当前行动方。服务器使用导出的卡表和共享规则，随机种子仅留服务端，双方分别接收私有快照。首次可通过 [双窗口脚本](../../Tests/LocalRooms.command) 启动。运行与排错见 [房间手册](../../Server/README.md)。
- 本地双人延续换手旋转。单人固定人类为下方 P2，教学以 995545 为种子，双方自动装备占卜能力，完成首次普攻后进入普通人机。电脑按公开战场和自己的手牌评分，只提交通过预览的行动。
- 已通过 193 项规则检查、6 组服务器测试与 12 次编辑器 Play 场景回归。Mac 上以两个独立 Player 在本机回环网络完成创建、入房、准备、开局选择、进场、私有占卜、掉线恢复、手牌部署、投降、再战和离线入口测试。匹配与剧情仅预留入口。

## 开局选择、梦境反制与危机感知

[开局三选一](Screenshots/DreamOpening.png) · [选择预测类型](Screenshots/DreamPrediction.png) · [反制撕牌](Screenshots/DreamTear.png) · [小丑三选一](Screenshots/CrisisChoice.png)

**开局**　先由后手选，再由先手选，可同选一项。选择期间隐藏手牌，禁止出牌、行动及结束回合。确认后仅更新该英雄的本局定义，保留晋升路径，不改共享资产。仅配置一项候选的英雄自动装备，跳过选择。

**梦境占卜法**　[Dream](../../Assets/GameData/Effects/Dream.asset) 配置猜对增加的消化进度与苏醒后的冷却。仅在英雄本回合尚未移动、攻击、使用能力或进退场时可用。右键打开预测，左键选择单位牌或法术牌才扣 1 灵性。右键或 Esc 取消预测界面不扣费。英雄入睡期间无法行动、反击、充当施法者或启动晋升，其他单位和手牌不受影响。

**跨回合预测**　下个己方回合开始时英雄苏醒，冷却从 2 开始，后续两个己方回合开始时依次降至 1、0。对手未出牌时，原预测保留到实际出牌，不能覆盖。首次合法出牌的类型与预测一致则反制该牌，占卜家获得 2 点消化。猜错时自身下一张预测类型的牌会被反制，连错也不扣消化。晋升后仍处理反制，但不给新序列增加消化进度。

**反制与副本**　[Divination](../../Assets/Scripts/Combat/Logic/Divination.cs) 在出牌校验通过后结算预测与出牌者已有的反制次数。相同类型的惩罚可累计，每张匹配的牌消耗一次。双方反制同时落在同一张牌上时，两边都结算，费用只扣一次。该副本进入 `PlayerState.Removed`，记录 `Played` 和 `Countered`，沿用满手溢出的撕牌动画。单位不部署、无启封或遗响，法术效果不入队。满手抽牌仍按原规则计入弃置。

**危机感知**　[BattleResolution](../../Assets/Scripts/Combat/Logic/BattleResolution.cs) 在扣除护罩和护甲前判定规避。双方独立取随机数，预览时不判定。对同一英雄，同一击的直接伤害和附带减益共用一次判定，先处理减益也一样。下一段直接伤害另算一击。判定成功会记录 `Evaded`，免除这一击的伤害和减益，保留护罩与护甲。失败不进入冷却，有护罩则仅挡伤害，减益照常生效。正向效果和零伤害不触发规避。普攻、反击、单独的减益和疲劳伤害均可判定，场外英雄同样适用，规避疲劳不会重置其递增计数。

**验证记录**　181 项规则测试全部通过，含 17 项[占卜与规避测试](../../Tests/DreamTests.cs)。其中单独验证了近战、反击、组合伤害和分段伤害在护罩前的判定顺序。Unity 核对 5 个场景和 6 张语言表，完成 12 次启动、切图、界面重载、双方阵营框检查及编辑状态恢复。隔离工程的 Play 模式还验证了双方独立选项、取消预测、入睡与苏醒、两种反制及[手牌预警](Screenshots/DreamBacklash.png)。为稳定复现，测试临时调配手牌、补齐消化与材料，布置秘术师和带护罩的小丑，并固定首次规避的随机种子。「蚀印」首次被[整次规避](Screenshots/CrisisEvade.png)，[护罩保留且冷却为 2](Screenshots/CrisisCooldown.png)。冷却中再次命中时破罩并降低攻击，生命不变。正式概率仍为 25%。本轮未生成独立包体。

## 愚者途径序列 8 小丑

[魔药配方](Screenshots/MaterialRecipe.png) · [材料上场](Screenshots/MaterialBoard.png) · [收集进度](Screenshots/MaterialProgress.png) · [晋升选择](Screenshots/CrisisChoice.png) · [英雄休眠](Screenshots/MaterialSleepTip.png) · [晋升完成](Screenshots/MaterialClown.png)

[占卜家](../../Assets/GameData/Sequences/Fool9Seer.asset)的 Next Sequence 指向[小丑](../../Assets/GameData/Sequences/Fool8Clown.asset)。两位玩家独立寻材，独立晋升。消化满 10/10 后锁满，场内外都能点击药瓶。配方界面只列出材料图、全名、数量和收集状态。具体流程见[百科条目](../Encyclopedia/Fool8Clown.md)。

《灰雾档案》v2.3.2 导出数据 `normalized/sequences.json` 的 `fool-8` 记录中，`formula.main` 列出成年霍纳奇斯灰山羊独角结晶 1 枚、完整人脸玫瑰 1 朵。费用、棋盘互动和回合数是这款游戏的测试规则。

- **寻材**　确认时一次性支付 3 金镑。在公共区中间三排随机选择两个不同的空格，排除双方已有的单位和玫瑰。位置不足、费用不足、取消和重复点击均不扣费。双方的材料随机流独立，预览不影响抽牌和占卜。
- **灰山羊**　用归属方阵营框、独角立绘和生命值标明。它不计入单位容量，不参与友方自动选取。只有所属方的普攻、伤害能力与伤害法术可以命中。它阻挡双方移动，只阻挡所属方射线，死亡时发放结晶。受伤重置自身刷新倒计时，连续 5 个己方回合开始时未再受伤则换格满血重生。重生不触发死亡效果或结晶奖励。
- **人脸玫瑰**　独立于占位表，不挡移动和射线。普通移动和走近攻击提交后检查整条合法路径，途经及停留均可采集。预览、撤回、提交无效路线和对方移动均不触发。每 5 个己方回合独立换格。任一材料无法换格时原位保留，下个己方回合重试。已取得的材料不会刷新。
- **晋升**　集齐后保留选择时机，确认能力时免费开始。只有英雄休眠，不能行动、反击或担任施法者。英雄仍可受击，阵亡照常结束对局。手牌和其他单位正常运作。按冷却时点在第二个己方回合开始时完成，届时应用新能力。

| 选项 | 规则 | 资产 |
|---|---|---|
| 身手敏捷 | 永久增加 1 格步幅和 1 次移动。两段共享步幅，走近普攻也消耗实际步数。其他多动单位沿用独立步幅 | [步幅修正](../../Assets/GameData/Effects/AgileStep.asset)的 `SharedMovement` |
| 纸牌飞刀 | 英雄在场时每个己方回合限一次，消耗 1 灵性，不占普攻。生成两张零费法术，分别由英雄沿八方向射线造成 1 或 2 点伤害 | [生成效果](../../Assets/GameData/Effects/ConjureKnives.asset)、[轻飞刀](../../Assets/GameData/Cards/LightKnife.asset)、[重飞刀](../../Assets/GameData/Cards/HeavyKnife.asset) |
| 危机感知 | 自动判定，25% 概率规避本次伤害和附带减益。成功后冷却 2 个己方回合。场内外均可触发 | [被动模板](../../Assets/GameData/Ability/Passive.asset)与[规避概率和冷却](../../Assets/GameData/Effects/CrisisSense.asset) |

晋升完成时保留原英雄的编号、生命、护甲、护罩、状态、所在格或退场记录、已有技能及其剩余冷却。灵性上限从 6 增至 8，不额外回复灵性。小丑从 **0/12** 开始，晋升后每两个己方回合自然消化 1 点。旧占卜不再影响消化。

[小丑配方](../../Assets/GameData/Sequences/Fool8Recipe.asset)配置灰山羊生命、刷新周期、晋升时长和两张[材料立绘](COURT_ART.md#小丑魔药材料)。费用、灵性上限增量、消化上限与周期、英雄立绘及候选能力说明配置在小丑序列资产中。两张飞刀衍生牌的 `spellRange` 各设为 4。

- **扮演**　[三条守则](../../Assets/Scripts/Combat/Logic/ClownActing.cs)每项每回合各限一次，换手时重置双方的 `CompletedActs`。完全挡下敌方普攻或反击触发有惊无险 +1，精准击杀触发分毫不差 +1，同一角色从无相邻敌人处主动移至至少两名敌人身旁、普攻、再主动脱离所有敌人触发刀尖起舞 +2。三项可叠加。[快照](../../Assets/Scripts/Network/BattleSnapshot.cs)同步完成状态、已走步数和攻移顺序。
- **晋升补牌**　[晋升完成](../../Assets/Scripts/Combat/Logic/Advancement.cs)时重置该方疲劳，将该方备牌一次性洗入剩余牌库。回合抽牌先于晋升。[CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的 `clownDeck` 提供默认 12 张，好友房自组套牌按玩家选定的 0 至 12 张结算，留空不补牌。见[十种可构筑牌及费用](../Encyclopedia/Fool8Clown.md#小丑备牌)。
- **精准击杀**　[伤害结算](../../Assets/Scripts/Combat/Logic/BattleResolution.cs)比较受击前生命与护甲之和，在伤害事件上记录 `PreciseKill`。护罩、过量伤害、自伤与材料不计。磨利纸牌抽牌、飞刀助手获得共鸣、压轴表演可追加最多两次、永不谢幕回手并成长，均独立于扮演次数。
- **纸牌飞刀**　[生成与成长](../../Assets/Scripts/Combat/Logic/CardKnives.cs)区分 `isKnife` 标签、`isToken` 衍生身份和 `evanescent` 消逝。满手不能发动，余一格时仅保留轻飞刀。己方回合结束移除仍在手中的消逝牌。永不谢幕的永久伤害加成按席位和卡牌 ID 记录，后续同名副本继承。

本次规则用例见[扮演与分段移动](../../Tests/ClownActTests.cs)、[小丑备牌效果](../../Tests/ClownCardTests.cs)和[飞刀与消逝](../../Tests/KnifeTests.cs)。

**验证记录**　164 项规则测试全部通过，含 13 项[材料规则测试](../../Tests/MaterialTests.cs)，覆盖寻材校验、双方同时收集、射线、走近普攻、途经采集、受伤延期、无空位重试、晋升休眠和英雄死亡。隔离测试工程临时设置满消化、5 金镑和 27 生命，布置斥候和临时调为 6 攻的守卫。Play 模式用虚拟鼠标验证付费、穿过玫瑰、只收集一件时防止重复扣费、击杀、免费选择和两次己方回合后晋升。另通过键盘路线的规划、回退和提交接口验证途中采集。界面重载保留材料，切换地图保留休眠倒计时。5 个场景的资源检查通过。两轮共 12 次启动、12 次切图、12 次重载界面、12 次双方阵营框检查和 12 次编辑状态恢复均通过。正式开局数值未改，未打包。

## 英雄资源与诡秘卡牌风格

[青庭半满](Screenshots/ResourceHalf.png) · [满瓶与空灵性](Screenshots/ResourceFull.png) · [暮庭满手牌与悬停提示](Screenshots/ResourceDusk.png)

开发手册第 14.8 节与仓库中的[诡秘卡牌风格](COURT_ART.md#诡秘卡牌风格)记录了角色、棋盘、图标和战斗反馈的共同画法。双方英雄头像旁从左到右为消化进度、金镑与灵性。紫色魔药瓶和青绿色脑形按实际比例向上填充，金币耗尽时变暗。数字始终居中，悬停显示资源名。没有消化上限的英雄只显示金镑和灵性。占卜亮牌时刷新费用，判定时刷新消化进度。

**验证记录**　143 项规则测试、5 个场景检查和 12 次 Play 模式启动、切图与 UI 重载通过。在隔离工程临时设置半满、满额、空值、两位数护甲及满手牌，核对换手前后资源和悬停提示。另在 Play 模式用虚拟鼠标实测占卜亮牌后灵性降至 5/6，猜对后消化进度升至 1/10，下一己方回合恢复至 6/6 并增长到 2/10，连续猜错时进度扣减与规则读数一致。正式对战配置与结算规则保持原样，未生成试玩包。

## 愚者途径序列 9 占卜家

[百科 · 占卜家](../Encyclopedia/Fool9Seer.md) · [能力选择](Screenshots/DreamOpening.png) · [封禁选择](Screenshots/SeerSeal.png) · [牌顶猜测](Screenshots/SeerCards.png) · [牌序确认](Screenshots/SeerOrder.png)

[CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的两位英雄均引用[占卜家](../../Assets/GameData/Sequences/Fool9Seer.asset)，各自的 `entryIds` 数组按展示顺序提供 `readHand`、`pendulum` 和 `dream` 三项候选。各条目使用主动能力模板、Owner 槽及 1 灵性费用。消化上限与自动增长间隔在序列资产中配置。初始 0/10，己方偶数回合开始时 +1。卡牌占卜与灵摆占卜猜中 +1 且清空连错次数，连错从第二次起每次 −1。梦境占卜法猜中 +2，猜错不扣点。达到上限后进度锁满，可以开始[寻找晋升材料](../Encyclopedia/Fool8Clown.md)。

- [卡牌占卜](../../Assets/GameData/Effects/ReadHand.asset) 从对方手牌随机取一个副本，与当前卡表里两种未出现在该手牌中的牌混合展示。猜中后可以选择封禁或放弃，两者都算成功。封禁持续到对方下回合结束，同名的其他副本不受影响。猜中冷却 2，猜错冷却 3。
- [灵摆占卜](../../Assets/GameData/Effects/Scry3.asset) 打乱展示己方牌库顶三张，按原牌顶副本 ID 判定。猜中后按抽取顺序点三张，右键或 Esc 可撤回最后一项，确认后保留牌库其余顺序。猜错立即重洗所有余牌。猜中冷却 3，猜错冷却 2。
- [梦境占卜法](../../Assets/GameData/Effects/Dream.asset) 预测对手下一张牌的类型。[苏醒、冷却与反制规则](#开局选择梦境反制与危机感知)。

每个己方回合至多占卜一次，与进退场互斥。卡牌占卜和灵摆占卜不消耗攻移，无法组成题目时不扣费。每张副本建库时分配编号，重排、洗牌及抽牌保留编号。候选牌仅在当前玩家的占卜窗口显示，亮牌后不可取消或换手。重载 UI 会保留题目和已提交的猜测，未确认的排序可重新选择。同屏测试时另一位玩家仍能看到屏幕。

**复测**　在 CombatSetup 开启 Fixed Seed 并设为 `3`，保持默认洗牌、起手及先手设置。开局 P1 选灵摆占卜，P2 选卡牌占卜。P2 右键头像，三张依次为庇护、雾幕、斥候。选 B 并封禁，换手后 P1 的雾幕有锁标记。P1 右键头像，依次看到斥候、庇护、守卫。猜 B 后依次点击 C、A、B 并确认。P2 下回合卡牌占卜仍在冷却。再次换手后 P1 抽到守卫。默认资产仍随机洗牌。

**验证记录**　143 项规则测试通过，覆盖三张同名牌只认一个副本、六种重排、全库洗混、封禁到期、跳过封禁、冷却与连续失败。Unity 编辑器检查通过 5 个场景和 6 张语言表。Play 模式完成 12 次启动、切图和 UI 重载。另用虚拟鼠标实测场内外发动、封禁与放弃封禁、亮牌后禁止取消、重载后保留判定、撤回并确认牌序、实际抽到重排后的首张、两项交替猜错扣点。复用隔离测试工程，未生成独立包体。

## 编辑卡牌和能力描述

在 Unity 的 Project 窗口选择对应资产。Inspector 的描述栏直接显示简体中文和英文，支持多行输入及撤销。保存项目后，再打开悬浮详情或能力选择查看修改。

| 要修改的内容 | Inspector 位置 |
| --- | --- |
| 三项占卜术 | [Fool9Seer](../../Assets/GameData/Sequences/Fool9Seer.asset) → Candidates → 展开 Entry Id 为 `readHand`、`pendulum` 或 `dream` 的元素。Description 写问题，Success Description 和 Failure Description 分别写猜对和猜错的效果。 |
| 危机感知 | [Fool8Clown](../../Assets/GameData/Sequences/Fool8Clown.asset) → Candidates → `crisisSense` → Description。保留 `{0}%`，界面会代入效果资产中的触发概率。 |
| 卡牌本身 | [卡牌资产](../../Assets/GameData/Cards) → Description |
| 某张卡的单项能力 | [例如秘术师](../../Assets/GameData/Cards/TestAdept.asset) → Card Abilities → 对应 Entry Id → Description |
| 能力的通用说明 | [能力模板](../../Assets/GameData/Ability) → Description。未指定条目描述时才使用模板。 |

「共享键」显示实际使用的语言表和词条。修改任一语言只会更新该语言，所有引用同一个键的位置会同步。当前法术的卡牌与启封说明默认共用一份文案。要单独改一处，先点「独立副本」再输入。全新字段可以点「新建描述」或选择已有词条。提交修改时要包含相应的[语言表](../../Assets/Locallization/Tables)，新增键或更换引用时也要保留键表和资产改动。

能力选择会自动排版正确、失败、连续失败三列。冷却回合数和梦境占卜的消化奖励来自对应效果资产，当前消化进度和连错次数来自英雄。正文不需要重复填写这些数据。描述只改变显示文本，修改其他数值或效果时请同步检查相应描述。

**验证记录**　10 张卡、3 个能力模板和 18 个能力条目均已绑定描述。在隔离工程验证了 Inspector 中文输入、保存、撤销、重做和独立副本。Play 模式临时修改导引术与手牌占卜的描述，核对长句换行、能力卡与英雄详情同步，以及灵摆占卜文案保持不变。中英文占卜流程、143 项规则测试、场景检查和 12 次 Play 会话均通过。

### 百科关键词

关键词的中英文说明保存在 GameTerms 的 `keyword.*.desc`。能力卡上只写效果，悬停相关英雄、场上单位或[手牌](Screenshots/SeerSealedTip.png)时展示解释。

- **封禁**　无法打出这张牌。只影响被封禁的副本。
- **反制**　可以打出，照常扣费，但立即移除该副本。单位不进场，卡牌效果不触发，不进入弃牌堆。
- **护罩**　抵挡一次伤害，无法叠加，负面效果仍会生效。
- **冷却**　每个己方回合开始时，所有仍在冷却的能力各减 1 回合。冷却减到 0 后解除限制。冷却 2 需间隔一个己方回合。

## 满手弃牌

[编辑器实录](Screenshots/HandOverflow.gif) · [撕牌动画](../../Assets/Scripts/Combat/View/HandOverflow.cs) · [裂口着色器](../../Assets/Art/Combat/CardTear.shader)

每次抽牌先处理能入手的牌，溢出的每张牌按抽取顺序公开翻面，停留片刻后从中间撕开。两半分别向外翻转，随费用角标一起下落淡出。手牌满时，打出「占卜」先腾出一格，第一张入手，第二张撕开。空库抽牌只结算疲劳。

复现时将测试配置的固定种子设为 `995545`，关闭初始布阵。连续结束 12 次回合，不打牌。第 13 回合，P2 会看到溢出的斥候。此时再打出「占卜」，导引术入手，庇护撕开。

本轮在复用的测试工程里用 Unity 编辑器 Play 模式验证了上述两种抽牌、重开时多张溢出和跳过动画。131 项规则测试、5 个场景检查、12 次换图和 UI 重载通过。未生成独立 Player。

## 抽牌动画

[回合开始抽一张](Screenshots/DrawTurn.gif) · [占卜连抽两张](Screenshots/DrawInsight.gif)

起手发牌包含先手首抽。之后按每次结算中实际入手的数量播放，已有手牌向左让位，新牌依次落到最右端。牌离开右侧牌库时，牌库计数减一。牌落下时，手牌计数加一。上方对手全程只展示牌背。满手弃置和空库疲劳沿用原有规则。

[HandDraw.cs](../../Assets/Scripts/Combat/View/HandDraw.cs) 中的 `FlightTime` 控制单张飞行时长，当前为 0.60 秒。`DrawInterval` 控制连续出发间隔，当前为 0.21 秒。鼠标移入或按下手牌会让动画直接结束，可立即查看或拖牌。换图和重载界面不会重播已结算的抽牌。

规则测试 129/129 通过。Unity 编辑器完成 12 次换图及 UI 重载。macOS 测试程序在 1440 × 900 和 1280 × 720 下各通过 1,380 项断言，覆盖起手、换手、第十张牌、满手弃置、疲劳、连续抽牌与动画期间拖牌。两次测试均正常退出，退出时仍有 Unity 线程清理提示。

## 月露、占卜和雾幕

当前两副测试牌组各 46 张，三种法术各 2 张。默认随机洗牌。[CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 勾选 Fixed Seed 并重置，种子 `24712719` 让双方[起手拿到三张法术和一张斥候](Screenshots/SupportOpening.png)。只看出牌效果时，保持 Use Placement 关闭。

### 复用效果资产

新卡沿用 [TestUnseal](../../Assets/GameData/Ability/TestUnseal.asset)。金镑写在卡的 Base Cost，启封本身不额外收费。在 Card Abilities 内给 Targets 添加下表中的槽，再把 Effect 拖到 Effects 条目并将 Target Index 设为 0。

| 卡牌 | 金镑 | 目标槽 | 效果资产 | 规则 |
|---|---:|---|---|---|
| [月露](../../Assets/GameData/Cards/TestMend.asset) | 1 | Ally | [TestHeal3](../../Assets/GameData/Effects/TestHeal3.asset) | 与秘术师共用治疗 3，实际回复不超过已损生命。 |
| [占卜](../../Assets/GameData/Cards/TestInsight.asset) | 3 | Owner | [TestDraw2](../../Assets/GameData/Effects/TestDraw2.asset) | 拖到战区即发动。打出后给牌的拥有者抽 2 张，满手弃置新牌，空抽逐次结算疲劳。 |
| [雾幕](../../Assets/GameData/Cards/TestVeil.asset) | 1 | Ally | [TestShield](../../Assets/GameData/Effects/TestShield.asset) | 先于护甲抵挡下一次正伤害，不叠加。零伤害、负面效果和疲劳不消耗护罩，负面效果与疲劳照常结算。 |

在 Project 里通过 **Create → Mysterious_Cards → Effects → Draw** 创建其他抽牌张数的资产。一次性护罩用 **Effects → Shield**。这两个效果也可组合在一个能力上，例如第 0 槽 Owner 绑定抽牌，第 1 槽 Ally 绑定护罩，只需要玩家选一次友军。若单独修改某张卡的治疗量，先复制 TestHeal3 并替换该卡的引用，避免一并改变秘术师。

[雾幕手牌](Screenshots/MistVeilHand.png) · [近排同卡对比](Screenshots/MistNear.png) · [换手远排](Screenshots/MistFar.png) · [悬停状态](Screenshots/MistShieldTooltip.png) · [插画和提示词](COURT_ART.md#月露占卜与雾幕)

### 复现破罩、抽牌与治疗

以下是包含导引术的旧版测试记录。现行牌组已移除导引术，自动回归由 SpellPlayChecks 临时创建。旧版使用固定种子 `75782`，关闭「随机先手」并指定 P2 先手。每步结束后换手，坐标使用棋盘逻辑行列。

1. 第 1、2 回合，P2、P1 分别将斥候部署到 (5,3) 和 (1,3)。
2. 第 3 回合，P2 把两张雾幕分别拖到[己方斥候与场外英雄](Screenshots/MistShield.png)。
3. 第 4 回合，P1 连用两张导引术，每次拖给己方斥候后点选对方斥候。第一次只击破护罩，第二次扣掉 3 生命。P2 英雄的护罩保留。
4. 第 5 回合，P2 把[占卜](Screenshots/InsightArea.png)拖到战区，扣 3 金镑，牌库少 2 张，手牌净增 1 张。
5. 第 6 回合直接结束。第 7 回合，P2 把[月露](Screenshots/MendHeal.png)拖到己方斥候，生命从 3 恢复到 6，实际跳字为 +3。

[验收记录](Verification/SupportSpells.txt)　规则测试 129/129 通过。Unity 在独立副本中完成 12 次 Play、换图和 UI 重载。macOS 测试程序在 1440 × 900 和 1280 × 720 下各通过 1,363 项断言，含重复检查。

## 缩小移动与普攻图标

[原尺寸](Screenshots/EditorFrameTeams.png) · [同布阵调整后](Screenshots/CompactTeams.png) · [远近排和单项行动](Screenshots/CompactActions.png)

左上角的青色短靴和金色短剑共用一块半透明切角底板。按牌面局部坐标计算，两项并列时底板从 70 × 36 缩至 58 × 29，含切角在内占用面积减少约 34%。用掉一项时，底板收至 29 × 29。回归测试从画面采样，检查图标右侧和下方仍能看到立绘。

## 编辑器 Play 模式的阵营框与行动图标

[修复前](Screenshots/EditorFrameBefore.png) · [部署后](Screenshots/EditorFrameSleep.png) · [下个己方回合](Screenshots/EditorFrameReady.png) · [双方布阵](Screenshots/EditorFrameTeams.png) · [验收记录](Verification/EditorFrames.txt)

在 `CombatTest` 的 Game 视图复现了立绘和攻防数值可见、牌框和行动标记缺失的问题。运行时创建的 [CardFrame](../../Assets/Scripts/Combat/View/CardFrame.cs) 已有正确的阵营色，但没有 `CanvasRenderer`。现在通过 `RequireComponent` 在创建时添加该组件。部署后的斥候显示 Zz，进场后耗尽行动的英雄保留阵营框，下个己方回合两者恢复行动图标。

[编辑器回归](../../Assets/Tests/Editor/CombatSessionChecks.cs) 在换图和重载 UI 后临时摆放双方同立绘的秘术师，切换视角检查渲染组件、网格、阵营色和己方行动图标，随后恢复原对局。正常开局布置和行动规则保持不变。

## 45° 透视棋盘与卡面

[微调前](Screenshots/DepthCornersP2.png) · [调整近排后](Screenshots/RanksP2.png) · [同局换手](Screenshots/RanksP1.png) · [验收记录](Verification/Ranks.txt)

- 相机恢复 45° 透视，棋盘近边宽度约为远边的 1.35 倍。战区保留 749 个逻辑像素的高度，卡牌宽度和纵深各占格距的 95.8%。保留最远排和棋盘边界，逐排调整纵深。在 1440 × 900 窗口，最近排从 116.25 增高到 122.17 像素，倒数第二排从约 111 增高到 113 像素，中间几排略微收短。
- 立绘按每排牌面中线的投影宽高居中裁切，同排两侧角色与中列保留同样的画面范围。多选序号跟随牌面顶边，悬停用鼠标射线与牌面求交。普通悬停仍显示详情，按住 Shift 查看大图。
- 试玩包为 `Builds/MysteriousCards-Ranks.app` 和 `Builds/MysteriousCards-Win64-Ranks.zip`。Mac 使用本地临时签名。Windows 包完成构建与解压校验，尚未在 Windows 实机运行。

## 上一版的单次出手和等大棋盘

[同局行动提示](Screenshots/ReadyActions.png) · [对友军施法](Screenshots/ReadyAim.png) · [换手到 P1](Screenshots/ReadyP1.png) · [验收记录](Verification/Ready.txt)

- 每个己方回合，守卫、斥候、秘术师和英雄各有一次移动（至多两格）和一次出手机会。普攻与主动技能共用这次出手。相邻攻击可以保留移动，走近普攻会同时消耗两项。反击、被动效果和为手牌魔法提供站位沿用原规则。自定义单位仍能配置不同的行动次数。
- 牌面保留青绿和珊瑚红粗框，移除顶部三角。己方左上角靴子代表移动，剑代表普攻，右上角紫星代表主动技能。亮色表示可执行，灰色表示仍有余量但条件不足，消耗后图标消失。两项都用完仅压暗立绘，属性与阵营框保留亮度。刚部署的单位单独显示 Zz。
- [BattleOptions](../../Assets/Scripts/Combat/Logic/BattleOptions.cs) 在棋盘同步时检查行动。普攻复用选中和拖拽时的接敌路径，技能复用能力菜单的费用、射线和每个目标槽的预检。施法瞄准期间，角色上角留给选取序号和合法目标提示，合法目标即使耗尽行动也会亮起。取消后恢复原来的状态。
- 45° 正交相机保留地砖和牌片厚度，换手时旋转 180°。上下场外行与格子对齐，战区高度从 735 增至 749 个逻辑像素。两张地图的远、中、近排牌面均约 75 × 101。截图来自临时布阵，正常开局仍只有场外英雄。

当时的试玩包为 `Builds/MysteriousCards-Ready.app` 和 `Builds/MysteriousCards-Win64-Ready.zip`。Mac 使用本地临时签名，Windows 版完成构建与压缩包校验，尚未在 Windows 上运行。

## 上一版的敌我区分和法术目标

[换手前的 P2](Screenshots/TeamsP2.png) · [换手后的 P1](Screenshots/TeamsP1.png) · [选敌军](Screenshots/TeamsEnemy.png) · [选友军](Screenshots/TeamsAlly.png) · [遮挡](Screenshots/TeamsBlocked.png) · [重复选择](Screenshots/TeamsRepeated.png)

- 己方牌顶为青绿 ▲，对方为珊瑚红 ▼。按观察者切换牌边、英雄头像、阵地、场外行、悬停详情与战斗日志的颜色。玩家编号、归属、角色立绘与结算规则保持原样。
- 普攻和法术共用合法目标提示。金色四角代表可选，白框代表当前指向的合法目标。右上角用准星、十字和菱形区分敌军、友军和施法者。场外英雄只点亮合法列。
- 手选魔法和主动技能压暗其余不可选立绘，施法者与已选角色保持原亮度。已选序号放在左上角，同一目标的多个序号排在阵营标记下方。指定施法者之后会根据牌上射程与射线切换高亮，挡路的第一个敌人如果合法仍带准星。自动魔法沿用整片战区提示。
- [CardFrame](../../Assets/Scripts/Combat/View/CardFrame.cs) 与原牌面共用世界空间画布，不接收点击。颜色与候选状态改变时才更新网格。最初的牌顶标记挡住了裁切验收的取样点，已将高度缩至 23/208，保留原检查。测试截图使用临时布阵，其中重复选择用的是双友方目标测试配置。

[验收记录](Verification/Teams.txt)涵盖规则、场景切换、两种分辨率的 macOS 实机检查和 Windows 包校验。试玩包为 `Builds/MysteriousCards-Teams.app` 与 `Builds/MysteriousCards-Win64-Teams.zip`。Mac 使用本地临时签名，Windows 尚未实机运行。

## 夜巡新绘与棋盘

[角色设定与 Q 版对照](COURT_ART.md) · [四人同场](Screenshots/NocturneBattle.png) · [Shift 放大](Screenshots/NocturneZoom.png) · [暮庭](Screenshots/NocturneDusk.png) · [青庭](Screenshots/NocturneTide.png)

四位角色先按常规比例设计，再保留服装、道具和光影方向转换为 Q 版。手牌、棋盘、英雄头像和放大预览共用新切片。两张地图用大色块和较暗的边缘衬托卡牌。修正了第一版实测时星盘在地砖边缘错位的问题，地砖和底板共用相机投影。棋盘几何、行动和结算规则保持原样。

[验收记录](Verification/Nocturne.txt)包含 117 项规则测试、五场景校验和 12 次切图与界面重载。macOS 在 1280 × 720 与 1440 × 900 分别通过 1,259 次断言，包含重复检查。新增断言检查横版地图、图集切片互不重叠、英雄与手牌的绑定以及实际牌面裁切。截图中的四人同场使用测试布阵，普通开局仍只有场外英雄。

本地生成了临时签名的 `Builds/MysteriousCards-Nocturne.app` 和 `Builds/MysteriousCards-Win64-Nocturne.zip`。Windows 版已校验 x64 可执行文件、场景、贴图、双语资源与压缩包解压结果，尚未在 Windows 系统运行。

## 简约属性图标与战斗反馈

**卡面**　棋盘上的攻击和生命图标由 61 缩到 49，护甲由 47 缩到 39，数字字号由 36、35、29 缩到 30、29、25。以上为牌面局部尺寸。角标移向底边，收窄底部渐变。护甲为零时蓝盾和数字一起隐藏，英雄信息区也隐藏零护甲。悬停详情仍提供完整数值。

[拖拽秘术师](Screenshots/CompactPreview.png)时使用基础护甲，预览没有蓝盾。松手后触发启封，[牌面显示 1 甲](Screenshots/CompactUnseal.png)。英雄返场使用实际护甲。[Shift 大图与全场](Screenshots/CompactCards.png)可对照守卫与无甲单位。

**纯数字跳字**　[蚀印命中](Screenshots/FXShot.png)时目标短暂闪红，红色 −3 表示伤害，紫色 −1 表示减益。动作名、技能名和属性名不出现在跳字中，技能名和目标可在战斗日志查看。[近战互伤](Screenshots/FXMelee.png)在双方牌面只显示实际掉血值。[护甲抵挡](Screenshots/FXBlock.png)按护甲与生命分行显示，例如蓝色 −2、红色 −1。完全挡下时只显示扣甲。

- [标记](Screenshots/FXMark.png)用两侧紫雾和紫色负数提示减益。增益和[治疗](Screenshots/FXHeal.png)使用青绿色，[净化](Screenshots/FXCleanse.png)只显示移除的状态数量。悬停可查当前状态和剩余回合。
- [双生契](Screenshots/FXPact.png)分别显示场外英雄受到的伤害和友军获得的护甲。场外同一英雄的七个入口合并为王冠处一次反馈。
- [属性图集](../../Assets/Art/Combat/CombatSymbols.png)只使用简洁的平面图案。左下金色星芒是攻击，右下红心是生命，蓝盾是护甲。棋盘、拖拽预览和 Shift 放大共用图集。费用仍只在出牌前显示。
- [退出游戏](Screenshots/QuitMenu.png)在右上角三线菜单的右下方，提供中英文。独立版直接关闭程序，不保存当前对局。在编辑器中只停止 Play。本轮没有大厅或投降流程。

**实现**　[BattleResolution](../../Assets/Scripts/Combat/Logic/BattleResolution.cs) 在状态事件上保留当时的属性变化和持续时间。[CombatFeedback](../../Assets/Scripts/Combat/View/CombatFeedback.cs) 按真实结算事件定位单位、汇总浮字，不改卡牌数值和行动规则。瞄准、取消和校验失败不产生成功反馈。立绘染色约 0.48 秒恢复，浮字在 1.15 秒内消退，可直接操作下一步。新一次成功结算替换前一组反馈，跳过反馈和重开也会清理。两张地图共用 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的 Combat Symbols，切片见 [CombatSymbols.cs](../../Assets/Scripts/Combat/View/CombatSymbols.cs)。

**本轮验收**　[卡面与纯数字跳字验证](Verification/Compact.txt)通过。规则测试 117/117，5 个场景检查通过。macOS 独立版在 1280 × 720 和 1440 × 900 各通过 1,238 条断言，包含重复场景检查。覆盖斥候从 0 到 2 再到 0 护甲的完整过程、秘术师启封、近战互伤、伤害叠加减益和净化。未改动战斗规则。Windows x64 试玩包为 `Builds/MysteriousCards-Win64-Compact.zip`，已校验 195 个文件，未在 Windows 实机启动。macOS 本机验证版为 `Builds/MysteriousCards-Compact.app`，使用本地临时签名，未公证。

### 上一版 CombatFX 的验证记录

[构建记录、原始提示词与校验值](Verification/CombatFX.txt)。使用独立工程副本，保持当前工程的渲染设置和既有资源引用。规则测试 117/117，5 个场景检查通过，6 种入口各进入和退出 Play 两次，覆盖 12 次换图、12 次重载 UI 和 12 次编辑场景恢复。通过自动键鼠在 macOS 独立进程点击退出按钮，收到退出回调且进程正常结束。未单独点击编辑器版退出按钮。正向攻击加成和零伤害的显示分支使用测试事件，实际卡组未追加测试卡。其余截图来自自动实战用例，含临时布阵。

macOS 独立版在 1280 × 720、1440 × 900、1920 × 1114 三种尺寸各通过 1,231 条断言，含重复的场景和布局检查。Player 日志未检出托管异常、过期临时分配或无效字体引用。Unity 仍提示未使用的景深与 Panini 着色器被裁剪或不受支持，以及退出时的线程回收提示。构建环境缺少 Unity Cloud Diagnostics 凭据，未上传调试符号。

**交付**　Windows x64 试玩包 `Builds/MysteriousCards-Win64-CombatFX.zip` 含中文操作说明。程序、插件、场景、两套语言包和解压后的 195 个文件已校验，未在 Windows 实机运行。macOS 本机验证版 `Builds/MysteriousCards-CombatFX.app` 使用本地临时签名，未公证。保留原试玩包。

## 手牌悬停与操作结束

- **手牌**　[单位](Screenshots/HandTooltipUnit.png)和[魔法](Screenshots/HandTooltipSpell.png)与战区共用 [UnitTooltip](../../Assets/Scripts/Combat/View/UnitTooltip.cs)。鼠标在同一张手牌上停留 0.45 秒后，详情出现在这张牌的上方。更换同名副本也重新计时。按下鼠标、拖拽、移开、失焦或换手即收起。费用不足或[没有施法者](Screenshots/HandTooltipSpellEn.png)时仍可查看。左侧继续展示日志，拖动中只提示落点、目标或无法部署的原因。
- **角色**　左键选中，再点同一单位、右键或 Esc 均取消。点选移动、拖动、普攻、键盘确认和英雄进退场结束后，清除选中、路线、瞄准箭头和高亮。拖回出发格、落在友军或无效位置、在棋盘外松手以及空路线按空格都不花行动。[点选移动后](Screenshots/AfterClickMove.png)可以直接右键使用技能。
- **连续施法**　关闭能力选择、取消选目标、选错技能目标或[完成施法](Screenshots/AfterAbility.png)都解除角色选中。双目标能力选中第一个合法目标后仍等待第二个。第二个目标无效时整次能力取消，不扣费、不触发前段效果。手牌魔法沿用重新选择后续目标的规则。角色仍处于左键选中时，第一次右键只取消。
- **实现**　[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 将切换指令时保留角色和结束时清空角色分开处理。开局、换手、部署和结算不自动选择单位。[CombatUI](../../Assets/Scripts/UI/Combat/CombatUI.cs) 关闭旧详情区域，保留场景引用。操作失败时短暂提示原因。没有修改卡牌数值、玩法结算、场景或资产引用。

**12 月 14 日验收**　[运行摘录和 Windows 校验值](Verification/Hover.txt)。纯规则 117/117。5 个场景检查通过，6 个入口各进出 Play 两次，12 次换图、重载界面和还原编辑场景均通过。macOS 实机用虚拟键鼠在 1280 × 720、1440 × 900、1920 × 1114 分别通过 1,200 条断言，包含重复场景检查。未复现临时分配过期或无效字体警告。Unity 仍输出景深及 Panini 投影着色器提示和退出时的线程提示。构建环境缺少 Unity Cloud Diagnostics 凭据，未上传调试符号。

Windows x64 新包为 `Builds/MysteriousCards-Win64-Hover.zip`，内含中文操作说明。验证了 64 位程序及插件、启动顺序、双语资源和归档内 195 个文件解压后的内容。未在 Windows 上启动，中文字体显示及输入仍需 Windows 实机验证。macOS 本地验证版为 `Builds/MysteriousCards-Hover.app`，沿用本机临时签名，未公证。两个文件均放在本地 Builds 目录，原版保留。

## 打开与操作

从 [Boot.unity](../../Assets/Scenes/Boot.unity) 进入 Play，或在 **Mysterious Cards → Scenes → Open Debug Workspace** 打开四场景联调组合。运行时会留下 Persistent、UI 和一张战斗地图。菜单 **Mysterious Cards → Check Combat Test** 独立检查五个已保存场景、引用和样例数值。不会保存当前场景。

场景职责、Inspector 定位表、开局配置、太虚道藏录实测记录和新增地图步骤见[场景管理与人工调试](SCENE_MANAGEMENT.md)。

- 上下两端对应对手和当前玩家。左侧角落显示英雄生命、护甲、金镑和灵性。右侧角落显示手牌数和牌库余量。右上角三线按钮打开[战斗菜单](Screenshots/BattleMenu.png)，提供日志、重置、语言、重绑视图、跳过反馈、切换地图和重载界面。换图与重载均保留本局和已选目标，清除仍按住的拖拽。
- 零基行列固定以 P2 视角左上为 (0,0)。换到 P1 时该格映射到右下。P1 用珊瑚色，P2 用青绿色。多人随机先手，默认战区留空，悬停单位查看详情，左侧默认展示战斗日志。双方英雄在场外开局，点各自场外行的皇冠或任一宝石即可选中。金边是选中或已选目标，白边是悬停，红杠标出射线阻挡者。休眠、剩余行动和标记层数可在悬停详情中查看。
- **移动**　左键点己方单位，再点[高亮空格](Screenshots/ClickMove.png)移动，或直接拖到该格松手。点其他己方单位可以切换选择。右键取消当前选中和规划。
- **近战**　左键选中己方单位再点[可攻击的敌人](Screenshots/ClickAttack.png)，或直接拖到敌人身上松开。若需要走近，先按金线走到落脚格再攻击。场内目标互伤，场外英雄不反击。无效目标不消耗行动。
- **主动技能**　未选中时右键点有主动能力的己方单位，用左键选能力和目标。最后一选立即结算，无手选目标的技能直接发动。已经选中单位时，第一次右键只取消。选能力或选目标期间按右键或 Esc 放弃本次指令，已经选了第一个目标也不扣费。
- **英雄**　拖左下角头像到己方后排空格进场，拖后排英雄到己方场外行退场，再次进场只能拖回原格。
- **出牌**　从下方拖手牌，按下后移动 8 个逻辑像素开始预览。合法位置松手就部署或施放，选多个目标时在最后一选结算。单击手牌不会出牌。右侧圆形 **结束回合** 交给另一方并走真实刷新入口。**重置** 创建全新测试局。**重绑视图**、**跳过反馈** 和语言切换只影响显示。
- 推荐横向窗口。地图等比铺满，牌面按实际相机投影，角落信息和手牌随窗口缩放。测试文字依赖设备提供的中文字体。菜单内显示最近四条结算记录。

## 战斗日志与角色操作

- **日志**　[左侧图标列](Screenshots/JournalIcons.png)显示最近六次行动，最新在上，阵营色表示行动方。叠牌、交叉线和星芒分别表示出牌、普攻和主动能力。悬停可看回合、行动方、[打出的牌与依次选中的目标](Screenshots/JournalTargets.png)、[普攻双方](Screenshots/JournalAttack.png)或[施法者、能力与目标](Screenshots/JournalAbility.png)，移开就收起。滚轮可[回看旧记录](Screenshots/JournalHistory.png)。[BattleJournal](../../Assets/Scripts/Combat/View/BattleJournal.cs) 对每次成功指令最多记录一次。纯移动、进退场、反击、启封、遗响、取消和失败均不单列。菜单保留结算明细。换图和重载保留记录，重开清空。
- **键盘**　左键选中后按 WASD 逐步规划。W 始终朝屏幕上方，对照 [P2](Screenshots/KeyboardPath.png) 与 [P1](Screenshots/KeyboardPathP1.png)。按住一个方向，在 75 毫秒内按下垂直方向算一次斜走。先松 W 再按 D 会预览两步折线，按 A 撤回最后一步。长按不会连续走格。友军、敌军均挡路，允许斜穿角。越界、占位或超出步幅会提示原因并保留此前的合法路径。空格一次提交整条原路线，空路线仅解除选中。右键清空选择和路线，重新左键点格改用鼠标预览。失焦、打开菜单或重载界面也会清除未提交路线。
- **选择能力**　[CombatOrders](../../Assets/Scripts/UI/Combat/CombatOrders.cs) 处理左键选中、WASD 规划、右键选技、头像拖动和选择层输入。[AbilityCarousel](../../Assets/Scripts/Combat/View/AbilityCarousel.cs) 只统计角色拥有的主动能力。两项[绕中线排开](Screenshots/AbilityPair.png)，三项[全部展示](Screenshots/AbilityTrio.png)。秘术师有五项，每次[显示三张](Screenshots/AbilityChoice.png)，使用滚轮、方向键、左右箭头或横拖[循环轮转](Screenshots/AbilityRotated.png)。轮转中经过指针的卡不会被误选。配图复用现有法术图集和角色立绘，图案与印章只用于识别能力。
- **可用性**　[条件不满足](Screenshots/AbilityBlocked.png)的能力仍显示费用、目标、效果和原因。即使[两项里只有一项可用](Screenshots/AbilityOneReady.png)，也需玩家选择。天生只有一个主动能力时，免选目标就发动，需手选则直接开始指向，不可用时显示原因。被动效果沿用原触发时机。选择层使用只读预览，翻看和取消不花费资源、不占手牌、不记行动。
- **验证方式**　[上一版输入验收摘录](Verification/Controls.txt)覆盖三种窗口尺寸。[键盘测试](../../Assets/Tests/CombatControlsChecks.cs)对两个视角逐帧输入按键，并检查预览、撤回、取消和提交。使用 Input System 虚拟鼠标和键盘操作实际 Player，在临时角色副本上测试一至三技能和特殊近战。普通对局的单位、牌组、规则、场景和已有资产引用保持原样。保留场景内旧按钮的序列化引用，运行时隐藏旧操作并撤掉事件绑定。按住 Shift 查看战区大图时临时使用左侧。

首次启动测试发现中英文表中已有 `test.clickMove`，重名导致界面初始化失败。已复用原词条，并为[场景检查](../../Assets/Tests/Editor/CombatSceneChecks.cs)增加重复键检查。12 月 13 日签名版三个尺寸各通过 1,168 条断言，未复现过期临时分配或无效字体引用。日志仍有退出时的线程提示和未使用的 URP 景深、Panini 投影着色器裁剪提示。测试在隔离工程执行，未操作正在编辑的窗口。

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

### 透视投影与换边

[四角布阵 · P1](Screenshots/RanksP1.png) · [同局 P2](Screenshots/RanksP2.png)

卡牌和数字平铺在 3D 地砖上。下沿保留攻击、生命和非零护甲，上沿只在需要时提示行动、休眠和目标。悬停或按住 Shift 可查看角色名。

验收进程在临时布阵中填入三个角，实际拖动手牌到最后一角的靠外位置，验证预览、提交、换边及边列治疗瞄准。默认对局仍仅有场外英雄。两张地图、两方视角都检查了全部 49 张牌的理论牌心与 196 个角点，实际出场单位另查世界画布四角、相机绑定、三个数字与鼠标穿透。

### 操作与回归

[同一局换手前](Screenshots/ViewP2.png) · [换手后](Screenshots/ViewP1.png) · [P1 悬停](Screenshots/HandExpandedP1.png) · [P2 悬停](Screenshots/HandExpandedP2.png) · [庇护选场外英雄](Screenshots/DeployEventHero.png)

[暮庭开局](Screenshots/TableDuskWide.png) · [青庭开局](Screenshots/TableMist1280.png) · [满手十张](Screenshots/DeckFull.png) · [悬停预览](Screenshots/HandTooltipUnit.png) · [双目标技能](Screenshots/CombatTargetsZh.png) · [资源及完整提示词](COURT_ART.md)

- **视角**　[BoardGeometry](../../Assets/Scripts/Combat/View/BoardGeometry.cs) 保持 45° 俯视。本地换手时 Persistent 的相机在 0° 和 180° 两个水平朝向间直接切换。场上牌片跟随相机换向，资源和手牌始终正放，背景两侧的道具互换，粒子继续向屏幕上方漂移。棋盘阵地和场外七个入口随观察者换边，地砖与战斗数据保留原行列。
- **同局对照**　将斥候移到 (3,1) 后，分别从 [P2](Screenshots/ViewP2.png) 与 [P1](Screenshots/ViewP1.png) 看同一局。斥候从屏幕左数第二列转到右数第二列。卡牌、部署、普通移动、近战和法术瞄准共用投影及反投影。切图和重载 UI 都保留本局观察方向。本地双人按行动方选择视角，房间联机和单人模式按本机身份固定视角。
- **手牌**　[HandFan](../../Assets/Scripts/Combat/View/HandFan.cs) 让对手的牌背和己方的卡图分别收在两端。底部整排显示卡图和两种费用，悬停时整手上移，停留 0.45 秒后在牌面上方显示名称、费用、数值及说明。逆旋转命中从最上层开始，按下时锁定手牌实例。[十张收起](Screenshots/DeckFull.png) · [悬停放大](Screenshots/DeckFullExpanded.png) · [拖牌回缩](Screenshots/HandSelection.png) · [松手后](Screenshots/HandConfirmed.png)。移开鼠标或拖出手牌即收起。拖牌时对整手卡图做四向采样柔化并压暗，被拖出的位置更淡。松手或取消后恢复清晰。多选目标尚未选完时保持收起，为英雄行留出位置。资源、牌库和回合按钮由 [TableDisplay](../../Assets/Scripts/Combat/View/TableDisplay.cs) 绘制。
- **操作**　选中单位、英雄或拖出手牌才展开相关操作。多目标选择中打开菜单会隐藏瞄准线并隔离棋盘输入，关闭后继续选择。调试按钮和详细结算记录收进菜单，终局可直接复盘或重开。手牌上限、回合、战斗与胜负规则未改动。
- **验收**　[12 月 13 日签名版记录](Verification/Unity.txt) 包含三个窗口尺寸各 1,168 条断言、五场景检查与 12 次编辑器会话。对地砖世界包围盒做实际相机投影，1440 × 900 下暮庭近边 664.4、远边 481.6 像素，两图和两方的比值均约为 1.38。测试还覆盖收起与升起时的十个手牌位置、同名副本、拖牌第一帧、连续打出守卫和庇护、场外英雄选取及取消。额外使用五种虚拟窗口计算像素取整后的命中，实际启动的窗口尺寸见下表。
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
| 3 · P2 | [导引术](../../Assets/GameData/Cards/TestChannel.asset)先[拖给己方斥候](Screenshots/SpellSource.png)，再[点击敌方斥候](Screenshots/SpellCaster.png) | 射程 4，[造成 3 点伤害](Screenshots/SpellHit.png)。施法者还可移动 1 次、攻击 1 次，玩家剩 1 金镑。 |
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

[默认开局](Screenshots/DeckOpening.png) · [对方首回合](Screenshots/DeckTurn.png) · [手牌悬停](Screenshots/HandTooltipSpell.png) · [同名牌拖拽预览](Screenshots/HandSelection.png) · [松手后](Screenshots/HandConfirmed.png) · [下回合恢复](Screenshots/HandRecovery.png)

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
| [DeckData_SO](../../Assets/Scripts/Cards/Data/DeckData_SO.cs) 和 [DeckRules](../../Assets/Scripts/Combat/Logic/DeckRules.cs) | 读卡牌引用，验证双方卡表后再发起手牌，按玩家使用独立牌序。4、3、2 级档案同卡上限为 2，1、0 级为 1。构筑按稳定 ID 合并统计。只有这份测试配置关闭 Enforce Copy Limits，以允许每种 5 张。正式构筑需同步更换牌组并恢复校验。 |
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

**用十人布阵复现第 17 回合获胜的实机测试**

1. 第 1、2 回合各进场一次，P2 选 (6,5)，P1 选 (0,1)。第 3 回合 P2 英雄从 (6,5) 移至 (4,4)，秘术师从 (6,3) 移至 (4,3)。结束回合。P1 英雄从 (0,1) 移至 (2,3)，结束回合。
2. 第 5 回合从 (4,4) 拖向 (2,3)。P2 英雄走到 (3,3)，双方互伤至 28。秘术师治疗己方英雄至 30。两名角色本回合都已出手，无法再次普攻或发动能力。
3. P1 后续回合直接结束。第 7、9、11、13、15 回合，P2 英雄各普攻一次，秘术师各发动一次蚀印。每轮造成 5 点伤害。第 17 回合对方英雄剩 3 生命。最后一次蚀印击杀 P1，[P2 获胜](Screenshots/ReadyHeroResult.png)，技能附带的标记不再结算。
4. 平局另用临时开局副本，两位英雄仅在这个测试里设成 2 生命并相邻互攻。原资产保持 30 生命。纯规则还覆盖 P1 获胜、护甲吸收、回合开始触发致死和状态到期致死。

[英雄接敌](Screenshots/HeroAim.png) · [致命一击](Screenshots/HeroLethal.png) · [胜负画面](Screenshots/HeroResult.png) · [英文结果](Screenshots/HeroResultEn.png) · [同步死亡平局](Screenshots/HeroDraw.png)

### 镜像寻路、拖拽近战和技能指向

重置后选中 (5,3) 的斥候。对照如下两条路径，向两侧走会先靠近目标列。首选方向被单位挡住时，改先经过 (4,3)。P1 反向推进也遵守相同规则。

| 悬停位置 | 预览与实际路线 | 屏幕记录 |
|---|---|---|
| 左上 (3,2) | (5,3) → (4,2) → (3,2) | [左侧](Screenshots/MirrorLeft.png) |
| 右上 (3,4) | (5,3) → (4,4) → (3,4) | [右侧](Screenshots/MirrorRight.png) |

1. 重置后让 P2 秘术师从 (6,3) 移到 (5,4)，再让 (5,3) 斥候移到 (3,3)。拖动 (5,2) 斥候，悬停 (3,2)。原算法先发现经 (4,1) 的等长折线。现在[直线预览](Screenshots/StraightPath.png)为 **(5,2) → (4,2) → (3,2)**。在终点松手即走完两步，移动剩 0 次，攻击仍有 1 次。
2. 结束回合。将 P1 的 (1,3) 斥候拖到 P2 的 (3,3) 斥候。[接敌预览](Screenshots/DragAttack.png)显示停在 (2,3)，攻击 #5。松手后，攻击者消耗一次移动和一次攻击，双方各剩 3 点生命。等到下个己方回合，再次从 (2,3) 拖到同一敌人，双方同死并触发遗响。贴身普攻只消耗攻击。
3. 敌友均挡住经过格和落点，斜走允许穿角。一次移动走不到邻格、路径失效或行动受限时，整条指令被拒绝。所有单位都能走近后普攻。已经移动过的单位只能对相邻目标普攻。

[BoardState](../../Assets/Scripts/Combat/Logic/BoardState.cs) 的 `FindPath` 和 `FindApproachPath` 按步数逐层搜索。等步时先比较累计格子代价，再比较各步到起终点连线的累计偏离，仍相同时偏好少转弯的路径。可传入非负的 `cellCost`，目前两张地图均使用默认零代价。它只供等步路线择优，未加入地形效果、额外步耗或自动走更长的绕行路线。

评分仍相同时，先按目标所在左右方向检查邻格。两行一列会先斜走，一行两列先横走。对角和直线路线仍然优先保持笔直。起点终点同列且直行被堵时偏向棋盘内侧。正中列两侧完全等价时沿用左侧优先。

[CombatManager](../../Assets/Scripts/Manager/CombatManager.cs) 缓存开始拖动时的指令，预览和松手共用该路径。[BattleRules](../../Assets/Scripts/Combat/Logic/BattleRules.cs) 提交时复核路径、目标、次数和技能费用。走近、普攻和反击共用一个结算编号。[接敌测试](../../Tests/ApproachTests.cs) 包含预览后路径被占、穿角、同死及行动次数检查。

### 竖版卡牌、抛物线与多目标指向

[早期布局](Screenshots/BoardBefore.png)与[当前调试布阵](Screenshots/RanksP2.png)均为 1440 × 900 窗口。战区在逻辑画布上从 y=63 延伸到 y=812，上下留给场外英雄入口与手牌。两道细金线分开各方两排阵地和中间三排公共区。

[BoardCard](../../Assets/Scripts/Combat/View/BoardCard.cs) 在单位根节点的薄牌片顶面放置世界空间画布，厚度 0.012，牌宽与纵深均占格距的 95.8%。牌面不挂事件射线检测器，图形也关闭鼠标命中。每个 UnitView 复用自身的画布。[浮牌](../../Assets/Scripts/Combat/View/CardPortrait.cs) 由覆盖层绘制，按住时不占格，也不会申请 UnitView。地砖厚 0.067，底图位于棋盘原点下方 0.20。地图外围不生成桌沿、包角或装饰框。

| 地图 | 远排卡面 | 中排卡面 | 近排卡面 | 世界格宽与平均纵深 |
|---|---|---|---|---|
| 暮庭 Combat | 68.30 × 89.71 | 77.57 × 99.77 | 88.40 × 122.17 | 1.15 × 2.12 |
| 青庭 CombatTest | 68.28 × 89.71 | 77.55 × 99.77 | 88.38 × 122.17 | 1.09 × 2.01 |

表中卡面尺寸以 1440 × 900 窗口的逻辑像素计。先按相机空间深度等比划分七排，再把中间分界线略向远端移动，给近排留出更多纵向空间。换边时重新分配各排纵深，保留棋盘坐标和攻击距离。上下两端各留 32 个逻辑像素给场外英雄行。

- **卡面下沿**　已部署单位与拖拽浮牌都保留左下攻击、右下生命和生命上方的护甲。生命沿用受伤和上限变更的颜色。多选序号与短暂结算提示使用上沿。
- **虚化处理**　取消整条不透明数值底板。下沿的半透明渐变在右侧向上延伸，托住护甲值。三个数字加柔和投影。数字本身保持清晰。每张地图共用一张渐变纹理，随 BoardView 释放。下方手牌悬停时展示完整数值与说明。
- 在 [GameData/Cards](../../Assets/GameData/Cards) 给卡牌的 Artwork 指定矩形 Sprite，再进入 Play。[CardPortrait](../../Assets/Scripts/Combat/View/CardPortrait.cs) 按实际画框居中裁切，建议把角色面部放在中上部。七张测试牌和一张共用英雄图已接入。未配置插图时战区牌片显示深色底和数值，手牌与放大详情使用几何纹章。
- 拖拽攻击与主动技能都从己方牌心出发。指向合法单位时固定到对方牌心，指向无效位置时灰色箭头跟随指针。整格可命中。世界空间的 LineRenderer 画出箭身，起点和箭尖按同一条曲线投影。金色折线单独显示实际移动路线。
- [AimCurve](../../Assets/Scripts/Combat/View/AimCurve.cs) 以屏幕上两端的匀速连线为基准，竖直高度按 `4H × t × (1 − t)` 变化。这里 t 是归一化的飞行时间，世界高度 H 按相机俯角和棋盘比例反算，最大屏幕抬升取端点距离的 19% 与 60 逻辑像素的较小值。[TargetArrow](../../Assets/Scripts/Combat/View/TargetArrow.cs) 的两层 LineRenderer 各用 33 个顶点，箭尖沿着落点切线。每个顶点按自己的高度沿相机视线求交。中列竖直瞄准时箭身中央加宽表现高度。这是瞄准预览，伤害仍按既有规则即时结算。
- 汲取先点敌人，金底 **1** 标出已经选定的伤害目标。指向合法友军时描边 **2** 预览治疗目标，点下即结算。操作浮层同步列出名称和编号。取消清空序号，换图保留已选目标并重算瞄准位置。

**快速试拖**　启用十人布阵后将 P2 斥候从 (5,3) 移到 (3,3)，结束回合。按住 P1 的 (1,6) 斥候，拖到刚才的 P2 斥候上。松手会按预览走近并互伤。右键可取消，保留行动次数。

[斜向接敌](Screenshots/ParabolicAttack.png) · [同列接敌](Screenshots/DragAttack.png) · [水平贴身](Screenshots/AdjacentAttack.png) · [斜向贴身](Screenshots/AdjacentDiagonal.png) · [对敌施法](Screenshots/SkillAim.png) · [汲取双目标](Screenshots/CombatTargetsZh.png) · [换图后](Screenshots/CombatTargetsMap.png)

### 所有单位共用行动规则

移动和攻击分别计数。每回合基础移动一次，三种单位最多一格，英雄最多两格。普攻和主动技能合计一次，可以先移动再出手，也可以先出手再移动。治疗、净化也消耗一次攻击，技能另查灵性、目标和射线。反击、启封和遗响照常自动处理。ActionType 仍用于部署排、显示和卡牌分类，不再决定行动顺序。

- **拖到敌人只普攻**。目标不相邻且能在本次移动内接敌时，松手后同时花一次移动与一次攻击。已经相邻只花一次攻击。即使有可用技能，也不会弹出技能选择或自动消耗灵性。空闲时单击敌人不攻击，选中己方单位后再点合法敌人可普攻。
- **选技能**。未选中时右键点己方多技能角色，左键选择主动技能，再依次点击合法目标。施法会用当前所在格检查射线。无手选目标则直接发动。守卫和斥候的样卡未添加主动技能，测试中用临时副本验证了有主动技能的近战角色。
- **[移动后施法](Screenshots/ReadyRangedAdvance.png)**。P2 先手把 (6,3) 的秘术师沿 (5,4) 移至 (4,3)，直接右键点秘术师并左键选蚀印，点击 (1,6) 的斥候。目标生命 6 → 3，攻击 3 → 2。P2 灵性 6 → 5，秘术师本回合行动耗尽。
- **[隔回合走近普攻](Screenshots/ReadyRangedApproach.png)**。P1 让秘术师前进到 (2,3)，再交回 P2。P2 从 (4,3) 先用标记，本回合再拖向敌人无法出手，也不会自动移动。下个己方回合拖向敌方秘术师即可走近普攻。

[双远程残局回归](../../Tests/CombatTests.cs)保留了自定义多次攻击的规则用例。这个案例覆盖了旧互锁妨碍追击的情况。这个独立规则用例没有英雄，正常开局以英雄阵亡判定胜负。未设置回合上限或防绕行规则。

### 历史记录 · 7×7 战区与十人布阵的首回合接敌

本轮按新的确认试用 **7 行 × 7 列战区**，覆盖手册第一版 5 行的尺寸。最上和最下各一行是玩家场外位置，合计显示 9 行 × 7 列。只有中间 49 格可走、可放单位。上下玩家行在英雄处于场外时可选取。两张图采用同一套坐标和开局配置。

| 从上往下 | 归属与用途 |
|---|---|
| P1 场外 | 英雄在场外时，七列均可瞄准，普通单位不可进入 |
| 第 0、1 行 | P1 后排、前排 |
| 第 2、3、4 行 | 三排公共区，开局全部留空 |
| 第 5、6 行 | P2 前排、后排 |
| P2 场外 | 英雄在场外时，七列均可瞄准，普通单位不可进入 |

十名普通单位保留原顺序，按 180° 旋转对称摆放。守卫、斥候、秘术师均每回合移动一次，每次最多两格。每回合可出手一次，秘术师主动能力射程仍为三格。新建单位资产默认使用一次两格，规则层继续支持其他数值与状态修正。

| 场地与移动配置 | 开局至少一名近战已贴邻 | 每方首回合可贴邻的普通近战单位 | 每方可原地命中敌人的秘术师 |
|---|---|---|---|
| 旧 5×7 测试布置，每回合两次两格 | 是 | 4/4 | 1/1 |
| 新 7×7 对称布置，假设仍能移动两次 | 否 | 4/4 | 0/1 |
| 当前 7×7，每回合一次两格 | 否 | 0/4 | 0/1 |

[逐单位距离与射线计算](Verification/Spacing.txt) 按单个单位独自试走、其他单位不动计算。每个单位都从开局位置重新计算，没有把四人同时移动当作一次可行方案。新前排相距四格，走三步才能相邻。前两步不足以贴身，防守方若停在原位，主动推进的一方最早在自己的第二回合接敌。若先手走满两步，后手只需前进一步就能反击。这里的接敌指近战贴邻。解除互锁后，秘术师首回合就有射击机会。P2 走到 (4,3) 可命中 (1,3) 或 (1,6)，走到 (4,4) 可命中 (1,1) 或 (1,4)。

**首回合平衡观察**　上一版尚未加入英雄时，使用 CombatSetup 在 Unity 中独立重开四局，逐一验证上述四组落点和目标。每局对同一目标连用两次蚀印，花费 2 灵性。三个斥候各自在对应的测试局中从 6 生命降至 0，守卫在另一局中耗尽 3 甲，剩 7 生命。先手有机会在对方行动前击杀一名斥候。普通单位配置现由 Use Placement 控制，默认关闭。没有针对这些结果改动任何旧数值。[逐局结果](Verification/Spacing.txt)

[布阵全景](Screenshots/CombatTest.png) · [首回合移动范围](Screenshots/CombatAdvance.png)

### 历史记录 · 从重置后的十人布阵复查

先让 P2 的斥候从 (5,3) 走到 (3,3)，秘术师从 (6,3) 走到 (4,3)。结束回合。P1 依次将 (1,3) 斥候走到 (2,3)、(1,4) 斥候走到 (3,4)、(0,3) 秘术师走到 (1,3)，再结束回合。下面各项从这个第 3 回合的局面单独复查。

| 操作 | 预期 |
|---|---|
| (3,3) 斥候移动到 (2,4) | (2,3) 和 (3,4) 有人，仍可一步穿角。移动用尽，仍可近战。 |
| (4,3) 秘术师选蚀印，悬停 (1,3)，再点击 (2,3) | 友军 (3,3) 不拦截。敌军 (2,3) 阻挡后方，自身可以被命中。点击立即造成 3 点伤害并施加标记，扣 1 次攻击和 1 灵性。 |
| 选汲取，先点 (2,3) 的敌军，再点 (3,3) 的友军 | 第一槽后不扣费，第二槽允许满血。第二次点击后敌军损血，实际治疗为 0，只剩一次移动。 |
| 治疗或净化点选 (3,3)，再尝试移动 | 只消耗一次攻击与技能费用。仍可移动，移动后本回合行动耗尽。 |
| (3,3) 斥候分两个己方回合拖到 (3,4) | 第一次双方各剩 3 生命。第二次同死，先腾空两个格再按入场顺序发动遗响。双方最早存活的友军各得 2 甲。 |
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
| 测试表现和本地化，已接入 | `CombatManager` 读取 SO、收集意图并记录结算事实。UI 场景的 CombatUI 更新控件和战斗提示。新输入系统按虚拟画布命中单个格或控件。45° 透视相机与倒角地砖，`BoardView` 创建并复用 `UnitView`。直接读取场景引用的两种语言 StringTable，切换不修改工程全局语言或共享资产。 |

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
| 独立 macOS Player | **构建通过，三个尺寸各 1,200 条断言通过** | [结果摘录](Verification/Hover.txt) · [验收代码](../../Assets/Tests/CombatPlayChecks.cs)。1440 × 900、1280 × 720 和 1920 × 1114 均以退出码 0 结束。包含重复的层级检查。使用虚拟鼠标和键盘验证大图、语言、扇形手牌、移动、拖拽和技能选取，其余操作使用按钮回调和选格入口。 |
| 序列化与版本控制 | **检查通过** | [比对结果](Verification/Assets.txt)。原 202 个 GUID 与对应的 .meta 全部保留。新增一个验收脚本及其 GUID，中英文各追加 7 个词条，原语言条目未改动。五个场景文件未改动。原 PNG、GameData、Logic、ProjectSettings 和 Packages 保持不变。 |

### 验收对照

| 手册项 | 实际验证 |
|---|---|
| C-01 至 05 | 纯规则通过。共享定义隔离、消耗护甲、移除护甲、零上限死亡、禁止隐式复活。 |
| C-06 至 13 | 纯规则通过。步幅与次数、穿角、路径阻挡、边界、八向近战、同死互伤、攻移顺序。Player 另执行穿角和两次近战。 |
| C-14 至 24 | 按最新行动规则回归。移动和攻击可先后穿插、攻击次数共享、增益、贴身、辅助耗次、被动方、八条射线、越程、偏斜和阻挡。Player 另执行施法后撤退、移动后施法、同回合第二次出手拒绝、换手恢复和非法射线。 |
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
| 投影判定与地图美术 | 检查 63 个位置在格底与牌面高度上的投影、49 个地砖实体的格心、84 条内部格边、两侧战区外缘、两张底图及其着色器引用、各自的两组环境粒子和八张不同的 Sprite。 |
| 竖版布局与卡图 | 检查两张地图的双向视角，49 格与 14 个玩家位不重叠，竖牌四角可命中、静止时所有操作按钮避开战区。Shift 大图松开后恢复，选择和本局状态不变。临时使用带色带的宽图与偏心 Sprite，读取 Player 截图像素，检查卡图居中裁切、上沿中央留白与侧栏同步。验收后恢复原图，不写回资产。 |
| 牌心吸附与抛物线 | 虚拟鼠标经过同一合法目标的四角和中心，检查两端和曲线中点不漂移。对受测轨迹按 129 个时间点核对高度。对场景中两层 LineRenderer 的每个顶点复核世界坐标及相机投影。另用 1 × 1.6 的格子测试八方向、距离 1 和 3 共 16 组。 |

这些编号是不同层级的行为验证。C-38 检查的是视图实际使用的生命值与颜色函数。C-43 覆盖当前 Canvas 和棋盘的点击分流，未模拟任意第三方浮窗。未通过 Unity Test Runner 运行 NUnit 套件，未做真人连续操作、其他平台构建、长局压力或正式联网验证。

### 实机画面

俯视棋盘可查看[小窗口暮庭](Screenshots/CombatTest1280.png)、[小窗口青庭](Screenshots/TableMist1280.png)和[宽屏接敌](Screenshots/ParabolicAttackWide.png)。新卡面可查看[小窗口放大图](Screenshots/CardZoom1280.png)、[小窗口双生契](Screenshots/SpellTargets1280.png)和[宽屏魔法起手](Screenshots/SpellOpeningWide.png)。拖拽出牌可查看[小窗口部署](Screenshots/DeployPreview1280.png)、[小窗口选择场外英雄](Screenshots/DeployEventHero1280.png)与[宽屏魔法射线](Screenshots/SpellCasterWide.png)。截图来自本轮 macOS Player。另有[小窗口默认开局](Screenshots/DeckOpening1280.png)和[宽屏首次疲劳](Screenshots/DeckFatigueWide.png)。下列四张为 1440 × 900，另存了 [1280 × 720 英文双目标](Screenshots/CombatTargets1280.png) 和 [1920 × 1114 中文双目标](Screenshots/CombatTargetsWide.png)。

[调试布阵](Screenshots/CombatTest.png) · [英文双目标选择](Screenshots/CombatTargets.png) · [穿角预览](Screenshots/CombatMove.png) · [同死与遗响](Screenshots/CombatEchoes.png)

### 复跑方式

1. 在工程根执行 `./Tests/run.sh`。也可以把包含 `dotnet`、`sdk` 和 `packs` 的 .NET 8 SDK 目录作为第一个参数。
2. 编辑器中选择 **Mysterious Cards → Check Combat Test**。批处理的等价入口为 `-executeMethod CombatSceneChecks.Check -quit`。
3. 常规场景回归复用同一份空闲的测试工程。用 Unity 编辑器运行 `-batchmode -projectPath "$PWD" -executeMethod CombatSessionChecks.Begin`。此入口自动进出 Play 并退出，不带 `-quit`。画面检查在编辑器的 Game 视图内完成。
4. 仅在需要验证独立 Player 时，在空闲的 macOS 测试工程上使用下列命令。测试构建单独定义 `COMBAT_CHECKS`。复用同一临时输出位置，测完清理临时应用和构建备份。供试玩的 `Builds/` 默认每个平台保留最近三个已经验证的版本，需要多版本对比时按指定范围保留。

```bash
unity=/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity
out="${TMPDIR:-/tmp}/MysteriousCards-CombatPlayerChecks"
mkdir -p "$out"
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
- 首次 Player 的字体列表以本机不可用的 PingFang SC 开头，产生空白文字。改为枚举可用字体后再创建动态字体，重新截图确认两种语言显示。没有打包中文字体，缺少所列字体的设备仍需验证。测试手牌一排十张，手牌信息在悬停时展示，战区主动能力使用轮转选择。
- 早期运行检查在重新选择单位后立即按按钮，早于下一次绘制。另一次虚拟输入检查未稳定切换语言。已等待界面刷新，并在专用验收进程中允许后台测试窗口接收虚拟鼠标事件。三种尺寸复跑通过。对局仍使用项目的新输入系统。
- 复查发现合法悬停曾沿用上次的拒绝提示，已在合法预览时清除。主动能力的自动友军目标也改为经过同一个射线检查。状态显示逐层标注来源和剩余回合。新增了主动自动目标阻挡与距离回归。
- 一次临时编辑器探针在 Unity Search 初始化期间进入 Play，出现引擎 `SearchDatabase` 越界异常。延后探针启动后同设置复跑两次未复现。本轮隔离副本的编辑器日志仍有许可令牌刷新、usbmuxd 和硬件光栅化提示，场景检查、Play 会话与构建均正常结束。Player 提示未使用的景深及 Panini 后处理着色器被裁剪，测试相机已关闭后处理，实测棋盘与文字均可见。
- 原工程 URP 模板有 11 个未在本地 .meta 或包中匹配的旧 GUID，分布于 PC_Renderer 的旧探针资源和 DefaultVolumeProfile 未启用的子对象。保留旧模板，未据此删除资产。上述验证只覆盖本轮引用和运行路径。
- 旧 `EventHandler` 和未接入的玩家组件仍保留。新战斗链没有订阅它们。尚未导入或验证工程外旧卡资产。未来若有此类资产，应按盘点报告先做独立迁移。当前操作入口按本地测试授权，不含联网身份、去重或存档恢复。

## 后续

目前由 Inspector 配置测试牌组，尚未制作面向玩家的构筑、换牌与存档界面。本地双人共用屏幕，换回合直接展示下一方手牌。未加入联机、其他胜负条件或疲劳以外的空库规则。此次未改样卡平衡。
