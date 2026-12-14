using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Unseal")]
    public class UnsealAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Unseal;
    }
}
