# 诡秘卡牌风格 · 游戏大厅

使用内置图像生成工具制作。界面上的中文标题、数值、提示和金色边框由 Unity 单独绘制。三张图均作为普通纹理导入 [UI 场景](../../../Assets/Scenes/UI.unity)。

## [占卜家的书房](../../../Assets/Art/Maps/SeerHall.png)

参考项目现有角色图集 NocturneChibi 和夜景地图 NocturneCourt。原图左侧为占卜家，好友房间页直接使用。大厅将背景水平翻转，使人物出现在模式卡右侧。

```text
Adapt the two original game assets NocturneChibi.png (bottom-right young fortune teller only, round brass glasses, amber eyes, ivory streak in dark hair, gloved hands, claret waistcoat) and NocturneCourt.png (gas lamp, crow, Victorian skyline) to one wide 16:9 clean cel-animated chibi illustration. The large relaxed fortune teller holds a golden citrine pendulum above floating navy tarot cards at a blue-and-gold desk on the left, a moonlit arched window behind him, warm amber lamp and raven at far left. Quiet unlit midnight-blue bookcases on the rightmost 42%. Flat colors and crisp shadows. No UI, text, panels or borders.
```

## [模式卡](../../../Assets/Art/Maps/HallModes.png)

参考 NocturneChibi 和 SeerHall。按四列两行等分，从左上依次为单人、多人、剧情、人机、训练、匹配、创建房间、本地对战。

```text
Recompose these original chibi characters and locations into EIGHT DISTINCT finished portrait illustrations in ONE strict 4-COLUMN × 2-ROW game texture atlas. Overall landscape 6:5 aspect ratio. All eight vertical panels exactly equal size, each 25% of total width × 50% of total height. The straight cuts are exactly at x=25%,50%,75% and y=50%. Every illustration touches the next with ZERO border, gutters or margins, edge-to-edge full bleed. No overlap or continuity across boundaries. No letters, numbers, typography, logos, title bars, symbols of the UI or decorative frames anywhere. Use ONLY the drawing style, characters, costumes, palette and atmosphere of the references; draw brand new scenes. Clean polished flat 2D chibi anime cel art, clear big color blocks, warm faces, oversized shining eyes, steampunk Victorian magic, dark blue shadows and luminous gold accents. Like the reference, graphic and iconic, no 3D, painterly texture or busy linework. Each panel should read clearly at a small size. In each, center the large expressive faces or main objects within the upper-middle 65%, with quiet dark foreground shapes in the bottom 20%, unobstructed for a future caption, no blank strips.
TOP ROW left to right:
1. Hero scene, warm amber sunset foggy Victorian city and gas lamp, close-up of ONE charming, adventurous auburn-haired scout girl in brown newsboy cap and red bow from reference 1, peering through a brass magnifying glass and smiling. Golden rim light, bright sunset.
2. Hero scene, dramatic indigo and glowing violet moonlit sky. TWO distinct chibi rivals shown closeup in profile facing each other, glasses-wearing brown-haired young man with a white streak from reference 2 on the left, confident purple-hooded young woman with bright blue eyes from reference 1 on right. A radiant floating blue tarot card between them, exciting duel.
3. An ancient open storybook on a chestnut desk. A tiny luminous Victorian city emerges from the pages in golden mint mist. No characters or writing.
4. A cute friendly wind-up brass robot with two luminous turquoise eyes moving a chess piece, teal background.
BOTTOM ROW left to right:
5. Kindly elderly white-bearded professor with round eyeglasses holding up one dark blue tarot card as he teaches, a burgundy classroom.
6. Gleaming magical star globe in brass rings with a few bright connecting arcs inside, rich midnight blue sky.
7. A single large magical cream envelope with a deep red wax seal floating in warm golden light in a cozy club library.
8. Two cheerful smiling chibi friends seated on opposite sides of ONE small wooden table, playing cards together, hands holding cards, in a cozy warmly lit Victorian cafe.
Deliver exactly EIGHT panels, FOUR top and FOUR bottom, no other divisions, gaps or text.
```

## [资源和底部入口](../../../Assets/Art/Maps/HallIcons.png)

透明图集，每格 512 × 512，按三列两行等分。上排为金币、碎片、粉尘，下排为商店、开卡包、套牌构筑。

```text
Generate ONE transparent RGBA sprite sheet for a Victorian occult card game's lobby. Landscape 1536×1024 (3:2). EXACTLY six separate cutout icons in a 3-column × 2-row grid, each centered in its own invisible 512px square cell, all with similar visual mass. Centers: x=256, 768, 1280; y=256, 768. Each icon is about 380px across its longest dimension, generous transparent margins on every side. No overlap or clipping.
Top row left to right: two little stacks of thick golden minted coins; a bright cluster of three faceted cyan-blue crystal shards; a round glass vial of luminous purple magical dust with a small brass neck and cork stopper.
Bottom row left to right: a charming tiny shop with warm red and cream striped awning and brass roof; a sealed upright burgundy foil booster pack with crimped gold foil ends and gold diamond seal; a fan of three upright navy playing card backs with golden filigree and simple brass ornaments.
Polished chibi steampunk cartoon inventory art, very legible even at 48 pixels. Chunky dark ink outlines, broad flat saturated color shapes, bold cel shading, selective ivory highlights, subtle warm brass details. Absolutely NO text, letters, numbers, UI frames, badges, backplates, gridlines, background, ambient shadows or floating effects. Fully transparent empty space.
```
