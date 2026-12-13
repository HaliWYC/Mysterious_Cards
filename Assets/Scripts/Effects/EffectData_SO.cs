using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Effects
{
    public abstract class EffectData_SO : ScriptableObject
    {
        public abstract void Create(PlayerCombatData p_from, PlayerCombatData p_target, CardData_SO c_from, CardData_SO c_target);
        public abstract void Execute();
        public abstract void Stop();
    }
    public abstract class EffectDefinition 
    {
    
    }
}
