using System.Collections.Generic;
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
        private int baseMovementRange = 2;
        [SerializeField, Min(0)]
        private int baseMovesPerTurn = 1;
        [SerializeField, Min(0)]
        private int baseAttacksPerTurn = 1;
        [SerializeField, Min(1)]
        private int abilityRange = 3;
        [SerializeField] private ActionType actionType;

   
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
        public ActionType ActionType => actionType;
    
        // 检查这张卡是否属于指定类别。
        public bool HasCreatureType(CreatureType type)
        {
            if (type == CreatureType.Unspecified)
                return false;

            return creatureTypes != null && creatureTypes.Contains(type);
        }
    }
}
