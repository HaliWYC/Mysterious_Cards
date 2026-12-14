using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Heal", menuName = "Mysterious_Cards/Effects/Heal")]
    public class HealEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0)] private int amount;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.Heal, amount, targetIndex);
        }
    }
}
