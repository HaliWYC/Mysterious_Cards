#if ROOM_CHECKS
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

internal sealed partial class GameFlow
{
    internal bool EnteringCode => editing == "code" && Keyboard.current == keyboard;
    internal void InterruptForTest() => Lost("test disconnect");
    internal string InvitationForTest => invitation ?? Room.Code;
    internal void PasteForTest(string value) => PasteInvitation(value);
    internal DesktopRoomHost HostForTest => desktopHost;
    internal string NoticeForTest => notice;
}

// Only included in the two-window dev player, never in a distributed build.
public sealed class RoomPlayChecks : MonoBehaviour
{
    private string directory;
    private int seat;
    private CombatManager manager;
    private GameFlow flow;
    private BattleRules Battle => manager.Battle;
    private float deadline;
    private bool failed;
    private Mouse mouse;
    private string hosting;

    private IEnumerator Click(float x, float y)
    {
        var scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var position = new Vector2(Screen.width / 2f + (x - 720) * scale, Screen.height / 2f - (y - 450) * scale);
        var state = new MouseState { position = position };
        InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, true));
        yield return null;
        InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
        yield return null;
        yield return new WaitForEndOfFrame();
    }

    [RuntimeInitializeOnLoadMethod]
    private static void StartChecks()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-roomCheck");
        if (i < 0) return;
        var go = new GameObject("Room checks");
        DontDestroyOnLoad(go);
        var probe = go.AddComponent<RoomPlayChecks>();
        probe.directory = args[i + 1];
        probe.seat = int.Parse(args[i + 2]);
        int mode = Array.IndexOf(args, "-testHosting");
        if (mode >= 0) probe.hosting = args[mode + 1];
        probe.deadline = Time.realtimeSinceStartup + (probe.hosting == null ? 85 : 175);
        Application.runInBackground = true;
        Application.targetFrameRate = 40;
    }

    private void Update()
    {
        if (!failed && Time.realtimeSinceStartup > deadline)
        {
            failed = true;
            Debug.LogError("RoomPlayChecks TIMEOUT " + flow?.ScreenPage + " " + flow?.Room?.Cause);
            Application.Quit(2);
        }
    }

    private void Check(bool ok, string what)
    {
        if (!ok)
        {
            Application.Quit(1);
            throw new InvalidOperationException("RoomPlayChecks FAIL " + what);
        }
        Debug.Log("RoomPlayChecks PASS " + what);
    }

    private IEnumerator Photo(string name)
    {
        yield return new WaitForEndOfFrame();
        var shot = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(directory, name + ".png"), shot.EncodeToPNG());
        Destroy(shot);
    }

    private void Perspective()
    {
        var view = manager.View;
        Check(view.ViewerId == seat && view.PlayerCenter(seat, 3).y > view.PlayerCenter(1 - seat, 3).y &&
            manager.Hand == Battle.Player(seat).Hand && flow.Room.State.Players[1 - seat].Hand == null &&
            manager.Hand.Count == flow.Room.State.Players[seat].HandCount, "own hand and camera turn " + Battle.TurnNumber);
    }

    private void CheckInvitations()
    {
        const string host = "wss://dusk-court.trycloudflare.com";
        const string path = "/ws/0123456789abcdef0123456789abcdef";
        const string code = "ABC234";
        const string sample = host + path + "#" + code;
        Check(TunnelInvite.Create(host + path, code) == sample &&
            TunnelInvite.Create("ws://127.0.0.1:8787/ws", code) == null &&
            TunnelInvite.TryParse("  " + sample.ToLowerInvariant() + "\n", out var url, out var parsed) &&
            url == host + path && parsed == code, "tunnel invitation round trip");
        Check(TunnelInvite.DisplayAddress(host + path) == host + "/…" &&
            TunnelInvite.DisplayAddress("ws://127.0.0.1:8787/ws") == "ws://127.0.0.1:8787/ws", "private URL display");
        var requested = new Uri(host + path);
        Check(TunnelInvite.SocketAddress(requested, host + path, "61789").OriginalString ==
            "ws://127.0.0.1:61789" + path && TunnelInvite.SocketAddress(requested, null, null) == requested &&
            TunnelInvite.SocketAddress(requested, host + path + "1", "61789") == requested &&
            TunnelInvite.SocketAddress(requested, host + path, "0") == requested, "only host connects locally");
        foreach (var bad in new[] { sample.Replace("wss:", "ws:"), sample.Replace(host, host + ".example.org"),
            sample.Replace("wss://", "wss://user@"), sample.Replace(path, "/ws/abcd"),
            sample.Replace("#", "?token=x#"), sample.Replace(code, "ABC000"), sample + "x" })
            Check(!TunnelInvite.TryParse(bad, out _, out _), "invalid invitation rejected");
    }

    private IEnumerator CheckLocalJoinRetry(string hostPort)
    {
        string invitation = flow.Address + "#" + flow.Code;
        Check(TunnelInvite.SocketAddress(new Uri(flow.Address), flow.Address, hostPort).IsLoopback,
            "local guest route");
        Environment.SetEnvironmentVariable("MC_ROOM_URL", flow.Address);
        // Bind without listening so both initial connections fail on a reserved loopback port.
        using var unavailable = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        unavailable.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Environment.SetEnvironmentVariable("MC_HOST_PORT", ((IPEndPoint)unavailable.LocalEndPoint).Port.ToString());
        for (int attempt = 0; attempt < 2; attempt++)
        {
            yield return Click(1140, 551);
            yield return new WaitUntil(() => flow.WaitingToRetry || !flow.Online || flow.Room != null);
            Check(flow.Online && flow.Room == null && flow.WaitingToRetry, "join failure schedules retry " + attempt);
            if (attempt == 0)
            {
                yield return Photo("JoinRetry");
                yield return Click(1030, 698);
                Check(!flow.Online && !flow.WaitingToRetry && flow.ScreenPage == GameFlow.Page.Multi &&
                    flow.Address + "#" + flow.Code == invitation, "cancel retry keeps the invitation");
            }
        }
        // Restore the real route without another click. The next automatic attempt must join.
        Environment.SetEnvironmentVariable("MC_HOST_PORT", hostPort);
    }

    private IEnumerator Start()
    {
        yield return new WaitUntil(() => TransitionManager.Instance && TransitionManager.Instance.UI &&
            !TransitionManager.Instance.IsBusy && TransitionManager.Instance.Combat.Flow != null);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        mouse = InputSystem.AddDevice<Mouse>();
        if (Keyboard.current == null) InputSystem.AddDevice<Keyboard>();
        manager = TransitionManager.Instance.Combat;
        flow = manager.Flow;
        string code = Path.Combine(directory, "invite");
        yield return new WaitForSecondsRealtime(0.4f);
        if (seat == 0) yield return Photo("Home");
        yield return Click(515, 424);
        Check(flow.ScreenPage == GameFlow.Page.Versus, "multiplayer group");
        yield return Click(515, 424);
        Check(flow.ScreenPage == GameFlow.Page.Multi, "multiplayer menu input");
        CheckInvitations();
        bool offlineHost = hosting == "--check-host-local";
        string portFile = Path.Combine(directory, "local-port");
        if (seat == 0 && hosting != null)
        {
            yield return Photo("HostMenu");
            if (offlineHost)
            {
                yield return Click(1020, 425);
                var cancelled = flow.HostForTest;
                Check(cancelled != null, "host starts on click");
                yield return Click(1030, 698);
                yield return new WaitUntil(() => cancelled.Lifetime.IsCompleted);
                Check(!flow.Hosting && flow.ScreenPage == GameFlow.Page.Multi, "cancel during startup");
            }
        }
        if (seat == 1)
        {
            flow.Address = "ws://127.0.0.1:8787/ws";
            yield return new WaitUntil(() => File.Exists(code));
            string invitation = File.ReadAllText(code);
            if (invitation.Contains("#"))
            {
                flow.PasteForTest(invitation);
                Check(flow.Address + "#" + flow.Code == invitation && !flow.Online, "invitation awaits join click");
                if (!offlineHost && hosting != null)
                    Check(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MC_HOST_PORT")), "public guest route");
            }
            else
            {
                yield return Click(902, 551);
                Check(flow.EnteringCode, "code field focus");
                foreach (char c in invitation.ToLowerInvariant())
                {
                    InputSystem.QueueTextEvent(Keyboard.current, c);
                    yield return null;
                }
                Check(flow.Code == invitation, "room code keyboard entry length " + flow.Code.Length);
            }
            yield return Photo("Join");
        }
        if (seat == 1 && offlineHost)
            yield return CheckLocalJoinRetry(File.ReadAllText(portFile));
        else
            yield return seat == 0 ? Click(1020, 425) : Click(1140, 551);
        if (hosting != null && seat == 0) yield return Photo("Creating");
        yield return new WaitUntil(() => flow.Room != null || (!flow.Hosting && !flow.Online));
        Check(flow.Room != null, "room connected " + flow.NoticeForTest);
        Check(flow.Room.Seat == seat, "connected as P" + (seat + 1));
        var host = flow.HostForTest;
        if (hosting != null)
        {
            if (seat == 0)
            {
                Check(host != null && host.Url == flow.Address && !host.Lifetime.IsCompleted, "automatic host ready");
                if (offlineHost) File.WriteAllText(portFile, host.Port);
            }
            else Check(host == null, "guest launches no service");
        }
        if (seat == 0)
        {
            // Transfer the lobby's copy payload privately without touching the system clipboard.
            if (flow.Address.Contains(".trycloudflare.com/"))
                Check(flow.InvitationForTest == flow.Address + "#" + flow.Room.Code, "invite contains only URL and code");
            File.WriteAllText(code + ".tmp", flow.InvitationForTest);
            File.Move(code + ".tmp", code);
        }
        yield return new WaitUntil(() => flow.Room.Online[1 - seat]);
        if (seat == 0) yield return Photo("Lobby");
        yield return Click(1030, 592);
        yield return new WaitUntil(() => flow.OnBoard && Battle.OpeningPlayer == seat);
        int first = Battle.CurrentPlayer, second = 1 - first;
        int firstHome = BoardState.Index(BoardState.BackRow(first), 3);
        int advance = BoardState.Index(BoardState.DeploymentRow(first, ActionType.Melee), 3);
        int secondHome = BoardState.Index(BoardState.BackRow(second), 2);
        Perspective();
        yield return Photo("Opening" + seat);
        yield return Click(720, 421);
        yield return Click(720, 800);
        yield return new WaitUntil(() => Battle.OpeningPlayer < 0 && !flow.Blocked);
        Check(Battle.CurrentPlayer == first && manager.Hand.Count == (seat == first ? 5 : 4),
            "first player and opening draw");
        Check(manager.Turns.Timed && flow.Room.TurnRemainingMs is > 0 and <= 60000, "server turn clock");
        yield return new WaitForSecondsRealtime(1.7f);
        if (seat == first)
        {
            manager.SubmitLocal(BattleAction.Return(first, Battle.Hero(first).Id, firstHome));
            yield return new WaitUntil(() => Battle.Board.At(firstHome) != null);
            manager.NextTurn();
        }
        yield return new WaitUntil(() => Battle.TurnNumber == 2);
        Perspective();
        Check(Battle.Board.At(firstHome)?.OwnerId == first, "hero deployed");
        if (seat == second)
        {
            manager.SubmitLocal(BattleAction.Activate(second, Battle.Hero(second).Id, "pendulum"));
            yield return new WaitUntil(() => Battle.HasPendingScry);
            Check(Battle.ScryFor(second)?.Cards.Count == 3, "private scry");
            yield return Photo("Reading");
            yield return new WaitForSecondsRealtime(0.8f);
            manager.GuessScry(0);
            yield return new WaitUntil(() => Battle.ScryFor(second)?.Correct != null);
            manager.FinishScry(false, Battle.ScryFor(second).Correct == true ? new[] { 1, 2, 0 } : Array.Empty<int>());
            yield return new WaitUntil(() => !Battle.HasPendingScry);
        }
        else
        {
            yield return new WaitUntil(() => Battle.HasPendingScry);
            Check(Battle.ScryFor(second) == null, "hidden opponent scry");
        }
        yield return new WaitUntil(() => manager.ResolvingDivination);
        Check(flow.Blocked && flow.Room.DivinationId > 0 && manager.Divinations.Current.Fact.PlayerId == second,
            "public divination result blocks both seats");
        double held = manager.Turns.Remaining;
        double frame = manager.View.Overlay.PresentationTime;
        if (seat == second)
            manager.NextTurn();
        yield return new WaitForSecondsRealtime(0.5f);
        Check(Battle.TurnNumber == 2 && manager.Turns.Remaining == held && manager.View.PresentationPaused &&
            manager.View.Overlay.PresentationTime == frame, "turn and animations frozen");
        yield return Photo("Divination" + seat);
        yield return new WaitUntil(() => !manager.ResolvingDivination && !flow.Blocked);
        Check(flow.Room.DivinationId == 0 && !manager.View.PresentationPaused, "resume both seats");
        if (seat == second)
            manager.NextTurn();
        yield return new WaitUntil(() => Battle.TurnNumber == 3);
        Perspective();
        if (seat == first)
        {
            manager.SubmitLocal(BattleAction.Move(first, Battle.Hero(first).Id, advance));
            yield return new WaitUntil(() => Battle.Board.At(advance) != null);
            yield return new WaitForSecondsRealtime(0.7f);
            flow.InterruptForTest();
            yield return new WaitUntil(() => !flow.Blocked && flow.Room.Cause == "resume");
            Check(Battle.Board.At(advance)?.OwnerId == first, "resumed after disconnect");
            manager.NextTurn();
        }
        yield return new WaitUntil(() => Battle.TurnNumber == 4);
        if (seat == second)
        {
            manager.SubmitLocal(BattleAction.Return(second, Battle.Hero(second).Id, secondHome));
            yield return new WaitUntil(() => Battle.Board.At(secondHome) != null);
            yield return new WaitForSecondsRealtime(0.25f);
            manager.NextTurn();
        }
        yield return new WaitUntil(() => Battle.TurnNumber == 5);
        Perspective();
        Check(Battle.Board.At(secondHome)?.OwnerId == second && Battle.Board.At(advance)?.OwnerId == first, "shared positions");
        yield return new WaitForSecondsRealtime(1.15f);
        yield return Photo("Player" + (seat + 1));
        if (seat == first)
        {
            var play = manager.Hand.FirstOrDefault(h => h.Card is Mysterious_Cards.Cards.UnitDefinition &&
                manager.PreviewHand(h) == FailureReason.None);
            if (play != null)
            {
                int row = BoardState.DeploymentRow(first, ((Mysterious_Cards.Cards.UnitDefinition)play.Card).ActionType);
                int cell = BoardState.Index(row, 1);
                manager.StartAction(ActionKind.Play, card: play);
                manager.DropHand(play, cell);
                yield return new WaitUntil(() => Battle.Board.At(cell) != null);
                Check(manager.Hand.All(c => c.Id != play.Id), "play hand copy");
            }
            yield return new WaitForSecondsRealtime(1);
            yield return Click(1175, 47);
            yield return Click(720, 522);
        }
        yield return new WaitUntil(() => Battle.IsFinished);
        Check(Battle.WinnerId == second, "winner after concede");
        yield return Photo("Result" + seat);
        flow.Restart();
        yield return new WaitUntil(() => flow.Room.Round == 2);
        Check(Battle.OpeningPlayer == 1 - Battle.CurrentPlayer && Battle.TurnNumber == 1, "rematch");
        if (host != null) Check(flow.HostForTest == host && !host.Lifetime.IsCompleted, "rematch keeps service");
        yield return new WaitForSecondsRealtime(0.4f);
        if (flow.Online) flow.Leave();
        yield return new WaitUntil(() => flow.ScreenPage == GameFlow.Page.Home);
        if (host != null)
        {
            yield return new WaitUntil(() => host.Lifetime.IsCompleted);
            Check(!flow.Hosting && !host.Lifetime.IsFaulted, "room host stopped");
        }
        if (seat == 0)
        {
            yield return Click(219, 424);
            Check(flow.ScreenPage == GameFlow.Page.Single, "solo group");
            yield return Click(811, 424);
            Check(flow.GameMode == GameFlow.Mode.Tutorial, "single player menu");
            yield return new WaitForSecondsRealtime(1.8f);
            yield return Photo("Tutorial");
            Check(manager.Hand.Any(h => h.Card.CardId == "scout") && Battle.OpeningPlayer < 0 &&
                Battle.CurrentPlayer == 1 && !manager.Turns.Timed, "untimed tutorial with player first");
            flow.StartLocal(GameFlow.Mode.Computer);
            manager.ChooseOpening(1, "dream");
            yield return new WaitUntil(() => Battle.OpeningPlayer < 0 && Battle.CurrentPlayer == 1);
            Check(Battle.TurnNumber == 1 && !manager.Turns.Timed, "untimed computer game with player first");
            int humanTurn = Battle.TurnNumber;
            manager.NextTurn();
            yield return new WaitUntil(() => Battle.TurnNumber == humanTurn + 2);
            Check(manager.View.ViewerId == 1 && !manager.Turns.Timed, "computer turn");
        }
        else
        {
            yield return Click(515, 424);
            yield return Click(811, 424);
            Check(flow.OnBoard, "local menu");
            int starts = Battle.CurrentPlayer;
            manager.ChooseOpening(1 - starts, "dream");
            manager.ChooseOpening(starts, "dream");
            manager.NextTurn();
            yield return null;
            // CombatUI updates the local clock in LateUpdate, after the coroutine resumes.
            yield return new WaitForEndOfFrame();
            Check(manager.View.ViewerId == 1 - starts && Battle.TurnNumber == 2 && manager.Turns.Timed,
                "timed pass and play");
        }
        Debug.Log("RoomPlayChecks DONE");
        Application.Quit(0);
    }
}
#endif
