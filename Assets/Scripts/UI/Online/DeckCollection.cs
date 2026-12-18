using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

// 卡表与收藏在打开构筑时重新读取。草稿只记玩家的选择，不缓存数值、文案或拥有量。
internal sealed class DeckCollection
{
    private const int CurrentVersion = 2;
    private const string Mode = "low";
    private const string Pathway = nameof(PathwayType.Fool);

    [Serializable]
    private sealed class SavedCollection
    {
        public int version;
        public Record[] records;
    }

    [Serializable]
    internal sealed class Record
    {
        public string id, name, mode, pathway, ability;
        public string[] sequence9, sequence8, sequence7;

        // 对战资格由当前卡表、收藏和英雄能力决定，不能信任存档中的旧结论。
        internal bool Playable { get; private set; }
        internal bool Missing { get; private set; }
        internal int Total { get; private set; }
        internal string AbilityName { get; private set; }

        internal void Evaluate(DeckCollection collection, DeckDraft validator)
        {
            int index = Array.IndexOf(collection.abilityIds, ability);
            AbilityName = index < 0 ? "能力已失效" : collection.AbilityNames[index];
            int skipped = validator.Restore(9, sequence9) + validator.Restore(8, sequence8) + validator.Restore(7, sequence7);
            Missing = skipped > 0;
            Total = validator.Total(9);
            Playable = index >= 0 && !string.IsNullOrEmpty(ability) && skipped == 0 &&
                Total == DeckDraft.Capacity(9);
        }
    }

    private readonly string key;
    private readonly RitualInventory inventory;
    private readonly string[] abilityIds;
    private string loadedJson;
    private CardManager catalog;
    internal CombatText Terms => catalog.Terms;
    internal Dictionary<string, DeckArchiveEntry> Entries => catalog.Entries;
    internal Dictionary<string, DeckDraftCard> Cards => catalog.Cards;
    internal readonly string[] AbilityNames;
    internal DeckDraft Draft { get; private set; }
    internal IReadOnlyList<Record> Records { get; private set; } = Array.Empty<Record>();
    internal string CurrentId { get; private set; }
    internal string Name { get; set; } = "";
    internal int AbilityIndex { get; set; }
    internal string AbilityId => AbilityIndex >= 0 && AbilityIndex < abilityIds.Length ? abilityIds[AbilityIndex] : null;
    internal int Skipped { get; private set; }
    internal bool ReadOnly { get; private set; }

