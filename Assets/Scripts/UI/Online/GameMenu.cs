using System;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed partial class GameFlow
{
    private static readonly Color Ink = new Color32(13, 25, 34, 255);
    private static readonly Color Gold = new Color32(233, 189, 119, 255);
    private static readonly Color Paper = new Color32(248, 238, 213, 255);
    private static readonly Color Mint = new Color32(96, 228, 199, 255);
    private static readonly Color Muted = new Color32(161, 185, 194, 255);
    private static readonly Color Rim = new Color32(128, 111, 77, 255);
    private static readonly Color Shade = new Color32(4, 11, 18, 180);
    private readonly GUIStyle text = new() { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
    private Keyboard keyboard;
    private Vector2 cursor;
    private Rect? pressed;
    private string editing;
    private bool replace, down, up, painting;
    private static float UiScale => Mathf.Max(0.01f, Mathf.Min(Screen.width / 1440f, Screen.height / 900f));

    // Unity's New Input System delivers the same input to the menu as the board.
    // OnGUI is paint-only. Hit tests reuse exactly the rectangles used for painting.
    internal bool HandleMenu(Action quit)
    {
        var pointer = Pointer.current;
        if (keyboard != Keyboard.current)
        {
            Unsubscribe();
            keyboard = Keyboard.current;
            if (keyboard != null) keyboard.onTextInput += Type;
        }
        if (ScreenPage != Page.Multi || Connecting)
            editing = null;
        if (RitualScreen && keyboard?.escapeKey.wasPressedThisFrame == true)
        {
            RitualBack(pointer);
            return true;
        }
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            if (confirmExit) { confirmExit = false; return true; }
            if (choosingRoomDeck) { choosingRoomDeck = false; return true; }
            if (panel != HallPanel.None) { panel = HallPanel.None; return true; }
            if (DeckScreen) { DeckBack(); return true; }
            if (!OnBoard)
            {
                if (ScreenPage == Page.Lobby) Leave();
                else if (Connecting) Back(Page.Multi);
                else if (editing != null) editing = null;
                else if (ScreenPage == Page.Multi) Back(Page.Versus);
                else Navigate(Page.Home);
                return true;
            }
        }
        if (ScreenPage == Page.Multi && !Connecting && !customServer && keyboard != null &&
            (keyboard.ctrlKey.isPressed || keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed) &&
            keyboard.vKey.wasPressedThisFrame)
            PasteInvitation(GUIUtility.systemCopyBuffer);
        if (editing != null && keyboard != null)
        {
            bool command = keyboard.ctrlKey.isPressed || keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed;
            if (keyboard.tabKey.wasPressedThisFrame)
                Focus(editing == "code" ? "url" : "code");
            if (command && keyboard.aKey.wasPressedThisFrame)
                replace = true;
            else if (command && keyboard.vKey.wasPressedThisFrame)
            {
                string pasted = GUIUtility.systemCopyBuffer.Trim();
                if (pasted.Contains("#"))
                    PasteInvitation(pasted);
                else
                {
                    replace = true;
                    foreach (char ch in pasted) Insert(ch);
                }
            }
            else if (command && keyboard.cKey.wasPressedThisFrame)
                GUIUtility.systemCopyBuffer = editing == "code" ? Code : Address;
            else if (keyboard.backspaceKey.wasPressedThisFrame || keyboard.deleteKey.wasPressedThisFrame)
            {
                string current = editing == "code" ? Code : Address;
                string next = replace || current.Length == 0 ? "" : current.Substring(0, current.Length - 1);
                if (editing == "code") Code = next;
                else Address = next;
                replace = false;
            }
            else if (keyboard.enterKey.wasPressedThisFrame)
            {
                if (editing == "code") Connect(false);
                editing = null;
            }
        }

        if (pointer == null) return false;
        var pos = pointer.position.ReadValue();
        var size = new Vector2(Screen.width, Screen.height) / UiScale;
        var bounds = new Rect(new Vector2(720, 450) - size / 2, size);
        cursor = bounds.min + new Vector2(pos.x, Screen.height - pos.y) / UiScale;
        down = pointer.press.wasPressedThisFrame;
        up = pointer.press.wasReleasedThisFrame;
        if (RitualScreen)
        {
            if (down) pressed = null;
            HandleRitual(pointer);
            if (up) pressed = null;
            return true;
        }
        if (DeckScreen && HandleDeckInput(pointer)) return true;
        if (choosingRoomDeck && Mouse.current?.rightButton.wasPressedThisFrame == true)
        { choosingRoomDeck = false; pressed = null; return true; }
        if (!down && !up) return false;
        if (down)
        {
            pressed = null;
            editing = null;
        }
        if (OnBoard) DrawTools(bounds);
        else DrawFront(bounds, null, null, quit);
        bool consumed = pressed.HasValue;
        if (up) pressed = null;
        return consumed;
    }

    private void Unsubscribe()
    {
        FocusSearch(false);
        if (keyboard != null) keyboard.onTextInput -= Type;
        keyboard = null;
    }

    private void Focus(string name)
    {
        editing = name;
        replace = true;
    }

    private void PasteInvitation(string value)
    {
        ClearInvite();
        if (!TunnelInvite.TryParse(value, out var url, out var code))
        {
            Notify("邀请无效，请让房主点击「复制邀请」并发送完整内容");
            return;
        }
        Address = url;
        Code = code;
        pastedInvite = true;
        customServer = false;
        editing = null;
        Notify("邀请已填入，点击「加入房间」连接", 4);
    }

    private void Type(char c)
    {
        if (CollectionScreen) { SearchCharacter(c); return; }
        if (editing == null || ScreenPage != Page.Multi || Connecting || keyboard.ctrlKey.isPressed ||
            keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed)
            return;
        Insert(c);
    }

    private void Insert(char c)
    {
        if (c < '!' || c > '~') return;
        if (editing == "code")
        {
            if (!char.IsLetterOrDigit(c)) return;
            if (replace) Code = "";
            if (Code.Length < 6) Code += char.ToUpperInvariant(c);
        }
        else
        {
            if (replace) Address = "";
            if (Address.Length < 256) Address += c;
        }
        replace = false;
        notice = null;
    }

    private void Fill(Rect r, Color color)
    {
        if (!painting) return;
        GUI.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void Frame(Rect r, Color border, Color background, float width = 1)
    {
        Fill(r, border);
        Fill(new Rect(r.x + width, r.y + width, r.width - 2 * width, r.height - 2 * width), background);
    }

    private void Label(Rect r, string title, int size, Color color, bool bold = false)
    {
        if (!painting) return;
        if (archiveType?.Active == true)
        {
            archiveType.Draw(r, title, size, color, bold);
            return;
        }
        text.fontSize = size;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.normal.textColor = color;
        GUI.Label(r, title, text);
    }

    private bool Clicked(Rect r)
    {
        if (painting || !r.Contains(cursor)) return false;
        if (down) pressed = r;
        return up && pressed == r;
    }

    private bool Button(Rect r, string title, bool primary = false, bool enabled = true, int size = 23)
    {
        if (!painting) return enabled && Clicked(r);
        bool hover = enabled && r.Contains(cursor);
        Color bg = enabled && primary ? hover ? Paper : Gold : hover ? new Color32(27, 61, 67, 255) : Ink;
        Frame(r, !enabled ? new Color32(55, 70, 76, 255) : hover ? Mint : primary ? Paper : Rim, bg, 2);
        Label(r, title, size, !enabled ? Muted : primary ? Ink : Paper, primary);
        return false;
    }

    private void Field(Rect r, string name, string value)
    {
        if (!painting)
        {
            if (down && !Connecting && r.Contains(cursor)) Focus(name);
            return;
        }
        bool active = editing == name;
        Frame(r, active ? Mint : Rim, active && replace ? new Color32(28, 67, 73, 255) : new Color32(4, 15, 22, 255));
        if (value.Length > 34) value = "…" + value.Substring(value.Length - 32);
        if (active && !replace && Now % 1 < 0.55) value += "|";
        Label(r, value, value.Length > 25 ? 19 : 23, Paper);
    }

    internal void Draw(Font font, CombatScene scene, CombatUI.HallArtwork hall, bool menu, Action quit)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        painting = true;
        text.font = font;
        var full = new Rect(0, 0, Screen.width, Screen.height);
        if (OnBoard && !menu && !confirmExit && !manager.ResolvingDivination)
            solo?.Draw(font, full);
        float scale = UiScale;
        var matrix = GUI.matrix;
        var offset = full.center - new Vector2(720, 450) * scale;
        var bounds = new Rect(-offset / scale, full.size / scale);
        GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one * scale);
        try
        {
            if (OnBoard)
                DrawTools(bounds);
            else if (RitualScreen)
                DrawRitual(bounds);
            else
            {
                DrawHallBackground(bounds, DeckScreen ? hall.deckTable : hall.background);
                DrawFront(bounds, scene.setup, hall, quit);
            }
            if (notice != null && panel == HallPanel.None && Now < noticeUntil && (!DeckScreen || popup == Popup.None))
            {
                bool grid = CollectionScreen && DetailId == null;
                var r = grid ? Center(layout.Grid.center.x,layout.Grid.yMax+15,layout.Grid.width,28) :
                    DeckScreen ? Center(720, DetailId == null ? 855 : 778, 860, 52)
                    : new Rect(200, ScreenPage == Page.Home ? 841 : 806, 1040, 50);
                Fill(r, Ink);
                Label(r, notice, grid ? 17 : 21, Gold);
            }
        }
        finally { GUI.matrix = matrix; painting = false; }
    }

    private void DrawFront(Rect bounds, CombatSetup_SO setup, CombatUI.HallArtwork hall, Action quit)
    {
        if (choosingRoomDeck && !painting) { DrawRoomChoices(bounds); return; }
        if (DeckScreen) { DrawDecks(bounds, quit); return; }
        if (ScreenPage is Page.Home or Page.Single or Page.Versus)
        {
            DrawHall(bounds, setup, hall, quit);
            return;
        }
        Fill(new Rect(782, 120, 515, 678), Shade);
        Frame(new Rect(774, 110, 515, 678), Rim, Ink, 2);
        Frame(new Rect(782, 118, 499, 662), new Color32(69, 68, 59, 255), Ink);
        string title = ScreenPage == Page.Multi ? "好友房间" : "对战房间";
        Label(new Rect(810, 162, 443, 66), title, 39, Paper, true);
        Fill(new Rect(830, 248, 403, 1), Rim);
        if (ScreenPage == Page.Multi)
            DrawMultiplayer();
        else
        {
            bool tunnel = invitation != null;
            Label(new Rect(810, 265, 443, 39), tunnel ? "让朋友在「创建房间」页粘贴邀请" : "将房间码发给使用同一服务器的朋友", 20, Muted);
            Label(new Rect(810, 313, 270, 70), Room.Code, 49, Gold, true);
            if (Button(new Rect(1092, 327, 147, 48), tunnel ? "复制邀请" : "复制房间码", size: 20))
            {
                GUIUtility.systemCopyBuffer = invitation ?? Room.Code;
                Notify(tunnel ? "已复制临时地址和房间码，请勿公开分享" : "房间码已复制", 3);
            }
            for (int i = 0; i < 2; i++)
            {
                int y = 380 + i * 45;
                Color side = Room.Seat == i ? Mint : Paper;
                Label(new Rect(821, y, 180, 48), Room.Seat == i ? "己方" : "敌方", 23, side, true);
                string status = !Room.Online[i] ? "等待加入" : Room.Ready[i] ? "已准备" : "未准备";
                Label(new Rect(1050, y, 188, 48), status, 21, Room.Ready[i] ? Mint : Muted);
            }
            DrawRoomDeck();
            string label = Reconnecting ? "正在重新连接…" : Room.Ready[Room.Seat] ? "已准备，等待对手" : "准备对战";
            if (Button(new Rect(829, 562, 405, 66), label, true, CanReady))
                ReadyWithDeck();
            if (Hosting)
                Label(new Rect(810, 632, 443, 35), "房主离开后，临时房间将关闭", 18, Muted);
            if (Button(new Rect(909, 673, 245, 52), Hosting ? "关闭房间" : "离开房间", size: 20))
                Leave();
            if (painting && choosingRoomDeck) DrawRoomChoices(bounds);
        }
    }

    private void DrawMultiplayer()
    {
        if (Connecting)
        {
            Label(new Rect(810, 352, 443, 56), Hosting ? "正在创建房间" : "正在连接房间", 28, Paper, true);
            if (WaitingToRetry)
            {
                int seconds = Math.Max(1, (int)Math.Ceiling(inviteRetry.RetryAt - Now));
                Label(new Rect(810, 419, 443, 48), inviteRetry.Message, 22, Gold);
                Label(new Rect(810, 476, 443, 40), $"{seconds} 秒后自动重试", 21, Mint);
                Label(new Rect(810, 532, 443, 38), inviteRetry.Advice, 18, Muted);
            }
            else
                Label(new Rect(810, 419, 443, 72), Hosting && !Online ? desktopHost.Status : "正在连接服务器…", 21, Mint);
            if (Button(new Rect(909, 673, 245, 52), Hosting ? "取消创建" : "取消连接", size: 20))
                Back(Page.Multi);
            return;
        }

        if (customServer)
        {
            Label(new Rect(830, 267, 403, 38), "服务器地址", 20, Muted);
            Field(new Rect(818, 311, 427, 56), "url", TunnelInvite.DisplayAddress(Address));
            Label(new Rect(818, 478, 219, 38), "6 位房间码", 20, Muted);
            Field(new Rect(818, 524, 219, 60), "code", Code);
            if (Button(new Rect(1050, 471, 195, 44), "粘贴邀请", size: 20))
                PasteInvitation(GUIUtility.systemCopyBuffer);
        }
        else
        {
            Label(new Rect(810, 273, 443, 46), "由这台电脑主持对战", 24, Paper, true);
            Label(new Rect(810, 320, 443, 32), "通过 Cloudflare 创建临时房间", 20, Muted);
            Label(new Rect(810, 352, 443, 30), "离开房间或退出游戏后，邀请失效", 18, Muted);
            Label(new Rect(810, 474, 443, 44), pastedInvite ? "受邀房间    " + Code : "已有邀请？请先复制朋友发来的完整邀请",
                20, pastedInvite ? Mint : Muted);
            if (Button(new Rect(818, 524, 219, 60), "粘贴邀请"))
                PasteInvitation(GUIUtility.systemCopyBuffer);
        }
        if (Button(new Rect(818, 392, 427, 66), customServer ? "在此服务器建房" : "创建房间", !pastedInvite))
            Connect(true);
        if (Button(new Rect(1050, 524, 195, 60), "加入房间", pastedInvite, customServer || pastedInvite))
            Connect(false);
        if (Button(new Rect(818, 600, 427, 48), customServer ? "返回好友对战" : "自定义服务器", size: 19))
        {
            ClearInvite();
            customServer = !customServer;
            notice = null;
        }
        if (Button(new Rect(909, 673, 245, 52), "返回", size: 20))
            Back(Page.Versus);
    }

    internal void ConfirmExit() => confirmExit = true;

    private void DrawTools(Rect bounds)
    {
        if (!painting && manager.AnimatingAttack && !manager.ResolvingDivination)
        {
            pressed = null;
            return;
        }
        // 结算独占画面。掉线时仍可看到连接状态和离开房间的入口。
        if (manager.ResolvingDivination && (!manager.Divinations.Waiting ||
            !Reconnecting && (!Online || Room.Online[1 - Room.Seat])))
        {
            pressed = null;
            return;
        }
        bool finished = manager.Battle.IsFinished;
        bool inRoom = Online && Room != null;
        var button = new Rect(bounds.xMax - 324, bounds.yMin + 24, 122, 44);
        if (!confirmExit && Button(button, Hosting ? "关闭房间" : inRoom ? "离开房间" : "返回大厅", size: 18))
        {
            if (finished || Reconnecting) Leave();
            else ConfirmExit();
            return;
        }
        string status = null;
        if (Reconnecting)
            status = "连接中断，正在重连…";
        else if (inRoom && !Room.Online[1 - Room.Seat] && !finished)
            status = "对方掉线，等待重连";
        else if (manager.Battle.OpeningPlayer >= 0 && manager.Battle.FixedViewer.HasValue &&
            manager.Battle.OpeningPlayer != manager.Battle.ViewerId)
            status = "等待对手选择起始能力";
        else if (inRoom && !manager.Battle.LocalTurn && manager.Battle.HasPendingScry)
            status = "敌方正在占卜";
        else if (inRoom && !finished && manager.Battle.OpeningPlayer < 0)
            status = "房间  " + Room.Code;
        if (status != null)
        {
            var badge = new Rect(bounds.xMax - 399, bounds.yMin + 75, 214, 40);
            Fill(badge, Shade);
            Label(badge, status, 17, Mint);
        }
        if (!confirmExit)
            return;
        Fill(bounds, Shade);
        Frame(new Rect(434, 310, 572, 280), Rim, Ink, 2);
        Label(new Rect(458, 345, 524, 53), inRoom ? "结束这场对战？" : "返回大厅？", 32, Paper, true);
        Label(new Rect(458, 411, 524, 44), Hosting ? "返回大厅将判负并关闭房间，投降可留房再战" :
            inRoom ? "离开进行中的对局将判负" : "当前对局的进度将丢失", 21, Muted);
        if (Button(new Rect(462, 493, 155, 54), "继续对战", size: 19))
            confirmExit = false;
        if (inRoom && Button(new Rect(642, 493, 155, 54), "投降留房", false,
            !Reconnecting && pending == null && !manager.ResolvingDivination, 19))
        {
            confirmExit = false;
            Submit(new RoomRequest { Op = "concede" });
        }
        if (Button(new Rect(822, 493, 155, 54), "返回大厅", true, size: 19))
            Leave();
    }
}
