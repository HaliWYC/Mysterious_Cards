using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using DesktopHost = Cards.Server.DesktopHost;

var clock = new TestClock();
await using var server = Cards.Server.Program.Build(
    ["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"], clock);
await server.StartAsync();
try
{
    string url = server.Urls.Single();
    var endpoint = new Uri(url.Replace("http://", "ws://") + "/ws");
    using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
    Check((await http.GetStringAsync(url + "/health")).Contains("\"status\":\"ok\""), "health");
    using var first = await Client.Connect(endpoint);
    using var second = await Client.Connect(endpoint);
    using var extra = await Client.Connect(endpoint);
    var a = first;
    var b = second;
    await a.Expect("error", "{");
    await a.Expect("error", new RoomRequest { Op = "join", Code = "??????" });
    await a.Expect("error", new RoomRequest { Op = "end" });
    var p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    Check(p1.Code.Length == 6 && p1.Seat == 0 && p1.Phase == "lobby" && p1.Version == 1, "create");
    var p2 = await b.Expect("state", new RoomRequest { Op = "join", Code = p1.Code.ToLowerInvariant() });
    p1 = await a.Expect("state");
    Check(p1.Version == 2 && p1.Online.All(x => x) && p2.Seat == 1 && p2.Token != p1.Token, "join");
    await extra.Expect("error", new RoomRequest { Op = "join", Code = p1.Code });
    await a.Expect("pong", new RoomRequest { Op = "ping" });
    var cardTable = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "game.json"));
    CheckFirstSeat(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    CheckTaunt(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    CheckScoutCharges(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    CheckStealth(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    CheckFireball(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    CheckFulfillment(JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json));
    var config = JsonSerializer.Deserialize<GameConfig>(cardTable, Client.Json);
    var mirrors = new BattleRules[2];

    async Task Both(Client actor, string op, string entry = null, BattleAction action = null,
        int index = 0, int[] order = null, string cause = null)
    {
        await actor.Send(new RoomRequest { Op = op, Code = op == "join" ? p1.Code : null, Entry = entry, Action = action, Version = p1.Version, Index = index, Order = order });
        await ReceiveBoth(actor, cause ?? op);
    }

    async Task ReceiveBoth(Client actor, string cause)
    {
        int old = p1.Version;
        // Read the sender first so a rejected command reports its error without a timeout.
        var own = await actor.Expect("state");
        var other = await (actor == a ? b : a).Expect("state");
        (p1, p2) = actor == a ? (own, other) : (other, own);
        Check(p1.Version == old + 1 && p1.Version == p2.Version && p1.Round == p2.Round &&
              p1.Cause == cause && p2.Cause == p1.Cause && p1.TurnRemainingMs == p2.TurnRemainingMs &&
              p1.DivinationId == p2.DivinationId,
              "ordered state and shared clock for " + cause);
        if (p1.Phase == "lobby") return;
        Check(p1.State.CurrentPlayer == p2.State.CurrentPlayer && p1.State.TurnNumber == p2.State.TurnNumber,
              "same active seat and turn");
        foreach (var reply in new[] { p1, p2 })
        {
            int i = reply.Seat;
            var state = reply.State;
            Check(state.Viewer == i && state.Players[1-i].Hand == null &&
                state.Players[i].Hand.Length == state.Players[i].HandCount, "hand isolation");
            if (reply.Cause == "start")
                mirrors[i] = config.CreateBattle(0);
            state.Apply(mirrors[i], i);
            Check(mirrors[i].CurrentPlayer == state.CurrentPlayer, "mirror");
        }
    }

    RoomRequest Seen(int id) => new() { Op = "divinationSeen", DivinationId = id };

    async Task WatchResults(int count = 1)
    {
        int id = p1.DivinationId, held = p1.TurnRemainingMs;
        Check(id > 0 && id == p2.DivinationId, "both seats pause for the same result");
        clock.Advance(3 * count);
        await a.Send(Seen(id));
        await b.Send(Seen(id));
        await ReceiveBoth(a, "divinationEnd");
        Check(p1.DivinationId == 0 && p1.TurnRemainingMs == held, "resume with unspent turn budget");
    }

    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    Client Player(int seat) => seat == 0 ? a : b;
    int starter = p1.State.CurrentPlayer;
    Check(p1.Round == 1 && starter is 0 or 1 && p1.State.OpeningPlayer == 1 - starter &&
          p1.TurnRemainingMs == 0, "opening");
    await Player(starter).Expect("error", new RoomRequest { Op = "opening", Entry = "dream", Version = p1.Version });
    clock.Advance(40);
    await Both(Player(1 - starter), "opening", starter == 1 ? "pendulum" : "dream");
    Check((starter == 1 ? p2 : p1).State.Instances[1 - starter].Unit.StartingAbility == null &&
          p1.TurnRemainingMs == 0, "hidden opening and clock not yet running");
    clock.Advance(40);
    await Both(Player(starter), "opening", starter == 0 ? "pendulum" : "dream");
    Check(p2.State.OpeningPlayer == -1 && p1.TurnRemainingMs == 60000 && p1.State.CurrentPlayer == starter,
          "clock starts with the final opening choice");
    // The following scenario starts when the dream player (seat 1) is active.
    if (starter == 0) await Both(a, "end");
    Console.WriteLine("PASS create, join, capacity, ping, ready, opening, private snapshots and mirrors");

    await a.Expect("error", new RoomRequest { Op = "end", Version = p1.Version });
    await b.Expect("error", new RoomRequest { Op = "end", Version = p1.Version - 1 });
    await b.Expect("error", new RoomRequest { Op = "action", Action = BattleAction.Return(0, 1, 3), Version = p1.Version });
    await b.Expect("error", new RoomRequest { Op = "action", Action = BattleAction.Return(1, 1, 3), Version = p1.Version });
    await b.Expect("error", new RoomRequest { Op = "action", Action = BattleAction.Play(1, "guard", 35, -1), Version = p1.Version });
    var dream = BattleAction.Dream(1, 2, "dream", CardType.Unit);
    dream.CardId = ""; dream.TargetCells = []; // Unity can use empty defaults.
    clock.Advance(6);
    await Both(b, "action", action: dream);
    Check(p1.TurnRemainingMs == 54000, "action does not reset clock");
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.DreamStarted)
        is { PlayerId: 1, UsedRevelation: false }), "public dream notice without revelation");
    Check((int)p1.Action.Prediction == -1 && p1.State.Instances[1].Unit.PredictionActive &&
          p1.State.Instances[1].Unit.Prediction == null &&
          p2.State.Instances[1].Unit.Prediction == CardType.Unit, "hidden prediction");
    await Both(b, "end");
    Check(p1.TurnRemainingMs == 60000, "manual handoff restarts clock");
    await Both(a, "action", action: BattleAction.Activate(0, 1, "pendulum"));
    Check(p1.State.Scry.Cards.Length == 3 && p2.State.Scry == null, "hidden scry cards");
    await a.Expect("error", new RoomRequest { Op = "end", Version = p1.Version });
    await b.Expect("error", new RoomRequest { Op = "guess", Version = p1.Version });
    await Both(a, "guess", index: 1);
    Check(p2.State.Scry == null, "hidden guess");
    bool pendulumHit = p1.State.Scry.Correct == true;
    clock.Advance(7);
    await Both(a, "finish", order: pendulumHit ? [2, 1, 0] : []);
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind ==
        (pendulumHit ? BattleEventType.ScryCorrect : BattleEventType.ScryFailed))
        is { PlayerId: 0, EntryId: "pendulum", UsedRevelation: false }), "public pendulum result");
    Console.WriteLine("PASS stale/illegal commands, forged player and hand IDs, dream, scry and hidden choices");

    int pause = p1.DivinationId;
    Check(pause > 0 && p1.TurnRemainingMs == 53000, "pause during a turn");
    clock.Advance(3);
    await a.Send(Seen(pause));
    await a.Send(Seen(pause));
    await a.Expect("error", new RoomRequest { Op = "end", Version = p1.Version });
    await b.Send(Seen(pause - 1));
    await b.Expect("pong", new RoomRequest { Op = "ping" });
    await b.Disconnect();
    p1 = await a.Expect("state");
    Check(p1.Cause == "disconnect" && p1.DivinationId == pause && p1.TurnRemainingMs == 53000,
        "one seat cannot release the other seat's pause");
    clock.Advance(45);
    using var rejoined = await Client.Connect(endpoint);
    b = rejoined;
    p2 = await b.Expect("state", new RoomRequest { Op = "resume", Code = p2.Code, Token = p2.Token });
    p1 = await a.Expect("state");
    Check(p1.Cause == "resume" && p1.DivinationId == pause && p2.DivinationId == pause && p2.State.Scry == null &&
          p2.State.LastResult.Events.Any(e => e.Event.Kind is BattleEventType.ScryCorrect or BattleEventType.ScryFailed),
          "rejoin preserves the same public result without exposing private cards");
    clock.Advance(3);
    await a.Expect("error", new RoomRequest { Op = "end", Version = p1.Version });
    await b.Send(Seen(pause));
    await ReceiveBoth(b, "divinationEnd");
    Check(p1.TurnRemainingMs == 53000 && p1.DivinationId == 0, "rejoin preserves receipts and frozen budget");
    await a.Send(Seen(pause));
    Console.WriteLine("PASS shared divination pause, duplicate and stale receipts, reconnect and clock continuity");

    clock.Advance(11);
    await a.Disconnect();
    p2 = await b.Expect("state");
    Check(!p2.Online[0] && p2.Cause == "disconnect" && p2.DivinationId == 0 && p2.TurnRemainingMs == 42000, "disconnect");
    clock.Advance(45);
    await b.Expect("error", new RoomRequest { Op = "end", Version = p2.Version });
    await extra.Expect("error", new RoomRequest { Op = "resume", Code = p1.Code, Token = "bad" });
    a = extra;
    p1 = await a.Expect("state", new RoomRequest { Op = "resume", Code = p1.Code, Token = p1.Token });
    p2 = await b.Expect("state");
    Check(p1.Version == p2.Version && p1.Seat == 0 && p1.State.CurrentPlayer == 0 && p2.Online[0]
          && p1.TurnRemainingMs == 42000 && p2.TurnRemainingMs == 42000 && p1.DivinationId == 0, "resume with remaining time");
    await Both(a, "end");
    await Both(b, "action", action: BattleAction.Return(1, 2, 45));
    Check(p1.State.Instances[1].Unit.Cell == 45 && p2.State.Instances[1].Unit.Cell == 45, "hero entry");
    await Both(b, "end");
    await Both(a, "action", action: BattleAction.Return(0, 1, 3));
    await Both(a, "end");
    await Both(b, "action", action: BattleAction.Move(1, 2, 38));
    Check(p1.State.Instances[1].Unit.Cell == 38 && p2.State.Instances[1].Unit.Cell == 38, "hero move");
    var play = FindPlay(mirrors[1]);
    await Both(b, "action", action: play);
    Check(p1.Action.HandId == 0 && p1.Action.CardId == play.CardId && p2.Action.HandId == play.HandId &&
          p2.State.Players[1].Hand.All(c => c.Id != play.HandId), "play and private copy id");
    await Both(b, "end");
    await Both(a, "action", action: BattleAction.Move(0, 1, 10, 17));
    await Both(a, "end");
    var health = p1.State.Instances[0].Unit.Health;
    await Both(b, "action", action: BattleAction.Approach(1, 2, 1, 31, 24));
    Check(p1.State.Instances[0].Unit.Health < health &&
          p1.State.Instances[0].Unit.Health == p2.State.Instances[0].Unit.Health, "melee and damage");
    int concedeVersion = p1.Version;
    await a.Expect("error", new RoomRequest { Op = "concede", Version = concedeVersion - 1 });
    await Both(a, "concede");
    Check(p2.Phase == "finished" && p2.State.WinnerId == 1 && p2.TurnRemainingMs == 0, "concede");
    await Both(b, "ready");
    await Both(a, "ready", cause: "start");
    Check(p1.Round == 2 && !p2.State.IsFinished && p2.State.TurnNumber == 1, "new round");
    await a.Expect("error", new RoomRequest { Op = "concede", Version = concedeVersion });
    await Both(Player(p1.State.OpeningPlayer), "opening", "pendulum");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    p1 = await a.Expect("state");
    Check(p1.State.WinnerId == 0 && p1.Phase == "finished" && p1.Cause == "leave", "leave during opening");
    await a.Expect("left", new RoomRequest { Op = "leave" });
    Console.WriteLine("PASS resume, hero entry, movement, play, melee, concession, stale concession rejection, rematch and leave");

    p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    await Both(b, "join");
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    await b.Disconnect();
    await a.Expect("state");
    clock.Advance(91);
    p1 = await a.Expect("state");
    Check(p1.Cause == "timeout" && p1.State.WinnerId == 0, "timeout");
    await a.Expect("left", new RoomRequest { Op = "leave" });
    Check((await http.GetStringAsync(url + "/health")).Contains("\"rooms\":0"), "room cleanup");
    Console.WriteLine("PASS timeout and room cleanup");

    using var timedA = await Client.Connect(endpoint);
    using var timedB = await Client.Connect(endpoint);
    a = timedA;
    b = timedB;
    p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    await Both(b, "join");
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    await Both(Player(p1.State.OpeningPlayer), "opening", "pendulum");
    await Both(Player(p1.State.OpeningPlayer), "opening", "pendulum");
    starter = p1.State.CurrentPlayer;
    await Both(Player(starter), "action", action: BattleAction.Activate(starter, starter + 1, "pendulum"));
    Check(p1.State.HasPendingScry, "timeout fixture needs a pending choice");
    for (int turn = 1; turn <= 15; turn++)
    {
        int duration = turn <= 6 ? 60 : turn <= 14 ? 70 : 80;
        int owner = p1.State.CurrentPlayer;
        Check(p1.State.TurnNumber == turn && p1.TurnRemainingMs == duration * 1000, "budget for turn " + turn);
        clock.Advance(duration);
        // Even if the newly expired client command beats the periodic sweep, the timeout wins.
        if (turn == 1)
            await Player(owner).Send(new RoomRequest { Op = "guess", Index = 0, Version = p1.Version });
        await ReceiveBoth(Player(owner), "turnTimeout");
        Check(p1.State.CurrentPlayer == 1 - owner && p1.State.TurnNumber == turn + 1 &&
              !p1.State.HasPendingScry && p1.State.Scry == null && p2.State.Scry == null, "forced handoff");
        if (turn == 1)
        {
            Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryFailed)
                .PlayerId == owner), "timeout publishes the previous player's miss");
            await Player(owner).Expect("error");
            Check(p1.DivinationId > 0, "timed-out reading pauses before the next player's actions");
            clock.Advance(16); // both online, no receipts
            await ReceiveBoth(a, "divinationEnd");
            Check(p1.TurnRemainingMs == 60000 && p1.DivinationId == 0, "missing receipts cannot stall a room");
        }
    }
    await a.Expect("left", new RoomRequest { Op = "leave" });
    await b.Expect("state");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    Console.WriteLine("PASS authoritative turn timeouts, late guess, pending choice and 60/70/80 second budgets");

    // No rooms remain. Reorder the exported cards only in this test server's memory to exercise
    // the private choices over real WebSockets without a debug endpoint or a lucky opening hand.
    var fixture = (GameConfig)server.Services.GetService(typeof(GameConfig));
    Check(fixture.Cards.Select(c => c.Build()).Where(c => c.IsDivination).Select(c => c.CardId).ToHashSet()
          .SetEquals(["insight", "goldDivination", "dangerOmen", "clubReceptionist"]),
          "Chinese divination name tag survives export for spells and units");
    var openingPool = fixture.Cards.Where(c => c.Sequence == 9 && !c.IsToken).ToArray();
    Check(openingPool.Length == 18 &&
          fixture.Decks.All(d => d.Length == 36 && openingPool.All(c => d.Count(id => id == c.CardId) == 2)),
          "each default test deck has two copies of all 18 exported sequence 9 cards");
    var promoted = fixture.Cards.Where(c => c.Sequence == 8 && !c.IsToken).ToArray();
    Check(promoted.Length == 10 && fixture.ClownDeck.Length == 12 &&
          promoted.All(c => fixture.ClownDeck.Contains(c.CardId)) &&
          fixture.ClownDeck.Count(id => id == "endlessEncore") == 1 &&
          fixture.Cards.Select(c => c.Build()).Where(c => c.IsToken).All(c => c.IsKnife && c.Evanescent) &&
          fixture.Cards.Count(c => c.IsToken) == 2, "separate promotion cards and ephemeral knife tokens");
    fixture.RandomFirstPlayer = fixture.Shuffle = false;
    fixture.FirstPlayer = 0;
    await CheckDeckChoices(endpoint, fixture);
    fixture.Gold = fixture.GoldCap;
    string[] opening = ["citrinePendant", "citrinePendant", "dowsing", "goldDivination", "goldDivination"];
    var rest = fixture.Decks[0].ToList();
    foreach (string card in opening) Check(rest.Remove(card), "missing " + card);
    fixture.Decks[0] = [.. opening, .. rest];
    using var reader = await Client.Connect(endpoint);
    using var rival = await Client.Connect(endpoint);
    a = reader;
    b = rival;
    p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    await Both(b, "join");
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    await Both(b, "opening", "pendulum");
    await Both(a, "opening", "readHand");
    BattleAction Cast(string id, bool reveal = false)
    {
        var copy = p1.State.Players[0].Hand.First(c => c.CardId == id);
        var action = BattleAction.Play(0, id, handId: copy.Id);
        action.UseRevelation = reveal;
        return action;
    }
    await a.Expect("error", new RoomRequest { Op = "action", Action = Cast("dowsing", true), Version = p1.Version });
    await Both(a, "action", action: Cast("citrinePendant"));
    Check(mirrors.All(m => m.Player(0).Revelation == 1 && m.Player(1).Revelation == 0), "revelation balances");
    var read = BattleAction.Activate(0, 1, "readHand");
    read.UseRevelation = true;
    await Both(a, "action", action: read);
    var options = p1.State.Scry.Cards;
    Check(options.Length == 3 && p1.State.Scry.Revealed && p2.State.Scry == null &&
          mirrors.All(m => m.Player(0).Revelation == 0), "only caster sees the reading");
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryStarted)
        is { PlayerId: 0, EntryId: "readHand", UsedRevelation: true }), "both seats see revelation on activation");
    int right = Array.FindIndex(options, id => p2.State.Players[1].Hand.Any(c => c.CardId == id));
    Check(right >= 0, "reading includes a card from the other hand");
    int wrong = (right + 1) % 3;
    await Both(a, "guess", index: wrong);
    Check(mirrors[0].ScryFor(0).RejectedIndex == wrong && p1.State.Scry.Correct == null &&
          p1.State.Scry.Cards.SequenceEqual(options) && p2.State.Scry == null, "private second chance");
    Check(p1.DivinationId == 0 && mirrors.All(m => !m.LastResult.Events.Any(e => e.Kind is BattleEventType.ScryFailed or BattleEventType.ScryCorrect)),
        "no result notice while retry is possible");
    await a.Expect("error", new RoomRequest { Op = "guess", Index = wrong, Version = p1.Version });
    await Both(a, "guess", index: right);
    Check(p1.State.Scry.Correct == true && p2.State.Scry == null, "second guess accepted");
    await Both(a, "finish");
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryCorrect)
        is { PlayerId: 0, EntryId: "readHand", UsedRevelation: true }), "both seats see the final result");
    await WatchResults();

    await Both(a, "action", action: Cast("citrinePendant"));
    await Both(a, "action", action: Cast("dowsing", true));
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.Played).UsedRevelation),
        "public revelation for private discovery");
    Check(mirrors[0].ScryFor(0).IsDiscovery && p1.State.Scry.Cards.Length == 3 &&
          p2.State.Scry == null && p2.State.HasPendingScry, "private discovery candidates");
    string selected = p1.State.Scry.Cards[2];
    int priorCount = p1.State.Players[0].DeckCount;
    await b.Expect("error", new RoomRequest { Op = "guess", Index = 2, Version = p2.Version });
    await Both(a, "guess", index: 2);
    Check(p1.State.Players[0].Hand.Last().CardId == selected && p1.State.Players[0].DeckCount == priorCount - 1 &&
          !p1.State.HasPendingScry && !p2.State.HasPendingScry && p2.State.Players[0].Hand == null,
          "chosen card drawn without disclosing it");

    var prophecy = Cast("goldDivination");
    await a.Expect("error", new RoomRequest { Op = "action", Action = prophecy, Version = p1.Version });
    prophecy.Parity = fixture.GoldCap % 2;
    await Both(a, "action", action: prophecy);
    Check(p2.Action.Parity == -1 && !mirrors[0].HasPendingGoldTarget, "opponent cannot see the parity");
    Check(mirrors.All(m => m.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldStarted)
        is { PlayerId: 0, UsedRevelation: false }), "public gold forecast notice");
    var otherParity = Cast("goldDivination");
    otherParity.Parity = 1 - prophecy.Parity;
    await Both(a, "action", action: otherParity);
    await Both(a, "end");
    Check(p1.DivinationId == 0 && mirrors.All(m => m.PendingGoldForecasts(0) == (2, 0)), "forecast remains public on handoff");
    await Both(b, "end");
    Check(mirrors.All(m => m.PendingGoldForecasts(0) == (0, 0) &&
        m.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldFailed).PlayerId == 0 &&
        m.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldCorrect)
        is { PlayerId: 0, UsedRevelation: false }), "forecast notice replaced by its result");
    int amount = mirrors[0].Hero(0).Attack;
    int before = mirrors[0].Hero(1).CurrentHealth;
    Check(amount > 0 && mirrors.All(m => m.PendingGoldTargets == 1 && m.PendingGoldDamage == amount &&
          m.Hero(0).CurrentArmor == amount), "synchronized gold reward and target prompt");
    await a.Expect("error", new RoomRequest { Op = "action", Action = BattleAction.GoldTarget(0, 2), Version = p1.Version });
    await WatchResults(2);
    await a.Expect("error", new RoomRequest { Op = "end", Version = p1.Version });
    await a.Expect("error", new RoomRequest { Op = "action", Action = BattleAction.GoldTarget(0, 1), Version = p1.Version });
    await Both(a, "action", action: BattleAction.GoldTarget(0, 2));
    Check(mirrors.All(m => !m.HasPendingGoldTarget && m.Hero(1).CurrentHealth == before - amount),
          "both clients see the selected hero take damage");
    Console.WriteLine("PASS exported Seer expansion, private retry, discovery, simultaneous forecasts and authoritative gold damage over WebSocket");

    // A reserve entrance and a battlefield cell exercise both private target IDs and actual cell indices.
    await Both(a, "concede");
    await a.Expect("left", new RoomRequest { Op = "leave" });
    await b.Expect("state");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    using var prophet = await Client.Connect(endpoint);
    using var challenger = await Client.Connect(endpoint);
    a = prophet;
    b = challenger;
    p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    await Both(b, "join");
    var originalUnits = fixture.Units;
    var originalDeck = fixture.Decks[0];
    fixture.Units = [new() { Id = "adept", Seat = 0, Cell = 15 }, new() { Id = "adept", Seat = 0, Cell = 17 },
                     new() { Id = "scout", Seat = 1, Cell = 31 }];
    fixture.Decks[0] = originalDeck.OrderByDescending(id => id == "dangerOmen").ToArray();
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    fixture.Units = originalUnits;
    fixture.Decks[0] = originalDeck;
    await Both(b, "opening", "pendulum");
    await Both(a, "opening", "readHand");
    await Both(a, "action", action: Cast("citrinePendant"));
    var omen = Cast("dangerOmen", true);
    var defender = mirrors[0].Board.At(17);
    omen.Targets = [mirrors[0].Hero(0).Id, mirrors[0].Hero(0).Id];
    omen.TargetCells = [BoardState.Reserve(0, 3), BoardState.Reserve(0, 4)];
    await a.Expect("error", new RoomRequest { Op = "action", Action = omen, Version = p1.Version });
    omen.Targets = [mirrors[0].Hero(0).Id, defender.Id];
    omen.TargetCells = [BoardState.Reserve(0, 3), 17];
    Check(mirrors[0].Preview(omen).Success, "a revealed danger omen accepts a second ally");
    await Both(a, "action", action: omen);
    Check(p2.Action is { CardId: "dangerOmen", HandId: 0, Cell: -1, UseRevelation: true } &&
          p2.Action.Targets is not { Length: > 0 } && p2.Action.TargetCells is not { Length: > 0 } &&
          mirrors[1].LastResult.Events.All(e => e.TargetId == 0 && e.Cell == -1),
          "neither prediction is exposed by the action or public events");
    Check(p1.DivinationId == 0 && mirrors.All(m => m.Player(0).Revelation == 0 &&
          m.PendingHarmForecasts(0) == (1, 1) && m.LastResult.Events.Single(e => e.Kind == BattleEventType.HarmStarted)
          is { PlayerId: 0, UsedRevelation: true }), "one public omen, private targets and no pause before impact");
    await Both(a, "end");
    var attacker = mirrors[1].Board.At(31);
    var clash = BattleAction.Approach(1, attacker.Id, defender.Id, 24);
    clash.TargetCells = [17];
    int digestion = mirrors[0].Hero(0).Digestion;
    clock.Advance(4);
    await Both(b, "action", action: clash);
    int impact = p1.DivinationId, execution = p1.State.ExecutionId;
    Check(impact > 0 && p1.TurnRemainingMs == 56000 &&
          p1.Action is { Kind: ActionKind.Melee, Path: [24], TargetCells: [17] } &&
          p1.Action.Targets.Single() == defender.Id, "both seats can animate the approach and pause on contact");
    Check(mirrors.All(m => m.PendingHarmForecasts(0) == (0, 0) &&
          m.LastResult.Events.Single(e => e.Kind == BattleEventType.HarmCorrect)
          is { PlayerId: 0, UsedRevelation: true, Amount: 1, Armor: 4 } &&
          !m.LastResult.Events.Any(e => e.Kind == BattleEventType.HarmFailed) &&
          m.Board.At(17).CurrentHealth == defender.CurrentHealth && m.Board.At(17).CurrentArmor == defender.CurrentArmor + 4 &&
          m.Board.At(15).CurrentArmor == defender.CurrentArmor && m.Hero(0).Digestion == digestion + 1 &&
          m.Board.At(24).CurrentHealth == attacker.CurrentHealth - defender.Attack),
          "the revealed ally avoids the hit, gains armor, counters once and earns one digestion");
    clock.Advance(3);
    await b.Send(Seen(impact));
    await b.Expect("error", new RoomRequest { Op = "end", Version = p2.Version });
    clock.Advance(2);
    await a.Send(Seen(impact));
    await ReceiveBoth(a, "divinationEnd");
    Check(p1.DivinationId == 0 && p1.TurnRemainingMs == 56000 && mirrors.All(m =>
          m.ExecutionId == execution && m.Board.At(17).CurrentArmor == defender.CurrentArmor + 4 &&
          m.Board.At(24).CurrentHealth == attacker.CurrentHealth - defender.Attack),
          "second receipt resumes the same attack without replaying damage or charging for the pause");
    Console.WriteLine("PASS private danger omen, revelation target, melee interruption and both receipts over WebSocket");

    await Both(a, "concede");
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    await Both(b, "opening", "pendulum");
    await Both(a, "opening", "dream");
    await Both(a, "action", action: BattleAction.Dream(0, 1, "dream", CardType.Unit));
    await Both(a, "end");
    var guard = p2.State.Players[1].Hand.First(c => c.CardId == "guard");
    await Both(b, "action", action: BattleAction.Play(1, guard.CardId, 35, guard.Id));
    Check(p1.DivinationId > 0 && mirrors.All(m => m.Board.At(35) == null &&
          m.LastResult.Events.Any(e => e.Kind == BattleEventType.DreamCorrect) &&
          m.LastResult.Events.Any(e => e.Kind == BattleEventType.Countered)), "dream interrupts the countered play");
    await b.Expect("error", new RoomRequest { Op = "end", Version = p2.Version });
    await a.Expect("left", new RoomRequest { Op = "leave" });
    p2 = await b.Expect("state");
    Check(p2.DivinationId == 0 && p2.Phase == "finished", "leaving releases the pause");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    Console.WriteLine("PASS dream counter pauses the room and allows departure");

    // Force lethal fatigue on the same turn that a forecast resolves. Ready cannot skip the result.
    fixture.Heroes[0].BaseMaxHealth = 1;
    fixture.Decks[0] = opening;
    using var terminalA = await Client.Connect(endpoint);
    using var terminalB = await Client.Connect(endpoint);
    a = terminalA;
    b = terminalB;
    p1 = await a.Expect("state", new RoomRequest { Op = "create" });
    await Both(b, "join");
    await Both(a, "ready");
    await Both(b, "ready", cause: "start");
    await Both(b, "opening", "pendulum");
    await Both(a, "opening", "readHand");
    var last = Cast("goldDivination");
    last.Parity = 1 - fixture.GoldCap % 2;
    await Both(a, "action", action: last);
    await Both(a, "end");
    await Both(b, "end");
    Check(p1.Phase == "finished" && p1.State.WinnerId == 1 && p1.TurnRemainingMs == 0 &&
          mirrors.All(m => m.LastResult.Events.Any(e => e.Kind == BattleEventType.GoldFailed)), "result on lethal turn");
    await b.Expect("error", new RoomRequest { Op = "ready" });
    await WatchResults();
    await Both(b, "ready");
    await a.Expect("left", new RoomRequest { Op = "leave" });
    await b.Expect("state");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    Console.WriteLine("PASS final forecast before rematch on lethal fatigue");
}
finally
{
    await server.StopAsync();
}

