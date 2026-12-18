using System.Linq;
using System;
using System.Collections.Generic;
using Mysterious_Cards.Effects;
using Mysterious_Cards.Ability;

namespace Mysterious_Cards.Cards
{
    public class UnitStatus
    {
        public int SourceId { get; }
        public EffectDefinition Effect { get; }
        public int RemainingTurns { get; private set; }

        internal UnitStatus(int sourceId, EffectDefinition effect, int? remainingTurns = null)
        {
            SourceId = sourceId;
            Effect = effect;
            RemainingTurns = remainingTurns ?? effect.Duration;
        }

        // 测试中每次施加都是独立的一层，0 表示持续至被清除。
        internal bool Expire() => RemainingTurns > 0 && --RemainingTurns == 0;
    }

    public partial class UnitState : CardState
    {
        private readonly List<UnitStatus> statuses = new();
        private readonly List<UnitStatModifiers> permanent = new();
        // 占卜和被动都按所属方回合计时。梦境休眠与尚未验证的预测相互独立。
        private Dictionary<string, long> readyTurns;
        private AbilityDefinition sleepingDream;
        private int dreamReward;
        public bool IsDreaming => sleepingDream != null;
        public CardType? PendingPrediction { get; private set; }
        // 对方镜像只同步预测是否仍待验证。英雄醒来后这项提示仍需保留。
        private bool hiddenPrediction;
        public bool HasPendingPrediction => PendingPrediction.HasValue || hiddenPrediction;
        private int ownerTurn;
        private int sequenceStartTurn;

        public UnitDefinition Definition => (UnitDefinition)Card;
        public UnitStatModifiers Modifiers { get; private set; }
        public UnitTurnState Turn { get; } = new();
        public IReadOnlyList<UnitStatus> Statuses { get; }

        public int CurrentHealth { get; private set; }
        public int CurrentArmor { get; private set; }
        public int Charges { get; private set; }
        // 只影响下一次实际的危机感知判定。未触发时在下个己方回合开始前失效。
        internal int CrisisChance { get; set; }
        public bool CrisisPrimed => CrisisChance > 0;
        public bool HasShield { get; private set; }
        // 只在生成时复制天生关键词。换牌面、晋升和进退场都保留本实例的增减。
        public UnitKeyword Keywords { get; private set; }
        public bool HasKeyword(UnitKeyword keyword) => keyword != UnitKeyword.None && (Keywords & keyword) == keyword;
        // 实例上 0 表示可见，-1 表示不自然到期。隐匿只限制敌方手选，格子和射线保持不变。
        public int StealthTurns { get; private set; }
        public bool IsStealthed => StealthTurns != 0;
        public bool IsHiddenFrom(int playerId) => IsStealthed && OwnerId != playerId;
        public SequenceRank? HeroSequence => IsHero ? Definition.Rank : null;
        public bool IsHero { get; }
        public bool IsIngredient { get; }
        // 中立生物是无主的战场材料。牌组里的中立阵营单位仍归出牌者所有。
        internal const int NeutralOwnerId = -1;
        public bool IsNeutralCreature => IsIngredient && OwnerId == NeutralOwnerId;
        internal bool IsPrivateIngredient => IsIngredient && !IsNeutralCreature;
        public int DropOwnerId { get; internal set; } = -1;
        public int AdvancingTurns { get; internal set; }
        // 私有猎物只允许所属方攻击并遮挡该方射线，中立生物对双方都适用。
        internal bool IsHostileTo(int playerId) => IsIngredient ? IsNeutralCreature || OwnerId == playerId : OwnerId != playerId;
        public bool IsAttackTargetFor(int playerId) => IsHostileTo(playerId) && !IsStealthed;
        internal bool BlocksRayFor(int playerId) => IsHostileTo(playerId);
        public int Digestion { get; private set; }
        public ClownAct CompletedActs { get; internal set; }
        internal bool IsClown => HeroSequence == SequenceRank.Sequence8 &&
            Definition.CardAffiliation.Pathway == PathwayType.Fool;
        public int DigestionLimit => IsHero && Definition.CardAffiliation.Type == CardAffiliationType.Pathway
            ? Definition.DigestionLimit : 0;
        public bool DigestionComplete => DigestionLimit > 0 && Digestion >= DigestionLimit;
        public int ConsecutiveFailures { get; private set; }
        // 场外且没有退场记录，表示尚未首次进场。
        public bool IsOffBoard { get; internal set; }
        public int ReturnCell { get; internal set; } = -1;
        public bool IsSleeping => !IsIngredient && (Turn.TurnNumber == 0 || AdvancingTurns > 0 || IsDreaming);
        public bool IsDead { get; internal set; }
        internal bool IsDying => CurrentHealth <= 0 || MaxHealth <= 0;
        // 隐匿暂停守望，显形后立即恢复。休眠和用完行动次数均不影响保护。
        public bool TauntActive => HasKeyword(UnitKeyword.Vigil) && !IsStealthed && !IsDead && !IsDying && !IsOffBoard && !IsIngredient;

