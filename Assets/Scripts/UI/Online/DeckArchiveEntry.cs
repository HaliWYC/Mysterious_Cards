using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEngine;

// 构筑用印刷属性，战场用当前副本。档案只在打开时生成，永远不写回卡牌资产。
internal sealed class DeckArchiveEntry
{
    internal readonly CardData_SO Card;
    internal readonly CardDefinition Definition;
    internal readonly AbilityDefinition Ability;
    internal readonly Sprite Artwork;
    internal readonly CombatText Terms;
    internal readonly UnitTooltip Live;
    internal readonly float StripFocus;
    internal readonly string Name;
    internal readonly string TypeName;
    internal readonly string AffiliationName;
    internal readonly string[] Tags;
    internal readonly string Description, RichDescription;
    internal readonly string SearchText, KeywordSummary;
    internal readonly List<DeckKeyword> Keywords = new();
    internal readonly string[] KeywordIds;
    internal readonly string[] KeywordDescriptions;
    // 地形没有卡牌属性。真正的衍生牌与主牌共用同一份档案结构。
    internal readonly List<(Sprite Artwork, string Name, string Description, string RichDescription, DeckArchiveEntry Entry)> Derivatives = new();

    internal DeckArchiveEntry(CardDefinition definition, CombatText terms, UnitTooltip live, Sprite artwork)
        : this(terms.CardAsset(definition), definition, terms, null, live, artwork) { }

    // 能力没有独立的卡牌 ID、稀有度或攻防。正文和衍生物沿用同一套档案排版与词典。
    internal DeckArchiveEntry(CombatText terms, SequenceData_SO sequence, AbilityDefinition ability,
        CardAbilityEntry binding, string description, Sprite artwork)
    {
        Terms = terms;
        Ability = ability;
        Artwork = artwork;
        Name = terms.AbilityName(ability);
        TypeName = string.Format(terms.Text("test.sequence"), (int)sequence.Rank) + "   ·   " +
            terms.SequenceName(sequence);
        AffiliationName = terms.Text("pathway." + sequence.Pathway);
        Tags = Array.Empty<string>();
        Description = ability.ConjuresKnives ? ExpandKnifeNames(terms, description) : description;
        var catalog = terms.ArchiveKeywords;
        Keywords.AddRange(catalog.ForAbility(ability, Description));
        RichDescription = catalog.FormatArchive(Description, Keywords, Name);
        KeywordIds = Keywords.Select(k => k.Id).ToArray();
        AddChildren(AbilityCards(terms, binding, ability), null, new HashSet<string>());
        KeywordDescriptions = FormatKeywords();
    }

