using UnityEngine;

namespace Mysterious_Cards.Cards
{
    [CreateAssetMenu(fileName = "New EventCardData", menuName = "Mysterious_Cards/Cards/EventCardData")]
    public class EventCardData_SO : CardData_SO
    {
        [Header("魔法施放")]
        [Tooltip("先将牌拖给战区内可行动的己方单位，再从该单位的位置检查射线。不消耗该单位的行动。")]
        [SerializeField] private bool requiresCaster;
        [Tooltip("仅在需要施法者时生效，替代单位自身的能力射程。")]
        [SerializeField, Min(1)] private int spellRange = 3;

        public bool RequiresCaster => requiresCaster;
        public int SpellRange => spellRange;
        public override CardType CardType => CardType.Event;
    }
}
