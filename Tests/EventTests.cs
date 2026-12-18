using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static BattleAction PlayEvent(HandCard copy, params UnitState[] targets)
    {
        var action = PlayFromHand(copy);
        action.Targets = targets.Select(unit => unit.Id).ToArray();
        return action;
    }

    private static BattleAction FromCaster(CardDefinition card, UnitState caster, params UnitState[] targets)
    {
        var action = BattleAction.Play(0, card.CardId);
        action.SourceId = caster.Id;
        action.Targets = targets.Select(unit => unit.Id).ToArray();
        return action;
    }

    private static void RunSupportSpells()
    {
        CardDefinition Spell(string id, int gold, AbilityTargetType target, EffectDefinition effect) =>
            new(id, new[] { Auto(id, AbilityTrigger.Unseal, target, effect) }, baseCost: new ResourceCost(gold, 0));
        var mend = Spell("mend", 1, Ally, heal);
        var insight = Spell("insight", 3, Owner, new EffectDefinition(EffectType.Draw, 2));
        var veil = Spell("veil", 1, Ally, new EffectDefinition(EffectType.Shield, 1));

        // 关闭自然抽牌，观测效果本身引起的手牌和疲劳变化。
        void Deal(BattleRules battle, int opening, int limit, params string[] ids) =>
            battle.PrepareDecks(ids, ids, new DeckRules(opening, 0, limit, false, 0, 10, 10, shuffle: false), 1);

        Test("治疗魔法", "一费恢复指定友军五点生命，场外英雄只记录实际回复量", () =>
        {
            var battle = new BattleRules(new[] { mend, Unit("pawn"), Unit("foe", attack: 6) }, gold: 2);
            var hero = battle.SpawnReserveHero(0, Unit("hero"));
            var ally = battle.Spawn("pawn", 0, 1);
            var foe = battle.Spawn("foe", 1, 0);
            var other = battle.Spawn("pawn", 1, 2);
            Deal(battle, 2, 2, "mend", "mend");
            Equal(true, battle.BeginTurn(1, 1));
            Accept(battle, Hit(battle, 0, 1));
            Accept(battle, AtCells(BattleAction.Melee(1, other.Id, hero.Id), BoardState.Reserve(0, 2)));
            Equal(true, battle.BeginTurn(0, 2));
            var player = battle.Player(0);
            Reject(battle, PlayEvent(player.Hand[0], foe), FailureReason.NeedAlly);
            var first = Accept(battle, PlayEvent(player.Hand[0], ally));
            Equal((9, 8, 1, 5), (ally.CurrentHealth, hero.CurrentHealth, player.Gold,
                first.Events.Single(e => e.Kind == BattleEventType.Heal).Amount));
            var second = Accept(battle, AtCells(PlayEvent(player.Hand.Single(), hero), BoardState.Reserve(0, 6)));
            Equal((10, 0, 2, 2), (hero.CurrentHealth, player.Gold, player.DiscardCount,
                second.Events.Single(e => e.Kind == BattleEventType.Heal).Amount));
        });

        Test("抽牌魔法", "三费无目标抽两张，预览不抽牌，满手时先腾出施法牌的位置", () =>
        {
            Equal(true, insight.IsAutomaticEvent);
            var poor = new BattleRules(new[] { insight }, gold: 2);
            Deal(poor, 1, 1, "insight");
            Equal(true, poor.BeginTurn(0, 1));
            Reject(poor, PlayFromHand(poor.Player(0).Hand.Single()), FailureReason.Gold);
            foreach (int limit in new[] { 1, 2 })
            {
                var battle = new BattleRules(new[] { insight, mend, veil }, gold: 3);
                Deal(battle, 1, limit, "insight", "mend", "veil");
                Equal(true, battle.BeginTurn(1, 1));
                var player = battle.Player(1);
                var cast = PlayFromHand(player.Hand.Single());
                string before = Snapshot(battle);
                Equal(true, battle.Preview(cast).Success);
                Equal(before, Snapshot(battle));
                var events = Accept(battle, cast).Events;
                Equal((0, 10, 0, 3 - limit), (player.Gold, player.Spirituality, player.DeckCount, player.DiscardCount));
                Equal(true, player.Hand.Select(c => c.Card).SequenceEqual(new[] { mend, veil }.Take(limit)));
                Equal(true, player.Hand.All(c => c.OwnerId == 1 && c.DrawnTurn == 1));
                Equal(limit, events.Single(e => e.Kind == BattleEventType.Drawn).Amount);
                Equal(2 - limit, events.Where(e => e.Kind == BattleEventType.HandFull).Sum(e => e.Amount));
                if (limit == 1)
                    Equal(veil, events.Single(e => e.Kind == BattleEventType.HandFull).Overflow.Single().Card);
                Equal((1, 2), (battle.Player(0).Hand.Count, battle.Player(0).DeckCount));
                Reject(battle, cast, FailureReason.NotInHand);
            }
        });

        Test("抽牌疲劳", "空库逐张扣英雄生命，保留护罩与护甲，首次疲劳致死即停止", () =>
        {
            foreach (int hp in new[] { 10, 1 })
            {
                var battle = new BattleRules(new[] { veil, insight }, gold: 4);
                var hero = battle.SpawnReserveHero(0, new UnitDefinition("hero", hp, 2, 4, 2, 1, 1, 0,
                    Array.Empty<AbilityDefinition>()));
                Deal(battle, 2, 2, "veil", "insight");
                Equal(true, battle.BeginTurn(0, 1));
                var player = battle.Player(0);
                Accept(battle, AtCells(PlayEvent(player.Hand[0], hero), BoardState.Reserve(0, 3)));
                var events = Accept(battle, PlayFromHand(player.Hand.Single())).Events;
                Equal((4, hp == 1 ? 0 : 7), (hero.CurrentArmor, hero.CurrentHealth));
                Equal(false, events.Any(e => e.Kind == BattleEventType.ShieldBroken));
                Equal(hp == 1 ? "1" : "1,2", string.Join(",", events.Where(e => e.Kind == BattleEventType.Fatigue)
                    .Select(e => e.Amount)));
                Equal(hp == 1, battle.IsFinished);
                if (battle.IsFinished)
                    Equal((1, BattleEventType.MatchEnded), (battle.WinnerId, events.Last().Kind));
                else
                    Equal(true, hero.HasShield);
            }
        });

        Test("抽牌遗响", "对方回合触发的抽牌仍由能力拥有者取牌", () =>
        {
            var echo = Auto("draw", AbilityTrigger.Echoes, Owner, new EffectDefinition(EffectType.Draw, 1));
            var battle = new BattleRules(new[] { mend, Unit("foe", attack: 10), Unit("pawn", abilities: new[] { echo }) });
            battle.Spawn("foe", 0, 0);
            battle.Spawn("pawn", 1, 1);
            Deal(battle, 0, 1, "mend");
            Equal(true, battle.BeginTurn(0, 1));
            var result = Accept(battle, Hit(battle, 0, 1));
            Equal((0, mend, 1), (battle.Player(0).Hand.Count, battle.Player(1).Hand.Single().Card,
                result.Events.Single(e => e.Kind == BattleEventType.Drawn).PlayerId));
        });

        Test("满手遗响", "对手回合抽到的溢出牌归遗响持有者，不进入任意一方的手牌", () =>
        {
            var echo = Auto("draw", AbilityTrigger.Echoes, Owner, new EffectDefinition(EffectType.Draw, 1));
            var battle = new BattleRules(new[] { mend, veil, Unit("foe", attack: 10), Unit("pawn", abilities: new[] { echo }) });
            battle.Spawn("foe", 0, 0);
            battle.Spawn("pawn", 1, 1);
            Deal(battle, 1, 1, "mend", "veil");
            Equal(true, battle.BeginTurn(0, 1));
            var full = Accept(battle, Hit(battle, 0, 1)).Events.Single(e => e.Kind == BattleEventType.HandFull);
            var copy = full.Overflow.Single();
            Equal((1, 1, 1, veil), (full.PlayerId, full.Amount, copy.OwnerId, copy.Card));
            Equal(mend, battle.Player(0).Hand.Single().Card);
            Equal(mend, battle.Player(1).Hand.Single().Card);
        });

        Test("玩家目标槽", "抽牌只绑定玩家，与手选护罩共用同一能力时仍只需选一次友军", () =>
        {
            var draw = new EffectDefinition(EffectType.Draw, 2);
            Throws<ArgumentException>(() => Active("bad", Ally, draw));
            Throws<ArgumentException>(() => Active("bad", Owner, heal));
            var entry = new AbilityDefinition("both", 1, AbilityTrigger.Unseal, new[] { Owner, Ally },
                new[] { draw, new EffectDefinition(EffectType.Shield, 1, targetIndex: 1) });
            var both = new CardDefinition("both", new[] { entry });
            Equal(Ally, both.PlayTargets.Single());
            var battle = new BattleRules(new[] { both, mend, Unit("pawn") });
            var pawn = battle.Spawn("pawn", 0, 0);
            var hero = battle.SpawnReserveHero(0, Unit("hero"));
            Deal(battle, 1, 2, "both", "mend");
            Equal(true, battle.BeginTurn(0, 1));
            var copy = battle.Player(0).Hand.Single();
            Reject(battle, PlayFromHand(copy), FailureReason.MissingTarget);
            var result = Accept(battle, PlayEvent(copy, pawn));
            Equal((mend, 9, true), (battle.Player(0).Hand.Single().Card, hero.CurrentHealth, pawn.HasShield));
            Equal("Played,Triggered,Drawn,Fatigue,Shield", string.Join(",", result.Events.Select(e => e.Kind)));
        });

        Test("英雄护罩", "进退场保留护罩，场外跨列受击共用同一层且不反击", () =>
        {
            var battle = new BattleRules(new[] { veil, Unit("foe") });
            var hero = battle.SpawnReserveHero(0, Unit("hero"));
            var foe = battle.Spawn("foe", 1, 2);
            Deal(battle, 1, 1, "veil");
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, AtCells(PlayEvent(battle.Player(0).Hand.Single(), hero), BoardState.Reserve(0, 6)));
            Accept(battle, BattleAction.Return(0, hero.Id, 0));
            Equal(true, hero.HasShield);
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            Accept(battle, BattleAction.Withdraw(0, hero.Id));
            Equal(true, battle.BeginTurn(1, 4));
            BattleAction Attack(int column) => AtCells(BattleAction.Melee(1, foe.Id, hero.Id), BoardState.Reserve(0, column));
            var first = Accept(battle, Attack(2));
            Equal(hero.Id, first.Events.Single(e => e.Kind == BattleEventType.ShieldBroken).TargetId);
            Equal((false, 10), (hero.HasShield, hero.CurrentHealth));
            Accept(battle, Attack(3));
            Equal((8, 10), (hero.CurrentHealth, foe.CurrentHealth));
        });

        Test("护罩与近战", "一费保护单个友军且不叠层，普攻与反击分别先破盾，再次交锋才扣护甲和血", () =>
        {
            var battle = new BattleRules(new[] { veil, Unit("pawn", armor: 2, attack: 3) }, gold: 2);
            var ally = battle.Spawn("pawn", 0, 0);
            var foe = battle.Spawn("pawn", 1, 1);
            Deal(battle, 2, 2, "veil", "veil");
            Equal(true, battle.BeginTurn(0, 1));
            var player = battle.Player(0);
            Reject(battle, PlayEvent(player.Hand[0], foe), FailureReason.NeedAlly);
            var cast = Accept(battle, PlayEvent(player.Hand[0], ally));
            Equal((true, false, 1, 1), (ally.HasShield, foe.HasShield, player.Gold,
                cast.Events.Single(e => e.Kind == BattleEventType.Shield).Amount));
            Accept(battle, PlayEvent(player.Hand.Single(), ally));
            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, PlayEvent(battle.Player(1).Hand[0], foe));
            var first = Accept(battle, Hit(battle, 1, 0)).Events;
            Equal(2, first.Count(e => e.Kind == BattleEventType.ShieldBroken && e.Amount == 3));
            Equal(false, first.Any(e => e.Kind == BattleEventType.Damage));
            foreach (var unit in new[] { ally, foe })
                Equal((false, 2, 10), (unit.HasShield, unit.CurrentArmor, unit.CurrentHealth));
            Accept(battle, Hit(battle, 1, 0));
            foreach (var unit in new[] { ally, foe })
                Equal((0, 9), (unit.CurrentArmor, unit.CurrentHealth));
        });

        Test("护罩与能力", "零伤与减益不消耗护罩，同次能力只挡第一段伤害，减益照常生效", () =>
        {
            var caster = Ranged(new[] { Active("mark", Enemy, new OnceDamageEffectDefinition(0), mark),
                Active("burst", Enemy, damage, mark, damage) });
            var battle = new BattleRules(new[] { veil, caster, Unit("pawn", armor: 1) });
            var pawn = battle.Spawn("pawn", 0, 0);
            battle.Spawn("caster", 1, 1);
            Deal(battle, 1, 1, "veil");
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, PlayEvent(battle.Player(0).Hand.Single(), pawn));
            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, Cast(battle, 1, "mark", 0));
            Equal((true, 1, 1), (pawn.HasShield, pawn.Attack, pawn.Statuses.Count));
            var result = Accept(battle, Cast(battle, 1, "burst", 0));
            Equal((false, 0, 2, 0, 8), (pawn.HasShield, pawn.Attack, pawn.Statuses.Count, pawn.CurrentArmor, pawn.CurrentHealth));
            Equal("Activated,ShieldBroken,Added,Damage", string.Join(",", result.Events.Select(e => e.Kind)));
        });
    }

    private static void RunEventTests()
    {
        var gift = Auto("gift", AbilityTrigger.Unseal, Ally, new EffectDefinition(EffectType.Armor, 3));
        var strike = Auto("strike", AbilityTrigger.Unseal, Enemy, damage);
        var pair = new CardDefinition("pair", new[] { strike, gift }, baseCost: new ResourceCost(2, 1));
        var pawn = Unit("pawn");

        Test("魔法配置", "事件启封支持手选，单位启封、遗响及回合触发保持自动", () =>
        {
            Equal(true, pair.PlayTargets.SequenceEqual(new[] { Enemy, Ally }));
            Equal(0, Support(heal).PlayTargets.Count);
            Equal(true, Support(heal).IsAutomaticEvent);
            Equal(false, pair.IsAutomaticEvent);
            Equal(0, Ranged().PlayTargets.Count);
            Throws<ArgumentOutOfRangeException>(() => new CardDefinition("bad", new[] { gift }, requiresCaster: true));
            Throws<NotSupportedException>(() => Unit("bad", abilities: new[] { gift }));
            Throws<NotSupportedException>(() => Auto("bad", AbilityTrigger.Echoes, Enemy, damage));
            Throws<NotSupportedException>(() => Auto("bad", AbilityTrigger.TurnStart, Ally, heal));
            Throws<NotSupportedException>(() => new CardDefinition("bad",
                new[] { Auto("bad", AbilityTrigger.Unseal, Self, heal) }));
        });

        Test("魔法预检", "缺少后续目标或费用不足时不进入选取，不扣费、不消耗手牌", () =>
        {
            var battle = FixedHand(pair, pawn);
            Reject(battle, PlayFromHand(battle.Player(0).Hand[0]), FailureReason.NeedEnemy);
            Accept(battle, PlayFromHand(battle.Player(0).Hand[1], Front(0)));
            Equal(true, battle.BeginTurn(1, 2));
            var copy = battle.Player(1).Hand[0];
            Reject(battle, PlayFromHand(copy), FailureReason.NeedAlly);
            Reject(battle, PlayEvent(copy, battle.Board.At(Front(0))), FailureReason.NeedAlly);
            var costly = new CardDefinition("costly", new[] { strike }, baseCost: new ResourceCost(2, 4));
            var poor = FixedHand(costly);
            Reject(poor, PlayFromHand(poor.Player(0).Hand[0]), FailureReason.Spirituality);
        });

        Test("双目标魔法", "首槽预览、错误阵营及多余槽不扣费，填齐后一次付款和弃牌", () =>
        {
            var battle = new BattleRules(new CardDefinition[] { pair, pawn }, gold: 3, spirituality: 3);
            var ally = battle.Spawn("pawn", 1, 48);
            var enemy = battle.Spawn("pawn", 0, 2);
            var ids = new[] { "pair", "pair" };
            battle.PrepareDecks(ids, ids, new DeckRules(2, 0, 2, false, 0, 3, 3), 42);
            Equal(true, battle.BeginTurn(1, 1));
            var player = battle.Player(1);
            var copy = player.Hand[1];
            Reject(battle, PlayFromHand(copy), FailureReason.MissingTarget);
            Reject(battle, PlayEvent(copy, ally), FailureReason.NeedEnemy);
            Reject(battle, PlayEvent(copy, enemy), FailureReason.MissingTarget);
            Reject(battle, PlayEvent(copy, enemy, enemy), FailureReason.NeedAlly);
            Reject(battle, PlayEvent(copy, enemy, ally, ally), FailureReason.InvalidTarget);
            Reject(battle, AtCells(PlayEvent(copy, enemy, ally), 2), FailureReason.InvalidTarget);
            Reject(battle, AtCells(PlayEvent(copy, enemy, ally), 2, 47), FailureReason.InvalidTarget);
            var cast = AtCells(PlayEvent(copy, enemy, ally), 2, 48);
            string before = Snapshot(battle);
            Equal(true, battle.Preview(cast).Success);
            Equal(before, Snapshot(battle));
            var result = Accept(battle, cast);
            Equal((7, 3, 0), (enemy.CurrentHealth, ally.CurrentArmor, ally.Turn.AttacksUsed));
            Equal((1, 2, 1, 1), (player.Gold, player.Spirituality, player.Hand.Count, player.DiscardCount));
            var played = result.Events.Single(e => e.Kind == BattleEventType.Played);
            Equal(copy.Id, battle.GetCard(played.SourceId).SourceHandId);
            Equal("strike,gift", string.Join(",", result.Events.Where(e => e.Kind == BattleEventType.Triggered)
                .Select(e => e.EntryId)));
            Reject(battle, cast, FailureReason.NotInHand);
            Reject(battle, PlayEvent(player.Hand[0], enemy, ally), FailureReason.Gold);
        });

        Test("魔法自动目标", "自动事件拒绝人为附加的目标，单位部署也不接受附加目标", () =>
        {
            var battle = FixedHand(Support(heal), pawn, pawn);
            var hand = battle.Player(0).Hand;
            Accept(battle, PlayFromHand(hand[1], Front(0)));
            var ally = battle.Board.At(Front(0));
            Reject(battle, PlayEvent(hand[0], ally), FailureReason.InvalidTarget);
            Reject(battle, AtCells(PlayFromHand(hand[0]), Front(0)), FailureReason.InvalidTarget);
            var forged = PlayFromHand(hand[1], Front(0) + 1);
            forged.Targets = new[] { ally.Id };
            Reject(battle, forged, FailureReason.InvalidTarget);
            Accept(battle, PlayFromHand(hand[0]));
            Equal((1, 1), (hand.Count, battle.Player(0).DiscardCount));
        });

        Test("混合槽位", "自动槽保留效果索引，魔法各条目共用手选序号，失效目标跳过后继续", () =>
        {
            var first = new AbilityDefinition("first", 2, AbilityTrigger.Unseal, new[] { Enemy, FirstAlly },
                new EffectDefinition[] { new OnceDamageEffectDefinition(10), new EffectDefinition(EffectType.Armor, 1, 1) });
            var second = new AbilityDefinition("second", 2, AbilityTrigger.Unseal, new[] { Enemy, Ally },
                new[] { mark, new EffectDefinition(EffectType.Armor, 2, 1) });
            var spell = new CardDefinition("mix", new[] { first, second });
            Equal(true, spell.PlayTargets.SequenceEqual(new[] { Enemy, Enemy, Ally }));
            var battle = new BattleRules(new CardDefinition[] { spell, pawn });
            var original = battle.Spawn("pawn", 0, 1);
            var ally = battle.Spawn("pawn", 0, 5);
            var foe = battle.Spawn("pawn", 1, 48);
            Equal(true, battle.BeginTurn(0, 1));
            var play = BattleAction.Play(0, "mix");
            play.Targets = new[] { foe.Id, foe.Id, ally.Id };
            var events = Accept(battle, play).Events;
            Equal((true, 1, 2), (foe.IsDead, original.CurrentArmor, ally.CurrentArmor));
            Equal(foe.Id, events.Single(e => e.Kind == BattleEventType.Skipped).TargetId);
            Reject(battle, play, FailureReason.InvalidTarget);
        });

        Test("魔法位置复核", "旧落点已失效时拒绝提交，原手牌仍可重新选取", () =>
        {
            var ward = new CardDefinition("ward", new[] { gift });
            var battle = FixedHand(ward, pawn);
            var hand = battle.Player(0).Hand;
            int start = Front(0);
            Accept(battle, PlayFromHand(hand[1], start));
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            var ally = battle.Board.At(start);
            var play = AtCells(PlayEvent(hand[0], ally), start);
            Equal(true, battle.Preview(play).Success);
            Accept(battle, BattleAction.Move(0, ally.Id, start + 1));
            Reject(battle, play, FailureReason.InvalidTarget);
            Accept(battle, AtCells(play, start + 1));
            Equal((3, 0), (ally.CurrentArmor, hand.Count));
        });

        Test("魔法与场外", "无射线的手选魔法可指定场外列，伪造或遗漏入口均被拒绝", () =>
        {
            var battle = new BattleRules(new CardDefinition[] { pair, pawn });
            var ally = battle.SpawnReserveHero(0, pawn);
            var foe = battle.SpawnReserveHero(1, pawn);
            battle.Spawn("pawn", 1, BoardState.Index(6, 2));
            Equal(true, battle.BeginTurn(0, 1));
            var play = BattleAction.Play(0, "pair");
            play.Targets = new[] { foe.Id, ally.Id };
            Reject(battle, play, FailureReason.InvalidTarget);
            int own = BoardState.Reserve(0, 5);
            Reject(battle, AtCells(play, own, own), FailureReason.InvalidTarget);
            Accept(battle, AtCells(play, BoardState.Reserve(1, 2), own));
            Equal((7, 3), (foe.CurrentHealth, ally.CurrentArmor));
        });

        Test("魔法终局", "手选魔法击杀英雄立即结算胜负，不执行后续已选择的效果", () =>
        {
            var kill = Auto("kill", AbilityTrigger.Unseal, Enemy, new OnceDamageEffectDefinition(10));
            var spell = new CardDefinition("end", new[] { kill, gift });
            var battle = new BattleRules(new CardDefinition[] { spell, pawn });
            var foe = battle.SpawnHero(1, pawn, 48);
            var ally = battle.Spawn("pawn", 0, 0);
            Equal(true, battle.BeginTurn(0, 1));
            var play = BattleAction.Play(0, "end");
            play.Targets = new[] { foe.Id, ally.Id };
            var result = Accept(battle, play);
            Equal((true, 0, 0), (battle.IsFinished, battle.WinnerId, ally.CurrentArmor));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Triggered));
            Equal(BattleEventType.MatchEnded, result.Events.Last().Kind);
        });

        var bolt = new CardDefinition("bolt", new[] { strike }, baseCost: new ResourceCost(1, 2),
            requiresCaster: true, spellRange: 4);

        Test("施法者射程", "只借用己方单位位置，按魔法射程检查八方向与遮挡，不扣角色行动", () =>
        {
            var caster = Ranged(range: 1);
            var battle = new BattleRules(new CardDefinition[] { pawn, caster, bolt });
            var user = battle.Spawn("caster", 0, 0);
            battle.Spawn("pawn", 0, 1);
            var near = battle.Spawn("pawn", 1, 4);
            var far = battle.Spawn("pawn", 1, 5);
            var bent = battle.Spawn("pawn", 1, 10);
            var wall = battle.Spawn("pawn", 1, 8);
            var blocked = battle.Spawn("pawn", 1, 16);
            Equal(true, battle.BeginTurn(0, 1));
            Reject(battle, BattleAction.Play(0, "bolt"), FailureReason.MissingTarget);
            Reject(battle, FromCaster(bolt, user), FailureReason.MissingTarget);
            Reject(battle, FromCaster(bolt, near, wall), FailureReason.WrongOwner);
            Reject(battle, FromCaster(bolt, user, far), FailureReason.OutOfRange);
            Reject(battle, FromCaster(bolt, user, bent), FailureReason.NotAligned);
            var attempt = FromCaster(bolt, user, blocked);
            Equal(8, battle.Preview(attempt).BlockerCell);
            Reject(battle, attempt, FailureReason.Blocked);
            Reject(battle, Cast(battle, 0, "hit", 4), FailureReason.OutOfRange);
            var result = Accept(battle, FromCaster(bolt, user, near));
            Equal((7, 9, 8), (near.CurrentHealth, battle.Player(0).Gold, battle.Player(0).Spirituality));
            Equal((false, 2, 2), (user.Turn.HasActed, user.MovesLeft, user.AttacksLeft));
            int source = result.Events.Single(e => e.Kind == BattleEventType.Damage).SourceId;
            Equal(bolt, battle.GetCard(source).Card);
            Equal(1, battle.GetCard(source).Uses("strike"));
        });

        Test("施法者资格", "无可用施法者、场外英雄、休眠单位或行动耗尽时均不扣费", () =>
        {
            var recruit = Unit("recruit", moves: 1);
            var battle = new BattleRules(new CardDefinition[] { recruit, pawn, bolt });
            var hero = battle.SpawnReserveHero(0, pawn);
            var foe = battle.Spawn("pawn", 1, Front(0) + 1);
            Equal(true, battle.BeginTurn(0, 1));
            Reject(battle, FromCaster(bolt, hero, foe), FailureReason.OffBoard);
            Reject(battle, BattleAction.Play(0, "bolt"), FailureReason.NoCaster);
            Accept(battle, BattleAction.Play(0, "recruit", Front(0)));
            var unit = battle.Board.At(Front(0));
            Reject(battle, FromCaster(bolt, unit, foe), FailureReason.Sleeping);
            Reject(battle, BattleAction.Play(0, "bolt"), FailureReason.NoCaster);
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            Accept(battle, BattleAction.Melee(0, unit.Id, foe.Id));
            Accept(battle, BattleAction.Melee(0, unit.Id, foe.Id));
            Accept(battle, FromCaster(bolt, unit, foe));
            Equal((1, 0), (unit.MovesLeft, unit.AttacksLeft));
            Accept(battle, BattleAction.Move(0, unit.Id, 0));
            Reject(battle, FromCaster(bolt, unit, foe), FailureReason.AlreadyActed);
            Reject(battle, BattleAction.Play(0, "bolt"), FailureReason.NoCaster);
        });

        Test("施法者与英雄", "场内英雄可施法，指定场外列按实测距离和射线检查，不换列绕过遮挡", () =>
        {
            var shortBolt = new CardDefinition("short", new[] { strike }, requiresCaster: true, spellRange: 2);
            var battle = new BattleRules(new CardDefinition[] { shortBolt, bolt, pawn });
            var hero = battle.SpawnHero(0, pawn, BoardState.Index(4, 3));
            var foe = battle.SpawnReserveHero(1, pawn);
            int wall = BoardState.Index(5, 3);
            battle.Spawn("pawn", 1, wall);
            Equal(true, battle.BeginTurn(0, 1));
            int clear = BoardState.Reserve(1, 6);
            var play = FromCaster(bolt, hero, foe);
            Reject(battle, play, FailureReason.InvalidTarget);
            Reject(battle, AtCells(FromCaster(shortBolt, hero, foe), clear), FailureReason.OutOfRange);
            Reject(battle, AtCells(play, BoardState.Reserve(1, 3)), FailureReason.Blocked);
            Equal(wall, battle.Preview(play).BlockerCell);
            Reject(battle, AtCells(play, BoardState.Reserve(1, 4)), FailureReason.NotAligned);
            Accept(battle, AtCells(play, clear));
            Equal((false, 7), (hero.Turn.HasActed, foe.CurrentHealth));
        });

        Test("施法者与自动槽", "仅选施法者即可发动自动事件，首位友军同样受距离与阻挡限制", () =>
        {
            var auto = new CardDefinition("auto", Support(new EffectDefinition(EffectType.Armor, 3)).Abilities,
                requiresCaster: true, spellRange: 3);
            Equal((false, 0), (auto.IsAutomaticEvent, auto.PlayTargets.Count));
            var battle = new BattleRules(new CardDefinition[] { pawn, auto });
            var first = battle.Spawn("pawn", 0, 0);
            var blocked = battle.Spawn("pawn", 0, 3);
            battle.Spawn("pawn", 1, 2);
            var free = battle.Spawn("pawn", 0, 21);
            Equal(true, battle.BeginTurn(0, 1));
            Reject(battle, BattleAction.Play(0, "auto"), FailureReason.MissingTarget);
            Reject(battle, FromCaster(auto, first), FailureReason.NotAligned);
            Reject(battle, FromCaster(auto, blocked), FailureReason.Blocked);
            Equal(2, battle.Preview(FromCaster(auto, blocked)).BlockerCell);
            Accept(battle, FromCaster(auto, free));
            Equal((3, 0, false), (first.CurrentArmor, free.CurrentArmor, free.Turn.HasActed));
        });

        Test("施法者与多选", "候选须能完成后续目标，站位变化后重新校验并只扣一次手牌与资源", () =>
        {
            var link = new CardDefinition("link", pair.Abilities, baseCost: pair.BaseCost,
                requiresCaster: true, spellRange: 3);
            var battle = new BattleRules(new CardDefinition[] { pawn, link }, gold: 3, spirituality: 3);
            var user = battle.Spawn("pawn", 0, 0);
            var ally = battle.Spawn("pawn", 0, 10);
            var foe = battle.Spawn("pawn", 1, 3);
            var ids = new[] { "link" };
            battle.PrepareDecks(ids, ids, new DeckRules(1, 0, 1, false, 0, 3, 3), 1);
            Equal(true, battle.BeginTurn(0, 1));
            var player = battle.Player(0);
            var play = PlayFromHand(player.Hand.Single());
            Reject(battle, play, FailureReason.NoCaster);
            play.SourceId = user.Id;
            play.Targets = new[] { foe.Id };
            Reject(battle, play, FailureReason.NeedAlly);
            Accept(battle, BattleAction.Move(0, ally.Id, 9, 8));
            Reject(battle, play, FailureReason.MissingTarget);
            play.Targets = new[] { foe.Id, ally.Id };
            Equal(true, battle.Preview(play).Success);
            Accept(battle, BattleAction.Move(0, user.Id, 7));
            Reject(battle, play, FailureReason.NotAligned);
            Accept(battle, BattleAction.Move(0, user.Id, 0));
            Accept(battle, play);
            Equal((0, 1, 1, 2), (player.Hand.Count, player.DiscardCount, player.Gold, player.Spirituality));
            Equal((7, 3, 2), (foe.CurrentHealth, ally.CurrentArmor, user.AttacksLeft));
            Reject(battle, play, FailureReason.NotInHand);
        });
    }
}
