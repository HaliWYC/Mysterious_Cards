using UnityEngine;

namespace Mysterious_Cards.Cards
{
    [CreateAssetMenu(fileName = "New Charge Rule", menuName = "Mysterious_Cards/Cards/Charge Rule")]
    public sealed class ChargeRule_SO : ScriptableObject
    {
        [SerializeField, InspectorName("触发时机"), Tooltip("己方出牌、己方回合开始或结束、此单位部署。")]
        private ChargeTrigger trigger = ChargeTrigger.CardPlayed;
        [SerializeField, Min(1), InspectorName("每次获得共鸣")]
        private int amount = 1;
        [SerializeField, InspectorName("计数来源"), Tooltip("固定获得、按己方场上单位计数，或按初始套牌计数。")]
        private ChargeCount count = ChargeCount.Fixed;
        [SerializeField, InspectorName("生物类型"), Tooltip("按单位或初始套牌计数时选择，例如 Human 代表人类。")]
        private CreatureType creature = CreatureType.Unspecified;
        [SerializeField, Min(1), InspectorName("每组数量"), Tooltip("每满足一整组就获得一次共鸣。固定获得时填 1。")]
        private int every = 1;

        internal ChargeRule Build() => new(trigger, amount, count, creature, every);
    }
}
