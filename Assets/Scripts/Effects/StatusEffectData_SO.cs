using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Status", menuName = "Mysterious_Cards/Effects/AddStatus")]
    public class StatusEffectData_SO : EffectData_SO
    {
        [SerializeField] private string statusId;
        [SerializeField] private UnitStatModifiers modifiers;
        [SerializeField, Min(0), Tooltip("目标方回合数，0 表示持续到净化。")] private int duration;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.AddStatus, 0, targetIndex, modifiers, duration, statusId);
        }
    }
}
