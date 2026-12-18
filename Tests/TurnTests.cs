using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;

internal static partial class CombatTests
{
    private static void RunTurnTests()
    {
        var hand = Active("read", AbilityTargetType.Owner, new EffectDefinition(EffectType.ReadHand, 3));
        var top = Active("top", AbilityTargetType.Owner, new EffectDefinition(EffectType.Scry, 3));
        var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 0, new[] { hand, top },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));

        BattleRules Game(bool opening = false)
        {
            var ids = new[] { "x", "a", "b", "c", "d", "e" };
            var battle = new BattleRules(ids.Select(id => Unit(id)));
            battle.SpawnReserveHero(0, hero);
            battle.SpawnReserveHero(1, hero);
            battle.PrepareDecks(ids, ids, new DeckRules(1, 1, 4, false, 0, 10, 10, shuffle: false), 42);
            Equal(true, battle.BeginTurn(0, 1));
            if (opening)
                battle.OfferStartingAbilities();
            return battle;
        }

        Test("计时分段", "逐次交接按全局回合数给时，重复同步不延长，归零后只交接一次", () =>
        {
            var clock = new TurnClock();
            var battle = Ready();
            double now = 0.25;
            foreach (int seconds in Enumerable.Repeat(60, 6).Concat(Enumerable.Repeat(70, 8)).Concat(Enumerable.Repeat(80, 3)))
            {
                clock.Sync(battle, now);
                Equal((double)seconds, clock.Remaining(now));
                clock.Sync(battle, now + 1);
                now += seconds;
                Equal(false, clock.Expired(now - 0.01));
                Equal(true, clock.Expired(now));
                Equal(0d, clock.Remaining(now + 5));
                int seat = battle.CurrentPlayer;
                Equal(true, battle.ExpireTurn());
                Equal(1 - seat, battle.CurrentPlayer);
                clock.Sync(battle, now);
                Equal(false, clock.Expired(now));
            }
        });

        Test("计时开局", "开局选择不耗时，同回合重开重置，终局停表", () =>
        {
            var clock = new TurnClock();
            var battle = Game(true);
            clock.Sync(battle, 0);
            Equal(false, battle.ExpireTurn());
            Equal(true, battle.ChooseOpening(1, "read"));
            clock.Sync(battle, 90);
            Equal(false, clock.Expired(200));
            Equal(true, battle.ChooseOpening(0, "top"));
            clock.Sync(battle, 200);
            Equal(35d, clock.Remaining(225));
            battle = Game();
            clock.Sync(battle, 225);
            Equal(60d, clock.Remaining(225));
            battle.Concede(0);
            clock.Sync(battle, 226);
            Equal((false, 0d, false), (clock.Expired(300), clock.Remaining(300), battle.ExpireTurn()));
            clock.Sync(null, 301);
            Equal(false, clock.Expired(301));
        });

        Test("计时暂停", "暂停保留余量，恢复后按原余量到期，超时仍正常抽牌", () =>
        {
            var clock = new TurnClock();
            var battle = Game();
            clock.Sync(battle, 0);
            clock.Sync(battle, 21.5, true);
            clock.Sync(battle, 31, true);
            Equal((38.5, false), (clock.Remaining(70), clock.Expired(70)));
            clock.Sync(battle, 70);
            Equal(false, clock.Expired(108));
            Equal(true, clock.Expired(108.5));
            Equal(true, battle.ExpireTurn());
            Equal((1, 2, 2), (battle.CurrentPlayer, battle.TurnNumber, battle.Player(1).Hand.Count));
        });

        Test("超时未猜", "亮牌后不暂停，未猜按失败处理，冷却、连错和牌堆与主动猜错一致", () =>
        {
            foreach (var ability in new[] { top, hand })
            {
                var battle = Game();
                var control = Game();
                var clock = new TurnClock();
                clock.Sync(battle, 0);
                foreach (var game in new[] { battle, control })
                    Accept(game, BattleAction.Activate(0, game.Hero(0).Id, ability.EntryId));
                clock.Sync(battle, 59);
                Equal(true, clock.Expired(60));
                Equal(false, battle.BeginTurn(1, 2));
                Equal(true, battle.ExpireTurn());
                Equal(false, battle.HasPendingScry);
                var cards = control.ScryFor(0).Cards;
                int wrong = Enumerable.Range(0, cards.Count).First(i => cards[i].CardId != (ability == hand ? "x" : "a"));
                Equal(true, control.GuessScry(0, wrong) && control.FinishScry(0) && control.BeginTurn(1, 2));
                Equal(Snapshot(control), Snapshot(battle));
                Equal(1, battle.Hero(0).ConsecutiveFailures);
                Equal(ability.Effects[0].FailureCooldown, battle.Hero(0).ScryCooldown(ability.EntryId));
            }
        });

        Test("超时已猜", "等待确认超时不重复结算，不封禁或重排，联机镜像不能自行切换回合", () =>
        {
            foreach (var ability in new[] { top, hand })
            foreach (bool correct in new[] { true, false })
            {
                var battle = Game();
                Accept(battle, BattleAction.Activate(0, battle.Hero(0).Id, ability.EntryId));
                var cards = battle.ScryFor(0).Cards;
                int guess = Enumerable.Range(0, cards.Count).First(i => (cards[i].CardId == (ability == hand ? "x" : "a")) == correct);
                Equal(true, battle.GuessScry(0, guess));
                var deck = battle.Player(0).PeekTop(5).ToArray();
                var client = Game();
                BattleSnapshot.Capture(battle, 0).Apply(client, 0);
                Equal(false, client.ExpireTurn());
                Equal(true, client.HasPendingScry);
                Equal(true, battle.ExpireTurn());
                Equal(false, battle.HasPendingScry);
                Equal((correct ? 1 : 0, correct ? 0 : 1), (battle.Hero(0).Digestion, battle.Hero(0).ConsecutiveFailures));
                Equal(true, deck.SequenceEqual(battle.Player(0).PeekTop(5)));
                Equal(false, battle.Player(1).Hand.Any(c => c.IsSealed));
            }
        });
    }
}
