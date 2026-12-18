using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Passive")]
    public class PassiveAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Passive;
    }
}
