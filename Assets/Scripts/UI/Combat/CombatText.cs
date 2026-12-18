using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

internal class CombatText
{
    private readonly Dictionary<string, string> translations = new();
    internal string EffectSeparator { get; }
    private readonly StringTable[] localizedTables;
    private readonly Dictionary<string, CardData_SO> cards = new();
    private DeckKeywordCatalog archiveKeywords;
    internal DeckKeywordCatalog ArchiveKeywords => archiveKeywords ??= new DeckKeywordCatalog(this);
    internal IEnumerable<string> CardNames => cards.Keys.Select(id => Text("test." + id));
    internal CardData_SO CardAsset(CardDefinition card) => cards.TryGetValue(card.CardId, out var asset) ? asset : null;
    internal IEnumerable<CardData_SO> KnifeTokens
    {
        get
        {
            if (cards.TryGetValue("lightKnife", out var light)) yield return light;
            if (cards.TryGetValue("heavyKnife", out var heavy)) yield return heavy;
        }
    }
    private readonly SequenceData_SO[] sequences = new SequenceData_SO[2];

    private readonly string[] heroNames = new string[2];
    private readonly string[] advancedNames = new string[2];

    public CombatText(bool english, StringTable[] tables, CombatSetup_SO setup)
    {
        EffectSeparator = english ? ": " : "：";
        localizedTables = tables.Where(t => t.LocaleIdentifier.Code == (english ? "en" : "zh-Hans")).ToArray();
        foreach (var table in localizedTables)
        foreach (var entry in table.Values)
            translations.Add(entry.Key, entry.Value);

        foreach (var card in setup.cards ?? Array.Empty<CardData_SO>())
            RegisterCard(card);
        for (int i = 0; i < heroNames.Length; i++)
        {
            var sequence = (i == 0 ? setup.p1Hero : setup.p2Hero).sequence;
            sequences[i] = sequence;
            heroNames[i] = sequence ? Resolve(sequence.SequenceName) : Text("test.hero");
            if (sequence && sequence.NextSequence)
                advancedNames[i] = Resolve(sequence.NextSequence.SequenceName);
            if (!sequence) continue;
            RegisterEffects(sequence.Candidates);
            foreach (var next in sequence.Promotions()) RegisterEffects(next.Candidates);
        }
    }

    // 在建立档案词典前登记衍生牌的本地化名称，即便它们不在对战卡池中。
    private void RegisterCard(CardData_SO card)
    {
        if (!card || cards.TryGetValue(card.CardId, out var existing) && existing == card)
            return;
        cards.Add(card.CardId, card);
        translations["test." + card.CardId] = Resolve(card.CardName);
        if (card is UnitCardData_SO unit)
            foreach (var keyword in unit.Keywords)
                Register(keyword);
        RegisterEffects(card.CardAbilities);
        foreach (var child in card.Derivatives)
            if (child && !string.IsNullOrWhiteSpace(child.CardId) && !cards.ContainsKey(child.CardId))
                RegisterCard(child);
    }

    // 即使牌组里没有自带关键词的单位，赋予或移除它的能力也能提供说明。
    private void RegisterEffects(IReadOnlyList<CardAbilityEntry> abilities)
    {
        foreach (var entry in abilities)
        {
            foreach (var binding in entry.Effects)
                if (binding.Effect is KeywordEffectData_SO effect)
                    Register(effect.Keyword);
            foreach (var child in entry.Derivatives)
                if (child && !string.IsNullOrWhiteSpace(child.CardId) && !cards.ContainsKey(child.CardId))
                    RegisterCard(child);
        }
    }

    private void Register(UnitKeywordData_SO asset)
    {
        string key = "keyword." + asset.Keyword;
        translations[key] = Resolve(asset.KeywordName);
        translations[key + ".desc"] = Resolve(asset.Description);
    }