await CheckTunnel();
await CheckDesktop();

// 仅使用内存中的导出副本。固定首位与牌序，逐张对比双方的私有起手和公开数量。
static async Task CheckDeckChoices(Uri endpoint, GameConfig config)
{
    using var a = await Client.Connect(endpoint);
    using var b = await Client.Connect(endpoint);
    var created = await a.Expect("state", new RoomRequest { Op = "create" });
    var right = await b.Expect("state", new RoomRequest { Op = "join", Code = created.Code });
    var left = await a.Expect("state");
    Check(created.SupportsDecks && left.SupportsDecks && right.SupportsDecks && right.SupportsClownDeck &&
          !JsonSerializer.Deserialize<RoomReply>("{}", Client.Json).SupportsDecks, "detect old and new servers");
    // 默认试玩牌组可超出同名上限。模拟玩家构筑时按当前档案等级选取合法副本。
    var limits = config.Cards.ToDictionary(c => c.CardId, c => DeckRules.CopyLimit(c.CardRarity));
    string[] BuildDeck(IEnumerable<string> source) => source.GroupBy(id => id)
        .SelectMany(group => group.Take(limits[group.Key])).Take(24).ToArray();
    var first = BuildDeck(config.Decks[0]);
    var second = BuildDeck(config.Decks[1].Reverse());
    Check(first.Length == 24 && second.Length == 24, "enough distinct legal cards for both decks");
    var original = config.Decks.Select(d => d.ToArray()).ToArray();

    // 两席都要校验备牌和开局套牌。交错提交，避免高速回归在同一连接上触发每秒 30 次的限流。
    int rejected = 0;
    async Task Reject(string code, string[] deck, string ability = "pendulum", string[] reserve = null)
    {
        var actor = rejected++ % 2 == 0 ? a : b;
        var error = await actor.Expect("error", new RoomRequest { Op = "ready", Deck = deck, Ability = ability,
            ClownDeck = reserve });
        Check(error.ErrorCode == code && !string.IsNullOrWhiteSpace(error.Error), "deck rejection " + code);
    }

    await Reject("deck_size", []);
    await Reject("deck_size", first[..23]);
    await Reject("deck_size", [.. first, "guard"]);
    await Reject("deck_size", null);
    await Reject("deck_ability", first, null);
    await Reject("deck_ability", first, "resonance");
    await Reject("deck_card", ["missing", .. first[1..]]);
    await Reject("deck_card", [null, .. first[1..]]);
    await Reject("deck_copies", [first[0], .. first[..23]]);
    await Reject("deck_sequence", ["roll", .. first[1..]]);
    await Reject("deck_sequence", first, reserve: ["guard"]);
    await Reject("deck_card", first, reserve: ["lightKnife"]);
    await Reject("deck_card", first, reserve: ["heavyKnife"]);
    await Reject("deck_copies", first, reserve: ["endlessEncore", "endlessEncore"]);
    await Reject("deck_size", first, reserve: [.. config.ClownDeck, "roll"]);
    await Reject("deck_size", null, null, ["roll"]);
    var sample = config.Cards.Single(c => c.CardId == first[0]);
    var affiliation = sample.CardAffiliation;
    var rarity = sample.CardRarity;
    int sequence = sample.Sequence;
    try
    {
        sample.CardAffiliation = new() { Type = CardAffiliationType.Pathway, Pathway = PathwayType.Door };
        await Reject("deck_path", first);
        sample.CardAffiliation = affiliation;
        sample.Sequence = 8;
        await Reject("deck_sequence", first);
        sample.Sequence = sequence;
        sample.CardRarity = CardRarity.Grade1;
        await Reject("deck_copies", first);
    }
    finally
    {
        sample.CardAffiliation = affiliation;
        sample.CardRarity = rarity;
        sample.Sequence = sequence;
    }

    async Task Both(Client actor, RoomRequest request, string cause)
    {
        int version = left.Version;
        request.Version = version;
        var own = await actor.Expect("state", request);
        var other = await (actor == a ? b : a).Expect("state");
        (left, right) = actor == a ? (own, other) : (other, own);
        Check(left.Version == version + 1 && right.Version == left.Version &&
              left.Cause == cause && right.Cause == cause, "shared version " + cause);
    }

    void Verify(int round, int opening, string[] p1, string[] p2, string abilityA, string abilityB)
    {
        foreach (var reply in new[] { left, right })
        {
            int seat = reply.Seat;
            var state = reply.State;
            var own = state.Players[seat];
            var deck = seat == 0 ? p1 : p2;
            int draws = config.Opening + (seat == 0 ? config.Draw : 0);
            Check(reply.Round == round && reply.Ready.All(r => !r) && state.OpeningPlayer == opening &&
                  reply.TurnRemainingMs == (opening < 0 ? 60000 : 0), "opening and clock for round " + round);
            Check(own.Hand.Select(c => c.CardId).SequenceEqual(deck.Take(draws)) &&
                  own.DeckCount == deck.Length - draws && state.Players[1 - seat].Hand == null &&
                  state.Players[1 - seat].Removed == null && reply.Action == null, "private cards and public counts");
            var mirror = config.CreateBattle(1);
            state.Apply(mirror, seat);
            for (int owner = 0; owner < 2; owner++)
            {
                string expected = opening >= 0 && owner != seat ? null : owner == 0 ? abilityA : abilityB;
                var skills = mirror.Hero(owner).Card.Abilities;
                Check(state.Instances[owner].Unit.StartingAbility == expected &&
                      (expected == null ? skills.Count == 3 : skills.Single().EntryId == expected),
                      "preset abilities and hidden opening on both mirrors");
            }
        }
    }

    await Both(a, new() { Op = "ready", Deck = first, Ability = "dream" }, "ready");
    Check(right.Ready.SequenceEqual([true, false]) && right.State == null && right.Action == null,
          "no ready flag on failed submissions and no deck broadcast in the lobby");
    await a.Expect("error", new RoomRequest { Op = "ready", Deck = second, Ability = "readHand" });
    await Both(b, new() { Op = "ready" }, "start");
    Verify(1, 1, first, original[1], "dream", null);
    await a.Expect("error", new RoomRequest { Op = "opening", Entry = "readHand", Version = left.Version });
    await Both(b, new() { Op = "opening", Entry = "pendulum" }, "opening");
    Verify(1, -1, first, original[1], "dream", "pendulum");
    await Both(a, new() { Op = "concede" }, "concede");

    await Both(b, new() { Op = "ready", Deck = second, Ability = "readHand" }, "ready");
    await Both(a, new() { Op = "ready" }, "start");
    Verify(2, 0, original[0], second, null, "readHand");
    await Both(a, new() { Op = "opening", Entry = "dream" }, "opening");
    Verify(2, -1, original[0], second, "dream", "readHand");
    await Both(b, new() { Op = "concede" }, "concede");

    await Both(b, new() { Op = "ready", Deck = second, Ability = "dream" }, "ready");
    await Both(a, new() { Op = "ready", Deck = first, Ability = "pendulum" }, "start");
    Verify(3, -1, first, second, "pendulum", "dream");
    await Both(a, new() { Op = "concede" }, "concede");
    await Both(a, new() { Op = "ready" }, "ready");
    await Both(b, new() { Op = "ready" }, "start");
    Verify(4, 1, original[0], original[1], null, null);
    Check(original[0].SequenceEqual(config.Decks[0]) && original[1].SequenceEqual(config.Decks[1]),
          "room choices never mutate either exported default");
    await Both(a, new() { Op = "concede" }, "concede");

    // 内存中把晋升门槛设为首回合即满足。起手加首抽正好用尽 24 张，随后可逐张检查备牌。
    var saved = (config.Opening, config.Limit, config.Gold, config.Heroes);
    try
    {
        config.Heroes = JsonSerializer.Deserialize<GameConfig.Card[]>(
            JsonSerializer.Serialize(saved.Heroes, Client.Json), Client.Json);
        foreach (var hero in config.Heroes)
        {
            hero.DigestionLimit = hero.DigestionInterval = 1;
            hero.Advancement.Recipe = null;
        }
        config.Gold = 3;
        config.Limit = 30;
        config.Opening = 23;
        string[] reserve = ["roll", "knifeAssistant", "endlessEncore"];
        await Both(a, new() { Op = "ready", Deck = first, Ability = "dream", ClownDeck = reserve }, "ready");
        await Both(b, new() { Op = "ready", Deck = second, Ability = "readHand", ClownDeck = [] }, "start");
        Verify(5, -1, first, second, "dream", "readHand");
        await Both(a, new() { Op = "action", Action = BattleAction.Advance(0, 1, "agile") }, "action");
        Check(left.State.Players[0].DeckCount == reserve.Length && right.State.Players[0].DeckCount == reserve.Length &&
            right.State.Players[0].Hand == null, "advancing inserts the selected cards without exposing them");
        await Both(a, new() { Op = "end" }, "end");
        await Both(b, new() { Op = "action", Action = BattleAction.Advance(1, 2, "crisisSense") }, "action");
        Check(right.State.Players[1].DeckCount == 0, "an empty custom reserve stays empty");
        for (int i = 0; i < reserve.Length; i++)
        {
            if (i > 0) await Both(a, new() { Op = "end" }, "end");
            await Both(b, new() { Op = "end" }, "end");
        }
        var cards = left.State.Players[0].Hand;
        Check(cards.Length == 27 && cards.Skip(24).Select(c => c.CardId).ToHashSet().SetEquals(reserve) &&
            cards.Select(c => c.Id).Distinct().Count() == 27 && right.State.Players[0].Hand == null,
            "only selected cards drawn after promotion and identity is preserved");
        Console.WriteLine("PASS custom and empty promotion decks, hidden inserts, progression and unique copies");
    }
    finally
    {
        (config.Opening, config.Limit, config.Gold, config.Heroes) = saved;
    }
    await a.Expect("left", new RoomRequest { Op = "leave" });
    await b.Expect("state");
    await b.Expect("left", new RoomRequest { Op = "leave" });
    Console.WriteLine("PASS deck validation, custom/default seats, private opening, both custom and rematch reset");
}

