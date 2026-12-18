using System;
using Mysterious_Cards.Combat;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        // Null means pass-and-play. Only the presentation layer uses this value.
        internal int? FixedViewer;
        internal int ViewerId => FixedViewer ?? CurrentPlayer;
        internal bool LocalTurn => ViewerId == CurrentPlayer;
    }
}

internal sealed partial class GameFlow : IDisposable
{
    internal enum Page { Home, Single, Versus, Multi, Lobby, Board, Decks, DeckLibrary, DeckMode, DeckPath, DeckAbility, Shop, Prayer, DeckPromotion }
    internal enum Mode { Local, Tutorial, Computer, Online }
    internal Page ScreenPage { get; private set; }
    internal Mode GameMode { get; private set; }
    internal RoomReply Room { get; private set; }
    private readonly string defaultAddress = "ws://127.0.0.1:8787/ws";
    internal string Address;
    internal string Code = "";
    internal bool Online => GameMode == Mode.Online;
    internal bool SinglePlayer => GameMode is Mode.Tutorial or Mode.Computer;
    internal bool Hosting => desktopHost != null;
    private bool Connecting => Hosting || Online;
    internal bool OnBoard => ScreenPage == Page.Board;
    private bool PlayingAction => OnBoard && manager.ActionLocked;
    internal bool Blocked => PlayingAction || confirmExit || (Online && (pending != null || Reconnecting ||
        Room == null || (Room.Phase == "game" && !Room.Online[1 - Room.Seat])));
    internal bool Reconnecting => retryUntil > 0;
    internal bool CanReady => Room != null && !Room.Ready[Room.Seat] && !Blocked &&
        (Room.Phase == "lobby" || Room.Phase == "finished" && Room.Online[1 - Room.Seat]);

    private readonly CombatManager manager;
    private DesktopRoomHost desktopHost;
    private RoomSocket socket;
    private int lastDivinationSeen;
    private InviteRetry inviteRetry;
    internal bool WaitingToRetry => inviteRetry != null && socket == null;
    private Uri endpoint;
    private string pending, notice, invitation;
    private double lastMessage, sent, nextPing, retryAt, retryUntil, noticeUntil;
    private bool confirmExit, changed, customServer, pastedInvite;
    private SoloGame solo;
    private static double Now => Time.realtimeSinceStartupAsDouble;

    internal GameFlow(CombatManager manager)
    {
        this.manager = manager;
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-roomUrl");
        string configured = i >= 0 && i + 1 < args.Length ? args[i + 1] :
            Environment.GetEnvironmentVariable("MC_ROOM_URL");
        customServer = !string.IsNullOrWhiteSpace(configured);
        if (customServer)
            defaultAddress = configured.Trim();
        Address = defaultAddress;
        Application.runInBackground = true;
    }

    internal void Navigate(Page page)
    {
        editing = null;
        ScreenPage = page;
        notice = null;
    }

    internal void StartLocal(Mode mode)
    {
        if (mode == Mode.Online || Connecting)
            return;
        GameMode = mode;
        ScreenPage = Page.Board;
        confirmExit = false;
        notice = null;
        // 单人均由玩家先手。仅教学固定牌序，人机照常洗牌。
        int? human = SinglePlayer ? 1 : null;
        manager.StartLocal(human, mode == Mode.Tutorial ? SoloTutorial.DeckSeed : null, forcedFirstPlayer: human);
        solo = SinglePlayer ? new SoloGame(manager, mode == Mode.Tutorial) : null;
        changed = true;
    }

    internal void Restart()
    {
        if (!Online)
            StartLocal(GameMode);
        else if (CanReady)
            ReadyWithDeck();
    }

    private void Notify(string text, float duration = 6)
    {
        notice = text;
        noticeUntil = Now + duration;
    }

    internal void Connect(bool create)
    {
        if (Connecting)
            return;
        editing = notice = null;
        if (create && !customServer)
        {
            ClearInvite();
            desktopHost = new DesktopRoomHost();
            return;
        }
        if (!create && !customServer && !pastedInvite)
        {
            Notify("请先粘贴朋友发来的完整邀请");
            return;
        }
        Address = Address.Trim();
        Code = Code.Trim().ToUpperInvariant();
        if (!Uri.TryCreate(Address, UriKind.Absolute, out endpoint) || endpoint.Scheme is not ("ws" or "wss")
            || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0)
        {
            Notify("请填写完整的 ws 或 wss 服务器地址");
            return;
        }
        if (!create && Code.Length != 6)
        {
            Notify("请输入 6 位房间码");
            return;
        }
        BeginConnection(create);
    }

