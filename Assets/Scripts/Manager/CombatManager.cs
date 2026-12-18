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
    private BattleRules battle;
    private readonly List<(BattleEvent fact, FailureReason error)> history = new();

    private UnitState selected;
    private ActionKind? mode;
    private AbilityDefinition ability;
    // 等待房间结算时只记住本次请求。右键可取消后续瞄准，已发出的指令仍然结算。
    private BattleAction pendingCharge;
    internal RevelationPanel Offer { get; private set; }
    internal bool PickingSecondAlly { get; private set; }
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

    internal GameFlow Flow { get; private set; }
    // 跟随持久化的对局，切图、重载 UI 和普通行动都不会重开一只钟。
    internal TurnDisplay Turns { get; } = new();
    private void OnDestroy() => Flow?.Dispose();
    public BattleRules Battle => battle;
    public BoardView View => current ? current.View : null;
    internal int Revision { get; private set; }
    internal HandCard PlayingCopy => playing;
    internal bool AutomaticEvent => Playing?.IsAutomaticEvent == true;
    internal bool CellEvent => Playing?.TargetsCell == true;
    internal UnitState SpellCaster { get; private set; }
    internal bool SelectingCaster => Playing?.RequiresCaster == true && SpellCaster == null;
    internal bool PickingSpellTarget => mode == ActionKind.Play &&
        (SpellCaster != null && !Playing.UsesHeroCaster || choices.Count > 0);
    internal IReadOnlyList<(BattleEvent fact, FailureReason error)> History => history;
    internal BattleJournal Journal { get; } = new();
    internal DivinationNotices Divinations { get; } = new();
    internal bool ResolvingDivination => Divinations.Current != null;
    private AttackMotion attack;
    private RoomReply attackReply;
    internal bool AnimatingAttack => attack != null;
    internal bool ActionLocked => ResolvingDivination || AnimatingAttack;
    private int divinationId;
    private ActionResult deferredResult;
    private BattleAction deferredAction;
    internal IReadOnlyList<CardData_SO> Cards => setup.cards;
    internal IReadOnlyList<HandCard> Hand => battle.Player(battle.ViewerId).Hand;
    internal bool InspectingUnit => selected != null;
    internal FailureReason Failure => failure;
    internal int PlayingHandId => playing?.Id ?? 0;
    internal UnitState Selected => selected;
    internal ActionKind? Mode => mode;
    internal AbilityDefinition Ability => ability;
    internal CardDefinition Playing => playing?.Card;
    internal int ChoiceCount => choices.Count;
    internal IReadOnlyList<int> TargetCells => targetCells;
    internal HashSet<int> Chosen => chosen;
    internal HashSet<int> Legal => legal;

    // 每局独立快照。Play 中修改 Inspector 后，重开才读取新数值，切图仍沿用原战局。
    private BattleRules CreateBattle(int? seed = null, int? forcedFirstPlayer = null) =>
        setup.CreateBattle(DefinitionBuilder.Build(setup.cards), seed, forcedFirstPlayer);

    internal void StartMatch(CombatScene scene)
    {
        setup = scene.setup;
        battle = CreateBattle();
#if !COMBAT_CHECKS
        if (!Application.isBatchMode)
            Flow = new GameFlow(this);
#endif
        Attach(scene);
        BeginTest();
    }

    internal void Attach(CombatScene scene)
    {
        if (scene.setup != setup)
            throw new InvalidOperationException("同局换图必须使用相同的开局配置。");

        scene.Attach(gameCamera, battle);
        current = scene;
        View.SetPresentationPaused(ResolvingDivination);
        Revision++;
    }

    internal FailureReason Preview(int hover, out int[] path, out int blocker)
    {
        path = null;
        blocker = -1;
        if (!candidates.TryGetValue(hover, out var candidate))
            return failure;
        if (mode == ActionKind.Move && battle.Board.TargetAt(hover) is { IsIngredient: false } friend &&
            friend.OwnerId == battle.CurrentPlayer)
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
        if (ActionLocked || !BoardState.IsTarget(cell) || BoardState.IsReserve(cell) && battle.Board.TargetAt(cell) == null)
            return;

        // 手牌的首个落点只能由拖拽提交，不能用棋盘点击代替。
        if (mode == ActionKind.Return || mode == ActionKind.Play && !PickingSpellTarget)
            return;

        var unit = battle.Board.TargetAt(cell);
        if (battle.IsFinished)
        {
            // 复盘只允许查看，不再创建预览或候选指令。
            selected = unit;
            Revision++;
            return;
        }

        // 普通点击单位只查看或切换选中。主动能力仍由点击填入目标槽。
        if (!mode.HasValue || mode == ActionKind.Move)
        {
            ClearOrder();
            selected = unit?.IsIngredient == true || unit?.AdvancingTurns > 0 ? null : unit;
            // 点击选中和开始拖动共用同一份移动、接敌预览。
            if (prepareMove && selected?.OwnerId == battle.CurrentPlayer && !selected.IsSleeping && !selected.IsOffBoard)
                StartAction(ActionKind.Move);
            return;
        }

        ChooseCell(cell);
    }

    // 点选后点击落点，也使用拖放时缓存的路径。拖到友军不切换角色。
    internal void DropOnCell(int cell)
    {
        if (battle.IsFinished || mode != ActionKind.Move)
            return;

        if (!BoardState.IsTarget(cell) || battle.Board.TargetAt(cell)?.IsHostileTo(battle.CurrentPlayer) == false)
            CancelSelection();
        else
            ChooseCell(cell);
    }

    // 键盘按实际输入逐格规划，不能把折线重新寻路成一条斜线。
    internal void PlanStep(int row, int column)
    {
        if (mode != ActionKind.Move || selected == null || battle.IsFinished)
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
        if (mode != ActionKind.Move || !InspectingUnit)
            return;
        if (PlannedPath is { Length: > 0 })
            Execute(plannedMove);
        else
            CancelSelection();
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
            CancelSelection();
            return;
        }

        ChooseCell(cell);
    }

    private void ChooseCell(int cell)
    {
        // 连点时原目标可能刚刚阵亡。只要还能继续瞄准共鸣，误点空格或非法目标都保留当前槽。
        if (mode == ActionKind.Activate && ability.ChargeCost > 0 && selected.Charges >= ability.ChargeCost &&
            legal.Count > 0 && !legal.Contains(cell))
            return;

        if (!candidates.TryGetValue(cell, out var candidate))
        {
            if (mode == ActionKind.Move || mode == ActionKind.Activate)
                CancelSelection();
            return;
        }

        Revision++;
        if (!legal.Contains(cell))
        {
            // 手牌魔法的后续目标仍允许纠正。角色移动或施法失败则结束指令。
            if (mode == ActionKind.Move || mode == ActionKind.Activate)
                CancelSelection();
            Reject(candidate.preview.Reason);
            return;
        }

        failure = FailureReason.None;
        if (candidate.preview.Success)
        {
            OfferOrExecute(candidate.action);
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
        if (Flow != null)
            Flow.Restart();
        else
            StartLocal(null, null);
    }

    internal void StartLocal(int? viewer, int? seed, int? forcedFirstPlayer = null)
    {
        if (!current)
            return;
        battle = CreateBattle(seed, forcedFirstPlayer);
        battle.FixedViewer = viewer;
        current.Bind(battle);
        BeginTest();
    }

    private void BeginTest()
    {
        EndAttack();
        CancelSelection();
        history.Clear();
        Journal.Clear();
        ResetDivinations();
        if (battle.OpeningPlayer < 0)
            Present(battle.LastResult, opening: true);
    }

    internal void ChooseOpening(int playerId, string entryId)
    {
        if (Flow?.Online == true)
        {
            if (playerId == battle.ViewerId)
                Flow.Submit(new RoomRequest { Op = "opening", Entry = entryId });
            return;
        }
        if (!battle.ChooseOpening(playerId, entryId))
            return;
        Revision++;
        if (battle.OpeningPlayer < 0)
            Present(battle.LastResult, opening: true);
    }

    internal void Predict(AbilityDefinition entry, CardType prediction) =>
        Execute(BattleAction.Dream(battle.CurrentPlayer, battle.Hero(battle.CurrentPlayer).Id, entry.EntryId, prediction));

    internal void SeekMaterials() =>
        Execute(BattleAction.SeekMaterials(battle.CurrentPlayer, battle.Hero(battle.CurrentPlayer).Id));

    internal void AdvanceHero(string entryId) =>
        Execute(BattleAction.Advance(battle.CurrentPlayer, battle.Hero(battle.CurrentPlayer).Id, entryId));

    internal bool GuessScry(int index)
    {
        if (ActionLocked)
            return false;
        if (Flow?.Online != true)
        {
            if (!battle.GuessScry(battle.CurrentPlayer, index))
                return false;
            if (!battle.HasPendingScry)
            {
                CancelSelection();
                Present(battle.LastResult);
            }
            return true;
        }
        Flow.Submit(new RoomRequest { Op = "guess", Index = index });
        return false; // The panel is rebuilt from the next private snapshot.
    }

    internal bool FinishScry(bool seal, int[] order)
    {
        if (ActionLocked)
            return false;
        if (Flow?.Online == true)
        {
            Flow.Submit(new RoomRequest { Op = "finish", Seal = seal, Order = order });
            return false;
        }
        if (!battle.FinishScry(battle.CurrentPlayer, seal, order))
            return false;

        CancelSelection();
        Present(battle.LastResult);
        return true;
    }

    public void NextTurn()
    {
        if (ActionLocked || battle.IsFinished || battle.HasPendingScry || battle.HasPendingGoldTarget || Offer != null || battle.OpeningPlayer >= 0)
            return;

        CancelSelection();
        if (Flow?.Online == true)
        {
            if (battle.LocalTurn)
                Flow.Submit(new RoomRequest { Op = "end" });
            return;
        }
        if (!battle.BeginTurn(1 - battle.CurrentPlayer, battle.TurnNumber + 1))
        {
            Reject(battle.LastResult?.Reason ?? FailureReason.WrongTurn);
            return;
        }

        Present(battle.LastResult);
    }

    internal bool TickTurn()
    {
        if (ResolvingDivination)
        {
            Divinations.Advance(Math.Min(Time.unscaledDeltaTime, 0.1f));
            if (!Divinations.Waiting)
                return false;
            if (divinationId != 0)
            {
                Flow?.ConfirmDivination(divinationId);
                return false;
            }
            ResumePresentation();
            return true;
        }
        // 已在时限内起手的攻击必须落地。超时换手等动作收完再处理，普通攻击仍占用回合时间。
        if (AnimatingAttack)
        {
            Turns.Tick(battle, Flow, Time.realtimeSinceStartupAsDouble);
            return TickAttack();
        }
        if (!Turns.Tick(battle, Flow, Time.realtimeSinceStartupAsDouble))
            return false;
        if (!battle.ExpireTurn())
            return false;
        CancelSelection();
        View.HideAim();
        View.HideDeployment();
        Present(battle.LastResult);
        if (!ResolvingDivination)
            Turns.Tick(battle, Flow, Time.realtimeSinceStartupAsDouble);
        return true;
    }

    // 切换指令时可以沿用施法者，结束操作时则同时解除选中。
    internal void CancelSelection()
    {
        selected = null;
        ClearOrder();
    }

    internal void CancelCharge()
    {
        if (pendingCharge != null || ability?.ChargeCost > 0)
            CancelSelection();
    }

    private void ClearOrder()
    {
        ClearPath();
        Revision++;
        pendingCharge = null;
        Offer = null;
        PickingSecondAlly = false;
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
        if (ActionLocked || battle.IsFinished || hero.AdvancingTurns > 0 || !hero.IsOffBoard || mode != null && mode != ActionKind.Move)
            return;

        CancelSelection();
        selected = hero;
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
            CancelSelection();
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

    internal FailureReason PreviewAbility(AbilityDefinition entry) => battle.PreviewAbility(selected, entry);

    // 找到一个可部署位置即可判断能否选牌，费用、容量和使用限制仍由规则层核对。
    internal FailureReason PreviewHand(HandCard copy)
    {
        if (!battle.LocalTurn)
            return FailureReason.WrongTurn;
        if (copy.IsSealed)
            return FailureReason.Sealed;
        // 地格法术对占位没有要求。用一个有效战区格预检封禁、费用等出牌条件。
        int cell = copy.Card.TargetsCell ? 0 : -1;
        if (copy.Card is UnitDefinition unit)
        {
            foreach (int candidate in BoardState.DeploymentCells(battle.CurrentPlayer, unit))
            {
                cell = candidate;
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
        if (ActionLocked || battle.IsFinished)
            return;

        if (kind == ActionKind.Return || kind == ActionKind.Withdraw)
            return;

        if (kind == ActionKind.Activate)
        {
            if (entry == null || selected == null)
            {
                CancelSelection();
                return;
            }
            var cost = battle.Player(battle.CurrentPlayer).Check(entry.Cost);
            if (cost != FailureReason.None)
            {
                ReportUnavailable(cost);
                return;
            }
        }

        if (kind == ActionKind.Play && (card == null || !Hand.Contains(card) || PreviewHand(card) != FailureReason.None))
            return;

        if (kind == ActionKind.Play)
            CancelSelection();
        else
            ClearOrder();
        mode = kind == ActionKind.Melee ? ActionKind.Move : kind;
        ability = entry;
        playing = card;
        if (card?.Card.UsesHeroCaster == true)
            SpellCaster = battle.Hero(battle.CurrentPlayer);
        if (mode == ActionKind.Move)
        {
            if (selected == null || selected.IsIngredient || selected.IsDead || selected.IsOffBoard || selected.OwnerId != battle.CurrentPlayer || selected.IsSleeping)
            {
                CancelSelection();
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
                CancelSelection();
                Reject(preview.Reason);
            }
            else
                OfferOrExecute(direct);

            return;
        }

        PreviewCells();
        if (legal.Count == 0)
        {
            var reasons = candidates.Values.Select(c => c.preview.Reason).Distinct().ToList();
            if (reasons.Count == 1)
            {
                CancelSelection();
                Reject(reasons[0]);
            }
        }
    }

    internal static IEnumerable<AbilityTargetType> ManualSlots(AbilityDefinition entry) =>
        entry.Targets.Where(AbilityDefinition.IsManualTarget);

    private BattleAction Candidate(int cell)
    {
        int player = battle.CurrentPlayer;
        int id = battle.Board.TargetAt(cell)?.Id ?? 0;
        switch (mode)
        {
            case ActionKind.Return:
                return BattleAction.Return(player, selected.Id, cell);
            case ActionKind.Play:
                // 地格法术只提交落点，不把格上角色（包括隐匿角色）当作手选目标。
                var play = BattleAction.Play(player, playing.Card.CardId,
                    playing.Card is UnitDefinition || playing.Card.TargetsCell ? cell : -1, playing.Id);
                if (SelectingCaster)
                {
                    play.SourceId = id;
                    return play;
                }
                play.SourceId = SpellCaster?.Id ?? 0;
                play.UseRevelation = PickingSecondAlly;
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

                return battle.MeleeAt(selected, cell);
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

    internal void AcceptState(RoomReply reply, bool newRound, bool resumed)
    {
        var repeat = pendingCharge;
        Turns.Receive(reply, Time.realtimeSinceStartupAsDouble);
        if (!newRound && ResolvingDivination)
        {
            // 重连与对方离线都会产生新版本，但同一次占卜只播放一次。
            if (divinationId != 0 && reply.DivinationId == divinationId)
                return;
            if (reply.Cause == "divinationEnd")
            {
                ResumePresentation();
                return;
            }
            // 离开、判负或重连时房间已进入下一状态，以最新快照为准。
            ResetDivinations();
        }
        EndAttack();
        if (newRound)
        {
            // 重连时可能已经到了偶数回合，临时镜像的开局顺序同样取自房间。
            int first = (reply.State.TurnNumber & 1) == 1 ? reply.State.CurrentPlayer : 1 - reply.State.CurrentPlayer;
            battle = CreateBattle(forcedFirstPlayer: first);
            battle.FixedViewer = reply.Seat;
            history.Clear();
            Journal.Clear();
            ResetDivinations();
            View.ClearFeedback();
            View.Overlay.FinishDraw();
        }
        CancelSelection();
        // 对方的普攻不能用本席位的 Preview 重验。房间已经确认，先保留旧棋盘直到接触。
        if (!resumed && !newRound && reply.Cause == "action" &&
            reply.Action?.Kind == ActionKind.Melee && BeginAttack(reply.Action, reply))
            return;
        reply.State.Apply(battle, reply.Seat);
        if (newRound || reply.DivinationId == 0)
            current.Bind(battle);
        if (reply.DivinationId > 0)
        {
            // 重连时也可能是第一次收到这一批结果。只取本席位公开的事件。
            Present(battle.LastResult, reply.Action, batchId: reply.DivinationId);
            return;
        }
        if (resumed || battle.LastResult == null)
        {
            Divinations.Sync(battle);
            return;
        }
        if (reply.Cause == "action")
        {
            Present(battle.LastResult, reply.Action);
            if (!newRound && repeat != null && reply.Action?.Kind == ActionKind.Activate &&
                reply.Action.SourceId == repeat.SourceId && reply.Action.EntryId == repeat.EntryId)
                ContinueCharge(reply.Action);
        }
        else if (reply.Cause is "end" or "turnTimeout" or "finish" ||
                 reply.Cause == "guess" && !battle.HasPendingScry)
            Present(battle.LastResult);
        else if (reply.Cause is "opening" or "start" && battle.OpeningPlayer < 0)
            Present(battle.LastResult, opening: true);
    }

    internal void SubmitLocal(BattleAction action) => Execute(action);

    // 只在本地输入完整、尚未提交的时刻询问。选择和原行动作为一条指令校验，取消不付费。
    private void OfferOrExecute(BattleAction action)
    {
        var entry = action.Kind == ActionKind.Activate ? ability : action.Kind == ActionKind.Play
            ? Playing?.Abilities.FirstOrDefault(a => a.Trigger == AbilityTrigger.Unseal) : null;
        var player = battle.Player(action.PlayerId);
        if (!action.UseRevelation && entry != null && (entry.Effects[0].Type == EffectType.PredictGold ||
                              entry.Revelation != RevelationEffect.None && player.Revelation > 0))
        {
            CancelSelection();
            Offer = new RevelationPanel(action, entry, player);
            return;
        }
        Execute(action);
    }

    internal void CommitOffer(bool reveal)
    {
        if (Offer == null || !Offer.Ready || reveal && !Offer.CanReveal)
            return;
        var action = Offer.Action;
        action.UseRevelation = reveal;
        if (reveal && Offer.Effect == RevelationEffect.SecondAlly &&
            battle.Preview(action).Reason == FailureReason.MissingTarget)
        {
            // 尚未向房间提交。沿用多目标瞄准，取消时两种费用都不扣。
            Offer = null;
            mode = ActionKind.Play;
            playing = battle.Player(action.PlayerId).FindCard(action.HandId);
            PickingSecondAlly = true;
            choices.Add(action.Targets[0]);
            targetCells.Add(action.TargetCells[0]);
            chosen.Add(action.TargetCells[0]);
            PreviewCells();
            Revision++;
            return;
        }
        Execute(action);
    }

    internal void ChooseGoldTarget(int targetId) =>
        Execute(BattleAction.GoldTarget(battle.CurrentPlayer, targetId));

    private void Execute(BattleAction action)
    {
        if (ActionLocked)
            return;
        bool repeat = ability?.ChargeCost > 0 && action.Kind == ActionKind.Activate &&
            action.SourceId == selected?.Id && action.EntryId == ability.EntryId && action.Targets is { Length: > 0 };
        CancelSelection();
        if (Flow?.Online == true)
        {
            if (Flow.Submit(new RoomRequest { Op = "action", Action = action }) && repeat)
                pendingCharge = action;
            return;
        }
        if (action.Kind == ActionKind.Melee)
        {
            var preview = battle.Preview(action);
            if (!preview.Success)
            {
                Reject(preview.Reason);
                return;
            }
            if (BeginAttack(action, null))
                return;
        }
        var result = battle.Execute(action);
        if (!result.Success)
        {
            Reject(result.Reason);
            return;
        }

        Present(result, action);
        if (repeat)
            ContinueCharge(action);
    }

    private bool BeginAttack(BattleAction action, RoomReply reply)
    {
        if (action.Targets is not { Length: 1 })
            return false;
        int origin = battle.Board.Position(battle.GetUnit(action.SourceId));
        int target = action.TargetCells is { Length: > 0 } ? action.TargetCells[0] :
            battle.Board.Position(battle.GetUnit(action.Targets[0]));
        if (origin < 0 || battle.Board.TargetAt(target)?.Id != action.Targets[0] ||
            action.Path != null && Array.Exists(action.Path, cell => !BoardState.Contains(cell)))
            return false;
        View.HideAim();
        View.HideDeployment();
        attackReply = reply;
        attack = new AttackMotion(action, origin, target, View.Overlay.PresentationTime);
        return true;
    }

    private bool TickAttack()
    {
        bool contact = attack.Advance(View.Overlay.PresentationTime);
        if (attack.Finished)
        {
            EndAttack();
            return true;
        }
        if (contact)
        {
            // 先把旧牌片摆到接触点。若同批触发占卜，保留这一帧，直到双方看完才刷新血量与跳字。
            View.PoseAttack(attack, false);
            var action = attack.Action;
            ActionResult result;
            if (attackReply != null)
            {
                attackReply.State.Apply(battle, attackReply.Seat);
                result = battle.LastResult;
            }
            else
                result = battle.Execute(action);

            if (!result.Success)
            {
                EndAttack();
                Reject(result.Reason);
                return true;
            }
            Present(result, action, batchId: attackReply?.DivinationId ?? 0);
            if (ResolvingDivination)
                return true;
        }
        View.PoseAttack(attack, attack.Contacted);
        return contact;
    }

    private void EndAttack()
    {
        if (attack == null)
            return;
        View.EndAttack(attack);
        attack = null;
        attackReply = null;
        Revision++;
    }

    private void ContinueCharge(BattleAction action)
    {
        if (!battle.LocalTurn || battle.CurrentPlayer != action.PlayerId || battle.LastResult?.Success != true)
            return;

        // 联机快照会重建单位。按实例和条目重新取值，目标阵亡、射线变化或点数不足时重新判定。
        var unit = battle.GetUnit(action.SourceId);
        var next = unit?.Card.Abilities.FirstOrDefault(a => a.EntryId == action.EntryId && a.ChargeCost > 0);
        if (next == null || !ManualSlots(next).Any() || battle.PreviewAbility(unit, next) != FailureReason.None)
            return;
        selected = unit;
        StartAction(ActionKind.Activate, next);
    }

    private void ResetDivinations()
    {
        Divinations.Clear();
        divinationId = 0;
        deferredResult = null;
        deferredAction = null;
        View.SetPresentationPaused(false);
    }

    private void Present(ActionResult result, BattleAction action = null, bool opening = false, int batchId = 0)
    {
        Divinations.Sync(battle);
        Divinations.Record(result.Events);
        if (ResolvingDivination)
        {
            // 规则只结算一次。先停住当前画面，等公开结果播完再交给战场、日志和手牌。
            deferredResult = result;
            deferredAction = action;
            divinationId = batchId;
            Turns.Pause(battle, Time.realtimeSinceStartupAsDouble);
            // 同屏换手时，背景阵营与新观察者看到的「己方」必须一致。
            if (View.ViewerId != battle.ViewerId)
                current.RefreshBoard();
            View.HideAim();
            View.HideDeployment();
            View.SetPresentationPaused(true);
            return;
        }
        PlayResult(result, action, opening);
    }

    private void ResumePresentation()
    {
        var result = deferredResult;
        var action = deferredAction;
        deferredResult = null;
        deferredAction = null;
        divinationId = 0;
        Divinations.FinishResults();
        View.SetPresentationPaused(false);
        Turns.Tick(battle, Flow, Time.realtimeSinceStartupAsDouble);
        PlayResult(result, action, false);
        if (AnimatingAttack)
            View.PoseAttack(attack, attack.Contacted);
        Revision++;
    }

    private void PlayResult(ActionResult result, BattleAction action, bool opening)
    {
        if (!opening)
            Journal.Record(battle, action, result);
        current.RefreshBoard();
        View.ShowResult(result, action);
        View.Overlay.BeginDraw(battle, result.Events, opening);
        foreach (var fact in result.Events)
        {
            if (fact.Kind == BattleEventType.Resources && fact.Gold == 0 && fact.Spirituality == 0)
                continue;
            Remember(fact, FailureReason.None);
        }
    }

    internal void ReportUnavailable(FailureReason reason)
    {
        CancelSelection();
        Reject(reason);
    }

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
