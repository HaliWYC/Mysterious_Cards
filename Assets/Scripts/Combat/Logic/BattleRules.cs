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
        // 同一份本地卡表可反复还原选技前、选技后和晋升后的英雄。
        private readonly UnitDefinition[] startingHeroes = new UnitDefinition[2];
        private readonly int capacity;
        private DeckRules deckRules;
        private readonly IReadOnlyList<CardDefinition>[] clownDecks = new IReadOnlyList<CardDefinition>[2];
        private bool resolving;

        public BoardState Board { get; } = new();
        public int TurnNumber { get; private set; }
        public int CurrentPlayer { get; private set; } = -1;
        public int ExecutionId { get; private set; }
        public bool HasDecks => IsMirror ? Player(0).HandLimit > 0 : deckRules != null;
        public bool HasPendingScry => pendingScry != null || mirrorScryPending;
        private bool mirrorScryPending;
        private int mirrorViewer = -1;
        private bool IsMirror => mirrorViewer >= 0;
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
        public void PrepareDecks(IEnumerable<string> p1, IEnumerable<string> p2, DeckRules rules, int seed,
            IEnumerable<string> p1ClownDeck = null, IEnumerable<string> p2ClownDeck = null)
        {
            if (IsMirror || HasDecks || TurnNumber != 0)
                throw new InvalidOperationException("仅可在开局前准备一次牌组。");
            if (rules == null)
                throw new ArgumentNullException(nameof(rules));
            if (players.Any(p => p.Gold > rules.GoldCap || p.Spirituality > rules.SpiritCap))
                throw new ArgumentException("初始资源超出牌局上限。");

            PathwayType Path(int seat) => Hero(seat)?.Definition.CardAffiliation.Pathway ?? PathwayType.None;
            var first = rules.Build(p1, definitions, seed, 0, Path(0));
            var second = rules.Build(p2, definitions, seed, 1, Path(1));
            // 只冻结各自的备牌定义，晋升前不生成副本，不改变开局洗牌、抽牌及初始单位统计。
            var firstReserve = rules.Validate(p1ClownDeck ?? Array.Empty<string>(), definitions, 0, Path(0), 8);
            var secondReserve = rules.Validate(p2ClownDeck ?? Array.Empty<string>(), definitions, 1, Path(1), 8);
            clownDecks[0] = firstReserve;
            clownDecks[1] = secondReserve;
            players[0].Prepare(0, rules, first);
            players[1].Prepare(1, rules, second);
            scryRandom = new[] { new Random(seed ^ 0x4b81a9ef), new Random(seed ^ 0x3a567dc1) };
            DeckSeed = seed;
            deckRules = rules;
        }

        // 后手先选，先手最后确认后可直接开始。选择阶段不推进回合，不向手牌发出指令。
        public int OpeningPlayer { get; private set; } = -1;
        internal void OfferStartingAbilities()
        {
            if (IsMirror || TurnNumber != 1 || OpeningPlayer >= 0)
                throw new InvalidOperationException("仅在开局提供起始能力选择。");
            for (int i = 0; i < 2; i++)
            {
                int owner = i == 0 ? 1 - CurrentPlayer : CurrentPlayer;
                if (Hero(owner)?.Card.Abilities.Count > 1)
                {
                    OpeningPlayer = owner;
                    return;
                }
            }
        }

        public bool ChooseOpening(int owner, string entryId)
        {
            if (IsMirror || owner < 0 || owner != OpeningPlayer)
                return false;
            var hero = Hero(owner);
            var choice = hero.Card.Abilities.FirstOrDefault(a => a.EntryId == entryId);
            if (choice == null)
                return false;
            hero.ChooseStartingAbility(choice);
            OpeningPlayer = owner != CurrentPlayer && Hero(CurrentPlayer)?.Card.Abilities.Count > 1 ? CurrentPlayer : -1;
            return true;
        }

        public PlayerState Player(int ownerId) => players[ownerId];
        public UnitState Hero(int ownerId) => heroes[ownerId];
        public CardState GetCard(int id) => id > 0 && id <= instances.Count ? instances[id - 1] : null;
        public UnitState GetUnit(int id) => GetCard(id) as UnitState;

        internal IEnumerable<UnitState> Living(int ownerId) =>
            instances.OfType<UnitState>().Where(unit => unit.OwnerId == ownerId && !unit.IsDead && !unit.IsIngredient);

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
            if (IsMirror || TurnNumber != 0 || ownerId < 0 || ownerId >= players.Length ||
                heroes[ownerId] != null || definition == null)
                throw new ArgumentException($"无效的英雄布置 P{ownerId}");

            var hero = new UnitState(instances.Count + 1, ownerId, definition, true);
            instances.Add(hero);
            heroes[ownerId] = hero;
            startingHeroes[ownerId] = definition;
            return hero;
        }

        // 仅用于开局布置，不能在行动中绕过费用或触发打出能力。
        public UnitState Spawn(string cardId, int ownerId, int cell)
        {
            if (IsMirror || TurnNumber != 0 || ownerId < 0 || ownerId >= players.Length ||
                !BoardState.Contains(cell) || Board.At(cell) != null || AtCapacity(ownerId) ||
                !definitions.TryGetValue(cardId, out var card) || card is not UnitDefinition unit)
                throw new ArgumentException($"无效的测试布置 {cardId} P{ownerId} @{cell}");

            return Enter(unit, ownerId, cell);
        }

        // 在战前从规则卡表布置一只无主猎物，不生成手牌或占用玩家容量。
        public UnitState SpawnNeutral(string cardId, int cell)
        {
            if (IsMirror || TurnNumber != 0 || !BoardState.Contains(cell) || Board.At(cell) != null ||
                !definitions.TryGetValue(cardId, out var card) || card is not UnitDefinition unit ||
                unit.Abilities.Count != 0 || unit.BaseMovesPerTurn != 0 || unit.BaseAttacksPerTurn != 0)
                throw new ArgumentException($"中立生物须在开局前放入空格，且没有行动或能力 {cardId} @{cell}");

            return Enter(unit, UnitState.NeutralOwnerId, cell, isIngredient: true);
        }

        private UnitState Enter(UnitDefinition definition, int ownerId, int cell, HandCard origin = null,
            bool isIngredient = false)
        {
            var unit = new UnitState(instances.Count + 1, ownerId, definition, origin: origin, isIngredient: isIngredient);
            instances.Add(unit);
            Board.Set(cell, unit);
            return unit;
        }

        private void GrantCharges(UnitState unit, ChargeTrigger trigger)
        {
            if (unit.Definition.ChargeRules.Count == 0 || unit.IsOffBoard || unit.IsDying)
                return;
            foreach (var rule in unit.Definition.ChargeRules)
            {
                if (rule.Trigger != trigger)
                    continue;
                int count = rule.Count switch
                {
                    ChargeCount.Fixed => 1,
                    ChargeCount.StartingDeck => Player(unit.OwnerId).StartingUnits(rule.Creature),
                    ChargeCount.AlliedUnits => Living(unit.OwnerId).Count(other => !other.IsOffBoard && !other.IsDying &&
                        (rule.Creature == CreatureType.Unspecified || other.Definition.CreatureTypes.Contains(rule.Creature))),
                    _ => throw new ArgumentOutOfRangeException(nameof(rule.Count))
                };
                unit.GainCharges((long)(count / rule.Every) * rule.Amount);
            }
        }

        // 仅由本地对局或房间服务在到期后调用。手动结束回合仍需先完成所有占卜选择。
        public bool ExpireTurn() => CurrentPlayer >= 0 && BeginTurn(1 - CurrentPlayer, TurnNumber + 1, true);

        public bool BeginTurn(int ownerId, int turnNumber) => BeginTurn(ownerId, turnNumber, false);

        private bool BeginTurn(int ownerId, int turnNumber, bool expired)
        {
            if (IsMirror || IsFinished || resolving || ((HasPendingScry || HasPendingGoldTarget) && !expired) ||
                OpeningPlayer >= 0 || ownerId < 0 || ownerId >= players.Length || ownerId == CurrentPlayer ||
                turnNumber != TurnNumber + 1 || LastResult?.Reason == FailureReason.TriggerLimit)
                return false;

            resolving = true;
            try
            {
                events.Clear();
                if (pendingScry?.View.IsDiscovery == true)
                    FinishDiscovery(0);
                else if (pendingScry != null)
                {
                    // 未猜视为失败。已猜对的应验与换手共用一批反馈，疲劳致死则立即停局。
                    if (!pendingScry.View.Correct.HasValue)
                        ResolveGuess(-1);
                    if (!CloseScry())
                        return Finish(FailureReason.TriggerLimit).Success;
                    if (IsFinished)
                        return Finish(FailureReason.None).Success;
                }
                // 超时放弃可选追击，必选的金镑占卜优先敌方英雄，其次按入场顺序。
                while (HasPendingGoldTarget)
                {
                    ResolveGoldTarget(PendingReplays > 0 ? null : DefaultGoldTarget());
                    if (!ResolveQueue())
                        return Finish(FailureReason.TriggerLimit).Success;
                    if (IsFinished)
                        return Finish(FailureReason.None).Success;
                }
                int endingGold = 0;
                if (CurrentPlayer < 0)
                {
                    // 测试预置单位可能早于牌组创建。双方布置、初始牌组就绪后统一计算部署奖励。
                    foreach (var unit in instances.OfType<UnitState>())
                        if (!unit.IsHero && !unit.IsIngredient)
                            GrantCharges(unit, ChargeTrigger.Deployed);
                }
                else
                {
                    foreach (var unit in Living(CurrentPlayer))
                        GrantCharges(unit, ChargeTrigger.TurnEnd);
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
                    if (!IsFinished)
                        ResolveHarmForecasts(null, null);
                    // 结束阶段触发的临时资源同样在本回合清空。
                    foreach (var card in instances)
                        if (card.OwnerId == CurrentPlayer && card is UnitState unit)
                            unit.ClearTemporaryMovement();
                    endingGold = Player(CurrentPlayer).Gold;
                    var expiredCards = Player(CurrentPlayer).RemoveEvanescent();
                    if (expiredCards.Length > 0)
                        Log(BattleEventType.Vanished, amount: expiredCards.Length, overflow: expiredCards);
                    Player(CurrentPlayer).EndTurn();
                    if (IsFinished)
                        return Finish(FailureReason.None).Success;
                }

                CurrentPlayer = ownerId;
                TurnNumber = turnNumber;
                // 三条守则独立计次。敌方回合也可能由反击完成，换手即重置双方。
                foreach (var hero in heroes)
                    if (hero != null)
                        hero.CompletedActs = ClownAct.None;
                Log(BattleEventType.Turn, amount: turnNumber);
                if (nextHeroMovement[ownerId] > 0)
                {
                    Hero(ownerId).GrantTemporaryMovement(nextHeroMovement[ownerId]);
                    nextHeroMovement[ownerId] = 0;
                }
                BeginPlayerTurn(Player(ownerId), endingGold);
                // 先兑现本次占卜的应验，取得的护甲可抵挡随后结算的火焰。
                if (!ResolveQueue())
                    return Finish(FailureReason.TriggerLimit).Success;
                if (IsFinished)
                    return Finish(FailureReason.None).Success;

                // 冷却已推进。按交接时的位置结算火焰与死亡，再让存活者行动或触发回合能力。
                bool goatBurned = BurnAtTurnStart(ownerId);
                if (!ResolveQueue())
                    return Finish(FailureReason.TriggerLimit).Success;
                if (IsFinished)
                    return Finish(FailureReason.None).Success;

                // 材料刷新可能创建新实例，回合效果只遍历此刻的存活单位。
                foreach (var unit in Living(ownerId).ToArray())
                {
                    unit.BeginTurn(turnNumber, Player(ownerId).TurnsTaken);
                    if (unit.TickStealth())
                        Log(BattleEventType.Revealed, unit, unit);
                    if (unit.IsHero)
                        TickAdvancement(unit, goatBurned);
                    GrantCharges(unit, ChargeTrigger.TurnStart);
                    if (!unit.IsSleeping)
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
            if (IsMirror)
                return new ActionResult(FailureReason.Busy);
            var reason = Validate(action, out var ability, out var targets, out var eventTargets, out int blocker,
                committing: true);
            if (reason != FailureReason.None)
                return new ActionResult(reason, blocker);

            resolving = true;
            try
            {
                events.Clear();
                ExecutionId++;
                if (action.UseRevelation)
                    Player(CurrentPlayer).SpendRevelation();
                var source = GetUnit(action.SourceId);
                switch (action.Kind)
                {
                    case ActionKind.GoldTarget:
                        ResolveGoldTarget(GetUnit(action.Targets[0]));
                        break;
                    case ActionKind.SeekMaterials:
                        SeekMaterials(source);
                        break;
                    case ActionKind.Advance:
                        StartAdvancement(source, ability);
                        break;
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
                        Reveal(source);
                        source.Turn.Attack(basic: true);
                        Exchange(source, GetUnit(action.Targets[0]));
                        break;
                    case ActionKind.Activate:
                        Reveal(source);
                        if (ability.IsScry)
                            source.Turn.Scry();
                        else if (ability.ConjuresKnives)
                            source.Turn.KnivesUsed = true;
                        else if (ability.ChargeCost > 0)
                            source.SpendCharges(ability.ChargeCost);
                        else
                            source.Turn.Attack();
                        Player(CurrentPlayer).Pay(ability.Cost);
                        if (ability.IsDream)
                        {
                            source.Predict(ability, action.Prediction);
                            source.RecordUse(ability.EntryId);
                            Log(BattleEventType.Activated, source, entry: ability.EntryId);
                            Log(BattleEventType.DreamStarted, source, entry: ability.EntryId);
                        }
                        else
                            pending.Enqueue((source, ability, targets, action));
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
            int from = Board.Position(source);
            int cell = path[path.Length - 1];
            source.SpendMovement(path.Length);
            Board.Set(from, null);
            Board.Set(cell, source);
            Log(BattleEventType.Moved, source, cell: cell);
            CheckDanceMove(source, from, cell);
            OnActiveMove(source, path.Length);
            // 普通移动与走近普攻共用已完整校验的路线。只按实际经过的格子采集。
            PickRose(source, path);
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
            out UnitState[] targets, out UnitState[][] eventTargets, out int blocker, bool committing = false)
        {
            ability = null;
            targets = null;
            eventTargets = null;
            blocker = -1;
            if (IsFinished)
                return FailureReason.GameOver;
            if (resolving || HasPendingScry || OpeningPlayer >= 0)
                return FailureReason.Busy;
            if (LastResult?.Reason == FailureReason.TriggerLimit)
                return FailureReason.TriggerLimit;
            if (action == null || CurrentPlayer < 0 || action.PlayerId != CurrentPlayer ||
                IsMirror && action.PlayerId != mirrorViewer)
                return FailureReason.WrongTurn;
            if (action.TargetCells != null && action.TargetCells.Length != (action.Targets?.Length ?? 0))
                return FailureReason.InvalidTarget;
            if (action.Parity != -1 && action.Kind != ActionKind.Play ||
                action.UseRevelation && action.Kind is not (ActionKind.Play or ActionKind.Activate))
                return FailureReason.InvalidTarget;
            if (action.Kind == ActionKind.GoldTarget)
                return CheckGoldTarget(action);
            if (HasPendingGoldTarget)
                return FailureReason.Busy;
            if (action.Kind == ActionKind.Play)
                return CheckPlay(action, committing, out eventTargets, out blocker);

            var source = GetUnit(action.SourceId);
            if (source == null || source.IsDead)
                return FailureReason.NoSource;
            if (source.OwnerId != CurrentPlayer)
                return FailureReason.WrongOwner;
            if (source.IsIngredient)
                return FailureReason.InvalidTarget;
            if (source.IsDreaming)
                return FailureReason.Sleeping;
            if (source.AdvancingTurns > 0)
                return FailureReason.Advancing;
            if (action.Kind == ActionKind.Advance || action.Kind == ActionKind.SeekMaterials)
                return CheckAdvancement(action, source, out ability, out targets, out blocker);
            if (source.IsSleeping)
                return FailureReason.Sleeping;
            if (action.Kind == ActionKind.Withdraw || action.Kind == ActionKind.Return)
                return CheckHeroPosition(action, source);
            if (action.Kind == ActionKind.Activate)
                ability = source.Card.Abilities.FirstOrDefault(a =>
                    a.Trigger == AbilityTrigger.Activate && a.EntryId == action.EntryId);
            if (action.Prediction != (CardType)(-1) && ability?.IsDream != true)
                return FailureReason.InvalidTarget;
            if (action.UseRevelation)
            {
                if (ability == null || ability.Revelation == RevelationEffect.None)
                    return FailureReason.InvalidTarget;
                if (Player(CurrentPlayer).Revelation == 0)
                    return FailureReason.NotEnoughRevelation;
            }
            if (source.IsOffBoard && ability?.IsScry != true)
                return FailureReason.OffBoard;

            int from = Board.Position(source);
            if (action.Kind == ActionKind.Move)
                return CheckMove(source, from, action.Path);

            if (ability?.IsScry == true)
            {
                if (ability.IsDream)
                {
                    if (source != Hero(CurrentPlayer) || !PredictionTypes.Contains(action.Prediction) ||
                        action.Cell != -1 || action.CardId != null || action.HandId != 0 || action.Path is { Length: > 0 })
                        return FailureReason.InvalidTarget;
                    if (source.Turn.HasActed)
                        return FailureReason.AlreadyActed;
                    if (source.PendingPrediction.HasValue)
                        return FailureReason.PredictionPending;
                }
                if (source.Turn.ActionsSpent)
                    return FailureReason.AlreadyActed;
                if (source.Turn.ScryUsed)
                    return FailureReason.ScryUsed;
                var availability = CheckScry(source, ability);
                if (availability != FailureReason.None)
                    return availability;
            }
            else if (ability?.ConjuresKnives == true)
            {
                if (source != Hero(CurrentPlayer) || !HasDecks || !HasKnifePair())
                    return FailureReason.UnknownCard;
                if (!source.CanConjure)
                    return FailureReason.AlreadyActed;
                if (Player(CurrentPlayer).Hand.Count >= Player(CurrentPlayer).HandLimit)
                    return FailureReason.FullHand;
            }
            else if (ability?.ChargeCost > 0)
            {
                if (source.Turn.ActionsSpent)
                    return FailureReason.AlreadyActed;
                if (source.Charges < ability.ChargeCost)
                    return FailureReason.NotEnoughCharges;
            }
            else if (source.AttacksLeft == 0)
                return FailureReason.NoAttacks;
            if (action.Kind == ActionKind.Melee)
            {
                if (action.Targets == null || action.Targets.Length != 1)
                    return FailureReason.MissingTarget;
                var target = GetUnit(action.Targets[0]);
                if (target is { IsDead: false } && target.IsHiddenFrom(CurrentPlayer))
                    return FailureReason.Stealthed;
                if (target == null || target.IsDead || !target.IsAttackTargetFor(CurrentPlayer))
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
                if (BoardState.Distance(from, targetCell) != 1)
                    return FailureReason.OutOfRange;
                blocker = Board.TauntProtector(targetCell);
                return blocker >= 0 ? FailureReason.Taunted : FailureReason.None;
            }

            if (ability == null)
                return FailureReason.UnknownAbility;

            var cost = Player(CurrentPlayer).Check(ability.Cost);
            if (cost != FailureReason.None)
                return cost;

            return ResolveTargets(source, ability, action.Targets ?? Array.Empty<int>(), out targets, out blocker,
                action.TargetCells);
        }

        private FailureReason CheckPlay(BattleAction action, bool committing, out UnitState[][] eventTargets, out int blocker)
        {
            eventTargets = null;
            blocker = -1;
            if (action.CardId == null || !definitions.TryGetValue(action.CardId, out var card))
                return FailureReason.UnknownCard;

            var player = Player(CurrentPlayer);
            if (HasDecks)
            {
                var copy = player.FindCard(action.HandId);
                if (copy?.Card != card)
                    return FailureReason.NotInHand;
                if (copy.IsSealed)
                    return FailureReason.Sealed;
            }
            if (!card.RequiresCaster && action.SourceId != 0)
                return FailureReason.InvalidTarget;

            // 预览允许尚未决定奇偶，提交时只能携带合法且与本牌匹配的选择。
            var spell = card.CardType == CardType.Event ? card.Abilities.FirstOrDefault() : null;
            var effect = spell?.Effects[0].Type;
            if (effect == EffectType.PredictGold)
            {
                if (Hero(CurrentPlayer) == null || action.Parity is not (0 or 1) && (committing || action.Parity != -1))
                    return FailureReason.InvalidTarget;
            }
            else if (action.Parity != -1)
                return FailureReason.InvalidTarget;
            if (effect == EffectType.Discover && player.DeckCount == 0)
                return FailureReason.EmptyDeck;
            if (action.UseRevelation)
            {
                if (spell == null || spell.Revelation == RevelationEffect.None)
                    return FailureReason.InvalidTarget;
                if (player.Revelation == 0)
                    return FailureReason.NotEnoughRevelation;
            }

            if (card is UnitDefinition unit)
            {
                if (action.Targets is { Length: > 0 })
                    return FailureReason.InvalidTarget;
                if (AtCapacity(CurrentPlayer))
                    return FailureReason.Capacity;
                if (!BoardState.Contains(action.Cell))
                    return FailureReason.OutOfBounds;
                if (!BoardState.IsDeploymentRow(CurrentPlayer, unit, action.Cell / BoardState.Columns))
                    return FailureReason.WrongRow;
                if (Board.At(action.Cell) != null)
                    return FailureReason.Occupied;
                return player.Check(card.BaseCost);
            }

            if (card.TargetsCell)
            {
                if (!BoardState.Contains(action.Cell))
                    return FailureReason.OutOfBounds;
                if (action.Targets is { Length: > 0 } || action.TargetCells is { Length: > 0 } ||
                    action.Path is { Length: > 0 })
                    return FailureReason.InvalidTarget;
            }
            else if (action.Cell != -1)
                return FailureReason.InvalidTarget;

            // 魔法不占格。所有条目的手选槽共用一个选择序列，自动目标在付款前一并锁定。
            var choices = action.Targets ?? Array.Empty<int>();
            bool secondAlly = action.UseRevelation && spell?.Revelation == RevelationEffect.SecondAlly;
            if (choices.Length > card.PlayTargets.Count + (secondAlly ? 1 : 0))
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
                        if (CheckCaster(candidate, card) != FailureReason.None)
                            continue;
                        var check = CheckEventTargets(card, candidate, choices, action.TargetCells, out _, out _);
                        if (check == FailureReason.None || check == FailureReason.MissingTarget)
                            return FailureReason.MissingTarget;
                    }
                    return FailureReason.NoCaster;
                }

                caster = GetUnit(action.SourceId);
                var reason = CheckCaster(caster, card);
                if (reason != FailureReason.None)
                    return reason;
            }

            var checkTargets = CheckEventTargets(card, caster, choices, action.TargetCells, out eventTargets, out blocker);
            if (checkTargets != FailureReason.None || effect != EffectType.PredictHarm)
                return checkTargets;
            if (Hero(CurrentPlayer) == null || Hero(1 - CurrentPlayer) == null)
                return FailureReason.InvalidTarget;
            if (!secondAlly)
                return FailureReason.None;
            // 复用第一槽的友方条件，场外英雄的七个入口只能代表同一个角色。
            if (choices.Length == 1)
                return Living(CurrentPlayer).Any(u => u.Id != choices[0])
                    ? FailureReason.MissingTarget : FailureReason.None;
            var other = GetUnit(choices[1]);
            if (other == null || other.IsDead || other.IsIngredient || other.Id == choices[0] ||
                SelectedCell(other, action.TargetCells, 1) < 0)
                return FailureReason.InvalidTarget;
            if (other.OwnerId != CurrentPlayer)
                return FailureReason.NeedAlly;
            eventTargets[0] = new[] { eventTargets[0][0], other };
            return FailureReason.None;
        }

        private FailureReason CheckCaster(UnitState caster, CardDefinition card)
        {
            if (caster == null || caster.IsDead)
                return FailureReason.NoSource;
            if (caster.OwnerId != CurrentPlayer)
                return FailureReason.WrongOwner;
            if (caster.IsIngredient)
                return FailureReason.InvalidTarget;
            if (caster.AdvancingTurns > 0)
                return FailureReason.Advancing;
            if (caster.IsOffBoard || !BoardState.Contains(Board.Position(caster)))
                return FailureReason.OffBoard;
            if (caster.IsSleeping)
                return FailureReason.Sleeping;
            // 衍生飞刀始终从在场英雄发射，与本回合的普攻和移动次数无关。
            if (card.UsesHeroCaster)
                return caster == Hero(CurrentPlayer) && !caster.Turn.ActionsSpent ? FailureReason.None : FailureReason.NoCaster;
            // 独立的占卜和共鸣不延长普通行动，也不能借此担任施法者。
            return caster.HasMovementLeft || caster.AttacksLeft > 0 ? FailureReason.None : FailureReason.AlreadyActed;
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
                // 玩家和全体目标按归属在结算时展开，不占用手选槽或射线。
                if (type is AbilityTargetType.Owner or AbilityTargetType.AllEnemies or AbilityTargetType.Cell)
                    continue;

                int cell = -1;
                if (type == AbilityTargetType.Self)
                    targets[slot] = source as UnitState;
                else if (type == AbilityTargetType.Hero)
                {
                    var hero = targets[slot] = Hero(ownerId);
                    if (hero == null || hero.IsDead)
                        return FailureReason.NeedAlly;
                    if (ability.Effects.Any(e => e.TargetIndex == slot && e.Type == EffectType.EnsureCrisis))
                    {
                        var crisis = CrisisAbility(hero);
                        if (crisis == null || hero.ScryCooldown(crisis.EntryId) > 0 || hero.CrisisPrimed)
                            return FailureReason.CrisisUnavailable;
                    }
                }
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
                        var candidates = instances.OfType<UnitState>();
                        if (!candidates.Any(unit => !unit.IsDead && MatchesSlot(unit, ownerId, ability, slot) &&
                            (caster == null || Board.CheckRay(caster, unit, out _, spellRange: spell.SpellRange) == FailureReason.None)))
                            return friendly ? FailureReason.NeedAlly : FailureReason.NeedEnemy;
                        continue;
                    }
                    var target = GetUnit(choices[selected]);
                    if (target == null || target.IsDead)
                        return FailureReason.InvalidTarget;
                    cell = SelectedCell(target, cells, selected++);
                    if (cell < 0)
                        return FailureReason.InvalidTarget;
                    if (target.IsHiddenFrom(ownerId))
                        return FailureReason.Stealthed;
                    if (!MatchesSlot(target, ownerId, ability, slot))
                        return type == AbilityTargetType.Ally ? FailureReason.NeedAlly : FailureReason.NeedEnemy;

                    targets[slot] = target;
                }

                // 自动选取也遵守射线。只有显式自身槽没有距离要求。
                if (caster != null && type != AbilityTargetType.Self)
                {
                    if (targets[slot] == null)
                        return FailureReason.NeedAlly;
                    var ray = Board.CheckRay(caster, targets[slot], out blocker, cell,
                        spell?.SpellRange ?? caster.RangeFor(ability));
                    if (ray != FailureReason.None)
                        return ray;
                }
            }

            return FailureReason.None;
        }
    }
}
