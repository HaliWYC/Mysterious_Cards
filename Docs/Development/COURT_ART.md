# 暮庭与青庭美术记录

## 诡秘卡牌风格

**诡秘卡牌风格以蒸汽时代的神秘学为题材，采用简约的卡通 Q 版画风。** 这套风格适用于角色、卡面、棋盘、图标、战斗反馈和所有界面背景。用清晰的剪影、大面积色块和简洁的明暗关系塑造体积。第一眼能辨认角色和道具，第二眼再看到黄铜、玻璃和仪式纹样。

### 界面与背景的简约原则

- 每个场景保留一个视觉中心。将道具放在画面边缘，降低背景对比度，避免细密花纹、颗粒噪点、重复装饰和满屏粒子抢走注意力。
- 祈祷桌以羊皮纸为中心，只留淡淡的途径印记，给笔迹和五张卡牌留出连续的空白。蜡烛用蜡身、缎带和封蜡表现不同商品，商店用素色帷幕衬托商品。
- 在实际游戏尺寸下同时检查宽屏与窄屏。玩家应能一眼辨认操作目标、文字和金额，卡面缩小后仍有清晰的轮廓。

### 造型与用色

- **人物**　先用常规比例确定发型、服装、姿态、道具和光源，再转成圆脸、大眼、小肩膀的 Q 版。将发丝合成几束，用一整块背光面交代衣褶。用报童帽、兜帽、眼镜等轮廓辨认职业。不同阶段保留人物识别点，用服饰、道具和动作表现变化。
- **人体结构检查**　交付前逐张放大检查肢体连接与关节朝向，核对左右手和拇指位置。人类完全展开的手掌须有一根拇指和四根手指，完整露出的脚也要核对五趾。握伞、抓帷幕等动作允许自然遮挡，检查被遮部分在结构上能否成立。缩回卡面尺寸，再看轮廓能否分辨。
- **光影**　用深墨蓝或深青铺底，黄铜、琥珀做暖色点缀，薄荷青、雾紫表现灵性和魔药。每种材质先分亮面和暗面，再留一两处高光。减少写实纹理、密集齿轮、细碎描边与大范围辉光。
- **卡面与战场**　主体放在竖版卡面中上部。上角给手牌费用，下角给战场数值。棋盘中央保持低对比，蒸汽管、煤气灯、望远镜等大件留在两侧。远排、近排与手牌收起时都要能认出主体。场上归属用随视角变化的边框表示，保留立绘原色。
- **图标与反馈**　小图标使用圆润夸张的轮廓，保留一个有辨识度的特征。以短暂的色变和数值跳字表达结算。护罩沿整张牌的边缘呈淡紫色，避免遮住脸与数字。
- **新增状态与关键词**　使用独立的牌框或外沿图层，保留原始立绘、裁切和显示尺寸。常驻标志和悬停高亮都不得侵入立绘。空间不足时把详细说明放进悬浮提示。星、月等符号留给途径设计。

### 守望

[守望标记](Screenshots/VigilCastle.png)采用黄铜色的三垛堡垒和深色拱门。以 160 × 208 的牌面为准，堡垒宽 36、高 26，从牌框上沿中央向上和向下各延伸 13。底座收窄到 30，只遮住立绘顶部一小块，给两角的行动和共鸣图标留出空间。[多名守卫紧邻](Screenshots/VigilAdjacent.png)时，城垛可以搭到上方邻牌底框中央，避开邻牌立绘和数值。

地格留给地形和途径光环。[八格围满](Screenshots/VigilSpacing.png)时也只在守望者身上显示堡垒。悬停时[同时点亮关联牌框](Screenshots/VigilGuarded.png)，场外英雄只点亮受保护的入口。瞄准时收起关联高亮，隐匿时隐藏堡垒，睡眠时保留。

### 回合秒表

[黄铜表盘](../../Assets/Art/Combat/TurnWatch.png)保留原画的齿形外壳、表冠、深青色珐琅和刻度。[机芯着色器](../../Assets/Art/Combat/TurnDial.shader)单独绘制盘簧、齿轮、夹板和轴帽。八齿轮和十齿轮按齿数比反向旋转，夹板与螺钉固定。盘簧外端固定在左上夹板，内端与[独立秒针](../../Assets/Art/Combat/TurnNeedle.png)共轴。随着倒计时推进，内圈间距逐渐拉开，簧片向外圈舒展。

[回合显示](../../Assets/Scripts/UI/Combat/TurnDisplay.cs)让机芯、指针和进度环共用计时进度，最后 20 秒表壳、齿轮、发条、进度环和秒针一起变红。换手时，两只齿轮短暂反转，盘簧从当前松紧程度重新上弦，约 0.72 秒后跟上新回合进度。上弦不阻塞操作，不延后计时。同回合切图、重载或重连不会再次上弦。教学与人机不限时，仅让齿轮低速空转，盘簧保持上紧，隐藏秒针和倒计时填充。表盘不写秒数，表盘与下沿铭牌都可点击。

[Unity 动画预览](Screenshots/TurnClockwork.gif)将首回合前 28 秒加速至 4 秒，最后 2 秒和换手上弦按原速播放。

[生成提示词](Art/TurnWatchPrompts.md) · [正常计时](Screenshots/TurnSpring.png) · [最后 20 秒](Screenshots/JournalDetails.png)

### 英雄资源图标

| 资源 | 图形 | 读数和变化 |
|---|---|---|
| 消化进度 | 黄铜瓶口、软木塞、圆肚玻璃瓶，内盛紫色魔药 | 从瓶底按当前进度与上限之比向上填充。以 10 点上限为例，0/10 为空瓶，5/10 到瓶腹中线，10/10 装满。 |
| 金镑 | 两摞高低错开的厚边金币，突出金色顶面和琥珀色侧面 | 图案代表资源种类，数字表示当前余额与本回合上限。 |
| 灵性 | 侧面脑形，用几条粗弧线概括脑回 | 从下向上填充薄荷青色。0/6 保留暗色轮廓，3/6 半满，6/6 全满。 |

三项数值都在各自图标下方居中，使用「当前值/上限」。按可填充区域的高度裁切前景，保持瓶塞、外框与脑形轮廓固定。上限取实际配置。换手时图标、数值和英雄头像一起换边。