static async Task CheckDesktop()
{
    const string host = "https://morning-elm.trycloudflare.com";
    const string registered = "INF Registered tunnel connection connIndex=0";
    var status = new DesktopHost.Registration();
    status.Read($"INF |  {host}   |");
    Check(!status.Result.IsCompleted, "wait for registration");
    status.Read(registered);
    Check(status.Result.IsCompleted && status.Result.Result == "wss://morning-elm.trycloudflare.com", "registered host");
    var reverse = new DesktopHost.Registration();
    reverse.Read(registered);
    foreach (string bad in new[] { host + ".example", host + "/path", host + ":123", host + "@example.org",
                 "https://trycloudflare.com", "http://foo.trycloudflare.com", "https://a.b.trycloudflare.com" })
    {
        reverse.Read(bad);
        Check(!reverse.Result.IsCompleted, "reject spoofed tunnel URL");
    }
    reverse.Read(host);
    Check(reverse.Result.IsCompleted && reverse.Result.Result == status.Result.Result, "out-of-order registration");
    var limited = new DesktopHost.Registration();
    limited.Read("quick tunnel provisioning failed with status 429: [10000] Tunnelstore request failed");
    Check(limited.Result.IsCompleted && limited.Result.Result == null, "rate limit");

    const string key = "0123456789abcdef0123456789abcdef";
    await using var app = Cards.Server.Program.Build([], null, key);
    await app.StartAsync();
    try
    {
        var origin = new Uri(app.Urls.Single());
        Check(origin.Host == "127.0.0.1" && origin.Port > 0, "desktop loopback");
        var connector = DesktopHost.ConnectorInfo("cloudflared", Path.GetTempPath(), origin);
        Check(!connector.UseShellExecute && connector.CreateNoWindow &&
              connector.RedirectStandardInput && connector.RedirectStandardOutput && connector.RedirectStandardError &&
              connector.Environment.Keys.All(n => !n.StartsWith("TUNNEL_")) &&
              connector.ArgumentList.Last() == origin.GetLeftPart(UriPartial.Authority), "private connector");
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
        using var denied = await http.GetAsync(new Uri(origin, "/health"));
        Check(denied.StatusCode == HttpStatusCode.NotFound, "desktop no public health");
        using var peer = await Client.Connect(new Uri($"ws://127.0.0.1:{origin.Port}/ws/{key}"));
        await peer.Expect("state", new RoomRequest { Op = "create" });
    }
    finally { await app.StopAsync(); }
    Console.WriteLine("PASS desktop loopback, access key, connector isolation, registration and rate limit");
}

