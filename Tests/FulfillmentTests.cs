using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static UnitDefinition[] FulfillmentUnits()
    {
        UnitDefinition Seer(string id, int gold, int attack, int health, AbilityTargetType target, EffectType type, int amount) =>
            new(id, health, attack, 0, 1, 1, 1, 3,
                new[] { Auto("fulfillment", AbilityTrigger.Fulfillment, target, new(type, amount)) },
                ActionType.Ranged, new(gold, 0), creatureTypes: new[] { CreatureType.Human },
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));
        return new[]
        {
            Seer("fateReader", 3, 2, 4, Owner, EffectType.Draw, 1),
            Seer("clubReceptionist", 2, 1, 4, Owner, EffectType.TemporaryGold, 1),
            Seer("mysticEnthusiast", 2, 2, 3, Self, EffectType.Armor, 2)
        };
    }

    private static void RunFulfillmentTests()
    {
        var hero = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 0, new[]
        {
            Active("hand", Owner, new EffectDefinition(EffectType.ReadHand, 3)),
            Active("top", Owner, new EffectDefinition(EffectType.Scry, 3)),
            Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2))
        }, cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));
        var cards = FulfillmentUnits().Concat(new CardDefinition[]
        {
            new CardDefinition("spell", new[] { Auto("draw", AbilityTrigger.Unseal, Owner, new(EffectType.Draw, 1)) },
                baseCost: new ResourceCost(1, 0)),
            Unit("a"), Unit("b"), Unit("c")
        }).ToArray();

        // 关闭回合抽牌。双方起手各一名神秘学爱好者和一张抽牌法术，牌顶固定为 a、b、c。
        BattleRules Start(string[] allies, int limit = 10, bool empty = false, int gold = 10)
        {
            var b = new BattleRules(cards, gold: gold);
            b.SpawnReserveHero(0, hero);
            b.SpawnReserveHero(1, hero);
            for (int i = 0; i < allies.Length; i++)
                b.Spawn(allies[i], 0, i);
            b.Spawn("mysticEnthusiast", 1, 48);
            string[] ids = { "mysticEnthusiast", "spell", "a", "b", "c" };
            b.PrepareDecks(empty ? ids.Take(2) : ids, ids, new DeckRules(2, 0, limit, false, 1, 10, 10, false), 42);
            Equal(true, b.BeginTurn(0, 1));
            return b;
        }

        void Guess(BattleRules b, string entry, bool correct = true)
        {
            Accept(b, BattleAction.Activate(0, b.Hero(0).Id, entry));
            var choices = b.ScryFor(0).Cards;
            int answer = Enumerable.Range(0, choices.Count).Single(i => entry == "hand"
                ? b.Player(1).Hand.Any(c => c.Card == choices[i]) : choices[i].CardId == "a");
            Equal(true, b.GuessScry(0, correct ? answer : (answer + 1) % choices.Count));
        }

        Test("应验配置", "临时金镑使用玩家槽，应验不能手选目标或挂在法术上", () =>
        {
            Throws<ArgumentException>(() => Auto("bad", AbilityTrigger.Fulfillment, Self, new(EffectType.TemporaryGold, 1)));
            Throws<NotSupportedException>(() => Auto("bad", AbilityTrigger.Fulfillment, Ally, heal));
            Throws<NotSupportedException>(() => new CardDefinition("bad", cards[0].Abilities));
        });

        Test("途径构筑", "三种应验单位限愚者途径，任一方不符都不发牌，更换中立牌后可重试", () =>
        {
            var other = new UnitDefinition("other", 30, 2, 0, 2, 1, 1, 0, Array.Empty<AbilityDefinition>(),
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Error));
            var rules = new DeckRules(1, 0, 10, false, 1, 10, 10, shuffle: false);
            string[] seers = { "fateReader", "clubReceptionist", "mysticEnthusiast" };
            foreach (int owner in new[] { 0, 1 })
            {
                var b = new BattleRules(cards);
                b.SpawnReserveHero(owner, hero);
                b.SpawnReserveHero(1 - owner, other);
                void Prepare(string id) => b.PrepareDecks(owner == 0 ? seers : new[] { id },
                    owner == 1 ? seers : new[] { id }, rules, 42);
                foreach (var id in seers)
                    Throws<ArgumentException>(() => Prepare(id));
                Equal((false, 0, 0), (b.HasDecks, b.Player(0).Hand.Count, b.Player(1).Hand.Count));
                Prepare("spell");
                Equal("fateReader", b.Player(owner).Hand.Single().Card.CardId);
                Equal("spell", b.Player(1 - owner).Hand.Single().Card.CardId);
            }
        });

        Test("灵摆应验", "先确认排序再按入场顺序抽牌，同名单位各一次，睡眠生效，敌方不触发", () =>
        {
            var b = Start(new[] { "fateReader", "fateReader" });
            var p = b.Player(0);
            Accept(b, PlayFromHand(p.Hand[0], 2));
            var sleeper = b.Board.At(2);
            Equal(true, sleeper.IsSleeping);
            Guess(b, "top");
            var order = Enumerable.Range(0, 3).OrderByDescending(i => b.ScryFor(0).Cards[i].CardId).ToArray();
            Equal(false, b.FinishScry(0, false, 0, 0, 1));
            Equal((1, 3, 0), (p.Hand.Count, p.DeckCount, sleeper.CurrentArmor));
            Equal(true, b.FinishScry(0, false, order));
            Equal(false, b.FinishScry(0, false, order));
            Equal("spell,c,b", string.Join(",", p.Hand.Select(c => c.Card.CardId)));
            Equal("a", p.PeekTop(1).Single().Card.CardId);
            Equal((2, 0, 1), (sleeper.CurrentArmor, b.Board.At(48).CurrentArmor, b.Hero(0).Digestion));
            Equal(true, b.LastResult.Events.Where(e => e.Kind == BattleEventType.Triggered)
                .Select(e => e.SourceId).SequenceEqual(new[] { b.Board.At(0).Id, b.Board.At(1).Id, sleeper.Id }));
        });

        Test("卡牌应验", "可放弃封禁，临时金镑叠加超上限、优先支付、交接清零", () =>
        {
            foreach (bool seal in new[] { false, true })
            {
                var b = Start(new[] { "clubReceptionist", "clubReceptionist" });
                var p = b.Player(0);
                Guess(b, "hand");
                Equal(true, b.FinishScry(0, seal));
                Equal(seal ? 1 : 0, b.Player(1).Hand.Count(c => c.IsSealed));
                Equal((12, 10, 2), (p.Gold, p.MaxGold, p.TemporaryGold));
                Accept(b, PlayFromHand(p.Hand[1]));
                Equal((11, 1), (p.Gold, p.TemporaryGold));
                Equal(true, b.BeginTurn(1, 2));
                Equal((10, 0, 0), (p.Gold, p.TemporaryGold, p.PendingGold));
                Equal(true, b.BeginTurn(0, 3));
                Equal(10, p.Gold);
            }
        });

        Test("梦境应验", "预测命中即时抽牌和加甲，临时金镑等己方回合回满再加，双方镜像同步", () =>
        {
            var allies = new[] { "clubReceptionist", "fateReader", "mysticEnthusiast" };
            var b = Start(allies, gold: 1);
            var p = b.Player(0);
            Accept(b, BattleAction.Dream(0, b.Hero(0).Id, "dream", CardType.Event));
            Equal(true, b.BeginTurn(1, 2));
            Equal((0, 2, 0), (p.PendingGold, p.Hand.Count, b.Board.At(2).CurrentArmor));
            var result = Accept(b, PlayFromHand(b.Player(1).Hand[1]));
            var fact = result.Events.Single(e => e.Kind == BattleEventType.TemporaryGold);
            Equal((0, 1, b.Board.At(0).Id), (fact.PlayerId, fact.Gold, fact.SourceId));
            Equal(0, result.Events.Single(e => e.Kind == BattleEventType.Drawn).PlayerId);
            Equal((3, 2, 2), (p.Hand.Count, b.Board.At(2).CurrentArmor, b.Hero(0).Digestion));
            Equal((1, 0, 1), (p.Gold, p.TemporaryGold, p.PendingGold));
            Equal((1, 0, 0), (b.Player(1).Hand.Count, b.Player(1).Gold, b.Board.At(48).CurrentArmor));
            void CheckMirrors()
            {
                foreach (int viewer in new[] { 0, 1 })
                {
                    var mirror = Start(allies, gold: 1);
                    BattleSnapshot.Capture(b, viewer).Apply(mirror, viewer);
                    var copy = mirror.Player(0);
                    Equal((p.Gold, p.TemporaryGold, p.PendingGold), (copy.Gold, copy.TemporaryGold, copy.PendingGold));
                    Equal(viewer == 0 ? p.Hand.Last().Id : 0, copy.Hand.Last().Id);
                }
            }
            CheckMirrors();
            Equal(true, b.BeginTurn(0, 3));
            Equal((3, 2, 1, 0), (p.Gold, p.MaxGold, p.TemporaryGold, p.PendingGold));
            CheckMirrors();
        });

        Test("梦境失败", "对手正常结算法术，双方均不应验", () =>
        {
            var b = Start(new[] { "clubReceptionist" });
            Accept(b, BattleAction.Dream(0, b.Hero(0).Id, "dream", CardType.Unit));
            Equal(true, b.BeginTurn(1, 2));
            Accept(b, PlayFromHand(b.Player(1).Hand[1]));
            Equal((2, 0, 0), (b.Player(1).Hand.Count, b.Player(0).PendingGold, b.Board.At(48).CurrentArmor));
        });

        Test("应验时机", "普通抽牌、猜错、未猜超时均不触发，猜对未确认超时仅触发一次", () =>
        {
            foreach (bool? correct in new bool?[] { true, false, null })
            {
                var b = Start(new[] { "mysticEnthusiast" });
                Accept(b, PlayFromHand(b.Player(0).Hand[1]));
                if (correct.HasValue)
                    Guess(b, "hand", correct.Value);
                else
                    Accept(b, BattleAction.Activate(0, b.Hero(0).Id, "hand"));
                Equal(0, b.Board.At(0).CurrentArmor);
                Equal(true, b.ExpireTurn());
                Equal(correct == true ? 2 : 0, b.Board.At(0).CurrentArmor);
            }
        });

        Test("应验抽牌", "满手弃置，空库疲劳致死时后续应验停止", () =>
        {
            var full = Start(new[] { "fateReader" }, limit: 2);
            Guess(full, "hand");
            Equal(true, full.FinishScry(0));
            Equal((2, 2, 1), (full.Player(0).Hand.Count, full.Player(0).DeckCount, full.Player(0).DiscardCount));
            Equal("a", full.LastResult.Events.Single(e => e.Kind == BattleEventType.HandFull).Overflow.Single().Card.CardId);
            foreach (bool timeout in new[] { false, true })
            {
                var empty = Start(new[] { "fateReader", "mysticEnthusiast" }, empty: true);
                empty.Hero(0).LoseHealth(29);
                Guess(empty, "hand");
                Equal(true, timeout ? empty.ExpireTurn() : empty.FinishScry(0));
                Equal((true, 1, 1), (empty.IsFinished, empty.WinnerId, empty.TurnNumber));
                Equal((1, 0), (empty.Player(0).Fatigue, empty.Board.At(1).CurrentArmor));
            }
        });
    }
}
