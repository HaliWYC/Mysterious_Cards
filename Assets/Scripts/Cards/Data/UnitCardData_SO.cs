using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;
using UnityEngine;

namespace Mysterious_Cards.Cards
{
    [CreateAssetMenu(fileName = "New UnitCardData", menuName = "Mysterious_Cards/Cards/UnitCardData")]
    public class UnitCardData_SO : CardData_SO
    {
        [Header("基础战斗属性")]
        [SerializeField,Min(1)] private int baseMaxHealth;
        [SerializeField,Min(0)] private int baseAttack;
        [SerializeField,Min(0)] private int baseArmor;
    
        [Header("移动范围与行动次数")]
        [SerializeField, Min(0)]
        private int baseMovementRange = 1;
        [SerializeField, Min(0)]
        private int baseMovesPerTurn = 1;
        [SerializeField, Min(0)]
        private int baseAttacksPerTurn = 1;
        [SerializeField, Min(1)]
        private int abilityRange;

   
        [SerializeField] private List<CreatureType> creatureTypes = new();
    
        public override CardType CardType => CardType.Unit;
        // 只读接口，供界面等代码读取。
        public IReadOnlyList<CreatureType> CreatureTypes => creatureTypes;
    
        public int BaseMaxHealth => baseMaxHealth;
        public int BaseAttack => baseAttack;
        public int BaseArmor => baseArmor;

        public int BaseMovementRange => baseMovementRange;
        public int BaseMovesPerTurn => baseMovesPerTurn;
        public int BaseAttacksPerTurn => baseAttacksPerTurn;
        public int AbilityRange => abilityRange;
    
        // 检查这张卡是否属于指定类别。
        public bool HasCreatureType(CreatureType type)
        {
            if (type == CreatureType.Unspecified)
                return false;

            return creatureTypes != null && creatureTypes.Contains(type);
        }
    }

    [Serializable]
    public struct UnitStatModifiers
    {
        public int MaxHealth;
        public int Attack;

        public int MovementRange;
        public int MovesPerTurn;
        public int AttacksPerTurn;
    }

    public sealed class UnitTurnState
    {
        public int MovesUsed { get; private set; }
        public int AttacksUsed { get; private set; }
        // 完整实现还记录当前所属玩家的回合编号、
        // 是否正在自己的回合，以及开始/结束回合的方法。
    }
    
    public class UnitDefinition : CardDefinition
    {
        public int BaseMaxHealth { get; }
        public int BaseAttack { get; }
        public int BaseArmor { get; }

        public int BaseMovementRange { get; }
        public int BaseMovesPerTurn { get; }
        public int BaseAttacksPerTurn { get; }

        public int BaseAbilityRange { get; }

        public UnitDefinition(string cardId, int baseMaxHealth, int baseAttack, int baseArmor, int baseMovementRange,
            int baseMovesPerTurn, int baseAttacksPerTurn,  int baseAbilityRange,
            IEnumerable<AbilityDefinition> abilities)
            : base(cardId, abilities)
        {
            if (baseMaxHealth <= 0)
                throw new ArgumentOutOfRangeException(nameof(baseMaxHealth));

            if (baseAttack < 0 ||
                baseArmor < 0 ||
                baseMovementRange < 0 ||
                baseMovesPerTurn < 0 ||
                baseAttacksPerTurn < 0 ||
                baseAbilityRange < 0)
            {
                throw new ArgumentException(
                    "基础攻击、护甲、范围和行动次数不能为负数。");
            }

            BaseMaxHealth = baseMaxHealth;
            BaseAttack = baseAttack;
            BaseArmor = baseArmor;

            BaseMovementRange = baseMovementRange;
            BaseMovesPerTurn = baseMovesPerTurn;
            BaseAttacksPerTurn = baseAttacksPerTurn;

            BaseAbilityRange = baseAbilityRange;
        }
    }
}