    private void BeginConnection(bool create)
    {
        GameMode = Mode.Online;
        inviteRetry = !create && pastedInvite ? new InviteRetry(Now) : null;
        Open(new RoomRequest { Op = create ? "create" : "join", Code = create ? null : Code });
    }

    private void TickHost()
    {
        var error = desktopHost.Error;
        if (error != null)
        {
            Back(Page.Multi, error);
            return;
        }
        if (Online || desktopHost.Url == null)
            return;

        Address = desktopHost.Url;
        if (!Uri.TryCreate(Address, UriKind.Absolute, out endpoint) ||
            !TunnelInvite.SocketAddress(endpoint, Address, desktopHost.Port).IsLoopback)
        {
            Back(Page.Multi, "无法读取本机房间地址，请重新创建房间");
            return;
        }
        BeginConnection(true);
    }

    private void Open(RoomRequest request)
    {
        socket?.Dispose();
        lastDivinationSeen = 0;
        pending = request.Op;
        lastMessage = sent = Now;
        nextPing = Now + 15;
        var destination = Hosting
            ? TunnelInvite.SocketAddress(endpoint, desktopHost.Url, desktopHost.Port)
            : TunnelInvite.SocketAddress(endpoint, Environment.GetEnvironmentVariable("MC_ROOM_URL"),
                Environment.GetEnvironmentVariable("MC_HOST_PORT"));
        socket = new RoomSocket(destination, request);
    }

    internal bool Submit(RoomRequest request)
    {
        if (Room == null || socket == null || pending != null || Reconnecting || PlayingAction)
            return false;
        request.Version = Room.Version;
        sent = Now;
        pending = request.Op;
        socket.Send(request);
        return true;
    }

    // 双方独立确认播放完毕。回执不占用行动请求，等待对方期间仍收发心跳、处理重连。
    internal void ConfirmDivination(int id)
    {
        if (id == lastDivinationSeen || Room?.DivinationId != id || socket == null || Reconnecting || pending == "leave")
            return;
        socket.Send(new RoomRequest { Op = "divinationSeen", DivinationId = id });
        lastDivinationSeen = id;
    }

    internal void Leave()
    {
        confirmExit = false;
        if (Online && socket != null && Room != null && !Reconnecting)
        {
            pending = "leave";
            sent = Now;
            socket.Send(new RoomRequest { Op = "leave" });
        }
        else
            Back(Page.Home);
    }

    private void Back(Page page, string error = null)
    {
        manager.CancelCharge();
        if (Hosting || page is Page.Home or Page.Versus)
            ClearInvite();
        Dispose();
        ClearRoomDeck();
        Room = null;
        solo = null;
        editing = null;
        endpoint = null;
        pending = notice = invitation = null;
        confirmExit = false;
        GameMode = Mode.Local;
        retryUntil = 0;
        ScreenPage = page;
        changed = true;
        if (error != null)
            Notify(error, 10);
    }

    private void ClearInvite()
    {
        if (Hosting || pastedInvite)
            Address = defaultAddress;
        Code = "";
        pastedInvite = false;
    }

    public void Dispose()
    {
        Unsubscribe();
        archiveType?.Dispose();
        archiveType = null;
        deckFrames.Dispose();
        DisposeManuscriptArt();
        DisposeRitualMist();
        DisposePrayerArt();
        if (fade) UnityEngine.Object.Destroy(fade);
        if (stripFade) UnityEngine.Object.Destroy(stripFade);
        if (diamondMask) UnityEngine.Object.Destroy(diamondMask);
        fade = null;
        inviteRetry = null;
        socket?.Dispose();
        socket = null;
        desktopHost?.Dispose();
        desktopHost = null;
    }

    private void Lost(string reason)
    {
        choosingRoomDeck = false;
        manager.CancelCharge();
        Debug.Log("[Room] " + reason);
        var openingFailure = socket?.OpeningFailure;
        // A new socket must resume the same room. Keep its server and tunnel alive.
        socket?.Dispose();
        socket = null;
        if (pending == "leave")
            Back(Page.Home);
        else if (Room?.Seat == 1 && invitation != null && Room.Cause == "leave" && !Room.Online[0])
            Back(Page.Home, "房主已离开，临时房间已关闭");
        else if (inviteRetry != null)
        {
            if (!inviteRetry.TrySchedule(Now, openingFailure))
                Back(Page.Multi, inviteRetry.Message + "。" + inviteRetry.Advice);
        }
        else if (Room == null)
            Back(Page.Multi, "连接失败，请检查服务器地址和服务是否已启动  ·  " + reason);
        else
        {
            pending = null;
            if (!Reconnecting)
                retryUntil = Now + 90;
            retryAt = Now + 2;
        }
    }

