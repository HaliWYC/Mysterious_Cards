using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using UnityEngine.Localization.Tables;

internal class CombatText
{
    private readonly Dictionary<string, string> translations = new();

    public CombatText(bool english, StringTable[] tables, IReadOnlyList<CardData_SO> cards)
    {
        foreach (var table in tables)
        {
            if (table.LocaleIdentifier.Code != (english ? "en" : "zh-Hans"))
                continue;

            foreach (var entry in table.Values)
                translations.Add(entry.Key, entry.Value);
        }

        // 测试界面只切换本场景的表，避免改变编辑器的全局 Locale。
        foreach (var card in cards)
        {
            var reference = card.CardName.TableEntryReference;
            var terms = tables.First(t => t.LocaleIdentifier.Code == (english ? "en" : "zh-Hans")
                && (card.CardName.TableReference.TableCollectionNameGuid != Guid.Empty
                    ? t.SharedData.TableCollectionNameGuid == card.CardName.TableReference.TableCollectionNameGuid
                    : t.SharedData.TableCollectionName == card.CardName.TableReference.TableCollectionName));
            var entry = reference.KeyId == 0 ? terms.GetEntry(reference.Key) : terms.GetEntry(reference.KeyId);
            translations["test." + card.CardId] = entry?.Value ?? throw new ArgumentException(card.CardId);
        }
    }

    internal string Text(string key) => translations.TryGetValue(key, out var value) ? value : "[" + key + "]";

    public string Result(int winnerId) => winnerId < 0 ? Text("test.draw") :
        string.Format(Text("test.victory"), winnerId + 1);

    public string ResultReason(int winnerId) => winnerId < 0 ? Text("test.bothFell") :
        string.Format(Text("test.heroFell"), 2 - winnerId);

    public string Cost(ResourceCost cost)
    {
        var parts = new List<string>();
        if (cost.Gold > 0)
            parts.Add(cost.Gold + " " + Text("test.gold"));
        if (cost.Spirituality > 0)
            parts.Add(cost.Spirituality + " " + Text("test.spirit"));
        return parts.Count == 0 ? Text("test.free") : string.Join(" + ", parts);
    }

    public string AbilityName(AbilityDefinition entry) => entry.Trigger switch
    {
        AbilityTrigger.Activate => Text("test." + entry.EntryId),
        AbilityTrigger.TurnStart => Text("test.turnStart"),
        _ => Text("cardAbility." + entry.Trigger)
    };

    public string Targets(AbilityDefinition entry) => string.Join(" → ", entry.Targets.Select(target => target switch
    {
        AbilityTargetType.Self => Text("test.self"),
        AbilityTargetType.Ally => Text("test.allyTarget"),
        AbilityTargetType.Enemy => Text("test.enemyTarget"),
        AbilityTargetType.FirstAlly => Text("test.first"),
        _ => target.ToString()
    }));

    public string Status(UnitStatus status)
    {
        var effect = status.Effect;
        string name = translations.TryGetValue("test." + effect.StatusId, out var value) ? value : effect.StatusId;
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
        ? $"P{BoardState.ReserveOwner(cell) + 1} {Text("board.reserve")} {cell % BoardState.Columns}"
        : Location(cell);

    public string Describe(BattleRules battle, BattleEvent fact)
    {
        string name = Text("log." + fact.Kind);
        string Actor(int id) => battle.GetUnit(id) is { IsHero: true } unit ?
            "P" + (unit.OwnerId + 1) + " " + Text("test.hero") : "#" + id;
        string source = fact.SourceId == 0 ? "" : Actor(fact.SourceId) + "  ";
        string target = fact.TargetId == 0 ? "" : "  >  " + Actor(fact.TargetId);
        string line = source + name + target;
        switch (fact.Kind)
        {
            case BattleEventType.Turn: return $"P{fact.PlayerId + 1}   {name}   {fact.Amount}";
            case BattleEventType.Resources:
                string gold = fact.Gold > 0 ? $"   {Text("test.gold")} +{fact.Gold}" : "";
                string spirit = fact.Spirituality > 0 ? $"   {Text("test.spirit")} +{fact.Spirituality}" : "";
                return name + gold + spirit;
            case BattleEventType.Drawn:
            case BattleEventType.HandFull:
            case BattleEventType.DeckEmpty: return $"P{fact.PlayerId + 1}   {name}   × {fact.Amount}";
            case BattleEventType.Fatigue:
                return $"P{fact.PlayerId + 1}   {name} {fact.Fatigue}    {Text("board.health")} -{fact.Amount}";
            case BattleEventType.Played:
                return $"P{fact.PlayerId + 1}   {name}   {Text("test." + battle.GetCard(fact.SourceId).Card.CardId)}";
            case BattleEventType.MatchEnded: return name + "   " + Result(fact.Amount);
            case BattleEventType.Withdrawn:
            case BattleEventType.Returned:
            case BattleEventType.Moved:
            case BattleEventType.Entered: return line + "   " + Location(fact.Cell);
            case BattleEventType.Triggered:
            case BattleEventType.Activated:
                var entry = battle.GetCard(fact.SourceId).Card.Abilities.First(a => a.EntryId == fact.EntryId);
                return line + "  " + AbilityName(entry);
            case BattleEventType.Damage: return line + "    " + Text("board.armor") + " -" + fact.Armor + "    " +
                Text("board.health") + " -" + fact.Amount;
            case BattleEventType.Heal:
            case BattleEventType.Armor: return line + "   " + fact.Amount.ToString("+0;-0;0");
            case BattleEventType.Cleansed:
            case BattleEventType.Expired: return line + "   × " + fact.Amount;
            case BattleEventType.Added: return line + "   " + fact.Amount + " " + Text("test.duration");
            default: return line;
        }
    }

}
