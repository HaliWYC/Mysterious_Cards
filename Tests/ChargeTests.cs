using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;

internal static partial class CombatTests
{
    private static void RunChargeTests()
    {
        var pulse = new AbilityDefinition("resonance", 3, AbilityTrigger.Activate,
            new[] { AbilityTargetType.Enemy }, new[] { new OnceDamageEffectDefinition(1) }, chargeCost: 1);
        var onPlay = new ChargeRule(ChargeTrigger.CardPlayed);
        var scout = new UnitDefinition("scout", 6, 3, 0, 1, 1, 1, 3, new[] { pulse },
            creatureTypes: new[] { CreatureType.Human }, chargeRules: new[] { onPlay });
        var dummy = Unit("dummy");
        var spell = new CardDefinition("spell", new[]
        {
            Auto("one", AbilityTrigger.Unseal, AbilityTargetType.FirstAlly, heal),
            Auto("two", AbilityTrigger.Unseal, AbilityTargetType.FirstAlly, heal)
        });
        var cards = new CardDefinition[] { scout, dummy, spell };

        Test("共鸣-1", "部署本身只给已有斥候加点，睡眠可攒不可用，多段法术只计一次，点数跨回合独立保留", () =>
        {
            var b = new BattleRules(cards);
            var rival = b.Spawn("scout", 1, 21);
            Equal(true, b.BeginTurn(0, 1));
            int cell = Front(0);
            Accept(b, BattleAction.Play(0, "scout", cell));
            var first = b.Board.At(cell);
            Equal(0, first.Charges);
            Reject(b, BattleAction.Play(0, "scout", cell), FailureReason.Occupied);
            Accept(b, BattleAction.Play(0, "scout", cell + 1));
            var second = b.Board.At(cell + 1);
            Equal(1, first.Charges);
            Equal(0, second.Charges);
            Reject(b, Cast(b, cell, pulse.EntryId, 21), FailureReason.Sleeping);
            Equal(false, first.HasChargeActionLeft);
            for (int i = 0; i < 4; i++)
                Accept(b, BattleAction.Play(0, "spell"));
            Equal(0, rival.Charges);
            Equal(true, b.BeginTurn(1, 2));
            Accept(b, BattleAction.Play(1, "spell"));
            Equal(1, rival.Charges);
            Equal(true, b.BeginTurn(0, 3));
            Equal(5, first.Charges);
            Equal(4, second.Charges);
            Accept(b, Cast(b, cell, pulse.EntryId, 21));
            Equal(4, first.Charges);
            Equal(4, second.Charges);
            Equal(5, rival.CurrentHealth);
            Equal(false, first.Turn.ScryUsed);
            Equal(true, first.Turn.HasActed);
            Equal(1, first.AttacksLeft);
            Equal(1, first.MovesLeft);
        });

        Test("共鸣-2", "攻移用尽后可重新获得能力，连续消耗不扣灵性，零点时不能再发动，人机遵循相同规则", () =>
        {
            var b = new BattleRules(cards);
            var source = b.Spawn("scout", 0, 21);
            var enemy = b.Spawn("dummy", 1, 23);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, b.MeleeAt(source, 23));
            Equal(false, source.HasActionsLeft);
            Equal(22, b.Board.Position(source));
            var cast = Cast(b, 22, pulse.EntryId, 23);
            Reject(b, cast, FailureReason.NotEnoughCharges);
            Accept(b, BattleAction.Play(0, "spell"));
            Accept(b, BattleAction.Play(0, "spell"));
            Equal(true, source.HasActionsLeft);
            Equal(UnitActions.Ability, b.ActionsAt(22).ready);
            Equal(FailureReason.None, b.PreviewAbility(source, pulse));
            Equal(true, b.Preview(cast).Success);
            Equal(2, source.Charges);
            Accept(b, cast);
            Equal(1, source.Charges);
            var ai = new SoloStrategy(b, 0);
            var next = ai.Next();
            Equal(pulse.EntryId, next.EntryId);
            Accept(b, next);
            Equal(0, source.Charges);
            Equal(5, enemy.CurrentHealth);
            Equal(2, source.Uses(pulse.EntryId));
            Equal(10, b.Player(0).Spirituality);
            Equal(UnitActions.None, b.ActionsAt(22).remaining);
            Equal(false, source.HasActionsLeft);
            Reject(b, cast, FailureReason.NotEnoughCharges);
            Reject(b, Hit(b, 22, 23), FailureReason.NoAttacks);
            Equal(true, b.BeginTurn(1, 2) && b.BeginTurn(0, 3));
            Equal(false, source.Turn.ChargeUsed);
            Equal(0, source.Charges);
        });

