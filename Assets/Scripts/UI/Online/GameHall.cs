using System;
using UnityEngine;

// Home、Single、Versus 共用大厅。Multi 和 Lobby 保留好友房间的输入及连接状态。
internal sealed partial class GameFlow
{
    private enum HallPanel { None, Archive, Settings, Profile }
    // 与 HallModes 图集的两行顺序一致。各页面仅排列自己要显示的卡片。
    private enum HallCard { Solo, Multiplayer, Story, Computer, Training, Matchmaking, Room, Local }
    private static readonly HallCard[] HomeCards = { HallCard.Solo, HallCard.Multiplayer };
    private static readonly HallCard[] SoloCards = { HallCard.Story, HallCard.Computer, HallCard.Training };
    private static readonly HallCard[] MultiplayerCards = { HallCard.Matchmaking, HallCard.Room, HallCard.Local };
    private HallPanel panel;
    private const string TitleKey = "Hall.Title";
    private const string MotionKey = "Hall.Motion";
    private static readonly string[] Titles = { "占卜家", "星空观察者", "雾都来客" };
    private int selectedTitle = Mathf.Clamp(PlayerPrefs.GetInt(TitleKey), 0, Titles.Length - 1);
    private bool motion = PlayerPrefs.GetInt(MotionKey, 1) != 0;
    private int archiveTab;
    private int hint = -1;
    private double hintSince, expandedAt;
    private Texture2D fade, stripFade;

    private static readonly Color Navy = new Color32(13, 22, 43, 255);
    private static readonly Color Brass = new Color32(183, 140, 84, 255);
    private static readonly Color Glow = new Color32(255, 219, 145, 255);
    private static readonly string[] ModeTitles =
        { "单人模式", "多人模式", "剧情模式", "人机对战", "训练模式", "匹配", "创建房间", "本地对战" };
    private static readonly string[] IconNames = { "金币", "文稿", "粉尘", "商店", "祈祷", "档案馆" };

    private void DrawHallBackground(Rect bounds, Texture2D background)
    {
        if (!background) { Fill(bounds, Navy); return; }
        // 大厅的两张模式卡靠左。好友房间的表单靠右，插画随之换边。
        float ratio = bounds.width * background.height / (bounds.height * background.width);
        float w = Mathf.Min(1, ratio), h = Mathf.Min(1, 1 / ratio);
        var uv = new Rect((1 - w) * .5f, (1 - h) * .64f, w, h);
        if (ScreenPage is Page.Home or Page.Single or Page.Versus)
            uv = new Rect(uv.xMax, uv.y, -w, h);
        Artwork(bounds, background, uv);
        Gradient(new Rect(bounds.x, bounds.y, bounds.width, 188 - bounds.y), .87f, true);
    }

    private static Texture2D MakeFade(bool horizontal)
    {
        var gradient = new Texture2D(horizontal ? 64 : 1, horizontal ? 1 : 64, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int i = 0; i < 64; i++)
            gradient.SetPixel(horizontal ? i : 0, horizontal ? 0 : i, new Color(1, 1, 1, Mathf.SmoothStep(1, 0, i / 63f)));
        gradient.Apply(false, true);
        return gradient;
    }

    private void Gradient(Rect r, float opacity, bool reverse = false)
    {
        if (!fade) fade = MakeFade(false);
        Color color = new Color32(6, 12, 31, 255);
        color.a = opacity;
        GUI.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
        GUI.DrawTextureWithTexCoords(r, fade, reverse ? new Rect(0, 1, 1, -1) : new Rect(0, 0, 1, 1));
        GUI.color = Color.white;
    }

    private static Rect Center(float x, float y, float w, float h) => new(x - w / 2, y - h / 2, w, h);

