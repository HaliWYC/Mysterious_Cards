using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Ability
{
    [CreateAssetMenu(fileName = "New Ability", menuName = "Mysterious_Cards/Ability/Unseal")]
    public class UnsealAbility_SO : Ability_SO
    {
        protected override void OnAfterCardUsedEvent(CardData_SO obj)
        {
            foreach (var effect in Effects)
            {
                //effect.Create();
                //effect.Execute();
            }
        }

        protected override void OnAfterCardDestroyedEvent(CardData_SO obj)
        {
            
        }
    }
}
