using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;

internal static partial class CombatTests
{
    private static void RunTauntTests()
    {
        var guard = new UnitDefinition("guardian", 10, 4, 3, 1, 1, 1, 3,
            Array.Empty<AbilityDefinition>(), keywords: UnitKeyword.Vigil);
        var ally = Unit("ally", distance: 1);
        var scout = Unit("scout", distance: 1);

        Test("守望-1", "双方睡眠守卫立即保护左右和身后三格，身前三格可以被普攻", () =>
        {
            foreach (int side in new[] { 0, 1 })
            foreach (int to in new[] { 16, 17, 18, 23, 25, 30, 31, 32 })
            {
                int from = to + (to - 24);
                var b = new BattleRules(new[] { guard, ally, scout });
                b.Spawn(guard.CardId, side, 24);
                b.Spawn(ally.CardId, side, to);
                b.Spawn(scout.CardId, 1 - side, from);
                Equal(true, b.BeginTurn(1 - side, 1));
                Equal(true, b.Board.At(24).IsSleeping);
                bool watched = to is 23 or 25 || (side == 0 ? to is 16 or 17 or 18 : to is 30 or 31 or 32);
                Equal(watched, b.Board.Protects(24, to));
                Equal(watched ? 24 : -1, b.Board.TauntProtector(to));
                var attack = Hit(b, from, to);
                if (watched)
                {
                    Equal(24, b.Preview(attack).BlockerCell);
                    Reject(b, attack, FailureReason.Taunted);
                }
                else
                {
                    Equal(true, b.Preview(attack).Success);
                    Accept(b, attack);
                    Equal(8, b.Board.At(to).CurrentHealth);
                }
            }
            var other = Ready((6, 1, guard), (5, 0, scout), (7, 1, ally));
            Equal(-1, other.Board.TauntProtector(5));
            Equal(-1, other.Board.TauntProtector(7));
        });

        Test("守望-2", "只够走近被保护者时，行动提示和执行均禁止普攻，移动仍可用", () =>
        {
            var b = Ready((21, 0, scout), (23, 1, ally), (24, 1, guard));
            var actor = b.Board.At(21);
            Equal(UnitActions.Move, b.ActionsAt(21).ready);
            Reject(b, b.MeleeAt(actor, 23), FailureReason.Taunted);
            Accept(b, BattleAction.Move(0, actor.Id, 22));
            Reject(b, Hit(b, 22, 23), FailureReason.Taunted);
        });

        Test("守望-3", "按受击方位置保护，攻击者紧邻守卫也可普攻圈外目标，反击照常", () =>
        {
            var b = Ready((22, 1, ally), (23, 0, scout), (24, 1, guard), (30, 0, guard));
            Accept(b, Hit(b, 23, 22));
            Equal(8, b.Board.At(23).CurrentHealth);
            Equal(8, b.Board.At(22).CurrentHealth);
        });

        Test("守望-4", "相邻守卫都可被攻击，最后一位倒下立即解除保护", () =>
        {
            var b = Ready((16, 1, guard), (24, 1, guard), (23, 1, ally),
                (17, 0, Unit("breaker", attack: 20)), (22, 0, scout));
            Equal(true, b.Board.Protects(16, 23));
            Equal(true, b.Board.Protects(24, 23));
            Equal(false, b.Board.Protects(16, 24));
            Accept(b, Hit(b, 17, 16));
            Equal(false, b.Board.Protects(16, 23));
            Equal(true, b.Board.Protects(24, 23));
            Reject(b, Hit(b, 22, 23), FailureReason.Taunted);
            Accept(b, Hit(b, 17, 24));
            Equal(false, b.Board.Protects(24, 23));
            Accept(b, Hit(b, 22, 23));
        });

        Test("守望-5", "主动能力和手牌法术仍可选择受保护者", () =>
        {
            var spell = new CardDefinition("spell", new[]
                { Auto("hit", AbilityTrigger.Unseal, AbilityTargetType.Enemy, damage) });
            var caster = Ranged();
            var b = new BattleRules(new CardDefinition[] { spell, caster, guard, ally });
            b.Spawn(caster.CardId, 0, 22);
            var target = b.Spawn(ally.CardId, 1, 23);
            b.Spawn(guard.CardId, 1, 24);
            Equal(true, b.BeginTurn(0, 1));
            Reject(b, Hit(b, 22, 23), FailureReason.Taunted);
            Accept(b, Cast(b, 22, "mark", 23));
            Equal(1, target.Attack);
            var play = BattleAction.Play(0, spell.CardId);
            play.Targets = new[] { target.Id };
            Accept(b, play);
            Equal(7, target.CurrentHealth);
        });

        Test("守望-6", "后排守卫只保护相邻的场外英雄入口，双方对称", () =>
        {
            foreach (int side in new[] { 0, 1 })
            {
                int home = BoardState.Index(BoardState.BackRow(side), 0);
                var b = new BattleRules(new[] { scout, guard });
                var hero = b.SpawnReserveHero(side, Unit("hero"));
                b.Spawn(guard.CardId, side, home + 2);
                var actor = b.Spawn(scout.CardId, 1 - side, home + 3);
                Equal(true, b.BeginTurn(1 - side, 1));
                Reject(b, b.MeleeAt(actor, BoardState.Reserve(side, 3)), FailureReason.Taunted);
                Accept(b, b.MeleeAt(actor, BoardState.Reserve(side, 4)));
                Equal(8, hero.CurrentHealth);
            }
        });

        var grant = new EffectDefinition(EffectType.GrantKeyword, 0, keyword: UnitKeyword.Vigil);
        var remove = new EffectDefinition(EffectType.RemoveKeyword, 0, keyword: UnitKeyword.Vigil);
        var give = new CardDefinition("giveVigil", new[] { Auto("give", AbilityTrigger.Unseal, AbilityTargetType.Ally, grant) });
        var strip = new CardDefinition("stripVigil", new[] { Auto("strip", AbilityTrigger.Unseal, AbilityTargetType.Enemy, remove) });
        BattleAction Target(CardDefinition card, int owner, UnitState target)
        {
            var action = BattleAction.Play(owner, card.CardId);
            action.Targets = new[] { target.Id };
            return action;
        }

        Test("守望-7", "手牌赋予斥候守望只作用于该副本，重复不叠加，技能移除后立即可以普攻", () =>
        {
            var caster = Ranged(new[] { Active("strip", AbilityTargetType.Enemy, remove) });
            var b = new BattleRules(new[] { give, caster, scout });
            var recipient = b.Spawn(scout.CardId, 0, 24);
            var other = b.Spawn(scout.CardId, 0, 23);
            var enemy = b.Spawn(caster.CardId, 1, 31);
            Equal(true, b.BeginTurn(0, 1));
            Reject(b, Target(give, 0, enemy), FailureReason.NeedAlly);
            var action = Target(give, 0, recipient);
            Equal(true, b.Preview(action).Success);
            Equal(false, recipient.TauntActive);
            var added = Accept(b, action).Events.Single(e => e.Kind == BattleEventType.KeywordGranted);
            Equal((recipient.Id, "Vigil"), (added.TargetId, added.EntryId));
            Equal(false, other.HasKeyword(UnitKeyword.Vigil));
            Equal(false, scout.HasKeyword(UnitKeyword.Vigil));
            Equal(24, b.Board.TauntProtector(23));
            Equal(false, Accept(b, action).Events.Any(e => e.Kind == BattleEventType.KeywordGranted));
            Equal(true, b.BeginTurn(1, 2));
            Reject(b, Hit(b, 31, 23), FailureReason.Taunted);
            var removed = Accept(b, Cast(b, 31, "strip", 24)).Events.Single(e => e.Kind == BattleEventType.KeywordRemoved);
            Equal((recipient.Id, "Vigil"), (removed.TargetId, removed.EntryId));
            Equal(false, recipient.TauntActive);
            Accept(b, Hit(b, 31, 23));
        });

        Test("守望-8", "隐匿中获得守望，显形后与天生守望互不保护，移除天生守望后转为被保护者", () =>
        {
            var veil = new CardDefinition("veil", new[] { Auto("veil", AbilityTrigger.Unseal, AbilityTargetType.Ally,
                new EffectDefinition(EffectType.Stealth, 0, duration: 1)) });
            var b = new BattleRules(new[] { give, strip, veil, scout, guard, ally });
            var hidden = b.Spawn(scout.CardId, 0, 24);
            var innate = b.Spawn(guard.CardId, 0, 23);
            b.Spawn(ally.CardId, 0, 25);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(veil, 0, hidden));
            Accept(b, Target(give, 0, hidden));
            Equal(true, hidden.HasKeyword(UnitKeyword.Vigil));
            Equal(-1, b.Board.TauntProtector(25));
            Equal(true, b.BeginTurn(1, 2));
            Reject(b, Target(strip, 1, hidden), FailureReason.Stealthed);
            Equal(true, b.BeginTurn(0, 3));
            Equal(24, b.Board.TauntProtector(25));
            Equal(-1, b.Board.TauntProtector(23));
            Equal(-1, b.Board.TauntProtector(24));
            Equal(true, b.BeginTurn(1, 4));
            Accept(b, Target(strip, 1, innate));
            Equal(24, b.Board.TauntProtector(23));
            Equal(true, guard.HasKeyword(UnitKeyword.Vigil));
            Equal(false, Accept(b, Target(strip, 1, innate)).Events.Any(e => e.Kind == BattleEventType.KeywordRemoved));
        });

