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
    private static void RunFireTests()
    {
        CardDefinition Fire(string name = "fireball", int damage = 2, int duration = 2, int radius = 1) =>
            new(name, new[] { Auto("ignite", AbilityTrigger.Unseal, Cell,
                new EffectDefinition(EffectType.Fire, damage, duration: duration, radius: radius)) },
                baseCost: new(2, 0));
        var fire = Fire();
        var pawn = Unit("pawn");
        UnitDefinition Prey(int health) => new("prey", health, 0, 0, 0, 0, 0, 0, Array.Empty<AbilityDefinition>());
        void Next(BattleRules b) => Equal(true, b.BeginTurn(1 - b.CurrentPlayer, b.TurnNumber + 1));
        ActionResult Ignite(BattleRules b, int center, string id = "fireball") =>
            Accept(b, BattleAction.Play(b.CurrentPlayer, id, center));

        Test("火弹-1", "49 格均可选，裁切角格与边格，非法指定、取消及预览无副作用", () =>
        {
            var b = new BattleRules(new[] { pawn, fire }, gold: 2);
            var hero = b.SpawnReserveHero(1, pawn);
            Equal(true, b.BeginTurn(0, 1));
            Equal((true, false, 0), (fire.TargetsCell, fire.IsAutomaticEvent, fire.PlayTargets.Count));
            string before = Snapshot(b);
            for (int i = 0; i < BoardState.Size; i++)
            {
                Equal(true, b.Preview(BattleAction.Play(0, "fireball", i)).Success);
                var zone = new FireZone(i, 1, 0, 2, 2, 2, 1);
                Equal(true, BoardState.Area(i, 1).SequenceEqual(Enumerable.Range(0, BoardState.TargetCount).Where(zone.Contains)));
            }
            Equal(before, Snapshot(b));
            Equal("0,1,7,8", string.Join(",", BoardState.Area(0, 1)));
            Equal((6, 9, 4), (BoardState.Area(3, 1).Count(), BoardState.Area(24, 1).Count(), BoardState.Area(48, 1).Count()));
            foreach (int cell in new[] { -1, BoardState.Reserve(1, 2), 99 })
                Reject(b, BattleAction.Play(0, "fireball", cell), FailureReason.OutOfBounds);
            var bad = BattleAction.Play(0, "fireball", 3);
            bad.Targets = new[] { hero.Id };
            Reject(b, bad, FailureReason.InvalidTarget);
            var result = Ignite(b, 48);
            Equal(48, result.Events.Single(e => e.Kind == BattleEventType.Fire).Cell);
            Equal(0, b.Player(0).Gold);
            Reject(b, BattleAction.Play(0, "fireball", 48), FailureReason.Gold);
            Next(b);
            Equal(10, hero.CurrentHealth);
        });

        Test("火弹-2", "只烧回合方，隐匿不免伤，离开后不追踪，走进火区不立即受伤", () =>
        {
            var b = new BattleRules(new[] { pawn, fire });
            var hidden = b.Spawn("pawn", 1, 24);
            var ally = b.Spawn("pawn", 0, 23);
            var late = b.Spawn("pawn", 1, 26);
            hidden.GrantStealth(2);
            Equal(true, b.BeginTurn(0, 1));
            Ignite(b, 24);
            Equal((10, 10, 2), (hidden.CurrentHealth, ally.CurrentHealth, hidden.StealthTurns));
            Next(b);
            Equal((8, 10, 1), (hidden.CurrentHealth, ally.CurrentHealth, hidden.StealthTurns));
            Equal((2, 1), (b.Fires.Single().TurnsP1, b.Fires.Single().TurnsP2));
            Accept(b, BattleAction.Move(1, hidden.Id, 17, 10));
            Accept(b, BattleAction.Move(1, late.Id, 25));
            Equal(10, late.CurrentHealth);
            Next(b);
            Equal((8, 8, 10), (hidden.CurrentHealth, ally.CurrentHealth, late.CurrentHealth));
            Next(b);
            Equal((8, 8, 8), (hidden.CurrentHealth, ally.CurrentHealth, late.CurrentHealth));
            Equal(true, b.IsBurning(24) && b.FireAt(24, 1) == null);
            Next(b);
            Equal((6, 8, false), (ally.CurrentHealth, late.CurrentHealth, b.IsBurning(24)));
            Next(b);
            Equal(8, late.CurrentHealth);
        });

        Test("火弹-3", "不同强度、半径与来源独立计时，最高伤害只算一次，强火消失后弱火继续", () =>
        {
            var b = new BattleRules(new[] { pawn, fire, Fire("strong", 5, 1, 0) });
            var target = b.Spawn("pawn", 1, 24);
            var outer = b.Spawn("pawn", 1, 25);
            var shield = b.Spawn("pawn", 1, 17);
            shield.GrantShield();
            Equal(true, b.BeginTurn(0, 1));
            Ignite(b, 24, "strong");
            Ignite(b, 24);
            Ignite(b, 17);
            Equal(3, b.Fires.Count());
            Next(b);
            Equal((5, 8, 10, false), (target.CurrentHealth, outer.CurrentHealth, shield.CurrentHealth, shield.HasShield));
            Equal(2, b.LastResult.Events.Count(e => e.Kind == BattleEventType.Damage));
            Equal(2, b.FireAt(24, 1).Damage);
            Next(b);
            Equal(2, b.Fires.Count());
            Next(b);
            Equal((3, 6, 8), (target.CurrentHealth, outer.CurrentHealth, shield.CurrentHealth));
            Next(b);
            Equal(false, b.Fires.Any());
        });

        Test("火弹-4", "被反制仍付费，原地不留火，法术不能携带施法者或指定单位", () =>
        {
            var b = new BattleRules(new[] { fire, pawn }, gold: 2);
            var actor = b.Spawn("pawn", 0, 0);
            Equal(true, b.BeginTurn(0, 1));
            var bad = BattleAction.Play(0, "fireball", 0);
            bad.SourceId = actor.Id;
            Reject(b, bad, FailureReason.InvalidTarget);
            b.Player(0).AddCounter(CardType.Event);
            var result = Ignite(b, 0);
            Equal(true, result.Events.Any(e => e.Kind == BattleEventType.Countered));
            Equal((0, false), (b.Player(0).Gold, b.Fires.Any()));
            Throws<ArgumentException>(() => Fire(duration: 0));
            Throws<ArgumentException>(() => Auto("bad", AbilityTrigger.Unseal, Enemy, fire.FireEffect));
            Throws<ArgumentException>(() => Auto("bad", AbilityTrigger.Unseal, Cell, damage));
            Throws<NotSupportedException>(() => Auto("bad", AbilityTrigger.TurnStart, Cell, fire.FireEffect));
        });

        Test("火弹-5", "同一批灼烧先扣护甲，英雄致死立即终局，场外英雄不受波及", () =>
        {
            var b = new BattleRules(new[] { fire, pawn });
            var hero = b.SpawnHero(1, pawn, 0);
            hero.LoseHealth(8);
            var ally = b.Spawn("pawn", 1, 8);
            ally.ChangeArmor(1);
            Equal(true, b.BeginTurn(0, 1));
            Ignite(b, 0);
            Next(b);
            Equal((true, 0, true, 9, 0), (b.IsFinished, b.WinnerId, hero.IsDead, ally.CurrentHealth, ally.CurrentArmor));
            Equal(1, b.LastResult.Events.Count(e => e.Kind == BattleEventType.MatchEnded));
            Equal(false, b.BeginTurn(0, 3));
        });

        Test("火弹-6", "人机可以瞄准隐匿单位脚下的格子并避开友军", () =>
        {
            var b = new BattleRules(new[] { fire, pawn });
            var deck = new[] { "fireball" };
            b.PrepareDecks(deck, deck, new DeckRules(1, 0, 10, false, 1, 10, 10, false), 1);
            b.Spawn("pawn", 1, 24).GrantStealth(2);
            b.Spawn("pawn", 0, 23);
            Equal(true, b.BeginTurn(0, 1));
            var play = new SoloStrategy(b, 0).Next();
            Equal("fireball", play.CardId);
            Accept(b, play);
            Equal((true, false), (b.IsBurning(24), b.IsBurning(23)));
        });

        Test("火弹-7", "回合初危机感知先于护罩，触发当回合保留完整冷却", () =>
        {
            const string sense = "crisisSense";
            var passive = Auto(sense, AbilityTrigger.Passive, Self,
                new EffectDefinition(EffectType.CrisisSense, 100, successCooldown: 2));
            var b = new BattleRules(new[] { Fire(duration: 3) });
            var hero = b.SpawnHero(1, Unit("clown", abilities: new[] { passive }), 24);
            hero.GrantShield();
            Equal(true, b.BeginTurn(0, 1));
            Ignite(b, 24);
            Next(b);
            Equal(hero.Id, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Evaded).SourceId);
            Equal((10, true, 1, 2), (hero.CurrentHealth, hero.HasShield, hero.Uses(sense), hero.ScryCooldown(sense)));
            Next(b);
            Equal(2, hero.ScryCooldown(sense));
            Next(b);
            Equal(hero.Id, b.LastResult.Events.Single(e => e.Kind == BattleEventType.ShieldBroken).TargetId);
            Equal((10, false, 1, 1), (hero.CurrentHealth, hero.HasShield, hero.Uses(sense), hero.ScryCooldown(sense)));
            Next(b);
            Next(b);
            Equal((10, 2, 2), (hero.CurrentHealth, hero.Uses(sense), hero.ScryCooldown(sense)));
        });

        Test("火弹-8", "灰山羊只受所属方火焰伤害，重叠的敌方强火不影响伤害与刷新计时", () =>
        {
            var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8,
                new[] { Active("knife", Enemy, damage) }, recipe: new AdvancementRecipe());
            var seer = new UnitDefinition("seer", 30, 2, 0, 2, 1, 1, 0, new[] { Active("scry", Owner,
                new EffectDefinition(EffectType.Scry, 3)) }, cardAffiliation: new(CardAffiliationType.Pathway, PathwayType.Fool),
                digestionLimit: 1, digestionInterval: 1, advancement: step);
            var b = new BattleRules(new[] { fire, Fire("strong", 8, 4) });
            var hero = b.SpawnReserveHero(0, seer);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, BattleAction.SeekMaterials(0, hero.Id));
            var materials = b.Materials(0);
            int cell = materials.GoatCell;
            var goat = b.Board.At(cell);
            Next(b);
            Ignite(b, cell, "strong");
            Equal(true, b.FireFor(goat, 0) == null && b.FireFor(goat, 1) == null);
            Next(b);
            Equal((5, 4, 4), (goat.CurrentHealth, materials.GoatTurns, materials.RoseTurns));

            Ignite(b, cell);
            int ownSource = b.Fires.Single(f => f.OwnerId == 0).SourceId;
            Equal(ownSource, b.FireFor(goat, 0).SourceId);
            foreach (int health in new[] { 3, 1 })
            {
                Next(b);
                Next(b);
                var hit = b.LastResult.Events.Single(e => e.Kind == BattleEventType.Damage);
                Equal((ownSource, goat.Id, 2), (hit.SourceId, hit.TargetId, hit.Amount));
                Equal((health, 5), (goat.CurrentHealth, materials.GoatTurns));
            }
            Next(b);
            Next(b);
            Equal((1, 4, 1, false), (goat.CurrentHealth, materials.GoatTurns, materials.RoseTurns, materials.HasCrystal));
        });

        Test("火弹-9", "中立生物在双方回合开始均受火伤，重叠不叠加，掉落归致死回合方，双方快照还原存活与死亡", () =>
        {
            var guard = new UnitDefinition("guard", 10, 1, 0, 1, 1, 1, 0, Array.Empty<AbilityDefinition>(),
                cardAffiliation: new(CardAffiliationType.Neutral));
            var cards = new[] { fire, Prey(5), guard };
            var b = new BattleRules(cards, capacity: 1);
            var prey = b.SpawnNeutral("prey", 24);
            var ally = b.Spawn("guard", 0, 23);
            Equal((true, false), (ally.Card.CardAffiliation.IsNeutral, ally.IsNeutralCreature));
            Equal((true, -1, false), (prey.IsNeutralCreature, prey.OwnerId, prey.HasActionsLeft));
            Equal(ally, b.FirstAlly(0));
            Equal(true, b.BeginTurn(0, 1));
            Throws<ArgumentException>(() => b.SpawnNeutral("prey", 17));
            Ignite(b, 24);
            Ignite(b, 24);
            Equal((5, -1), (prey.CurrentHealth, prey.DropOwnerId));
            var json = new JsonSerializerOptions { IncludeFields = true };
            var mirrors = new[] { new BattleRules(cards), new BattleRules(cards) };
            for (int turn = 2; turn <= 4; turn++)
            {
                Next(b);
                Equal((Math.Max(0, 5 - 2 * (turn - 1)), turn == 4 ? 1 : -1, turn == 4),
                    (prey.CurrentHealth, prey.DropOwnerId, prey.IsDead));
                Equal(0, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Damage && e.TargetId == prey.Id).PlayerId);
                for (int seat = 0; seat < 2; seat++)
                {
                    var mirror = mirrors[seat];
                    string data = JsonSerializer.Serialize(BattleSnapshot.Capture(b, seat), json);
                    JsonSerializer.Deserialize<BattleSnapshot>(data, json).Apply(mirror, seat);
                    var copy = mirror.GetUnit(prey.Id);
                    Equal((true, -1, prey.CurrentHealth, prey.DropOwnerId, prey.IsDead),
                        (copy.IsNeutralCreature, copy.OwnerId, copy.CurrentHealth, copy.DropOwnerId, copy.IsDead));
                    Equal(prey.IsDead ? null : copy, mirror.Board.At(24));
                    Equal((0, false), (mirror.Player(seat).DiscardCount, mirror.Materials(seat).HasCrystal));
                }
            }
            Equal(1, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Died).PlayerId);
            Equal(false, b.LastResult.Events.Any(e => e.Kind == BattleEventType.CrystalCollected));
            Next(b);
            Equal((1, 6), (prey.DropOwnerId, ally.CurrentHealth));
        });

        Test("中立猎物", "双方可普攻和施法，双方均被挡线，辅助效果不可指定，掉落只归最后一击", () =>
        {
            var b = new BattleRules(new[] { Prey(5), Ranged() });
            var prey = b.SpawnNeutral("prey", 24);
            var p1 = b.Spawn("caster", 0, 23);
            var p2 = b.Spawn("caster", 1, 25);
            Equal(true, b.BeginTurn(0, 1));
            Reject(b, Cast(b, 23, "hit", 25), FailureReason.Blocked);
            Reject(b, Cast(b, 23, "heal", 24), FailureReason.NeedAlly);
            Accept(b, Hit(b, 23, 24));
            Equal((3, -1, 10), (prey.CurrentHealth, prey.DropOwnerId, p1.CurrentHealth));
            Next(b);
            Reject(b, Cast(b, 25, "hit", 23), FailureReason.Blocked);
            Equal(true, b.Preview(Hit(b, 25, 24)).Success);
            Accept(b, Cast(b, 25, "hit", 24));
            Equal((true, 1, 10), (prey.IsDead, prey.DropOwnerId, p2.CurrentHealth));
            Equal(true, b.Preview(Cast(b, 25, "hit", 23)).Success);
        });

        Test("火弹-10", "人机估算中立生物掉落，避免把最后一击送给对方", () =>
        {
            foreach (int health in new[] { 2, 4, 5, 8 })
            {
                var b = new BattleRules(new[] { fire, Prey(health) });
                var prey = b.SpawnNeutral("prey", 24);
                var deck = new[] { "fireball" };
                b.PrepareDecks(deck, deck, new DeckRules(1, 0, 10, false, 1, 10, 10, false), 1);
                Equal(true, b.BeginTurn(0, 1));
                var action = new SoloStrategy(b, 0).Next();
                Equal(health is 4 or 8, action != null);
                if (action == null)
                    continue;
                Accept(b, action);
                for (int i = 0; i < 4; i++)
                    Next(b);
                Equal((true, 0), (prey.IsDead, prey.DropOwnerId));
            }
        });
    }
}
