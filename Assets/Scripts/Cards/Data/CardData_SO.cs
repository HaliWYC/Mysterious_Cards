using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;
using UnityEngine;
using UnityEngine.Localization;

namespace Mysterious_Cards.Cards
{
    public abstract class CardData_SO : ScriptableObject
    {
        // 稳定标识，不参与翻译。
        
        [SerializeField] private string cardId = "";
    
        // 规则属性，不随语言改变。
        [SerializeField] private CardRarity cardRarity = CardRarity.Standard;
    
        // 玩家看到的文字，引用本地化表。
        
        [SerializeField] private LocalizedString cardName = new();
        [SerializeField] private Sprite artwork;
        [SerializeField] private LocalizedString description = new();
        [SerializeField] private ResourceCost baseCost;
        [SerializeField] private CardAffiliation cardAffiliation;
        [SerializeField] private List<Ability_SO> cardAbilities = new();

        public string CardId => cardId;
        public LocalizedString CardName => cardName;
        public Sprite Artwork => artwork;
        public LocalizedString Description => description;
        public abstract CardType CardType { get; }
        public CardAffiliation CardAffiliation => cardAffiliation;
        public CardRarity CardRarity => cardRarity;
        public IReadOnlyList<Ability_SO>  RangeAbilities => cardAbilities;
    }

    [Serializable]
    public struct ResourceCost
    {
        [SerializeField, Min(0)] private int gold;
        [SerializeField, Min(0)] private int spirituality;
        public int Gold => gold;
        public int Spirituality => spirituality;
        public bool IsValid => gold >= 0 && spirituality >= 0;
    }

    [Serializable]
    public struct CardAffiliation
    {
        [SerializeField]
        private CardAffiliationType type;

        [SerializeField]
        private PathwayType pathway;

        public CardAffiliationType Type => type;
        public PathwayType Pathway => pathway;

        public bool IsNeutral => type == CardAffiliationType.Neutral;

        public bool IsValid =>
            (type == CardAffiliationType.Neutral
             && pathway == PathwayType.None)
            ||
            (type == CardAffiliationType.Pathway
             && pathway != PathwayType.None
             && Enum.IsDefined(typeof(PathwayType), pathway));
    }
    
    public abstract class CardDefinition
    {
        public string CardId { get; }

        public IReadOnlyList<AbilityDefinition> Abilities { get; }

        protected CardDefinition(
            string cardId,
            IEnumerable<AbilityDefinition> abilities)
        {
            if (string.IsNullOrWhiteSpace(cardId))
                throw new ArgumentException(
                    "卡牌ID不能为空。",
                    nameof(cardId));

            if (abilities == null)
                throw new ArgumentNullException(nameof(abilities));

            var copy = new List<AbilityDefinition>(abilities);

            if (copy.Contains(null)) throw new ArgumentException("能力列表中不能存在空引用。", nameof(abilities));

            CardId = cardId;
            Abilities = copy.AsReadOnly();
        }
    }
}