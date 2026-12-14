using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEngine;

// 对局和未提交的指令由 Persistent 保管。切换地图时只交接视图。
public class CombatManager : MonoBehaviour
{
    [SerializeField] private Camera gameCamera;

    private CombatSetup_SO setup;
    private CombatScene current;
    private IReadOnlyDictionary<string, CardDefinition> definitions;
    private BattleRules battle;
    private readonly List<(BattleEvent fact, FailureReason error)> history = new();

    private UnitState selected;
    private ActionKind? mode;
    private AbilityDefinition ability;
    private HandCard playing;
    private readonly List<int> choices = new();
    // 只保留已填入的手选槽。同一格可对应多个槽，不能使用高亮集合的遍历顺序。
    private readonly List<int> targetCells = new();
    private readonly HashSet<int> chosen = new();
    private readonly HashSet<int> legal = new();
    private readonly Dictionary<int, (BattleAction action, ActionResult preview)> candidates = new();
    private FailureReason failure;
    private BattleAction plannedMove;
    internal int[] PlannedPath => plannedMove?.Path;
    internal FailureReason PathError { get; private set; }

    public BattleRules Battle => battle;
    public BoardView View => current ? current.View : null;
    internal int Revision { get; private set; }
    internal HandCard PlayingCopy => playing;
    internal bool AutomaticEvent => Playing?.IsAutomaticEvent == true;
    internal UnitState SpellCaster { get; private set; }
    internal bool SelectingCaster => Playing?.RequiresCaster == true && SpellCaster == null;
    internal bool PickingSpellTarget => mode == ActionKind.Play && (SpellCaster != null || choices.Count > 0);
    internal IReadOnlyList<(BattleEvent fact, FailureReason error)> History => history;
    internal BattleJournal Journal { get; } = new();
    internal IReadOnlyList<CardData_SO> Cards => setup.cards;
    internal IReadOnlyList<HandCard> Hand => battle.Player(battle.CurrentPlayer).Hand;
    internal bool InspectingUnit { get; private set; }
    internal int PlayingHandId => playing?.Id ?? 0;
    internal UnitState Selected => selected;
    internal ActionKind? Mode => mode;
    internal AbilityDefinition Ability => ability;
    internal CardDefinition Playing => playing?.Card;
    internal int ChoiceCount => choices.Count;
    internal IReadOnlyList<int> TargetCells => targetCells;
    internal HashSet<int> Chosen => chosen;
    internal HashSet<int> Legal => legal;

    internal void StartMatch(CombatScene scene)
    {
        setup = scene.setup;
        definitions = DefinitionBuilder.Build(setup.cards);
        battle = setup.CreateBattle(definitions);
        Attach(scene);
        BeginTest();
    }

    internal void Attach(CombatScene scene)
    {
        if (scene.setup != setup)
            throw new InvalidOperationException("同局换图必须使用相同的开局配置。");

        scene.Attach(gameCamera, battle);
        current = scene;
        Revision++;
    }

    internal FailureReason Preview(int hover, out int[] path, out int blocker)
    {
        path = null;
        blocker = -1;
        if (!candidates.TryGetValue(hover, out var candidate))
            return failure;
        if (mode == ActionKind.Move && battle.Board.TargetAt(hover)?.OwnerId == battle.CurrentPlayer)
            return FailureReason.None;

        if (legal.Contains(hover))
        {
            path = candidate.action.Path;
            return FailureReason.None;
        }

        blocker = candidate.preview.BlockerCell;
        return candidate.preview.Reason;
    }

