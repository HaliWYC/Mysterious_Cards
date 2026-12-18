using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;

// 使用普通战局。陪练先出一张与玩家同列的单位，随后只接近、不抢攻。
// 根据实际可用的指令调整提示，提前结束回合、走错方向或改用英雄都能继续。
internal sealed class SoloTutorial
{
    // 双方起手都有一费斥候，可在第一回合完成同列部署。
    internal const int DeckSeed = 9156821;
    internal enum Goal { Deploy, Pass, Move, Approach, Strike, Finished }
    internal Goal Current { get; private set; }
    internal bool Complete => Current == Goal.Finished;
    internal bool Deployable { get; private set; }
    private ActionResult seen;
    private int studentCell = -1;
    private bool moved;

    internal void Observe(BattleRules battle)
    {
        var result = battle.LastResult;
        if (Complete || result == null || result == seen)
            return;
        seen = result;
        foreach (var fact in result.Events)
        {
            if (fact.PlayerId != 1)
                continue;
            if (fact.Kind == BattleEventType.Melee)
            {
                Current = Goal.Finished;
                return;
            }
            if (fact.Kind == BattleEventType.Moved)
                moved = true;
        }

        studentCell = -1;
        bool canMove = false, canAttack = false;
        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            if (battle.Board.At(cell) is not { OwnerId: 1, IsIngredient: false })
                continue;
            if (studentCell < 0)
                studentCell = cell;
            var ready = battle.ActionsAt(cell).ready;
            canMove |= (ready & UnitActions.Move) != 0;
            canAttack |= (ready & UnitActions.Melee) != 0;
        }
        if (battle.CurrentPlayer != 1)
            return;

        if (studentCell < 0)
        {
            Deployable = battle.Player(1).Hand.Any(copy => copy.Card is UnitDefinition unit &&
                !copy.IsSealed && copy.Card.BaseCost.Gold <= battle.Player(1).Gold &&
                copy.Card.BaseCost.Spirituality <= battle.Player(1).Spirituality);
            Current = Goal.Deploy;
        }
        else if (canAttack)
            Current = Goal.Strike;
        else if (canMove)
            Current = Goal.Move;
        else
            Current = moved ? Goal.Approach : Goal.Pass;
    }

    internal BattleAction Spar(BattleRules battle)
    {
        if (studentCell < 0)
            return null;
        var board = battle.Board;
        for (int from = 0; from < BoardState.Size; from++)
        {
            if (board.At(from) is not { OwnerId: 0, IsIngredient: false } trainer)
                continue;
            if (trainer.IsSleeping || !trainer.HasMovementLeft)
                return null;
            var path = board.FindApproachPath(from, studentCell);
            var move = BattleAction.Move(0, trainer.Id, path.Take(trainer.MovementRange).ToArray());
            return battle.Preview(move).Success ? move : null;
        }
        foreach (var copy in battle.Player(0).Hand.OrderBy(x => x.Card.BaseCost.Gold))
        {
            if (copy.Card is not UnitDefinition unit)
                continue;
            int row = BoardState.DeploymentRow(0, unit.ActionType);
            int cell = BoardState.Index(row, studentCell % BoardState.Columns);
            var play = BattleAction.Play(0, unit.CardId, cell, copy.Id);
            if (battle.Preview(play).Success)
                return play;
        }
        return null;
    }
}