    internal DeckCollection(CombatSetup_SO setup, CombatUI ui, string key, RitualInventory inventory)
    {
        this.key = key;
        this.inventory = inventory;
        catalog = new CardManager(setup, ui, inventory);
        abilityIds = (setup.p1Hero.entryIds ?? Array.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
        if (abilityIds.Length == 0)
            abilityIds = new[] { "" };
        AbilityNames = Array.ConvertAll(abilityIds, id => id == "" ? "无能力" : catalog.Terms.Text("test." + id));
        Draft = catalog.CreateDraft(PathwayType.Fool);
        Load();
    }

    internal int AffectedDecks(DeckDraftCard card) => Records.Count(record =>
        record.sequence9.Concat(record.sequence8).Concat(record.sequence7).Count(id => id == card.Id) >= card.Owned);

    // 刷新编辑中的数量和所有已保存套牌的资格，原套牌清单仍只在手动保存时写入。
    internal int RefreshOwnership()
    {
        int removed = 0;
        foreach (var card in Cards.Values)
        {
            int count = inventory.Count(card.Id);
            if (count != card.Owned) removed += Draft.UpdateOwned(card.Id, count);
        }
        EvaluateRecords(Records);
        return removed;
    }

    // 用尚未保存的选择重建编辑中的套牌。独立重算原记录的对战资格，直到玩家保存才写入存档。
    internal bool RefreshRarities()
    {
        var refreshed = catalog.RefreshRarities();
        if (refreshed == catalog) return false;
        var draft = refreshed.CreateDraft(PathwayType.Fool);
        Skipped = draft.Restore(9, Draft.Export(9)) + draft.Restore(8, Draft.Export(8))
            + draft.Restore(7, Draft.Export(7));
        catalog = refreshed;
        Draft = draft;
        EvaluateRecords(Records);
        return true;
    }

    private void EvaluateRecords(IReadOnlyList<Record> records)
    {
        if (records.Count == 0) return;
        var validator = catalog.CreateDraft(PathwayType.Fool);
        foreach (var record in records) record.Evaluate(this, validator);
    }

    private string ReadJson() => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;

    private void Load()
    {
        try
        {
            loadedJson = ReadJson();
            if (loadedJson == null) return;
            var saved = JsonUtility.FromJson<SavedCollection>(loadedJson);
            if (saved?.version == 1)
            {
                // 旧草稿只在内存中转换，直到用户明确保存或删除。新建另一套时也保留旧记录。
                var legacy = JsonUtility.FromJson<Record>(loadedJson);
                legacy.id = "legacy";
                legacy.mode = Mode;
                legacy.pathway = Pathway;
                legacy.name = DefaultName(Array.IndexOf(abilityIds, legacy.ability));
                saved.records = new[] { legacy };
            }
            else if (saved?.version != CurrentVersion)
            {
                ReadOnly = true;
                return;
            }

            var ids = new HashSet<string>();
            if (saved.records == null || saved.records.Any(r => r == null || string.IsNullOrWhiteSpace(r.id) ||
                !ids.Add(r.id) || string.IsNullOrWhiteSpace(r.name) || r.mode != Mode || r.pathway != Pathway ||
                r.ability == null || r.sequence9 == null || r.sequence8 == null || r.sequence7 == null))
            {
                ReadOnly = true;
                return;
            }

            EvaluateRecords(saved.records);
            Records = saved.records;
        }
        catch (Exception error) when (error is ArgumentException or PlayerPrefsException or UnityException)
        {
            ReadOnly = true;
            Debug.LogWarning("读取套牌草稿失败，已保留原存档。" + error.Message);
        }
    }

    private string DefaultName(int index) => "占卜家·" + (index < 0 ? "能力已失效" : AbilityNames[index]);

    private string UniqueName(string name)
    {
        string stem = string.IsNullOrWhiteSpace(name) ? DefaultName(AbilityIndex) : name.Trim();
        string candidate = stem;
        int suffix = 2;
        while (Records.Any(r => r.id != CurrentId && string.Equals(candidate, r.name, StringComparison.OrdinalIgnoreCase)))
            candidate = stem + " " + suffix++;
        return candidate;
    }

    internal void EndEdit()
    {
        CurrentId = null;
        AbilityIndex = -1;
        Name = "";
        Restore(null);
    }

    internal void New(int abilityIndex)
    {
        CurrentId = null;
        AbilityIndex = abilityIndex >= 0 && abilityIndex < abilityIds.Length ? abilityIndex : 0;
        Name = UniqueName("");
        Restore(null);
    }

    internal bool Edit(string id)
    {
        var record = Records.FirstOrDefault(r => r.id == id);
        if (record == null) return false;
        CurrentId = record.id;
        AbilityIndex = Math.Max(0, Array.IndexOf(abilityIds, record.ability));
        Name = record.name;
        Restore(record);
        return true;
    }

    private void Restore(Record record)
    {
        Skipped = Draft.Restore(9, record?.sequence9) + Draft.Restore(8, record?.sequence8)
            + Draft.Restore(7, record?.sequence7);
    }

    internal bool Save()
    {
        if (ReadOnly || AbilityId == null) return false;
        var record = new Record
        {
            id = CurrentId ?? Guid.NewGuid().ToString("N"),
            name = UniqueName(Name),
            mode = Mode,
            pathway = Pathway,
            ability = AbilityId,
            sequence9 = Draft.Export(9),
            sequence8 = Draft.Export(8),
            sequence7 = Draft.Export(7)
        };
        record.Evaluate(this, catalog.CreateDraft(PathwayType.Fool));
        var next = Records.ToList();
        if (CurrentId == null) next.Add(record);
        else
        {
            int index = next.FindIndex(r => r.id == CurrentId);
            if (index < 0) return false;
            next[index] = record;
        }
        if (!Commit(next.ToArray())) return false;
        CurrentId = record.id;
        Name = record.name;
        Skipped = 0;
        return true;
    }

    internal bool Delete(string id)
    {
        if (ReadOnly || !Records.Any(r => r.id == id)) return false;
        if (!Commit(Records.Where(r => r.id != id).ToArray())) return false;
        if (CurrentId == id) New(0);
        return true;
    }

    private bool Commit(Record[] records)
    {
        try
        {
            // 防止旧界面覆盖另一个实例刚保存的记录，或将新版本数据降级。
            if (ReadJson() != loadedJson)
            {
                ReadOnly = true;
                return false;
            }
            var json = JsonUtility.ToJson(new SavedCollection { version = CurrentVersion, records = records });
            PlayerPrefs.SetString(key, json);
            PlayerPrefs.Save();
            loadedJson = json;
            Records = records;
            return true;
        }
        catch (Exception error) when (error is ArgumentException or PlayerPrefsException or UnityException)
        {
            Debug.LogWarning("保存套牌草稿失败。" + error.Message);
            return false;
        }
    }
}
