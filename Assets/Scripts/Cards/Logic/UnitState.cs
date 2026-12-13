using UnityEngine;
using System;
namespace Mysterious_Cards.Cards
{
    [Serializable]
    public class UnitState
    {
        private UnitStatModifiers modifiers;

        public UnitCardData_SO Definition { get; }
        public UnitStatModifiers Modifiers => modifiers;
        public UnitTurnState Turn { get; }

        public int OwnerId { get; }

        public int CurrentHealth { get; private set; }
        public int CurrentArmor { get; private set; }

        public bool IsSleeping { get; private set; } = true;
        public bool IsDead { get; private set; }

        public int MaxHealth =>
            Math.Max(0, Definition.BaseMaxHealth + modifiers.MaxHealth);

        public int Attack =>
            Math.Max(0, Definition.BaseAttack + modifiers.Attack);

        public int MovementRange =>
            Math.Max(0, Definition.BaseMovementRange + modifiers.MovementRange);

        public int MaxMovesPerTurn =>
            Math.Max(0,
                Definition.BaseMovesPerTurn + modifiers.MovesPerTurn);

        public int MaxAttacksPerTurn =>
            Math.Max(0,
                Definition.BaseAttacksPerTurn + modifiers.AttacksPerTurn);
        // 完整文件还包含初始化、资源变化、行动消耗与显示通知。
    }
}

