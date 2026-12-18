using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

// 构筑、手牌和场上单位共用同一份效果。关键词词典只负责释义，不能代替卡牌配置的效果。
internal sealed class CardEffectText
{
    internal sealed class Skill
    {
        internal readonly string KeywordId, Body, Line;

        internal Skill(CombatText terms, AbilityTrigger trigger, string body)
        {
            KeywordId = CombatText.TriggerKeyword(trigger);
            Body = body;
            Line = terms.Text(KeywordId) + terms.EffectSeparator + body;
        }

        // 独立能力档案已用名称作标题。单位档案同时列出多项能力，才需要在行内显示名称。
        internal Skill(CombatText terms, AbilityDefinition entry, string body, UnitState source = null, string name = "")
        {
            bool active = entry.Trigger == AbilityTrigger.Activate;
            KeywordId = CombatText.TriggerKeyword(entry.Trigger);
            string keyword = terms.Text(KeywordId);
            if (name == keyword || entry.ChargeCost > 0 && name == terms.Text("keyword.Charge"))
                name = "";

            string cost = "", detail = "";
            if (active)
            {
                // 括号只标明单次消耗，战场上的共鸣余额仍单列。
                if (entry.ChargeCost > 0)
                    keyword = string.Format(terms.Text("archive.activationCharge"), keyword,
                        terms.Text("keyword.Charge"), entry.ChargeCost);
                if (entry.ChargeCost == 0 || entry.Cost.Gold > 0 || entry.Cost.Spirituality > 0)
                    cost = terms.Cost(entry.Cost);
                // 一个手选目标已在效果正文中说明，多目标保留选取顺序。
                if (entry.Targets.Count > 1 || !AbilityDefinition.IsManualTarget(entry.Targets[0]))
                    detail = terms.Targets(entry);
            }
            if (entry.Range > 0)
                detail = terms.Text("test.range") + " " + entry.Range;
            if (entry.ConjuresKnives)
                body += "\n" + terms.Text("test.throwRules");
            if (entry.Trigger == AbilityTrigger.Advance)
                detail = terms.Text("test.advancePassive");
            bool evasion = entry.Effects[0].Type == EffectType.CrisisSense;
            if (evasion || entry.IsScry)
            {
                int cooldown = source?.ScryCooldown(entry.EntryId) ?? 0;
                detail = cooldown > 0 ? terms.ScryTime(cooldown) :
                    evasion && source != null ? terms.Text("archive.ready") :
                    source?.IsDreaming != true && source?.Turn.ScryUsed == true ? terms.Text("test.scrySpent") : "";
                body += "\n" + (entry.IsScry ? terms.ScryRates(entry) :
                    string.Format(terms.Text("archive.evasionCooldown"), entry.Effects[0].SuccessCooldown));
            }
            Body = body;
            Line = keyword + terms.EffectSeparator + Join(name, cost, detail, body);
        }
    }

    internal readonly string Introduction;
    internal readonly List<Skill> Skills = new();
    internal readonly List<DeckKeyword> Traits = new();
    internal readonly List<DeckKeyword> Keywords;
    private readonly CombatText terms;
    private readonly UnitState source;
    private readonly bool spell;

