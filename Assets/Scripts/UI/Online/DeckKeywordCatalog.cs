using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

// 同一种语言下，悬停提示、档案和构筑筛选共用一份目录，搜索和存档都不依赖显示标记。
internal sealed class DeckKeyword
{
    internal readonly string Id, Name, Description;
    internal static string Highlight(string word) => "<b><color=#D1842D>" + word + "</color></b>";
    internal readonly string Summary;

    internal DeckKeyword(string id, CombatText terms)
    {
        Id = id;
        Name = terms.Text(id);
        Description = terms.Text(id + ".desc");
        Summary = Highlight(Name) + terms.EffectSeparator + Description;
    }
}

internal sealed class DeckKeywordCatalog
{
    private readonly Dictionary<string, DeckKeyword> entries = new();
    private readonly Dictionary<string, DeckKeyword> spellings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Regex pattern, archivePattern;
    private readonly CombatText terms;

    internal DeckKeywordCatalog(CombatText terms)
    {
        this.terms = terms;
        foreach (var id in terms.KeywordIds.Concat(new[] { "test.revelation", "effect.Fire", "test.turnStart", "test.clownAct" }))
        {
            var entry = new DeckKeyword(id, terms);
            entries.Add(id, entry);
            spellings[entry.Name] = entry;
        }
        // 中文描述沿用不同的动词和地形名称，仍然指向同一项规则。
        spellings["点燃"] = spellings["火焰"] = entries["effect.Fire"];
        spellings["启示点"] = entries["test.revelation"];
        // 优先匹配「可启示」再匹配「启示」。只匹配原始正文一次，不重复处理插入的标签。
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var literals = spellings.Keys.Where(s => !string.IsNullOrWhiteSpace(s))
            .OrderByDescending(s => s.Length).Select(Regex.Escape);
        pattern = new Regex(string.Join("|", literals), options);

        // 牌名优先于其中的关键词，如「纸牌飞刀·轻」不能拆成「纸牌飞刀」和「·轻」。
        var names = terms.CardNames.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()
            .OrderByDescending(n => n.Length).Select(CardLiteral);
        string titles = string.Join("|", names);
        archivePattern = titles.Length == 0 ? pattern : new Regex("(?<card>" + titles + ")|" + pattern, options);
    }

    private string CardLiteral(string name)
    {
        string literal = Regex.Escape(name);
        // 「占卜」既是法术名也是标签。只有明确引用牌名时才着色，避免误判占卜家、占卜失败等。
        if (spellings.ContainsKey(name) || name == terms.Text("archive.divination"))
            return "(?<=[「『《“‘\"'])" + literal + "(?=[」』》”’\"'])";
        // 英文牌名按单词识别（Guard 不匹配 Guardian），中文牌名可以紧跟数量。
        return name[0] <= 127 ? "(?<![a-z0-9_])" + literal + "(?![a-z0-9_])" : literal;
    }

    internal DeckKeyword this[string id] => entries[id];

    // 英文中「启示」和「可启示」同名。优先以这张牌实际绑定的机制判定。
    private DeckKeyword Resolve(string word, IReadOnlyList<DeckKeyword> keywords) =>
        keywords.FirstOrDefault(k => string.Equals(k.Name, word, StringComparison.OrdinalIgnoreCase)) ?? spellings[word];

    internal string Format(string description, IReadOnlyList<DeckKeyword> keywords, bool hover = false) =>
        pattern.Replace(description, match =>
        {
            if (!keywords.Contains(Resolve(match.Value, keywords))) return match.Value;
            return hover ? DeckKeyword.Highlight(match.Value) : Bold(match.Value);
        });

    private const string CardStart = "<nobr><link=card><b><color=#FFFFFF>";
    private const string CardEnd = "</color></b></link></nobr>";

    internal static string ForLegacyFont(string value) =>
        value.Replace(CardStart, "<b><color=#171E3A>").Replace(CardEnd, "</color></b>");

    internal string FormatArchive(string description, IReadOnlyList<DeckKeyword> keywords, string ownName) =>
        archivePattern.Replace(description, match =>
        {
            string word = match.Value;
            if (match.Groups["card"].Success)
                return string.Equals(word, ownName, StringComparison.OrdinalIgnoreCase)
                    ? word : CardStart + word + CardEnd;
            return keywords.Contains(Resolve(word, keywords)) ? Bold(word) : word;
        });