验收时分别查看暮庭和青庭的实际游戏画面，检查空、半满、满额和两位数，确认最窄布局中不遮挡手牌、英雄拖拽区及战斗日志。

[青庭半满](Screenshots/ResourceHalf.png) · [满瓶与空灵性](Screenshots/ResourceFull.png) · [暮庭满手牌](Screenshots/ResourceDusk.png)

[资源图标矢量源稿](Art/ResourceSymbols.svg)由项目手绘路径组成。导出为 [768 × 512 透明图集](../../Assets/Art/Combat/ResourceSymbols.png)，在 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 的 Resource Symbols 中引用。每行从左到右依次为药瓶、金币、脑形。上排为耗尽状态，下排为充满状态。修改时保持上下两排的外轮廓、瓶口与高光对齐。以每格 128 个设计单位计，瓶腹距底部 14 到 86，脑形距底部 17 到 112。修改轮廓时同步调整 [FillHeight](../../Assets/Scripts/Combat/View/CombatSymbols.cs)。

## 愚者途径的第一阶晋升

[小丑立绘](../../Assets/Art/Cards/Fool8Clown.png)使用内置 image_gen 生成，参考项目[原始角色图集](../../Assets/Art/Cards/NocturneChibi.png)右下角的占卜家。保留圆眼镜、白色额发与钥匙，用侧戴笑脸面具、菱形颊饰和扇形纸牌区分序列。新立绘是 1024 × 1536 的独立 Sprite，配置在[小丑序列](../../Assets/GameData/Sequences/Fool8Clown.asset)。场外头像、战场卡牌、晋升预览与详情共用这张图。

<details>
<summary>生成提示词</summary>

```text
Use case: identity-preserve. Create one full-bleed 2:3 vertical game card portrait. Image 1 is a reference sheet. Isolate and evolve ONLY the bottom-right original bespectacled fortune teller into his next guise, a playful, confident steam-age occult stage clown. Keep his round chibi face, huge amber eyes, wavy dark brown locks, white forelock on the viewer's left, round brass glasses and black Victorian frock coat. Give him a mischievous smile and a tiny red diamond cheek mark. A smiling ivory harlequin theatre mask perches obliquely in his hair on the viewer's right, leaving his eyes visible. Fluted ivory collar, burgundy diamond-pattern waistcoat. His black-gloved hand fans three ivory playing cards with simple red and black diamond pips, no letters. Burgundy theatre curtains and an apricot spotlight form a few bold shapes behind him. Match the exact flat, graphic chibi rendering of the reference: broad solid color masses, two-tone cel shadows, sparse highlights, dark confident outlines. Portrait cropped at chest, head fills upper two thirds, eyes centered, corners quiet for game UI. No other characters, no grid, no panels, no borders, no typography, no UI, no watermark.
```

</details>

## 小丑备牌

每组从左到右三张，切片保留整张竖版构图。卡面费用、数值和关键词由界面绘制。

| 图集 | 左 | 中 | 右 |
|---|---|---|---|
| [危机感知](../../Assets/Art/Cards/ClownCrisis.png) | 危险预演 | 替身演员 | 生死一线 |
| [纸牌表演](../../Assets/Art/Cards/ClownShow.png) | 磨利纸牌 | 飞刀助手 | 压轴表演 |
| [身手敏捷](../../Assets/Art/Cards/ClownAgile.png) | 翻滚 | 钢丝舞者 | 帷幕之后 |
| [飞刀与面具](../../Assets/Art/Cards/ClownKnives.png) | 永不谢幕 | 纸牌飞刀·轻 | 纸牌飞刀·重 |

检查《翻滚》时把两只手分开看，尤其留意远处的小手。《钢丝舞者》一只手握伞，一只手展开，脚尖踩在钢丝上。《帷幕之后》抓帷幕，拇指与其余四指应从不同方向夹住布料。

## 小丑魔药材料

两张原创素材均由内置 image_gen 生成，按单张 Sprite 导入。游戏在画面上另外绘制阵营标记与读数，两位玩家使用同一份原画。

- [成年霍纳奇斯灰山羊](../../Assets/Art/Cards/HornacisGoat.png)　1024 × 1536。灰白长毛、黄铜铃铛和琥珀色眼睛衬托薄荷青与雾紫相间的独角。绘制卡面时保留额头上方的角尖，方便玩家辨认独角结晶的来源。
- [完整人脸玫瑰](../../Assets/Art/Cards/HumanFaceRose.png)　1254 × 1254，透明背景。深红花瓣包围象牙色的闭眼人脸，下方两片绿叶收拢轮廓。保持方形比例，花瓣以外的区域透出棋盘。

<details>
<summary>成年霍纳奇斯灰山羊生成提示词</summary>

```text
Use case: stylized-concept. Create an original standalone, full-bleed vertical 2:3 illustration for a steam-age occult strategy card game, 1024 x 1536. A single gentle adult Hornacis gray mountain goat, a magical mountain beast in cute chibi donghua style. The goat is unmistakably a goat with a full tufted charcoal beard, tufted bangs, soft silver-gray coat in large curved clumps, long sideways black-tipped goat ears, a cream muzzle and luminous dark amber eyes with horizontal pupils. ONLY ONE HORN IN TOTAL. One large elegant faceted mint and lilac quartz horn rises straight from the very center of its forehead and is fully inside the image, with one crisp glint. No other horns or antlers anywhere. Noble and calm three-quarter pose gazing slightly left. A narrow dark teal collar and a small antique brass bell at its chest. The big head and chest fill almost the entire canvas. Keep horn and face readable at 70 pixels. Quiet corners and no important elements along the very bottom. Background of misty alpine crags and a warm apricot moon behind the animal, reduced to a few flat deep teal silhouettes, dusk blue sky. Match a simple cel-animated Victorian fantasy card deck, very clean flowing dark ink contours, large graphic flat color masses, two-tone hard shadows, a few warm edge accents. No tiny fur strands, no glossy 3D, no painterly noise, no ornate detailing, no aggressive expression, no other characters. No writing, no typography, no game interface, no frame, no watermark.
```

</details>

<details>
<summary>完整人脸玫瑰生成提示词</summary>

