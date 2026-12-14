using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Activate")]
    public class ActivateAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Activate;
    }
}
