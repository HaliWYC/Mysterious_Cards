using UnityEngine;

namespace Mysterious_Cards.Combat
{
    internal enum ResourceIcon { Potion, Coins, Mind }
    internal enum CombatSymbol { Attack, Health, Armor, Spark, Plus, Mist }

    internal sealed partial class BoardOverlay
    {
        internal Texture2D Symbols { get; set; }
        internal Texture2D ResourceSymbols { get; set; }

        // 每格的设计高度为 128。只切瓶腹和脑形内部，排除软木塞、瓶底和透明外边距。
        internal static float FillHeight(ResourceIcon icon, float fraction)
        {
            if (fraction <= 0)
                return 0;
            if (fraction >= 1 || icon == ResourceIcon.Coins)
                return 1;
            return icon == ResourceIcon.Potion
                ? Mathf.Lerp(14, 86, fraction) / 128
                : Mathf.Lerp(17, 112, fraction) / 128;
        }

        private void DrawResource(Vector2 at, ResourceIcon icon, PlayerHud.Resource resource, Color tint,
            bool lower, Vector2 pointer, (string amount, string hint, bool pending) bonus = default)
        {
            if (ResourceSymbols)
            {
                var face = Box(at, 41, 41);
                float fill = FillHeight(icon, resource.Fraction);
                float cut = face.yMax - face.height * fill;
                float u = (int)icon / 3f;
                var material = UnityEngine.UI.Graphic.defaultGraphicMaterial;
                // 图集上排为空，下排为满。屏幕与纹理按相同比例裁切，轮廓始终固定。
                if (fill < 1)
                {
                    // 空底覆盖整个图标，防止非整数缩放时两块裁片之间漏出一行背景。
                    var uv = new Rect(u, 0.5f, 1f / 3, 0.5f);
                    var color = icon == ResourceIcon.Coins ? Fade(Color.white, 0.58f) : Color.white;
                    Graphics.DrawTexture(face, ResourceSymbols, uv, 0, 0, 0, 0, color, material);
                }
                if (fill > 0)
                {
                    var full = Rect.MinMaxRect(face.xMin, cut, face.xMax, face.yMax);
                    var uv = new Rect(u, 0, 1f / 3, fill / 2);
                    Graphics.DrawTexture(full, ResourceSymbols, uv, 0, 0, 0, 0, Color.white, material);
                }
            }
            else
                Text(at, 50, resource.Name, tint, 14, true);

            if (bonus.amount != null)
            {
                var badge = Box(at + new Vector2(13, 9), 23, 16);
                Shape(badge, Ink, 0, 5);
                Text(badge.center, 21, bonus.amount, bonus.pending ? Silver : Brass, 13, true);
            }
            Text(at + Vector2.up * 29, 50, resource.Value, tint, 16, true, true);
            if (!Box(at + Vector2.up * 8, 50, 62).Contains(pointer))
                return;
            if (lower && icon == ResourceIcon.Potion && AdvanceLabel != null)
                return;
            float offset = lower ? (bonus.hint != null ? -108 : -72) : 62;
            var hint = Box(at + Vector2.up * offset, bonus.hint != null ? 220 : 94, 26);
            Shape(hint, Ink, 0, 4);
            Shape(hint, Fade(tint, 0.65f), 1, 4);
            Text(hint.center, hint.width - 8, bonus.hint ?? resource.Name, Paper, 14, true);
        }

        // UV 从左下角开始。略去各切片外围的留白，使小尺寸下的数字仍然清楚。
        private static readonly Rect[] SymbolUVs =
        {
            SpriteRect(50, 45, 430, 428),
            SpriteRect(550, 79, 428, 386),
            SpriteRect(1079, 46, 370, 424),
            SpriteRect(85, 585, 358, 370),
            SpriteRect(597, 611, 340, 333),
            SpriteRect(1140, 568, 236, 411)
        };

        private static Rect SpriteRect(float x, float y, float w, float h) =>
            new(x / 1536, 1 - (y + h) / 1024, w / 1536, h / 1024);

        internal static Rect UV(CombatSymbol symbol) => SymbolUVs[(int)symbol];

        private void DrawSymbol(CombatSymbol symbol, Rect box, Color tint)
        {
            if (Symbols && tint.a > 0)
                Graphics.DrawTexture(box, Symbols, UV(symbol), 0, 0, 0, 0, tint, UnityEngine.UI.Graphic.defaultGraphicMaterial);
        }

        // 拖动预览、Shift 大图与牌片底部使用同一组图案。
        private void DrawStat(CombatSymbol symbol, Vector2 at, float size, int value, Color color)
        {
            DrawSymbol(symbol, Box(at, size, size), Color.white);
            float dy = symbol == CombatSymbol.Attack ? 0 : -size * 0.045f;
            Text(at + Vector2.up * dy, size * 0.78f, value.ToString(), color,
                Mathf.RoundToInt(size * 0.61f), true, true);
        }
    }
}
