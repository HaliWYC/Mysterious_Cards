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
            Equal(1, events.Single(e => e.Kind == BattleEventType.HandFull).Amount);
            Equal(false, events.Any(e => e.Kind == BattleEventType.Triggered));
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