        Test("守望-9", "移除没有的关键词不触发危机感知，有守望时可以规避，冷却期间可被移除", () =>
        {
            var sense = Auto("sense", AbilityTrigger.Passive, AbilityTargetType.Self,
                new EffectDefinition(EffectType.CrisisSense, 100, successCooldown: 2));
            var b = new BattleRules(new[] { give, strip });
            var hero = b.SpawnHero(1, Unit("clown", abilities: new[] { sense }), 24);
            Equal(true, b.BeginTurn(0, 1));
            var action = Target(strip, 0, hero);
            Equal(false, Accept(b, action).Events.Any(e => e.Kind == BattleEventType.Evaded));
            Equal(true, b.BeginTurn(1, 2));
            Accept(b, Target(give, 1, hero));
            Equal(true, b.BeginTurn(0, 3));
            Equal(true, Accept(b, action).Events.Any(e => e.Kind == BattleEventType.Evaded));
            Equal(true, hero.TauntActive);
            Accept(b, action);
            Equal(false, hero.TauntActive);
        });

        Test("守望-10", "人机向友军赋予守望，敌方人机能选择持有该关键词的单位并移除", () =>
        {
            var giver = Ranged(new[] { Active("give", AbilityTargetType.Ally, grant) }, id: "giver");
            var taker = Ranged(new[] { Active("strip", AbilityTargetType.Enemy, remove) }, range: 4, id: "taker");
            var b = Ready((7, 0, giver), (8, 0, scout), (36, 1, taker));
            var unit = b.Board.At(8);
            var assign = new SoloStrategy(b, 0).Next();
            Equal("give", assign?.EntryId);
            Accept(b, assign);
            Equal(true, unit.TauntActive);
            Equal(true, b.BeginTurn(1, 2));
            var revoke = new SoloStrategy(b, 1).Next();
            Equal("strip", revoke?.EntryId);
            Accept(b, revoke);
            Equal(false, unit.TauntActive);
        });
    }
}
