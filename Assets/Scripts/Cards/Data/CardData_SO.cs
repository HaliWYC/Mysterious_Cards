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
        [SerializeField, InspectorName("稀有度"), Tooltip("构筑时，4、3、2 级档案同名牌最多带 2 张，1、0 级最多带 1 张。")]
        private CardRarity cardRarity = CardRarity.Standard;
        [SerializeField, InspectorName("占卜牌"), Tooltip("中文牌名含有「占卜」时勾选。只用于按牌名筛选，不会触发应验。")]
        private bool isDivination;
        [SerializeField, InspectorName("衍生牌"), Tooltip("仅由战斗效果生成，不参与构筑或占卜的随机假牌。")]
        private bool isToken;
        [SerializeField, InspectorName("纸牌飞刀标签")]
        private bool isKnife;
        [SerializeField, InspectorName("消逝"), Tooltip("己方回合结束时移除仍在手中的此牌。")]
        private bool evanescent;

        // 玩家看到的文字，引用本地化表。
        [SerializeField] private LocalizedString cardName = new();
        [SerializeField] private Sprite artwork;
        [SerializeField, InlineDescription] private LocalizedString description = new();
        [SerializeField] private ResourceCost baseCost;
        [SerializeField] private CardAffiliation cardAffiliation;
        [SerializeField] private List<CardAbilityEntry> cardAbilities = new();

        [Header("套牌构筑与卡牌档案")]
        [SerializeField, Range(0, 9), InspectorName("所属序列"), Tooltip("本牌加入卡池的序列。中立牌也按此序列筛选。")]
        private int sequence = 9;
        [SerializeField, InspectorName("补充标签"), Tooltip("用于卡牌详情和搜索。已有的生物类型无需重复填写。")]
        private string[] archiveTags = Array.Empty<string>();
        [SerializeField, InspectorName("衍生卡牌"), Tooltip("在详情页列出这些卡牌和它们的关键词，不会将其加入可构筑卡池。")]
        private CardData_SO[] derivatives = Array.Empty<CardData_SO>();

        public string CardId => cardId;
        public LocalizedString CardName => cardName;
        public Sprite Artwork => artwork;
        public LocalizedString Description => description;
        public abstract CardType CardType { get; }
        public CardAffiliation CardAffiliation => cardAffiliation;
        public CardRarity CardRarity => cardRarity;
        public bool IsDivination => isDivination;
        public bool IsToken => isToken;
        public bool IsKnife => isKnife;
        public bool Evanescent => evanescent;
        public ResourceCost BaseCost => baseCost;
        public IReadOnlyList<CardAbilityEntry> CardAbilities => cardAbilities;
        public int Sequence => sequence;
        public IReadOnlyList<string> ArchiveTags => archiveTags ?? Array.Empty<string>();
        public IReadOnlyList<CardData_SO> Derivatives => derivatives ?? Array.Empty<CardData_SO>();
    }

    [Serializable]
    public class CardAbilityEntry
    {
        [SerializeField] private string entryId;
        [SerializeField, InlineDescription] private LocalizedString description = new();
        [SerializeField, InlineDescription] private LocalizedString successDescription = new();
        [SerializeField, InlineDescription] private LocalizedString failureDescription = new();
        [SerializeField] private Ability_SO template;
        [SerializeField, Tooltip("仅主动能力填写发动费用。")] private ResourceCost cost;
        [SerializeField, Min(0), InspectorName("共鸣消耗"), Tooltip("仅主动能力。大于 0 时消耗本单位的共鸣，不占普攻次数。")]
        private int chargeCost;
        [SerializeField, InspectorName("可启示"), Tooltip("None 无启示。Retry 卡牌占卜可再猜一次。Preserve 灵摆猜错保留牌序。Draw 寻物后抽取。DivineGold 金镑占卜猜对抽牌、猜错免罚。SecondAlly 危机占卜可多选一名友方。")]
        private RevelationEffect revelation;
        [SerializeField, Min(0), Tooltip("仅主动能力。0 沿用角色的能力射程。")] private int range;
        [SerializeField] private List<AbilityTargetType> targets = new();
        [SerializeField] private List<CardEffectEntry> effects = new();
        [SerializeField, InspectorName("能力衍生卡牌"), Tooltip("仅用于档案说明，展示本能力产生的衍生牌及关键词。不会改变卡池或战斗效果。")]
        private CardData_SO[] derivatives = Array.Empty<CardData_SO>();

        public string EntryId => entryId;
        public LocalizedString Description => description;
        public LocalizedString SuccessDescription => successDescription;
        public LocalizedString FailureDescription => failureDescription;
        public Ability_SO Template => template;
        public ResourceCost Cost => cost;
        public int ChargeCost => chargeCost;
        public RevelationEffect Revelation => revelation;
        public int Range => range;
        public IReadOnlyList<AbilityTargetType> Targets => targets;
        public IReadOnlyList<CardEffectEntry> Effects => effects;
        public IReadOnlyList<CardData_SO> Derivatives => derivatives ?? Array.Empty<CardData_SO>();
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
