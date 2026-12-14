using System.Linq;
using Mysterious_Cards.Combat;

internal static partial class CombatTests
{
    private static void RunApproachTests()
    {
        Test("接敌结算", "走两格与互伤共用一次结算，预览不移动也不扣次", () =>
        {
            var battle = Ready((37, 0, Unit("scout", moves: 1)), (16, 1, Unit("foe")));
            var actor = battle.Board.At(37);
            var target = battle.Board.At(16);
            var path = battle.Board.FindApproachPath(37, 16);
            var action = BattleAction.Approach(0, actor.Id, target.Id, path);
            Equal(ActionKind.Melee, action.Kind);
            Equal("30,23", string.Join(",", action.Path));
            Equal(target.Id, action.Targets.Single());

            var before = Snapshot(battle);
            var last = battle.LastResult;
            var preview = battle.Preview(action);
            Equal(true, preview.Success);
            Equal(0, preview.Events.Count);
            Equal(last, battle.LastResult);
            Equal(before, Snapshot(battle));

            var result = Accept(battle, action);
            var events = result.Events.Where(e => e.Kind == BattleEventType.Moved ||
                e.Kind == BattleEventType.Melee || e.Kind == BattleEventType.Counter).ToArray();
            Equal("Moved,Melee,Counter", string.Join(",", events.Select(e => e.Kind)));
            Equal((actor.Id, 23), (events[0].SourceId, events[0].Cell));
            Equal((actor.Id, target.Id), (events[1].SourceId, events[1].TargetId));
            Equal((target.Id, actor.Id), (events[2].SourceId, events[2].TargetId));
            Equal(null, battle.Board.At(37));
            Equal(null, battle.Board.At(30));
            Equal(actor, battle.Board.At(23));
            Equal(target, battle.Board.At(16));
            Equal((8, 8), (actor.CurrentHealth, target.CurrentHealth));
            Equal((1, 1, 0), (actor.Turn.MovesUsed, actor.Turn.AttacksUsed, target.Turn.AttacksUsed));

            var again = Accept(battle, Hit(battle, 23, 16));
            Equal(false, again.Events.Any(e => e.Kind == BattleEventType.Moved));
            Equal((0, 0, 6, 6), (actor.MovesLeft, actor.AttacksLeft, actor.CurrentHealth, target.CurrentHealth));
        });

        Test("接敌连击", "多次移动与攻击可分两次接近不同目标", () =>
        {
            var foe = Unit("foe");
            var battle = Ready((0, 0, Unit("scout")), (2, 1, foe), (10, 1, foe));
            var actor = battle.Board.At(0);
            Accept(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(2).Id, 1));
            Equal((1, 1), (actor.MovesLeft, actor.AttacksLeft));
            Accept(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(10).Id, 9));
            Equal(actor, battle.Board.At(9));
            Equal((0, 0, 6), (actor.MovesLeft, actor.AttacksLeft, actor.CurrentHealth));
            Equal((8, 8), (battle.Board.At(2).CurrentHealth, battle.Board.At(10).CurrentHealth));
        });

        Test("穿角接敌", "斜穿敌友夹角后同死，离场记录使用实际交战格", () =>
        {
            var duelist = Unit("duelist", attack: 10);
            var wall = Unit("wall");
            var battle = Ready((48, 1, duelist), (32, 0, duelist), (33, 0, wall), (39, 1, wall));
            var actor = battle.Board.At(32);
            var target = battle.Board.At(48);
            var result = Accept(battle, BattleAction.Approach(0, actor.Id, target.Id, 40));
            Equal((true, true), (actor.IsDead, target.IsDead));
            Equal("48,40", string.Join(",", result.Events.Where(e => e.Kind == BattleEventType.Died).Select(e => e.Cell)));
            Equal((1, 1, 0), (actor.Turn.MovesUsed, actor.Turn.AttacksUsed, target.Turn.AttacksUsed));
            foreach (int cell in new[] { 32, 40, 48 })
                Equal(null, battle.Board.At(cell));
            Equal((10, 10), (battle.Board.At(33).CurrentHealth, battle.Board.At(39).CurrentHealth));
        });

        Test("远程接敌", "远程可先施法再走近普攻，非法落点不会提前消耗行动", () =>
        {
            var battle = Ready((0, 0, Ranged()), (2, 1, Unit("foe")));
            var actor = battle.Board.At(0);
            var foe = battle.Board.At(2);
            Accept(battle, Cast(battle, 0, "hit", 2));
            Reject(battle, BattleAction.Approach(0, actor.Id, foe.Id, 7), FailureReason.OutOfRange);
            var path = battle.Board.FindApproachPath(0, 2);
            Equal(1, path.Single());
            var result = Accept(battle, BattleAction.Approach(0, actor.Id, foe.Id, path));
            Equal((1, 0), (actor.MovesLeft, actor.AttacksLeft));
            Equal((1, 8, 5), (battle.Board.Position(actor), actor.CurrentHealth, foe.CurrentHealth));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Moved));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Melee));
        });

        Test("远程接敌次数", "攻击用尽不能连走带打，原有移动次数仍可正常使用", () =>
        {
            var battle = Ready((0, 0, Ranged()), (2, 1, Unit("foe")));
            var actor = battle.Board.At(0);
            Accept(battle, Cast(battle, 0, "hit", 2));
            Accept(battle, Cast(battle, 0, "hit", 2));
            Reject(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(2).Id, 1), FailureReason.NoAttacks);
            Accept(battle, BattleAction.Move(0, actor.Id, 1));
            Equal((1, 0), (actor.MovesLeft, actor.AttacksLeft));
        });

        Test("接敌路径", "一次接敌不能合用两次移动，越界、跳步、停远或进入目标格均拒绝", () =>
        {
            var foe = Unit("foe");
            var battle = Ready((0, 0, Unit("scout")), (4, 1, foe), (16, 1, foe));
            int id = battle.Board.At(0).Id;
            Reject(battle, BattleAction.Approach(0, id, battle.Board.At(4).Id, 1, 2, 3));
            int enemy = battle.Board.At(16).Id;
            Reject(battle, BattleAction.Approach(0, id, enemy, -1, 8));
            Reject(battle, BattleAction.Approach(0, id, enemy, 15));
            Reject(battle, BattleAction.Approach(0, id, enemy, 1));
            Reject(battle, BattleAction.Approach(0, id, enemy, 8, 16));
            Accept(battle, BattleAction.Approach(0, id, enemy, 8));
        });

        Test("接敌占格", "敌友都挡住经过格或落点，不能把友方当作目标", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            {
                var wall = Unit("wall");
                var battle = Ready((0, 0, Unit("scout")), (1, owner, wall), (2, owner, wall),
                    (3, 1, Unit("foe")), (16, 0, wall));
                int id = battle.Board.At(0).Id;
                int enemy = battle.Board.At(3).Id;
                Reject(battle, BattleAction.Approach(0, id, enemy, 1, 9));
                Reject(battle, BattleAction.Approach(0, id, enemy, 8, 2));
                Reject(battle, BattleAction.Approach(0, id, battle.Board.At(16).Id, 8));
                Accept(battle, BattleAction.Approach(0, id, enemy, 8, 9));
            }
        });

        Test("接敌复核", "预览后路径被占，提交时重新校验且不改动已有结算", () =>
        {
            var battle = Ready((0, 0, Unit("scout")), (3, 1, Unit("foe")), (7, 0, Unit("ally")));
            var action = BattleAction.Approach(0, battle.Board.At(0).Id, battle.Board.At(3).Id, 1, 2);
            Equal(true, battle.Preview(action).Success);
            Accept(battle, BattleAction.Move(0, battle.Board.At(7).Id, 1));
            Reject(battle, action);
        });

        Test("接敌次数", "耗尽移动不能先扣攻击，耗尽攻击不能先走一步", () =>
        {
            var foe = Unit("foe");
            var battle = Ready((0, 0, Unit("scout", moves: 1)), (10, 1, foe));
            var actor = battle.Board.At(0);
            Accept(battle, BattleAction.Move(0, actor.Id, 7));
            Equal((0, 2), (actor.MovesLeft, actor.AttacksLeft));
            Reject(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(10).Id, 8, 9));

            battle = Ready((0, 0, Unit("scout")), (7, 1, foe), (2, 1, foe));
            actor = battle.Board.At(0);
            Reject(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(7).Id, 8));
            Accept(battle, Hit(battle, 0, 7));
            Accept(battle, Hit(battle, 0, 7));
            Equal((2, 0), (actor.MovesLeft, actor.AttacksLeft));
            Reject(battle, BattleAction.Approach(0, actor.Id, battle.Board.At(2).Id, 1));
        });
    }
}
