using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Stealth", menuName = "Mysterious_Cards/Effects/Stealth")]
    public sealed class StealthEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0), InspectorName("隐匿回合数"), Tooltip("按目标方回合计时。0 表示不会随回合到期。")]
        private int duration = 1;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.Stealth, 0, targetIndex, duration: duration);
    }
}