    internal void SelectCell(int cell, bool prepareMove = true)
    {
        if (!BoardState.IsTarget(cell) || BoardState.IsReserve(cell) && battle.Board.TargetAt(cell) == null)
            return;

        // 手牌的首个落点只能由拖拽提交，不能用棋盘点击代替。
        if (mode == ActionKind.Return || mode == ActionKind.Play && !PickingSpellTarget)
            return;

        var unit = battle.Board.TargetAt(cell);
        if (battle.IsFinished)
        {
            // 复盘只允许查看，不再创建预览或候选指令。
            selected = unit;
            InspectingUnit = unit != null;
            Revision++;
            return;
        }

        // 普通点击单位只查看或切换选中。主动能力仍由点击填入目标槽。
        if (!mode.HasValue || mode == ActionKind.Move)
        {
            Cancel();
            selected = unit;
            InspectingUnit = unit != null;
            // 点击选中和开始拖动共用同一份移动、接敌预览。
            if (prepareMove && unit?.OwnerId == battle.CurrentPlayer && !unit.IsSleeping && !unit.IsOffBoard)
                StartAction(ActionKind.Move);
            return;
        }

        ChooseCell(cell);
    }

    // 点选后点击落点，也使用拖放时缓存的路径。拖到友军不切换角色。
    internal void DropOnCell(int cell)
    {
        if (battle.IsFinished || mode != ActionKind.Move || !BoardState.IsTarget(cell) ||
            battle.Board.TargetAt(cell)?.OwnerId == battle.CurrentPlayer)
            return;

        ChooseCell(cell);
    }

    // 键盘按实际输入逐格规划，不能把折线重新寻路成一条斜线。
    internal void PlanStep(int row, int column)
    {
        if (mode != ActionKind.Move || !InspectingUnit || selected == null || battle.IsFinished)
            return;

        Revision++;
        int origin = battle.Board.Position(selected);
        plannedMove ??= BattleAction.Move(battle.CurrentPlayer, selected.Id);
        var path = plannedMove.Path;
        int last = path.Length == 0 ? origin : path[^1];
        int next = BoardState.Index(last / BoardState.Columns + row, last % BoardState.Columns + column);
        if (path.Length > 0 && next == (path.Length == 1 ? origin : path[^2]))
        {
            Array.Resize(ref plannedMove.Path, path.Length - 1);
            PathError = FailureReason.None;
            return;
        }

        var step = BattleAction.Move(battle.CurrentPlayer, selected.Id, path.Append(next).ToArray());
        PathError = battle.Preview(step).Reason;
        if (PathError == FailureReason.None)
            plannedMove = step;
    }

    internal void ConfirmPath()
    {
        if (mode == ActionKind.Move && InspectingUnit && PlannedPath is { Length: > 0 })
            Execute(plannedMove);
    }

    internal void ClearPath()
    {
        if (plannedMove == null)
            return;
        plannedMove = null;
        PathError = FailureReason.None;
        Revision++;
    }

    // 使用按下时的同一副本。越界、占位或松在界面上均放弃预览。
    internal void DropHand(HandCard copy, int cell)
    {
        if (mode != ActionKind.Play || copy == null || copy != playing || PickingSpellTarget)
            return;

        if (battle.IsFinished || !legal.Contains(cell))
        {
            Cancel();
            return;
        }

        ChooseCell(cell);
    }

    private void ChooseCell(int cell)
    {
        if (!candidates.TryGetValue(cell, out var candidate))
            return;

        Revision++;
        if (!legal.Contains(cell))
        {
            Reject(candidate.preview.Reason);
            return;
        }

        failure = FailureReason.None;
        if (candidate.preview.Success)
        {
            Execute(candidate.action);
            return;
        }

        // 施法者只提供起点，不占用魔法自身的效果目标槽。
        if (SelectingCaster)
            SpellCaster = battle.Board.At(cell);
        else
        {
            chosen.Add(cell);
            choices.Add(battle.Board.TargetAt(cell).Id);
            targetCells.Add(cell);
        }
        PreviewCells();
    }

    public void ResetTest()
    {
        if (!current)
            return;

        battle = setup.CreateBattle(definitions);
        current.Bind(battle);
        BeginTest();
    }

    private void BeginTest()
    {
        Cancel();
        history.Clear();
        Journal.Clear();
        SelectFirst();
    }

    public void NextTurn()
    {
        if (battle.IsFinished)
            return;

        Cancel();
        if (!battle.BeginTurn(1 - battle.CurrentPlayer, battle.TurnNumber + 1))
        {
            Reject(battle.LastResult?.Reason ?? FailureReason.WrongTurn);
            return;
        }

        SelectFirst();
    }