        Test("共鸣-3", "遵守敌我、射程和遮挡，非法目标不扣点，命中护罩正常消耗", () =>
        {
            var b = new BattleRules(cards);
            var actor = b.Spawn("scout", 0, 21);
            b.Spawn("dummy", 0, 22);
            var foe = b.Spawn("dummy", 1, 23);
            b.Spawn("dummy", 1, 24);
            b.Spawn("dummy", 1, 25);
            b.Spawn("dummy", 1, 30);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, BattleAction.Play(0, "spell"));
            Reject(b, Cast(b, 21, pulse.EntryId, 22), FailureReason.NeedEnemy);
            Reject(b, Cast(b, 21, pulse.EntryId, 24), FailureReason.Blocked);
            Reject(b, Cast(b, 21, pulse.EntryId, 25), FailureReason.OutOfRange);
            Reject(b, Cast(b, 21, pulse.EntryId, 30), FailureReason.NotAligned);
            Equal(true, foe.GrantShield());
            Accept(b, Cast(b, 21, pulse.EntryId, 23));
            Equal(false, foe.HasShield);
            Equal(10, foe.CurrentHealth);
            Equal(0, actor.Charges);
        });

        Test("共鸣-4", "预览、抽牌和拒绝重复提交不计数，付费打出后被反制的副本仍计一次", () =>
        {
            var b = new BattleRules(cards);
            var actor = b.Spawn("scout", 0, 21);
            var deck = new[] { "dummy", "scout" };
            b.PrepareDecks(deck, deck, new DeckRules(1, 1, 10, true, 1, 10, 10, false), 42);
            Equal(true, b.BeginTurn(0, 1));
            var player = b.Player(0);
            player.AddCounter(CardType.Unit);
            var play = BattleAction.Play(0, "dummy", Front(0), player.Hand[0].Id);
            Equal(true, b.Preview(play).Success);
            Equal(0, actor.Charges);
            Equal(true, Accept(b, play).Events.Any(e => e.Kind == BattleEventType.Countered));
            Equal(null, b.Board.At(Front(0)));
            Reject(b, play, FailureReason.NotInHand);
            Equal(1, actor.Charges);
        });

        Test("共鸣-5", "可组合部署按初始套牌分组、己方回合开始按场上人类计数和结束固定获得，服从上限", () =>
        {
            var rules = new[]
            {
                new ChargeRule(ChargeTrigger.Deployed, 2, ChargeCount.StartingDeck, CreatureType.Human, 2),
                new ChargeRule(ChargeTrigger.TurnStart, 1, ChargeCount.AlliedUnits, CreatureType.Human),
                new ChargeRule(ChargeTrigger.TurnEnd)
            };
            var engine = new UnitDefinition("engine", 5, 0, 0, 0, 0, 0, 3, new[] { pulse },
                chargeRules: rules, chargeLimit: 8);
            var b = new BattleRules(cards.Append(engine));
            b.Spawn("scout", 0, 21);
            b.Spawn("scout", 0, 22);
            b.Spawn("dummy", 0, 23);
            b.Spawn("scout", 1, 24);
            var placed = b.Spawn("engine", 1, 25);
            b.SpawnReserveHero(0, scout);
            var deck = new[] { "engine", "scout", "scout", "scout", "scout", "scout", "spell" };
            b.PrepareDecks(deck, deck.Take(3), new DeckRules(3, 0, 10, false, 1, 10, 10, false, false), 7);
            Equal(true, b.BeginTurn(0, 1));
            Equal(2, placed.Charges);
            Accept(b, BattleAction.Play(0, "engine", Front(0), b.Player(0).Hand[0].Id));
            var source = b.Board.At(Front(0));
            Equal(4, source.Charges);
            Equal(true, b.BeginTurn(1, 2));
            Equal(5, source.Charges);
            Equal(3, placed.Charges);
            Equal(true, b.BeginTurn(0, 3));
            Equal(7, source.Charges);
            Equal(true, b.BeginTurn(1, 4) && b.BeginTurn(0, 5));
            Equal(8, source.Charges);
        });

        Test("共鸣-6", "拒绝非法来源、分组和费用，独立定义支持多点消耗", () =>
        {
            Throws<ArgumentException>(() => new ChargeRule(ChargeTrigger.CardPlayed, 0));
            Throws<ArgumentException>(() => new ChargeRule(ChargeTrigger.TurnStart, every: 0));
            Throws<ArgumentException>(() => new ChargeRule((ChargeTrigger)100));
            Throws<ArgumentException>(() => new AbilityDefinition("wrong", 3, AbilityTrigger.TurnStart,
                new[] { AbilityTargetType.Self }, new[] { heal }, chargeCost: 1));
            var skill = new AbilityDefinition("double", 3, AbilityTrigger.Activate,
                pulse.Targets, pulse.Effects, chargeCost: 2);
            var unit = new UnitDefinition("charged", 6, 0, 0, 0, 0, 0, 3, new[] { skill },
                chargeRules: new[] { new ChargeRule(ChargeTrigger.Deployed, 3) });
            var b = Ready((21, 0, unit), (22, 1, dummy));
            Accept(b, Cast(b, 21, skill.EntryId, 22));
            Equal(1, b.Board.At(21).Charges);
            Equal(false, b.Board.At(21).HasChargeActionLeft);
            Reject(b, Cast(b, 21, skill.EntryId, 22), FailureReason.NotEnoughCharges);
        });
    }
}
