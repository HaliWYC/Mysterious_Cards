using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Advance")]
    public class AdvanceAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Advance;
    }
}
