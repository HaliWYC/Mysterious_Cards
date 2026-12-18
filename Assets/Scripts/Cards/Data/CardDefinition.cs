using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Effects;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Mysterious_Cards.Cards
{
    [Serializable]
    public struct ResourceCost
    {
#if UNITY_5_3_OR_NEWER
        [SerializeField, Min(0)]
#endif
        private int gold;
#if UNITY_5_3_OR_NEWER
        [SerializeField, Min(0)]
#endif
        private int spirituality;

        public int Gold => gold;
        public int Spirituality => spirituality;
        public bool IsValid => gold >= 0 && spirituality >= 0;

        public ResourceCost(int gold, int spirituality)
        {
            this.gold = gold;
            this.spirituality = spirituality;

            if (!IsValid)
                throw new ArgumentException("金镑和灵性费用不能为负数。");
        }
    }

    [Serializable]
    public struct CardAffiliation
    {
#if UNITY_5_3_OR_NEWER
        [SerializeField]
#endif
        private CardAffiliationType type;
#if UNITY_5_3_OR_NEWER
        [SerializeField]
#endif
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

        public CardAffiliation(CardAffiliationType type, PathwayType pathway = PathwayType.None)
        {
            this.type = type;
            this.pathway = pathway;

            if (!IsValid)
                throw new ArgumentException("请明确配置中立或指定途径。");
        }
    }

    public class CardDefinition
    {
        public string CardId { get; }
        public CardType CardType { get; }
        public CardRarity CardRarity { get; }
        public CardAffiliation CardAffiliation { get; }
        public ResourceCost BaseCost { get; }
        public IReadOnlyList<AbilityDefinition> Abilities { get; }
        // 按条目和槽位顺序列出打出时需要玩家指定的目标，自动目标不占用手选序号。
        public IReadOnlyList<AbilityTargetType> PlayTargets { get; }
        public bool RequiresCaster { get; }
        public int SpellRange { get; }
        public bool IsDivination { get; }
        public bool IsToken { get; }
        public bool IsKnife { get; }
        public bool UsesHeroCaster => RequiresCaster && IsToken && IsKnife;
        public bool Evanescent { get; }
        public int Sequence { get; }
        // 选格法术提交逻辑格号，不将该格上的单位当作手选目标。
        public EffectDefinition FireEffect { get; }
        public bool TargetsCell => FireEffect != null;
        public bool IsAutomaticEvent => CardType == CardType.Event && !RequiresCaster && !TargetsCell && PlayTargets.Count == 0;

        public CardDefinition(string cardId, IEnumerable<AbilityDefinition> abilities,
            CardType cardType = CardType.Event, ResourceCost baseCost = default,
            CardRarity cardRarity = CardRarity.Standard, CardAffiliation? cardAffiliation = null,
            bool requiresCaster = false, int spellRange = 0, bool isDivination = false,
            bool isToken = false, bool isKnife = false, bool evanescent = false, int sequence = 9)
        {
            if (string.IsNullOrWhiteSpace(cardId) || cardId != cardId.Trim())
                throw new ArgumentException("卡牌ID不能为空或带首尾空格。", nameof(cardId));

            if (!Enum.IsDefined(typeof(CardRarity), cardRarity) || !baseCost.IsValid)
                throw new ArgumentException("卡牌稀有度或打出费用无效。");

            if (cardAffiliation.HasValue && !cardAffiliation.Value.IsValid)
                throw new ArgumentException("构筑归属未配置或无效。", nameof(cardAffiliation));

            if (cardType != CardType.Unit && cardType != CardType.Event)
                throw new NotSupportedException($"暂未接入卡牌类型 {cardType}。");

            if ((cardType == CardType.Unit) != (this is UnitDefinition))
                throw new ArgumentException("单位必须提供对应的单位属性。", nameof(cardType));

            if (requiresCaster && cardType != CardType.Event)
                throw new ArgumentException("只有事件牌可以指定施法者。", nameof(requiresCaster));
            if (spellRange < 0 || (requiresCaster && spellRange == 0))
                throw new ArgumentOutOfRangeException(nameof(spellRange), "射程不能为负，需要施法者时至少为 1。");

            if (abilities == null)
                throw new ArgumentNullException(nameof(abilities));

            var copy = new List<AbilityDefinition>(abilities);
            var entryIds = new HashSet<string>();
            var playTargets = new List<AbilityTargetType>();
            foreach (var ability in copy)
            {
                if (ability == null)
                    throw new ArgumentException("能力列表中不能存在空引用。", nameof(abilities));

                if (!entryIds.Add(ability.EntryId))
                    throw new ArgumentException($"卡牌 {cardId} 有重复条目 {ability.EntryId}。");

                if (ability.Effects[0].Type is EffectType.Discover or EffectType.PredictGold or EffectType.PredictHarm &&
                    (cardType != CardType.Event || requiresCaster || copy.Count != 1))
                    throw new NotSupportedException("发现与占卜法术需要单独一项启封能力且无需指定施法者。");

                if (ability.Targets.Contains(AbilityTargetType.Cell))
                {
                    if (cardType != CardType.Event || requiresCaster || copy.Count != 1 || ability.Effects.Count != 1)
                        throw new NotSupportedException("选格法术使用一个独立的启封效果，无需指定施法者。");
                    FireEffect = ability.Effects[0];
                }

                if (cardType == CardType.Event &&
                    (ability.Trigger != AbilityTrigger.Unseal || ability.Targets.Contains(AbilityTargetType.Self)))
                    throw new NotSupportedException($"事件条目 {ability.EntryId} 必须使用打出触发，且不能以事件牌自身为目标。");

                if (ability.Trigger == AbilityTrigger.Unseal)
                {
                    foreach (var slot in ability.Targets)
                    {
                        if (!AbilityDefinition.IsManualTarget(slot))
                            continue;
                        if (cardType != CardType.Event)
                            throw new NotSupportedException($"单位启封条目 {ability.EntryId} 需要自动确定目标。");
                        playTargets.Add(slot);
                    }
                }
            }

            CardId = cardId;
            CardType = cardType;
            CardRarity = cardRarity;
            CardAffiliation = cardAffiliation.GetValueOrDefault();
            BaseCost = baseCost;
            Abilities = copy.AsReadOnly();
            PlayTargets = playTargets.AsReadOnly();
            RequiresCaster = requiresCaster;
            SpellRange = spellRange;
            IsDivination = isDivination;
            IsToken = isToken;
            IsKnife = isKnife;
            Evanescent = evanescent;
            Sequence = sequence;
        }
    }
}
