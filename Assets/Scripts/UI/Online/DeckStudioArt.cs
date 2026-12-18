using Mysterious_Cards.Combat;
using UnityEngine;

// 装订簿、纸页、托盘、铜牌与按键来自同一张图。保留角部，伸展中段。
internal sealed partial class GameFlow
{
    private enum Binding { Book, Paper, Tray, Plaque, Key, Lit }
    private static readonly Rect[] Pieces =
    {
        new(20,64,600,343), new(635,64,600,342), new(20,450,598,344),
        new(634,450,600,338), new(21,860,597,319), new(635,860,600,319)
    };
    private static readonly Color BlueInk = new Color32(120,205,254,255);
    private static readonly Color Sepia = new Color32(31,12,6,255);
    private static readonly Color Copper = new Color32(103,26,9,255);
    private static readonly Color SoftShade = new Color32(4,10,20,95);
    private static readonly Color Shadow = new Color32(6,9,18,219);
    private static readonly Color Rose = new Color32(245,143,133,255);

    // Graphics.DrawTexture 不裁掉分组边缘的像素。手动裁剪纹理及 UV，确保滚动时卡图不会越界。
    private float pageHeight;
    private Texture2D diamondMask;

    // 分组内不能直接旋转 GUI 的全局矩阵，避免滚动时角标与卡面错位。
    private void DeckDiamond(float x, float y, float size, Color color)
    {
        if (!diamondMask)
        {
            diamondMask = new Texture2D(64,64,TextureFormat.RGBA32,true)
                { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int i=0; i<64; i++)
                for (int j=0; j<64; j++)
                    diamondMask.SetPixel(i,j,new Color(1,1,1,Mathf.Clamp01(32.5f - Mathf.Abs(i-31.5f) - Mathf.Abs(j-31.5f))));
            diamondMask.Apply(true,true);
        }
        GUI.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
        GUI.DrawTexture(Center(x,y,size*1.414f,size*1.414f),diamondMask);
        GUI.color = Color.white;
    }
    private void BeginPage(ScrollArea area)
    {
        if (archiveType?.Active == true) archiveType.Page = area.View;
        pageHeight = area.View.height;
        GUI.BeginGroup(area.View);
    }

    private void EndPage()
    {
        if (archiveType?.Active == true) archiveType.Page = default;
        pageHeight = 0;
        GUI.EndGroup();
    }

    private void Stamp(Rect r, Texture2D atlas, Rect uv)
    {
        if (CardManager.FrameSet.ClipPage(ref r, ref uv, pageHeight)) Artwork(r, atlas, uv);
    }

    private void Relic(Rect r, Texture2D atlas, int index, float fraction = 1)
    {
        if (!atlas || fraction <= 0) return;
        r.yMin = r.yMax - r.height * fraction;
        Stamp(r, atlas, new Rect(index % 4 * .25f + .002f, .752f - index / 4 * .25f, .246f, .246f * fraction));
    }

    private void Seal(Rect r, int index, float fraction = 1)
    {
        if (painting) Relic(r, deckUI.hall.deckRelics, index, fraction);
    }

    private void Bind(Rect r, Binding style)
    {
        if (!painting) return;
        var atlas = deckUI.hall.deckBindings;
        if (!atlas) { Fill(r, style == Binding.Paper ? Paper : Navy); return; }
        Rect part = Pieces[(int)style];
        bool key = style == Binding.Key || style == Binding.Lit;
        float width = style == Binding.Book ? 144 : key ? 95 : 114;
        float dx = Mathf.Min(Mathf.Min(r.width * .43f, r.height * .41f), style == Binding.Book ? 48 : 36);
        float dy = key ? 0 : Mathf.Min(dx * .85f, r.height * .34f);
        float height = key ? 0 : 89;
        for (int y = 0; y < 3; y++)
        {
            if (key && y != 1) continue;
            for (int x = 0; x < 3; x++)
            {
                float u = Segment(part.x, part.width, width, x);
                float v = Segment(part.y, part.height, height, y);
                float bottom = Segment(part.y, part.height, height, y + 1);
                Rect uv = new(u / 1254, 1 - bottom / 1254, (Segment(part.x, part.width, width, x + 1) - u) / 1254,
                    (bottom - v) / 1254);
                // 向下一片延展一个像素，防止不同窗口缩放取整时露出背景。
                Stamp(Rect.MinMaxRect(Segment(r.x, r.width, dx, x), Segment(r.y, r.height, dy, y),
                    Segment(r.x, r.width, dx, x + 1) + (x < 2 ? 1 / UiScale : 0),
                    Segment(r.y, r.height, dy, y + 1) + (!key && y < 2 ? 1 / UiScale : 0)), atlas, uv);
            }
        }
    }

    private static float Segment(float origin, float length, float edge, int i) =>
        origin + (i == 0 ? 0 : i == 1 ? edge : i == 2 ? length - edge : length);