        public int MaxHealth => Effective(Definition.BaseMaxHealth, Modifiers.MaxHealth);
        public int Attack => Effective(Definition.BaseAttack, Modifiers.Attack);
        // 未走时加长下一条路线。常规次数已用完时，额外那条路线只能走临时点数。
        public int TemporaryMovement { get; private set; }
        private bool TemporaryMoveOnly => TemporaryMovement > 0 && Turn.MovesUsed > 0 && Turn.MovesUsed >= MaxMovesPerTurn;
        private int RegularSteps => Effective(Effective(Definition.BaseMovementRange, Modifiers.MovementRange),
            Modifiers.SharedMovement ? -Turn.StepsMoved : 0);
        public int MovementRange => TemporaryMoveOnly ? TemporaryMovement : Effective(RegularSteps, TemporaryMovement);
        public int AbilityRange => Effective(Definition.BaseAbilityRange, Modifiers.AbilityRange);
        public int RangeFor(AbilityDefinition entry) => entry.Range > 0 ? entry.Range : AbilityRange;
        public int DisplayRange
        {
            get
            {
                int maximum = AbilityRange;
                foreach (var entry in Card.Abilities)
                    maximum = Math.Max(maximum, entry.Range);
                return maximum;
            }
        }
        public int MaxMovesPerTurn => Effective(Definition.BaseMovesPerTurn, Modifiers.MovesPerTurn);
        public int MaxAttacksPerTurn => Effective(Definition.BaseAttacksPerTurn, Modifiers.AttacksPerTurn);
        public int MovesLeft => AdvancingTurns > 0 || IsDreaming || Turn.ActionsSpent ? 0 :
            TemporaryMoveOnly ? 1 : Modifiers.SharedMovement && MovementRange == 0 ? 0 :
            Math.Max(0, MaxMovesPerTurn - Turn.MovesUsed);
        public int AttacksLeft => AdvancingTurns > 0 || IsDreaming || Turn.ActionsSpent ? 0 : Math.Max(0, MaxAttacksPerTurn - Turn.AttacksUsed);

        public bool HasMovementLeft => !IsOffBoard && MovesLeft > 0 && MovementRange > 0;
        public bool HasScryLeft
        {
            get
            {
                if (IsSleeping || Turn.ActionsSpent || Turn.ScryUsed)
                    return false;
                foreach (var entry in Card.Abilities)
                    if (entry.IsScry && ScryCooldown(entry.EntryId) == 0 &&
                        (!entry.IsDream || !Turn.HasActed && !PendingPrediction.HasValue))
                        return true;
                return false;
            }
        }
        public bool HasChargeActionLeft
        {
            get
            {
                if (Charges == 0 || IsOffBoard || IsSleeping || IsDead || Turn.ActionsSpent)
                    return false;
                foreach (var entry in Card.Abilities)
                    if (entry.ChargeCost > 0 && HasUsesLeft(entry))
                        return true;
                return false;
            }
        }
        public bool CanConjure => !Turn.KnivesUsed && !Turn.ActionsSpent && !IsOffBoard &&
            !IsSleeping && !IsDead && Card.Abilities.Any(entry => entry.ConjuresKnives);
        public bool HasActionsLeft => HasScryLeft || CanConjure || !IsOffBoard && (AttacksLeft > 0 || HasMovementLeft || HasChargeActionLeft);

        internal bool HasUsesLeft(AbilityDefinition entry) => entry.IsScry ? HasScryLeft :
            entry.ConjuresKnives ? CanConjure :
            entry.ChargeCost > 0 ? !Turn.ActionsSpent && Charges >= entry.ChargeCost : AttacksLeft > 0;

