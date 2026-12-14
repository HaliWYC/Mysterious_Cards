using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        private readonly Dictionary<string, CardDefinition> definitions;
        private readonly List<CardState> instances = new();
        private readonly PlayerState[] players;
        private readonly UnitState[] heroes = new UnitState[2];
        private readonly int capacity;
        private DeckRules deckRules;
        private bool resolving;

        public BoardState Board { get; } = new();
        public int TurnNumber { get; private set; }
        public int CurrentPlayer { get; private set; } = -1;
        public int ExecutionId { get; private set; }
        public bool HasDecks => deckRules != null;
        public int DeckSeed { get; private set; }
        public ActionResult LastResult { get; private set; }
        public bool IsFinished { get; private set; }
        // 与 OwnerId 一致。终局时 -1 表示平局。
        public int WinnerId { get; private set; } = -1;

        public BattleRules(IEnumerable<CardDefinition> cards, int capacity = 8, int gold = 10,
            int spirituality = 10, int recovery = 2)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));

            definitions = cards.ToDictionary(card => card.CardId);
            this.capacity = capacity;
            players = new[] { new PlayerState(gold, spirituality, recovery), new PlayerState(gold, spirituality, recovery) };
        }

        // 双方构筑均有效后再设置资源上限、发起手牌。旧布阵测试不装入牌组。
        public void PrepareDecks(IEnumerable<string> p1, IEnumerable<string> p2, DeckRules rules, int seed)
        {
            if (HasDecks || TurnNumber != 0)
                throw new InvalidOperationException("仅可在开局前准备一次牌组。");
            if (rules == null)
                throw new ArgumentNullException(nameof(rules));
            if (players.Any(p => p.Gold > rules.GoldCap || p.Spirituality > rules.SpiritCap))
                throw new ArgumentException("初始资源超出牌局上限。");

            var first = rules.Build(p1, definitions, seed, 0);
            var second = rules.Build(p2, definitions, seed, 1);
            players[0].Prepare(0, rules, first);
            players[1].Prepare(1, rules, second);
            DeckSeed = seed;
            deckRules = rules;
        }

        public PlayerState Player(int ownerId) => players[ownerId];
        public UnitState Hero(int ownerId) => heroes[ownerId];
        public CardState GetCard(int id) => id > 0 && id <= instances.Count ? instances[id - 1] : null;
        public UnitState GetUnit(int id) => GetCard(id) as UnitState;

        private IEnumerable<UnitState> Living(int ownerId) =>
            instances.OfType<UnitState>().Where(unit => unit.OwnerId == ownerId && !unit.IsDead);

        // 场外英雄也在登记顺序中。确认预览和实际结算使用同一选择器。
        public UnitState FirstAlly(int ownerId) => Living(ownerId).FirstOrDefault();

        private bool AtCapacity(int ownerId) => Living(ownerId).Count(unit => !unit.IsHero) >= capacity;

        // 测试布置可直接摆在战区内，正式开局走场外入口。
        public UnitState SpawnHero(int ownerId, UnitDefinition definition, int cell)
        {
            if (!BoardState.Contains(cell) || Board.At(cell) != null)
                throw new ArgumentException($"无效的英雄布置 P{ownerId} @{cell}");

            var hero = RegisterHero(ownerId, definition);
            Board.Set(cell, hero);
            return hero;
        }

        public UnitState SpawnReserveHero(int ownerId, UnitDefinition definition)
        {
            var hero = RegisterHero(ownerId, definition);
            hero.IsOffBoard = true;
            Board.SetReserve(ownerId, hero);
            return hero;
        }

        // 同一英雄只登记一次，进退场不触发打出或召唤。
        private UnitState RegisterHero(int ownerId, UnitDefinition definition)
        {
            if (TurnNumber != 0 || ownerId < 0 || ownerId >= players.Length ||
                heroes[ownerId] != null || definition == null)
                throw new ArgumentException($"无效的英雄布置 P{ownerId}");

            var hero = new UnitState(instances.Count + 1, ownerId, definition, true);
            instances.Add(hero);
            heroes[ownerId] = hero;
            return hero;
        }

        // 仅用于开局布置，不能在行动中绕过费用或触发打出能力。
        public UnitState Spawn(string cardId, int ownerId, int cell)
        {
            if (TurnNumber != 0 || ownerId < 0 || ownerId >= players.Length ||
                !BoardState.Contains(cell) || Board.At(cell) != null || AtCapacity(ownerId) ||
                !definitions.TryGetValue(cardId, out var card) || card is not UnitDefinition unit)
                throw new ArgumentException($"无效的测试布置 {cardId} P{ownerId} @{cell}");

            return Enter(unit, ownerId, cell);
        }

        private UnitState Enter(UnitDefinition definition, int ownerId, int cell, HandCard origin = null)
        {
            var unit = new UnitState(instances.Count + 1, ownerId, definition, origin: origin);
            instances.Add(unit);
            Board.Set(cell, unit);
            return unit;
        }

        public bool BeginTurn(int ownerId, int turnNumber)
        {
            if (IsFinished || resolving || ownerId < 0 || ownerId >= players.Length || ownerId == CurrentPlayer ||
                turnNumber != TurnNumber + 1 || LastResult?.Reason == FailureReason.TriggerLimit)
                return false;

            resolving = true;
            try
            {
                events.Clear();
                if (CurrentPlayer >= 0)
                {
                    foreach (var unit in Living(CurrentPlayer))
                    {
                        int count = unit.RemoveStatuses(true);
                        if (count > 0)
                            Log(BattleEventType.Expired, unit, unit, count);
                    }
                    CheckDeaths();
                    // 到期效果与遗响可能导致英雄阵亡，终局时不进入下一个回合。
                    if (!ResolveQueue())
                        return Finish(FailureReason.TriggerLimit).Success;
                    if (IsFinished)
                        return Finish(FailureReason.None).Success;
                }

                CurrentPlayer = ownerId;
                TurnNumber = turnNumber;
                Log(BattleEventType.Turn, amount: turnNumber);
                BeginPlayerTurn(Player(ownerId));
                if (IsFinished)
                    return Finish(FailureReason.None).Success;

                foreach (var unit in Living(ownerId))
                {
                    unit.Turn.Begin(turnNumber);
                    Collect(unit, AbilityTrigger.TurnStart);
                }

                return Finish(ResolveQueue() ? FailureReason.None : FailureReason.TriggerLimit).Success;
            }
            finally
            {
                resolving = false;
            }
        }

        public ActionResult Preview(BattleAction action)
        {
            var reason = Validate(action, out _, out _, out _, out int blocker);
            return new ActionResult(reason, blocker);
        }

        public ActionResult Execute(BattleAction action)
        {
            var reason = Validate(action, out var ability, out var targets, out var eventTargets, out int blocker);
            if (reason != FailureReason.None)
                return new ActionResult(reason, blocker);

            resolving = true;
            try
            {
                events.Clear();
                ExecutionId++;
                var source = GetUnit(action.SourceId);
                switch (action.Kind)
                {
                    case ActionKind.Play:
                        Play(action, eventTargets);
                        break;
                    case ActionKind.Move:
                        Move(source, action.Path);
                        break;
                    case ActionKind.Withdraw:
                    case ActionKind.Return:
                        ChangeHeroPosition(source, action);
                        break;
                    case ActionKind.Melee:
                        if (action.Path is { Length: > 0 })
                            Move(source, action.Path);
                        source.Turn.Attack();
                        Exchange(source, GetUnit(action.Targets[0]));
                        break;
                    case ActionKind.Activate:
                        source.Turn.Attack();
                        Player(CurrentPlayer).Pay(ability.Cost);
                        pending.Enqueue((source, ability, targets));
                        break;
                }

                return Finish(ResolveQueue() ? FailureReason.None : FailureReason.TriggerLimit);
            }
            finally
            {
                resolving = false;
            }
        }

        private void Move(UnitState source, int[] path)
        {
            int cell = path[path.Length - 1];
            source.Turn.Move();
            Board.Set(Board.Position(source), null);
            Board.Set(cell, source);
            Log(BattleEventType.Moved, source, cell: cell);
        }

        private FailureReason CheckMove(UnitState source, int from, int[] path)
        {
            if (source.MovesLeft == 0)
                return FailureReason.NoMoves;
            return Board.CheckPath(from, path ?? Array.Empty<int>(), source.MovementRange);
        }

        private int HeroActionCell(UnitState hero, BattleAction action)
        {
            if (action.Kind == ActionKind.Withdraw)
                return Board.Position(hero);
            return hero.ReturnCell == -1 ? action.Cell : hero.ReturnCell;
        }

        private void ChangeHeroPosition(UnitState hero, BattleAction action)
        {
            int cell = HeroActionCell(hero, action);
            hero.Turn.SpendActions();
            hero.IsOffBoard = action.Kind == ActionKind.Withdraw;
            if (hero.IsOffBoard)
            {
                hero.ReturnCell = cell;
                Board.Set(cell, null);
                Board.SetReserve(hero.OwnerId, hero);
                Log(BattleEventType.Withdrawn, hero, cell: cell);
            }
            else
            {
                Board.SetReserve(hero.OwnerId, null);
                hero.ReturnCell = -1;
                Board.Set(cell, hero);
                Log(BattleEventType.Returned, hero, cell: cell);
            }
        }

        private FailureReason CheckHeroPosition(BattleAction action, UnitState hero)
        {
            if (hero != Hero(CurrentPlayer) || hero.IsOffBoard != (action.Kind == ActionKind.Return) ||
                action.Path is { Length: > 0 } || action.Targets is { Length: > 0 })
                return FailureReason.InvalidTarget;
            if (hero.Turn.HasActed)
                return FailureReason.AlreadyActed;

            // 首次入场可选列。退场后原格仍可被占用，不接受改列或自动寻找空位。
            int cell = HeroActionCell(hero, action);
            if (action.Cell != -1 && (!hero.IsOffBoard || action.Cell != cell))
                return FailureReason.InvalidTarget;
            if (cell == -1)
                return FailureReason.MissingTarget;
            if (!BoardState.Contains(cell))
                return FailureReason.OutOfBounds;
            if (cell / BoardState.Columns != BoardState.BackRow(CurrentPlayer))
                return FailureReason.WrongRow;
            if (hero.IsOffBoard && Board.At(cell) != null)
                return FailureReason.Occupied;
            return FailureReason.None;
        }

        // 场内兼容只提交实例 ID 的旧指令。场外无唯一格，手选时必须绑定实际入口。
        private int SelectedCell(UnitState target, int[] cells, int index)
        {
            int cell = cells == null ? Board.Position(target) : cells[index];
            return Board.TargetAt(cell) == target ? cell : -1;
        }

        private FailureReason Validate(BattleAction action, out AbilityDefinition ability,
            out UnitState[] targets, out UnitState[][] eventTargets, out int blocker)
        {
            ability = null;
            targets = null;
            eventTargets = null;
            blocker = -1;
            if (IsFinished)
                return FailureReason.GameOver;
            if (resolving)
                return FailureReason.Busy;
            if (LastResult?.Reason == FailureReason.TriggerLimit)
                return FailureReason.TriggerLimit;
            if (action == null || CurrentPlayer < 0 || action.PlayerId != CurrentPlayer)
                return FailureReason.WrongTurn;
            if (action.TargetCells != null && action.TargetCells.Length != (action.Targets?.Length ?? 0))
                return FailureReason.InvalidTarget;
            if (action.Kind == ActionKind.Play)
                return CheckPlay(action, out eventTargets, out blocker);

            var source = GetUnit(action.SourceId);
            if (source == null || source.IsDead)
                return FailureReason.NoSource;
            if (source.OwnerId != CurrentPlayer)
                return FailureReason.WrongOwner;
            if (source.IsSleeping)
                return FailureReason.Sleeping;
            if (action.Kind == ActionKind.Withdraw || action.Kind == ActionKind.Return)
                return CheckHeroPosition(action, source);
            if (source.IsOffBoard)
                return FailureReason.OffBoard;

            int from = Board.Position(source);
            if (action.Kind == ActionKind.Move)
                return CheckMove(source, from, action.Path);

            if (source.AttacksLeft == 0)
                return FailureReason.NoAttacks;
            if (action.Kind == ActionKind.Melee)
            {
                if (action.Targets == null || action.Targets.Length != 1)
                    return FailureReason.MissingTarget;
                var target = GetUnit(action.Targets[0]);
                if (target == null || target.IsDead || target.OwnerId == CurrentPlayer)
                    return FailureReason.NeedEnemy;
                // 先校验整条指令。任何一项失败都不移动，也不消耗攻击次数。
                int targetCell = SelectedCell(target, action.TargetCells, 0);
                if (targetCell < 0)
                    return FailureReason.InvalidTarget;
                if (action.Path is { Length: > 0 })
                {
                    if (BoardState.Distance(from, targetCell) == 1)
                        return FailureReason.InvalidTarget;
                    var reason = CheckMove(source, from, action.Path);
                    if (reason != FailureReason.None)
                        return reason;
                    from = action.Path[action.Path.Length - 1];
                }
                return BoardState.Distance(from, targetCell) == 1
                    ? FailureReason.None : FailureReason.OutOfRange;
            }

            if (action.Kind != ActionKind.Activate)
                return FailureReason.UnknownAbility;
            ability = source.Card.Abilities.FirstOrDefault(a =>
                a.Trigger == AbilityTrigger.Activate && a.EntryId == action.EntryId);
            if (ability == null)
                return FailureReason.UnknownAbility;

            var cost = Player(CurrentPlayer).Check(ability.Cost);
            if (cost != FailureReason.None)
                return cost;

            return ResolveTargets(source, ability, action.Targets ?? Array.Empty<int>(), out targets, out blocker,
                action.TargetCells);
        }

        private FailureReason CheckPlay(BattleAction action, out UnitState[][] eventTargets, out int blocker)
        {
            eventTargets = null;
            blocker = -1;
            if (action.CardId == null || !definitions.TryGetValue(action.CardId, out var card))
                return FailureReason.UnknownCard;

            var player = Player(CurrentPlayer);
            if (HasDecks && player.FindCard(action.HandId)?.Card != card)
                return FailureReason.NotInHand;
            if (!card.RequiresCaster && action.SourceId != 0)
                return FailureReason.InvalidTarget;

            if (card is UnitDefinition unit)
            {
                if (action.Targets is { Length: > 0 })
                    return FailureReason.InvalidTarget;
                if (AtCapacity(CurrentPlayer))
                    return FailureReason.Capacity;
                if (!BoardState.Contains(action.Cell))
                    return FailureReason.OutOfBounds;
                int row = BoardState.DeploymentRow(CurrentPlayer, unit.ActionType);
                if (action.Cell / BoardState.Columns != row)
                    return FailureReason.WrongRow;
                if (Board.At(action.Cell) != null)
                    return FailureReason.Occupied;
                return player.Check(card.BaseCost);
            }

            // 魔法不占格。所有条目的手选槽共用一个选择序列，自动目标在付款前一并锁定。
            var choices = action.Targets ?? Array.Empty<int>();
            if (action.Cell != -1 || choices.Length > card.PlayTargets.Count)
                return FailureReason.InvalidTarget;
            var cost = player.Check(card.BaseCost);
            if (cost != FailureReason.None)
                return cost;

            UnitState caster = null;
            if (card.RequiresCaster)
            {
                if (action.SourceId == 0)
                {
                    if (choices.Length != 0)
                        return FailureReason.InvalidTarget;
                    // 手牌可用性检查。施法者必须能完成此牌的所有槽位，包括自动目标。
                    foreach (var candidate in Living(CurrentPlayer))
                    {
                        if (CheckCaster(candidate) != FailureReason.None)
                            continue;
                        var check = CheckEventTargets(card, candidate, choices, action.TargetCells, out _, out _);
                        if (check == FailureReason.None || check == FailureReason.MissingTarget)
                            return FailureReason.MissingTarget;
                    }
                    return FailureReason.NoCaster;
                }

                caster = GetUnit(action.SourceId);
                var reason = CheckCaster(caster);
                if (reason != FailureReason.None)
                    return reason;
            }

            return CheckEventTargets(card, caster, choices, action.TargetCells, out eventTargets, out blocker);
        }

        private FailureReason CheckCaster(UnitState caster)
        {
            if (caster == null || caster.IsDead)
                return FailureReason.NoSource;
            if (caster.OwnerId != CurrentPlayer)
                return FailureReason.WrongOwner;
            if (caster.IsOffBoard || !BoardState.Contains(Board.Position(caster)))
                return FailureReason.OffBoard;
            if (caster.IsSleeping)
                return FailureReason.Sleeping;
            return caster.HasActionsLeft ? FailureReason.None : FailureReason.AlreadyActed;
        }

        private FailureReason CheckEventTargets(CardDefinition card, UnitState caster, int[] choices, int[] cells,
            out UnitState[][] eventTargets, out int blocker)
        {
            blocker = -1;
            int selected = 0;
            eventTargets = new UnitState[card.Abilities.Count][];
            for (int i = 0; i < card.Abilities.Count; i++)
            {
                var reason = ResolveTargets(caster, card.Abilities[i], choices, ref selected,
                    out eventTargets[i], out blocker, cells, card);
                if (reason != FailureReason.None)
                    return reason;
            }

            return selected == card.PlayTargets.Count ? FailureReason.None : FailureReason.MissingTarget;
        }

        private FailureReason ResolveTargets(CardState source, AbilityDefinition ability, int[] choices,
            out UnitState[] targets, out int blocker, int[] cells = null)
        {
            int selected = 0;
            var reason = ResolveTargets(source, ability, choices, ref selected, out targets, out blocker, cells);
            return reason == FailureReason.None && selected < choices.Length ? FailureReason.InvalidTarget : reason;
        }

        // 事件打出前还没有来源实例。施法者仅提供站位，射程由魔法本身决定。
        private FailureReason ResolveTargets(CardState source, AbilityDefinition ability, int[] choices, ref int selected,
            out UnitState[] targets, out int blocker, int[] cells, CardDefinition spell = null)
        {
            blocker = -1;
            targets = new UnitState[ability.Targets.Count];
            int ownerId = source?.OwnerId ?? CurrentPlayer;
            var caster = ability.Trigger == AbilityTrigger.Activate || spell?.RequiresCaster == true
                ? (UnitState)source : null;
            for (int slot = 0; slot < targets.Length; slot++)
            {
                var type = ability.Targets[slot];
                int cell = -1;
                if (type == AbilityTargetType.Self)
                    targets[slot] = source as UnitState;
                else if (type == AbilityTargetType.FirstAlly)
                {
                    targets[slot] = FirstAlly(ownerId);
                    if (spell != null && targets[slot] == null)
                        return FailureReason.NeedAlly;
                }
                else
                {
                    if (selected >= choices.Length)
                    {
                        if (spell == null)
                            return FailureReason.MissingTarget;
                        // 魔法允许多槽选同一目标。每个未填槽均有合法候选，即可保留当前选择。
                        bool friendly = type == AbilityTargetType.Ally;
                        var candidates = Living(friendly ? ownerId : 1 - ownerId);
                        if (!candidates.Any(unit => caster == null ||
                            Board.CheckRay(caster, unit, out _, spellRange: spell.SpellRange) == FailureReason.None))
                            return friendly ? FailureReason.NeedAlly : FailureReason.NeedEnemy;
                        continue;
                    }
                    var target = GetUnit(choices[selected]);
                    if (target == null || target.IsDead)
                        return FailureReason.InvalidTarget;
                    cell = SelectedCell(target, cells, selected++);
                    if (cell < 0)
                        return FailureReason.InvalidTarget;
                    bool ally = target.OwnerId == ownerId;
                    if (type == AbilityTargetType.Enemy && ally)
                        return FailureReason.NeedEnemy;
                    if (type == AbilityTargetType.Ally && !ally)
                        return FailureReason.NeedAlly;

                    targets[slot] = target;
                }

                // 自动选取也遵守射线。只有显式自身槽没有距离要求。
                if (caster != null && type != AbilityTargetType.Self)
                {
                    if (targets[slot] == null)
                        return FailureReason.NeedAlly;
                    var ray = Board.CheckRay(caster, targets[slot], out blocker, cell, spell?.SpellRange);
                    if (ray != FailureReason.None)
                        return ray;
                }
            }

            return FailureReason.None;
        }
    }
}
