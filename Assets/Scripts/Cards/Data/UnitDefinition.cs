using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Combat;

namespace Mysterious_Cards.Cards
{
    [Serializable]
    public struct UnitStatModifiers
    {
        public int MaxHealth;
        public int Attack;

        public int MovementRange;
        public int MovesPerTurn;
        // 两次或更多移动共享同一份步幅。原有多动单位仍按每次独立计算。
        public bool SharedMovement;
        public int AttacksPerTurn;
        public int AbilityRange;
    }

    // 进入战斗前从序列资产构建。候选尚未习得，不参与预览、触发或消耗。
    public sealed class AdvancementDefinition
    {
        public PathwayType Pathway { get; }
        public SequenceRank Rank { get; }
        public IReadOnlyList<AbilityDefinition> Candidates { get; }
        public int SpiritBonus { get; }
        public int DigestionLimit { get; }
        public int DigestionInterval { get; }
        public ResourceCost Cost { get; }
        public AdvancementRecipe Recipe { get; }

        public AdvancementDefinition(PathwayType pathway, SequenceRank rank, IEnumerable<AbilityDefinition> candidates,
            int spiritBonus = 2, int digestionLimit = 10, int digestionInterval = 2, int goldCost = 3,
            AdvancementRecipe recipe = null)
        {
            if (pathway == PathwayType.None || !Enum.IsDefined(typeof(PathwayType), pathway) ||
                rank != SequenceRank.Sequence8 || spiritBonus < 0 || digestionLimit <= 0 || digestionInterval <= 0)
                throw new ArgumentException("首阶晋升需要有效途径、序列 8 和有效的灵性与消化配置。");

            var options = (candidates ?? throw new ArgumentNullException(nameof(candidates))).ToArray();
            var ids = new HashSet<string>();
            if (options.Length == 0 || options.Any(a => a == null || !ids.Add(a.EntryId) || a.IsScry ||
                    a.Trigger != AbilityTrigger.Activate && a.Trigger != AbilityTrigger.Advance && a.Trigger != AbilityTrigger.Passive))
                throw new ArgumentException("序列 8 候选须为不重名的普通主动能力、被动能力或晋升触发能力。");

            Pathway = pathway;
            Rank = rank;
            Candidates = Array.AsReadOnly(options);
            SpiritBonus = spiritBonus;
            DigestionLimit = digestionLimit;
            DigestionInterval = digestionInterval;
            Cost = new ResourceCost(goldCost, 0);
            Recipe = recipe;
        }
    }

    public class UnitDefinition : CardDefinition
    {
        public int BaseMaxHealth { get; }
        public int BaseAttack { get; }
        public int BaseArmor { get; }

        public int BaseMovementRange { get; }
        public int BaseMovesPerTurn { get; }
        public int BaseAttacksPerTurn { get; }
        public int BaseAbilityRange { get; }
        public int DigestionLimit { get; }
        public int DigestionInterval { get; }
        public AdvancementDefinition Advancement { get; }
        public SequenceRank Rank { get; } = SequenceRank.Sequence9;
        public ActionType ActionType { get; }
        public UnitKeyword Keywords { get; }
        public bool HasKeyword(UnitKeyword keyword) => keyword != UnitKeyword.None && (Keywords & keyword) == keyword;
        public bool CanInfiltrate { get; }
        public IReadOnlyList<ChargeRule> ChargeRules { get; }
        public int ChargeLimit { get; }
        public IReadOnlyList<CreatureType> CreatureTypes { get; }