```text
Use case: stylized-concept. Create one original square transparent PNG cutout game sprite, 1024 x 1024, for a steam-age occult strategy card game. One enchanted Human Face Rose seen straight on. Form an elegant complete, open, rich crimson rose with a large, serene pale ivory human-like face at its very center. The heart of the bloom is a face formed by the inner cream blush petals themselves. Symmetrical closed eyes with gracefully curved dark eyelashes, a tiny simple nose and a small peaceful smile. No hair or body. The face is easy to read at miniature size, approximately half the width of the blossom. Give it a strong compact round red rose silhouette with a few broad, overlapping curled scarlet and burgundy petals enveloping the face, sparse warm coral highlights, and two simple deep jade-green leaves peeking out below. Slightly mysterious and endearing, cute chibi donghua, steam-age Victorian fantasy. Crisp bold dark aubergine ink contour, two-tone hard cel shadows, big flat solid color masses, economical graphic shapes, readable as a very small board pickup. The entire single flower and leaves are centered and fully visible, occupying 90 percent of the square, slim transparent padding all around. True alpha transparency everywhere outside the silhouette. No background, no ground shadow, no floating particles or glow, no stem, no medallion, no letters or words, no numbers, no watermark, no borders or UI, no horror, no realistic skin or texture, no 3D.
```

</details>

## 月露、占卜与雾幕

[三张法术插画](../../Assets/Art/Cards/MistSpells.png) 使用内置 imagegen 生成。原图为 1536 × 1024，Unity 从左至右按 Mend、Insight、Veil 切成三个 504 × 724 的 Sprite。水滴、两张塔罗牌与星盘各占一格，主体靠上，收起手牌时仍能看见。

战场的[护罩](Screenshots/MistNear.png)使用独立的 [MistShield 材质](../../Assets/Art/Combat/MistShield.mat)。薄膜覆盖整张卡，中央不透明度为 3.8%。以 160 × 208 的牌面为基准，淡紫色反光沿长方形边框向外延伸 3 个局部单位，保留阵营线与攻甲血图标。换手后[远排](Screenshots/MistFar.png)也使用同一套卡面坐标。

<details>
<summary>原始插画提示词</summary>

```text
Original stylized-concept illustration. A single game sprite atlas in LANDSCAPE format, 3:2 aspect, 1536 by 1024, consisting of exactly THREE edge-to-edge independent tall spell illustrations side by side. Hard vertical cuts at 1/3 and 2/3 of the image, no gaps or lines. Each of the 3 panels is equal width and full height. No lettering, numbers, card frames, captions, logos, UI, or humans. Art direction for all three: beautiful simplified cel animation in a gaslamp-era Victorian occult fantasy card game, atmospheric graphic dark shapes, crisp economical linework with large flat planes of rich jewel colors, clean hard shadows, use restrained magical glows. Dramatic large simple silhouettes for legibility in tiny 80px wide card thumbnails. Each panel is fully painted to the edges. Keep the main subject centered in each column, filling its width, with its distinctive silhouette clearly recognizable in the TOP THIRD. Let secondary elements fill the bottom and extreme edges. Left panel 'Moon Dew' healing magic: luminous emerald-green and mint teardrop of healing dew floating in a crescent of white lily petals with small golden sparkles, curling green leaves beneath, dark green Victorian glasshouse at night. Middle panel 'Divination' draw two: exactly TWO large fanned occult tarot cards rising diagonally from an open book in a swirl of warm golden light in an old wine-red candlelit library. Midnight blue backs each bearing one golden starburst and a gold rim, not printed text. Right panel 'Mist Veil' protection: translucent glowing pale lilac bubble of magic containing a single small floating silver spinning astrolabe with a crescent moon, pale violet arc of light hugging the bubble, trails of lavender mist and dark purple Victorian spires behind, amethyst and indigo night sky. Three clearly separate images, no compositional crossover.
```

</details>

## 夜巡新绘 · 2026 年 12 月 14 日

先按常规比例定下四人的轮廓、服装与光源，再画成圆脸、大眼、小肩膀的 Q 版。参考图中常规比例人物的面部投影与衣领剪影保留在第二稿里。卷发合并为几束，衣服用整块背光面区分层次。缩小到远排，仍可凭冷灰色的白发、橙色车站前的报童帽、蓝紫兜帽和红色日蚀下的眼镜分辨角色。

| 常规比例设定 | 游戏中的 Q 版 |
|---|---|
| ![四人常规比例](Art/NocturneCast.png) | ![同构图的四人 Q 版](../../Assets/Art/Cards/NocturneChibi.png) |

[四人同场](Screenshots/NocturneBattle.png) · [暮庭开局](Screenshots/NocturneDusk.png) · [青庭实机](Screenshots/NocturneTide.png) · [本轮生成提示词](Art/NocturnePrompts.md)

内置 imagegen 生成的常规比例设定放在文档目录，Unity 只引用 Q 版。两张地图把最亮的灯光和大件道具放在两侧，中央只留低对比度的星月或罗盘。地砖与底板按同一投影取色，棋盘边缘处的纹章连续。两侧的底图稍暗，便于读取资源和回合按钮。

## 资产清单

| 文件 | 用途 |
|---|---|
| [夜巡 Q 版图集](../../Assets/Art/Cards/NocturneChibi.png) | 当前使用。1024 × 1536。左上守卫、右上斥候、左下秘术师、右下英雄。每个切片 504 × 760，四边向内缩 4 像素。 |
| [暮庭观星台](../../Assets/Art/Maps/NocturneCourt.png) | Combat 的 Board Artwork，1672 × 941。灰紫色露台、乌鸦与黄铜望远镜。 |
| [青庭海底工坊](../../Assets/Art/Maps/TideCourt.png) | CombatTest 的 Board Artwork，1672 × 941。深青色桌面、蒸汽管与舷窗外的水母。 |
| [上版暮庭](../../Assets/Art/Maps/TwilightCourt.png) | 1672 × 941。湿石板、月相星盘、鸦与望远镜。 |
| [上版青庭](../../Assets/Art/Maps/AbyssCourt.png) | 1672 × 941。舷窗、罗盘、触手和水母。 |
| [罗盘牌背](../../Assets/Art/Cards/CompassBack.png) | UI 的 CombatHud → Card Back，1024 × 1536。对手只绘制背面，牌库也复用此纹理。 |
| [初版暮庭](../../Assets/Art/Maps/DuskCourt.png) | 保留，1254 × 1254。观星台、星月纹章和戴礼帽的小章鱼。 |
| [初版青庭](../../Assets/Art/Maps/JadeCourt.png) | 保留，1254 × 1254。海底工坊、罗盘和潜水钟。 |
| [夜巡角色图集 · 上版](../../Assets/Art/Cards/VigilPortraits.png) | 1024 × 1536，左上守卫、右上斥候、左下秘术师、右下英雄。四张 Sprite 各 504 × 760，四边向内缩 4 像素。 |
| [初版角色图集 · 保留](../../Assets/Art/Cards/Portraits.png) | 1024 × 1536，左上守卫、右上斥候、左下秘术师、右下英雄。每个矩形向内缩 4 像素，防止缩小时相邻画面渗入。 |
| [魔法图集](../../Assets/Art/Cards/Spells.png) | 1024 × 1536。上排庇护与星幕，下排双生契与导引术。按实际分界线距上沿 710 像素切分。 |

