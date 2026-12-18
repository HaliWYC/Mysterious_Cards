using System.Security.Cryptography;
using Mysterious_Cards.Combat;

namespace Cards.Server;

// All state transitions, including reconnect and timeout, are ordered here. No network I/O
// runs under the lock. Each observer gets their own snapshot at the same version.
internal sealed class RoomHub(GameConfig config, TimeProvider clock, ILogger<RoomHub> log) : BackgroundService
{
    private const int RoomLimit = 128;
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private readonly Dictionary<string, Room> rooms = new();
    private readonly Dictionary<Peer, Seat> seats = new();
    private int nextId;

    private sealed class Room(int id, string code)
    {
        public readonly int Id = id; // Unrelated to the invitation code. Safe for logs.
        public readonly string Code = code;
        public readonly Seat[] Players = new Seat[2];
        public readonly TurnClock Timer = new();
        public int Version, Round;
        public BattleRules Battle;
        public ActionResult PublishedResult;
        public DivinationPause Pause;
        public string Phase => Battle == null ? "lobby" : Battle.IsFinished ? "finished" : "game";
    }

    // 一批结果共用一个编号。断线期间等待重连，双方在线却缺少回执时才使用宽限时间。
    private sealed class DivinationPause(int id, int count, double now)
    {
        public readonly int Id = id;
        public readonly bool[] Seen = new bool[2];
        private double deadline = now + count * BattleEvent.DivinationSeconds + 12;
        private double? offlineAt;

        public void Sync(double time, bool offline)
        {
            if (offline)
                offlineAt ??= time;
            else if (offlineAt is { } start)
            {
                deadline += time - start;
                offlineAt = null;
            }
        }

        public bool CanResume(double time) => offlineAt == null && (Seen[0] && Seen[1] || time >= deadline);
    }

    private sealed class Seat(Room room, int index)
    {
        public readonly Room Room = room;
        public readonly int Index = index;
        public readonly string Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        public Peer Connection;
        public DateTimeOffset Expires;
        public bool Ready;
        public GameConfig.DeckChoice Choice;

        public void ResetReady()
        {
            Ready = false;
            Choice = null;
        }
    }