static async Task CheckTunnel()
{
    const string key = "1234567890abcdef1234567890abcdef";
    const string path = "/ws/" + key;
    string[] args = ["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"];
    string previous = Environment.GetEnvironmentVariable("MC_TUNNEL_KEY");
    try
    {
        foreach (string invalid in new[] { "short", key.ToUpperInvariant(), key + "1" })
        {
            Environment.SetEnvironmentVariable("MC_TUNNEL_KEY", invalid);
            try
            {
                await using var unexpected = Cards.Server.Program.Build(args);
                throw new InvalidOperationException("Accepted a malformed tunnel key");
            }
            catch (InvalidOperationException e) when (e.Message.Contains("MC_TUNNEL_KEY")) { }
        }
        Environment.SetEnvironmentVariable("MC_TUNNEL_KEY", key);
        await using var app = Cards.Server.Program.Build(args);
        await app.StartAsync();
        try
        {
            string url = app.Urls.Single();
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
            foreach (var other in new[] { "/health", "/ws", "/ws/" + key.ToUpperInvariant(),
                         path + "/", path + "?extra", path + "1" })
            {
                using var denied = await http.GetAsync(url + other);
                Check(denied.StatusCode == HttpStatusCode.NotFound, "reject non-invitation URL");
            }
            using var probe = await http.GetAsync(url + path);
            Check(probe.StatusCode == HttpStatusCode.BadRequest &&
                await probe.Content.ReadAsStringAsync() == "Use a WebSocket client.", "tunnel startup probe");
            http.DefaultRequestHeaders.Add("Origin", "https://example.org");
            using var browser = await http.GetAsync(url + path);
            Check(browser.StatusCode == HttpStatusCode.NotFound, "reject browser Origin");

            var uri = new Uri(url.Replace("http://", "ws://") + path);
            using var host = await Client.Connect(uri);
            using var guest = await Client.Connect(uri);
            var room = await host.Expect("state", new RoomRequest { Op = "create" });
            var joined = await guest.Expect("state", new RoomRequest { Op = "join", Code = room.Code });
            Check(joined.Seat == 1 && joined.Online.All(x => x), "join through invite");
            Console.WriteLine("PASS private tunnel path, closed defaults, browser rejection, probe and join");
        }
        finally { await app.StopAsync(); }
    }
    finally { Environment.SetEnvironmentVariable("MC_TUNNEL_KEY", previous); }
}

