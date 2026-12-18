using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Fire", menuName = "Mysterious_Cards/Effects/Fire")]
    public sealed class FireEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), InspectorName("每次伤害")] private int damage = 2;
        [SerializeField, Min(1), InspectorName("每方持续回合数"), Tooltip("双方分别计时。每方回合开始时，仅对该方站在火中的单位造成伤害。")]
        private int duration = 2;
        [SerializeField, Min(0), InspectorName("燃烧半径"), Tooltip("0 仅点燃目标格。1 包含目标格和周围八格。")]
        private int radius = 1;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.Fire, damage, targetIndex, duration: duration, radius: radius);
    }
}
