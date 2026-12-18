using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;
using UnityEngine;

public static class DefinitionBuilder
{
    // 每次构建只读一批资产。同一模板可以重复使用，本地目标与效果逐条转换。
    public static IReadOnlyDictionary<string, CardDefinition> Build(IEnumerable<CardData_SO> cards)
    {
        if (cards == null)
            throw new ArgumentNullException(nameof(cards));

        var definitions = new Dictionary<string, CardDefinition>();
        var templates = new Dictionary<int, Ability_SO>();
        var statuses = new Dictionary<string, EffectData_SO>();
        foreach (var card in cards)
        {
            if (card == null)
                throw new ArgumentException($"卡牌列表第 {definitions.Count + 1} 项缺少资产。", nameof(cards));

            try
            {
                if (card.CardName == null || card.CardName.IsEmpty)
                    throw new ArgumentException("未配置卡名的本地化引用。");

                if (definitions.ContainsKey(card.CardId))
                    throw new ArgumentException($"卡牌ID重复 {card.CardId}。");

                var abilities = BuildAbilities(card.CardAbilities, templates, statuses);
                definitions.Add(card.CardId, BuildCard(card, abilities));
            }
            catch (Exception error)
            {
                throw new ArgumentException($"{AssetName(card)} ({card.CardId})：{error.Message}", error);
            }
        }

        return new ReadOnlyDictionary<string, CardDefinition>(definitions);
    }

    // 完整校验候选，避免换一位玩家选择时才发现同名条目或坏掉的效果引用。
    internal static AbilityDefinition[] BuildStartingAbilities(SequenceData_SO sequence, string[] entryIds)
    {
        if (sequence.Rank != SequenceRank.Sequence9 || sequence.Pathway == PathwayType.None ||
            !Enum.IsDefined(typeof(PathwayType), sequence.Pathway))
            throw new ArgumentException($"{AssetName(sequence)} 需要指定途径和起始序列 9。");
        if (sequence.SequenceName == null || sequence.SequenceName.IsEmpty)
            throw new ArgumentException($"{AssetName(sequence)} 未配置序列名的本地化引用。");
        if (sequence.Candidates == null || sequence.Candidates.Count == 0)
            throw new ArgumentException($"{AssetName(sequence)} 缺少候选能力。");
        if (entryIds == null || entryIds.Length == 0)
            throw new ArgumentException($"{AssetName(sequence)} 需要选择至少一项能力。");

        var abilities = BuildSequenceAbilities(sequence);
        return Array.ConvertAll(entryIds, entryId => abilities.Find(a => a.EntryId == entryId)
            ?? throw new ArgumentException($"{AssetName(sequence)} 中找不到所选能力 [{entryId}]。"));
    }

    internal static AdvancementDefinition BuildAdvancement(SequenceData_SO sequence)
    {
        var next = sequence.NextSequence;
        if (!next)
            return null;
        if (next.SequenceName == null || next.SequenceName.IsEmpty || next.Candidates == null ||
            next.Pathway != sequence.Pathway || (int)next.Rank != (int)sequence.Rank - 1)
            throw new ArgumentException($"{AssetName(next)} 须配置名称和同途径相邻序列的候选。");

        return new AdvancementDefinition(next.Pathway, next.Rank, BuildSequenceAbilities(next),
            next.SpiritBonus, next.DigestionLimit, next.DigestionInterval, next.GoldCost,
            next.Recipe ? next.Recipe.Build() : null);
    }

    // 构筑可以查阅已配置的序列，无需发起晋升或构造战斗中的英雄。
    internal static List<AbilityDefinition> BuildSequenceAbilities(SequenceData_SO sequence) =>
        BuildAbilities(sequence.Candidates, new(), new());

    private static List<AbilityDefinition> BuildAbilities(IReadOnlyList<CardAbilityEntry> entries,
        Dictionary<int, Ability_SO> templates, Dictionary<string, EffectData_SO> statuses)
    {
        var abilities = new List<AbilityDefinition>(entries.Count);
        var ids = new HashSet<string>();
        foreach (var entry in entries)
        {
            try
            {
                var ability = BuildAbility(entry, templates, statuses);
                if (!ids.Add(ability.EntryId))
                    throw new ArgumentException("能力条目 ID 重复。");
                abilities.Add(ability);
            }
            catch (Exception error)
            {
                throw new ArgumentException($"条目 [{abilities.Count}] {entry?.EntryId}：{error.Message}", error);
            }
        }
        return abilities;
    }

