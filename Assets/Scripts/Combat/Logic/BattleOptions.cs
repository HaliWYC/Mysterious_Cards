using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    [Flags]
    internal enum UnitActions { None = 0, Move = 1, Melee = 2, Ability = 4 }

    public partial class BattleRules
    {
        // 剩余次数和当前可执行的指令分开。只在战局变化后查询，不随鼠标逐帧寻路。
        internal (UnitActions remaining, UnitActions ready) ActionsAt(int cell)
        {
            var unit = Board.At(cell);
            if (IsFinished || unit == null || unit.OwnerId != CurrentPlayer || unit.IsSleeping || !unit.HasActionsLeft)
                return default;

            var remaining = UnitActions.None;
            var ready = UnitActions.None;
            if (unit.HasMovementLeft)
            {
                remaining |= UnitActions.Move;
                // 任意一条合法路径的第一步都能单独走到。
                for (int to = 0; to < BoardState.Size; to++)
                    if (Board.At(to) == null && BoardState.Distance(cell, to) == 1 &&
                        Preview(BattleAction.Move(CurrentPlayer, unit.Id, to)).Success)
                    {
                        ready |= UnitActions.Move;
                        break;
                    }
            }

            foreach (var entry in unit.Card.Abilities)
            {
                if (entry.Trigger != AbilityTrigger.Activate || !unit.HasUsesLeft(entry))
                    continue;
                remaining |= UnitActions.Ability;
                if (PreviewAbility(unit, entry) == FailureReason.None)
                {
                    ready |= UnitActions.Ability;
                    break;
                }
            }

            if (unit.AttacksLeft == 0)
                return (remaining, ready);

            remaining |= UnitActions.Melee;
            int steps = (ready & UnitActions.Move) != 0 ? unit.MovementRange : 0;
            for (int to = 0; to < BoardState.TargetCount; to++)
            {
                var enemy = Board.TargetAt(to);
                if (enemy == null || !enemy.IsAttackTargetFor(CurrentPlayer) || BoardState.Distance(cell, to) - 1 > steps)
                    continue;
                if (Preview(MeleeAt(unit, to)).Success)
                {
                    ready |= UnitActions.Melee;
                    break;
                }
            }

            return (remaining, ready);
        }

        // 牌面提示和实际点选、拖拽共用接敌路径，场外英雄需保留命中的列。
        internal BattleAction MeleeAt(UnitState source, int cell)
        {
            int id = Board.TargetAt(cell).Id;
            var path = Board.FindApproachPath(Board.Position(source), cell);
            var action = path.Length > 0 ? BattleAction.Approach(CurrentPlayer, source.Id, id, path) :
                BattleAction.Melee(CurrentPlayer, source.Id, id);
            action.TargetCells = new[] { cell };
            return action;
        }

        // 主动能力预览依次检查费用和每个手选槽。有多个槽时允许重复选取同一目标。
        internal FailureReason PreviewAbility(UnitState source, AbilityDefinition entry)
        {
            if (source == null)
                return FailureReason.NoSource;
            var action = entry.IsDream ? BattleAction.Dream(CurrentPlayer, source.Id, entry.EntryId, PredictionTypes[0]) :
                BattleAction.Activate(CurrentPlayer, source.Id, entry.EntryId);
            var reason = Preview(action).Reason;
            if (reason != FailureReason.MissingTarget)
                return reason;

            var ids = new List<int>();
            var cells = new List<int>();
            for (int index = 0; index < entry.Targets.Count; index++)
            {
                var slot = entry.Targets[index];
                if (!AbilityDefinition.IsManualTarget(slot))
                    continue;
                bool friendly = slot == AbilityTargetType.Ally;
                int found = -1;
                reason = friendly ? FailureReason.NeedAlly : FailureReason.NeedEnemy;
                for (int i = 0; i < BoardState.TargetCount; i++)
                {
                    var unit = Board.TargetAt(i);
                    if (unit == null || !MatchesSlot(unit, CurrentPlayer, entry, index) || unit == source)
                        continue;
                    var check = Board.CheckRay(source, unit, out _, i, source.RangeFor(entry));
                    if (check == FailureReason.None)
                    {
                        found = i;
                        break;
                    }
                    if (check == FailureReason.Blocked || reason != FailureReason.Blocked &&
                        (check == FailureReason.OutOfRange || reason != FailureReason.OutOfRange))
                        reason = check;
                }
                if (found < 0)
                    return reason;
                ids.Add(Board.TargetAt(found).Id);
                cells.Add(found);
            }
            action.Targets = ids.ToArray();
            action.TargetCells = cells.ToArray();
            return Preview(action).Reason;
        }
    }
}
