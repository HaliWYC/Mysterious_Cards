using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Echoes")]
    public class EchoesAbility_SO : Ability_SO
    {
        public override AbilityTrigger Trigger => AbilityTrigger.Echoes;
    }
}