    // 描述按资产上实际引用的表和键读取。只在打开详情或能力选择时解析，允许编辑器改字后重新查看。
    private string Resolve(LocalizedString text)
    {
        if (text == null || text.IsEmpty)
            return null;
        var reference = text.TableEntryReference;
        var terms = localizedTables.FirstOrDefault(t => text.TableReference.TableCollectionNameGuid != Guid.Empty
            ? t.SharedData.TableCollectionNameGuid == text.TableReference.TableCollectionNameGuid
            : t.SharedData.TableCollectionName == text.TableReference.TableCollectionName);
        var entry = reference.KeyId == 0 ? terms?.GetEntry(reference.Key) : terms?.GetEntry(reference.KeyId);
        return entry?.Value ?? throw new ArgumentException($"无法读取本地化文本 {reference}");
    }

    internal string CardDescription(CardDefinition card) => Resolve(CardAsset(card)?.Description);
    internal string SequenceName(SequenceData_SO sequence) => Resolve(sequence.SequenceName);

    // 不同卡牌可共用模板和条目 ID。两位英雄也可以选择不同的序列。
    internal CardAbilityEntry AbilityBinding(CardDefinition card, AbilityDefinition entry, UnitState source)
    {
        IReadOnlyList<CardAbilityEntry> entries = null;
        if (source != null && source.IsHero)
            entries = sequences[source.OwnerId]?.Candidates;
        else if (cards.TryGetValue(card.CardId, out var asset))
            entries = asset.CardAbilities;
        var binding = entries?.FirstOrDefault(a => a.EntryId == entry.EntryId);
        if (binding == null && source?.IsHero == true)
            binding = sequences[source.OwnerId]?.NextSequence?.Candidates.FirstOrDefault(a => a.EntryId == entry.EntryId);
        return binding;
    }

    internal (string text, string success, string failure) Description(CardDefinition card,
        AbilityDefinition entry, UnitState source = null) => AbilityDescription(AbilityBinding(card, entry, source), entry);

    internal (string text, string success, string failure) AbilityDescription(CardAbilityEntry binding, AbilityDefinition entry)
    {
        var text = Resolve(binding?.Description) ?? Resolve(binding?.Template.Description) ?? Effects(entry);
        if (entry.Trigger is AbilityTrigger.Passive or AbilityTrigger.Fulfillment)
            text = text.Replace("{0}", entry.Effects[0].Amount.ToString());
        return (text, Resolve(binding?.SuccessDescription), Resolve(binding?.FailureDescription));
    }

    internal string HeroName(int owner, SequenceRank rank) =>
        rank == SequenceRank.Sequence8 ? advancedNames[owner] ?? heroNames[owner] : heroNames[owner];

    // 同屏换手时按新视角重新描述历史事件，联网时始终按本机座位。
    internal int ViewerId { get; set; }
    internal string OwnerName(int owner) => Text(owner == UnitState.NeutralOwnerId
        ? "test.neutral" : owner == ViewerId ? "test.ownSide" : "test.enemySide");
    internal static string TagKey(int owner, int viewer) => owner == viewer ? "test.ownTag" : "test.enemyTag";

    internal string UnitName(UnitState unit) => unit.HeroSequence is SequenceRank rank
        ? HeroName(unit.OwnerId, rank) : Text("test." + unit.Card.CardId);

    internal string Text(string key) => translations.TryGetValue(key, out var value) ? value : "[" + key + "]";

    // 触发时机是结算细节。只有明确定义的关键词才单独展示，其余自动效果一律归为被动。
    internal static string TriggerKeyword(AbilityTrigger trigger) => trigger switch
    {
        AbilityTrigger.Unseal or AbilityTrigger.Echoes or AbilityTrigger.Activate or
        AbilityTrigger.Fulfillment => "cardAbility." + trigger,
        AbilityTrigger.TurnStart => "test.turnStart",
        _ => "cardAbility.Passive"
    };

