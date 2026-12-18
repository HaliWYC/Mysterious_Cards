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
    private static void RunClownActTests()
    {
        var agile = Auto("agile", AbilityTrigger.Advance, Self, new EffectDefinition(EffectType.Modify, 0,
            modifiers: new UnitStatModifiers { MovementRange = 1, MovesPerTurn = 1, SharedMovement = true }));
        var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8, new[] { agile }, digestionLimit: 12);
        var seer = new UnitDefinition("seer", 30, 2, 2, 2, 1, 1, 0, Array.Empty<AbilityDefinition>(),
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
            digestionLimit: 1, digestionInterval: 1, advancement: step);
        var cards = new CardDefinition[]
        {
            new UnitDefinition("fragile", 1, 2, 1, 1, 1, 1, 0, Array.Empty<AbilityDefinition>()),
            new UnitDefinition("neutral", 2, 0, 0, 0, 0, 0, 0, Array.Empty<AbilityDefinition>()),
            Unit("foe"), Unit("ally", armor: 2),
            new("bolt", new[] { Auto("bolt", AbilityTrigger.Unseal, Enemy, new OnceDamageEffectDefinition(2)) }),
            new("excess", new[] { Auto("excess", AbilityTrigger.Unseal, Enemy, damage) })
        };
        BattleRules Arena()
        {
            var game = new BattleRules(cards);
            game.SpawnHero(0, seer, 10);
            return game;
        }
        BattleRules Start(Action<BattleRules> deploy = null)
        {
            var game = Arena();
            deploy?.Invoke(game);
            Equal(true, game.BeginTurn(0, 1));
            Accept(game, BattleAction.Advance(0, game.Hero(0).Id, agile.EntryId));
            return game;
        }
        BattleAction Spell(BattleRules game, string id, int cell)
        {
            var play = BattleAction.Play(game.CurrentPlayer, id);
            play.Targets = new[] { game.Board.At(cell).Id };
            return play;
        }

        Test("小丑三守则", "走近普攻分别触发精准击杀与反击免伤，脱离后刀尖起舞再加两点，镜像保留分段步幅", () =>
        {
            var game = Start(b => { b.Spawn("fragile", 1, 23); b.Spawn("foe", 1, 25); });
            var hero = game.Hero(0);
            Equal((12, 0, 2, 3), (hero.DigestionLimit, hero.Digestion, hero.MovesLeft, hero.MovementRange));
            var approach = BattleAction.Approach(0, hero.Id, game.Board.At(23).Id, 17);
            var before = Snapshot(game);
            Equal(true, game.Preview(approach).Success);
            Equal(before, Snapshot(game));
            var result = Accept(game, approach);
            Equal(2, result.Events.Count(e => e.Kind == BattleEventType.ClownAct));
            Equal((2, 1, 2, false), (hero.Digestion, hero.MovesLeft, hero.MovementRange, hero.Turn.MovedAfterAttack));
            Equal(ClownAct.Precision | ClownAct.Safe, hero.CompletedActs);
            var retreat = BattleAction.Move(0, hero.Id, 10, 3);
            var options = new JsonSerializerOptions { IncludeFields = true };
            for (int viewer = 0; viewer < 2; viewer++)
            {
                var mirror = Arena();
                string wire = JsonSerializer.Serialize(BattleSnapshot.Capture(game, viewer), options);
                JsonSerializer.Deserialize<BattleSnapshot>(wire, options).Apply(mirror, viewer);
                var copy = mirror.Hero(0);
                Equal((hero.CompletedActs, DanceStep.Attacked, 1, 2),
                    (copy.CompletedActs, copy.Turn.Dance, copy.Turn.StepsMoved, copy.MovementRange));
                Equal(viewer == 0, mirror.Preview(retreat).Success);
            }
            Reject(game, BattleAction.Move(0, hero.Id, 10, 3, 2), FailureReason.OutOfRange);
            var dance = Accept(game, retreat).Events.Single(e => e.Kind == BattleEventType.ClownAct);
            Equal(("Dance", 2, 4, 0, true), (dance.EntryId, dance.Amount, hero.Digestion, hero.MovesLeft,
                hero.Turn.MovedAfterAttack));
            Equal(true, game.BeginTurn(1, 2));
            Equal(ClownAct.None, hero.CompletedActs);
            Equal(true, game.BeginTurn(0, 3));
            Equal((4, 2, 3, false), (hero.Digestion, hero.MovesLeft, hero.MovementRange, hero.Turn.MovedAfterAttack));
        });

        Test("精准击杀", "伤害恰好穿透护甲才计，过量及材料不计，同一回合多次击杀只加一点", () =>
        {
            var game = Start(b =>
            {
                b.SpawnNeutral("neutral", 16);
                foreach (int cell in new[] { 23, 24, 25, 26 })
                    b.Spawn("fragile", 1, cell);
            });
            bool Kill(int cell, string spell = "bolt") => Accept(game, Spell(game, spell, cell))
                .Events.Single(e => e.Kind == BattleEventType.Damage).PreciseKill;
            Equal(false, Kill(16));
            Equal(false, Kill(23, "excess"));
            Equal(0, game.Hero(0).Digestion);
            Equal(true, Kill(24));
            Equal(true, Kill(25));
            Equal(1, game.Hero(0).Digestion);
            Equal(true, game.BeginTurn(1, 2));
            Equal(true, game.BeginTurn(0, 3));
            Equal(true, Kill(26));
            Equal(2, game.Hero(0).Digestion);
        });

        Test("有惊无险", "法术被挡不算普攻，友军护甲和护罩挡下多次普攻共计一点，下个回合可再触发", () =>
        {
            var game = Start(b => { b.Spawn("foe", 1, 17); b.Spawn("ally", 0, 16); });
            var hero = game.Hero(0);
            Equal(true, game.BeginTurn(1, 2));
            Accept(game, Spell(game, "bolt", 10));
            Equal(0, hero.Digestion);
            hero.GrantShield();
            Accept(game, Hit(game, 17, 10));
            Equal((1, false), (hero.Digestion, hero.HasShield));
            Accept(game, Hit(game, 17, 16));
            Equal(1, hero.Digestion);
            Equal(true, game.BeginTurn(0, 3));
            hero.GrantShield();
            Accept(game, Hit(game, 10, 17));
            Equal(2, hero.Digestion);
        });

        Test("刀尖起舞", "仅有一名敌人、缺少普攻或原地发起普攻都不能完成，跨回合不保留入场资格", () =>
        {
            foreach (string mode in new[] { "one", "skip", "alreadyNear", "later" })
            {
                var game = Start(b =>
                {
                    b.Spawn("foe", 1, 23);
                    if (mode != "one")
                        b.Spawn("foe", 1, mode == "alreadyNear" ? 18 : 25);
                });
                var hero = game.Hero(0);
                Accept(game, BattleAction.Move(0, hero.Id, 17));
                if (mode == "later")
                {
                    Equal(true, game.BeginTurn(1, 2));
                    Equal(true, game.BeginTurn(0, 3));
                }
                if (mode != "skip")
                    Accept(game, Hit(game, 17, 23));
                Accept(game, BattleAction.Move(0, hero.Id, 9));
                Equal(ClownAct.None, hero.CompletedActs & ClownAct.Dance);
            }
        });

        Test("共享步幅", "一次走满后不再免费移动，临时步幅只消耗一次，分两次时可保留到后半段", () =>
        {
            var game = Start();
            var hero = game.Hero(0);
            Accept(game, BattleAction.Move(0, hero.Id, 9, 8, 7));
            Reject(game, BattleAction.Move(0, hero.Id, 0), FailureReason.NoMoves);
            hero.GrantTemporaryMovement(2);
            Equal((1, 2), (hero.MovesLeft, hero.MovementRange));
            Accept(game, BattleAction.Move(0, hero.Id, 0));
            Equal((0, 0), (hero.MovesLeft, hero.TemporaryMovement));
            Equal(true, game.BeginTurn(1, 2));
            Equal(true, game.BeginTurn(0, 3));
            hero.GrantTemporaryMovement(2);
            Accept(game, BattleAction.Move(0, hero.Id, 1));
            Equal((1, 4), (hero.MovesLeft, hero.MovementRange));
            Accept(game, BattleAction.Move(0, hero.Id, 2, 3, 4, 5));
            Equal((0, 0, 5), (hero.MovesLeft, hero.TemporaryMovement, hero.Turn.StepsMoved));
        });

        Test("消化上限", "小丑自然消化周期独立，刀尖起舞不能超过12点", () =>
        {
            var game = Start(b => { b.Spawn("foe", 1, 23); b.Spawn("foe", 1, 25); });
            var hero = game.Hero(0);
            for (int turn = 2; turn <= 45; turn++)
                Equal(true, game.BeginTurn(1 - game.CurrentPlayer, turn));
            Equal(11, hero.Digestion);
            hero.ChangeArmor(-2);
            Accept(game, BattleAction.Approach(0, hero.Id, game.Board.At(23).Id, 17));
            var dance = Accept(game, BattleAction.Move(0, hero.Id, 10)).Events.Single(e => e.Kind == BattleEventType.ClownAct);
            Equal((1, 12, true), (dance.Amount, hero.Digestion, hero.DigestionComplete));
        });
    }
}