    private static void Outline(Rect r, Color color, float width, float radius = 0)
    {
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
            QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color, width, radius);
    }

    private void Diamond(float x, float y, float size, Color color)
    {
        var saved = GUI.matrix;
        GUI.matrix = saved * Matrix4x4.TRS(new Vector2(x, y), Quaternion.Euler(0, 0, 45), Vector3.one);
        Fill(Center(0, 0, size, size), color);
        GUI.matrix = saved;
    }

    // 与战场立绘一样，用 UI 材质采样 sRGB 纹理，避免线性空间下暗部发灰。
    private static void Artwork(Rect r, Texture2D texture, Rect uv) =>
        Graphics.DrawTexture(r, texture, uv, 0, 0, 0, 0, Color.white, UnityEngine.UI.Graphic.defaultGraphicMaterial);

    // 图集都从左上开始编号，模式图内缩几像素以免缩放时采到相邻卡面。
    private static void ImageCell(Rect r, Texture2D atlas, int index, int columns, int inset = 0)
    {
        if (!atlas) return;
        float dx = (float)inset / atlas.width, dy = (float)inset / atlas.height;
        Artwork(r, atlas, new Rect((index % columns) / (float)columns + dx,
            .5f - index / columns * .5f + dy, 1f / columns - 2 * dx, .5f - 2 * dy));
    }

    private bool Hot(Rect r) => panel == HallPanel.None && r.Contains(cursor);

    private void DrawHall(Rect bounds, CombatSetup_SO setup, CombatUI.HallArtwork hall, Action quit)
    {
        // 弹窗打开时只让弹窗接收按键，背景仍在 Repaint 中绘制。
        if (!painting && panel != HallPanel.None) { DrawPanel(bounds, null, quit); return; }
        HeaderControls(bounds, out var profile, out var archive, out var settings);
        if (Clicked(profile)) panel = HallPanel.Profile;
        if (Clicked(archive)) panel = HallPanel.Archive;
        if (Clicked(settings)) panel = HallPanel.Settings;
        if (painting)
        {
            DrawPlayer(profile, setup.heroArtwork, hall.playerName);
            DrawTool(archive, false);
            DrawTool(settings, true);
        }

        bool home = ScreenPage == Page.Home;
        if (!home && Button(new Rect(79, 138, 100, 44), "返回", size: 19))
        {
            Navigate(Page.Home);
            return;
        }
        if (painting)
        {
            string heading = home ? "选择模式" : ScreenPage == Page.Single ? "单人模式" : "多人模式";
            float x = home ? 84 : 195;
            Label(new Rect(x, 139, 114, 42), heading, 23, Paper, true);
            Fill(new Rect(x + 128, 160, (home ? 628 : 924) - x - 128, 1), Rim);
            Diamond(x + 126, 160, 6, Gold);
            Diamond(home ? 630 : 926, 160, 6, Gold);
        }

        var cards = home ? HomeCards : ScreenPage == Page.Single ? SoloCards : MultiplayerCards;
        for (int slot = 0; slot < cards.Length; slot++)
        {
            var r = Center(219 + slot * 296, 431, 264, 454);
            if (ModeCard(r, hall?.modes, cards[slot], slot))
            {
                switch (cards[slot])
                {
                    case HallCard.Solo: case HallCard.Multiplayer:
                        expandedAt = Now;
                        Navigate(cards[slot] == HallCard.Solo ? Page.Single : Page.Versus);
                        break;
                    case HallCard.Computer: StartLocal(Mode.Computer); break;
                    case HallCard.Training: StartLocal(Mode.Tutorial); break;
                    case HallCard.Room: Navigate(Page.Multi); break;
                    case HallCard.Local: StartLocal(Mode.Local); break;
                }
                return;
            }
        }

        if (LowerButton(Center(179, 777, 192, 98), hall?.icons, 3)) { OpenRitual(Page.Shop); return; }
        if (LowerButton(Center(393, 777, 192, 98), hall?.icons, 4)) { OpenRitual(Page.Prayer); return; }
        if (LowerButton(Center(653, 777, 284, 98), hall?.icons, 5)) { OpenDecks(); return; }
        if (!painting) return;
        DrawBalances(hall, archive, settings);
        if (panel != HallPanel.None) DrawPanel(bounds, hall, quit);
    }

    private static void HeaderControls(Rect bounds, out Rect profile, out Rect archive, out Rect settings)
    {
        float y = bounds.yMin + 55;
        profile = new Rect(bounds.xMin + 36, y - 43, 294, 86);
        archive = Center(bounds.xMax - 143, y, 52, 52);
        settings = Center(bounds.xMax - 63, y, 52, 52);
    }

    private void DrawPlayer(Rect r, Sprite portrait, string name)
    {
        float x = r.x + 35, y = r.center.y;
        var frame = Center(x, y, 68, 68);
        Frame(frame, Hot(r) ? Glow : Brass, Navy, 2);
        if (portrait)
        {
            var src = portrait.rect;
            float side = Mathf.Min(src.width, src.height);
            var texture = portrait.texture;
            Artwork(Center(x, y, 62, 62), texture,
                new Rect((src.center.x - side / 2) / texture.width, (src.yMax - side) / texture.height,
                    side / texture.width, side / texture.height));
        }
        Diamond(x, y + 33, 7, Gold);
        text.alignment = TextAnchor.MiddleLeft;
        Label(new Rect(x + 54, y - 37, 220, 41), name, 24, Paper, true);
        Label(new Rect(x + 54, y + 2, 215, 33), Titles[selectedTitle], 19, Hot(r) ? Glow : Gold);
        text.alignment = TextAnchor.MiddleCenter;
    }

    private void DrawTool(Rect r, bool gear)
    {
        var p = r.center;
        Color color = Hot(r) ? Glow : Paper;
        Outline(r, Hot(r) ? new Color32(47, 56, 80, 255) : Navy, 0, 29);
        Outline(r, Hot(r) ? Glow : Brass, 1.5f, 29);
        if (!gear) { Label(r, "?", 33, color, true); return; }
        var saved = GUI.matrix;
        for (int i = 0; i < 8; i++)
        {
            GUI.matrix = saved * Matrix4x4.TRS(p, Quaternion.Euler(0, 0, i * 45), Vector3.one);
            Fill(Center(0, -13, 5.5f, 7), color);
        }
        GUI.matrix = saved;
        Outline(Center(p.x, p.y, 25, 25), color, 6, 13);
    }

    private void DrawBalances(CombatUI.HallArtwork hall, Rect archive, Rect settings)
    {
        int hover = Hot(archive) ? 3 : Hot(settings) ? 4 : -1;
        float x = 0;
        for (int i = 0; i < 3; i++)
        {
            var r = Center(archive.center.x - 134 - 143 * (2 - i), archive.center.y, 124, 42);
            var icon = Center(r.x + 16, r.center.y, 51, 51);
            bool hot = Hot(r) || Hot(icon);
            if (hot) { hover = i; x = r.center.x; }
            if (!DeckScreen) Outline(r, Navy, 0, 21);
            if (hot) Outline(r, Glow, 1, 21);
            if (i == 1) Relic(icon, hall.deckRelics, 0);
            else ImageCell(icon, hall.icons, i, 3);
            int count = i == 0 ? Wallet.Coins : i == 1 ? Wallet.Manuscripts : hall.dust;
            Label(Center(r.center.x + 17, r.center.y, 91, 43), count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                21, Paper, true);
        }
        if (hover != hint) { hint = hover; hintSince = Now; }
        if (hint < 0 || Now - hintSince < .28) return;
        if (hint >= 3)
        {
            var r = Center(hint == 3 ? archive.center.x : settings.center.x - 8, archive.center.y + 61, 128, 44);
            Frame(r, Brass, Navy);
            Label(r, hint == 3 ? "灰雾档案" : "设置", 19, Paper);
            return;
        }
        var box = Center(x, archive.center.y + 101, 312, 116);
        Frame(box, Brass, Navy, 1.5f);
        Label(Center(x, box.center.y - 32, 280, 34), IconNames[hint], 22, Gold, true);
        string info = hint == 0 ? "大厅货币，与对局内的金镑分开" :
            hint == 1 ? "拆解档案获得，用于编纂档案" : "收藏资源，用途将在后续版本开放";
        Label(Center(x, box.center.y, 304, 31), info, 17, Paper);
        Label(Center(x, box.center.y + 30, 282, 28), hint == 0 ? "可在商店购买祈祷蜡烛" :
            hint == 1 ? "在档案馆中打开档案即可操作" : "当前为示例数量", 16, Muted);
    }

    private bool ModeCard(Rect slot, Texture2D art, HallCard card, int column)
    {
        bool locked = card is HallCard.Story or HallCard.Matchmaking;
        if (!painting) return !locked && Clicked(slot);
        bool hot = !locked && Hot(slot);
        var r = slot;
        if (motion)
        {
            if (hot && pressed != slot) r.y -= 7;
            if (ScreenPage != Page.Home)
                r.x -= column * 14f * (1 - Mathf.SmoothStep(0, 1, (float)(Now - expandedAt) * 5));
        }
        float x = r.center.x, y = r.yMax;
        var border = locked ? Rim : hot ? Glow : Gold;
        Fill(new Rect(r.x + 5, r.y + 8, r.width, r.height), Shade);
        Frame(r, border, Navy, hot ? 4 : 2);
        var image = Center(x, r.center.y, r.width - 12, r.height - 12);
        ImageCell(image, art, (int)card, 4, 4);
        if (locked) Fill(image, new Color32(6, 13, 35, 100));
        Gradient(new Rect(image.x, y - 139, image.width, 133), 1);
        Outline(image, hot ? Glow : Rim, 1);
        if (locked)
        {
            var badge = Center(x, r.y + 41, 108, 36);
            Frame(badge, Brass, Navy);
            Label(badge, "未开放", 18, Paper);
        }
        Fill(Center(x, y - 69, 123, 1), border);
        Diamond(x, y - 69, 10, Navy);
        Diamond(x, y - 69, 6, border);
        Label(Center(x, y - 39, 234, 53), ModeTitles[(int)card], 31, hot ? Glow : Paper, true);
        if (card == HallCard.Room && hot)
        {
            var badge = Center(x, r.y + 41, 156, 36);
            Frame(badge, Brass, Navy);
            Label(badge, "创建或加入房间", 18, Paper);
        }
        return false;
    }

    private bool LowerButton(Rect r, Texture2D icons, int id)
    {
        if (!painting) return Clicked(r);
        bool hot = Hot(r);
        float y = r.center.y;
        Fill(new Rect(r.x + 4, r.y + 5, r.width, r.height), Shade);
        Frame(r, hot ? Glow : Brass, hot ? new Color32(32, 48, 75, 255) : Navy, 2);
        Outline(Center(r.center.x, y, r.width - 12, r.height - 12), new Color32(98, 83, 64, 255), 1);
        float size = id == 5 ? 105 : 84;
        if (id == 4) DrawCandle(Center(r.x+50, y+2, 66, 71));
        else ImageCell(Center(r.x + (id == 5 ? 65 : 49), y, size, size), icons, id, 3);
        Label(new Rect(r.x + size - 5, r.y, r.width - size - 4, r.height), IconNames[id], 24,
            hot ? Glow : Paper, true);
        return false;
    }

    private void DrawPanel(Rect bounds, CombatUI.HallArtwork hall, Action quit)
    {
        Fill(bounds, new Color32(4, 9, 24, 192));
        Frame(Center(720, 450, 652, 474), Brass, Navy, 2);
        Frame(Center(720, 450, 636, 458), Rim, Navy);
        string title = panel switch
        {
            HallPanel.Archive => "灰雾档案",
            HallPanel.Settings => "设置",
            _ => "选择称号"
        };
        Label(Center(720, 278, 510, 62), title, 34, Paper, true);
        Fill(Center(720, 322, 500, 1), Rim);
        if (painting) Diamond(720, 322, 8, Gold);
        switch (panel)
        {
            case HallPanel.Profile:
                for (int i = 0; i < Titles.Length; i++)
                {
                    if (!Button(Center(720, 380 + i * 73, 356, 55), Titles[i], selectedTitle == i)) continue;
                    selectedTitle = i;
                    PlayerPrefs.SetInt(TitleKey, i);
                }
                break;
            case HallPanel.Settings:
                if (Button(Center(720, 380, 356, 55), motion ? "大厅动效    开" : "大厅动效    关"))
                {
                    motion = !motion;
                    PlayerPrefs.SetInt(MotionKey, motion ? 1 : 0);
                }
                if (Button(Center(720, 453, 356, 55), Application.isEditor ? "全屏显示（仅客户端）" :
                    Screen.fullScreen ? "全屏显示    开" : "全屏显示    关", enabled: !Application.isEditor))
                    Screen.fullScreen = !Screen.fullScreen;
                if (Button(Center(720, 526, 356, 55), "退出游戏")) quit();
                break;
            case HallPanel.Archive:
                DrawArchive();
                break;
        }
        if (Button(Center(720, 620, 194, 52), "返回", size: 21)) panel = HallPanel.None;
    }

    private void DrawArchive()
    {
        if (Button(Center(536, 380, 166, 50), "战场", archiveTab == 0)) archiveTab = 0;
        if (Button(Center(720, 380, 166, 50), "占卜", archiveTab == 1)) archiveTab = 1;
        if (Button(Center(904, 380, 166, 50), "晋升", archiveTab == 2)) archiveTab = 2;
        if (!painting) return;
        var (first, second, third) = archiveTab switch
        {
            0 => ("将手牌拖至高亮格，松手部署单位或施放法术。", "左键选择己方角色，再点空格移动或点敌人普攻。", "未选中角色时，右键己方角色使用能力。"),
            1 => ("右键己方英雄或头像，发动开局选定的占卜术。", "占卜和英雄进退场不能在同一回合进行。", "使用带有「可启示」的能力时，可消耗启示点强化效果。"),
            _ => ("占卜家完全消化后，点击药瓶寻找魔药材料。", "收集独角结晶和完整人脸玫瑰，再次点击药瓶。", "选定小丑能力后，英雄休眠，其他单位仍可行动。")
        };
        text.alignment = TextAnchor.MiddleLeft;
        Label(new Rect(452, 430, 536, 42), first, 19, Paper);
        Label(new Rect(452, 477, 536, 42), second, 19, Paper);
        Label(new Rect(452, 524, 536, 42), third, 19, Paper);
        text.alignment = TextAnchor.MiddleCenter;
    }
}
