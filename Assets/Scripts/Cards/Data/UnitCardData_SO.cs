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
        [SerializeField, Min(0), InspectorName("基础步幅"), Tooltip("每次移动最多走几格。")]
        private int baseMovementRange = 1;
        [SerializeField, Min(0)]
        private int baseMovesPerTurn = 1;
        [SerializeField, Min(0)]
        private int baseAttacksPerTurn = 1;
        [SerializeField, Min(1)]
        private int abilityRange = 3;
        [SerializeField] private ActionType actionType;

        [SerializeField, InspectorName("自带关键词"), Tooltip("拖入 GameData/Keywords 下的关键词资产。单位进场即拥有，战斗中的变化仅作用于该单位。")]
        private List<UnitKeywordData_SO> keywords = new();
        [Header("部署与共鸣")]
        [SerializeField, InspectorName("渗透"), Tooltip("可部署在双方的同类排，单位归出牌方。近战选前排，远程选后排。")]
        private bool canInfiltrate;
        [SerializeField, InspectorName("共鸣获取规则"), Tooltip("每条规则独立结算。消耗点数和效果在主动能力中设置。")]
        private List<ChargeRule_SO> chargeRules = new();
        [SerializeField, Min(0), InspectorName("共鸣上限"), Tooltip("0 表示无上限。")]
        private int chargeLimit;

        [Header("生物类型")]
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
        public IReadOnlyList<UnitKeywordData_SO> Keywords => keywords;
        public bool CanInfiltrate => canInfiltrate;
        public IReadOnlyList<ChargeRule_SO> ChargeRules => chargeRules;
        public int ChargeLimit => chargeLimit;
    
        // 检查这张卡是否属于指定类别。
        public bool HasCreatureType(CreatureType type)
        {
            if (type == CreatureType.Unspecified)
                return false;

            return creatureTypes != null && creatureTypes.Contains(type);
        }
    }
}