    internal DeckArchiveEntry(CardData_SO card, CardDefinition definition, CombatText terms,
        CombatUI.DeckStripFocus[] stripFocus, UnitTooltip live = null, Sprite artwork = null,
        HashSet<string> seen = null)
    {
        var catalog = terms.ArchiveKeywords;
        Card = card;
        Definition = definition;
        Artwork = artwork ? artwork : card ? card.Artwork : null;
        Terms = terms;
        Live = live;
        StripFocus = card is UnitCardData_SO ? .41f : .45f;
        foreach (var item in stripFocus ?? Array.Empty<CombatUI.DeckStripFocus>())
            if (item.artwork == Artwork) { StripFocus = item.fromTop; break; }
        Name = live?.Name ?? terms.Text("test." + definition.CardId);
        TypeName = terms.Text(live?.Unit?.IsHero == true ? "test.hero" : live?.IsMaterial == true ? "archive.ingredient" :
            definition.CardType == CardType.Unit ? "archive.unit" : "archive.event");
        Tags = CardTags(card, definition, terms).Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim()).Distinct().ToArray();
        var effects = live?.Effects ?? new CardEffectText(definition, terms, live?.Unit);
        Keywords.AddRange(live?.Keywords ?? effects.Keywords);
        Description = Describe(definition, terms, effects, live);
        RichDescription = catalog.FormatArchive(Description, Keywords, Name);
        // 筛选和悬停只用本体关键词。右侧词典在其后按首次出现顺序补充衍生牌的词条。
        KeywordIds = Keywords.Select(k => k.Id).ToArray();
        KeywordSummary = string.Join("\n", effects.HoverBlocks());
        seen ??= new HashSet<string> { definition.CardId };
        if (definition.FireEffect is { } fire)
        {
            int side = 2 * fire.Radius + 1;
            string fireText = string.Format(terms.Text("archive.fireRule"), side, fire.Duration, fire.Amount);
            Derivatives.Add((Artwork, terms.Text("archive.fire"), fireText,
                catalog.FormatArchive(fireText, Keywords, Name), null));
        }
        // 英雄没有卡牌资产，只展示本局实际选中能力生成的衍生牌。
        IEnumerable<CardData_SO> children = card ? card.Derivatives : Array.Empty<CardData_SO>();
        AddChildren(children.Concat(definition.Abilities.SelectMany(a =>
            AbilityCards(terms, terms.AbilityBinding(definition, a, live?.Unit), a))), stripFocus, seen);
        KeywordDescriptions = FormatKeywords();
        AffiliationName = terms.Text(definition.CardAffiliation.IsNeutral
            ? "test.neutral" : "pathway." + definition.CardAffiliation.Pathway);
        SearchText = string.Join("\n", new[] { Name, TypeName, AffiliationName, Description }
            .Concat(Tags).Concat(Keywords.Select(k => k.Name))
            .Concat(Derivatives.Select(d => d.Name + "\n" + d.Description)));
    }

    private static IEnumerable<CardData_SO> AbilityCards(CombatText terms, CardAbilityEntry binding, AbilityDefinition ability)
    {
        var cards = binding?.Derivatives ?? Array.Empty<CardData_SO>();
        return ability.ConjuresKnives ? terms.KnifeTokens.Concat(cards) : cards;
    }

    private string[] FormatKeywords() => Keywords.Select(k =>
        Terms.ArchiveKeywords.FormatArchive(k.Description, Array.Empty<DeckKeyword>(), Name)).ToArray();

    private void AddChildren(IEnumerable<CardData_SO> children, CombatUI.DeckStripFocus[] stripFocus, HashSet<string> seen)
    {
        var keywordSet = new HashSet<string>(KeywordIds);
        foreach (var child in children)
        {
            if (!child || string.IsNullOrWhiteSpace(child.CardId) || !seen.Add(child.CardId)) continue;
            var childDefinition = DefinitionBuilder.Build(new[] { child })[child.CardId];
            var entry = new DeckArchiveEntry(child, childDefinition, Terms, stripFocus, seen: seen);
            Derivatives.Add((entry.Artwork, entry.Name, entry.Description, entry.RichDescription, entry));
            Derivatives.AddRange(entry.Derivatives);
            foreach (var keyword in entry.Keywords)
                if (keywordSet.Add(keyword.Id)) Keywords.Add(keyword);
        }
    }

    private static IEnumerable<string> CardTags(CardData_SO card, CardDefinition definition, CombatText terms)
    {
        if (definition is UnitDefinition unit)
        {
            foreach (var type in unit.CreatureTypes)
                if (type != CreatureType.Unspecified)
                    yield return terms.Text("archive." + type);
        }
        else
        {
            foreach (var effect in definition.Abilities.SelectMany(a => a.Effects))
                yield return effect.Type switch
                {
                    EffectType.Armor or EffectType.Damage or EffectType.Shield or EffectType.Draw or
                        EffectType.Stealth or EffectType.Discover => terms.Text("effect." + effect.Type),
                    EffectType.GainRevelation => terms.Text("test.revelation"),
                    EffectType.Heal => terms.Text("test.heal"),
                    EffectType.Fire => terms.Text("archive.fireTag"),
                    _ => null
                };
        }
        if (definition.IsDivination)
            yield return terms.Text("archive.divination");
        if (definition.IsKnife)
            yield return terms.Text("keyword.Knife");
        if (definition.IsToken)
            yield return terms.Text("keyword.Token");
        if (card)
            foreach (var tag in card.ArchiveTags)
                yield return tag;
    }

    private static string Describe(CardDefinition card, CombatText terms, CardEffectText effects, UnitTooltip live = null)
    {
        var unit = card as UnitDefinition;
        var source = live?.Unit;
        var lines = new List<string>();
        if (live?.Hand != null && unit == null)
            lines.AddRange(live.Description.Select(line => line.text));
        else
            lines.Add(effects.Introduction);
        if (live?.IsMaterial == true)
            return string.Join("\n", live.FireInfo.Prepend(live.Hint).Prepend(live.Health));
        if (unit != null)
        {
            string Stat(string key, int index, int value) => terms.Text("test." + key) + " " +
                (source == null ? value.ToString() : live.Values[index]);
            var movement = Stat("steps", 2, unit.BaseMovementRange);
            // 只有需要指向其他角色的驱动才用射程，避免让守卫等近战单位看似可以远程普攻。
            if (unit.Abilities.Any(a => a.Trigger == AbilityTrigger.Activate &&
                a.Targets.Any(t => AbilityDefinition.IsManualTarget(t) || t == AbilityTargetType.Hero)))
                movement += "   " + Stat("range", 3, unit.BaseAbilityRange);
            if (source != null && source.CurrentHealth != source.MaxHealth)
                movement += "   " + live.Health;
            lines.Add(movement);
            lines.Add(Stat("moves", 0, unit.BaseMovesPerTurn) + "   " + Stat("attacks", 1, unit.BaseAttacksPerTurn));
        }
        // 英雄飞刀已在配置的正文中写明施法者与射程。
        else if (card.RequiresCaster && !card.UsesHeroCaster)
            lines.Add(string.Format(terms.Text("archive.cast"), card.SpellRange));

        if (effects.Traits.Count > 0)
            lines.Add(string.Join("  ·  ", effects.Traits.Select(trait => trait.Name)));
        lines.AddRange(effects.Skills.Select(skill => skill.Line));
        if (source != null)
        {
            lines.AddRange(live.Statuses.Where(s => s != terms.Text("test.none")));
            lines.AddRange(live.FireInfo);
            if (source.IsSleeping || source.IsDreaming || source.AdvancingTurns > 0)
                lines.Add(live.Hint);
            lines.Add(live.SkillNote);
        }
        if (live != null && live.HasWarning) lines.Add(live.Hint);
        string description = string.Join("\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));
        return card.Abilities.Any(a => a.ConjuresKnives) ? ExpandKnifeNames(terms, description) : description;
    }

    private static string ExpandKnifeNames(CombatText terms, string description)
    {
        // 对局内的短句使用简称，档案展开为实际的本地化牌名，方便与下方两张牌逐一对照。
        string light = terms.Text("test.lightKnife"), heavy = terms.Text("test.heavyKnife");
        return description.Replace("轻、重飞刀", $"「{light}」和「{heavy}」")
            .Replace("仅保留轻刀", $"仅保留「{light}」")
            .Replace("a light and a heavy blade", $"a {light} and a {heavy}")
            .Replace("the light blade fits", $"{light} fits");
    }
}
