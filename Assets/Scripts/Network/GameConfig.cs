using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Combat
{
    // Static, trusted rules only. No Unity asset paths, instance state or shuffle seed on the wire.
    public sealed class GameConfig
    {
        public int FirstPlayer, Capacity, Gold, Spirit, Recovery;
        public int Opening, Draw, Limit, Growth, GoldCap, SpiritCap;
        public bool RandomFirstPlayer, FirstDraw, Shuffle, EnforceCopies;
        public string[][] Decks;
        public string[] ClownDeck;
        public Card[] Cards, Heroes;
        public Placement[] Units;

        public sealed class Placement
        {
            public string Id;
            public int Seat, Cell;
        }

        public sealed class Effect
        {
            public EffectType Type;
            public UnitKeyword Keyword;
            public int Amount, TargetIndex, Duration, SuccessCooldown, FailureCooldown, Radius;
            public UnitStatModifiers Modifiers;
            public string StatusId;
            public EffectDefinition Build() => new(Type, Amount, TargetIndex, Modifiers, Duration, StatusId,
                SuccessCooldown, FailureCooldown, radius: Radius, keyword: Keyword);
        }

        public sealed class Skill
        {
            public string EntryId;
            public int AbilityId, Range, ChargeCost;
            public RevelationEffect Revelation;
            public AbilityTrigger Trigger;
            public AbilityTargetType[] Targets;
            public Effect[] Effects;
            public Cost Cost;
            public AbilityDefinition Build() => new(EntryId, AbilityId, Trigger, Targets,
                Effects.Select(e => e.Build()), Cost.Build(), Range, ChargeCost, Revelation);
        }

        public struct Cost
        {
            public int Gold, Spirituality;
            public ResourceCost Build() => new(Gold, Spirituality);
        }

        public sealed class Recipe
        {
            public int GoatHealth, RefreshTurns, Duration;
            public AdvancementRecipe Build() => new(GoatHealth, RefreshTurns, Duration);
        }

        public sealed class Promotion
        {
            public PathwayType Pathway;
            public SequenceRank Rank;
            public Skill[] Candidates;
            public int SpiritBonus, DigestionLimit, DigestionInterval;
            public Cost Cost;
            public Recipe Recipe;
            public AdvancementDefinition Build() => new(Pathway, Rank, Candidates.Select(a => a.Build()),
                SpiritBonus, DigestionLimit, DigestionInterval, Cost.Gold, Recipe?.Build());
        }

        public struct Affiliation
        {
            public CardAffiliationType Type;
            public PathwayType Pathway;
        }

        // Field names mirror the read-only properties produced by DefinitionBuilder.
        public sealed class Card
        {
            public string CardId;
            public int Sequence;
            public CardType CardType;
            public CardRarity CardRarity;
            public Affiliation CardAffiliation;
            public Cost BaseCost;
            public Skill[] Abilities;
            public bool RequiresCaster, IsDivination, IsToken, IsKnife, Evanescent;
            public int SpellRange;
            public int BaseMaxHealth, BaseAttack, BaseArmor, BaseMovementRange, BaseMovesPerTurn;
            public int BaseAttacksPerTurn, BaseAbilityRange, DigestionLimit, DigestionInterval;
            public ActionType ActionType;
            public UnitKeyword Keywords;
            public bool CanInfiltrate;
            public CreatureType[] CreatureTypes;
            public ChargeRule[] ChargeRules;
            public int ChargeLimit;
            public Promotion Advancement;

            public CardDefinition Build()
            {
                var abilities = Abilities.Select(a => a.Build());
                var affiliation = new CardAffiliation(CardAffiliation.Type, CardAffiliation.Pathway);
                if (CardType != CardType.Unit)
                    return new CardDefinition(CardId, abilities, CardType, BaseCost.Build(), CardRarity, affiliation,
                        RequiresCaster, SpellRange, IsDivination, IsToken, IsKnife, Evanescent, Sequence);
                return new UnitDefinition(CardId, BaseMaxHealth, BaseAttack, BaseArmor, BaseMovementRange,
                    BaseMovesPerTurn, BaseAttacksPerTurn, BaseAbilityRange, abilities, ActionType, BaseCost.Build(),
                    CardRarity, affiliation, CreatureTypes, DigestionLimit, DigestionInterval, Advancement?.Build(),
                    Keywords, ChargeRules, ChargeLimit, CanInfiltrate, IsDivination, IsToken, IsKnife, Evanescent, Sequence);
            }
        }

        // 每个座位只保存本局已验证的卡牌 ID 和能力。共享配置及默认套牌不跟随房间变化。
        internal sealed class DeckChoice
        {
            internal readonly IReadOnlyList<string> Cards;
            internal readonly IReadOnlyList<string> ClownDeck;
            internal readonly string Ability;

            internal DeckChoice(string[] ids, string ability, string[] clownDeck)
            {
                Cards = Array.AsReadOnly(ids.ToArray());
                ClownDeck = Array.AsReadOnly(clownDeck.ToArray());
                Ability = ability;
            }
        }

        internal (string code, string message) SelectDeck(int seat, string[] ids, string ability, out DeckChoice choice,
            string[] clownDeck = null)
        {
            choice = null;
            if (ids == null && ability == null && clownDeck == null) return default;
            // 没有自组备牌的旧存档也能开局，绝不替玩家补入默认备牌。
            clownDeck ??= Array.Empty<string>();
            const int sequence = (int)SequenceRank.Sequence9;
            int size = DeckDraft.Capacity(sequence);
            if (ids == null || ids.Length != size || ids.Length < Opening)
                return ("deck_size", $"占卜家的初始牌组需要 {size} 张卡牌。");
            if (clownDeck.Length > DeckDraft.Capacity(8))
                return ("deck_size", $"小丑晋升备牌最多 {DeckDraft.Capacity(8)} 张。");
            var hero = Heroes[seat];
            if (hero.CardAffiliation.Pathway != PathwayType.Fool || string.IsNullOrEmpty(ability) ||
                !hero.Abilities.Any(a => a.EntryId == ability))
                return ("deck_ability", "请为套牌选择一项有效的占卜家能力。");

            // 测试套牌可能关闭同名限制。自组套牌始终使用房主卡表的稀有度与所属序列。
            var catalog = Cards.ToDictionary(c => c.CardId, StringComparer.Ordinal);
            var error = ValidateDeck(ids, sequence, hero, catalog);
            if (error.code != null) return error;
            error = ValidateDeck(clownDeck, 8, hero, catalog);
            if (error.code != null) return error;
            choice = new DeckChoice(ids, ability, clownDeck);
            return default;
        }

        private static (string code, string message) ValidateDeck(string[] ids, int sequence, Card hero,
            IReadOnlyDictionary<string, Card> catalog)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                if (id == null || !catalog.TryGetValue(id, out var card))
                    return ("deck_card", "套牌含房主卡表中不存在的卡牌，请确认双方版本一致。");
                if (card.IsToken)
                    return ("deck_card", "衍生牌不可用于构筑。");
                if (card.Sequence != sequence)
                    return ("deck_sequence", $"此组仅可携带序列 {sequence} 的卡牌，请检查套牌和房主卡表版本。");
                var source = new CardAffiliation(card.CardAffiliation.Type, card.CardAffiliation.Pathway);
                if (!DeckDraft.Allows(source, hero.CardAffiliation.Pathway))
                    return ("deck_path", "仅可携带愚者途径或中立的卡牌。");
                counts.TryGetValue(id, out int count);
                if (count >= DeckRules.CopyLimit(card.CardRarity))
                    return ("deck_copies", "套牌超过同名牌上限，请检查稀有度和数量。");
                counts[id] = count + 1;
            }
            return default;
        }

        public BattleRules CreateBattle(int seed) => CreateBattle(seed, null, null);

        internal BattleRules CreateBattle(int seed, DeckChoice first, DeckChoice second)
        {
            var battle = new BattleRules(Cards.Select(c => c.Build()), Capacity, Gold, Spirit, Recovery);
            foreach (var unit in Units)
                battle.Spawn(unit.Id, unit.Seat, unit.Cell);
            for (int i = 0; i < 2; i++)
            {
                var hero = battle.SpawnReserveHero(i, (UnitDefinition)Heroes[i].Build());
                var choice = i == 0 ? first : second;
                // 先登记完整英雄，便于快照还原。已有单一能力的座位会自动跳过开局选择。
                if (choice != null)
                    hero.ChooseStartingAbility(hero.Card.Abilities.Single(a => a.EntryId == choice.Ability));
            }
            var rules = new DeckRules(Opening, Draw, Limit, FirstDraw, Growth, GoldCap, SpiritCap, Shuffle, EnforceCopies);
            battle.PrepareDecks(first?.Cards ?? Decks[0], second?.Cards ?? Decks[1], rules, seed,
                first?.ClownDeck ?? ClownDeck, second?.ClownDeck ?? ClownDeck);
            battle.BeginMatch(RandomFirstPlayer ? null : FirstPlayer);
            return battle;
        }
    }
}
