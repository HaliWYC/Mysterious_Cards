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
