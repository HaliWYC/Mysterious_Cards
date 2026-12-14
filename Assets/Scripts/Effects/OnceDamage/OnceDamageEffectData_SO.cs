using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Damage", menuName = "Mysterious_Cards/Effects/OnceDamage")]
    public class OnceDamageEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0)] private int amount;

        public override EffectDefinition Build(int targetIndex)
        {
            return new OnceDamageEffectDefinition(amount, targetIndex);
        }
    }
}