    private static CardDefinition BuildCard(CardData_SO card, List<AbilityDefinition> abilities)
    {
        if (card is UnitCardData_SO unit)
        {
            if (unit.AbilityRange < 1)
                throw new ArgumentException("单位基础能力范围至少为 1。");

            UnitKeyword keywords = UnitKeyword.None;
            for (int i = 0; i < unit.Keywords.Count; i++)
            {
                var asset = unit.Keywords[i];
                if (!asset)
                    throw new ArgumentException($"自带关键词 [{i}] 缺少资产。");
                var keyword = asset.Build();
                if ((keywords & keyword) != 0)
                    throw new ArgumentException($"自带关键词 [{i}] {AssetName(asset)} 重复。");
                keywords |= keyword;
            }

            var rules = new List<ChargeRule>();
            foreach (var rule in unit.ChargeRules)
            {
                if (!rule)
                    throw new ArgumentException($"共鸣规则 [{rules.Count}] 缺少资产。");
                try
                {
                    rules.Add(rule.Build());
                }
                catch (ArgumentException error)
                {
                    throw new ArgumentException($"共鸣规则 [{rules.Count}] {AssetName(rule)}：{error.Message}", error);
                }
            }

            return new UnitDefinition(unit.CardId, unit.BaseMaxHealth, unit.BaseAttack, unit.BaseArmor,
                unit.BaseMovementRange, unit.BaseMovesPerTurn, unit.BaseAttacksPerTurn, unit.AbilityRange,
                abilities, unit.ActionType, unit.BaseCost, unit.CardRarity, unit.CardAffiliation, unit.CreatureTypes,
                keywords: keywords, chargeRules: rules, chargeLimit: unit.ChargeLimit,
                canInfiltrate: unit.CanInfiltrate, isDivination: unit.IsDivination, isToken: unit.IsToken,
                isKnife: unit.IsKnife, evanescent: unit.Evanescent, sequence: unit.Sequence);
        }

        var spell = card as EventCardData_SO;
        return new CardDefinition(card.CardId, abilities, card.CardType, card.BaseCost,
            card.CardRarity, card.CardAffiliation, requiresCaster: spell && spell.RequiresCaster,
            spellRange: spell ? spell.SpellRange : 0, isDivination: card.IsDivination, isToken: card.IsToken,
            isKnife: card.IsKnife, evanescent: card.Evanescent, sequence: card.Sequence);
    }

    private static AbilityDefinition BuildAbility(CardAbilityEntry entry, Dictionary<int, Ability_SO> templates,
        Dictionary<string, EffectData_SO> statuses)
    {
        if (entry == null || entry.Template == null)
            throw new ArgumentException("缺少能力模板。");

        var template = entry.Template;
        if (template.AbilityName == null || template.AbilityName.IsEmpty)
            throw new ArgumentException($"{AssetName(template)} 缺少关键词的本地化引用。");

        if (templates.TryGetValue(template.AbilityId, out var previous) && previous != template)
            throw new ArgumentException($"模板ID {template.AbilityId} 重复，{AssetName(previous)} 与 {AssetName(template)}。");

        templates[template.AbilityId] = template;
        var effects = new List<EffectDefinition>();
        foreach (var binding in entry.Effects)
        {
            if (binding == null || binding.Effect == null)
                throw new ArgumentException($"效果 [{effects.Count}] 缺少资产。");

            var asset = binding.Effect;
            try
            {
                var effect = asset.Build(binding.TargetIndex);
                if (effect == null || effect.TargetIndex != binding.TargetIndex || effect.TargetIndex >= entry.Targets.Count)
                    throw new ArgumentException($"效果未实现或目标槽 {binding.TargetIndex} 无效。");

                if (effect.Type == EffectType.AddStatus)
                {
                    if (statuses.TryGetValue(effect.StatusId, out var other) && asset != other)
                        throw new ArgumentException($"状态ID {effect.StatusId} 与 {AssetName(other)} 重复。");

                    statuses[effect.StatusId] = asset;
                }

                effects.Add(effect);
            }
            catch (Exception error)
            {
                throw new ArgumentException($"效果 [{effects.Count}] {AssetName(asset)}：{error.Message}", error);
            }
        }

        return new AbilityDefinition(entry.EntryId, template.AbilityId, template.Trigger,
            entry.Targets, effects, entry.Cost, entry.Range, chargeCost: entry.ChargeCost, revelation: entry.Revelation);
    }

    private static string AssetName(ScriptableObject asset)
    {
#if UNITY_EDITOR
        var path = UnityEditor.AssetDatabase.GetAssetPath(asset);
        if (!string.IsNullOrEmpty(path))
            return path;
#endif
        return asset.name;
    }
}