static void CheckFirstSeat(GameConfig config)
{
    config.RandomFirstPlayer = true;
    for (int first = 0; first < 2; first++)
    {
        var game = config.CreateBattle(first);
        Check(game.CurrentPlayer == first && game.OpeningPlayer == 1 - first, "seeded first seat");
        Check(game.Player(first).Hand.Count == config.Opening + config.Draw &&
              game.Player(1 - first).Hand.Count == config.Opening, "starting seat draws first");
        for (int seat = 0; seat < 2; seat++)
        {
            var mirror = config.CreateBattle(1 - first);
            BattleSnapshot.Capture(game, seat).Apply(mirror, seat);
            Check(mirror.CurrentPlayer == first && mirror.OpeningPlayer == 1 - first,
                  "server opening overrides both clients' local seeds");
        }
    }
    Console.WriteLine("PASS both seeded first seats, opening choices, initial draws and mirror agreement");
}

// 用同一张导出表分别建权威对局和两个视角，确保关键词不会在重建定义时丢失。
static void CheckTaunt(GameConfig config)
{
    // 仅在样本里指定拥有者。把守望调给其他卡也不影响正式卡表的加载。
    foreach (var card in config.Cards)
    {
        if (card.CardId == "guard") card.Keywords |= UnitKeyword.Vigil;
        if (card.CardId == "adept") card.Keywords &= ~UnitKeyword.Vigil;
    }
    config.RandomFirstPlayer = false;
    config.FirstPlayer = 1;
    config.Units = [
        new() { Id = "guard", Seat = 0, Cell = 24 },
        new() { Id = "adept", Seat = 0, Cell = 23 },
        new() { Id = "adept", Seat = 0, Cell = 17 },
        new() { Id = "adept", Seat = 0, Cell = 31 },
        new() { Id = "scout", Seat = 1, Cell = 21 }
    ];
    var game = config.CreateBattle(1);
    Check(game.ChooseOpening(0, "pendulum") && game.ChooseOpening(1, "dream"), "taunt opening");
    var attack = BattleAction.Approach(1, game.Board.At(21).Id, game.Board.At(23).Id, 22);
    Check(game.Execute(attack).Reason == FailureReason.Taunted, "server taunt");
    for (int seat = 0; seat < 2; seat++)
    {
        var mirror = config.CreateBattle(0);
        BattleSnapshot.Capture(game, seat).Apply(mirror, seat);
        Check(mirror.Board.At(24).TauntActive && mirror.Board.At(24).Card.Abilities.Count == 0 &&
              mirror.Board.At(21).MovementRange == 1 &&
              mirror.Board.At(23).Card.Abilities.Select(a => a.EntryId).SequenceEqual(["heal", "mark"]) &&
              mirror.Board.At(23).Card.Abilities.Single(a => a.EntryId == "mark").Effects.Single().Duration == 1,
              "balance data in mirror");
        var preview = mirror.Preview(attack);
        Check(mirror.Board.TauntProtector(23) == 24 && mirror.Board.TauntProtector(17) == 24 &&
              mirror.Board.TauntProtector(31) == -1, "both seats see Vigil protecting flanks and rear only");
        Check(seat == game.CurrentPlayer
            ? preview.Reason == FailureReason.Taunted && preview.BlockerCell == 24
            : preview.Reason == FailureReason.WrongTurn, "taunt preview and seat isolation");
    }
    // 在现有能力中替换效果，经过 JSON 往返后用同一目标先赋予、再移除。
    var skills = config.Cards.Single(c => c.CardId == "adept").Abilities;
    var skill = skills.Single(a => a.EntryId == "heal");
    skill.Effects = [new() { Type = EffectType.GrantKeyword, Keyword = UnitKeyword.Vigil }];
    var removal = skills.Single(a => a.EntryId == "mark");
    removal.Targets = [AbilityTargetType.Ally];
    removal.Effects = [new() { Type = EffectType.RemoveKeyword, Keyword = UnitKeyword.Vigil }];
    config.Units = [
        new() { Id = "adept", Seat = 1, Cell = 24 },
        new() { Id = "scout", Seat = 1, Cell = 23 },
        new() { Id = "scout", Seat = 1, Cell = 22 }
    ];
    config = JsonSerializer.Deserialize<GameConfig>(JsonSerializer.Serialize(config, Client.Json), Client.Json);
    game = config.CreateBattle(1);
    Check(game.ChooseOpening(0, "pendulum") && game.ChooseOpening(1, "dream"), "keyword opening");
    foreach (bool grant in new[] { true, false })
    {
        if (!grant) Check(game.BeginTurn(0, 2) && game.BeginTurn(1, 3), "keyword turn");
        var cast = BattleAction.Activate(1, game.Board.At(24).Id, grant ? "heal" : "mark", game.Board.At(23).Id);
        Check(game.Execute(cast).Success, "keyword action");
        for (int seat = 0; seat < 2; seat++)
        {
            var mirror = config.CreateBattle(0);
            var json = JsonSerializer.Serialize(BattleSnapshot.Capture(game, seat), Client.Json);
            JsonSerializer.Deserialize<BattleSnapshot>(json, Client.Json).Apply(mirror, seat);
            Check(mirror.Board.At(23).TauntActive == grant && !mirror.Board.At(22).TauntActive &&
                mirror.Board.TauntProtector(22) == (grant ? 23 : -1), "both seats refresh Vigil on one scout");
        }
    }
    Console.WriteLine("PASS exported card stats, Vigil grants, removals and both seat previews");
}