        internal int GrantTemporaryMovement(int amount)
        {
            if (amount <= 0 || IsIngredient || IsDead || IsDying)
                return 0;
            int before = TemporaryMovement;
            TemporaryMovement = Effective(before, amount);
            return TemporaryMovement - before;
        }

        internal void ClearTemporaryMovement() => TemporaryMovement = 0;

        internal void SpendMovement(int steps)
        {
            // 身手敏捷先花常规步幅，剩余的临时步幅可留给第二段。用完次数不凭空多送一段。
            int extra = Math.Max(0, steps - RegularSteps);
            Turn.Move(steps);
            TemporaryMovement = Modifiers.SharedMovement && Turn.MovesUsed < MaxMovesPerTurn
                ? TemporaryMovement - extra : 0;
        }

        internal void RestoreCharges(int charges)
        {
            if (charges < 0 || Definition.ChargeLimit > 0 && charges > Definition.ChargeLimit)
                throw new ArgumentOutOfRangeException(nameof(charges));
            Charges = charges;
        }

        internal void GainCharges(long amount)
        {
            int limit = Definition.ChargeLimit > 0 ? Definition.ChargeLimit : int.MaxValue;
            Charges = (int)Math.Min(limit, Charges + amount);
        }

        internal void SpendCharges(int amount)
        {
            Charges -= amount;
            Turn.UseCharge();
        }

        internal UnitState(int id, int ownerId, UnitDefinition definition, bool isHero = false, HandCard origin = null,
            bool isIngredient = false)
            : base(id, ownerId, definition, origin)
        {
            IsHero = isHero;
            IsIngredient = isIngredient;
            Keywords = isIngredient ? UnitKeyword.None : definition.Keywords;
            CurrentHealth = definition.BaseMaxHealth;
            CurrentArmor = definition.BaseArmor;
            Statuses = statuses.AsReadOnly();
        }

        private static int Effective(int value, int change) =>
            (int)Math.Max(0, Math.Min(int.MaxValue, (long)value + change));

        public int ScryCooldown(string entryId) =>
            readyTurns != null && readyTurns.TryGetValue(entryId, out long readyTurn)
                ? (int)Math.Max(0, readyTurn - ownerTurn) : 0;

        internal void StartCooldown(string entryId, int turns)
        {
            readyTurns ??= new Dictionary<string, long>();
            readyTurns[entryId] = (long)ownerTurn + turns;
        }

        internal void AdvanceCooldownClock(int turnsTaken) => ownerTurn = turnsTaken;

        internal bool GrantKeyword(UnitKeyword keyword)
        {
            if (IsIngredient || IsDead || IsDying || (Keywords & keyword) == keyword)
                return false;
            Keywords |= keyword;
            return true;
        }

        internal bool RemoveKeyword(UnitKeyword keyword)
        {
            if (IsIngredient || IsDead || IsDying || (Keywords & keyword) == UnitKeyword.None)
                return false;
            Keywords &= ~keyword;
            return true;
        }

        internal void RestoreStealth(int turns)
        {
            if (turns < -1)
                throw new ArgumentOutOfRangeException(nameof(turns));
            StealthTurns = turns;
        }

        internal void GrantStealth(int duration)
        {
            // 效果资产中时长 0 表示永久。重复施加只保留较长一次，避免短法术缩短原效果。
            if (StealthTurns >= 0)
                StealthTurns = duration == 0 ? -1 : Math.Max(StealthTurns, duration);
        }

        internal bool TickStealth() => StealthTurns > 0 && --StealthTurns == 0;

        internal void Reveal() => StealthTurns = 0;

        internal void ChooseStartingAbility(AbilityDefinition choice) => Card = Definition.WithStartingAbility(choice);

        internal void Predict(AbilityDefinition ability, CardType type)
        {
            sleepingDream = ability;
            PendingPrediction = type;
            dreamReward = ability.Effects[0].Amount;
        }

        internal void ResolveDream(bool correct)
        {
            PendingPrediction = null;
            if (correct)
                GainSeerDigestion(dreamReward);
            dreamReward = 0;
        }

        internal void GainSeerDigestion(int amount)
        {
            if (ScryAffectsDigestion)
                Digestion = Math.Min(DigestionLimit, Effective(Digestion, amount));
        }

