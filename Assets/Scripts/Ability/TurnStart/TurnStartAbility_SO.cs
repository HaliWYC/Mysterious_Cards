using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/TurnStart")]
    public class TurnStartAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.TurnStart;
    }
}
