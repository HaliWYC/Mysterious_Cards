using System;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace  Mysterious_Cards.Effects
{
    public class OnceDamageEffectData_SO : EffectData_SO
    {
        public override void Create(PlayerCombatData pFrom, PlayerCombatData pTarget, CardData_SO cFrom, CardData_SO cTarget)
        {
            
        }

        public override void Execute()
        {
            
        }

        public override void Stop()
        {
            
        }
    }

    public class OnceDamageEffectDefinition : EffectDefinition
    {
        public int Amount { get; }

        public OnceDamageEffectDefinition(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));

            Amount = amount;
        }
    }
}