地图以 [Court Surface](../../Assets/Art/Maps/CourtSurface.shader) 在场景中连续铺设。换图时推荐使用 16∶9 横向构图，窗口变化时底图居中等比裁切，中央保留低对比度空地，把体积大的装饰放在左右边缘。地砖、瞄准和坐标由程序绘制，不要烘进底图。英雄由双方共用一幅测试立绘。三个普通单位分别使用各自卡牌的 Artwork 字段。替换时可直接拖入单独的矩形 Sprite。

战区卡图和数值一起平铺在 [3D 牌片](../../Assets/Scripts/Combat/View/BoardCard.cs) 上。两张地图的卡牌宽高比随排数变化，最远排约为 0.76，最近排约为 0.72。按所在排的投影比例居中裁切，同排边列和中央保留同样的画面范围。主角面部宜在中上部，左下留攻击、右下留生命及护甲。底部手牌收起时露出插图上部，左上是金镑，右上是灵性。两个角标的数字始终保持正向，画面上方中间可放角色的眼睛或法术主体。P1 回合地图两侧道具左右互换，实体牌旋转 180° 面向当前玩家。[对照远排和近排](Screenshots/RanksP1.png)

## 上版夜巡角色

[上版实机](Screenshots/CombatTest.png) · [四人同场](Screenshots/HeroReturned.png) · [棋盘单位放大](Screenshots/CardZoom.png) · [上版同场景](Screenshots/PortraitsFirst.png)