static void CheckScoutCharges(GameConfig config)
{
    config.RandomFirstPlayer = config.Shuffle = false;
    config.FirstPlayer = 1;
    config.Gold = 2 * config.Cards.Single(c => c.CardId == "insight").BaseCost.Gold;
    config.Decks[1] = config.Decks[1].OrderByDescending(id => id == "insight").ToArray();
    config.Units = [
        new() { Id = "scout", Seat = 1, Cell = 21 },
        new() { Id = "scout", Seat = 1, Cell = 22 },
        new() { Id = "scout", Seat = 0, Cell = 28 }
    ];
    var game = config.CreateBattle(1);
    Check(game.ChooseOpening(0, "pendulum") && game.ChooseOpening(1, "dream"), "scout opening");
    var scout = game.Board.At(21);
    Check(scout.Card.Abilities.Single().ChargeCost == 1 && scout.Definition.ChargeLimit == 0,
          "scout has only resonance and no charge cap");
    var target = game.Board.At(28);
    int health = target.CurrentHealth;
    var fire = BattleAction.Activate(1, scout.Id, "resonance", target.Id);
    var other = BattleAction.Activate(1, game.Board.At(22).Id, "resonance", target.Id);
    Check(game.Execute(fire).Reason == FailureReason.NotEnoughCharges, "server rejects an uncharged ability");
    for (int i = 0; i < 2; i++)
    {
        var card = game.Player(1).Hand.First(c => c.Card.CardId == "insight");
        Check(game.Execute(BattleAction.Play(1, card.Card.CardId, handId: card.Id)).Success, "charge via exported spell");
    }
    var mirrors = new[] { config.CreateBattle(0), config.CreateBattle(0) };
    CheckSeats(2);
    Check(game.Execute(fire).Success && target.CurrentHealth == health - 1, "spend one point to deal one damage");
    CheckSeats(1);
    Check(game.Execute(fire).Success && target.CurrentHealth == health - 2 &&
          game.Preview(BattleAction.Melee(1, scout.Id, target.Id)).Success, "repeat without spending melee");
    Check(game.Execute(fire).Reason == FailureReason.NotEnoughCharges && game.Preview(other).Success,
          "server enforces independent balances");
    CheckSeats(0);
    Console.WriteLine("PASS exported scout gain, cost, damage and independent per-unit charges on both seats");

    void CheckSeats(int remaining)
    {
        for (int seat = 0; seat < 2; seat++)
        {
            var mirror = mirrors[seat];
            SyncSeat(game, mirror, seat);
            Check(mirror.Board.At(21).Charges == remaining && mirror.Board.At(22).Charges == 2 &&
                  mirror.Board.At(28).Charges == 0 && mirror.Board.At(28).CurrentHealth == target.CurrentHealth,
                  "charge and health snapshot for seat " + seat);
            Check(mirror.Board.At(21).Turn.ChargeUsed == (remaining < 2) && !mirror.Board.At(22).Turn.ChargeUsed,
                  "independent charge usage flags");
            Check(mirror.Preview(fire).Success == (seat == 1 && remaining > 0) &&
                  mirror.Preview(other).Success == (seat == 1), "scout ability previews and seat isolation");
        }
    }
}

