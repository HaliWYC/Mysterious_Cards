using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    // 精确指定起手牌，分别检查同名副本的身份、费用和入场顺序。
    private static BattleRules FixedHand(params CardDefinition[] cards)
    {
        var battle = new BattleRules(cards.Distinct(), capacity: 2, gold: 3, spirituality: 3, recovery: 1);
        var ids = cards.Select(c => c.CardId).ToArray();
        var rules = new DeckRules(cards.Length, 0, cards.Length, false, 1, 5, 3, shuffle: false, enforceCopyLimits: false);
        battle.PrepareDecks(ids, ids, rules, 42);
        Equal(true, battle.BeginTurn(0, 1));
        return battle;
    }

    private static BattleAction PlayFromHand(HandCard card, int cell = -1) =>
        BattleAction.Play(card.OwnerId, card.Card.CardId, cell, card.Id);

    private static void RunScryTests()
    {
        AbilityDefinition Guess(string id, EffectType type) => new(id, 3, AbilityTrigger.Activate,
            new[] { Owner }, new[] { new EffectDefinition(type, 3) }, new ResourceCost(0, 1));
        var top = Guess("pendulum", EffectType.Scry);
        var hand = Guess("readHand", EffectType.ReadHand);
        var seer = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 0, new[] { hand, top },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool));
        BattleAction Scry(UnitState hero, AbilityDefinition ability) =>
            BattleAction.Activate(hero.OwnerId, hero.Id, ability.EntryId);

        // 默认双方手中各有两张 x，牌顶三张 a、b、c。牌序固定，候选项仍由种子打乱。
        BattleRules Start(string cards = "xxabcde", int opening = 2, int seed = 42, int spirit = 10,
            int first = 0, bool onBoard = false, UnitDefinition heroCard = null, int gold = 10)
        {
            heroCard ??= seer;
            var ids = cards.Select(c => c.ToString()).ToArray();
            var battle = new BattleRules(ids.Distinct().Select(id => Unit(id)), gold: gold, spirituality: spirit, recovery: 0);
            if (onBoard)
            {
                battle.SpawnHero(0, heroCard, 0);
                battle.Spawn("a", 1, 2);
            }
            else
                battle.SpawnReserveHero(0, heroCard);
            battle.SpawnReserveHero(1, heroCard);
            battle.PrepareDecks(ids, ids, new DeckRules(opening, 0, Math.Max(1, opening), false, 0, 10, 10,
                shuffle: false, enforceCopyLimits: false), seed);
            Equal(true, battle.BeginTurn(first, 1));
            return battle;
        }

        void Next(BattleRules battle) => Equal(true, battle.BeginTurn(1 - battle.CurrentPlayer, battle.TurnNumber + 1));
        void Pass(BattleRules battle) { Next(battle); Next(battle); }

        // 只用于答案可由测试布阵唯一确定的情况。同名牌顶另以三局同种子分别猜每个位置。
        int Answer(BattleRules battle)
        {
            int side = battle.CurrentPlayer;
            var choice = battle.ScryFor(side);
            return Enumerable.Range(0, 3).Single(i => choice.ReadsHand
                ? battle.Player(1 - side).Hand.Any(c => c.Card == choice.Cards[i])
                : battle.Player(side).PeekTop(1).Single().Card == choice.Cards[i]);
        }

        void Resolve(BattleRules battle, AbilityDefinition ability, bool correct, int cooldown, int delta)
        {
            int side = battle.CurrentPlayer;
            var hero = battle.Hero(side);
            Accept(battle, Scry(hero, ability));
            Equal(true, battle.GuessScry(side, (Answer(battle) + (correct ? 0 : 1)) % 3));
            var result = battle.ScryFor(side);
            Equal(((bool?)correct, cooldown, delta), (result.Correct, result.Cooldown, result.DigestionDelta));
            Equal(cooldown, hero.ScryCooldown(ability.EntryId));
            Equal(true, correct && !result.ReadsHand ? battle.FinishScry(side, false, 0, 1, 2) : battle.FinishScry(side));
        }

        Test("占卜配置", "两种猜牌都只接受独立的三选一主动玩家槽效果", () =>
        {
            foreach (var type in new[] { EffectType.Scry, EffectType.ReadHand })
            {
                var look = new EffectDefinition(type, 3);
                Throws<ArgumentException>(() => Active("bad", Ally, look));
                Throws<ArgumentException>(() => Auto("bad", AbilityTrigger.TurnStart, Owner, look));
                Throws<ArgumentException>(() => Active("bad", Owner, look, new EffectDefinition(EffectType.Draw, 1)));
                Throws<ArgumentException>(() => Active("bad", Owner, new EffectDefinition(type, 2)));
            }
        });

        Test("占卜选择", "预览不翻牌，先扣费再私下展示，猜测前后禁止重复、取消、插入指令和转手", () =>
        {
            var battle = Start(first: 1);
            var hero = battle.Hero(1);
            var player = battle.Player(1);
            Reject(battle, Scry(battle.Hero(0), hand), FailureReason.WrongTurn);
            string before = Snapshot(battle);
            Equal(FailureReason.None, battle.PreviewAbility(hero, top));
            Equal(before, Snapshot(battle));
            Equal(null, battle.ScryFor(1));
            var result = Accept(battle, Scry(hero, top));
            Equal(true, result.Events.Select(e => e.Kind).SequenceEqual(
                new[] { BattleEventType.Activated, BattleEventType.ScryStarted }));
            Equal(("pendulum", false), (result.Events[1].EntryId, result.Events[1].UsedRevelation));
            Equal((9, 2, 5, 0, 1), (player.Spirituality, player.Hand.Count, player.DeckCount, player.Fatigue, hero.Uses("pendulum")));
            Equal(null, battle.ScryFor(0));
            Equal(null, battle.ScryFor(1).Correct);
            Reject(battle, PlayFromHand(player.Hand[0], Front(1)), FailureReason.Busy);
            Equal(false, battle.BeginTurn(0, 2));
            Equal(false, battle.FinishScry(1));
            int answer = Answer(battle);
            Equal(false, battle.GuessScry(0, answer));
            Equal(false, battle.GuessScry(1, -1));
            Equal(false, battle.GuessScry(1, 3));
            Equal(true, battle.GuessScry(1, answer));
            Equal(null, battle.ScryFor(0));
            before = Snapshot(battle);
            Reject(battle, Scry(hero, hand), FailureReason.Busy);
            Equal(false, battle.BeginTurn(0, 2));
            Equal(false, battle.GuessScry(1, answer));
            Equal(false, battle.FinishScry(0, false, 0, 1, 2));
            Equal(false, battle.FinishScry(1, true, 0, 1, 2));
            Equal(false, battle.FinishScry(1, false, 0, 1));
            Equal(false, battle.FinishScry(1, false, 1, 1, 2));
            Equal(false, battle.FinishScry(1, false, 0, 1, 3));
            Equal(before, Snapshot(battle));
            Equal(true, battle.FinishScry(1, false, 2, 1, 0));
            var correct = battle.LastResult.Events.Single(e => e.Kind == BattleEventType.ScryCorrect);
            Equal((1, "pendulum", false, 1), (correct.PlayerId, correct.EntryId, correct.UsedRevelation, correct.Amount));
            Equal(false, battle.FinishScry(1, false, 2, 1, 0));
            Equal(null, battle.ScryFor(1));
            Reject(battle, Scry(hero, hand), FailureReason.ScryUsed);
            Equal((1, 9, 0), (hero.Digestion, player.Spirituality, player.DiscardCount));
        });

        Test("猜牌顶成功", "可按展示位置提交全部六种排列，只重排三张，保留每张牌到抽入手牌的实例编号", () =>
        {
            foreach (var order in new[] { "012", "021", "102", "120", "201", "210" })
            {
                var battle = Start("abcde", opening: 0);
                var player = battle.Player(0);
                var before = player.PeekTop(5);
                Accept(battle, Scry(battle.Hero(0), top));
                var indices = order.Select(c => c - '0').ToArray();
                var shown = battle.ScryFor(0).Cards;
                var expected = indices.Select(i => before.Single(c => c.Card == shown[i])).Concat(before.Skip(3)).ToArray();
                Equal(true, battle.GuessScry(0, Answer(battle)));
                Equal(true, battle.FinishScry(0, false, indices));
                Equal(true, expected.Select(c => c.Id).SequenceEqual(player.PeekTop(5).Select(c => c.Id)));
                player.Draw(1, battle.TurnNumber);
                Equal((expected[0].Id, 1), (player.Hand.Single().Id, player.Hand.Single().DrawnTurn));
            }
        });

        Test("同名牌顶", "三张同名牌只有原牌顶实例算对，重排后能将该副本移到第三张", () =>
        {
            int hits = 0;
            for (int i = 0; i < 3; i++)
            {
                var battle = Start("aaa", opening: 0);
                var before = battle.Player(0).PeekTop(3);
                Equal(6, before.Concat(battle.Player(1).PeekTop(3)).Select(c => c.Id).Distinct().Count());
                Accept(battle, Scry(battle.Hero(0), top));
                Equal(true, battle.GuessScry(0, i));
                if (battle.ScryFor(0).Correct != true)
                    continue;

                hits++;
                Equal(true, battle.FinishScry(0, false, (i + 1) % 3, (i + 2) % 3, i));
                Equal(before[0].Id, battle.Player(0).PeekTop(3)[2].Id);
            }
            Equal(1, hits);
        });

        Test("猜牌顶失败", "全库重洗可与后半段换位，无副本增减，不能再排序或封禁", () =>
        {
            bool crossed = false;
            for (int seed = 0; seed < 8; seed++)
            {
                var battle = Start(seed: seed);
                var player = battle.Player(0);
                var before = player.PeekTop(5).Select(c => c.Id).ToArray();
                Accept(battle, Scry(battle.Hero(0), top));
                Equal(true, battle.GuessScry(0, (Answer(battle) + 1) % 3));
                Equal(false, battle.FinishScry(0, false, 0, 1, 2));
                Equal(false, battle.FinishScry(0, true));
                Equal(true, battle.FinishScry(0));
                var after = player.PeekTop(5).Select(c => c.Id).ToArray();
                Equal(true, before.OrderBy(id => id).SequenceEqual(after.OrderBy(id => id)));
                crossed |= after.Take(3).Except(before.Take(3)).Any();
                Equal((2, 0, 0), (player.Hand.Count, player.Fatigue, player.DiscardCount));
            }
            Equal(true, crossed);
        });

        Test("猜手牌", "两个干扰项都不在手中，猜对后可放弃或仅封禁被抽中的那一份，下个对方回合结束失效", () =>
        {
            foreach (bool seal in new[] { true, false })
            {
                var battle = Start("xxxabcde", opening: 3);
                var hero = battle.Hero(0);
                var enemy = battle.Player(1);
                Accept(battle, Scry(hero, hand));
                Equal(3, battle.ScryFor(0).Cards.Distinct().Count());
                Equal(true, battle.GuessScry(0, Answer(battle)));
                Equal(0, enemy.Hand.Count(c => c.IsSealed));
                Equal(false, battle.FinishScry(0, false, 0, 1, 2));
                Equal(true, battle.FinishScry(0, seal));
                Equal((1, 2), (hero.Digestion, hero.ScryCooldown(hand.EntryId)));
                Reject(battle, Scry(hero, top), FailureReason.ScryUsed);
                Next(battle);
                Equal(seal ? 1 : 0, enemy.Hand.Count(c => c.IsSealed));
                var free = enemy.Hand.First(c => !c.IsSealed);
                var other = enemy.Hand.First(c => c != free && c.IsSealed == seal);
                if (seal)
                    Reject(battle, PlayFromHand(other, Front(1)), FailureReason.Sealed);
                Accept(battle, PlayFromHand(free, Front(1)));
                Next(battle);
                Equal(false, other.IsSealed);
                Reject(battle, Scry(hero, hand), FailureReason.ScryCooldown);
                Equal(FailureReason.None, battle.PreviewAbility(hero, top));
                Next(battle);
                Accept(battle, PlayFromHand(other, Front(1) + 1));
                Next(battle);
                Equal(FailureReason.None, battle.PreviewAbility(hero, hand));
            }
        });

        Test("手牌干扰项", "随机展示一真两假，反复预览不影响结果，猜错无法封禁或改变牌序", () =>
        {
            for (int seed = 0; seed < 8; seed++)
            {
                var battle = Start("xyabcde", seed: seed, first: 1);
                var control = Start("xyabcde", seed: seed, first: 1);
                var cards = battle.Player(1).PeekTop(5).Select(c => c.Id).ToArray();
                for (int i = 0; i < 10; i++)
                    Equal(FailureReason.None, battle.PreviewAbility(battle.Hero(1), hand));
                Accept(battle, Scry(battle.Hero(1), hand));
                Accept(control, Scry(control.Hero(1), hand));
                var shown = battle.ScryFor(1).Cards.Select(c => c.CardId).ToArray();
                Equal(3, shown.Distinct().Count());
                Equal(true, shown.SequenceEqual(control.ScryFor(1).Cards.Select(c => c.CardId)));
                Equal(null, battle.ScryFor(0));
                Equal(true, battle.GuessScry(1, (Answer(battle) + 1) % 3));
                Equal(false, battle.FinishScry(1, true));
                Equal(true, battle.FinishScry(1));
                Equal(true, cards.SequenceEqual(battle.Player(1).PeekTop(5).Select(c => c.Id)));
                Equal(false, battle.Player(0).Hand.Any(c => c.IsSealed));
            }
        });

        Test("独立冷却与连败", "只计己方回合，跨能力连败逐次扣点，下限为零，成功中断连败", () =>
        {
            var battle = Start();
            var hero = battle.Hero(0);
            Resolve(battle, top, false, 2, 0);
            Next(battle);
            Equal((0, 2), (hero.Digestion, hero.ScryCooldown(top.EntryId)));
            Next(battle);
            Equal(1, hero.Digestion);
            Reject(battle, Scry(hero, top), FailureReason.ScryCooldown);
            Resolve(battle, hand, false, 3, -1);
            Equal(false, battle.Player(1).Hand.Any(c => c.IsSealed));
            Pass(battle);
            Resolve(battle, top, false, 2, 0);
            Equal((3, 0), (hero.ConsecutiveFailures, hero.Digestion));
            Pass(battle);
            Equal(false, hero.HasScryLeft);
            Reject(battle, Scry(hero, hand), FailureReason.ScryCooldown);
            Reject(battle, Scry(hero, top), FailureReason.ScryCooldown);
            Pass(battle);
            Resolve(battle, hand, true, 2, 1);
            Equal((0, 2), (hero.ConsecutiveFailures, hero.Digestion));
            Pass(battle);
            Resolve(battle, top, true, 3, 1);
            Pass(battle);
            Resolve(battle, hand, false, 3, 0);
            Equal((1, 4), (hero.ConsecutiveFailures, hero.Digestion));
            Pass(battle);
            Reject(battle, Scry(hero, top), FailureReason.ScryCooldown);
            Pass(battle);
            Equal(FailureReason.None, battle.PreviewAbility(hero, top));

            // 先积累足够进度，确认第三次失败仍会扣点，而不是只处罚第二次。
            var streak = Start();
            for (int turn = 1; turn < 6; turn++)
                Pass(streak);
            Resolve(streak, top, false, 2, 0);
            Pass(streak);
            Resolve(streak, hand, false, 3, -1);
            Pass(streak);
            Resolve(streak, top, false, 2, -1);
            Equal((3, 2), (streak.Hero(0).ConsecutiveFailures, streak.Hero(0).Digestion));
        });

        Test("被动消化", "双方场内外各自第 2、4 等己方回合增长，达到 10 后不再叠加", () =>
        {
            var battle = Start(onBoard: true);
            for (int turn = 1; turn <= 44; turn++)
            {
                if (turn > 1)
                    Next(battle);
                for (int side = 0; side < 2; side++)
                {
                    Equal(10, battle.Hero(side).DigestionLimit);
                    Equal(Math.Min(10, battle.Player(side).TurnsTaken / 2), battle.Hero(side).Digestion);
                }
            }
            Resolve(battle, hand, true, 2, 0);
            Equal(10, battle.Hero(1).Digestion);
            Equal(0, battle.Board.At(2).Digestion);
        });

        Test("自然消化锁满", "首次猜错后自然消化到顶，下一次猜错只记连败和冷却，不扣消化", () =>
        {
            var battle = Start(onBoard: true);
            var hero = battle.Hero(0);
            for (int turn = 1; turn < 19; turn++)
                Pass(battle);
            Equal((9, false), (hero.Digestion, hero.DigestionComplete));
            Resolve(battle, hand, false, 3, 0);
            Pass(battle);
            Equal((10, true, false), (hero.Digestion, hero.DigestionComplete, battle.Hero(1).DigestionComplete));
            Resolve(battle, top, false, 2, 0);
            Equal((10, 2, 8), (hero.Digestion, hero.ConsecutiveFailures, battle.Player(0).Spirituality));
            Pass(battle);
            Reject(battle, Scry(hero, hand), FailureReason.ScryCooldown);
            Reject(battle, Scry(hero, top), FailureReason.ScryCooldown);
            Equal((10, true), (hero.Digestion, hero.DigestionComplete));
        });

        Test("占卜消化锁满", "猜中达到上限后，跨占卜连续三次猜错仍保持满值", () =>
        {
            var battle = Start(first: 1);
            var hero = battle.Hero(1);
            for (int turn = 1; turn < 18; turn++)
                Pass(battle);
            Equal((9, false), (hero.Digestion, hero.DigestionComplete));
            Resolve(battle, hand, true, 2, 1);
            Equal((10, true), (hero.Digestion, hero.DigestionComplete));
            Pass(battle);
            Resolve(battle, top, false, 2, 0);
            Pass(battle);
            Resolve(battle, hand, false, 3, 0);
            Pass(battle);
            Resolve(battle, top, false, 2, 0);
            Equal((10, 3, 6), (hero.Digestion, hero.ConsecutiveFailures, battle.Player(1).Spirituality));
        });

        Test("场内占卜", "移动、近战和占卜各一次，次序独立，已消耗的占卜不影响攻移", () =>
        {
            var battle = Start(onBoard: true);
            var hero = battle.Hero(0);
            var target = battle.Board.At(2);
            Accept(battle, BattleAction.Approach(0, hero.Id, target.Id, 1));
            Equal((UnitActions.Ability, UnitActions.Ability), battle.ActionsAt(1));
            Resolve(battle, top, true, 3, 1);
            Equal(false, hero.HasActionsLeft);
            Pass(battle);
            Resolve(battle, hand, true, 2, 1);
            var basic = UnitActions.Move | UnitActions.Melee;
            Equal((basic, basic), battle.ActionsAt(1));
            Accept(battle, BattleAction.Melee(0, hero.Id, target.Id));
            Accept(battle, BattleAction.Move(0, hero.Id, 0));
        });

        Test("占卜与进退场", "任一种占卜与进退场双向互斥，切换保留消化及冷却", () =>
        {
            var battle = Start();
            var hero = battle.Hero(0);
            var enter = BattleAction.Return(0, hero.Id, 0);
            var leave = BattleAction.Withdraw(0, hero.Id);
            Resolve(battle, top, true, 3, 1);
            Reject(battle, enter, FailureReason.AlreadyActed);
            Pass(battle);
            Accept(battle, enter);
            Reject(battle, Scry(hero, hand), FailureReason.AlreadyActed);
            Equal((2, 2), (hero.Digestion, hero.ScryCooldown(top.EntryId)));
            Pass(battle);
            Resolve(battle, hand, true, 2, 1);
            Reject(battle, leave, FailureReason.AlreadyActed);
            Pass(battle);
            Accept(battle, leave);
            Reject(battle, Scry(hero, top), FailureReason.AlreadyActed);
            Equal((4, 1), (hero.Digestion, hero.ScryCooldown(hand.EntryId)));
        });

        Test("占卜边界", "资源不足、余牌不足三张、无对手手牌或凑不齐两个干扰项均不扣费", () =>
        {
            var empty = Start(spirit: 0);
            foreach (var ability in new[] { hand, top })
                Reject(empty, Scry(empty.Hero(0), ability), FailureReason.Spirituality);
            foreach (var ids in new[] { "xx", "xxa", "xxab" })
            {
                var battle = Start(ids);
                Reject(battle, Scry(battle.Hero(0), top), FailureReason.EmptyDeck);
                if (ids.Length < 4)
                    Reject(battle, Scry(battle.Hero(0), hand), FailureReason.NoHandChoices);
            }
            var noHand = Start("abcd", opening: 0);
            Reject(noHand, Scry(noHand.Hero(0), hand), FailureReason.NoHandChoices);
        });

        // 晋升测试把序列 9 的消化上限设为 1，直接通过猜中或第二个己方回合达到上限。
        var agile = Auto("agile", AbilityTrigger.Advance, Self, new EffectDefinition(EffectType.Modify, 0,
            modifiers: new UnitStatModifiers { MovementRange = 1 }));
        var knife = new AbilityDefinition("knife", 4, AbilityTrigger.Activate, new[] { Enemy },
            new[] { damage }, cost: new ResourceCost(0, 1), range: 4);
        var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8, new[] { agile, knife });
        UnitDefinition Apprentice(params AbilityDefinition[] extra) => new("hero", 30, 2, 0, 2, 1, 1, 0,
            seer.Abilities.Concat(extra), cardAffiliation: seer.CardAffiliation, digestionLimit: 1, advancement: step);
        BattleAction Choose(UnitState hero, AbilityDefinition entry) =>
            BattleAction.Advance(hero.OwnerId, hero.Id, entry.EntryId);

        Test("晋升备牌", "序列校验、独立备牌、晋升前不可抽取、原副本身份与新副本编号", () =>
        {
            CardDefinition New(string id, bool token = false) => new(id, Array.Empty<AbilityDefinition>(),
                isToken: token, isKnife: token, evanescent: token, sequence: 8);
            var pool = new[] { Unit("x"), Unit("y"), New("a"), New("b"), New("token", true) };
            var battle = new BattleRules(pool);
            battle.SpawnReserveHero(0, Apprentice());
            battle.SpawnReserveHero(1, Apprentice());
            var rules = new DeckRules(1, 0, 5, false, 0, 10, 10, shuffle: false);
            string[] initial = { "x", "y" };
            Throws<ArgumentException>(() => battle.PrepareDecks(initial.Append("token"), initial, rules, 10));
            foreach (string[] invalid in new[] { new[] { "x" }, new[] { "token" }, new[] { "a", "a", "a" } })
                Throws<ArgumentException>(() => battle.PrepareDecks(initial, initial, rules, 10, null, invalid));
            var reserve = new[] { "a", "a", "b" };
            battle.PrepareDecks(initial, initial, rules, 10, reserve, Array.Empty<string>());
            reserve[0] = "token";
            Equal(true, battle.BeginTurn(0, 1));
            var player = battle.Player(0);
            var copy = player.PeekTop(1).Single();
            Equal(("x", "y", 1), (player.Hand.Single().Card.CardId, copy.Card.CardId, player.DeckCount));
            var token = player.NewCard(0, pool.Last(), 1);
            Pass(battle);
            var advance = Choose(battle.Hero(0), agile);
            Equal(true, battle.Preview(advance).Success);
            Equal(1, player.DeckCount);
            Accept(battle, advance);
            var mixed = player.PeekTop(4);
            Equal("aaby", string.Concat(mixed.Select(c => c.Card.CardId).OrderBy(id => id)));
            Equal(true, mixed.Contains(copy));
            var copies = mixed.Concat(player.Hand).Append(token).ToArray();
            Equal(true, copies.All(c => c.Id % 2 == 1) && copies.Select(c => c.Id).Distinct().Count() == 6);
            Reject(battle, advance, FailureReason.InvalidTarget);
            Equal(4, player.DeckCount);
            Next(battle);
            Accept(battle, Choose(battle.Hero(1), agile));
            Equal(1, battle.Player(1).DeckCount);
        });

        Test("占卜卡池", "以被猜测者的实际序列筛选干扰项，衍生牌不入池", () =>
        {
            var battle = new BattleRules(new[] { Unit("x"), Unit("y"),
                new CardDefinition("z", Array.Empty<AbilityDefinition>(), sequence: 8),
                new CardDefinition("token", Array.Empty<AbilityDefinition>(), isToken: true) });
            battle.SpawnReserveHero(0, Apprentice());
            battle.SpawnReserveHero(1, Apprentice());
            var cards = new[] { "x" };
            battle.PrepareDecks(cards, cards, new DeckRules(1, 0, 5, false, 0, 10, 10), 10);
            Equal(true, battle.BeginTurn(0, 1));
            Pass(battle);
            Accept(battle, Choose(battle.Hero(0), agile));
            Reject(battle, Scry(battle.Hero(0), hand), FailureReason.NoHandChoices);
            Next(battle);
            Accept(battle, Scry(battle.Hero(1), hand));
            Equal("xyz", string.Concat(battle.ScryFor(1).Cards.Select(c => c.CardId).OrderBy(id => id)));
        });

        Test("晋升配置", "拒绝跨途径、空候选、重复能力、跳级和非主动能力的独立射程", () =>
        {
            Throws<ArgumentException>(() => new UnitDefinition("other", 30, 2, 0, 2, 1, 1, 0, seer.Abilities,
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Error), advancement: step));
            Throws<ArgumentException>(() => new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8,
                Array.Empty<AbilityDefinition>()));
            Throws<ArgumentException>(() => new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8,
                new[] { knife, knife }));
            Throws<ArgumentException>(() => Apprentice(knife));
            Throws<ArgumentException>(() => new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence7,
                new[] { knife }));
            Throws<ArgumentException>(() => new AbilityDefinition("bad", 4, AbilityTrigger.Advance,
                new[] { Self }, new[] { damage }, range: 4));
        });

        Test("晋升校验", "满消化且完成占卜后方可晋升，错误英雄、时机、费用或候选均不改变战局", () =>
        {
            var battle = Start(onBoard: true, heroCard: Apprentice(), gold: 3);
            var hero = battle.Hero(0);
            var action = Choose(hero, agile);
            Reject(battle, action, FailureReason.NotDigested);
            Reject(battle, Choose(battle.Hero(1), knife), FailureReason.WrongTurn);
            Reject(battle, BattleAction.Advance(0, battle.Hero(1).Id, agile.EntryId), FailureReason.WrongOwner);
            Accept(battle, Scry(hero, hand));
            Reject(battle, action, FailureReason.Busy);
            Equal(true, battle.GuessScry(0, Answer(battle)));
            Equal(true, hero.DigestionComplete);
            Reject(battle, action, FailureReason.Busy);
            Equal(true, battle.FinishScry(0));
            Reject(battle, Choose(hero, hand), FailureReason.UnknownAbility);
            var injected = Choose(hero, knife);
            injected.Targets = new[] { battle.Board.At(2).Id };
            Reject(battle, injected, FailureReason.InvalidTarget);
            var before = Snapshot(battle);
            Equal(true, battle.Preview(action).Success);
            Equal(before, Snapshot(battle));
            Equal(SequenceRank.Sequence9, hero.HeroSequence);
            var advanced = Accept(battle, action).Events.Single(e => e.Kind == BattleEventType.Advanced);
            Equal((hero.Id, agile.EntryId, 0), (advanced.SourceId, advanced.EntryId, battle.Player(0).Gold));
            Equal((8, 3, 2), (advanced.Amount, advanced.Gold, advanced.Spirituality));
            Reject(battle, action, FailureReason.InvalidTarget);
            Next(battle);
            Reject(battle, Choose(battle.Board.At(2), knife), FailureReason.InvalidTarget);

            var poor = Start(heroCard: Apprentice(), gold: 2);
            Pass(poor);
            Reject(poor, Choose(poor.Hero(0), knife), FailureReason.Gold);
            Equal(true, poor.Hero(0).DigestionComplete);
            Equal(SequenceRank.Sequence9, poor.Hero(0).HeroSequence);
        });

        Test("晋升属性样例", "原地晋升仅增加一次步幅，保留伤势、护甲、护罩、状态、已用行动与冷却", () =>
        {
            var prepare = Active("prepare", Self, damage, new EffectDefinition(EffectType.Armor, 2), mark,
                new EffectDefinition(EffectType.Shield, 1));
            var battle = Start(onBoard: true, heroCard: Apprentice(prepare));
            var hero = battle.Hero(0);
            Accept(battle, BattleAction.Move(0, hero.Id, 1));
            Accept(battle, BattleAction.Activate(0, hero.Id, prepare.EntryId));
            var status = hero.Statuses.Single();
            Resolve(battle, hand, true, 2, 1);
            Accept(battle, Choose(hero, agile));
            Equal((hero, hero, hero), (battle.Hero(0), battle.GetUnit(hero.Id), battle.Board.At(1)));
            Equal(SequenceRank.Sequence8, hero.HeroSequence);
            Equal((27, 2, true, 1), (hero.CurrentHealth, hero.CurrentArmor, hero.HasShield, hero.Attack));
            Equal((status, 2, 1), (hero.Statuses.Single(), status.RemainingTurns, hero.Uses(prepare.EntryId)));
            Equal((0, 0, true, 2), (hero.MovesLeft, hero.AttacksLeft, hero.Turn.ScryUsed, hero.ScryCooldown(hand.EntryId)));
            Equal((7, 10, 9, 12), (battle.Player(0).Gold, battle.Player(0).MaxGold,
                battle.Player(0).Spirituality, battle.Player(0).MaxSpirituality));
            Equal(3, hero.MovementRange);
            Pass(battle);
            Reject(battle, Scry(hero, hand), FailureReason.ScryCooldown);
            Reject(battle, Cast(battle, 1, knife.EntryId, 2), FailureReason.UnknownAbility);
            Equal(3, hero.MovementRange);
            Accept(battle, BattleAction.Move(0, hero.Id, 8, 15, 22));
        });

        Test("首晋分支", "共享定义仍可各选一项，场外保留原占卜，新序列按晋升后的己方回合消化", () =>
        {
            var original = Apprentice();
            var battle = Start(heroCard: original, first: 1);
            var a = battle.Hero(1);
            var b = battle.Hero(0);
            Resolve(battle, hand, true, 2, 1);
            Accept(battle, Choose(a, knife));
            CheckReserve(battle, 1, a);
            Equal((0, 10, 2), (a.Digestion, a.DigestionLimit, a.MovementRange));
            Reject(battle, BattleAction.Activate(1, a.Id, knife.EntryId, b.Id), FailureReason.OffBoard);
            Equal(SequenceRank.Sequence9, b.HeroSequence);
            Equal((0, 2, 10, 10), (b.Digestion, b.Card.Abilities.Count, battle.Player(0).Gold, battle.Player(0).MaxSpirituality));
            Next(battle);
            Resolve(battle, hand, true, 2, 1);
            Accept(battle, Choose(b, agile));
            Equal(true, original.Abilities.SequenceEqual(new[] { hand, top }));
            Equal(true, a.Card.Abilities.SequenceEqual(new[] { hand, top, knife }));
            Equal(true, b.Card.Abilities.SequenceEqual(new[] { hand, top, agile }));
            Next(battle);
            Equal(0, a.Digestion);
            Resolve(battle, top, true, 3, 0);
            Pass(battle);
            Equal((1, 0), (a.Digestion, b.Digestion));
            Resolve(battle, hand, false, 3, 0);
            Pass(battle);
            Pass(battle);
            Resolve(battle, top, false, 2, 0);
            Equal((2, 1), (a.Digestion, b.Digestion));
        });

        Test("场外晋升", "曾经退场的英雄晋升后仍须回原格，进场也不会重复获得步幅", () =>
        {
            var battle = Start(onBoard: true, heroCard: Apprentice());
            var hero = battle.Hero(0);
            Accept(battle, BattleAction.Withdraw(0, hero.Id));
            Pass(battle);
            Accept(battle, Choose(hero, agile));
            Equal((true, 0, 3), (hero.IsOffBoard, hero.ReturnCell, hero.MovementRange));
            Reject(battle, BattleAction.Return(0, hero.Id, 1), FailureReason.InvalidTarget);
            Accept(battle, BattleAction.Return(0, hero.Id));
            Equal((hero, 3), (battle.Board.At(0), hero.MovementRange));
        });

        Test("晋升射线技能样例", "独立射程四格，友军不挡敌军挡，命中消耗 1 灵性和一次攻击，保留移动", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard") }, gold: 3, spirituality: 1, recovery: 0);
            var hero = battle.SpawnHero(0, Apprentice(), 0);
            battle.Spawn("guard", 0, 1);
            battle.Spawn("guard", 1, 4);
            battle.Spawn("guard", 1, 5);
            battle.Spawn("guard", 1, 14);
            battle.Spawn("guard", 1, 28);
            Equal(true, battle.BeginTurn(0, 1));
            Pass(battle);
            Accept(battle, Choose(hero, knife));
            Equal(FailureReason.None, battle.PreviewAbility(hero, knife));
            Reject(battle, Cast(battle, 0, knife.EntryId, 1), FailureReason.NeedEnemy);
            Reject(battle, Cast(battle, 0, knife.EntryId, 5), FailureReason.OutOfRange);
            var blocked = Cast(battle, 0, knife.EntryId, 28);
            Equal(14, battle.Preview(blocked).BlockerCell);
            Reject(battle, blocked, FailureReason.Blocked);
            var shot = Cast(battle, 0, knife.EntryId, 4);
            Accept(battle, shot);
            Equal((7, 0, 0, 1), (battle.Board.At(4).CurrentHealth, battle.Player(0).Spirituality,
                hero.AttacksLeft, hero.MovesLeft));
            Reject(battle, shot, FailureReason.NoAttacks);
            Pass(battle);
            Reject(battle, shot, FailureReason.Spirituality);
        });
    }

    private static void RunDeckTests()
    {
        Test("手牌身份", "同名副本分别绑定，选中后多次预览不扣费，打出只消耗指定副本", () =>
        {
            var shield = Auto("shield", AbilityTrigger.Unseal, Self, new EffectDefinition(EffectType.Armor, 2));
            var guard = Unit("guard", abilities: new[] { shield }, cost: new ResourceCost(1, 2));
            var battle = FixedHand(guard, guard);
            var player = battle.Player(0);
            var first = player.Hand[0];
            var second = player.Hand[1];
            Equal(true, first.Id != second.Id && first.Id > 0 && second.Id > 0);
            Equal(guard, second.Card);
            var action = PlayFromHand(second, Front(0));
            var last = battle.LastResult;
            string before = Snapshot(battle);
            for (int i = 0; i < 50; i++)
                Equal(true, battle.Preview(action).Success);
            Equal(last, battle.LastResult);
            Equal(before, Snapshot(battle));

            var result = Accept(battle, action);
            var unit = battle.Board.At(Front(0));
            Equal(first, player.Hand.Single());
            Equal((2, 1), (player.Gold, player.Spirituality));
            Equal((second.Id, true, 2, 1), (unit.SourceHandId, unit.IsSleeping, unit.CurrentArmor, unit.Uses("shield")));
            Equal(unit.Id, result.Events.Single(e => e.Kind == BattleEventType.Played).SourceId);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Entered));
            Reject(battle, PlayFromHand(second, Front(0) + 1), FailureReason.NotInHand);
            Reject(battle, PlayFromHand(first, Front(0) + 1), FailureReason.Spirituality);
        });

        Test("手牌校验", "拒绝省略、伪造、跨玩家和篡改卡牌定义的指令", () =>
        {
            var battle = FixedHand(Unit("guard"), Unit("scout"));
            var owner = battle.Player(0).Hand;
            var enemy = battle.Player(1).Hand;
            Equal(4, owner.Concat(enemy).Select(card => card.Id).Distinct().Count());
            Equal(true, owner.All(c => c.OwnerId == 0) && enemy.All(c => c.OwnerId == 1));
            Reject(battle, BattleAction.Play(0, "guard", Front(0)), FailureReason.NotInHand);
            foreach (int id in new[] { -1, int.MaxValue, enemy[0].Id, owner[1].Id })
                Reject(battle, BattleAction.Play(0, "guard", Front(0), id), FailureReason.NotInHand);
            Reject(battle, PlayFromHand(enemy[0], Front(1)), FailureReason.WrongTurn);
            Equal(true, battle.BeginTurn(1, 2));
            Reject(battle, PlayFromHand(owner[0], Front(0)), FailureReason.WrongTurn);
            Accept(battle, PlayFromHand(enemy[0], Front(1)));
            Equal((2, 1), (owner.Count, enemy.Count));
        });

        Test("部署复核", "待提交格被占或达到容量时手牌与两种资源均不变", () =>
        {
            var guard = Unit("guard", cost: new ResourceCost(1, 1));
            var battle = FixedHand(guard, guard, guard);
            var player = battle.Player(0);
            int home = Front(0);
            var pending = PlayFromHand(player.Hand[2], home);
            Equal(true, battle.Preview(pending).Success);
            Accept(battle, PlayFromHand(player.Hand[0], home));
            Reject(battle, pending, FailureReason.Occupied);
            Reject(battle, PlayFromHand(player.Hand[0], Front(1)), FailureReason.WrongRow);
            Reject(battle, PlayFromHand(player.Hand[0], BoardState.Reserve(0, 1)), FailureReason.OutOfBounds);
            Accept(battle, PlayFromHand(player.Hand[0], home + 1));
            Reject(battle, PlayFromHand(player.Hand.Single(), home + 2), FailureReason.Capacity);
            Equal((1, 1, pending.HandId), (player.Gold, player.Spirituality, player.Hand.Single().Id));
        });

        Test("打出费用", "任一费用不足均不扣款，只有灵性费用的卡也按手牌结算", () =>
        {
            var costly = Unit("costly", cost: new ResourceCost(4, 1));
            var charged = Unit("charged", cost: new ResourceCost(1, 4));
            var spirit = Unit("spirit", cost: new ResourceCost(0, 3));
            var battle = FixedHand(costly, charged, spirit);
            var player = battle.Player(0);
            Reject(battle, PlayFromHand(player.Hand[0], Front(0)), FailureReason.Gold);
            Reject(battle, PlayFromHand(player.Hand[1], Front(0)), FailureReason.Spirituality);
            Accept(battle, PlayFromHand(player.Hand[2], Front(0)));
            Equal((3, 0, 2), (player.Gold, player.Spirituality, player.Hand.Count));
        });

        Test("手牌与入场顺序", "未打出的单位不触发回合能力，事件按实际入场顺序选取目标", () =>
        {
            var start = Auto("start", AbilityTrigger.TurnStart, Self, new EffectDefinition(EffectType.Armor, 5));
            var guard = Unit("guard", abilities: new[] { start });
            var ward = new CardDefinition("ward", new[]
            {
                Auto("give", AbilityTrigger.Unseal, FirstAlly, new EffectDefinition(EffectType.Armor, 2))
            }, baseCost: new ResourceCost(2, 1));
            var battle = FixedHand(guard, guard, ward);
            var player = battle.Player(0);
            var spell = player.Hand[2];
            Equal(false, battle.LastResult.Events.Any(e => e.Kind == BattleEventType.Triggered));
            Reject(battle, PlayFromHand(spell), FailureReason.NeedAlly);
            int home = Front(0);
            Accept(battle, PlayFromHand(player.Hand[1], home + 1));
            Accept(battle, PlayFromHand(player.Hand[0], home));
            Reject(battle, PlayFromHand(spell, home), FailureReason.InvalidTarget);
            var result = Accept(battle, PlayFromHand(spell));
            var source = battle.GetCard(result.Events.Single(e => e.Kind == BattleEventType.Played).SourceId);
            Equal((spell.Id, 1, 0), (source.SourceHandId, source.Uses("give"), player.Hand.Count));
            Equal((1, 2), (player.Gold, player.Spirituality));
            Equal(false, result.Events.Any(e => e.Kind == BattleEventType.Entered));
            Equal((2, 0), (battle.Board.At(home + 1).CurrentArmor, battle.Board.At(home).CurrentArmor));
            Reject(battle, PlayFromHand(spell), FailureReason.NotInHand);
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            Equal((7, 5), (battle.Board.At(home + 1).CurrentArmor, battle.Board.At(home).CurrentArmor));
        });

        Test("构筑限制", "五档按稳定卡牌 ID 各限 2、2、2、1、1 张，双方独立计数，最高两档不合并", () =>
        {
            var rules = new DeckRules(0, 1, 10, false, 1, 10, 10);
            foreach (CardRarity rarity in Enum.GetValues(typeof(CardRarity)))
            {
                CardDefinition Card(string id) => new(id, Array.Empty<AbilityDefinition>(), cardRarity: rarity);
                var battle = new BattleRules(new[] { Card("one"), Card("two") });
                int limit = rarity == CardRarity.Grade1 || rarity == CardRarity.Grade0 ? 1 : 2;
                var ids = Enumerable.Repeat("one", limit).Concat(Enumerable.Repeat("two", limit)).ToArray();
                Throws<ArgumentException>(() => battle.PrepareDecks(ids, ids.Append("one"), rules, 0));
                Equal(false, battle.HasDecks);
                battle.PrepareDecks(ids, ids, rules, 0);
                Equal((ids.Length, ids.Length), (battle.Player(0).DeckCount, battle.Player(1).DeckCount));
            }
        });

        Test("牌库配置", "缺卡、起手不足或资源越界不产生半套牌库，发牌后禁止重复初始化", () =>
        {
            var ids = new[] { "guard", "scout" };
            var battle = new BattleRules(ids.Select(id => Unit(id)));
            var rules = new DeckRules(2, 1, 3, false, 1, 10, 10);
            Throws<ArgumentException>(() => new DeckRules(3, 1, 2, false, 1, 10, 10));
            Throws<ArgumentException>(() => new DeckRules(1, -1, 2, false, 1, 10, 10));
            Throws<ArgumentException>(() => battle.PrepareDecks(ids, ids.Take(1), rules, 1));
            Throws<ArgumentException>(() => battle.PrepareDecks(ids, ids.Append("unknown"), rules, 1));
            Throws<ArgumentException>(() => battle.PrepareDecks(ids, ids, new DeckRules(2, 1, 3, false, 1, 9, 10), 1));
            Throws<ArgumentException>(() => battle.PrepareDecks(ids, ids, new DeckRules(2, 1, 3, false, 1, 10, 9), 1));
            Equal((false, 0, 0), (battle.HasDecks, battle.Player(0).Hand.Count, battle.Player(1).Hand.Count));
            battle.PrepareDecks(ids, ids, rules, 1);
            string before = Snapshot(battle);
            Throws<InvalidOperationException>(() => battle.PrepareDecks(ids, ids, rules, 2));
            Equal(before, Snapshot(battle));
            Equal(true, battle.BeginTurn(1, 1));
            Throws<InvalidOperationException>(() => battle.PrepareDecks(ids, ids, rules, 2));
        });

        Test("洗牌复现", "同种子两方顺序可复现，各自洗牌，无漏牌或重牌，原配置与战局独立", () =>
        {
            var pool = Enumerable.Range(1, 12).Select(n => Unit("card" + n)).ToArray();
            string original = string.Join(",", pool.Select(c => c.CardId));
            string Order(int seed)
            {
                var battle = new BattleRules(pool);
                var rules = new DeckRules(2, 1, pool.Length, true, 1, 10, 10);
                var ids = pool.Select(c => c.CardId).ToArray();
                battle.PrepareDecks(ids, ids, rules, seed);
                Equal(seed, battle.DeckSeed);
                Equal(original, string.Join(",", ids));
                Array.Clear(ids, 0, ids.Length);
                for (int turn = 1; turn <= 20; turn++)
                    Equal(true, battle.BeginTurn(turn % 2, turn));

                string Hand(int side)
                {
                    var player = battle.Player(side);
                    Equal((12, 0), (player.Hand.Count, player.DeckCount));
                    Equal(12, player.Hand.Select(c => c.Card).Distinct().Count());
                    Equal(true, player.Hand.All(c => c.OwnerId == side && pool.Contains(c.Card)));
                    return string.Join(",", player.Hand.Select(c => c.Card.CardId));
                }

                string left = Hand(0);
                string right = Hand(1);
                Equal(true, left != right && left != original && right != original);
                return left + "/" + right;
            }

            string first = Order(73);
            Equal(first, Order(73));
            Equal(false, first == Order(129));
        });

        Test("首回合分配", "双方分别获得起手，先手跳抽只影响全局第一回合，后手与后续抽牌按配置", () =>
        {
            foreach (int first in new[] { 0, 1 })
            foreach (bool draw in new[] { true, false })
            {
                var ids = new[] { "a", "b", "c", "d", "e", "f" };
                var battle = new BattleRules(ids.Select(id => Unit(id)));
                var rules = new DeckRules(2, 2, 6, draw, 0, 10, 10, shuffle: false);
                battle.PrepareDecks(ids, ids, rules, 1);
                var active = battle.Player(first);
                var other = battle.Player(1 - first);
                Equal((2, 4, 2, 4), (active.Hand.Count, active.DeckCount, other.Hand.Count, other.DeckCount));
                Equal(true, active.Hand.Concat(other.Hand).All(c => c.DrawnTurn == 0));
                Equal(true, battle.BeginTurn(first, 1));
                Equal(draw ? "a,b,c,d" : "a,b", string.Join(",", active.Hand.Select(c => c.Card.CardId)));
                Equal((2, 4, 0), (other.Hand.Count, other.DeckCount, other.TurnsTaken));
                Equal(true, battle.BeginTurn(1 - first, 2));
                Equal((4, 2, 2), (other.Hand.Count, other.DeckCount, other.Hand.Count(c => c.DrawnTurn == 2)));
                Equal(true, battle.BeginTurn(first, 3));
                Equal((draw ? 6 : 4, 2, 2), (active.Hand.Count, active.TurnsTaken, active.Hand.Count(c => c.DrawnTurn == 3)));
            }
        });

        Test("重复换回合", "同方续回合、跳号、重复回调不会重抽或额外结算资源", () =>
        {
            var battle = new BattleRules(new[] { Unit("a") }, gold: 1, spirituality: 0);
            var ids = new[] { "a", "a" };
            battle.PrepareDecks(ids, ids, new DeckRules(0, 1, 2, true, 1, 5, 5), 2);
            Equal(true, battle.BeginTurn(1, 1));
            string before = Snapshot(battle);
            var last = battle.LastResult;
            Equal(false, battle.BeginTurn(1, 1));
            Equal(false, battle.BeginTurn(1, 2));
            Equal(false, battle.BeginTurn(0, 3));
            Equal(false, battle.BeginTurn(0, 1));
            Equal(false, battle.BeginTurn(2, 2));
            Equal(last, battle.LastResult);
            Equal(before, Snapshot(battle));
            Equal(true, battle.BeginTurn(0, 2));
            Equal((1, 1), (battle.Player(0).Hand.Count, battle.Player(1).Hand.Count));
        });

        Test("默认牌局", "每方 20 张、起手 4 张、先手照抽，满 10 后仅弃置新抽的牌，空库仍触发疲劳", () =>
        {
            var cards = new CardDefinition[] { Unit("guard"), Unit("scout"), Ranged(id: "adept"),
                new CardDefinition("ward", Array.Empty<AbilityDefinition>()) };
            var ids = cards.SelectMany(c => Enumerable.Repeat(c.CardId, 5)).ToArray();
            var battle = new BattleRules(cards, gold: 1, spirituality: 6, recovery: 2);
            var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 2, 0, Array.Empty<AbilityDefinition>());
            battle.SpawnReserveHero(0, hero);
            battle.SpawnReserveHero(1, hero);
            battle.PrepareDecks(ids, ids, new DeckRules(4, 1, 10, true, 1, 10, 6, enforceCopyLimits: false), 25);
            var full = new string[2];
            for (int turn = 1; turn <= 47; turn++)
            {
                int side = turn % 2;
                Equal(true, battle.BeginTurn(side, turn));
                int own = (turn + 1) / 2;
                var player = battle.Player(side);
                Equal((own, Math.Min(own, 10), Math.Min(own, 10), 6, 6),
                    (player.TurnsTaken, player.Gold, player.MaxGold, player.Spirituality, player.MaxSpirituality));
                Equal((Math.Max(0, 16 - own), Math.Min(10, 4 + own), Math.Max(0, Math.Min(16, own) - 6)),
                    (player.DeckCount, player.Hand.Count, player.DiscardCount));
                Equal(20, player.DeckCount + player.Hand.Count + player.DiscardCount);
                Equal(10, player.HandLimit);
                if (own == 6)
                    full[side] = string.Join(",", player.Hand.Select(c => c.Id));
                if (own > 6)
                    Equal(full[side], string.Join(",", player.Hand.Select(c => c.Id)));
                if (own > 6 && own <= 16)
                    Equal(1, battle.LastResult.Events.Single(e => e.Kind == BattleEventType.HandFull).Amount);
                int fatigue = Math.Max(0, own - 16);
                Equal(fatigue, player.Fatigue);
                Equal(Math.Max(0, 30 - fatigue * (fatigue + 1) / 2), battle.Hero(side).CurrentHealth);
                Equal(turn == 47, battle.IsFinished);
            }
            // 一直空过时先手在第 8 次疲劳前只剩 2 生命，日志分别记录计数和实际损失。
            var final = battle.LastResult.Events.Single(e => e.Kind == BattleEventType.Fatigue);
            Equal((0, 2, 8, 2), (battle.WinnerId, battle.Hero(0).CurrentHealth, final.Fatigue, final.Amount));
        });

        Test("满手与牌库边界", "多抽时按顺序入手、溢出、疲劳，满手溢出事件不触发启封", () =>
        {
            var card = Unit("guard");
            var spell = Support(new EffectDefinition(EffectType.Armor, 2));
            var ids = new[] { "guard", "guard", "support" };
            var battle = new BattleRules(new CardDefinition[] { card, spell });
            var hero = battle.SpawnReserveHero(0, Unit("hero"));
            battle.PrepareDecks(ids, ids, new DeckRules(1, 3, 2, true, 1, 10, 10, shuffle: false), 42);
            var player = battle.Player(0);
            var opening = player.Hand.Single();
            Equal(true, battle.BeginTurn(0, 1));
            Equal(opening, player.Hand[0]);
            Equal(card, player.Hand[1].Card);
            Equal((2, 1, 0, 1), (player.Hand.Count, player.DiscardCount, player.DeckCount, player.Fatigue));
            Equal((9, 0), (hero.CurrentHealth, hero.CurrentArmor));
            var events = battle.LastResult.Events;
            Equal(1, events.Single(e => e.Kind == BattleEventType.Drawn).Amount);
            var full = events.Single(e => e.Kind == BattleEventType.HandFull);
            Equal(1, full.Amount);
            Equal(spell, full.Overflow.Single().Card);
            Equal(false, events.Any(e => e.Kind == BattleEventType.Triggered));
        });

        Test("连续满手弃牌", "同批溢出的牌按抽取顺序保留，空抽不产生展示卡面", () =>
        {
            var a = Unit("first");
            var b = Unit("second");
            var battle = new BattleRules(new[] { a, b });
            var deck = new[] { "first", "second", "first" };
            battle.PrepareDecks(deck, deck, new DeckRules(1, 3, 1, true, 1, 10, 10, shuffle: false), 42);
            var original = battle.Player(1).Hand.Single();
            Equal(true, battle.BeginTurn(1, 1));
            var events = battle.LastResult.Events;
            var full = events.Single(e => e.Kind == BattleEventType.HandFull);
            Equal((1, 2, 2), (full.PlayerId, full.Amount, battle.Player(1).DiscardCount));
            Equal(true, full.Overflow.Select(c => c.Card).SequenceEqual(new[] { b, a }));
            Equal(true, full.Overflow.All(c => c.OwnerId == 1 && c.DrawnTurn == 1 && c != original));
            Equal(original, battle.Player(1).Hand.Single());
            Equal(false, events.Any(e => e.Kind == BattleEventType.Drawn));
            Equal(true, events.Where(e => e.Kind != BattleEventType.HandFull).All(e => e.Overflow == null));
        });

        Test("金镑与灵性", "按各自回合成长并回满金镑，保留并恢复灵性，日志记录实际增量", () =>
        {
            var card = Unit("guard", cost: new ResourceCost(1, 5));
            var battle = new BattleRules(new[] { card }, gold: 1, spirituality: 6, recovery: 2);
            var ids = new[] { "guard", "guard" };
            battle.PrepareDecks(ids, ids, new DeckRules(1, 0, 10, true, 1, 10, 6), 8);
            var left = battle.Player(0);
            var right = battle.Player(1);
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, PlayFromHand(left.Hand.Single(), Front(0)));
            Equal((0, 1), (left.Gold, left.Spirituality));
            Equal(true, battle.BeginTurn(1, 2));
            Equal((1, 6, 0, 1), (right.Gold, right.Spirituality, left.Gold, left.Spirituality));
            for (int turn = 3; turn <= 7; turn += 2)
            {
                Equal(true, battle.BeginTurn(0, turn));
                int own = (turn + 1) / 2;
                Equal((own, own, Math.Min(6, turn)), (left.Gold, left.MaxGold, left.Spirituality));
                var gain = battle.LastResult.Events.Single(e => e.Kind == BattleEventType.Resources);
                Equal((0, turn == 3 ? 2 : 1, turn == 7 ? 1 : 2), (gain.PlayerId, gain.Gold, gain.Spirituality));
                Equal(true, battle.BeginTurn(1, turn + 1));
                Equal(6, right.Spirituality);
            }
        });

        Test("灵性扩容", "提升上限不补充当前灵性，首回合按配置恢复，双方独立", () =>
        {
            var battle = new BattleRules(Array.Empty<CardDefinition>(), gold: 0, spirituality: 0, recovery: 2);
            var empty = Array.Empty<string>();
            battle.PrepareDecks(empty, empty, new DeckRules(0, 0, 10, true, 1, 10, 3), 0);
            var player = battle.Player(0);
            Equal(true, battle.BeginTurn(0, 1));
            Equal((0, 2, 3), (player.Gold, player.Spirituality, player.MaxSpirituality));
            player.IncreaseSpiritualityLimit(3);
            Equal((2, 6, 3), (player.Spirituality, player.MaxSpirituality, battle.Player(1).MaxSpirituality));
            Throws<ArgumentException>(() => player.IncreaseSpiritualityLimit(-1));
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            Equal((1, 4, 6), (player.Gold, player.Spirituality, player.MaxSpirituality));
        });

        Test("使用与弃置", "事件结算和已打出单位阵亡分别进入弃置区，不重复统计预放单位", () =>
        {
            var fighter = Unit("fighter", attack: 10);
            var ward = Support(heal);
            var battle = new BattleRules(new CardDefinition[] { fighter, ward });
            battle.Spawn("fighter", 1, Front(0) + 1);
            var ids = new[] { "fighter", "support" };
            battle.PrepareDecks(ids, ids, new DeckRules(2, 0, 2, true, 1, 10, 10, shuffle: false), 4);
            Equal(true, battle.BeginTurn(0, 1));
            var owner = battle.Player(0);
            Accept(battle, PlayFromHand(owner.Hand.First(), Front(0)));
            Equal(0, owner.DiscardCount);
            Accept(battle, PlayFromHand(owner.Hand.Single()));
            Equal((0, 1), (owner.Hand.Count, owner.DiscardCount));
            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, Hit(battle, Front(0) + 1, Front(0)));
            Equal((2, 0), (owner.DiscardCount, battle.Player(1).DiscardCount));
            Equal(true, battle.BeginTurn(0, 3));
            Equal(2, owner.DiscardCount);
        });

        Test("疲劳时序", "先抽完剩牌，缺牌次数按玩家独立递增，无视护甲，进场不清零", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard") });
            var a = battle.SpawnReserveHero(0, Unit("hero", armor: 8));
            var b = battle.SpawnReserveHero(1, Unit("hero"));
            battle.PrepareDecks(new[] { "guard" }, new[] { "guard", "guard" },
                new DeckRules(0, 2, 5, true, 1, 10, 10), 42);
            Equal(true, battle.BeginTurn(0, 1));
            Equal((1, 0, 1, 9), (battle.Player(0).Hand.Count, battle.Player(0).DeckCount, battle.Player(0).Fatigue, a.CurrentHealth));
            Equal(8, a.CurrentArmor);
            Accept(battle, BattleAction.Return(0, a.Id, 0));
            Equal(true, battle.BeginTurn(1, 2));
            Equal((0, 10), (battle.Player(1).Fatigue, b.CurrentHealth));
            Equal(true, battle.BeginTurn(0, 3));
            var hits = battle.LastResult.Events.Where(e => e.Kind == BattleEventType.Fatigue).ToArray();
            Equal("2,3", string.Join(",", hits.Select(e => e.Amount)));
            Equal("2,3", string.Join(",", hits.Select(e => e.Fatigue)));
            Equal(true, hits.All(e => e.PlayerId == 0 && e.TargetId == a.Id && e.Armor == 0));
            Equal((3, 4, 8, 0), (battle.Player(0).Fatigue, a.CurrentHealth, a.CurrentArmor, battle.Board.Position(a)));
            Equal(true, battle.BeginTurn(1, 4));
            Equal((2, 7), (battle.Player(1).Fatigue, b.CurrentHealth));
        });

        Test("回合交接终局", "上回合结束时状态到期造成英雄死亡，不给下一方结算资源或抽牌", () =>
        {
            var bonus = new EffectDefinition(EffectType.AddStatus, 0, statusId: "bonus", duration: 1,
                modifiers: new UnitStatModifiers { MaxHealth = 10 });
            var loss = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = -10 });
            var trigger = new AbilityDefinition("both", 1, AbilityTrigger.TurnStart, new[] { Self }, new[] { bonus, loss });
            var battle = new BattleRules(new[] { Unit("guard") }, gold: 1, spirituality: 0, recovery: 2);
            battle.SpawnHero(0, Unit("hero", abilities: new[] { trigger }), 0);
            battle.SpawnReserveHero(1, Unit("hero"));
            var ids = new[] { "guard", "guard" };
            battle.PrepareDecks(ids, ids, new DeckRules(1, 1, 2, true, 1, 10, 6), 2);
            Equal(true, battle.BeginTurn(0, 1));
            Equal(true, battle.BeginTurn(1, 2));
            var next = battle.Player(1);
            Equal((true, 1, 1, 0), (battle.IsFinished, battle.WinnerId, battle.TurnNumber, battle.CurrentPlayer));
            Equal((0, 1, 1, 0), (next.TurnsTaken, next.Hand.Count, next.DeckCount, next.Spirituality));
            Reject(battle, PlayFromHand(battle.Player(0).Hand.First(), Front(0)), FailureReason.GameOver);
        });

        Test("疲劳终局", "场内外英雄一旦死于疲劳就停止余下抽牌与回合触发，不重复判胜负", () =>
        {
            foreach (bool outside in new[] { true, false })
            {
                var start = Auto("start", AbilityTrigger.TurnStart, Self, new EffectDefinition(EffectType.Armor, 1));
                var battle = new BattleRules(new[] { Unit("guard", abilities: new[] { start }) });
                var guard = battle.Spawn("guard", 0, Front(0));
                var card = Unit("hero", armor: 20);
                var hero = outside ? battle.SpawnReserveHero(0, card) : battle.SpawnHero(0, card, 0);
                battle.SpawnReserveHero(1, Unit("hero"));
                var empty = Array.Empty<string>();
                battle.PrepareDecks(empty, empty, new DeckRules(0, 6, 6, true, 1, 10, 10), 0);
                Equal(true, battle.BeginTurn(0, 1));
                Equal((true, 1, true, 4, 0), (battle.IsFinished, battle.WinnerId, hero.IsDead, battle.Player(0).Fatigue, guard.Uses("start")));
                Equal((0, 20), (hero.CurrentHealth, hero.CurrentArmor));
                Equal(1, battle.LastResult.Events.Count(e => e.Kind == BattleEventType.MatchEnded));
                Equal(BattleEventType.MatchEnded, battle.LastResult.Events.Last().Kind);
                Equal(false, battle.BeginTurn(1, 2));
                Equal(0, battle.Player(1).TurnsTaken);
                CheckReserve(battle, 0, null);
                Equal(-1, battle.Board.Position(hero));
            }
        });
    }
}
