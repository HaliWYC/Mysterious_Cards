using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Shield", menuName = "Mysterious_Cards/Effects/Shield")]
    public class ShieldEffectData_SO : EffectData_SO
    {
        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.Shield, 1, targetIndex);
        }
    }
}
