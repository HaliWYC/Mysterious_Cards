using System;
using System.Collections.Generic;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Cards
{
    public class UnitStatus
    {
        public int SourceId { get; }
        public EffectDefinition Effect { get; }
        public int RemainingTurns { get; private set; }

        internal UnitStatus(int sourceId, EffectDefinition effect)
        {
            SourceId = sourceId;
            Effect = effect;
            RemainingTurns = effect.Duration;
        }

        // 测试中每次施加都是独立的一层，0 表示持续至被清除。
        internal bool Expire() => RemainingTurns > 0 && --RemainingTurns == 0;
    }

    public class UnitState : CardState
    {
        private readonly List<UnitStatus> statuses = new();
        private readonly List<UnitStatModifiers> permanent = new();

        public UnitDefinition Definition => (UnitDefinition)Card;
        public UnitStatModifiers Modifiers { get; private set; }
        public UnitTurnState Turn { get; } = new();
        public IReadOnlyList<UnitStatus> Statuses { get; }

        public int CurrentHealth { get; private set; }
        public int CurrentArmor { get; private set; }
        public SequenceRank? HeroSequence { get; }
        public bool IsHero => HeroSequence.HasValue;
        // 场外且没有退场记录，表示尚未首次进场。
        public bool IsOffBoard { get; internal set; }
        public int ReturnCell { get; internal set; } = -1;
        public bool IsSleeping => Turn.TurnNumber == 0;
        public bool IsDead { get; internal set; }
        internal bool IsDying => CurrentHealth <= 0 || MaxHealth <= 0;

        public int MaxHealth => Effective(Definition.BaseMaxHealth, Modifiers.MaxHealth);
        public int Attack => Effective(Definition.BaseAttack, Modifiers.Attack);
        public int MovementRange => Effective(Definition.BaseMovementRange, Modifiers.MovementRange);
        public int AbilityRange => Effective(Definition.BaseAbilityRange, Modifiers.AbilityRange);
        public int MaxMovesPerTurn => Effective(Definition.BaseMovesPerTurn, Modifiers.MovesPerTurn);
        public int MaxAttacksPerTurn => Effective(Definition.BaseAttacksPerTurn, Modifiers.AttacksPerTurn);
        public int MovesLeft => Turn.ActionsSpent ? 0 : Math.Max(0, MaxMovesPerTurn - Turn.MovesUsed);
        public int AttacksLeft => Turn.ActionsSpent ? 0 : Math.Max(0, MaxAttacksPerTurn - Turn.AttacksUsed);

        public bool HasMovementLeft => !IsOffBoard && MovesLeft > 0 && MovementRange > 0;
        public bool HasActionsLeft => !IsOffBoard && (AttacksLeft > 0 || HasMovementLeft);

        internal UnitState(int id, int ownerId, UnitDefinition definition, bool isHero = false, HandCard origin = null)
            : base(id, ownerId, definition, origin)
        {
            if (isHero)
                HeroSequence = SequenceRank.Sequence9;
            CurrentHealth = definition.BaseMaxHealth;
            CurrentArmor = definition.BaseArmor;
            Statuses = statuses.AsReadOnly();
        }

        private static int Effective(int value, int change) =>
            (int)Math.Max(0, Math.Min(int.MaxValue, (long)value + change));

        internal void Damage(int amount)
        {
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
                AttacksPerTurn = Total(m => m.AttacksPerTurn)
            };
            CurrentHealth = Math.Min(CurrentHealth, MaxHealth);
        }
    }
}