    internal bool Tick(bool menu)
    {
        if (Hosting)
            TickHost();
        if (Online)
        {
            // 归位前将后续快照留在收件队列，避免下一条指令或超时换手盖掉撞击。
            // 攻击中的占卜需要继续接收双方确认和恢复消息。
            while (socket != null && !(OnBoard && manager.AnimatingAttack && !manager.ResolvingDivination)
                && socket.Read(out var reply))
            {
                lastMessage = Now;
                if (reply.Op == "pong")
                    continue;
                if (reply.Op == "lost")
                {
                    Lost(reply.Error);
                    break;
                }
                if (reply.Op == "left")
                {
                    Back(Page.Home, reply.Error);
                    break;
                }
                if (pending == "leave")
                    continue;
                if (reply.Op == "error")
                {
                    manager.CancelCharge();
                    if (Room == null || Reconnecting)
                        Back(Page.Multi, reply.Error);
                    else
                    {
                        pending = null;
                        Notify(reply.Error);
                        changed = true;
                    }
                    break;
                }
                try { Accept(reply); }
                catch (Exception e)
                {
                    InvalidState(e);
                    break;
                }
            }
            if (socket != null)
            {
                if (pending != null && Now - sent > (pending == "leave" ? 3 : 12) || Now - lastMessage > 35)
                    Lost("连接超时");
                else if (Now >= nextPing)
                {
                    nextPing = Now + 15;
                    socket.Send(new RoomRequest { Op = "ping" });
                }
            }
            if (WaitingToRetry && Now >= inviteRetry.Deadline)
                Back(Page.Multi, inviteRetry.Message + "。" + inviteRetry.Advice);
            else if (WaitingToRetry && Now >= inviteRetry.RetryAt)
                Open(new RoomRequest { Op = "join", Code = Code });
            else if (Reconnecting && Now >= retryUntil)
                Back(Page.Multi, "重连超时，请重新建房");
            else if (Reconnecting && socket == null && Now >= retryAt)
                Open(new RoomRequest { Op = "resume", Code = Room.Code, Token = Room.Token });
        }
        if (OnBoard)
        {
            try
            {
                if (manager.TickTurn())
                    changed = true;
                else if (!Online && !menu && !confirmExit && !manager.ActionLocked)
                    solo?.Tick();
            }
            // 普攻快照会延迟到撞击帧还原，沿用普通快照的错误处理。
            catch (Exception e) when (Online && manager.AnimatingAttack)
            {
                InvalidState(e);
            }
        }
        bool redraw = changed;
        changed = false;
        return redraw;
    }

    private void InvalidState(Exception e)
    {
        Debug.LogError("[Room] 无法还原对局 " + e);
        Back(Page.Multi, "无法读取对局，请检查双方游戏和服务器的版本");
    }

    private void Accept(RoomReply reply)
    {
        if (reply.Op != "state" || reply.Seat is not (0 or 1) || reply.Ready?.Length != 2 ||
            reply.Online?.Length != 2 || (Room != null && (reply.Seat != Room.Seat || reply.Code != Room.Code)))
            throw new InvalidOperationException("房间信息无效");
        if (Room != null && reply.Version <= Room.Version)
            return;
        bool newRound = Room == null || Room.Round != reply.Round;
        bool resume = Reconnecting;
        retryUntil = 0;
        if (pending == "ready" ? reply.Ready[reply.Seat] || reply.Cause == "start" :
            pending == reply.Cause || reply.Phase == "finished")
            pending = null;
        if (Room == null)
            invitation = TunnelInvite.Create(endpoint.OriginalString, reply.Code);
        inviteRetry = null;
        Room = reply;
        if (newRound || reply.DivinationId == 0)
            lastDivinationSeen = 0;
        ScreenPage = reply.Phase == "lobby" ? Page.Lobby : Page.Board;
        if (OnBoard || !CanReady) choosingRoomDeck = false;
        Debug.Log($"[Room] P{reply.Seat + 1} round={reply.Round} v={reply.Version} {reply.Cause} {reply.Phase}");
        if (OnBoard)
        {
            if (newRound || reply.Phase == "finished" || reply.DivinationId > 0)
                confirmExit = false;
            manager.AcceptState(reply, newRound, resume);
            changed = true;
        }
    }
}