    internal int Count { get { lock (rooms) return rooms.Count; } }
    private double Now => clock.GetElapsedTime(0, clock.GetTimestamp()).TotalSeconds;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            lock (rooms)
                foreach (var room in rooms.Values.ToArray())
                    Expire(room);
        }
    }

    private void Expire(Room room)
    {
        foreach (var seat in room.Players)
            if (seat is { Connection: null } && seat.Expires <= clock.GetUtcNow())
                Remove(seat, "timeout");

        if (room.Pause != null)
        {
            ResumeIfReady(room);
            return;
        }

        // 请求与轮询都先在同一把锁下处理到期，再校验请求版本。
        if (room.Phase == "game" && room.Timer.Expired(Now))
        {
            var previous = room.Players[room.Battle.CurrentPlayer];
            if (room.Battle.ExpireTurn())
                Publish(previous, "turnTimeout");
        }
    }

    private void ResumeIfReady(Room room)
    {
        if (!room.Pause.CanResume(Now)) return;
        room.Pause = null;
        Publish(room.Players[room.Battle.CurrentPlayer], "divinationEnd");
    }

    internal void Disconnected(Peer peer)
    {
        lock (rooms)
        {
            if (!seats.Remove(peer, out var seat)) return;
            Expire(seat.Room);
            seat.Connection = null;
            seat.Expires = clock.GetUtcNow().AddSeconds(90);
            seat.ResetReady();
            Publish(seat, "disconnect");
        }
    }

    internal void Process(Peer peer, RoomRequest request)
    {
        if (request.Op == "ping")
        {
            peer.Send(new RoomReply { Op = "pong" });
            return;
        }

        lock (rooms)
        {
            if (!seats.TryGetValue(peer, out var seat))
            {
                Connect(peer, request);
                return;
            }
            var room = seat.Room;
            Expire(room);
            // 回执只对应本批编号和连接所绑定的座位。重复、迟到的回执不影响下一批。
            if (request.Op == "divinationSeen")
            {
                if (room.Pause is { } pause && request.DivinationId == pause.Id)
                {
                    pause.Seen[seat.Index] = true;
                    ResumeIfReady(room);
                }
                return;
            }
            if (room.Pause != null && request.Op != "leave")
            {
                peer.Reject("占卜结算中，请稍候");
                return;
            }
            var battle = room.Battle;
            switch (request.Op)
            {
                case "leave":
                    Remove(seat, "leave");
                    return;
                case "ready":
                    if (room.Phase == "game") { peer.Reject("对局已经开始"); return; }
                    if (room.Phase == "finished" && room.Players.Contains(null))
                    {
                        peer.Reject("对手已离开，请退出后重新建房");
                        return;
                    }
                    if (seat.Ready) { peer.Reject("已准备，请等待对方"); return; }
                    var deckError = config.SelectDeck(seat.Index, request.Deck, request.Ability, out seat.Choice,
                        request.ClownDeck);
                    if (deckError.code != null) { peer.Reject(deckError.message, deckError.code); return; }
                    seat.Ready = true;
                    if (room.Players.All(p => p is { Connection: not null, Ready: true }))
                    {
                        room.Battle = config.CreateBattle(RandomNumberGenerator.GetInt32(int.MaxValue),
                            room.Players[0].Choice, room.Players[1].Choice);
                        room.Round++;
                        foreach (var player in room.Players) player.ResetReady();
                        Publish(seat, "start");
                        return;
                    }
                    break;
                case "opening" or "action" or "end" or "guess" or "finish" or "concede":
                    if (room.Phase != "game") { peer.Reject("没有进行中的对局"); return; }
                    if (request.Version != room.Version) { peer.Reject("局面已更新，请重新操作"); return; }
                    if (request.Op == "concede")
                    {
                        battle.Concede(seat.Index);
                        break;
                    }
                    if (room.Players.Any(p => p?.Connection == null)) { peer.Reject("等待对手重连"); return; }
                    var error = Apply(battle, seat.Index, request);
                    if (error != null) { peer.Reject(error); return; }
                    break;
                default:
                    peer.Reject("当前房间不支持此操作");
                    return;
            }
            Publish(seat, request.Op, request.Op == "action" ? request.Action : null);
        }
    }

    private void Connect(Peer peer, RoomRequest request)
    {
        Room room;
        Seat seat;
        if (request.Op == "create")
        {
            if (rooms.Count >= RoomLimit) { peer.Reject("房间已满，请稍后重试"); return; }
            string code;
            do
            {
                code = RandomNumberGenerator.GetString(Alphabet, 6);
            } while (rooms.ContainsKey(code));
            room = new Room(++nextId, code);
            rooms.Add(code, room);
            seat = new Seat(room, 0);
        }
        else if (request.Op is "join" or "resume")
        {
            string code = request.Code?.Trim().ToUpperInvariant();
            if (code?.Length != 6 || !rooms.TryGetValue(code, out room)) { peer.Reject("房间码无效或已过期"); return; }
            Expire(room);
            if (!rooms.ContainsKey(code)) { peer.Reject("房间已过期"); return; }
            if (request.Op == "resume")
            {
                // Valid token may replace a half-open socket after a network change.
                seat = room.Players.FirstOrDefault(p => p != null && p.Token == request.Token);
                if (seat == null) { peer.Reject("重连凭证无效或已过期"); return; }
                if (seat.Connection != null)
                {
                    seats.Remove(seat.Connection);
                    seat.Connection.Send(new RoomReply { Op = "left", Error = "已从其他连接恢复" });
                }
            }
            else
            {
                int slot = Array.IndexOf(room.Players, null);
                if (slot < 0 || room.Phase != "lobby") { peer.Reject("房间已满或对局已开始"); return; }
                seat = new Seat(room, slot);
            }
        }
        else
        {
            peer.Reject("请先创建或加入房间");
            return;
        }
        room.Players[seat.Index] = seat;
        seat.Connection = peer;
        seats.Add(peer, seat);
        Publish(seat, request.Op);
    }

    private void Remove(Seat seat, string cause)
    {
        var room = seat.Room;
        room.Pause = null;
        if (room.Phase == "game") room.Battle.Concede(seat.Index);
        if (seat.Connection != null)
        {
            seats.Remove(seat.Connection);
            seat.Connection.Send(new RoomReply { Op = "left" });
        }
        room.Players[seat.Index] = null;
        var other = room.Players[1 - seat.Index];
        if (other == null) rooms.Remove(room.Code);
        else other.ResetReady();
        Publish(seat, cause);
    }

    private static string Apply(BattleRules battle, int owner, RoomRequest request)
    {
        if (request.Op == "opening")
            return battle.ChooseOpening(owner, request.Entry) ? null : "无法选择该开局能力";
        if (battle.OpeningPlayer >= 0) return "请等待双方完成开局选择";
        if (owner != battle.CurrentPlayer) return "还没轮到你行动";
        switch (request.Op)
        {
            case "end":
                return battle.BeginTurn(1 - owner, battle.TurnNumber + 1) ? null : "请先完成当前操作";
            case "guess":
                return battle.GuessScry(owner, request.Index) ? null : "无法选择该牌";
            case "finish":
                return battle.FinishScry(owner, request.Seal, request.Order ?? []) ? null : "无法完成该次占卜";
            case "action":
                var a = request.Action;
                if (a == null || a.PlayerId != owner || !Enum.IsDefined(a.Kind)) return "无效行动或玩家身份";
                // Unity's JsonUtility can serialize null references as "" and [].
                if (a.CardId == "") a.CardId = null;
                if (a.EntryId == "") a.EntryId = null;
                if (a.TargetCells?.Length == 0) a.TargetCells = null;
                if ((a.Path?.Length > 0 && a.Kind is not (ActionKind.Move or ActionKind.Melee)) ||
                    (a.Targets?.Length > 0 && a.Kind is not (ActionKind.Play or ActionKind.Activate or ActionKind.Melee or ActionKind.GoldTarget)) ||
                    (a.UseRevelation && a.Kind is not (ActionKind.Activate or ActionKind.Play)) ||
                    (a.Parity != -1 && a.Kind != ActionKind.Play) ||
                    (a.Cell != -1 && a.Kind is not (ActionKind.Play or ActionKind.Return)) ||
                    ((a.CardId != null || a.HandId != 0) && a.Kind != ActionKind.Play) ||
                    (a.EntryId != null && a.Kind is not (ActionKind.Activate or ActionKind.Advance)) ||
                    ((int)a.Prediction != -1 && a.Kind != ActionKind.Activate))
                    return "行动参数与类型不符";
                var result = battle.Execute(a);
                if (!result.Success) return $"行动无效（{result.Reason}）";
                return null;
            default: return "未知操作";
        }
    }

    private void Publish(Seat actor, string cause, BattleAction action = null)
    {
        var room = actor.Room;
        double now = Now;
        bool offline = room.Players.Any(p => p?.Connection == null);
        // 占卜收尾可能沿用同一条指令编号。只有产生新的结算结果才进入暂停，
        // 重连、离线、恢复计时等状态广播仍携带旧结果，不能再次触发。
        if (room.Battle?.LastResult is { } result && result != room.PublishedResult)
        {
            room.PublishedResult = result;
            int count = result.Events.Count(fact => fact.IsDivinationResult);
            if (count > 0)
                room.Pause = new DivinationPause(room.Version + 1, count, now);
        }
        room.Pause?.Sync(now, offline);
        int remaining = 0;
        if (room.Phase == "game")
        {
            room.Timer.Sync(room.Battle, now, paused: offline || room.Pause != null);
            if (room.Battle.OpeningPlayer < 0)
                remaining = (int)Math.Ceiling(1000 * room.Timer.Remaining(now));
        }
        room.Version++;
        bool hideTargets = room.Battle?.PrivateForecast(action) == true;
        log.LogInformation("Room #{Id} round={Round} v={Version} P{Seat} {Cause} phase={Phase}",
            room.Id, room.Round, room.Version, actor.Index + 1, cause, room.Phase);
        foreach (var seat in room.Players)
        {
            if (seat?.Connection == null) continue;
            seat.Connection.Send(new RoomReply
            {
                Op = "state", Cause = cause, Code = room.Code, Token = seat.Token, Seat = seat.Index,
                Phase = room.Phase, Round = room.Round, Version = room.Version,
                DivinationId = room.Pause?.Id ?? 0,
                TurnRemainingMs = remaining,
                Online = room.Players.Select(p => p?.Connection != null).ToArray(),
                Ready = room.Players.Select(p => p?.Ready == true).ToArray(),
                State = room.Battle == null ? null : BattleSnapshot.Capture(room.Battle, seat.Index),
                // Hand IDs link a copy to its draw history and the dream prediction is private.
                Action = action == null ? null : new BattleAction
                {
                    Kind = action.Kind, PlayerId = action.PlayerId, SourceId = action.SourceId, EntryId = action.EntryId,
                    Targets = hideTargets ? null : action.Targets, TargetCells = hideTargets ? null : action.TargetCells, Path = action.Path,
                    CardId = action.CardId, Cell = action.Cell, HandId = actor == seat ? action.HandId : 0,
                    UseRevelation = action.UseRevelation
                }
            });
        }
    }
}