static void SyncSeat(BattleRules game, BattleRules mirror, int seat)
{
    var bytes = JsonSerializer.SerializeToUtf8Bytes(BattleSnapshot.Capture(game, seat), Client.Json);
    JsonSerializer.Deserialize<BattleSnapshot>(bytes, Client.Json).Apply(mirror, seat);
}

static void CheckStealth(GameConfig config)
{
    Check(config.Decks.All(deck => deck.Count(id => id == "mistwalker") == 2 &&
          deck.Count(id => id == "conceal") == 2), "both exported decks contain two copies of each new card");
    config.RandomFirstPlayer = config.Shuffle = false;
    config.FirstPlayer = 1;
    var mistwalker = config.Cards.Single(c => c.CardId == "mistwalker");
    int concealCost = config.Cards.Single(c => c.CardId == "conceal").BaseCost.Gold;
    config.Gold = mistwalker.BaseCost.Gold + concealCost;
    // The starter set has no enemy-targeted spell. Keep this fixture local to the stealth test.
    const string testSpell = "stealthTestSpell";
    config.Cards = [.. config.Cards, new()
    {
        CardId = testSpell, CardType = CardType.Event,
        CardAffiliation = new() { Type = CardAffiliationType.Neutral },
        Abilities = [new()
        {
            EntryId = "unseal", AbilityId = 1, Trigger = AbilityTrigger.Unseal,
            Targets = [AbilityTargetType.Enemy, AbilityTargetType.Ally],
            Effects = [new() { Type = EffectType.Damage, Amount = 3 },
                       new() { Type = EffectType.Armor, Amount = 2, TargetIndex = 1 }]
        }]
    }];
    config.Decks[0][0] = testSpell;
    config.Decks[1] = config.Decks[1].OrderByDescending(id => id is "mistwalker" or "conceal").ToArray();
    config.Units = [
        new() { Id = "adept", Seat = 0, Cell = 3 },
        new() { Id = "scout", Seat = 1, Cell = 17 }
    ];
    var game = config.CreateBattle(1);
    Check(game.ChooseOpening(0, "pendulum") && game.ChooseOpening(1, "dream"), "stealth opening");
    var actor = config.CreateBattle(0);
    SyncSeat(game, actor, 1);
    var hand = actor.Player(1).Hand;
    int walkerId = hand.First(c => c.Card.CardId == "mistwalker").Id;
    var infiltrate = BattleAction.Play(1, "mistwalker", 10, walkerId);
    Check(actor.Preview(infiltrate).Success && actor.Preview(BattleAction.Play(1, "mistwalker", 38, walkerId)).Success &&
          actor.Preview(BattleAction.Play(1, "mistwalker", 24, walkerId)).Reason == FailureReason.WrongRow,
          "infiltration preview accepts only the two front rows");
    Check(game.Execute(infiltrate).Success && game.Player(1).Gold == concealCost, "server accepts enemy front row");
    var walker = game.Board.At(10);
    Check(walker.Definition.CanInfiltrate && walker.OwnerId == 1 && walker.IsSleeping && walker.StealthTurns == 2 &&
          walker.Attack == mistwalker.BaseAttack && walker.CurrentHealth == mistwalker.BaseMaxHealth,
          "infiltrator stats and unseal");
    var conceal = BattleAction.Play(1, "conceal", handId: hand.First(c => c.Card.CardId == "conceal").Id);
    conceal.Targets = [walker.Id];
    Check(game.Preview(conceal).Success, "an ally can still target the stealthed unit");
    conceal.Targets = [game.Hero(1).Id];
    conceal.TargetCells = [BoardState.Reserve(1, 4)];
    Check(game.Execute(conceal).Success && game.Player(1).Gold == 0 && game.Hero(1).StealthTurns == 1,
          "conceal the reserve hero");
    Check(game.BeginTurn(0, 2), "switch to the opponent");
    var opponent = config.CreateBattle(0);
    SyncSeat(game, actor, 1);
    SyncSeat(game, opponent, 0);
    foreach (var mirror in new[] { actor, opponent })
        Check(mirror.Board.At(10).OwnerId == 1 && mirror.Board.At(10).StealthTurns == 2 &&
              mirror.Hero(1).StealthTurns == 1, "stealth timers and ownership on both seats");
    var adept = opponent.Board.At(3);
    var spell = BattleAction.Play(0, testSpell, handId: opponent.Player(0).Hand.Single(c => c.Card.CardId == testSpell).Id);
    spell.Targets = [opponent.Hero(1).Id, adept.Id];
    spell.TargetCells = [BoardState.Reserve(1, 0), 3];
    foreach (var action in new[] { BattleAction.Melee(0, adept.Id, walker.Id),
                 BattleAction.Activate(0, adept.Id, "mark", walker.Id), spell })
        Check(opponent.Preview(action).Reason == FailureReason.Stealthed &&
              game.Execute(action).Reason == FailureReason.Stealthed, "stealth blocks enemy targeting on both ends");
    var through = BattleAction.Activate(0, adept.Id, "mark", opponent.Board.At(17).Id);
    Check(opponent.Preview(through).Reason == FailureReason.Blocked && game.Preview(through).BlockerCell == 10,
          "stealthed enemy still blocks the ray");
    for (int turn = 3; turn <= 6; turn++)
        Check(game.BeginTurn(1 - game.CurrentPlayer, turn), "advance stealth timers");
    SyncSeat(game, opponent, 0);
    Check(!opponent.Board.At(10).IsStealthed && !opponent.Hero(1).IsStealthed &&
          opponent.Preview(BattleAction.Melee(0, adept.Id, walker.Id)).Success && opponent.Preview(spell).Success,
          "a later snapshot restores targeting after expiry");
    Console.WriteLine("PASS exported infiltration placement, ownership, stealth timers, reserve hero and targeting");
}

static void CheckFulfillment(GameConfig config)
{
    string[] units = ["fateReader", "clubReceptionist", "mysticEnthusiast"];
    Check(config.Decks.All(deck => units.All(id => deck.Count(c => c == id) == 2)),
          "both decks include two copies of each Seer unit");
    config.RandomFirstPlayer = config.Shuffle = false;
    config.FirstPlayer = 0;
    config.Gold = 3;
    config.Units = units.Select((id, i) => new GameConfig.Placement { Id = id, Seat = 0, Cell = i }).ToArray();
    var game = config.CreateBattle(1);
    var p = game.Player(0);
    int count = p.Hand.Count;
    Check(game.ChooseOpening(1, "pendulum") && game.ChooseOpening(0, "dream") &&
          game.Execute(BattleAction.Dream(0, game.Hero(0).Id, "dream", CardType.Unit)).Success &&
          game.BeginTurn(1, 2), "predict a unit");
    var copy = game.Player(1).Hand.First(c => c.Card.CardId == "guard");
    Check(game.Execute(BattleAction.Play(1, "guard", 35, copy.Id)).Success && game.Board.At(35) == null,
          "the predicted guard is countered");
    var mirror = config.CreateBattle(0);
    SyncSeat(game, mirror, 1);
    var remote = mirror.Player(0);
    Check(remote.Hand.Count == count + 1 && remote.Hand.Last().Id == 0 && remote.PendingGold == 1 &&
          remote.TemporaryGold == 0 && mirror.Board.At(2).CurrentArmor == 2, "private draw, pending bonus and armor");
    Check(game.BeginTurn(0, 3), "start next turn");
    SyncSeat(game, mirror, 1);
    Check(mirror.Player(0).PendingGold == 0 && mirror.Player(0).Gold == p.MaxGold + 1 &&
          mirror.Player(0).TemporaryGold == 1, "deferred bonus is added after refill");
    Console.WriteLine("PASS exported Seer units, dream fulfillment and synchronized bonus gold");
}