        internal int CompleteAct(ClownAct act)
        {
            if (!IsClown || (CompletedActs & act) != 0 || DigestionComplete)
                return 0;
            CompletedActs |= act;
            int gain = Math.Min(DigestionLimit - Digestion, act == ClownAct.Dance ? 2 : 1);
            Digestion += gain;
            return gain;
        }

        internal void ClearFailures() => ConsecutiveFailures = 0;

        internal void BeginTurn(int turnNumber, int ownerTurns)
        {
            if (!Turn.Begin(turnNumber))
                return;

            AdvanceCooldownClock(ownerTurns);
            if (IsDreaming)
            {
                StartCooldown(sleepingDream.EntryId, sleepingDream.Effects[0].SuccessCooldown);
                sleepingDream = null;
            }
            if (Digestion < DigestionLimit && (ownerTurns - sequenceStartTurn) % Definition.DigestionInterval == 0)
                Digestion++;
        }

        internal void Advance(AbilityDefinition choice)
        {
            Card = new UnitDefinition(Definition, choice);
            sequenceStartTurn = ownerTurn;
            Digestion = 0;
        }

        public bool ScryAffectsDigestion => HeroSequence == SequenceRank.Sequence9 && DigestionLimit > 0 && !DigestionComplete;

        internal void ResolveScry(string entryId, bool correct, int cooldown)
        {
            StartCooldown(entryId, cooldown);
            ConsecutiveFailures = correct ? 0 : Effective(ConsecutiveFailures, 1);
            // 满消化不会因连错倒退，猜测结果仍照常影响冷却和连错计数。
            if (!ScryAffectsDigestion)
                return;
            if (correct)
                Digestion++;
            else if (ConsecutiveFailures >= 2 && Digestion > 0)
                Digestion--;
        }

        internal bool GrantShield()
        {
            if (HasShield)
                return false;
            HasShield = true;
            return true;
        }

        internal void Damage(int amount)
        {
            // 护罩先于护甲抵挡一次正伤害。直接扣血、减益和零伤害不消耗护罩。
            if (HasShield && amount > 0)
            {
                HasShield = false;
                return;
            }

            int absorbed = Math.Min(CurrentArmor, amount);
            CurrentArmor -= absorbed;
            LoseHealth(amount - absorbed);
        }

        internal void LoseHealth(int amount)
        {
            CurrentHealth = Math.Max(0, CurrentHealth - amount);
        }

        internal void Heal(int amount)
        {
            if (!IsDead && !IsDying)
                CurrentHealth = Math.Min(MaxHealth, Effective(CurrentHealth, amount));
        }

        internal void ChangeArmor(int change)
        {
            CurrentArmor = Effective(CurrentArmor, change);
        }

        internal void AddModifier(int sourceId, EffectDefinition effect)
        {
            if (effect.Type == EffectType.AddStatus)
                statuses.Add(new UnitStatus(sourceId, effect));
            else
                permanent.Add(effect.Modifiers);

            RefreshModifiers();
        }

        internal int RemoveStatuses(bool onlyExpired)
        {
            int removed = statuses.RemoveAll(status => !onlyExpired || status.Expire());
            if (removed > 0)
                RefreshModifiers();

            return removed;
        }

        // 从仍存在的来源重新求和，避免溢出或净化时逆运算误删其他来源。
        private void RefreshModifiers()
        {
            int Total(Func<UnitStatModifiers, int> value)
            {
                long sum = 0;
                foreach (var modifier in permanent)
                    sum += value(modifier);
                foreach (var status in statuses)
                    sum += value(status.Effect.Modifiers);

                return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, sum));
            }

            Modifiers = new UnitStatModifiers
            {
                MaxHealth = Total(m => m.MaxHealth),
                Attack = Total(m => m.Attack),
                MovementRange = Total(m => m.MovementRange),
                AbilityRange = Total(m => m.AbilityRange),
                MovesPerTurn = Total(m => m.MovesPerTurn),
                SharedMovement = permanent.Exists(m => m.SharedMovement) || statuses.Exists(s => s.Effect.Modifiers.SharedMovement),
                AttacksPerTurn = Total(m => m.AttacksPerTurn)
            };
            CurrentHealth = Math.Min(CurrentHealth, MaxHealth);
        }
    }
}
