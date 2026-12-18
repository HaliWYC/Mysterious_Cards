using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public enum ActionKind { Move, Melee, Activate, Play, Withdraw, Return, Advance, SeekMaterials, GoldTarget }

    public enum FailureReason
    {
        None, WrongTurn, NoSource, WrongOwner, Sleeping,
        // 5、6 为已移除的攻移互锁，保留后续错误码的原编号。
        NoMoves = 7, NoAttacks, NoPath, OutOfBounds, Occupied, OutOfRange, NotAligned, Blocked,
        InvalidTarget, NeedAlly, NeedEnemy, MissingTarget, UnknownAbility, UnknownCard,
        Gold, Spirituality, Capacity, WrongRow, Busy, TriggerLimit, GameOver, OffBoard, AlreadyActed, NotInHand,
        NoCaster, EmptyDeck, ScryUsed, ScryCooldown, NoHandChoices, Sealed, NotDigested, MissingMaterials, MaterialsStarted, NoMaterialSpace, Advancing, PredictionPending,
        Taunted, NotEnoughCharges, Stealthed, NotEnoughRevelation, FullHand, CrisisUnavailable
    }

    public enum BattleEventType
    {
        Turn, Played, Entered, Moved, Melee, Counter, Activated, Triggered, Damage, Heal, Armor,
        Added, Cleansed, Expired, Modified, Died, Skipped, MatchEnded, Withdrawn, Returned,
        Resources, Drawn, HandFull, DeckEmpty, Fatigue, Shield, ShieldBroken, Advanced, MaterialsSought, CrystalCollected, RoseCollected,
        GoatRefreshed, RoseRefreshed, AdvancementStarted,
        DreamStarted, DreamCorrect, DreamFailed, Countered, Evaded, Stealth, Revealed, Fire, TemporaryGold,
        RevelationGained, GoldCorrect, GoldFailed, DivinationProtected,
        ScryStarted, ScryCorrect, ScryFailed, GoldStarted,
        KeywordGranted, KeywordRemoved, HarmStarted, HarmCorrect, HarmFailed, Vanished, Conjured, Recovered,
        ClownAct
    }

    // 只携带选择和路径。数值来自本局注册的定义。
    [Serializable]
    public class BattleAction
    {
        public ActionKind Kind;
        public int PlayerId;
        // 打出事件牌时仅记录施法单位，效果来源仍是事件牌本身。
        public int SourceId;
        public string EntryId;
        public int[] Targets;
        // 与手选目标一一对应。场外英雄有多个入口，必须记录实际选择的列。
        public int[] TargetCells;
        public int[] Path;
        public string CardId;
        public int HandId;
        public int Cell = -1;
        public CardType Prediction = (CardType)(-1);
        public bool UseRevelation;
        // 0 偶数、1 奇数，-1 表示尚未选择。只允许金镑占卜携带此项。
        public int Parity = -1;

        public static BattleAction GoldTarget(int playerId, int targetId) =>
            new() { Kind = ActionKind.GoldTarget, PlayerId = playerId, Targets = new[] { targetId } };

        public static BattleAction Dream(int playerId, int sourceId, string entryId, CardType prediction) =>
            new() { Kind = ActionKind.Activate, PlayerId = playerId, SourceId = sourceId, EntryId = entryId, Prediction = prediction };

        public static BattleAction Move(int playerId, int sourceId, params int[] path) =>
            new() { Kind = ActionKind.Move, PlayerId = playerId, SourceId = sourceId, Path = path };

        public static BattleAction SeekMaterials(int playerId, int sourceId) =>
            new() { Kind = ActionKind.SeekMaterials, PlayerId = playerId, SourceId = sourceId };

        public static BattleAction Advance(int playerId, int sourceId, string entryId) =>
            new() { Kind = ActionKind.Advance, PlayerId = playerId, SourceId = sourceId, EntryId = entryId };

        public static BattleAction Withdraw(int playerId, int sourceId) =>
            new() { Kind = ActionKind.Withdraw, PlayerId = playerId, SourceId = sourceId };

        // 首次进场选己方后排空格，之后只能回到本次退场的原格。
        public static BattleAction Return(int playerId, int sourceId, int cell = -1) =>
            new() { Kind = ActionKind.Return, PlayerId = playerId, SourceId = sourceId, Cell = cell };

        public static BattleAction Melee(int playerId, int sourceId, int targetId) =>
            new() { Kind = ActionKind.Melee, PlayerId = playerId, SourceId = sourceId, Targets = new[] { targetId } };

        // 路径只到相邻空格。与已相邻的普攻共用同一份目标及互伤规则。
        public static BattleAction Approach(int playerId, int sourceId, int targetId, params int[] path) =>
            new() { Kind = ActionKind.Melee, PlayerId = playerId, SourceId = sourceId, Targets = new[] { targetId }, Path = path };

        public static BattleAction Activate(int playerId, int sourceId, string entryId, params int[] targets) =>
            new() { Kind = ActionKind.Activate, PlayerId = playerId, SourceId = sourceId, EntryId = entryId, Targets = targets };

        public static BattleAction Play(int playerId, string cardId, int cell = -1, int handId = 0) =>
            new() { Kind = ActionKind.Play, PlayerId = playerId, CardId = cardId, Cell = cell, HandId = handId };
    }

    [Serializable]
    public struct BattleEvent
    {
        public BattleEventType Kind;
        internal const int DivinationSeconds = 3;
        // 发动、启示后的重猜和后续奖励都不单独中断行动。
        internal bool IsDivinationResult => Kind is BattleEventType.ScryCorrect or BattleEventType.ScryFailed
            or BattleEventType.DreamCorrect or BattleEventType.DreamFailed
            or BattleEventType.GoldCorrect or BattleEventType.GoldFailed
            or BattleEventType.HarmCorrect or BattleEventType.HarmFailed;
        public int PlayerId;
        // 记录这次发动实际花费的启示，不能用结算时的资源余额推断。
        public bool UsedRevelation;
        // 实际伤害会被生命下限截断，需记录受击前计算的精准结果。
        public bool PreciseKill;
        public int Gold;
        public int Spirituality;
        public int Fatigue;
        public int SourceId;
        public int TargetId;
        public string EntryId;
        public int Amount;
        public int Armor;
        public UnitStatModifiers Modifiers;
        // 只记录满手弃掉的副本。随后可能还有其他弃牌，不能从弃牌堆末尾反推。
        internal IReadOnlyList<HandCard> Overflow;
        public int Cell;
    }

    public class ActionResult
    {
        public bool Success => Reason == FailureReason.None;
        public FailureReason Reason { get; }
        public int BlockerCell { get; }
        public int ExecutionId { get; }
        public IReadOnlyList<BattleEvent> Events { get; }

        internal ActionResult(FailureReason reason, int blockerCell = -1, int executionId = 0,
            IReadOnlyList<BattleEvent> events = null)
        {
            Reason = reason;
            BlockerCell = blockerCell;
            ExecutionId = executionId;
            Events = events ?? Array.Empty<BattleEvent>();
        }
    }
}
