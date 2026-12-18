using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Discover", menuName = "Mysterious_Cards/Effects/Discover")]
    public sealed class DiscoverEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), InspectorName("候选牌数"), Tooltip("从己方牌库随机展示至多这些牌，选一张置顶。绑定 Owner 玩家槽。")]
        private int choices = 3;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.Discover, choices, targetIndex);
    }
}
