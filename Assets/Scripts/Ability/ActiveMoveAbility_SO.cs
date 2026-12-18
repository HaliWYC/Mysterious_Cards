using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New ActiveMove", menuName = "Mysterious_Cards/Ability/ActiveMove")]
    public sealed class ActiveMoveAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.ActiveMove;
    }
}