    private void SelectFirst()
    {
        InspectingUnit = false;
        selected = Enumerable.Range(0, BoardState.Size).Select(battle.Board.At)
            .Where(u => u != null && u.OwnerId == battle.CurrentPlayer).OrderBy(u => u.Id).FirstOrDefault()
            ?? battle.Hero(battle.CurrentPlayer);
        Present(battle.LastResult);
    }

    internal void Cancel()
    {
        ClearPath();
        Revision++;
        mode = null;
        ability = null;
        playing = null;
        SpellCaster = null;
        choices.Clear();
        targetCells.Clear();
        chosen.Clear();
        legal.Clear();
        candidates.Clear();
        failure = FailureReason.None;
    }

    internal FailureReason PreviewHeroSwitch(UnitState hero = null)
    {
        hero ??= selected;
        if (hero == null || !hero.IsHero)
            return FailureReason.InvalidTarget;

        var action = hero.IsOffBoard ? BattleAction.Return(battle.CurrentPlayer, hero.Id)
            : BattleAction.Withdraw(battle.CurrentPlayer, hero.Id);
        var reason = battle.Preview(action).Reason;
        if (reason != FailureReason.MissingTarget)
            return reason;

        int row = BoardState.BackRow(hero.OwnerId);
        for (int col = 0; col < BoardState.Columns; col++)
            if (battle.Board.At(BoardState.Index(row, col)) == null)
                return FailureReason.None;

        return FailureReason.Occupied;
    }

    // 两次进场共用同一条路径。返场也必须松在原格，不能用点击或任意空格代替。
    internal void BeginHeroEntry()
    {
        var hero = battle.Hero(battle.CurrentPlayer);
        if (battle.IsFinished || !hero.IsOffBoard || mode != null && mode != ActionKind.Move)
            return;

        Cancel();
        selected = hero;
        InspectingUnit = true;
        mode = ActionKind.Return;
        PreviewCells();
    }

    internal void DropHero(int cell)
    {
        if (mode != ActionKind.Return)
            return;

        if (BoardState.Contains(cell) && legal.Contains(cell))
            ChooseCell(cell);
        else
            Cancel();
    }

    // 退场是拖动英雄时附加的一条指令。整行七个命中区对应同一次退场。
    internal bool BeginWithdrawal()
    {
        if (mode != ActionKind.Move || selected?.IsHero != true || selected.IsOffBoard)
            return false;

        var action = BattleAction.Withdraw(battle.CurrentPlayer, selected.Id);
        var preview = battle.Preview(action);
        if (!preview.Success)
            return false;

        for (int col = 0; col < BoardState.Columns; col++)
        {
            int cell = BoardState.Reserve(battle.CurrentPlayer, col);
            candidates[cell] = (action, preview);
            legal.Add(cell);
        }
        return true;
    }

    internal void EndWithdrawal()
    {
        for (int col = 0; col < BoardState.Columns; col++)
        {
            int cell = BoardState.Reserve(battle.CurrentPlayer, col);
            if (candidates.TryGetValue(cell, out var pair) && pair.action.Kind == ActionKind.Withdraw)
            {
                candidates.Remove(cell);
                legal.Remove(cell);
            }
        }
    }