        public UnitDefinition(string cardId, int baseMaxHealth, int baseAttack, int baseArmor, int baseMovementRange,
            int baseMovesPerTurn, int baseAttacksPerTurn, int baseAbilityRange,
            IEnumerable<AbilityDefinition> abilities, ActionType actionType = ActionType.Melee,
            ResourceCost baseCost = default, CardRarity cardRarity = CardRarity.Standard,
            CardAffiliation? cardAffiliation = null, IEnumerable<CreatureType> creatureTypes = null,
            int digestionLimit = 10, int digestionInterval = 2, AdvancementDefinition advancement = null,
            UnitKeyword keywords = UnitKeyword.None, IEnumerable<ChargeRule> chargeRules = null, int chargeLimit = 0,
            bool canInfiltrate = false, bool isDivination = false, bool isToken = false, bool isKnife = false,
            bool evanescent = false, int sequence = 9)
            : base(cardId, abilities, CardType.Unit, baseCost, cardRarity, cardAffiliation, isDivination: isDivination,
                isToken: isToken, isKnife: isKnife, evanescent: evanescent, sequence: sequence)
        {
            if (baseMaxHealth <= 0)
                throw new ArgumentOutOfRangeException(nameof(baseMaxHealth));
            if (digestionLimit <= 0)
                throw new ArgumentOutOfRangeException(nameof(digestionLimit));
            if (digestionInterval <= 0)
                throw new ArgumentOutOfRangeException(nameof(digestionInterval));

            if (baseAttack < 0 ||
                baseArmor < 0 ||
                baseMovementRange < 0 ||
                baseMovesPerTurn < 0 ||
                baseAttacksPerTurn < 0 ||
                baseAbilityRange < 0)
            {
                throw new ArgumentException("基础攻击、护甲、范围和行动次数不能为负数。");
            }

            if (!Enum.IsDefined(typeof(ActionType), actionType))
                throw new ArgumentOutOfRangeException(nameof(actionType));

            var tags = new List<CreatureType>();
            foreach (var tag in creatureTypes ?? Array.Empty<CreatureType>())
            {
                if (tag == CreatureType.Unspecified || !Enum.IsDefined(typeof(CreatureType), tag) || tags.Contains(tag))
                    throw new ArgumentException($"无效或重复的生物标签 {tag}。", nameof(creatureTypes));

                tags.Add(tag);
            }

            if (advancement != null && (CardAffiliation.Type != CardAffiliationType.Pathway ||
                CardAffiliation.Pathway != advancement.Pathway ||
                advancement.Candidates.Any(c => Abilities.Any(a => a.EntryId == c.EntryId))))
                throw new ArgumentException("晋升途径不匹配或候选与已有能力重名。", nameof(advancement));
            Advancement = advancement;
            BaseMaxHealth = baseMaxHealth;
            BaseAttack = baseAttack;
            BaseArmor = baseArmor;

            BaseMovementRange = baseMovementRange;
            BaseMovesPerTurn = baseMovesPerTurn;
            BaseAttacksPerTurn = baseAttacksPerTurn;
            BaseAbilityRange = baseAbilityRange;
            DigestionLimit = digestionLimit;
            DigestionInterval = digestionInterval;
            ActionType = actionType;
            if ((keywords & ~KnownKeywords) != 0)
                throw new ArgumentOutOfRangeException(nameof(keywords));
            Keywords = keywords;
            CanInfiltrate = canInfiltrate;
            if (chargeLimit < 0)
                throw new ArgumentOutOfRangeException(nameof(chargeLimit));
            var rules = chargeRules?.ToArray() ?? Array.Empty<ChargeRule>();
            if (Array.IndexOf(rules, null) >= 0)
                throw new ArgumentException("共鸣规则不能为空。", nameof(chargeRules));
            ChargeRules = Array.AsReadOnly(rules);
            ChargeLimit = chargeLimit;
            CreatureTypes = tags.AsReadOnly();
        }

        private static readonly UnitKeyword KnownKeywords = Enum.GetValues(typeof(UnitKeyword))
            .Cast<UnitKeyword>().Aggregate(UnitKeyword.None, (all, key) => all | key);

        internal UnitDefinition WithStartingAbility(AbilityDefinition ability) =>
            new(CardId, BaseMaxHealth, BaseAttack, BaseArmor, BaseMovementRange, BaseMovesPerTurn,
                BaseAttacksPerTurn, BaseAbilityRange, new[] { ability }, ActionType, BaseCost,
                CardRarity, CardAffiliation.IsValid ? CardAffiliation : null, CreatureTypes,
                DigestionLimit, DigestionInterval, Advancement, Keywords, ChargeRules, ChargeLimit, CanInfiltrate,
                IsDivination, IsToken, IsKnife, Evanescent, Sequence);

        // 只替换本局这位英雄的只读定义。其余同途径英雄、开局定义和共享资产不变。
        internal UnitDefinition(UnitDefinition previous, AbilityDefinition choice)
            : this(previous.CardId, previous.BaseMaxHealth, previous.BaseAttack, previous.BaseArmor,
                previous.BaseMovementRange, previous.BaseMovesPerTurn, previous.BaseAttacksPerTurn,
                previous.BaseAbilityRange, previous.Abilities.Append(choice), previous.ActionType, previous.BaseCost,
                previous.CardRarity, previous.CardAffiliation, previous.CreatureTypes,
                previous.Advancement.DigestionLimit, previous.Advancement.DigestionInterval,
                keywords: previous.Keywords, chargeRules: previous.ChargeRules, chargeLimit: previous.ChargeLimit,
                canInfiltrate: previous.CanInfiltrate, isDivination: previous.IsDivination, isToken: previous.IsToken,
                isKnife: previous.IsKnife, evanescent: previous.Evanescent, sequence: (int)previous.Advancement.Rank)
        {
            Rank = previous.Advancement.Rank;
        }
    }
}
