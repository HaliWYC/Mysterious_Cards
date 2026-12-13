using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;
using UnityEngine;
using UnityEngine.Localization;

namespace Mysterious_Cards.Ability
{
    public abstract class Ability_SO : ScriptableObject
    {
        [SerializeField] private int abilityId;
        [SerializeField] private LocalizedString abilityName;
        [SerializeField] private LocalizedString description;
        [SerializeField] private CardType allowedTargetType;
        [SerializeField] private List<EffectData_SO>  effects;
    
        public int AbilityId => abilityId;
        public LocalizedString AbilityName => abilityName;
        public LocalizedString Description => description;
        public IReadOnlyList<EffectData_SO>  Effects => effects;

        private void OnEnable()
        {
            EventHandler.AfterCardUsedEvent += OnAfterCardUsedEvent;
            EventHandler.AfterCardDestroyedEvent += OnAfterCardDestroyedEvent;
        }

        

        private void OnDisable()
        {
            EventHandler.AfterCardUsedEvent -= OnAfterCardUsedEvent;
            EventHandler.AfterCardDestroyedEvent -= OnAfterCardDestroyedEvent;
        }
        
        protected abstract void OnAfterCardUsedEvent(CardData_SO obj);
        protected abstract void OnAfterCardDestroyedEvent(CardData_SO obj);
    }
    public abstract class AbilityDefinition
    {
        public string AbilityId { get; }
        public IReadOnlyList<EffectDefinition> Effects { get; }

        public AbilityDefinition(string abilityId, IEnumerable<EffectDefinition> effects)
        {
            if (string.IsNullOrWhiteSpace(abilityId))
                throw new ArgumentException("能力ID不能为空。", nameof(abilityId));
    
            if (effects == null)
                throw new ArgumentNullException(nameof(effects));
    
            var copy = new List<EffectDefinition>(effects);
    
            if (copy.Contains(null))
                throw new ArgumentException("效果列表中不能存在空引用。", nameof(effects));
    
            AbilityId = abilityId;
            Effects = copy.AsReadOnly();
        }
    }
}
