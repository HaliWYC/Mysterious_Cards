#if COMBAT_CHECKS
using System.Collections;
using System.Linq;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public partial class CombatPlayChecks
{
    // 逐帧按下、松开虚拟按键。鼠标保持在另一个可走格上，验证键盘预览不会被覆盖。
    private IEnumerable CheckKeyboardOrders()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var frame = new WaitForEndOfFrame();
        IEnumerable Tap(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            yield return null;
            yield return frame;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return frame;
        }

        bool PathIs(params int[] path) => manager.PlannedPath == null
            ? path.Length == 0 : manager.PlannedPath.SequenceEqual(path);
        try
        {
            manager.ResetTest();
            yield return frame;
            var game = manager.Battle;
            for (int id = 1; id >= 0; id--)
            {
                if (id == 0)
                    foreach (var step in Click(ButtonPoint(Hud.endTurn)))
                        yield return step;
                string side = $"P{id + 1}";
                int source = BoardState.Index(id == 1 ? 5 : 1, 3);
                int forward = BoardState.Index(id == 1 ? 4 : 2, 3);
                int diagonal = BoardState.Index(id == 1 ? 4 : 2, id == 1 ? 4 : 2);
                var scout = game.Board.At(source);
                int before = game.ExecutionId;
                foreach (var step in Click(CellPoint(source)))
                    yield return step;
                Require(game.CurrentPlayer == id && manager.Mode == ActionKind.Move && manager.Selected == scout,
                    $"{side} left click selects the scout for WASD");
                foreach (var step in Tap(Key.A))
                    yield return step;
                Require(PathIs() && game.Board.At(source) == scout, $"{side} WASD cannot enter an allied square");
                foreach (var step in Tap(Key.W, Key.D))
                    yield return step;
                Require(PathIs(diagonal), $"{side} simultaneous W+D plans one diagonal step toward screen right");
                foreach (var step in Tap(Key.S, Key.A))
                    yield return step;
                Require(PathIs() && game.ExecutionId == before, $"{side} opposite diagonal undoes the first step");
                foreach (var step in Tap(Key.Space))
                    yield return step;
                Require(SelectionCleared() && game.ExecutionId == before && scout.MovesLeft == 1,
                    $"{side} confirming an empty path deselects without moving");
                foreach (var step in Click(CellPoint(source)))
                    yield return step;
                foreach (var step in Tap(Key.W))
                    yield return step;
                Require(PathIs(forward), $"{side} W points up from the current camera");
                foreach (var step in Point(CellPoint(source), right: true))
                    yield return step;
                foreach (var step in Point(CellPoint(source)))
                    yield return step;
                foreach (var step in Tap(Key.Space))
                    yield return step;
                Require(!manager.InspectingUnit && manager.Mode == null && PathIs() &&
                    game.ExecutionId == before && scout.MovesLeft == 1 && game.Board.At(source) == scout,
                    $"{side} right click clears the planned route and Space cannot replay it");

                foreach (var step in Click(CellPoint(source)))
                    yield return step;
                foreach (var step in Point(CellPoint(BoardState.Index(3, 3))))
                    yield return step;
                foreach (var step in Tap(Key.W))
                    yield return step;
                foreach (var step in Tap(Key.D))
                    yield return step;
                Require(PathIs(forward, diagonal), $"{side} consecutive W then D preserves the exact two-step route");
                foreach (var step in Tap(Key.W))
                    yield return step;
                Require(PathIs(forward, diagonal), $"{side} an over-range key cannot replace the valid route");
                foreach (var step in Tap(Key.A))
                    yield return step;
                Require(PathIs(forward), $"{side} reversing D removes only the last step");
                foreach (var step in Tap(Key.D))
                    yield return step;
                yield return null;
                yield return frame;
                Require(PathIs(forward, diagonal) && game.ExecutionId == before && game.Board.At(source) == scout &&
                    scout.MovesLeft == 1 && scout.AttacksLeft == 1, $"{side} keyboard preview stays free under a stationary pointer");
                Screenshot(id == 1 ? "KeyboardPath" : "KeyboardPathP1");
                foreach (var step in Tap(Key.Space))
                    yield return step;
                Require(game.ExecutionId == before + 1 && game.Board.At(diagonal) == scout && game.Board.At(source) == null &&
                    scout.MovesLeft == 0 && scout.AttacksLeft == 1 && PathIs() && SelectionCleared() && manager.Journal.Count == 0,
                    $"{side} Space commits the keyboard path as one movement without a journal entry");
                foreach (var step in Tap(Key.Space))
                    yield return step;
                Require(game.ExecutionId == before + 1 && game.CurrentPlayer == id,
                    $"{side} another Space cannot repeat the move or submit a HUD button");
            }
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            manager.ResetTest();
        }
        yield return frame;
    }
}
#endif