    private bool Keycap(Rect r, string value, bool selected = false, int size = 17, int icon = -1,
        bool enabled = true, Color? tone = null)
    {
        if (!painting) return enabled && Clicked(r);
        bool lit = enabled && (selected || DeckHot(r));
        Bind(r, lit ? Binding.Lit : Binding.Key);
        Color color = !enabled ? Muted : lit ? Sepia : tone ?? Paper;
        if (icon >= 0)
        {
            float side = Mathf.Min(r.height * .8f, r.width * .8f);
            bool alone = string.IsNullOrEmpty(value);
            Seal(Center(alone ? r.center.x : r.x + side * .66f, r.center.y, side, side), icon);
            if (alone) return false;
            r.xMin += side * .7f;
        }
        Label(r, value, size, color, true);
        return false;
    }

    private void Rule(float x, float y, float width, Color color)
    {
        if (!painting) return;
        Fill(Center(x, y, width, 1), color);
        DeckDiamond(x, y, 5, color);
    }

    private void Caption(Rect r, string value, int size, Color color, bool bold = true)
    {
        if (!painting) return;
        if (archiveType?.Active != true)
            Label(new Rect(r.x + 1, r.y + 1.5f, r.width, r.height), value, size, Shadow, bold);
        Label(r, value, size, color, bold);
    }

    private void StatCaption(Rect r, string value, int size, Color color)
    {
#if UNITY_EDITOR_OSX
        // Mac 编辑器内置粗体的可见字形略偏左上，按字号校正，不影响 Player 的字体。
        if (archiveType?.Active != true) r.position += new Vector2(1.5f, .35f) * (size / 19f);
#endif
        Caption(r, value, size, color);
    }

    private static Rect FitArt(Rect r, Sprite image)
    {
        return FitAspect(r, image.rect.width / image.rect.height);
    }

    private static Rect FitAspect(Rect r, float ratio) =>
        Center(r.center.x, r.center.y, Mathf.Min(r.width, r.height * ratio), Mathf.Min(r.height, r.width / ratio));

    private void Portrait(Rect r, Sprite image, float fromTop = .5f)
    {
        if (!painting || !image) return;
        Stamp(r, image.texture, CardManager.PortraitCrop(image, r.width / r.height, fromTop));
    }

    private void DrawDeckStrip(Rect r, DeckArchiveEntry entry, Color background)
    {
        var art = entry.Card.Artwork;
        if (!art) return;
        Portrait(r, art, entry.StripFocus);

        // 卡名侧渐隐，右半保留原图颜色。整列共用一张渐变贴图。
        r.width *= .5f;
        DrawStripFade(r,background);
    }

    private void DrawStripFade(Rect r, Color background, bool reverse = false)
    {
        if (!stripFade) stripFade = MakeFade(true);
        GUI.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? background.linear : background;
        GUI.DrawTextureWithTexCoords(r,stripFade,reverse ? new Rect(1,0,-1,1) : new Rect(0,0,1,1));
        GUI.color = Color.white;
    }

    // 将费用与战斗属性分开绘制，卡牌缩略图和档案使用相同符号及数值。
    private void ValueSeal(float x, float y, int index, int value, float scale = 1)
    {
        if (!painting) return;
        if (index == 0)
        {
            DeckDiamond(x, y, 26*scale, Gold);
            DeckDiamond(x, y, 22*scale, Ink);
        }
        else if (index == 1)
        {
            var circle = Center(x,y,34*scale,34*scale);
            Outline(circle, Ink, 0, 17*scale);
            Outline(circle, BlueInk, 2, 17*scale);
        }
        else if (deckSetup.combatSymbols)
        {
            // 以战场使用的可见轮廓居中，保持 3×2 图集内每格原有的缩放和宽高比。
            var uv = BoardOverlay.UV((CombatSymbol)(index - 2));
            float cell = 40*scale;
            Stamp(Center(x, y, cell * 3 * uv.width, cell * 2 * uv.height), deckSetup.combatSymbols, uv);
        }
        string digits = value.ToString();
        int size = digits.Length == 1 ? 19 : digits.Length == 2 ? 16 : 13;
        StatCaption(Center(x, y, 36, 32), digits, Mathf.RoundToInt(size*scale), index == 0 ? Glow : index == 1 ? BlueInk : Color.white);
    }

    private float Paragraph(Rect r, string value, int size, Color color, bool bold = false, bool rich = false)
    {
        if (!painting || string.IsNullOrEmpty(value)) return 0;
        if (archiveType?.Active == true) return archiveType.Draw(r, value, size, color, bold, rich);
        if (rich) value = DeckKeywordCatalog.ForLegacyFont(value);
        bool previousRich = text.richText;
        text.richText = rich;
        text.alignment = TextAnchor.UpperLeft;
        text.wordWrap = true;
        text.fontSize = size;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        r.height = Mathf.Ceil(text.CalcHeight(new GUIContent(value), r.width)) + 4;
        Label(r, value, size, color, bold);
        text.richText = previousRich;
        text.alignment = TextAnchor.MiddleCenter;
        text.wordWrap = false;
        return r.height;
    }
}