    internal CardEffectText(CardDefinition card, CombatText terms, UnitState source = null, UnitState journalOwner = null)
    {
        this.terms = terms;
        this.source = source;
        spell = card is not UnitDefinition;
        var intro = terms.CardDescription(card);
        var paragraphs = new List<string> { intro };
        // 共鸣的获取由规则资产结算。直接读取同一份规则，避免为启封或精准击杀重复挂载效果。
        if (card is UnitDefinition bearer)
        {
            foreach (var rule in bearer.ChargeRules)
            {
                if (rule.Count != ChargeCount.Fixed) continue;
                if (rule.Trigger == ChargeTrigger.Deployed)
                    Skills.Add(new Skill(terms, AbilityTrigger.Unseal,
                        string.Format(terms.Text("archive.deployResonance"), rule.Amount)));
                else if (rule.Trigger == ChargeTrigger.PreciseKill)
                    Skills.Add(new Skill(terms, AbilityTrigger.Passive,
                        string.Format(terms.Text("archive.preciseResonance"), rule.Amount)));
            }
        }
        foreach (var entry in card.Abilities.OrderByDescending(a => a.Trigger == AbilityTrigger.Activate))
        {
            var (text, success, failure) = terms.Description(card, entry, source ?? journalOwner);
            // 部分单位的卡牌和能力引用同一段文字。只在对应关键词后展示一次。
            if (text == intro) paragraphs.Remove(intro);
            text = WithOutcomes(terms, text, success, failure);
            if (spell)
            {
                if (!paragraphs.Contains(text)) paragraphs.Add(text);
                continue;
            }
            string name = terms.AbilityName(entry, namedPassive: (source ?? journalOwner)?.IsHero == true);
            Skills.Add(new Skill(terms, entry, text, source, name));
        }
        Introduction = string.Join("\n", paragraphs.Where(p => !string.IsNullOrWhiteSpace(p)));
        var catalog = terms.ArchiveKeywords;
        if (card is UnitDefinition unit)
        {
            if (Introduction.Length == 0 && terms.CardAsset(card) && !unit.CanInfiltrate)
                Introduction = terms.Text(unit.ActionType == ActionType.Ranged ? "archive.backRow" : "archive.frontRow");
            foreach (UnitKeyword keyword in Enum.GetValues(typeof(UnitKeyword)))
                if (source?.HasKeyword(keyword) ?? unit.HasKeyword(keyword))
                    Traits.Add(catalog["keyword." + keyword]);
            if (unit.CanInfiltrate) Traits.Add(catalog["keyword.Infiltrate"]);
        }
        Keywords = catalog.ForCard(card, source, Skills.Select(s => s.Body).Prepend(Introduction),
            Traits.Concat(Skills.Select(s => catalog[s.KeywordId])));
    }

    internal static string WithOutcomes(CombatText terms, string text, string success, string failure)
    {
        if (!string.IsNullOrWhiteSpace(success)) text += "\n" + terms.Text("test.correct") + terms.EffectSeparator + success;
        if (!string.IsNullOrWhiteSpace(failure)) text += "\n" + terms.Text("test.incorrect") + terms.EffectSeparator + failure;
        return text;
    }

    internal IEnumerable<string> SkillBlocks() =>
        Skills.Select(skill => terms.ArchiveKeywords.Format(skill.Line, Keywords, hover: true));

    // 悬停与日志共用档案的效果文字。只有独立配置的特性需要直接读取词典。
    internal IEnumerable<string> HoverBlocks()
    {
        string Highlight(string value) => terms.ArchiveKeywords.Format(value, Keywords, hover: true);
        if (spell)
        {
            if (Introduction.Length > 0) yield return Highlight(Introduction);
            yield break;
        }
        foreach (var trait in Traits)
            if (trait.Id != "keyword.Vigil" || source?.IsStealthed != true)
                yield return trait.Summary;
        foreach (var line in SkillBlocks()) yield return line;
        if (source == null) yield break;
        if (source.Definition.ChargeRules.Count > 0 || source.Card.Abilities.Any(a => a.ChargeCost > 0))
            yield return Highlight(terms.ChargeBalance(source));
        if (source.HasShield) yield return terms.ArchiveKeywords["keyword.Shield"].Summary;
        if (source.IsStealthed)
        {
            yield return Highlight(terms.StealthTime(source.StealthTurns));
            if (source.HasKeyword(UnitKeyword.Vigil)) yield return Highlight(terms.Text("test.tauntSuppressed"));
        }
        if (source.TemporaryMovement > 0)
            yield return Highlight(string.Format(terms.Text("test.temporaryMovement"), source.TemporaryMovement));
    }

    private static string Join(params string[] parts) =>
        string.Join("  ·  ", parts.Where(s => !string.IsNullOrWhiteSpace(s)));
}
