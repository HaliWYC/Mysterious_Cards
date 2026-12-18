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
    private static void RunSeerExpansionTests()
    {
        AbilityDefinition Reading(string id, EffectType type, RevelationEffect option) =>
            new(id, 1, AbilityTrigger.Activate, new[] { Owner }, new[] { new EffectDefinition(type, 3) },
                new ResourceCost(0, 1), revelation: option);
        var seer = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 0, new[]
        {
            Reading("read", EffectType.ReadHand, RevelationEffect.Retry),
            Reading("top", EffectType.Scry, RevelationEffect.Preserve),
            Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2))
        }, cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));
        CardDefinition Spell(string id, int gold, int spirit, EffectType type, int amount,
            RevelationEffect option = RevelationEffect.None) =>
            new(id, new[] { new AbilityDefinition(id, 1, AbilityTrigger.Unseal, new[] { Owner },
                new[] { new EffectDefinition(type, amount) }, revelation: option) },
                baseCost: new ResourceCost(gold, spirit));
        var cards = new CardDefinition[]
        {
            Spell("crystal", 2, 0, EffectType.GainRevelation, 1),
            Spell("dowsing", 1, 1, EffectType.Discover, 3, RevelationEffect.Draw),
            Spell("gold", 0, 1, EffectType.PredictGold, 1, RevelationEffect.DivineGold),
            Spell("coin", 0, 0, EffectType.TemporaryGold, 1),
            new CardDefinition("fire", new[] { Auto("ignite", AbilityTrigger.Unseal, Cell,
                new EffectDefinition(EffectType.Fire, 2, duration: 2, radius: 1)) }, baseCost: new(2, 0)),
            Unit("interpreter", abilities: new[] { Auto("protect", AbilityTrigger.Passive, Self,
                new EffectDefinition(EffectType.ProtectDivination, 0)) }),
            Unit("a"), Unit("b"), Unit("c"), Unit("d"), Unit("e")
        }.Concat(FulfillmentUnits()).ToArray();

        BattleRules Game(string hand, string deck = "a b c d e", string theirs = null, string ally = null)
        {
            var b = new BattleRules(cards);
            b.SpawnReserveHero(0, seer);
            b.SpawnReserveHero(1, seer);
            if (ally != null)
                b.Spawn(ally, 0, 2);
            var opening = hand.Split(' ');
            var opponent = theirs?.Split(' ') ?? Enumerable.Repeat("a", opening.Length);
            b.PrepareDecks(opening.Concat(deck.Split(' ', StringSplitOptions.RemoveEmptyEntries)), opponent,
                new DeckRules(opening.Length, 0, 10, false, 0, 10, 10, false, false), 157);
            Equal(true, b.BeginTurn(0, 1));
            return b;
        }
        BattleAction Play(BattleRules b, string name, bool reveal = false, int parity = -1)
        {
            var action = PlayFromHand(b.Player(b.CurrentPlayer).Hand.First(c => c.Card.CardId == name));
            action.UseRevelation = reveal;
            action.Parity = parity;
            return action;
        }
        BattleAction Read(BattleRules b, string id)
        {
            var action = BattleAction.Activate(0, b.Hero(0).Id, id);
            action.UseRevelation = true;
            return action;
        }
        void Next(BattleRules b) => Equal(true, b.BeginTurn(1 - b.CurrentPlayer, b.TurnNumber + 1));

        Test("启示点", "开局为零，不自动增长，吊坠最多积攒三点。无关键字或点数不足时拒绝，不扣费用", () =>
        {
            var b = Game("crystal crystal crystal crystal gold");
            var p = b.Player(0);
            Equal((0, 3), (p.Revelation, p.MaxRevelation));
            Reject(b, Read(b, "read"), FailureReason.NotEnoughRevelation);
            Reject(b, Play(b, "gold", true, 0), FailureReason.NotEnoughRevelation);
            for (int i = 0; i < 3; i++)
                Accept(b, Play(b, "crystal"));
            Reject(b, Play(b, "crystal", true), FailureReason.InvalidTarget);
            var dream = BattleAction.Dream(0, b.Hero(0).Id, "dream", CardType.Event);
            dream.UseRevelation = true;
            Reject(b, dream, FailureReason.InvalidTarget);
            Accept(b, Play(b, "crystal"));
            Equal((2, 3, 0), (p.Gold, p.Revelation, b.Player(1).Revelation));
            Next(b);
            Next(b);
            Equal(3, p.Revelation);
        });

        Test("卡牌占卜启示", "首错禁用原选项，同一组三张再猜。镜像恢复选择，不泄露给对手，只结算一次", () =>
        {
            var b = Game("crystal", ally: "mysticEnthusiast");
            Accept(b, Play(b, "crystal"));
            var first = Accept(b, Read(b, "read")).Events.Single(e => e.Kind == BattleEventType.ScryStarted);
            Equal((0, b.Hero(0).Id, "read", true), (first.PlayerId, first.SourceId, first.EntryId, first.UsedRevelation));
            var view = b.ScryFor(0);
            int right = Array.FindIndex(view.Cards.ToArray(), c => c.CardId == "a");
            int wrong = (right + 1) % 3;
            Equal(true, b.GuessScry(0, wrong));
            Equal(false, b.LastResult.Events.Any(e => e.Kind is BattleEventType.ScryCorrect or BattleEventType.ScryFailed));
            Equal((true, wrong, null, 0, 0, 9), (view.Revealed, view.RejectedIndex, view.Correct,
                b.Hero(0).ConsecutiveFailures, b.Hero(0).ScryCooldown("read"), b.Player(0).Spirituality));
            Equal(false, b.GuessScry(0, wrong));
            Equal(false, b.FinishScry(0));
            var mirror = Game("crystal");
            BattleSnapshot.Capture(b, 0).Apply(mirror, 0);
            Equal(wrong, mirror.ScryFor(0).RejectedIndex);
            Equal(null, BattleSnapshot.Capture(b, 1).Scry);
            Equal(true, b.GuessScry(0, right));
            Equal((true, 1, 2, 0), (view.Correct.Value, view.DigestionDelta, view.Cooldown, b.Player(0).Revelation));
            Equal(true, b.FinishScry(0, true));
            var hit = b.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryCorrect);
            Equal((first.SourceId, "read", true, 1), (hit.SourceId, hit.EntryId, hit.UsedRevelation, hit.Amount));
            Equal((2, true), (b.Board.At(2).CurrentArmor, b.Player(1).Hand.Single().IsSealed));
        });

        Test("启示再猜超时", "二次猜错与未再猜超时都只记一次失败，不开始第三次猜测", () =>
        {
            foreach (bool timeout in new[] { true, false })
            {
                var b = Game("crystal");
                Accept(b, Play(b, "crystal"));
                Accept(b, Read(b, "read"));
                var view = b.ScryFor(0);
                var wrong = Enumerable.Range(0, 3).Where(i => view.Cards[i].CardId != "a").ToArray();
                Equal(true, b.GuessScry(0, wrong[0]));
                if (timeout)
                    Equal(true, b.ExpireTurn());
                else
                {
                    Equal(true, b.GuessScry(0, wrong[1]));
                    Equal(false, b.GuessScry(0, 3 - wrong.Sum()));
                    Equal(true, b.FinishScry(0));
                }
                Equal((1, 3, false), (b.Hero(0).ConsecutiveFailures, b.Hero(0).ScryCooldown("read"), b.HasPendingScry));
                var miss = b.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryFailed);
                Equal((0, "read", true, 0), (miss.PlayerId, miss.EntryId, miss.UsedRevelation, miss.Amount));
            }
        });

        Test("灵摆启示与解梦人", "启示仅免洗牌，解梦人落地即免全部失败惩罚且清空连败，失败冷却照常", () =>
        {
            foreach (bool protectedByAlly in new[] { false, true })
            {
                var b = Game("crystal interpreter");
                var hero = b.Hero(0);
                var p = b.Player(0);
                hero.ResolveScry("other", true, 1);
                hero.ResolveScry("other", false, 1);
                var deck = p.PeekTop(5);
                if (protectedByAlly)
                    Accept(b, PlayFromHand(p.Hand[1], Front(0)));
                else
                    Accept(b, Play(b, "crystal"));
                var action = Read(b, "top");
                action.UseRevelation = !protectedByAlly;
                Accept(b, action);
                var view = b.ScryFor(0);
                Equal(true, b.GuessScry(0, Array.FindIndex(view.Cards.ToArray(), c => c.CardId != "a")));
                Equal((protectedByAlly, 2, protectedByAlly ? 1 : 0, protectedByAlly ? 0 : 2),
                    (view.Protected, view.Cooldown, hero.Digestion, hero.ConsecutiveFailures));
                Equal(true, b.FinishScry(0));
                var miss = b.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryFailed);
                Equal(("top", !protectedByAlly, view.DigestionDelta), (miss.EntryId, miss.UsedRevelation, miss.Amount));
                Equal(protectedByAlly, b.LastResult.Events.Any(e => e.Kind == BattleEventType.DivinationProtected &&
                    e.SourceId == miss.SourceId && e.TargetId == b.Board.At(Front(0)).Id));
                Equal(true, deck.SequenceEqual(p.PeekTop(5)));
            }
        });

        Test("梦境失败保护", "解梦人在场，梦境猜错不会让己方下一张同类型牌被反制", () =>
        {
            var b = Game("gold", theirs: "a", ally: "interpreter");
            Accept(b, BattleAction.Dream(0, b.Hero(0).Id, "dream", CardType.Event));
            Next(b);
            var result = Accept(b, PlayFromHand(b.Player(1).Hand[0], Front(1)));
            Equal(true, result.Events.Any(e => e.Kind == BattleEventType.DivinationProtected));
            Equal(0, b.Player(0).CounterCount(CardType.Event));
        });

        Test("卜杖寻物", "三选一提顶，启示精确抽取原副本。候选对方不可见，未选牌相对顺序不变", () =>
        {
            foreach (bool reveal in new[] { false, true })
            {
                var b = Game("dowsing crystal");
                var p = b.Player(0);
                if (reveal)
                    Accept(b, Play(b, "crystal"));
                var deck = p.PeekTop(5);
                var cast = Accept(b, Play(b, "dowsing", reveal));
                Equal(reveal, cast.Events.Single(e => e.Kind == BattleEventType.Played).UsedRevelation);
                Equal(false, cast.Events.Any(e => e.Kind == BattleEventType.ScryStarted));
                var view = b.ScryFor(0);
                Equal((true, 3, 9, reveal ? 7 : 9), (view.IsDiscovery, view.Cards.Count, p.Spirituality, p.Gold));
                Equal(true, deck.SequenceEqual(p.PeekTop(5)));
                Equal(false, b.GuessScry(1, 0));
                Equal(false, b.GuessScry(0, 3));
                Equal(false, b.FinishScry(0));
                var mirror = Game("dowsing crystal");
                BattleSnapshot.Capture(b, 0).Apply(mirror, 0);
                Equal((true, reveal), (mirror.ScryFor(0).IsDiscovery, mirror.ScryFor(0).Revealed));
                Equal(null, BattleSnapshot.Capture(b, 1).Scry);
                var card = deck.Single(c => c.Card == view.Cards[1]);
                Equal(true, b.GuessScry(0, 1));
                Equal(false, b.HasPendingScry);
                Equal(card, reveal ? p.Hand.Single() : p.PeekTop(1).Single());
                Equal(true, deck.Where(c => c != card).SequenceEqual(p.PeekTop(5).Skip(reveal ? 0 : 1)));
                Equal(reveal, b.LastResult.Events.Any(e => e.Kind == BattleEventType.Drawn));
            }
        });

        Test("卜杖寻物边界", "空库拒绝，不足三张展示全部，超时自动取首项，启示被反制仍付费用且不亮牌", () =>
        {
            var b = Game("dowsing", "");
            Reject(b, Play(b, "dowsing"), FailureReason.EmptyDeck);
            b = Game("dowsing crystal", "b b");
            Accept(b, Play(b, "crystal"));
            Accept(b, Play(b, "dowsing", true));
            Equal(2, b.ScryFor(0).Cards.Count);
            Equal(true, b.ExpireTurn());
            Equal((1, 1), (b.Player(0).Hand.Count, b.Player(0).DeckCount));
            b = Game("dowsing crystal");
            var player = b.Player(0);
            Accept(b, Play(b, "crystal"));
            player.AddCounter(CardType.Event);
            Accept(b, Play(b, "dowsing", true));
            Equal((false, 0, 0, 9, 7), (b.HasPendingScry, player.Revelation, player.Hand.Count, player.Spirituality, player.Gold));
        });

        Test("金镑占卜公开提醒", "双方多张分别记启示，换手重连只发数量、不泄露奇偶，结算保留每次来源", () =>
        {
            BattleRules Forecasts(int firstParity)
            {
                var game = Game("crystal gold gold", theirs: "gold a a");
                Accept(game, Play(game, "crystal"));
                var cast = Accept(game, Play(game, "gold", true, firstParity));
                var start = cast.Events.Single(e => e.Kind == BattleEventType.GoldStarted);
                Equal((true, 0), (start.UsedRevelation, start.PlayerId));
                Accept(game, Play(game, "gold", parity: 1 - firstParity));
                Next(game);
                Accept(game, Play(game, "gold", parity: 1));
                return game;
            }
            var b = Forecasts(0);
            var json = new JsonSerializerOptions { IncludeFields = true };
            string Wire(BattleRules match) => JsonSerializer.Serialize(BattleSnapshot.Capture(match, 1), json);
            Equal(Wire(b), Wire(Forecasts(1)));
            var mirror = Game("a");
            JsonSerializer.Deserialize<BattleSnapshot>(Wire(b), json).Apply(mirror, 1);
            Equal((2, 1), mirror.PendingGoldForecasts(0));
            Equal((1, 0), mirror.PendingGoldForecasts(1));
            Next(b);
            BattleSnapshot.Capture(b, 1).Apply(mirror, 1);
            Equal((0, 0), mirror.PendingGoldForecasts(0));
            Equal((1, 0), mirror.PendingGoldForecasts(1));
            var hit = mirror.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldCorrect);
            var miss = mirror.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldFailed);
            Equal((true, false, true), (hit.UsedRevelation, miss.UsedRevelation, hit.SourceId != miss.SourceId));
        });

        Test("被反制的金镑占卜", "已消耗的启示可见，但不显示发动提醒或设置待结算预测", () =>
        {
            var b = Game("crystal gold");
            Accept(b, Play(b, "crystal"));
            b.Player(0).AddCounter(CardType.Event);
            var cast = Accept(b, Play(b, "gold", true, 0));
            Equal(true, cast.Events.Single(e => e.Kind == BattleEventType.Played).UsedRevelation);
            Equal(false, cast.Events.Any(e => e.Kind == BattleEventType.GoldStarted));
            Equal((0, 0), b.PendingGoldForecasts(0));
        });

        Test("金镑占卜", "按临时金镑清除前余额判定，命中获得护甲、消化与应验，启示抽一张，先选敌方再行动", () =>
        {
            var b = Game("gold crystal a", theirs: "coin a a", ally: "mysticEnthusiast");
            var p = b.Player(0);
            var hero = b.Hero(0);
            var enemy = b.Hero(1);
            Accept(b, Play(b, "crystal"));
            Reject(b, Play(b, "gold", true, 2), FailureReason.InvalidTarget);
            Reject(b, Play(b, "a", false, 0), FailureReason.InvalidTarget);
            var intent = Play(b, "gold", true);
            Equal(true, b.Preview(intent).Success);
            Equal(false, b.Execute(intent).Success);
            Equal((1, 10, 2), (p.Revelation, p.Spirituality, p.Hand.Count));
            intent.Parity = 1;
            var result = Accept(b, intent);
            int id = result.Events.Single(e => e.Kind == BattleEventType.Played).SourceId;
            Equal((0, 9), (p.Revelation, p.Spirituality));
            Next(b);
            Accept(b, Play(b, "coin"));
            Equal((11, 0, 1), (b.Player(1).Gold, b.PendingGoldTargets, p.Hand.Count));
            Next(b);
            Equal((10, 2, 2, 2, 2, 2), (b.Player(1).Gold, hero.Digestion, hero.CurrentArmor,
                b.Board.At(2).CurrentArmor, b.PendingGoldDamage, p.Hand.Count));
            Equal(true, b.LastResult.Events.Any(e => e.Kind == BattleEventType.GoldCorrect && e.Amount == 1));
            Equal(false, b.BeginTurn(1, 4));
            Reject(b, PlayFromHand(p.Hand[0], Front(0)), FailureReason.Busy);
            Reject(b, BattleAction.GoldTarget(0, hero.Id), FailureReason.NeedEnemy);
            var target = BattleAction.GoldTarget(0, enemy.Id);
            var mirror = Game("a");
            BattleSnapshot.Capture(b, 0).Apply(mirror, 0);
            Equal((1, 2, true), (mirror.PendingGoldTargets, mirror.PendingGoldDamage, mirror.Preview(target).Success));
            var hit = Accept(b, target);
            Equal(id, hit.Events.Single(e => e.Kind == BattleEventType.Damage).SourceId);
            Equal((28, false), (enemy.CurrentHealth, b.HasPendingGoldTarget));
            Reject(b, target, FailureReason.InvalidTarget);
            Accept(b, PlayFromHand(p.Hand[0], Front(0)));
        });

        Test("金镑占卜与火焰", "一对一错各结算一次，应验护甲先于回合开始的火伤生效", () =>
        {
            var b = Game("gold gold", theirs: "fire a", ally: "mysticEnthusiast");
            Accept(b, Play(b, "gold", parity: 0));
            Accept(b, Play(b, "gold", parity: 1));
            Next(b);
            Accept(b, PlayFromHand(b.Player(1).Hand[0], 2));
            Next(b);
            var events = b.LastResult.Events;
            Equal(1, events.Count(e => e.Kind == BattleEventType.GoldCorrect));
            Equal(1, events.Count(e => e.Kind == BattleEventType.GoldFailed));
            Equal((9, 1, 3, 0), (b.Player(0).Gold, b.PendingGoldTargets,
                b.Board.At(2).CurrentHealth, b.Board.At(2).CurrentArmor));
        });

        Test("金镑占卜失误", "失败只扣当回合可用金镑，启示或解梦人均免罚，不触发应验和抽牌", () =>
        {
            foreach (var protection in new[] { "none", "revelation", "interpreter" })
            {
                var b = Game("gold crystal", ally: protection == "interpreter" ? "interpreter" : "mysticEnthusiast");
                bool reveal = protection == "revelation";
                if (reveal)
                    Accept(b, Play(b, "crystal"));
                Accept(b, Play(b, "gold", reveal, 1));
                Next(b);
                Next(b);
                Equal(reveal, b.LastResult.Events.Single(e => e.Kind == BattleEventType.GoldFailed).UsedRevelation);
                Equal((protection == "none" ? 9 : 10, 10, 5, 0, 1, 0),
                    (b.Player(0).Gold, b.Player(0).MaxGold, b.Player(0).DeckCount, b.PendingGoldTargets,
                        b.Hero(0).Digestion, b.Board.At(2).CurrentArmor));
                Next(b);
                Next(b);
                Equal(10, b.Player(0).Gold);
            }
        });

        Test("金镑占卜并行", "双方都可预测，多次命中逐个选敌，护罩单次有效，超时优先英雄，隐匿不可指定", () =>
        {
            var b = Game("gold gold gold", theirs: "a gold a");
            Accept(b, Play(b, "gold", parity: 0));
            Accept(b, Play(b, "gold", parity: 0));
            Accept(b, Play(b, "gold", parity: 0));
            Next(b);
            Accept(b, PlayFromHand(b.Player(1).Hand[0], Front(1)));
            Accept(b, Play(b, "gold", parity: 0));
            var unit = b.Board.At(Front(1));
            unit.GrantShield();
            Next(b);
            Equal((3, 6), (b.PendingGoldTargets, b.Hero(0).CurrentArmor));
            var strike = BattleAction.GoldTarget(0, unit.Id);
            Accept(b, strike);
            Equal((false, 10, 2), (unit.HasShield, unit.CurrentHealth, b.PendingGoldTargets));
            Accept(b, strike);
            unit.GrantStealth(2);
            Reject(b, strike, FailureReason.Stealthed);
            Equal(true, b.ExpireTurn());
            Equal((8, 28, 1, 1), (unit.CurrentHealth, b.Hero(1).CurrentHealth, b.CurrentPlayer, b.PendingGoldTargets));
            Accept(b, BattleAction.GoldTarget(1, b.Hero(0).Id));
            Equal((4, false), (b.Hero(0).CurrentArmor, b.HasPendingGoldTarget));
        });

        Test("占卜结算队列", "同批结果逐条独占画面，下一条单独计时，最后一条等待双方确认", () =>
        {
            var b = Game("crystal gold gold gold");
            var feed = new DivinationNotices();
            Accept(b, Play(b, "crystal"));
            Accept(b, Play(b, "gold", true, 0));
            Accept(b, Play(b, "gold", parity: 1));
            Accept(b, Play(b, "gold", parity: 0));
            Next(b);
            feed.Sync(b);
            Equal((3, 1), (feed.Gold(1).Count, feed.Gold(1).Revealed));
            Equal(null, feed.Gold(0));
            feed.TickAlerts(1, 8);
            feed.Sync(b);
            Equal(8f, feed.Gold(1).Age);
            Next(b);
            feed.Sync(b);
            feed.Record(b.LastResult.Events);
            Equal(null, feed.Gold(1));
            Equal(3, feed.ResultCount);
            Equal((true, 1, 2), (feed.Current.Hit, feed.Current.Revealed, feed.Current.Armor));
            feed.Advance(2.9f);
            Equal((0, false), (feed.ResultIndex, feed.Waiting));
            feed.Advance(0.2f);
            Equal((1, 0f, false, 0), (feed.ResultIndex, feed.Current.Age, feed.Current.Hit, feed.Current.Revealed));
            feed.Advance(12);
            Equal((2, 0f, true, false), (feed.ResultIndex, feed.Current.Age, feed.Current.Hit, feed.Waiting));
            feed.Advance(DivinationNotices.ResultSeconds);
            Equal(true, feed.Waiting);
            feed.Advance(10);
            Equal((2, 3f), (feed.ResultIndex, feed.Current.Age));
            feed.FinishResults();
            feed.Record(Accept(b, BattleAction.GoldTarget(0, b.Hero(1).Id)).Events);
            Equal((0, 0, false), (feed.ResultCount, feed.ResultIndex, feed.Waiting));
        });

        Test("占卜提示私密与换手", "镜像看见对方已启示，不读取候选，超时受保护仍只显示一次失败", () =>
        {
            var b = Game("crystal", ally: "interpreter");
            var mirror = Game("a");
            var feed = new DivinationNotices();
            Accept(b, Play(b, "crystal"));
            Accept(b, Read(b, "read"));
            BattleSnapshot.Capture(b, 1).Apply(mirror, 1);
            feed.Sync(mirror);
            Equal(null, mirror.ScryFor(1));
            Equal(("read", 1), (feed.Reading(1).Name, feed.Reading(1).Revealed));
            Equal(true, b.ExpireTurn());
            BattleSnapshot.Capture(b, 1).Apply(mirror, 1);
            feed.Sync(mirror);
            feed.Record(mirror.LastResult.Events);
            Equal(null, feed.Reading(1));
            Equal(1, feed.ResultCount);
            var result = feed.Current;
            Equal((false, true, 1, 0), (result.Hit, result.Protected, result.Revealed, result.Fact.PlayerId));
            feed.Clear();
            Equal(0, feed.ResultCount);
        });

        Test("金镑占卜无合法目标", "对手全部隐匿仍给予奖励，不打开无法完成的选人界面", () =>
        {
            var b = Game("gold");
            Accept(b, Play(b, "gold", parity: 0));
            Next(b);
            b.Hero(1).GrantStealth(2);
            Next(b);
            Equal((false, 2, 30), (b.HasPendingGoldTarget, b.Hero(0).CurrentArmor, b.Hero(1).CurrentHealth));
            Next(b);
        });
    }
}