    // 用语言表的稳定键作档案索引，改名或切换语言不会改变关键词身份。
    internal IEnumerable<string> KeywordIds => translations.Keys.Where(key =>
        (key.StartsWith("keyword.", StringComparison.Ordinal) || key.StartsWith("cardAbility.", StringComparison.Ordinal)) &&
        translations.ContainsKey(key + ".desc"));

    public string Result(int winnerId) => winnerId < 0 ? Text("test.draw") :
        string.Format(Text("test.victory"), OwnerName(winnerId));

    public string ResultReason(int winnerId) => winnerId < 0 ? Text("test.bothFell") :
        string.Format(Text("test.heroFell"), OwnerName(1 - winnerId));

    public string Cost(ResourceCost cost, int charges = 0)
    {
        var parts = new List<string>();
        if (cost.Gold > 0)
            parts.Add(cost.Gold + " " + Text("test.gold"));
        if (cost.Spirituality > 0)
            parts.Add(cost.Spirituality + " " + Text("test.spirit"));
        if (charges > 0)
            parts.Add(charges + " " + Text("keyword.Charge"));
        return parts.Count == 0 ? Text("test.free") : string.Join(" + ", parts);
    }

    internal string ChargeBalance(UnitState unit) => Text("keyword.Charge") + "  " + unit.Charges +
        (unit.Definition.ChargeLimit > 0 ? "/" + unit.Definition.ChargeLimit : "");

    public string AbilityName(AbilityDefinition entry, bool namedPassive = true) => entry.Trigger switch
    {
        AbilityTrigger.Activate or AbilityTrigger.Advance => Text("test." + entry.EntryId),
        AbilityTrigger.Passive when namedPassive => Text("test." + entry.EntryId),
        _ => Text(TriggerKeyword(entry.Trigger))
    };

    internal string ScryTime(int turns) => string.Format(Text("test.scryCooldown"), turns);

    internal string RevelationStatus(bool used) =>
        Text(used ? "test.revelationUsed" : "test.revelationUnused");

    // 以当时实际使用的卡牌或能力为准。同一英雄的其他能力可能不支持启示。
    internal string RevelationStatus(BattleEvent fact, CardDefinition card)
    {
        if (fact.Kind is not (BattleEventType.Played or BattleEventType.Activated))
            return null;
        bool eligible = card.Abilities.Any(a => a.Revelation != RevelationEffect.None &&
            (fact.Kind == BattleEventType.Played ? a.Trigger == AbilityTrigger.Unseal : a.EntryId == fact.EntryId));
        return eligible ? RevelationStatus(fact.UsedRevelation) : null;
    }

    internal string ScryRates(AbilityDefinition entry)
    {
        var effect = entry.Effects[0];
        if (entry.IsDream)
            return string.Format(Text("test.dreamDelay"), effect.SuccessCooldown);
        return string.Format(Text("test.cooldownPair"), effect.SuccessCooldown, effect.FailureCooldown);
    }

    public string Targets(AbilityDefinition entry) => string.Join(" → ", entry.Targets.Select(target => target switch
    {
        AbilityTargetType.Hero => Text("test.hero"),
        AbilityTargetType.Self => Text("test.self"),
        AbilityTargetType.Ally => Text("test.allyTarget"),
        AbilityTargetType.Enemy => Text("test.enemyTarget"),
        AbilityTargetType.EnemyCharacter => Text("test.enemyCharacterTarget"),
        AbilityTargetType.AllEnemies => Text("test.allEnemies"),
        AbilityTargetType.Cell => Text("test.cellTarget"),
        AbilityTargetType.Owner => Text("test.owner"),
        AbilityTargetType.FirstAlly => Text("test.first"),
        _ => target.ToString()
    }));

    private string StatusName(string id) => translations.TryGetValue("test." + id, out var value) ? value : id;
    internal string StealthTime(int turns) => turns > 0
        ? string.Format(Text("test.stealthTurns"), turns)
        : Text("test.stealthPermanent");

