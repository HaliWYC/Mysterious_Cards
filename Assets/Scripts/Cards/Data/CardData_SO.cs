using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Effects;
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
        [SerializeField] private List<CardAbilityEntry> cardAbilities = new();

        public string CardId => cardId;
        public LocalizedString CardName => cardName;
        public Sprite Artwork => artwork;
        public LocalizedString Description => description;
        public abstract CardType CardType { get; }
        public CardAffiliation CardAffiliation => cardAffiliation;
        public CardRarity CardRarity => cardRarity;
        public ResourceCost BaseCost => baseCost;
        public IReadOnlyList<CardAbilityEntry> CardAbilities => cardAbilities;
    }

    [Serializable]
    public class CardAbilityEntry
    {
        [SerializeField] private string entryId;
        [SerializeField] private Ability_SO template;
        [SerializeField, Tooltip("仅主动能力填写发动费用。")] private ResourceCost cost;
        [SerializeField] private List<AbilityTargetType> targets = new();
        [SerializeField] private List<CardEffectEntry> effects = new();

        public string EntryId => entryId;
        public Ability_SO Template => template;
        public ResourceCost Cost => cost;
        public IReadOnlyList<AbilityTargetType> Targets => targets;
        public IReadOnlyList<CardEffectEntry> Effects => effects;
    }

    [Serializable]
    public class CardEffectEntry
    {
        [SerializeField, Min(0), Tooltip("本条能力的目标槽，索引从 0 开始。")] private int targetIndex;
        [SerializeField] private EffectData_SO effect;

        public int TargetIndex => targetIndex;
        public EffectData_SO Effect => effect;
    }
}
