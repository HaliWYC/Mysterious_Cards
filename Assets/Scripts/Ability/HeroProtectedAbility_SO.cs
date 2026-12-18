using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New HeroProtected", menuName = "Mysterious_Cards/Ability/HeroProtected")]
    public sealed class HeroProtectedAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.HeroProtected;
    }
}