    // 只在本体效果中识别扩展词条，避免把目标名、当前状态和衍生物的规则当作固有能力。
    internal List<DeckKeyword> ForCard(CardDefinition card, UnitState source, IEnumerable<string> paragraphs,
        IEnumerable<DeckKeyword> traits) =>
        Collect(traits, MechanicIds(card, source).Concat(AbilityIds(card.Abilities)), paragraphs);

    // 选择页按单项候选收集词条，避免同一序列的其他候选把无关的关键词带进来。
    internal List<DeckKeyword> ForAbility(AbilityDefinition ability, string description) =>
        Collect(new[] { entries[CombatText.TriggerKeyword(ability.Trigger)] },
            AbilityIds(new[] { ability }), new[] { description });

    private List<DeckKeyword> Collect(IEnumerable<DeckKeyword> traits, IEnumerable<string> mechanics,
        IEnumerable<string> paragraphs)
    {
        var result = traits.Concat(mechanics.Select(id => entries[id])).Distinct().ToList();
        foreach (var body in paragraphs)
        {
            if (string.IsNullOrEmpty(body)) continue;
            foreach (Match match in archivePattern.Matches(body))
            {
                if (match.Groups["card"].Success) continue;
                var entry = Resolve(match.Value, result);
                // 仅提到回合开始不代表该单位有对应的触发器。
                if (entry.Id != "test.turnStart" && !result.Contains(entry)) result.Add(entry);
            }
        }
        return result;
    }

    // 项目使用线性色彩空间，深红墨色在亮羊皮纸上也要有足够的对比度。
    private static string Bold(string word) => "<b><color=#460706>" + word + "</color></b>";

    private static IEnumerable<string> MechanicIds(CardDefinition card, UnitState source = null)
    {
        if (source?.HasShield == true) yield return "keyword.Shield";
        if (source?.IsStealthed == true) yield return "keyword.Stealth";
        if (source?.TemporaryMovement > 0) yield return "keyword.TemporaryMovement";
        if (source?.IsClown == true) yield return "test.clownAct";
        if (card.IsKnife) yield return "keyword.Knife";
        if (card.IsToken) yield return "keyword.Token";
        if (card.Evanescent) yield return "keyword.Evanescent";
        if (card is UnitDefinition unit)
        {
            if (unit.ChargeRules.Count > 0) yield return "keyword.Charge";
            if (unit.ChargeRules.Any(rule => rule.Trigger == ChargeTrigger.PreciseKill))
                yield return "keyword.Precision";
        }
    }

    private static IEnumerable<string> AbilityIds(IEnumerable<AbilityDefinition> abilities)
    {
        foreach (var ability in abilities)
        {
            // 触发关键词取自实际展示的能力，法术内部的启封结算不计入。
            if (ability.ChargeCost > 0) yield return "keyword.Charge";
            if (ability.IsScry) yield return "keyword.Cooldown";
            if (ability.Revelation != RevelationEffect.None) yield return "keyword.Revelation";
            foreach (var effect in ability.Effects)
            {
                if (effect.Keyword != UnitKeyword.None)
                    yield return "keyword." + effect.Keyword;
                string key = effect.Type switch
                {
                    EffectType.PreciseDraw or EffectType.PreciseReturn or EffectType.ReplayOnPrecision => "keyword.Precision",
                    EffectType.RetreatStealth or EffectType.Stealth => "keyword.Stealth",
                    EffectType.TemporaryMovement or EffectType.PredictHarm => "keyword.TemporaryMovement",
                    EffectType.StepAttack => "keyword.TemporaryAttack",
                    EffectType.Shield or EffectType.TemporaryGold or EffectType.Discover => "keyword." + effect.Type,
                    EffectType.ReadHand => "keyword.Seal",
                    EffectType.Dream => "keyword.Counter",
                    EffectType.CrisisSense or EffectType.EnsureCrisis or EffectType.ReduceCrisisCooldown => "keyword.Cooldown",
                    EffectType.GainRevelation => "test.revelation",
                    EffectType.Fire => "effect.Fire",
                    EffectType.ConjureKnives => "keyword.Knife",
                    _ => null
                };
                if (key != null) yield return key;
            }
        }
    }
}
