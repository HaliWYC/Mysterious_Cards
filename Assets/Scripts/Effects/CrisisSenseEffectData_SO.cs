using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New CrisisSense", menuName = "Mysterious_Cards/Effects/CrisisSense")]
    public sealed class CrisisSenseEffectData_SO : EffectData_SO
    {
        [SerializeField, Range(1, 100), InspectorName("触发概率（%）")] private int chance = 25;
        [SerializeField, Min(1), InspectorName("规避后冷却")] private int cooldown = 2;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.CrisisSense, chance, targetIndex, successCooldown: cooldown);
    }
}
