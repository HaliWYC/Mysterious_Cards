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

                var abilities = new List<AbilityDefinition>();
                foreach (var entry in card.CardAbilities)
                {
                    try
                    {
                        abilities.Add(BuildAbility(entry, templates, statuses));
                    }
                    catch (Exception error)
                    {
                        throw new ArgumentException($"条目 [{abilities.Count}] {entry?.EntryId}：{error.Message}", error);
                    }
                }

                definitions.Add(card.CardId, BuildCard(card, abilities));
            }
            catch (Exception error)
            {
                throw new ArgumentException($"{AssetName(card)} ({card.CardId})：{error.Message}", error);
            }
        }

        return new ReadOnlyDictionary<string, CardDefinition>(definitions);
    }

    private static CardDefinition BuildCard(CardData_SO card, List<AbilityDefinition> abilities)
    {
        if (card is UnitCardData_SO unit)
        {
            if (unit.AbilityRange < 1)
                throw new ArgumentException("单位基础能力范围至少为 1。");

            return new UnitDefinition(unit.CardId, unit.BaseMaxHealth, unit.BaseAttack, unit.BaseArmor,
                unit.BaseMovementRange, unit.BaseMovesPerTurn, unit.BaseAttacksPerTurn, unit.AbilityRange,
                abilities, unit.ActionType, unit.BaseCost, unit.CardRarity, unit.CardAffiliation, unit.CreatureTypes);
        }

        var spell = card as EventCardData_SO;
        return new CardDefinition(card.CardId, abilities, card.CardType, card.BaseCost,
            card.CardRarity, card.CardAffiliation, requiresCaster: spell && spell.RequiresCaster,
            spellRange: spell ? spell.SpellRange : 0);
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
            entry.Targets, effects, entry.Cost);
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