    public string Status(UnitStatus status)
    {
        var effect = status.Effect;
        string name = StatusName(effect.StatusId);
        string duration = status.RemainingTurns == 0 ? "#" + status.SourceId + "  " + Text("test.ongoing") :
            string.Format(Text(status.RemainingTurns == 1 ? "test.statusSingle" : "test.status"),
                status.SourceId, status.RemainingTurns);
        return name + "  " + Modifiers(effect.Modifiers) + "   ·   " + duration;
    }

    private string Modifiers(UnitStatModifiers modifiers)
    {
        var parts = new List<string>();
        void Add(string key, int amount)
        {
            if (amount != 0)
                parts.Add(Text(key) + " " + amount.ToString("+0;-0"));
        }
        Add("board.attack", modifiers.Attack);
        Add("test.hp", modifiers.MaxHealth);
        Add("test.moves", modifiers.MovesPerTurn);
        Add("test.attacks", modifiers.AttacksPerTurn);
        Add("test.steps", modifiers.MovementRange);
        Add("test.range", modifiers.AbilityRange);
        return string.Join(" · ", parts);
    }

    private string Effect(EffectDefinition effect)
    {
        switch (effect.Type)
        {
            case EffectType.Damage: return Text("effect.Damage") + " " + effect.Amount;
            case EffectType.Fire: return Text("effect.Fire") + "  " + effect.Amount + " × " + effect.Duration;
            case EffectType.Draw: return Text("effect.Draw") + " " + effect.Amount;
            case EffectType.TemporaryGold: return Text("effect.TemporaryGold") + " +" + effect.Amount;
            case EffectType.GainRevelation: return Text("effect.GainRevelation") + " +" + effect.Amount;
            case EffectType.GrantKeyword:
            case EffectType.RemoveKeyword:
                return string.Format(Text("effect." + effect.Type), Text("keyword." + effect.Keyword));
            case EffectType.Discover:
            case EffectType.ProtectDivination:
            case EffectType.PredictHarm:
            case EffectType.PredictGold: return Text("effect." + effect.Type);
            case EffectType.Scry: return string.Format(Text("effect.Scry"), effect.Amount);
            case EffectType.Dream: return Text("effect.Dream");
            case EffectType.CrisisSense: return Text("effect.CrisisSense");
            case EffectType.ReadHand: return Text("effect.ReadHand");
            case EffectType.Shield: return Text("effect.Shield");
            case EffectType.Stealth: return effect.Duration > 0
                ? Text("effect.Stealth") + " " + effect.Duration + " " + Text("test.duration")
                : Text("test.stealthPermanent");
            case EffectType.Heal: return Text("test.heal") + " " + effect.Amount;
            case EffectType.Armor: return Text("effect.Armor") + " +" + effect.Amount;
            case EffectType.RemoveArmor: return Text("test.remove") + " " + effect.Amount;
            case EffectType.Cleanse: return Text("test.cleanseEffect");
            case EffectType.AddStatus:
                return Modifiers(effect.Modifiers) + " / " + (effect.Duration == 0 ?
                    Text("test.ongoing") : effect.Duration + " " + Text("test.duration"));
            default: return Text("test.modify");
        }
    }

    public string Effects(AbilityDefinition entry) => string.Join(" · ", entry.Effects.Select(Effect));

    public static string Location(int cell) => $"({cell / BoardState.Columns}, {cell % BoardState.Columns})";

    public string TargetLocation(int cell) => BoardState.IsReserve(cell)
        ? $"{OwnerName(BoardState.ReserveOwner(cell))} {Text("board.reserve")} {cell % BoardState.Columns}"
        : Location(cell);