    // 点击能力时，只读地检查费用和每个手选槽。有多个槽时允许重复选取同一目标。
    internal FailureReason PreviewAbility(AbilityDefinition entry)
    {
        if (selected == null)
            return FailureReason.NoSource;
        var action = BattleAction.Activate(battle.CurrentPlayer, selected.Id, entry.EntryId);
        var reason = battle.Preview(action).Reason;
        if (reason != FailureReason.MissingTarget)
            return reason;

        var ids = new List<int>();
        var cells = new List<int>();
        foreach (var slot in ManualSlots(entry))
        {
            bool friendly = slot == AbilityTargetType.Ally;
            int found = -1;
            reason = friendly ? FailureReason.NeedAlly : FailureReason.NeedEnemy;
            for (int i = 0; i < BoardState.TargetCount; i++)
            {
                var unit = battle.Board.TargetAt(i);
                if (unit == null || (unit.OwnerId == battle.CurrentPlayer) != friendly || unit == selected)
                    continue;
                var check = battle.Board.CheckRay(selected, unit, out _, i);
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
            ids.Add(battle.Board.TargetAt(found).Id);
            cells.Add(found);
        }
        action.Targets = ids.ToArray();
        action.TargetCells = cells.ToArray();
        return battle.Preview(action).Reason;
    }

    // 保留回合焦点供检查器查看，撤销高亮和待执行指令。下一次右键才可以打开能力。
    internal void CancelSelection()
    {
        InspectingUnit = false;
        Cancel();
    }

    // 找到一个可部署位置即可判断能否选牌，费用、容量和使用限制仍由规则层核对。
    internal FailureReason PreviewHand(HandCard copy)
    {
        int cell = -1;
        if (copy.Card is UnitDefinition unit)
        {
            int row = BoardState.DeploymentRow(battle.CurrentPlayer, unit.ActionType);
            for (int column = 0; column < BoardState.Columns; column++)
            {
                cell = BoardState.Index(row, column);
                if (battle.Board.At(cell) == null)
                    break;
            }
        }
        var reason = battle.Preview(BattleAction.Play(battle.CurrentPlayer, copy.Card.CardId, cell, copy.Id)).Reason;
        // 手选事件尚未指定目标，规则层已核对手牌、费用和后续所需阵营。
        return reason == FailureReason.MissingTarget ? FailureReason.None : reason;
    }

    internal void StartAction(ActionKind kind, AbilityDefinition entry = null, HandCard card = null)
    {
        if (battle.IsFinished)
            return;

        if (kind == ActionKind.Return || kind == ActionKind.Withdraw)
            return;

        if (kind == ActionKind.Activate && (entry == null || battle.Player(battle.CurrentPlayer).Check(entry.Cost) != FailureReason.None))
            return;

        if (kind == ActionKind.Play && (card == null || !Hand.Contains(card) || PreviewHand(card) != FailureReason.None))
            return;

        Cancel();
        mode = kind == ActionKind.Melee ? ActionKind.Move : kind;
        ability = entry;
        playing = card;
        if (mode == ActionKind.Move)
        {
            if (selected == null || selected.IsDead || selected.IsOffBoard || selected.OwnerId != battle.CurrentPlayer || selected.IsSleeping)
            {
                Cancel();
                return;
            }

            PreviewCells();
            return;
        }

        if (kind == ActionKind.Activate && !ManualSlots(entry).Any())
        {
            var direct = Candidate(-1);
            var preview = battle.Preview(direct);
            if (!preview.Success)
            {
                Cancel();
                Reject(preview.Reason);
            }
            else
                Execute(direct);

            return;
        }

        PreviewCells();
        if (legal.Count == 0)
        {
            var reasons = candidates.Values.Select(c => c.preview.Reason).Distinct().ToList();
            if (reasons.Count == 1)
            {
                Cancel();
                Reject(reasons[0]);
            }
        }
    }

    internal static IEnumerable<AbilityTargetType> ManualSlots(AbilityDefinition entry) =>
        entry.Targets.Where(t => t == AbilityTargetType.Ally || t == AbilityTargetType.Enemy);

    private BattleAction Candidate(int cell)
    {
        int player = battle.CurrentPlayer;
        int id = battle.Board.TargetAt(cell)?.Id ?? 0;
        switch (mode)
        {
            case ActionKind.Return:
                return BattleAction.Return(player, selected.Id, cell);
            case ActionKind.Play:
                // 魔法不占格，释放位置和法术目标分开。自动目标由规则层选取。
                var play = BattleAction.Play(player, playing.Card.CardId, playing.Card is UnitDefinition ? cell : -1, playing.Id);
                if (SelectingCaster)
                {
                    play.SourceId = id;
                    return play;
                }
                play.SourceId = SpellCaster?.Id ?? 0;
                if (playing.Card.PlayTargets.Count > 0)
                {
                    play.Targets = choices.Append(id).ToArray();
                    play.TargetCells = targetCells.Append(cell).ToArray();
                }
                return play;
            case ActionKind.Move:
                int from = battle.Board.Position(selected);
                if (id == 0)
                    return BattleAction.Move(player, selected.Id, battle.Board.FindPath(from, cell));

                var path = battle.Board.FindApproachPath(from, cell);
                var melee = path.Length > 0 ? BattleAction.Approach(player, selected.Id, id, path) :
                    BattleAction.Melee(player, selected.Id, id);
                melee.TargetCells = new[] { cell };
                return melee;
            default:
                var targets = cell < 0 ? Array.Empty<int>() : choices.Append(id).ToArray();
                var skill = BattleAction.Activate(player, selected.Id, ability.EntryId, targets);
                skill.TargetCells = cell < 0 ? Array.Empty<int>() : targetCells.Append(cell).ToArray();
                return skill;
        }
    }

    // 仅在操作或目标槽变化后重算，悬停和语言切换不触碰规则。
    private void PreviewCells()
    {
        legal.Clear();
        candidates.Clear();
        // 无手选槽的事件拖到战区任意格即可，包括已有单位的格子。整片区域共用一条指令。
        if (AutomaticEvent)
        {
            var action = Candidate(-1);
            var preview = battle.Preview(action);
            for (int cell = 0; cell < BoardState.Size; cell++)
            {
                candidates[cell] = (action, preview);
                if (preview.Success)
                    legal.Add(cell);
            }
            return;
        }

        bool targetUnit = mode == ActionKind.Move || mode == ActionKind.Activate ||
            (!SelectingCaster && Playing?.PlayTargets.Count > 0);
        int count = targetUnit ? BoardState.TargetCount : BoardState.Size;
        for (int cell = 0; cell < count; cell++)
        {
            // 空格不是施法者。SourceId 为 0 只用于整张牌的可用性预检。
            if (SelectingCaster && battle.Board.At(cell) == null)
                continue;
            if (BoardState.IsReserve(cell) && battle.Board.TargetAt(cell) == null)
                continue;

            var action = Candidate(cell);
            var preview = battle.Preview(action);
            candidates[cell] = (action, preview);
            if (preview.Success || preview.Reason == FailureReason.MissingTarget)
                legal.Add(cell);
        }
    }

    private void Execute(BattleAction action)
    {
        Cancel();
        var result = battle.Execute(action);
        if (!result.Success)
        {
            Reject(result.Reason);
            return;
        }

        Journal.Record(battle, action, result);
        if (action.Kind == ActionKind.Play && action.Cell >= 0)
        {
            selected = battle.Board.At(action.Cell);
            InspectingUnit = selected != null;
        }
        if (selected?.IsDead == true)
            selected = null;
        Present(result);
        // 施法后保留剩余行动的候选，可以点选落点，也可以拖动。
        if (!battle.IsFinished && selected != null && action.Kind != ActionKind.Play && selected.HasActionsLeft)
            StartAction(ActionKind.Move);
    }

    private void Present(ActionResult result)
    {
        if (battle.IsFinished)
            selected = battle.WinnerId < 0 ? null : battle.Hero(battle.WinnerId);
        current.RefreshBoard();
        View.ShowResult(result);
        foreach (var fact in result.Events)
        {
            if (fact.Kind == BattleEventType.Resources && fact.Gold == 0 && fact.Spirituality == 0)
                continue;
            Remember(fact, FailureReason.None);
        }
    }

    internal void ReportUnavailable(FailureReason reason) => Reject(reason);

    private void Reject(FailureReason reason)
    {
        failure = reason;
        Remember(default, reason);
    }

    private void Remember(BattleEvent fact, FailureReason reason)
    {
        if (history.Count == 32)
            history.RemoveAt(0);
        history.Add((fact, reason));
    }
}