static void CheckFireball(GameConfig config)
{
    Check(config.Decks.All(deck => deck.Count(id => id == "fireball") == 2),
          "both exported decks contain two fireballs");
    var spell = config.Cards.Single(card => card.CardId == "fireball");
    var skill = spell.Abilities.Single();
    var effect = skill.Effects.Single();
    Check(spell.BaseCost.Gold == 3 && skill.Targets.Single() == AbilityTargetType.Cell &&
          effect.Type == EffectType.Fire && effect.Radius == 1 && effect.Duration == 2 && effect.Amount == 2,
          "exported fireball cost, cell target, duration, damage and radius");
    config.RandomFirstPlayer = config.Shuffle = false;
    config.FirstPlayer = 0;
    config.Gold = spell.BaseCost.Gold;
    config.Decks[0] = config.Decks[0].OrderByDescending(id => id is "conceal" or "fireball").ToArray();
    config.Decks[1] = config.Decks[1].OrderByDescending(id => id == "fireball").ToArray();
    // 解梦人能承受两轮重叠灼烧，第三次受伤时检验死亡与地格清空。
    config.Units = [new() { Id = "dreamInterpreter", Seat = 0, Cell = 8 },
                    new() { Id = "dreamInterpreter", Seat = 1, Cell = 1 }];
    var game = config.CreateBattle(0);
    Check(game.ChooseOpening(1, "dream") && game.ChooseOpening(0, "pendulum"), "fireball opening");
    int initial = game.Board.At(8).CurrentHealth, victim = game.Board.At(8).Id;
    var hide = BattleAction.Play(0, "conceal", handId: game.Player(0).Hand.First(c => c.Card.CardId == "conceal").Id);
    hide.Targets = [game.Board.At(8).Id];
    Check(game.Execute(hide).Success && game.BeginTurn(1, 2), "stealthed occupant");
    var mirrors = new[] { config.CreateBattle(0), config.CreateBattle(0) };
    SyncSeat(game, mirrors[1], 1);
    int CopyId(int seat) => mirrors[seat].Player(seat).Hand.First(c => c.Card.CardId == "fireball").Id;
    var invalid = BattleAction.Play(1, "fireball", BoardState.Reserve(0, 3), CopyId(1));
    Check(!mirrors[1].Preview(invalid).Success && !game.Execute(invalid).Success && !game.Fires.Any(),
          "reserve row is not a fire target");
    var center = BattleAction.Play(1, "fireball", 8, CopyId(1));
    Check(mirrors[1].Board.At(8).IsStealthed && mirrors[1].Preview(center).Success &&
          game.Execute(center).Success && game.Player(1).Gold == 0, "target cell under stealth");
    var first = game.Fires.Single();
    Check(first.OwnerId == 1 && first.Center == 8 && first.TurnsP1 == 2 && first.TurnsP2 == 2 &&
          Enumerable.Range(0, BoardState.Size).Where(first.Contains).SequenceEqual([0, 1, 2, 7, 8, 9, 14, 15, 16]),
          "three by three area and both timers");
    CheckFires(0, 0);
    Check(game.BeginTurn(0, 3), "advance to first affected turn");
    CheckFires(1, 0);
    var corner = BattleAction.Play(0, "fireball", 0, CopyId(0));
    Check(mirrors[0].Preview(corner).Success && game.Execute(corner).Success, "target empty corner");
    var second = game.Fires.Single(f => f.Center == 0);
    Check(second.OwnerId == 0 && second.SourceId != first.SourceId &&
          Enumerable.Range(0, BoardState.Size).Where(second.Contains).SequenceEqual([0, 1, 7, 8]),
          "clipped overlap retains its own source");
    CheckFires(1, 0);
    Check(game.BeginTurn(1, 4), "advance to overlapping fire");
    CheckFires(1, 1);
    Check(game.BeginTurn(0, 5), "advance the first player's timers");
    CheckFires(2, 1);
    Check(mirrors[0].FireAt(16, 0) == null && mirrors[0].FireAt(16, 1) != null &&
          mirrors[0].FireAt(8, 0)?.SourceId == second.SourceId, "timers are separate per zone and player");
    Check(game.BeginTurn(1, 6), "finish the second player's timers");
    CheckFires(2, 2);
    Check(game.BeginTurn(0, 7), "finish the newer zone");
    CheckFires(3, 2);
    Check(!game.Fires.Any(), "expired fires clear on server and both seats");
    Console.WriteLine("PASS exported fireball cell validation, overlap, sources, separate timers and both mirrors");

    void CheckFires(int ticksP1, int ticksP2)
    {
        for (int seat = 0; seat < 2; seat++)
        {
            var mirror = mirrors[seat];
            SyncSeat(game, mirror, seat);
            int expected = Math.Max(0, initial - ticksP1 * effect.Amount);
            Check(mirror.GetUnit(victim).CurrentHealth == expected && (mirror.Board.At(8) == null) == (expected == 0) &&
                  mirror.Board.At(1).CurrentHealth == initial - ticksP2 * effect.Amount,
                  "only the active seat takes one tick per turn");
            Check(mirror.Fires.Count() == game.Fires.Count(), "no stale zones");
            foreach (var fire in game.Fires)
            {
                var zone = mirror.Fires.Single(f => f.SourceId == fire.SourceId);
                Check(zone.Center == fire.Center && zone.Radius == fire.Radius && zone.OwnerId == fire.OwnerId &&
                      zone.TurnsP1 == fire.TurnsP1 && zone.TurnsP2 == fire.TurnsP2 && zone.Damage == effect.Amount &&
                      mirror.GetCard(zone.SourceId).Card.CardId == "fireball", "fire snapshot for seat " + seat);
            }
        }
    }
}

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException(what);
}

// By P2's third turn they can afford every card in the starter deck.
static BattleAction FindPlay(BattleRules mirror)
{
    foreach (var copy in mirror.Player(1).Hand)
    {
        var card = copy.Card;
        // This movement test needs a play with no follow-up modal or delayed target selection.
        if (card.RequiresCaster || card.Abilities.Any(a => a.Effects[0].Type is EffectType.Discover or EffectType.PredictGold or EffectType.PredictHarm))
            continue;
        int cell = card is UnitDefinition unit ? BoardState.Index(BoardState.DeploymentRow(1, unit.ActionType), 0) :
            card.TargetsCell ? 0 : -1;
        var play = BattleAction.Play(1, card.CardId, cell, copy.Id);
        play.Targets = card.PlayTargets.Select(slot => slot == AbilityTargetType.Ally ? 2 : 1).ToArray();
        if (mirror.Preview(play).Success) return play;
    }
    throw new InvalidOperationException("No legal play");
}

sealed class TestClock : TimeProvider
{
    private long timestamp;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref timestamp);
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());
    public void Advance(int seconds) => Interlocked.Add(ref timestamp, seconds * TimestampFrequency);
}

sealed class Client : IDisposable
{
    public static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly ClientWebSocket socket = new();
    public static async Task<Client> Connect(Uri uri)
    {
        var client = new Client();
        client.socket.Options.Proxy = null;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.socket.ConnectAsync(uri, deadline.Token);
        return client;
    }

    public async Task Send(object request)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var bytes = request is string raw ? Encoding.UTF8.GetBytes(raw) : JsonSerializer.SerializeToUtf8Bytes(request, Json);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, deadline.Token);
    }

    public async Task<RoomReply> Expect(string op, object request = null)
    {
        if (request != null) await Send(request);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var data = new MemoryStream();
        byte[] buffer = new byte[4096];
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), deadline.Token);
            if (part.MessageType != WebSocketMessageType.Text) throw new IOException("unexpected close");
            data.Write(buffer, 0, part.Count);
        } while (!part.EndOfMessage);
        var reply = JsonSerializer.Deserialize<RoomReply>(data.ToArray(), Json);
        if (reply.Op != op) throw new InvalidOperationException($"Expected {op}, got {reply.Op} {reply.Error}");
        return reply;
    }

    public async Task Disconnect()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", deadline.Token);
    }

    public void Dispose() => socket.Dispose();
}