    // 只说明实际获得护甲或移动力的角色，永不展示未命中的预言目标。
    internal string HarmOutcome(BattleEvent fact, BattleRules battle)
    {
        bool hit = fact.Kind == BattleEventType.HarmCorrect;
        if (!hit && fact.Amount == 0)
            return Text("test.failureProtected");
        var unit = battle.GetUnit(fact.TargetId);
        string recipient = unit == null ? "" : OwnerName(unit.OwnerId) + " " + UnitName(unit) +
            (unit.IsHero ? "" : " #" + unit.Id);
        string key = hit ? "test.harmHit" : fact.EntryId == "expired" ? "test.harmExpired" : "test.harmMiss";
        return string.Format(Text(key), recipient, hit ? fact.Armor : fact.Amount);
    }

    public string Describe(BattleRules battle, BattleEvent fact)
    {
        string name = Text("log." + fact.Kind);
        if (fact.Kind == BattleEventType.Added)
            name += " " + StatusName(fact.EntryId);
        if (fact.Kind is BattleEventType.KeywordGranted or BattleEventType.KeywordRemoved)
            name = string.Format(name, Text("keyword." + fact.EntryId));
        string Actor(int id) => battle.GetUnit(id) is { IsHero: true } unit ?
            OwnerName(unit.OwnerId) + " " + UnitName(unit) : "#" + id;
        string source = fact.SourceId == 0 ? "" : Actor(fact.SourceId) + "  ";
        string target = fact.TargetId == 0 ? "" : "  >  " + Actor(fact.TargetId);
        string line = source + name + target;
        switch (fact.Kind)
        {
            case BattleEventType.ClownAct:
                return OwnerName(fact.PlayerId) + "   " + Text("act." + fact.EntryId) + DigestionDelta(fact.Amount);
            case BattleEventType.Vanished:
            case BattleEventType.Conjured:
            case BattleEventType.Recovered:
                return $"{OwnerName(fact.PlayerId)}   {name}   × {fact.Amount}";
            case BattleEventType.RevelationGained: return $"{OwnerName(fact.PlayerId)}   {name} +{fact.Amount}";
            case BattleEventType.DivinationProtected: return line;
            case BattleEventType.ScryStarted:
            case BattleEventType.ScryCorrect:
            case BattleEventType.ScryFailed:
                return OwnerName(fact.PlayerId) + "   " + Text("test." + fact.EntryId) + "   " + name +
                    "   ·   " + RevelationStatus(fact.UsedRevelation) + DigestionDelta(fact.Amount);
            case BattleEventType.GoldStarted:
            case BattleEventType.GoldCorrect:
            case BattleEventType.GoldFailed:
                return OwnerName(fact.PlayerId) + "   " + name + "   ·   " + RevelationStatus(fact.UsedRevelation) +
                    (fact.Gold < 0 ? "   " + Text("test.gold") + " " + fact.Gold : DigestionDelta(fact.Amount));
            case BattleEventType.HarmStarted:
            case BattleEventType.HarmCorrect:
            case BattleEventType.HarmFailed:
                return OwnerName(fact.PlayerId) + "   " + name + "   ·   " + RevelationStatus(fact.UsedRevelation) +
                    (fact.Kind == BattleEventType.HarmStarted ? "" : "   " + HarmOutcome(fact, battle)) +
                    (fact.Kind == BattleEventType.HarmCorrect ? DigestionDelta(fact.Amount) : "");
            case BattleEventType.DreamStarted:
            case BattleEventType.DreamCorrect:
            case BattleEventType.DreamFailed:
                return OwnerName(fact.PlayerId) + "   " + Text("test.dream") + "   " + name + DigestionDelta(fact.Amount);
            case BattleEventType.Evaded:
            case BattleEventType.Revealed:
                return source + name;
            case BattleEventType.Stealth:
                return line + "   " + (fact.Amount > 0 ? fact.Amount + " " + Text("test.duration") : Text("test.ongoing"));
            case BattleEventType.Fire:
                return line + "   " + Location(fact.Cell) + "   " + fact.Amount + " " + Text("test.duration");
            case BattleEventType.Advanced:
                return $"{OwnerName(fact.PlayerId)}  {name}  {HeroName(fact.PlayerId, (SequenceRank)fact.Amount)}  ·  " +
                    Text("test." + fact.EntryId) + (fact.Gold > 0 ? "   " + Text("test.gold") + " -" + fact.Gold : "");
            case BattleEventType.MaterialsSought:
                return $"{OwnerName(fact.PlayerId)}  {name}    " + Text("test.gold") + " -" + fact.Gold;
            case BattleEventType.AdvancementStarted:
                return $"{OwnerName(fact.PlayerId)}  {name}   " + Text("test." + fact.EntryId) + "   " +
                    string.Format(Text("test.scryTurns"), fact.Amount);
            case BattleEventType.GoatRefreshed:
            case BattleEventType.RoseRefreshed:
            case BattleEventType.CrystalCollected:
            case BattleEventType.RoseCollected:
                return $"{OwnerName(fact.PlayerId)}  {name}    " + Location(fact.Cell);
            case BattleEventType.Turn: return $"{OwnerName(fact.PlayerId)}   {name}   {fact.Amount}";
            case BattleEventType.TemporaryGold: return $"{OwnerName(fact.PlayerId)}   {name} +{fact.Gold}";
            case BattleEventType.Resources:
                string gold = fact.Gold > 0 ? $"   {Text("test.gold")} +{fact.Gold}" : "";
                string spirit = fact.Spirituality > 0 ? $"   {Text("test.spirit")} +{fact.Spirituality}" : "";
                return name + gold + spirit;
            case BattleEventType.Drawn:
            case BattleEventType.HandFull:
            case BattleEventType.DeckEmpty: return $"{OwnerName(fact.PlayerId)}   {name}   × {fact.Amount}";
            case BattleEventType.Fatigue:
                return $"{OwnerName(fact.PlayerId)}   {name} {fact.Fatigue}    {Text("board.health")} -{fact.Amount}";
            case BattleEventType.Countered:
            case BattleEventType.Played:
                var card = battle.GetCard(fact.SourceId).Card;
                var revelation = RevelationStatus(fact, card);
                return $"{OwnerName(fact.PlayerId)}   {name}   {Text("test." + card.CardId)}" +
                    (revelation == null ? "" : "   ·   " + revelation);
            case BattleEventType.MatchEnded: return name + "   " + Result(fact.Amount);
            case BattleEventType.Withdrawn:
            case BattleEventType.Returned:
            case BattleEventType.Moved:
            case BattleEventType.Entered: return line + "   " + Location(fact.Cell);
            case BattleEventType.Triggered:
            case BattleEventType.Activated:
                var origin = battle.GetCard(fact.SourceId);
                var entry = origin.Card.Abilities.First(a => a.EntryId == fact.EntryId);
                return line + "  " + AbilityName(entry, namedPassive: origin is UnitState { IsHero: true });
            case BattleEventType.Damage: return line + (fact.PreciseKill ? "  " + Text("keyword.Precision") : "") + "    " + Text("board.armor") + " -" + fact.Armor + "    " +
                Text("board.health") + " -" + fact.Amount;
            case BattleEventType.ShieldBroken: return line + "   " + fact.Amount;
            case BattleEventType.Heal:
            case BattleEventType.Armor: return line + "   " + fact.Amount.ToString("+0;-0;0");
            case BattleEventType.Cleansed:
            case BattleEventType.Expired: return line + "   × " + fact.Amount;
            case BattleEventType.Added: return line + "   " + fact.Amount + " " + Text("test.duration");
            default: return line;
        }

        string DigestionDelta(int amount) => amount == 0 ? "" :
            "   " + Text("test.digestionProgress") + " " + amount.ToString("+0;-0");
    }

}
