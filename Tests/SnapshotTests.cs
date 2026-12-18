using System;
using System.Linq;
using System.Text.Json;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunSnapshotTests()
    {
        var options = new JsonSerializerOptions { IncludeFields = true };
        string Encode(BattleRules battle, int viewer) =>
            JsonSerializer.Serialize(BattleSnapshot.Capture(battle, viewer), options);
        void Sync(BattleRules server, BattleRules client, int seat) =>
            JsonSerializer.Deserialize<BattleSnapshot>(Encode(server, seat), options).Apply(client, seat);

        var dream = Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2));
        var read = Active("read", Owner, new EffectDefinition(EffectType.ReadHand, 3));
        var top = Active("top", Owner, new EffectDefinition(EffectType.Scry, 3));
        var agile = Auto("agile", AbilityTrigger.Advance, Self,
            new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MovementRange = 1 }));
        var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8, new[] { agile },
            recipe: new AdvancementRecipe());
        var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 3, new[] { dream, read, top },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
            digestionLimit: 1, digestionInterval: 1, advancement: step);

        BattleRules Game(bool opening = false, int seed = 43787873)
        {
            var game = new BattleRules(new[] { Unit("mine"), Unit("theirs"), Unit("hidden"), Unit("second"), Unit("third") });
            game.SpawnReserveHero(0, hero);
            game.SpawnReserveHero(1, hero);
            game.PrepareDecks(new[] { "mine", "hidden", "second", "third" }, new[] { "theirs", "hidden", "second", "third" },
                new DeckRules(1, 0, 1, false, 0, 10, 10, false, false), seed);
            Equal(true, game.BeginTurn(0, 1));
            if (opening)
                game.OfferStartingAbilities();
            return game;
        }

        Test("快照席位", "首选保密，手牌只发给本人，既不发牌库顺序也不发随机种子", () =>
        {
            var host = Game(true);
            var client = Game(true, seed: 1234);
            Equal(true, host.ChooseOpening(1, "dream"));
            string wire = Encode(host, 0);
            foreach (string secret in new[] { "43787873", "theirs", "hidden", "dream", "DeckSeed", "DrawOrder" })
                Equal(false, wire.Contains(secret));
            Equal(true, wire.Contains("mine"));
            Sync(host, client, 0);
            Equal(0, client.DeckSeed);
            Equal(3, client.Player(1).DeckCount);
            Equal(0, client.Player(0).PeekTop(3).Count);
            Equal(0, client.Player(1).PeekTop(3).Count);
            Equal(0, client.Player(1).Hand.Single().Id);
            Equal(3, client.Hero(1).Card.Abilities.Count);
            Equal(true, Encode(host, 1).Contains("dream"));
            Equal(false, client.ChooseOpening(0, "top"));
            Equal(true, host.ChooseOpening(0, "top"));
            Sync(host, client, 0);
            Equal("dream", client.Hero(1).Card.Abilities.Single().EntryId);
            Equal("top", client.Hero(0).Card.Abilities.Single().EntryId);
            Throws<ArgumentException>(() => BattleSnapshot.Capture(host, 1).Apply(client, 0));
            Throws<InvalidOperationException>(() => BattleSnapshot.Capture(client, 0));
        });

        Test("快照预览", "保持本地预览与权威结果一致，镜像不能自行推进、投降或结算", () =>
        {
            var host = Game();
            var client = Game();
            var action = PlayFromHand(host.Player(0).Hand.Single(), Front(0));
            Sync(host, client, 0);
            Equal(true, client.Preview(action).Success);
            Equal(false, client.Execute(action).Success);
            Equal(false, client.BeginTurn(1, 2));
            client.Concede(0);
            Equal(false, client.IsFinished);
            Accept(host, action);
            var unit = host.Board.At(Front(0));
            unit.AddModifier(1, mark);
            unit.GrantShield();
            Equal(true, host.BeginTurn(1, 2));
            Sync(host, client, 0);
            var copy = client.GetUnit(unit.Id);
            Equal(copy, client.Board.At(Front(0)));
            Equal((1, true, unit.SourceHandId), (copy.Attack, copy.HasShield, copy.SourceHandId));
            Equal(1, copy.Statuses.Single().RemainingTurns);
            Equal(FailureReason.WrongTurn, client.Preview(BattleAction.Return(1, 2, 48)).Reason);
            Equal(0, client.Player(0).Hand.Count);
            Equal(host.LastResult.Events.Count, client.LastResult.Events.Count);
        });

        Test("快照守望", "两端分别保留实例获授和移除的守望，隐匿暂停保护，同名副本不变", () =>
        {
            var ally = Unit("ally");
            var guard = new UnitDefinition("watcher", 10, 2, 0, 1, 1, 1, 3, Array.Empty<AbilityDefinition>(),
                keywords: UnitKeyword.Vigil);
            var host = Ready((23, 1, guard), (24, 1, ally), (25, 1, ally), (26, 1, guard));
            var first = host.Board.At(23);
            var second = host.Board.At(24);
            Equal(true, first.RemoveKeyword(UnitKeyword.Vigil));
            Equal(false, first.RemoveKeyword(UnitKeyword.Vigil));
            Equal(true, second.GrantKeyword(UnitKeyword.Vigil));
            Equal(false, second.GrantKeyword(UnitKeyword.Vigil));
            Equal(UnitKeyword.Vigil, guard.Keywords);
            Equal(UnitKeyword.None, ally.Keywords);
            var mirrors = new[] { new BattleRules(new[] { ally, guard }), new BattleRules(new[] { ally, guard }) };
            void Verify(int protector)
            {
                for (int seat = 0; seat < mirrors.Length; seat++)
                {
                    var mirror = mirrors[seat];
                    Sync(host, mirror, seat);
                    Equal(UnitKeyword.None, mirror.Board.At(23).Keywords);
                    Equal(UnitKeyword.Vigil, mirror.Board.At(24).Keywords);
                    Equal(UnitKeyword.None, mirror.Board.At(25).Keywords);
                    Equal(UnitKeyword.Vigil, mirror.Board.At(26).Keywords);
                    Equal(protector, mirror.Board.TauntProtector(23));
                }
            }
            Verify(24);
            second.GrantStealth(1);
            Verify(-1);
            Equal(true, host.BeginTurn(1, 2));
            Verify(24);
        });

        Test("快照干扰牌", "对手有手牌但没有两种干扰项时，镜像也禁止占卜，不按占位卡推算", () =>
        {
            BattleRules Few()
            {
                var battle = new BattleRules(new[] { Unit("mine"), Unit("theirs") });
                battle.SpawnReserveHero(0, hero);
                battle.PrepareDecks(new[] { "mine" }, new[] { "theirs" }, new DeckRules(1, 0, 1, false, 0, 10, 10), 17);
                Equal(true, battle.BeginTurn(0, 1));
                return battle;
            }
            var host = Few();
            var client = Few();
            var action = BattleAction.Activate(0, 1, "read");
            Sync(host, client, 0);
            Equal(FailureReason.NoHandChoices, host.Preview(action).Reason);
            Equal(host.Preview(action).Reason, client.Preview(action).Reason);
            Equal(false, Encode(host, 0).Contains("theirs"));
        });

        foreach (var ability in new[] { read, top })
        Test("快照占卜" + ability.EntryId, "候选只发给占卜方，镜像持有乱序卡面，结算与副本选择留在服务器", () =>
        {
            var host = Game();
            var mine = Game();
            var other = Game();
            var action = BattleAction.Activate(0, 1, ability.EntryId);
            Sync(host, mine, 0);
            Equal(true, mine.Preview(action).Success);
            Accept(host, action);
            Sync(host, mine, 0);
            Sync(host, other, 1);
            Equal(true, other.HasPendingScry);
            Equal(null, other.ScryFor(0));
            Equal(false, Encode(host, 1).Contains("hidden"));
            Equal(false, Encode(host, 0).Contains("Answer"));
            var view = mine.ScryFor(0);
            Equal(3, view.Cards.Count);
            Equal(null, view.Correct);
            Equal(false, mine.GuessScry(0, 0));
            int index = Array.FindIndex(view.Cards.ToArray(), c => c.CardId == (ability == read ? "theirs" : "hidden"));
            Equal(true, host.GuessScry(0, index));
            Sync(host, mine, 0);
            Equal(true, mine.ScryFor(0).Correct);
            Equal(host.Hero(0).ScryCooldown(ability.EntryId), mine.Hero(0).ScryCooldown(ability.EntryId));
            Equal(false, mine.FinishScry(0, true));
            Equal(true, ability == read ? host.FinishScry(0, true) : host.FinishScry(0, false, 2, 1, 0));
            Sync(host, other, 1);
            Equal(false, other.HasPendingScry);
            Equal(ability == read, other.Player(1).Hand.Single().IsSealed);
        });

        Test("快照预测", "对方无法通过快照区分两种尚未结算的预测，自己可以查看；被反制的单位没有棋盘位置", () =>
        {
            var units = Game();
            var spells = Game();
            var client = Game();
            Accept(units, BattleAction.Dream(0, 1, "dream", CardType.Unit));
            Accept(spells, BattleAction.Dream(0, 1, "dream", CardType.Event));
            Equal(Encode(units, 1), Encode(spells, 1));
            Equal(false, Encode(units, 0) == Encode(spells, 0));
            Sync(units, client, 1);
            Equal(true, client.Hero(0).IsDreaming);
            Equal(null, client.Hero(0).PendingPrediction);
            Equal(true, client.Hero(0).HasPendingPrediction);
            Equal(true, units.BeginTurn(1, 2));
            Equal(true, units.BeginTurn(0, 3));
            Sync(units, client, 1);
            Equal(false, client.Hero(0).IsDreaming);
            Equal(true, client.Hero(0).HasPendingPrediction);
            Equal(null, client.Hero(0).PendingPrediction);
            Equal(true, units.BeginTurn(1, 4));
            Accept(units, PlayFromHand(units.Player(1).Hand.Single(), Front(1)));
            Sync(units, client, 1);
            Equal(false, client.Hero(0).HasPendingPrediction);
            Equal(null, client.Board.At(Front(1)));
            var counter = client.LastResult.Events.Single(e => e.Kind == BattleEventType.Countered);
            Equal("theirs", client.GetCard(counter.SourceId).Card.CardId);
            Equal(null, client.GetUnit(counter.SourceId));
            Equal(units.Player(1).Removed.Single().Id, client.Player(1).Removed.Single().Id);
        });

        Test("快照爆牌", "满手公开撕裂本次溢出的牌面，不泄露当前手牌或后续牌序", () =>
        {
            BattleRules Full()
            {
                var battle = new BattleRules(new[] { Unit("kept"), Unit("burned"), Unit("unknown") });
                var cards = new[] { "kept", "burned", "unknown" };
                battle.PrepareDecks(cards, cards.Reverse(), new DeckRules(1, 1, 1, true, 0, 10, 10, false), 17);
                Equal(true, battle.BeginTurn(0, 1));
                return battle;
            }
            var host = Full();
            var client = Full();
            Equal(false, Encode(host, 1).Contains("kept"));
            Equal(false, Encode(host, 0).Contains("unknown"));
            Sync(host, client, 1);
            var burned = client.LastResult.Events.Single(e => e.Kind == BattleEventType.HandFull).Overflow.Single();
            Equal(("burned", 0), (burned.Card.CardId, burned.Id));
            Equal(1, client.Player(0).DiscardCount);
        });

        Test("快照晋升", "场外瞄准、采集、晋升休眠和新能力从相同卡表恢复，保留起始选择和旧实例", () =>
        {
            var host = Game(true);
            var client = Game(true);
            Equal(true, host.ChooseOpening(1, "read"));
            Equal(true, host.ChooseOpening(0, "top"));
            Accept(host, BattleAction.SeekMaterials(0, 1));
            Sync(host, client, 0);
            Equal(client.Hero(0), client.Board.TargetAt(BoardState.Reserve(0, 6)));
            var state = host.Materials(0);
            var goat = host.Board.At(state.GoatCell);
            Equal(false, goat.GrantKeyword(UnitKeyword.Vigil));
            Equal(true, host.Hero(0).GrantKeyword(UnitKeyword.Vigil));
            Equal(goat.Id, client.Board.At(state.GoatCell).Id);
            Equal(0, client.RoseOwnerAt(state.RoseCell));
            goat.IsDead = true;
            host.Board.Set(state.GoatCell, null);
            state.RoseCell = state.GoatCell = -1;
            host.Player(0).AddFatigue();
            host.Player(1).AddFatigue();
            Accept(host, BattleAction.Advance(0, 1, "agile"));
            Sync(host, client, 0);
            Equal((1, 1), (client.Player(0).Fatigue, client.Player(1).Fatigue));
            Equal(true, client.Hero(0).IsSleeping);
            Equal(2, client.Hero(0).AdvancingTurns);
            Equal(true, client.GetUnit(goat.Id).IsDead);
            for (int i = 2; i <= 5; i++)
                Equal(true, host.BeginTurn(1 - host.CurrentPlayer, i));
            Sync(host, client, 0);
            Equal(SequenceRank.Sequence8, client.Hero(0).HeroSequence);
            Equal((0, 1), (client.Player(0).Fatigue, client.Player(1).Fatigue));
            Equal(true, client.Hero(0).HasKeyword(UnitKeyword.Vigil));
            Equal(false, client.Hero(0).TauntActive);
            Equal(false, client.Hero(1).HasKeyword(UnitKeyword.Vigil));
            Equal("top,agile", string.Join(",", client.Hero(0).Card.Abilities.Select(a => a.EntryId)));
            Equal(3, client.Hero(0).MovementRange);
            Equal(host.Player(0).MaxSpirituality, client.Player(0).MaxSpirituality);
            host.Player(0).AddFatigue();
            Sync(host, client, 0);
            Equal(1, client.Player(0).Fatigue);
        });

        Test("投降", "开局和占卜锁中均能结束，投降不能修改已判定胜者，未完成开局不揭露选择", () =>
        {
            var host = Game(true);
            Equal(true, host.ChooseOpening(1, "dream"));
            host.Concede(0);
            Equal(-1, host.OpeningPlayer);
            Equal(false, Encode(host, 0).Contains("dream"));
            Equal(1, host.WinnerId);
            host = Game();
            Accept(host, BattleAction.Activate(0, 1, "read"));
            host.Concede(1);
            host.Concede(0);
            var client = Game();
            Sync(host, client, 0);
            Equal((true, false, 0), (client.IsFinished, client.HasPendingScry, client.WinnerId));
            Equal(BattleEventType.MatchEnded, client.LastResult.Events.Single().Kind);
            Equal(false, host.BeginTurn(1, 2));
        });
    }
}
