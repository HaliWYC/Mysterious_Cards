using System.Text.Json;
using Mysterious_Cards.Combat;

internal static partial class CombatTests
{
    private static void RunTemporaryMovementTests()
    {
        Test("临时步幅", "未移时点数叠加到下一条路线，预览与拒绝不消耗，成功移动后清空", () =>
        {
            var game = Ready((0, 0, Unit("walker", moves: 1)));
            var unit = game.Board.At(0);
            Equal(1, unit.GrantTemporaryMovement(1));
            Equal(1, unit.GrantTemporaryMovement(1));
            Equal((1, 4), (unit.MovesLeft, unit.MovementRange));
            Reject(game, BattleAction.Move(0, unit.Id, 1, 2, 3, 4, 5), FailureReason.OutOfRange);
            var path = BattleAction.Move(0, unit.Id, 1, 2, 3, 4);
            Equal(true, game.Preview(path).Success);
            Equal(2, unit.TemporaryMovement);
            Accept(game, path);
            Equal((0, 0, 2), (unit.TemporaryMovement, unit.MovesLeft, unit.MovementRange));
            Reject(game, BattleAction.Move(0, unit.Id, 5), FailureReason.NoMoves);
        });

        Test("临时接敌", "已移动者不取回未走完的步幅，能用临时移动力接敌，普攻次数单独结算", () =>
        {
            var game = Ready((0, 0, Unit("walker", moves: 1)), (3, 1, Unit("foe")));
            var unit = game.Board.At(0);
            Accept(game, BattleAction.Move(0, unit.Id, 1));
            unit.GrantTemporaryMovement(1);
            Equal((1, 1, 1), (unit.Turn.MovesUsed, unit.MovesLeft, unit.MovementRange));
            Reject(game, BattleAction.Move(0, unit.Id, 8, 9), FailureReason.OutOfRange);
            Equal(UnitActions.Move | UnitActions.Melee, game.ActionsAt(1).ready);
            Accept(game, game.MeleeAt(unit, 3));
            Equal((2, 1, 0, 0), (unit.Turn.MovesUsed, unit.Turn.AttacksUsed, unit.MovesLeft, unit.TemporaryMovement));
            unit.GrantTemporaryMovement(1);
            Equal((1, 1, 1), (unit.MovesLeft, unit.MovementRange, unit.AttacksLeft));
            Accept(game, BattleAction.Move(0, unit.Id, 1));
            Equal(0, unit.MovesLeft);
        });

        Test("临时移动时限", "休眠与英雄进场限制优先，超时换手清零，下回合仅恢复常规移动", () =>
        {
            var game = new BattleRules(new[] { Unit("walker", moves: 1) });
            var hero = game.SpawnReserveHero(0, Unit("hero", moves: 1));
            Equal(true, game.BeginTurn(0, 1));
            Accept(game, BattleAction.Play(0, "walker", Front(0)));
            var unit = game.Board.At(Front(0));
            unit.GrantTemporaryMovement(1);
            Reject(game, BattleAction.Move(0, unit.Id, Front(0) + 1), FailureReason.Sleeping);
            Accept(game, BattleAction.Return(0, hero.Id, 1));
            hero.GrantTemporaryMovement(1);
            Reject(game, BattleAction.Move(0, hero.Id, 2), FailureReason.NoMoves);
            Equal(true, game.ExpireTurn());
            Equal((0, 0), (hero.TemporaryMovement, unit.TemporaryMovement));
            Equal(true, game.BeginTurn(0, 3));
            Equal((1, 2), (hero.MovesLeft, hero.MovementRange));
        });

        Test("临时移动镜像", "双方快照保留已用次数和临时路线，换手后不再有额外移动", () =>
        {
            var card = Unit("walker", moves: 1);
            var game = Ready((0, 0, card));
            var unit = game.Board.At(0);
            Accept(game, BattleAction.Move(0, unit.Id, 1));
            unit.GrantTemporaryMovement(1);
            var options = new JsonSerializerOptions { IncludeFields = true };
            for (int seat = 0; seat < 2; seat++)
            {
                var mirror = new BattleRules(new[] { card });
                string wire = JsonSerializer.Serialize(BattleSnapshot.Capture(game, seat), options);
                JsonSerializer.Deserialize<BattleSnapshot>(wire, options).Apply(mirror, seat);
                var copy = mirror.GetUnit(unit.Id);
                Equal((1, 1, 1, 1), (copy.Turn.MovesUsed, copy.MovesLeft, copy.TemporaryMovement, copy.MovementRange));
                Equal(seat == 0, mirror.Preview(BattleAction.Move(0, unit.Id, 2)).Success);
                Equal(seat == 0 ? FailureReason.OutOfRange : FailureReason.WrongTurn,
                    mirror.Preview(BattleAction.Move(0, unit.Id, 2, 3)).Reason);
            }
            Equal(true, game.BeginTurn(1, 2));
            Equal((0, 0), (unit.MovesLeft, unit.TemporaryMovement));
        });
    }
}
