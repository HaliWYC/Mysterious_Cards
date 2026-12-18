using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Dream", menuName = "Mysterious_Cards/Effects/Dream")]
    public sealed class DreamEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), InspectorName("猜对增加消化")] private int digestion = 2;
        [SerializeField, Min(1), InspectorName("苏醒后冷却")] private int cooldown = 2;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.Dream, digestion, targetIndex, successCooldown: cooldown);
    }
}
