using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Fulfillment", menuName = "Mysterious_Cards/Ability/Fulfillment")]
    public sealed class FulfillmentAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Fulfillment;
    }
}
