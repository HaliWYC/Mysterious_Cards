using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunDreamTests()
    {
        var dream = new AbilityDefinition("dream", 3, AbilityTrigger.Activate, new[] { Owner },
            new[] { new EffectDefinition(EffectType.Dream, 2, successCooldown: 2, failureCooldown: 2) },
            new ResourceCost(0, 1));
        var pendulum = Active("pendulum", Owner, new EffectDefinition(EffectType.Scry, 3));
        var readHand = Active("readHand", Owner, new EffectDefinition(EffectType.ReadHand, 3));
        var armor = new EffectDefinition(EffectType.Armor, 2);
        var seer = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 3,
            new[] { dream, Active("brace", Self, armor), pendulum },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
            digestionInterval: 100);
        var pawn = Unit("pawn", cost: new ResourceCost(2, 1),
            abilities: new[] { Auto("enter", AbilityTrigger.Unseal, Self, armor) });
        var ward = new CardDefinition("ward", new[] { Auto("give", AbilityTrigger.Unseal, FirstAlly, armor) },
            baseCost: new ResourceCost(1, 0));
        var bolt = new CardDefinition("bolt", new[] { Auto("hit", AbilityTrigger.Unseal, Enemy, damage) },
            baseCost: new ResourceCost(1, 1));
        var draw = new CardDefinition("draw", new[]
        {
            Auto("draw", AbilityTrigger.Unseal, Owner, new EffectDefinition(EffectType.Draw, 2))
        });

        // 关闭自然抽牌、回灵和短期自然消化。前三张牌库顶牌可用于灵摆占卜。
        BattleRules Start(bool onBoard = false, int spirit = 6, UnitDefinition firstHero = null)
        {
            var b = new BattleRules(new CardDefinition[] { pawn, ward, bolt, draw },
                gold: 10, spirituality: spirit, recovery: 0);
            if (onBoard)
            {
                b.SpawnHero(0, firstHero ?? seer, 0);
                b.SpawnHero(1, seer, 1);
            }
            else
            {
                b.SpawnReserveHero(0, firstHero ?? seer);
                b.SpawnReserveHero(1, seer);
            }
            string[] cards = { "pawn", "ward", "bolt", "draw", "ward", "pawn", "pawn", "ward", "pawn", "bolt", "ward" };
            b.PrepareDecks(cards, cards, new DeckRules(8, 0, 10, false, 0, 10, 6, false, false), 42);
            Equal(true, b.BeginTurn(0, 1));
            return b;
        }

        void Next(BattleRules b) => Equal(true, b.BeginTurn(1 - b.CurrentPlayer, b.TurnNumber + 1));
        void Cycle(BattleRules b) { Next(b); Next(b); }
        HandCard Card(BattleRules b, string id) => b.Player(b.CurrentPlayer).Hand.First(h => h.Card.CardId == id);
        BattleAction Dream(BattleRules b, CardType type = CardType.Unit) =>
            BattleAction.Dream(b.CurrentPlayer, b.Hero(b.CurrentPlayer).Id, dream.EntryId, type);

        Test("起始三选一", "后手先选，不能替对方选择或提前出牌，确认后只持有所选能力且不改原定义", () =>
        {
            var options = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 0, new[] { readHand, pendulum, dream },
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));
            foreach (int first in new[] { 0, 1 })
            {
                var b = new BattleRules(new[] { ward });
                int second = 1 - first;
                b.SpawnReserveHero(0, options);
                b.SpawnReserveHero(1, options);
                string[] ids = { "ward" };
                b.PrepareDecks(ids, ids, new DeckRules(1, 0, 10, false, 0, 10, 10), 1);
                Equal(true, b.BeginTurn(first, 1));
                b.OfferStartingAbilities();
                Equal(second, b.OpeningPlayer);
                Reject(b, Dream(b), FailureReason.Busy);
                Equal(false, b.BeginTurn(second, 2));
                Equal(false, b.ChooseOpening(first, "dream"));
                Equal(false, b.ChooseOpening(second, "unknown"));
                Equal(true, b.ChooseOpening(second, "readHand"));
                Equal(first, b.OpeningPlayer);
                Equal(false, b.ChooseOpening(second, "pendulum"));
                Reject(b, PlayFromHand(Card(b, "ward")), FailureReason.Busy);
                Equal(true, b.ChooseOpening(first, "dream"));
                Equal(-1, b.OpeningPlayer);
                Equal(false, b.ChooseOpening(first, "pendulum"));
                Equal(dream, b.Hero(first).Card.Abilities.Single());
                Equal(readHand, b.Hero(second).Card.Abilities.Single());
                Equal((first, 1, 3), (b.CurrentPlayer, b.TurnNumber, options.Abilities.Count));
                Reject(b, BattleAction.Activate(first, b.Hero(first).Id, "pendulum"));
                Accept(b, Dream(b));
            }
        });

        Test("起始跳过", "单技能和无技能的英雄无需选择，另一方仍可选灵摆占卜", () =>
        {
            var single = Unit("single", abilities: new[] { dream });
            var b = Start(firstHero: single);
            b.OfferStartingAbilities();
            Equal(1, b.OpeningPlayer);
            Equal(true, b.ChooseOpening(1, "pendulum"));
            Equal(-1, b.OpeningPlayer);
            Equal(dream, b.Hero(0).Card.Abilities.Single());
            Equal(pendulum, b.Hero(1).Card.Abilities.Single());
            b = new BattleRules(Array.Empty<CardDefinition>());
            b.SpawnReserveHero(0, single);
            b.SpawnReserveHero(1, Unit("none"));
            Equal(true, b.BeginTurn(0, 1));
            b.OfferStartingAbilities();
            Equal(-1, b.OpeningPlayer);
        });

        Test("梦境消化", "奖励不超过消化上限，所选占卜晋升后保留，但不再改变小丑消化", () =>
        {
            var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8,
                new[] { Active("throw", Enemy, damage) }, digestionInterval: 100);
            var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 0, new[] { readHand, pendulum, dream },
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
                digestionLimit: 1, digestionInterval: 100, advancement: step);
            var b = Start(firstHero: hero);
            b.OfferStartingAbilities();
            Equal(true, b.ChooseOpening(1, "pendulum"));
            Equal(true, b.ChooseOpening(0, "dream"));
            Accept(b, Dream(b, CardType.Event));
            Next(b);
            Accept(b, PlayFromHand(Card(b, "ward")));
            Equal(1, b.Hero(0).Digestion);
            Next(b);
            Accept(b, BattleAction.Advance(0, b.Hero(0).Id, "throw"));
            Equal((2, 2), (b.Hero(0).Card.Abilities.Count, b.Hero(0).ScryCooldown("dream")));
            Cycle(b);
            Cycle(b);
            Accept(b, Dream(b, CardType.Event));
            Next(b);
            Accept(b, PlayFromHand(Card(b, "ward")));
            Equal((0, 2), (b.Hero(0).Digestion, b.Player(1).Removed.Count));
        });

        Test("梦境校验", "只能预测已支持的卡牌类型，缺灵或已移动、普攻、释放能力、进退场均不可入梦", () =>
        {
            var b = Start(true);
            Reject(b, Dream(b, CardType.Item));
            Reject(b, Dream(b, (CardType)99));
            Reject(b, BattleAction.Dream(0, b.Hero(0).Id, "pendulum", CardType.Event));
            Equal((6, false), (b.Player(0).Spirituality, b.Hero(0).IsDreaming));
            var empty = Start(spirit: 0);
            Reject(empty, Dream(empty), FailureReason.Spirituality);
            foreach (var act in new Func<BattleRules, BattleAction>[]
            {
                game => BattleAction.Move(0, game.Hero(0).Id, 7),
                game => Hit(game, 0, 1),
                game => Cast(game, 0, "brace"),
                game => BattleAction.Withdraw(0, game.Hero(0).Id)
            })
            {
                b = Start(true);
                Accept(b, act(b));
                Reject(b, Dream(b));
            }
            b = Start();
            Accept(b, BattleAction.Return(0, b.Hero(0).Id, 0));
            Reject(b, Dream(b));
            b = Start();
            Accept(b, BattleAction.Activate(0, b.Hero(0).Id, "pendulum"));
            Equal(true, b.GuessScry(0, 0));
            Equal(true, b.ScryFor(0).Correct == true ? b.FinishScry(0, false, 0, 1, 2) : b.FinishScry(0));
            Reject(b, Dream(b));
        });

        Test("梦境休眠", "预览不付费，确认后仅英雄休眠，己方出牌与对方攻击不结算预测", () =>
        {
            var b = Start(true);
            var hero = b.Hero(0);
            Equal(FailureReason.None, b.PreviewAbility(hero, dream));
            Equal(true, b.Preview(Dream(b)).Success);
            Equal((false, 6), (hero.IsDreaming, b.Player(0).Spirituality));
            var result = Accept(b, Dream(b));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.DreamStarted));
            Equal((true, true, 5, false), (hero.IsDreaming, hero.IsSleeping, b.Player(0).Spirituality, b.HasPendingScry));
            Equal((CardType?)CardType.Unit, hero.PendingPrediction);
            Equal((UnitActions.None, UnitActions.None), b.ActionsAt(0));
            Reject(b, BattleAction.Move(0, hero.Id, 7));
            Reject(b, Cast(b, 0, "brace"));
            Reject(b, Hit(b, 0, 1));
            Reject(b, Dream(b));
            Accept(b, PlayFromHand(Card(b, "pawn"), Front(0)));
            Equal(2, b.Board.At(Front(0)).CurrentArmor);
            Next(b);
            Accept(b, Hit(b, 1, 0));
            Equal((28, 30), (hero.CurrentHealth, b.Hero(1).CurrentHealth));
            Equal((CardType?)CardType.Unit, hero.PendingPrediction);
        });

        Test("单位反制", "只反制第一张合法出牌，照付双费用，移除准确副本，无入场、启封或弃牌", () =>
        {
            var b = Start();
            var hero = b.Hero(0);
            Accept(b, Dream(b));
            Next(b);
            var player = b.Player(1);
            var copy = player.Hand.Last(c => c.Card == pawn);
            Reject(b, PlayFromHand(copy, 0), FailureReason.WrongRow);
            var play = PlayFromHand(copy, Front(1));
            Equal(true, b.Preview(play).Success);
            Equal((CardType?)CardType.Unit, hero.PendingPrediction);
            Equal(0, player.Removed.Count);
            var result = Accept(b, play);
            var evt = result.Events.Single(e => e.Kind == BattleEventType.Countered);
            Equal(result.Events.Single(e => e.Kind == BattleEventType.Played).SourceId, evt.SourceId);
            Equal(copy.Id, b.GetCard(evt.SourceId).SourceHandId);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.DreamCorrect));
            Equal(false, result.Events.Any(e => e.Kind is BattleEventType.Entered or BattleEventType.Triggered));
            Equal((8, 5, 7, 0), (player.Gold, player.Spirituality, player.Hand.Count, player.DiscardCount));
            Equal(copy, player.Removed.Single());
            Equal(null, b.Board.At(Front(1)));
            Reject(b, play, FailureReason.NotInHand);
            Equal((true, 0, 2), (hero.IsDreaming, hero.ScryCooldown("dream"), hero.Digestion));
            Equal(null, hero.PendingPrediction);
            Accept(b, PlayFromHand(Card(b, "pawn"), Front(1)));
            Equal(2, b.Board.At(Front(1)).CurrentArmor);
            Next(b);
            Equal((false, false, 2), (hero.IsDreaming, hero.IsSleeping, hero.ScryCooldown("dream")));
            Reject(b, Dream(b), FailureReason.ScryCooldown);
            Cycle(b);
            Equal(1, hero.ScryCooldown("dream"));
            Cycle(b);
            Equal(0, hero.ScryCooldown("dream"));
            Accept(b, Dream(b));
        });

        Test("法术反制", "无效选取不消耗预测，命中后定向法术与自动抽牌均不执行", () =>
        {
            foreach (var id in new[] { "bolt", "draw" })
            {
                var b = Start(true);
                var hero = b.Hero(0);
                Accept(b, Dream(b, CardType.Event));
                Next(b);
                Reject(b, PlayEvent(Card(b, "bolt"), b.Hero(1)));
                var copy = Card(b, id);
                var result = Accept(b, id == "bolt" ? PlayEvent(copy, hero) : PlayFromHand(copy));
                Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Countered));
                Equal(false, result.Events.Any(e => e.Kind is BattleEventType.Damage or BattleEventType.Triggered or BattleEventType.Drawn));
                Equal((30, 2), (hero.CurrentHealth, hero.Digestion));
                Equal((7, 3, 0), (b.Player(1).Hand.Count, b.Player(1).DeckCount, b.Player(1).DiscardCount));
                Equal(copy, b.Player(1).Removed.Single());
            }
        });

        Test("延迟应验", "对手空过仍按时苏醒，预测保留至实际出牌，未结算前不能覆盖", () =>
        {
            var b = Start();
            var hero = b.Hero(0);
            Accept(b, Dream(b));
            Cycle(b);
            Equal((false, 2), (hero.IsSleeping, hero.ScryCooldown("dream")));
            Cycle(b);
            Cycle(b);
            Equal(0, hero.ScryCooldown("dream"));
            Reject(b, Dream(b, CardType.Event));
            Equal((CardType?)CardType.Unit, hero.PendingPrediction);
            Next(b);
            Accept(b, PlayFromHand(Card(b, "pawn"), Front(1)));
            Equal((2, 0), (hero.Digestion, hero.ScryCooldown("dream")));
            Equal(null, hero.PendingPrediction);
            Next(b);
            Accept(b, Dream(b, CardType.Event));
        });

        Test("梦境连错", "猜错不扣消化，下一张预测类型的己方牌才会被反制，同类惩罚逐张结算", () =>
        {
            var b = Start();
            var hero = b.Hero(0);
            var p = b.Player(0);
            Accept(b, Dream(b, CardType.Event));
            Next(b);
            Accept(b, PlayFromHand(Card(b, "ward")));
            Equal(2, hero.Digestion);
            for (int count = 1; count <= 2; count++)
            {
                Next(b);
                Cycle(b);
                Cycle(b);
                Accept(b, Dream(b));
                Next(b);
                var outcome = Accept(b, PlayFromHand(Card(b, "ward")));
                Equal(1, outcome.Events.Count(e => e.Kind == BattleEventType.DreamFailed));
                Equal((count * 2, 2), (b.Hero(1).CurrentArmor, hero.Digestion));
                Equal(count, p.CounterCount(CardType.Unit));
            }
            Next(b);
            Equal(2, hero.ScryCooldown("dream"));
            Accept(b, PlayFromHand(Card(b, "ward")));
            Equal((2, 2), (hero.CurrentArmor, p.CounterCount(CardType.Unit)));
            Reject(b, PlayFromHand(Card(b, "pawn"), 0));
            for (int i = 1; i <= 2; i++)
            {
                Accept(b, PlayFromHand(Card(b, "pawn"), Front(0)));
                Equal((i, 2 - i), (p.Removed.Count, p.CounterCount(CardType.Unit)));
                Equal(null, b.Board.At(Front(0)));
            }
            Accept(b, PlayFromHand(Card(b, "pawn"), Front(0)));
            Equal(2, b.Board.At(Front(0)).CurrentArmor);
        });

        Test("双重反制", "己方失败惩罚与对方预测同时命中，仅移除一次并结清双方判定", () =>
        {
            var b = Start();
            Accept(b, Dream(b, CardType.Event));
            Next(b);
            Accept(b, PlayFromHand(Card(b, "pawn"), Front(1)));
            Accept(b, Dream(b, CardType.Event));
            Next(b);
            var result = Accept(b, PlayFromHand(Card(b, "ward")));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Countered));
            Equal((1, 0, 0), (b.Player(0).Removed.Count, b.Player(0).CounterCount(CardType.Event), b.Hero(0).CurrentArmor));
            Equal(2, b.Hero(1).Digestion);
            Equal(null, b.Hero(1).PendingPrediction);
        });
    }

    private static void RunCrisisTests()
    {
        const string sense = "crisisSense";
        AbilityDefinition Crisis(int chance) => Auto(sense, AbilityTrigger.Passive, Self,
            new EffectDefinition(EffectType.CrisisSense, chance, successCooldown: 2));
        var aid = new EffectDefinition(EffectType.Armor, 2);
        var attacks = new[]
        {
            Active("wound", Enemy, damage, mark),
            Active("double", Enemy, damage, mark, damage, mark),
            Active("mark", Enemy, mark),
            Active("strip", Enemy, new EffectDefinition(EffectType.RemoveArmor, 2)),
            Active("bless", Enemy, new OnceDamageEffectDefinition(0), aid),
            Active("leech", Enemy, mark, damage, new EffectDefinition(EffectType.Heal, 3))
        };

        // P2 的危机感知在牌局种子 3 下首次命中，种子 4 下先落空再命中。
        BattleRules Duel(int seed, int chance = 25)
        {
            var b = new BattleRules(Array.Empty<CardDefinition>());
            b.SpawnHero(0, Ranged(attacks), 0);
            b.SpawnHero(1, Unit("clown", armor: 2, abilities: new[] { Crisis(chance) }), 1);
            var empty = Array.Empty<string>();
            b.PrepareDecks(empty, empty, new DeckRules(0, 0, 10, false, 0, 10, 10), seed);
            Equal(true, b.BeginTurn(0, 1));
            return b;
        }

        Test("危机感知配置", "晋升获得独立被动，无法手动发动，不在晋升时提前消耗", () =>
        {
            Throws<ArgumentException>(() => Crisis(101));
            Throws<ArgumentException>(() => Active("illegal", Self, new EffectDefinition(EffectType.CrisisSense, 25)));
            var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8, new[] { Crisis(100) });
            var seer = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 3, Array.Empty<AbilityDefinition>(),
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
                digestionLimit: 1, digestionInterval: 1, advancement: step);
            var b = new BattleRules(Array.Empty<CardDefinition>());
            var hero = b.SpawnHero(0, seer, 0);
            b.SpawnHero(1, Unit("enemy"), 1);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, BattleAction.Advance(0, hero.Id, sense));
            Equal((0, 0), (hero.Uses(sense), hero.ScryCooldown(sense)));
            Reject(b, Cast(b, 0, sense));
            Accept(b, Hit(b, 0, 1));
            Equal((30, 1, 2), (hero.CurrentHealth, hero.Uses(sense), hero.ScryCooldown(sense)));
        });

        Test("整次规避", "危机感知先于护罩和护甲，命中同时免伤与免减益，冷却中护罩只挡伤害", () =>
        {
            var b = Duel(3);
            var hero = b.Hero(1);
            hero.GrantShield();
            var attack = Cast(b, 0, "wound", 1);
            Equal(true, b.Preview(attack).Success);
            var result = Accept(b, attack);
            Equal(hero.Id, result.Events.Single(e => e.Kind == BattleEventType.Evaded).SourceId);
            Equal(false, result.Events.Any(e => e.Kind is BattleEventType.Damage or BattleEventType.Added or BattleEventType.ShieldBroken));
            Equal((true, 2, 10, 0), (hero.HasShield, hero.CurrentArmor, hero.CurrentHealth, hero.Statuses.Count));
            Accept(b, attack);
            Equal((false, 2, 10, 1), (hero.HasShield, hero.CurrentArmor, hero.CurrentHealth, hero.Statuses.Count));
            Equal((1, 2), (hero.Uses(sense), hero.ScryCooldown(sense)));
            Equal(true, b.BeginTurn(1, 2));
            Equal(1, hero.ScryCooldown(sense));
            Equal(true, b.BeginTurn(0, 3));
            Equal(1, hero.ScryCooldown(sense));
            Accept(b, Hit(b, 0, 1));
            Equal(0, hero.CurrentArmor);
            Equal(true, b.BeginTurn(1, 4));
            Equal(0, hero.ScryCooldown(sense));
        });

        Test("近战规避", "普通近战和反击均在破罩前判定，规避成功不会消耗护罩", () =>
        {
            foreach (bool counter in new[] { false, true })
            {
                var b = Duel(3, 100);
                var hero = b.Hero(1);
                hero.GrantShield();
                if (counter)
                    Equal(true, b.BeginTurn(1, 2));
                var result = Accept(b, counter ? Hit(b, 1, 0) : Hit(b, 0, 1));
                Equal(hero.Id, result.Events.Single(e => e.Kind == BattleEventType.Evaded).SourceId);
                Equal(false, result.Events.Any(e => e.Kind == BattleEventType.ShieldBroken));
                Equal((true, 2, 10, 2), (hero.HasShield, hero.CurrentArmor, hero.CurrentHealth, hero.ScryCooldown(sense)));
            }
        });

        Test("分段规避", "第一击免除伤害与减益，下一击进入冷却后才破罩并施加减益", () =>
        {
            var b = Duel(3, 100);
            var hero = b.Hero(1);
            hero.GrantShield();
            var result = Accept(b, Cast(b, 0, "double", 1));
            var effects = result.Events.Select(e => e.Kind).Where(k =>
                k is BattleEventType.Evaded or BattleEventType.ShieldBroken or BattleEventType.Added);
            Equal(true, effects.SequenceEqual(new[]
                { BattleEventType.Evaded, BattleEventType.ShieldBroken, BattleEventType.Added }));
            Equal((false, 2, 10, 1), (hero.HasShield, hero.CurrentArmor, hero.CurrentHealth, hero.Statuses.Count));
        });

        Test("整次落空", "伤害与减益只掷一次，失败没有冷却，下次独立受击可触发", () =>
        {
            var b = Duel(4);
            var hero = b.Hero(1);
            hero.GrantShield();
            Accept(b, Cast(b, 0, "wound", 1));
            Equal((false, 1, 0, 0), (hero.HasShield, hero.Statuses.Count, hero.ScryCooldown(sense), hero.Uses(sense)));
            Accept(b, Hit(b, 0, 1));
            Equal((2, 1, 2), (hero.CurrentArmor, hero.Uses(sense), hero.ScryCooldown(sense)));
        });

        Test("负面效果规避", "可规避纯标记或减甲，不拦截正向效果和零伤害", () =>
        {
            foreach (string entry in new[] { "mark", "strip", "leech" })
            {
                var b = Duel(3, 100);
                var hero = b.Hero(1);
                hero.LoseHealth(5);
                Accept(b, Cast(b, 0, "bless", 1));
                Equal((4, 0), (hero.CurrentArmor, hero.Uses(sense)));
                Accept(b, Cast(b, 0, entry, 1));
                Equal((4, 0, 1), (hero.CurrentArmor, hero.Statuses.Count, hero.Uses(sense)));
                Equal(entry == "leech" ? 8 : 5, hero.CurrentHealth);
            }
        });

        Test("疲劳规避", "场外可规避疲劳，疲劳照常递增，先结算冷却再判定回合抽牌", () =>
        {
            var b = new BattleRules(Array.Empty<CardDefinition>());
            var hero = b.SpawnReserveHero(0, Unit("clown", armor: 3, abilities: new[] { Crisis(100) }));
            b.SpawnReserveHero(1, Unit("seer"));
            var empty = Array.Empty<string>();
            b.PrepareDecks(empty, empty, new DeckRules(0, 1, 10, true, 0, 10, 10), 42);
            for (int turn = 1; turn <= 5; turn++)
            {
                Equal(true, b.BeginTurn((turn - 1) % 2, turn));
                if (turn == 1)
                    Equal((10, 2), (hero.CurrentHealth, hero.ScryCooldown(sense)));
                if (turn == 3)
                    Equal((8, 1), (hero.CurrentHealth, hero.ScryCooldown(sense)));
            }
            Equal((8, 3, 2, 3), (hero.CurrentHealth, hero.CurrentArmor, hero.Uses(sense), b.Player(0).Fatigue));
            Equal(3, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Evaded).Fatigue);
        });
    }
}
