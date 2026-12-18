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
    private static void RunClownCardTests()
    {
        AbilityDefinition Ability(string id, AbilityTrigger trigger, AbilityTargetType target, params EffectDefinition[] effects) =>
            new(id, 1, trigger, new[] { target }, effects);
        CardDefinition Spell(string id, AbilityTargetType target, params EffectDefinition[] effects) =>
            new(id, new[] { Ability(id, AbilityTrigger.Unseal, target, effects) }, baseCost: new ResourceCost(1, 0));
        var sense = Auto("sense", AbilityTrigger.Passive, Self, new EffectDefinition(EffectType.CrisisSense, 25));
        var clown = Unit("clown", abilities: new[] { sense });
        var stunt = Unit("stunt", abilities: new[] { Ability("double", AbilityTrigger.HeroProtected, Self,
            new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { Attack = 1, MaxHealth = 1 }),
            new EffectDefinition(EffectType.Heal, 1)) });
        var throwKnife = new AbilityDefinition("throw", 2, AbilityTrigger.Activate, new[] { EnemyCharacter },
            new[] { new OnceDamageEffectDefinition(2) }, chargeCost: 1);
        var assistant = new UnitDefinition("assistant", 4, 2, 0, 1, 1, 1, 3, new[] { throwKnife },
            ActionType.Ranged, chargeRules: new[] { new ChargeRule(ChargeTrigger.Deployed), new ChargeRule(ChargeTrigger.PreciseKill) });
        var cards = new CardDefinition[]
        {
            stunt, assistant, Unit("opponent"),
            Unit("dancer", attack: 3, distance: 1, moves: 1, abilities: new[] {
                Auto("step", AbilityTrigger.ActiveMove, Self, new EffectDefinition(EffectType.StepAttack, 1, duration: 3))
            }),
            new UnitDefinition("three", 2, 1, 1, 1, 1, 1, 0, Array.Empty<AbilityDefinition>()),
            new UnitDefinition("two", 2, 1, 0, 1, 1, 1, 0, Array.Empty<AbilityDefinition>()),
            Spell("preview", AbilityTargetType.Hero, new EffectDefinition(EffectType.Armor, 2),
                new EffectDefinition(EffectType.ReduceCrisisCooldown, 1)),
            Spell("danger", AbilityTargetType.Hero, new EffectDefinition(EffectType.EnsureCrisis, 100)),
            Spell("finale", Enemy, damage, new EffectDefinition(EffectType.ReplayOnPrecision, 2)),
            Spell("roll", Ally, new EffectDefinition(EffectType.TemporaryMovement, 2)),
            new CardDefinition("curtain", new[]
            {
                new AbilityDefinition("veil", 1, AbilityTrigger.Unseal, new[] { Ally, Owner }, new[]
                {
                    new EffectDefinition(EffectType.RetreatStealth, 0, duration: 1),
                    new EffectDefinition(EffectType.Draw, 1, targetIndex: 1)
                })
            })
        };
        BattleAction Play(BattleRules b, string id, int target)
        {
            int copy = b.Player(b.CurrentPlayer).Hand.FirstOrDefault(c => c.Card.CardId == id)?.Id ?? 0;
            var action = BattleAction.Play(b.CurrentPlayer, id, handId: copy);
            action.Targets = new[] { target };
            return action;
        }
        BattleRules Mirror(BattleRules b, int owner)
        {
            var copy = new BattleRules(cards);
            if (b.Hero(0) != null) copy.SpawnReserveHero(0, b.Hero(0).Definition);
            if (b.Hero(1) != null) copy.SpawnReserveHero(1, b.Hero(1).Definition);
            var options = new JsonSerializerOptions { IncludeFields = true };
            var wire = JsonSerializer.Serialize(BattleSnapshot.Capture(b, owner), options);
            JsonSerializer.Deserialize<BattleSnapshot>(wire, options).Apply(copy, owner);
            return copy;
        }

        Test("生死一线", "下次判定必定规避，先于护罩，无冷却时才能强化，替身演员受益不受扮演次数限制", () =>
        {
            var b = new BattleRules(cards);
            var hero = b.SpawnHero(0, clown, 1);
            var helper = b.Spawn("stunt", 0, 0);
            b.Spawn("opponent", 1, 2);
            hero.GrantShield();
            Equal(true, b.BeginTurn(0, 1));
            var prime = BattleAction.Play(0, "danger");
            Accept(b, prime);
            Equal(true, Mirror(b, 1).Hero(0).CrisisPrimed);
            Reject(b, prime, FailureReason.CrisisUnavailable);
            Accept(b, Hit(b, 1, 2));
            Equal((false, true, 2, 3, 11, 11), (hero.CrisisPrimed, hero.HasShield, hero.ScryCooldown("sense"),
                helper.Attack, helper.CurrentHealth, helper.MaxHealth));
            Reject(b, prime, FailureReason.CrisisUnavailable);
            Accept(b, BattleAction.Play(0, "preview"));
            Equal((2, 1), (hero.CurrentArmor, hero.ScryCooldown("sense")));
            Accept(b, Hit(b, 1, 2));
            Equal((false, 2, 4), (hero.HasShield, hero.CurrentArmor, helper.Attack));
            Equal(true, b.BeginTurn(1, 2));
            Accept(b, Hit(b, 2, 1));
            Equal((10, 0, 5), (hero.CurrentHealth, hero.CurrentArmor, helper.Attack));
            Accept(b, Hit(b, 2, 1));
            Equal((8, 5), (hero.CurrentHealth, helper.Attack));
        });

        Test("危险预演", "场外英雄也能强化，回合开始自动过期，未装备危机感知也能单独获得护甲", () =>
        {
            var b = new BattleRules(cards);
            var hero = b.SpawnReserveHero(0, clown);
            var other = b.SpawnReserveHero(1, Unit("other"));
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, BattleAction.Play(0, "danger"));
            Equal(true, b.BeginTurn(1, 2));
            Equal(true, hero.CrisisPrimed);
            Reject(b, BattleAction.Play(1, "danger"), FailureReason.CrisisUnavailable);
            Accept(b, BattleAction.Play(1, "preview"));
            Equal(2, other.CurrentArmor);
            Equal(true, b.BeginTurn(0, 3));
            Equal(false, hero.CrisisPrimed);
        });

        Test("钢丝舞者", "翻滚延长接敌路线并在普攻前增攻，分段移动最多加三攻；帷幕只接受攻后移动并抽一张", () =>
        {
            var b = new BattleRules(cards);
            var actor = b.Spawn("dancer", 0, 0);
            var foe = b.Spawn("opponent", 1, 3);
            var ids = new[] { "roll", "roll", "curtain", "opponent" };
            b.PrepareDecks(ids, ids, new DeckRules(3, 0, 10, false, 0, 10, 10, false), 9);
            Equal(true, b.BeginTurn(0, 1));
            var veil = Play(b, "curtain", actor.Id);
            Reject(b, veil, FailureReason.NeedAlly);
            Accept(b, Play(b, "roll", actor.Id));
            Equal(3, actor.MovementRange);
            Accept(b, BattleAction.Approach(0, actor.Id, foe.Id, 1, 2));
            Equal((5, 5), (actor.Attack, foe.CurrentHealth));
            Reject(b, veil, FailureReason.NeedAlly);
            Accept(b, Play(b, "roll", actor.Id));
            Equal(2, actor.MovementRange);
            Accept(b, BattleAction.Move(0, actor.Id, 1, 0));
            Equal(6, actor.Attack);
            var mirror = Mirror(b, 0);
            Equal((6, true), (mirror.GetUnit(actor.Id).Attack, mirror.Preview(veil).Success));
            Accept(b, veil);
            Equal((1, "opponent"), (actor.StealthTurns, b.Player(0).Hand.Single().Card.CardId));
            Equal(true, b.BeginTurn(1, 2));
            Equal((3, true), (actor.Attack, actor.IsStealthed));
            Equal(true, b.BeginTurn(0, 3));
            Equal(false, actor.IsStealthed);
        });

        Test("飞刀助手", "启封获得一点共鸣，驱动造成两点伤害，若精准击杀则补回一点并可继续驱动", () =>
        {
            var b = new BattleRules(cards);
            var foe = b.Spawn("two", 1, 7);
            b.Spawn("opponent", 0, 1);
            var behind = b.Spawn("opponent", 1, 14);
            b.Spawn("opponent", 1, 28);
            var hidden = b.Spawn("opponent", 1, 8);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, BattleAction.Play(0, "assistant", 0));
            var helper = b.Board.At(0);
            Equal(1, helper.Charges);
            Reject(b, Cast(b, 0, "throw", 7), FailureReason.Sleeping);
            Equal(true, b.BeginTurn(1, 2) && b.BeginTurn(0, 3));
            hidden.GrantStealth(1);
            Reject(b, Cast(b, 0, "throw", 1), FailureReason.NeedEnemy);
            Reject(b, Cast(b, 0, "throw", 14), FailureReason.Blocked);
            Reject(b, Cast(b, 0, "throw", 28), FailureReason.OutOfRange);
            Reject(b, Cast(b, 0, "throw", 8), FailureReason.Stealthed);
            Equal((1, FailureReason.None), (helper.Charges, b.PreviewAbility(helper, throwKnife)));
            Accept(b, Cast(b, 0, "throw", 7));
            Equal((true, 1), (foe.IsDead, helper.Charges));
            Accept(b, Cast(b, 0, "throw", 14));
            Equal((8, 0), (behind.CurrentHealth, helper.Charges));
            Reject(b, Cast(b, 0, "throw", 14), FailureReason.NotEnoughCharges);
        });

        Test("飞刀选敌", "人机与联机预览均可指定敌方场外英雄", () =>
        {
            var b = new BattleRules(cards);
            var hero = b.SpawnReserveHero(1, Unit("enemyHero"));
            var helper = b.Spawn("assistant", 0, 28);
            Equal(true, b.BeginTurn(0, 1));
            var next = new SoloStrategy(b, 0).Next();
            Equal(("throw", hero.Id), (next.EntryId, next.Targets.Single()));
            var mirror = Mirror(b, 0);
            Equal(FailureReason.None, mirror.PreviewAbility(mirror.GetUnit(helper.Id), throwKnife));
            Equal(true, mirror.Preview(next).Success);
            Accept(b, next);
            Equal((8, 0), (hero.CurrentHealth, helper.Charges));
        });

        Test("压轴表演", "精准击杀后最多追击两次，不重复付费或出牌，每次精确伤害独立提供共鸣", () =>
        {
            var b = new BattleRules(cards);
            var helper = b.Spawn("assistant", 0, 0);
            var a = b.Spawn("three", 1, 1);
            var c = b.Spawn("three", 1, 2);
            var d = b.Spawn("three", 1, 3);
            var e = b.Spawn("two", 1, 7);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Play(b, "finale", a.Id));
            Equal((2, 3, 2), (b.PendingReplays, b.PendingGoldDamage, helper.Charges));
            Reject(b, Play(b, "finale", c.Id), FailureReason.Busy);
            Reject(b, BattleAction.GoldTarget(0, helper.Id), FailureReason.NeedEnemy);
            var next = BattleAction.GoldTarget(0, c.Id);
            var mirror = Mirror(b, 0);
            Equal((2, true, true), (mirror.PendingReplays, mirror.Preview(next).Success,
                mirror.Preview(BattleAction.GoldTarget(0, 0)).Success));
            var result = Accept(b, next);
            Equal(false, result.Events.Any(x => x.Kind == BattleEventType.Played));
            Equal(1, b.PendingReplays);
            Accept(b, BattleAction.GoldTarget(0, d.Id));
            Equal((false, 9, 4), (b.HasPendingGoldTarget, b.Player(0).Gold, helper.Charges));
            Reject(b, BattleAction.GoldTarget(0, e.Id), FailureReason.InvalidTarget);
            Accept(b, Cast(b, 0, "throw", 7));
            Equal((true, 4), (e.IsDead, helper.Charges));
        });

        Test("人机追击", "电脑优先精准击杀，敌方全体隐匿后能主动放弃剩余追击", () =>
        {
            var b = new BattleRules(cards);
            var a = b.Spawn("three", 1, 1);
            var c = b.Spawn("two", 1, 2);
            var d = b.Spawn("three", 1, 3);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Play(b, "finale", a.Id));
            var bot = new SoloStrategy(b, 0);
            var next = bot.Next();
            Equal(d.Id, next.Targets.Single());
            Accept(b, next);
            c.GrantStealth(1);
            Accept(b, bot.Next());
            Equal((false, false), (b.HasPendingGoldTarget, c.IsDead));
        });

        Test("追击收尾", "放弃、超时或非精准击杀终止追击，不能对隐匿目标追加伤害", () =>
        {
            foreach (string exit in new[] { "skip", "timeout", "overkill", "hidden" })
            {
                var b = new BattleRules(cards);
                var a = b.Spawn("three", 1, 1);
                var c = b.Spawn("two", 1, 2);
                var hero = b.SpawnReserveHero(1, Unit("other"));
                Equal(true, b.BeginTurn(0, 1));
                Accept(b, Play(b, "finale", a.Id));
                if (exit == "timeout")
                    Equal(true, b.ExpireTurn());
                else if (exit == "overkill")
                    Accept(b, BattleAction.GoldTarget(0, c.Id));
                else
                {
                    if (exit == "hidden")
                    {
                        c.GrantStealth(1);
                        Reject(b, BattleAction.GoldTarget(0, c.Id), FailureReason.Stealthed);
                    }
                    Accept(b, BattleAction.GoldTarget(0, 0));
                }
                Equal((false, 10, exit == "overkill"), (b.HasPendingGoldTarget, hero.CurrentHealth, c.IsDead));
            }
        });
    }
}
