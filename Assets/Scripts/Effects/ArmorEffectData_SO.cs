using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Armor", menuName = "Mysterious_Cards/Effects/Armor")]
    public class ArmorEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0)] private int amount;
        [SerializeField] private bool remove;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(remove ? EffectType.RemoveArmor : EffectType.Armor, amount, targetIndex);
        }
    }
}