参考[视美影业的动画作品资料](https://www.bc-picture.com/animation/)和《诡秘之主》公开人物视觉，重新设计四名原创测试角色。保留大头、窄肩和小手，收敛表情与眼睛高光，用清晰的阴影分块和逆光分开衣料、发束与雾气。

| 角色 | 识别特征 | 场景色 |
|---|---|---|
| 守卫 | 灰白背头、双排扣披肩、提灯 | 石桥晨雾的青灰 |
| 斥候 | 短发、报童帽、火漆信 | 车站蒸汽的琥珀色 |
| 秘术师 | 黑纱头饰、蕾丝立领、光蝶 | 尖拱窗下的蓝紫 |
| 英雄 | 白挑染、圆框眼镜、银钥匙 | 日蚀与烟囱的暗红 |

手牌、放大视图和棋盘读取同一组 Sprite，共用 Unity 默认 UI 材质。对比[同图集第一次实测](Screenshots/VigilBeforeColor.png)和[上版放大视图](Screenshots/CardZoom.png)可看到暗部变化。要恢复初版，在三张单位牌的 Artwork 和 CombatSetup 的 Hero Artwork 中选择 Portraits 下的同名切片。原图集与原 .meta 保持不变。

## 应验

三张愚者途径单位立绘使用内置图像生成功能分别生成，尺寸为 1024 × 1536。深紫、墨绿、蓝绿分别搭配纸牌、金币和包铜角的书。立绘中只画人物、道具与环境，阵营框、数值和触发反馈由游戏叠加。

以下是三张图的原始提示词。

### [命运的解读者](../../Assets/Art/Cards/FateReader.png)

Use case: stylized-concept. Create one vertical 2:3 full bleed collectible game card illustration. Original chibi Victorian occult cartoon like a clean hand-drawn 2D donghua cel. Tightly framed oversized round head and tiny shoulders with the eyes just above image center. Full rounded cheeks, large expressive almond anime eyes with one simple highlight, tiny nose and mouth. Wide chunks of hair, confident dark brown contours. Very graphic simple shapes, broad filled color blocks, flat two-tone cel shadows, jewel tones with muted backdrop. Keep background much lower contrast than the face. Clear recognizable silhouette at 80px. Face fills 75% width and head fills upper 65% of frame. Keep most important details in central 80%, no words, writing, letters, numerals, logo, card borders, UI, watermark, panels, extra people, no painterly detail, no photorealism, no 3D. The interpreter of fates, an elegant young adult female diviner in three-quarter view toward viewer's left, serene, knowing half smile, rich midnight indigo short wavy bob and one distinct ivory hair streak, amber eyes. Dark plum velvet dress with cream high collar, antique brass brooch. Her small hand fans three indigo tarot backs with one simple gold eye motif below her chin at chest level. A muted amethyst arched window, simplified dusk city behind, warm brass rim light.

### [占卜俱乐部接待员](../../Assets/Art/Cards/ClubReceptionist.png)

Use case: stylized-concept. Create one vertical 2:3 full bleed collectible game card illustration. Original chibi Victorian occult cartoon like a clean hand-drawn 2D donghua cel. Tightly framed oversized round head and tiny shoulders with the eyes just above image center. Full rounded cheeks, large expressive almond anime eyes with one simple highlight, tiny nose and mouth. Wide chunks of hair, confident dark brown contours. Very graphic simple shapes, broad filled color blocks, flat two-tone cel shadows, jewel tones with muted backdrop. Keep background much lower contrast than the face. Clear recognizable silhouette at 80px. Face fills 75% width and head fills upper 65% of frame. Keep most important details in central 80%, no words, writing, letters, numerals, logo, card borders, UI, watermark, panels, extra people, no painterly detail, no photorealism, no 3D. The divination club receptionist, a welcoming young adult woman with a friendly confident warm smile, chestnut auburn hair pinned into a neat high bun, curved side bangs, bright green eyes. She wears an ivory blouse with a large dark forest green bow and fitted bottle green waistcoat. She holds up a single round bright gold coin in one gloved hand next to her shoulder. Amber gaslamp glow from left, flat silhouettes of pigeonhole shelves and brass keys against warm honey ochre behind her.

### [神秘学爱好者](../../Assets/Art/Cards/MysticEnthusiast.png)

Use case: stylized-concept. Create one vertical 2:3 full bleed collectible game card illustration. Original chibi Victorian occult cartoon like a clean hand-drawn 2D donghua cel. Tightly framed oversized round head and tiny shoulders with the eyes just above image center. Full rounded cheeks, large expressive almond anime eyes with one simple highlight, tiny nose and mouth. Wide chunks of hair, confident dark brown contours. Very graphic simple shapes, broad filled color blocks, flat two-tone cel shadows, jewel tones with muted backdrop. Keep background much lower contrast than the face. Clear recognizable silhouette at 80px. Face fills 75% width and head fills upper 65% of frame. Keep most important details in central 80%, no words, writing, letters, numerals, logo, card borders, UI, watermark, panels, extra people, no painterly detail, no photorealism, no 3D. A curious young adult male occult scholar, a little startled in three-quarter view facing viewer's right, fluffy wheat-blond hair with a single cowlick, teal eyes behind round fine antique brass spectacles. Midnight petrol blue coat, ivory collar and rust orange cravat. Hugs one large closed old leather grimoire with thick ornate brass reinforced corners and a simple brass clasp at chest level like a shield. Teal arched library window in hazy rain, silhouettes of shelves, soft gold sidelight from right.

## 占卜家的启示

四张新牌使用独立竖版立绘。可分别查看[黄水晶吊坠](../../Assets/Art/Cards/CitrinePendant.png)、[卜杖寻物](../../Assets/Art/Cards/Dowsing.png)、[解梦人](../../Assets/Art/Cards/DreamInterpreter.png)和[金镑占卜](../../Assets/Art/Cards/GoldDivination.png)。

[占卜图集](../../Assets/Art/Combat/RevelationSymbols.png)通过内置图像生成工具制作，保留透明背景。替换时在 [CombatSetup](../../Assets/GameData/Combat/CombatSetup.asset) 指定 Revelation Symbols。上排左侧一枚金镑代表奇数，右侧两枚代表偶数。下排左侧蓝色吊坠代表普通发动，右侧点亮的黄水晶代表使用启示。左右两列的顺序与按钮一致。文字、费用、选中框由界面单独绘制。

英雄资源区和[启示选择](Screenshots/SeerDowsingOffer.png)共用两种吊坠。[金镑占卜](Screenshots/SeerGoldChoice.png)在图案旁保留奇偶示例，把 0 列在偶数一侧。

<details>
<summary>占卜图集生成提示词</summary>

Create ONE SQUARE 2×2 TRANSPARENT game UI sprite atlas (a single texture for four buttons). Four separate icon illustrations are precisely centered in four equal square quadrants on a transparent PNG, no dividers, no frame, NO background or ground shadow. Centers at x25% y25%, x75% y25%, x25% y75%, x75% y75%. Draw each icon at matching visual weight occupying about 74% of the width of its quadrant. Leave a clear gap between quadrants.
Art direction: enchanting, cozy mysterious 19th-century steampunk divination card game. Charming chibi Chinese donghua cel-shaded UI prop illustrations for use at 72 pixels, SIMPLE bold graphic shapes, thick dark navy outer contour with warm ink internal lines, large flat color blocks with a few cut cel highlights, copper shadows and bright yellow gold. Consistent light from upper left. Highly legible silhouettes, luminous but restrained. Each coin is a chunky Victorian brass sovereign with a single simple raised stylized crown symbol on face and chunky beveled rim, no text, no numbers.
TOP LEFT ICON: exactly ONE gold sovereign coin, nearly face-on, tilted a little, crown on face. Only one.
TOP RIGHT ICON: exactly TWO of those matching golden coins side by side slightly overlapping (one left behind, one on right in front), at same tilt, showing BOTH faces clearly. Only two coins.
BOTTOM LEFT ICON: dormant simple diviner's crystal pendant, upright elongated faceted diamond like a kite with short brass cap and small copper suspension loop above. Cool dusk blue, desaturated deep teal crystal facets with subtle light blue highlights, plain silhouette, not illuminated.
BOTTOM RIGHT ICON: same vertical diviner's pendant, now ACTIVATED with a brilliant honey-yellow citrine and pale lemon core, a few bold gold short ray strokes either side. No star or moon shapes. No chain on either pendant.
All four objects complete, separated and uncropped. No characters, no cards, no buttons or surrounds, no letters or labels, no tiny details, no realistic 3D material, no gradients outside the objects, no checkerboard. Real alpha transparency.

</details>

### 危机占卜

[危机占卜立绘](../../Assets/Art/Cards/DangerDivination.png)由内置图像生成工具绘制，尺寸为 1024 × 1536。雾紫水晶球位于画面上半部，球中一道薄荷青弧光替同伴挡下赤色冲击。手牌收起时，仍可凭这两道色块辨认法术。

<details>
<summary>危机占卜立绘生成提示词</summary>

Illustration for an original game spell "Omen of Peril", vertical 2:3 portrait 1024 × 1536, single edge-to-edge composition. Clean, bold chibi cartoon with cel shading and large solid color shapes, expressive anime eyes, crisp dark-ink outlines in varying widths. Main motif: a single levitating huge round luminous mist-purple crystal ball between the hands of a worried chibi Victorian fortune teller with a short wavy black bob, arched brows, warm amber eyes, a small oval brass hair clip, a dark indigo high-collar dress with cream cravat and tiny brass clasp and black gloves. Very close-up. The gleaming glass orb floats in the top-center foreground, taking up 65% of the image width, hands gently framing it at the sides. INSIDE the orb the prophecy is extremely simple and clearly silhouetted: the profile bust of one ally in a peaked newsboy cap, with a sharp diagonal red-orange comet of danger deflected by a luminous mint curved barrier above his head. Keep this simple like a pictogram. Below the orb the clairvoyant's oversized face gazes up in alarm; her shoulders just visible at bottom. Deliberately cropped, high-impact shapes readable at tiny card size. A few silent dark chimneys and rooftops against a muted night sky, one or two little amber-lit windows in the background. Restrained, graphic graphic-novel chiaroscuro in dark ink blue, mist violet, cool mint aqua highlights and contrasting warm peach skin. Two-step shadows. Large grouped hair locks. Quiet dark top corners. Clean and simple polished illustration. No text, no lettering, no borders, no frames, no UI, no extra characters, no guns or weapons, no blood, no filigree, no busy ornaments, no texture, no photorealism, no 3d render.

</details>

## 历史版本与其他资产的生成提示词

### TwilightCourt

Create a single original full-bleed 16:9 WIDESCREEN landscape illustration. A production-quality painted environment background for a digital dark fantasy tabletop card battle in a late-Victorian occult mystery world. Strict centered high-angle overhead view looking DOWN at the GROUND of an outdoor courtyard from about 45 degrees; broad continuous, unobstructed stone pavement occupying the middle, extending beyond top and bottom of image. NO HORIZON. Very slight one-point perspective, not isometric. Camera axis straight along the vertical centerline, parallel to the alley. Strong natural edge vignetting, balanced asymmetric storytelling props on flanks. Luxurious rich nocturnal cinematic art. Beautiful hand-painted cel-shaded Chinese mystery animation background aesthetic, precise graphic silhouettes and intricate material details, slightly stylized miniature forms, gaslight mystery, atmospheric depth, minimal highlights over the playable space. Quiet subdued darker midtones, deep charcoal-blue shadows, warm amber pools of flame on sides. Very important composition: central 62 percent width must be completely open flat muted, low contrast, moderately dark play space with a subtle worn surface texture, no props in the play space, lit enough for faint stone seams. Place the rich details and atmosphere exclusively in the LEFT and RIGHT fifths, reaching the edges, in particular the middle left and middle right. Corners darken. Avoid heavy outlines or frame. No characters, no words or readable symbols, no text, no UI or interface, no logos, no cards or grid, no game pieces, no borders, no pillars blocking the center. Exactly one painted background. DUSK COURT. The rainy midnight slate courtyard attached to an occult London observatory. An enormous faint worn brass astronomical inlay circular star dial embedded flush in the pavement, a four point compass star and a crescent, approximately 35% image width centered on the middle of the image, understated with tarnished steel-gray brass barely catching the warm light, scuffed, flattened slightly by perspective. Worn, irregular flagstones of varying sizes, dark muted slate blue with subtle violet undertones. Warm points of amber gas lamps and wisps of blue fog. Left side a wrought iron balustrade with a dramatic black raven perched on a tall lamp, brass gas pipes, low ivy and fallen red leaves. Right edge against a shadowed ledge a large Victorian ornate brass telescope and an elaborate gleaming golden armillary sphere catching a pool of warm light, clockwork, red leather journals, candles, black feathers. Between the props small shadowy tendrils curling into the steam. Intimate mysteriously beautiful scene.

### AbyssCourt

Create a single original full-bleed 16:9 WIDESCREEN landscape illustration. A production-quality painted environment background for a digital dark fantasy tabletop card battle in a late-Victorian occult mystery world. Strict centered high-angle overhead view looking DOWN at the GROUND of an outdoor courtyard from about 45 degrees; broad continuous, unobstructed stone pavement occupying the middle, extending beyond top and bottom of image. NO HORIZON. Very slight one-point perspective, not isometric. Camera axis straight along the vertical centerline, parallel to the alley. Strong natural edge vignetting, balanced asymmetric storytelling props on flanks. Luxurious rich nocturnal cinematic art. Beautiful hand-painted cel-shaded Chinese mystery animation background aesthetic, precise graphic silhouettes and intricate material details, slightly stylized miniature forms, gaslight mystery, atmospheric depth, minimal highlights over the playable space. Quiet subdued darker midtones, deep charcoal-blue shadows, warm amber pools of flame on sides. Very important composition: central 62 percent width must be completely open flat muted, low contrast, moderately dark play space with a subtle worn surface texture, no props in the play space, lit enough for faint stone seams. Place the rich details and atmosphere exclusively in the LEFT and RIGHT fifths, reaching the edges, in particular the middle left and middle right. Corners darken. Avoid heavy outlines or frame. No characters, no words or readable symbols, no text, no UI or interface, no logos, no cards or grid, no game pieces, no borders, no pillars blocking the center. Exactly one painted background. JADE COURT. High overhead view into an atmospheric Victorian underwater laboratory floor seen as a tabletop miniature. A dark weathered slate and verdigris steel floor made of huge muted irregular plates. An extremely subtle large nautical compass rose with a diamond shaped eye motif, faded aged brass inlay FLUSH with the floor at center, roughly 35% image width, foreshortened slightly, low contrast. Subdued oil-blue and dark emerald teal palette, suggestions of soft watery caustics spilling in from sides. On the LEFT edge, a beautifully painted collection of small glass bottles with luminous jade liquid, copper pipes, valves, amber lanterns, a curling dark blue squid tentacle coming from the darkness. On the RIGHT edge, the brass portholes of a submarine hatch with shadowy tentacles and luminous blue-green seawater on the other side, a few bioluminescent transparent jellyfish at the very edge and ropes, old parchment, warm yellow glow at the bottom. Elegant and slightly eerie, rich shadow and steam.

### CompassBack

A single beautiful, bespoke deck back for a late-Victorian occult detective fantasy collectible card game. One straight-on VERTICAL 2:3 aspect ratio, perfectly flat, full bleed from edge to edge. This entire image IS the texture for the back of a card. Rich dark midnight indigo-blue slightly worn leather, very fine subtle embossed grain. Striking elegant symmetrical antique gold foil inlay with one large iconic eight-point compass star interlocked with a bright narrow almond eye with an icy turquoise pupil in its center. Two slender crescent moons and delicate astronomical orbital lines, beautiful curling gilded Victorian fine-line corner ornaments and tiny star clusters reaching all corners, about 5% inset thin rectangular double gold keyline border. Distinct luminous turquoise enamel details and subtle deep teal undertone. Premium mysterious occult night watch atmosphere, classic art nouveau restraint. Deep enough darks, beautiful foil contrast, strong clear central motif legible at thumbnail size, clean graphic linework. No words, no letters, no numbers or typography, no watermarks, no UI. No outer margin, no tabletop, no environment, no objects around it, no mock-up. Do not show multiple cards or any perspective.

### VigilPortraits

```text
Make one finished vertical 1024x1536 game illustration atlas (portrait 2:3) with EXACTLY FOUR distinct original adult chibi characters, a perfectly aligned 2x2 rectangular grid. Four independent vertical portraits, completely edge to edge touching at exact 50% width and 50% height. No margins, no drawn borders, no graphic frames, no lettering. Each panel is its own full-bleed dramatic cel-animation keyframe for a late Victorian supernatural detective mystery. Art direction: the restrained hand-drawn 2D Chinese donghua aesthetic of Lord of Mysteries adapted to collectible chibi illustrations, original supporting cast only, no existing characters. Gorgeous, extraordinarily clean and expressive fine tapering ink contours, angular individually designed hair locks, simplified 2-3 level hard-edged shadow planes, calm reserved expressions, elegant eye shapes with a single subtle glint and slight blush line. Super-deformed chibi proportions: clearly big heads, tiny shoulders and torsos, small simplified hands, very cute yet solemn. NOT big shiny toy eyes. Not 3D and not painterly airbrush or Western fantasy mobile game style. Desaturated rich and moody jewel tones, one raking band of light on each pale face, delicate backlighting separating hair from fog. 1890s British wool coats, linen high collars, silk ties, lace and worn leather. Only one memorable prop per person. No goggles, armor, witch hats, crowns, medieval fantasy, tentacles, cartoon smiles, mascot animals, decorative gold filigree, glitter, or generic steampunk gears.
All four portraits must remain very readable when tiny: centered face at the same scale each time, hair/head width about 74% of each panel, clearly visible eyes at 40% of each panel height, from bust to waist, show the whole head. Bottom 20% of each portrait quiet dark cloth for stats overlay. Atmospheric graphic cinematic backgrounds with one simple mass of colored mist and minimal soft silhouette architecture. Choose these distinct designs and poses:
TOP LEFT panel only — night watch superintendent, an adult man with swept-back silver-grey hair, single stray forelock, stern thick brows, sideburns, strong jaw and tiny trimmed dark beard, gazing alertly RIGHT. Heavy deep petrol blue double-breasted Inverness police cape with high collar, small silver shield pin, holding a glowing warm gas lantern in a black glove at chest height. Behind him, a cool slate teal foggy bridge with receding street lamps at dawn.
TOP RIGHT panel only — swift young adult lady courier with a sleek short copper-auburn bob, a few flying locks, sharp hazel eyes glancing LEFT, one determined raised brow. Forest-black jaunty little newsboy cap, cream blouse, fitted russet waistcoat, dark-red ribbon tie and a leather shoulder satchel. Pinching a cream envelope sealed with red wax at her chest. Amber backlight in a smoky ochre railway station, a wisp of steam.
BOTTOM LEFT panel only — mysterious young adult female spirit medium, immaculate straight raven-black long hair with airy blunt bangs and one pearl drop earring, very large dusky lilac eyes, grave gentle gaze slightly to the right. An elegant small black Victorian feather fascinator and thin black veil at the side, high necked indigo dress with a sharply drawn ivory lace collar and cameo brooch. A single pale luminous blue butterfly floating just above her gloved finger beside her shoulder. Behind is a deep periwinkle blue Gothic lancet window at night.
BOTTOM RIGHT panel only — the party leader, a handsome adult male occult investigator with slightly wavy DARK umber hair swept to the side, a distinctive white streak and a short tied low tail, narrow round wire spectacles, thoughtful umber eyes, calm and enigmatic. Bareheaded, dark charcoal tailored frock coat over a fine burgundy waistcoat, white shirt and ribbon cravat. Holding an old silver skeleton key on a chain suspended from one raised gloved hand near his cheek. Rust-red eclipse behind him against a smudged claret fog and black chimney silhouettes.
Check all four quadrants have a different person and one prop. Absolutely NO text, words, numbers or watermark.
```

### DuskCourt

Create a finished, very high quality original digital painting for a playable Unity collectible card game. One SINGLE SQUARE illustration, full bleed. This is the painted environment layer only; absolutely NO grid, cards, gameplay markings, panels, letters, writing, text, logos, frames or UI. High overhead tabletop view, nearly top down looking a little toward the top with subtle perspective foreshortening, perfectly symmetrical camera, vertical centerline, no horizon. A miniature Victorian steam-age occult diorama, charming whimsical chibi proportions, storybook spooky yet cozy, stylized round forms and thick beautiful painterly cel shading, animated feature quality, exquisite hand-painted materials, rim lighting, atmospheric soft glow, rich shadows and delicate details. Elegant, cohesive and readable at small size. No photorealism, no gore, no people. Composition for game play: the open flat floor continues edge-to-edge; extremely important that the central 75 percent width is empty of physical objects from very top to very bottom. Inside this quiet play area is ONE LARGE beautifully designed desaturated antique gold ornamental inlaid floor medallion with a central emblem and concentric thin filigree, about 52 percent of the image width, centered at the exact middle, integrated into the floor as a subtle tone-on-tone design. No high contrast objects or distracting noise there. A few luminous flecks. No horizontal borders at top or bottom. All the bulky miniature world props and cute creatures are confined to thin vertical strips on LEFTMOST AND RIGHTMOST EDGES and may be cropped partially by the edges. They are brightest and most distinctive at the two top corners, and taper to thinner strips toward the bottom, framing the arena in depth. Beautiful, not cluttered. The Dusk Court. An old twilight observatory's midnight indigo and rich aubergine carved slate floor, softly worn flagstone texture. Inlaid brass astronomical moon dial with an elegant crescent embracing a radiant little four-pointed star and orbital star map symbols at center. Top left edge: a VERY CUTE tiny plump lavender baby octopus with a black Victorian top hat, brass goggles, big shiny black eyes and curled short tentacles hugging a brass pipe, chibi mascot facing viewer. Right edge: ornate brass astronomical telescope and astrolabe and a tiny cute raven. Edge trim of copper steam pipes, little gears, golden Victorian gas lamps, candles with honey orange glow, rolled star maps and purple crystals. Hints of blue fog drifting in from edges. Sapphire, warm marigold, bright violet accents. Cozy magical midnight miniature world.

### JadeCourt

Create a finished, very high quality original digital painting for a playable Unity collectible card game. One SINGLE SQUARE illustration, full bleed. This is the painted environment layer only; absolutely NO grid, cards, gameplay markings, panels, letters, writing, text, logos, frames or UI. High overhead tabletop view, nearly top down looking a little toward the top with subtle perspective foreshortening, perfectly symmetrical camera, vertical centerline, no horizon. A miniature Victorian steam-age occult diorama, charming whimsical chibi proportions, storybook spooky yet cozy, stylized round forms and thick beautiful painterly cel shading, animated feature quality, exquisite hand-painted materials, rim lighting, atmospheric soft glow, rich shadows and delicate details. Elegant, cohesive and readable at small size. No photorealism, no gore, no people. Composition for game play: the open flat floor continues edge-to-edge; extremely important that the central 75 percent width is empty of physical objects from very top to very bottom. Inside this quiet play area is ONE LARGE beautifully designed desaturated antique gold ornamental inlaid floor medallion with a central emblem and concentric thin filigree, about 52 percent of the image width, centered at the exact middle, integrated into the floor as a subtle tone-on-tone design. No high contrast objects or distracting noise there. A few luminous flecks. No horizontal borders at top or bottom. All the bulky miniature world props and cute creatures are confined to thin vertical strips on LEFTMOST AND RIGHTMOST EDGES and may be cropped partially by the edges. They are brightest and most distinctive at the two top corners, and taper to thinner strips toward the bottom, framing the arena in depth. Beautiful, not cluttered. The Jade Court. A sunken mystical Victorian submarine laboratory. A quiet blue-green dark peacock teal oxidized bronze floor with subtle weathered patina. Inlaid antique gold compass rose, an engraved nautical eight-point star and a single elegant eye in the center with fine radial ticks and flowing wave motifs. Top RIGHT edge peering up out of a brass diving bell porthole: a very cute mint green round chibi baby sea monster with two big shiny black eyes wearing a little brass diver helmet, small tentacles hugging edge. LEFT edge: little glass vials of glowing aqua green elixir, ornate pressure gauges, a striped curled tentacle and a tiny playful glowing ghost jellyfish. Narrow edge vignettes of curving thick bronze pipes with red steam valve wheels, chamfered metal and rivets, little yellow honey glow oil lanterns, a few luminous turquoise bubbles escaping. The sense of looking at a highly polished cartoon tabletop miniature in a haunted workshop beneath the waves.

### Portraits

A single vertical 2:3 ratio production texture atlas of FOUR highly polished, original chibi fantasy character card illustrations for a game, precisely divided 2 columns x 2 rows, equal-size portraits with full bleed, NO spacing, NO border, NO markings, no typography, no dividing lines. Each quadrant is a SEPARATE COVER ART with its OWN painted background and clean silhouette, must slice at exact 50% on each axis. No elements cross between panels. Every face is adult adventurer in super-deformed chibi anime style, huge round head and tiny body, attractive large expressive eyes, polished thick lively outlines, lush painterly cel shading, cinematic warm-and-cool rim lighting, charming enchanted mood. Consistent misty Victorian occult steampunk universe with gentle cosmic horror. Excellent legibility when reduced to 80x100 pixels. In every tile, close-up from waist or chest upwards, centered eyes around 42 percent height in that tile, all hair and hats in frame, lower 20 percent of tile is quiet darker costume for stats overlay. Top LEFT quadrant: teal green palette. Stout brave moustached guardian, big friendly ginger moustache, emerald steel Victorian rounded bobby helmet with a gilded sun badge, teal armored uniform, raising an ornate round shield, bright mint glow from behind. Top RIGHT: orange amber atmosphere, cheeky female scout with short wind-swept chestnut hair, brown newsboy cap with enormous brass aviator goggles resting on top, bright crimson scarf, freckled face, gold light from a lamp, brass smokestacks behind. Bottom LEFT: cool sapphire blue. A calm young adult female mystic with silvery bob and large blue eyes and starry midnight blue witch hat with a sapphire crescent, holding a glowing cyan crystal orb, blue fireflies. Bottom RIGHT: regal purple and gold. Handsome confident gentleman hero with dark curly hair and an ornate small golden crown, black Victorian tailcoat, purple cravat, a magical gold pocket watch and tiny cute purple octopus familiar perched on shoulder, violet swirling stars. Keep illustrations distinct, no letters or numbers anywhere.


### Spells

One vertical 2:3 ratio production atlas of FOUR magical spell icons, in a perfect 2 by 2 arrangement touching edge to edge, sliced at exactly 50% both ways, NO dividers, no borders, no text or letters or UI. Each tile a separate full-bleed, beautifully painted mini cover illustration for a whimsical chibi Victorian occult steampunk trading card game, thick polished painterly anime cel shading, rich velvet shadow, brass ornament and magical particle highlights. Dark corners at the edge of each tile, center bright. Each quadrant MUST have ONE simple, oversized, centered, perfectly readable silhouette that works at thumbnail size with high contrast. No humans. All subjects are clearly isolated within their quadrant with generous safety margin and completely independent backgrounds. Top left: Ward spell, ONE massive ornate metallic shield of gleaming yellow gold with blue enamel, central luminous diamond shaped gem, tiny white wings and glints in warm honey sunray background. TOP RIGHT: Starveil spell, a tiny starlit chibi town with Victorian peaked rooftops safely tucked inside one big glowing cyan crystal protective bubble ringed with golden tiny stars on midnight sapphire. Bottom LEFT: Twin Pact spell, a single large ornate crimson and gold magical heart-shaped locket split into two interlocked halves, light streaming between them, cord ribbons on rich dark burgundy. Bottom RIGHT: Conduit spell, a bright turquoise and gold arc of lightning springing diagonally from a steampunk coil with a big emerald gemstone, rich dark green background with electric mint sparks. Same full bleed style on all four, highly graphical and detailed. No extra silhouettes, no appearance of an actual printed card.
