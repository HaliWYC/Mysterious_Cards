using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Modify", menuName = "Mysterious_Cards/Effects/Modify")]
    public class ModifyEffectData_SO : EffectData_SO
    {
        [SerializeField, Tooltip("永久修正，不随可净化状态移除。")] private UnitStatModifiers modifiers;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.Modify, 0, targetIndex, modifiers);
        }
    }
}
