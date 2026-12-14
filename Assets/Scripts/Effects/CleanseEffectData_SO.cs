using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Cleanse", menuName = "Mysterious_Cards/Effects/Cleanse")]
    public class CleanseEffectData_SO : EffectData_SO
    {
        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.Cleanse, 0, targetIndex);
        }
    }
}
