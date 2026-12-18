using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Newtonsoft.Json;
using UnityEngine;
using Random = System.Random;

// 祈祷、编纂和拆解共用本机收藏。套牌、卡牌模板与试玩资格都不产生可拆解副本。
internal sealed class RitualInventory
{
    internal const int Price = 100;
    private const int RewardCount = 5;
    private static readonly int[] Weights = { 50, 30, 14, 4, 2 }; // 按 CardRarity 从 4 级到 0 级
    private static readonly int[] Costs = { 40, 100, 240, 600, 1600 };
    private static readonly int[] Returns = { 15, 30, 80, 150, 400 };
    internal static int Weight(CardRarity grade) => Weights[(int)grade];
    internal static int CraftCost(CardRarity grade) => Costs[(int)grade];
    internal static int DismantleValue(CardRarity grade) => Returns[(int)grade];

    [JsonObject(ItemRequired = Required.Always)]
    private sealed class Ledger
    {
        public int version = 2;
        public int coins, candles, prayers, lastZero;
        public bool skip;
        public Dictionary<string, int> owned = new();
        public string[] results = Array.Empty<string>();

        // 旧档只有祈祷发放的卡，编纂/拆解后还需要校验净增减量。拆至 0 后仍保留首获历史。
        [JsonProperty(Required = Required.Default)] public int manuscripts = -1;
        [JsonProperty(Required = Required.Default)] public int changes = int.MinValue;
        [JsonProperty(Required = Required.Default)] public HashSet<string> dismantled;
        [JsonIgnore] public long Total => (long)prayers * RewardCount + changes;

        public void StartTrading(int initial)
        {
            version = 2;
            manuscripts = Math.Max(0,initial);
            changes = 0;
            dismantled = new HashSet<string>();
        }

        public bool Valid(int initial)
        {
            if (version == 1 && manuscripts == -1 && changes == int.MinValue && dismantled == null)
                StartTrading(initial);
            return version == 2 && coins >= 0 && candles >= 0 && manuscripts >= 0 &&
                changes != int.MinValue && Total <= int.MaxValue &&
                dismantled != null && !dismantled.Any(string.IsNullOrWhiteSpace) &&
                prayers >= 0 && prayers <= int.MaxValue / RewardCount &&
                lastZero >= 0 && lastZero <= prayers && (prayers > 0 || !skip) &&
                owned != null && owned.All(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value > 0) &&
                owned.Values.Sum(n => (long)n) == Total &&
                results != null && (results.Length == 0 || prayers > 0 && results.Length == RewardCount) &&
                results.GroupBy(id => id).All(g => g.Key != null && owned.TryGetValue(g.Key, out int n) && n >= g.Count());
        }

        // 提交前只改副本。变动收藏时复制字典和历史，祈祷结果数组始终整体替换。
        public Ledger Copy(bool collection = false)
        {
            var copy = (Ledger)MemberwiseClone();
            if (collection)
            {
                copy.owned = new Dictionary<string,int>(owned);
                copy.dismantled = new HashSet<string>(dismantled);
            }
            return copy;
        }

        public bool Remove(DeckDraftCard card, int amount)
        {
            long balance = manuscripts + (long)amount * DismantleValue(card.Rarity);
            if (balance > int.MaxValue || amount <= 0 ||
                !owned.TryGetValue(card.Id, out int count) || amount > count) return false;
            if (amount == count) owned.Remove(card.Id);
            else owned[card.Id] = count-amount;
            dismantled.Add(card.Id);
            changes -= amount;
            manuscripts = (int)balance;
            return true;
        }
    }

    private readonly string key;
    private readonly Random random;
    private string loaded;
    private Ledger state;
    internal int Coins => state.coins;
    internal int Manuscripts => state.manuscripts;
    internal int Candles => state.candles;
    internal int Prayers => state.prayers;
    internal int UntilZero => Math.Max(1, (state.lastZero == 0 ? 10 : 40) - (Prayers - state.lastZero));
    internal bool Skip => state.skip;
    internal bool ReadOnly { get; private set; }
    internal string[] Results => state.results;
    internal int Count(string id) => id != null && state.owned.TryGetValue(id, out int n) ? n : 0;

    // 由本次结果与累计数量还原首获标记，重启后仍一致。同包重名只标记第一张。
    internal bool IsNew(int index)
    {
        if (index < 0 || index >= Results.Length) return false;
        string id = Results[index];
        if (state.dismantled.Contains(id) || Array.IndexOf(Results, id) != index) return false;
        int copies = 0;
        foreach (string item in Results)
            if (item == id) copies++;
        return copies == Count(id);
    }

    internal RitualInventory(string key, int startCoins, int startManuscripts = 0)
        : this(key, startCoins, new Random(), startManuscripts) { }

    internal RitualInventory(string key, int startCoins, Random random, int startManuscripts = 0)
    {
        this.key = key;
        this.random = random;
        state = new Ledger { coins = Math.Max(0, startCoins) };
        state.StartTrading(startManuscripts);
        try
        {
            loaded = Read();
            if (loaded == null) return;
            var saved = JsonConvert.DeserializeObject<Ledger>(loaded);
            if (saved == null || !saved.Valid(startManuscripts)) ReadOnly = true;
            else state = saved;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or PlayerPrefsException or UnityException)
        {
            ReadOnly = true;
            Debug.LogWarning("祈祷存档无法读取，已保留原记录。" + ex.Message);
        }
    }

    private string Read() => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;

    private bool Commit(Ledger next)
    {
        if (ReadOnly) return false;
        try
        {
            // 旧界面不能覆盖另一个实例已经完成的购买或祈祷。
            if (Read() != loaded)
            {
                ReadOnly = true;
                return false;
            }
            string json = JsonConvert.SerializeObject(next);
            PlayerPrefs.SetString(key, json);
            PlayerPrefs.Save();
            loaded = json;
            state = next;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or PlayerPrefsException or UnityException)
        {
            ReadOnly = true;
            Debug.LogWarning("祈祷存档写入失败，请重新载入。" + ex.Message);
            return false;
        }
    }

    internal bool Buy(int amount)
    {
        if (amount <= 0 || amount > Coins / Price || amount > int.MaxValue - Candles) return false;
        var next = state.Copy();
        next.coins -= amount * Price;
        next.candles += amount;
        return Commit(next);
    }

    // 已发放但尚未关闭的一批祈祷须先看完，避免从编纂和拆解提示提前得知卡背内容。
    internal bool CanTrade => !ReadOnly && Results.Length == 0;

    internal bool Craft(DeckDraftCard card)
    {
        if (!CanTrade || card == null || state.Total >= int.MaxValue) return false;
        int count = Count(card.Id);
        int cost = CraftCost(card.Rarity);
        if (count >= card.Limit || Manuscripts < cost) return false;
        var next = state.Copy(collection:true);
        next.owned[card.Id] = count+1;
        next.changes++;
        next.manuscripts -= cost;
        return Commit(next);
    }

    internal bool Dismantle(DeckDraftCard card)
    {
        if (!CanTrade || card == null || Count(card.Id) == 0) return false;
        var next = state.Copy(collection:true);
        return next.Remove(card,1) && Commit(next);
    }

    private IEnumerable<(DeckDraftCard card, int amount)> ExtraCopies(IEnumerable<DeckDraftCard> cards)
    {
        if (!CanTrade || cards == null) yield break;
        var seen = new HashSet<string>();
        foreach (var card in cards)
        {
            if (card == null || !seen.Add(card.Id)) continue;
            int excess = Count(card.Id)-card.Limit;
            if (excess > 0) yield return (card,excess);
        }
    }

    internal int[] Surplus(IEnumerable<DeckDraftCard> cards)
    {
        var totals = new int[Weights.Length];
        foreach (var (card,amount) in ExtraCopies(cards)) totals[(int)card.Rarity] += amount;
        return totals;
    }

    internal bool DismantleSurplus(IEnumerable<DeckDraftCard> cards)
    {
        if (!CanTrade) return false;
        var next = state.Copy(collection:true);
        foreach (var (card,amount) in ExtraCopies(cards))
            if (!next.Remove(card,amount)) return false;
        return next.changes != state.changes && Commit(next);
    }

    internal bool SetSkip(bool value)
    {
        if (Prayers == 0) return false;
        var next = state.Copy();
        next.skip = value;
        return Commit(next);
    }

    internal bool CloseResults()
    {
        if (Results.Length == 0) return false;
        var next = state.Copy();
        next.results = Array.Empty<string>();
        return Commit(next);
    }

    internal bool Pray(IEnumerable<DeckDraftCard> cards, bool replaceResults = false)
    {
        // 仅从赐予页主动连续祈祷时允许原子替换上一批结果，失败时保留原卡面。
        if (replaceResults ? !Skip || Results.Length == 0 : Results.Length != 0) return false;
        if (ReadOnly || Candles == 0 || cards == null ||
            Prayers >= int.MaxValue / RewardCount || state.Total > int.MaxValue-RewardCount) return false;
        var pool = cards.GroupBy(c => c.Rarity)
            .ToDictionary(g => g.Key, g => g.Select(c => c.Id).Distinct().ToList());
        int guaranteedWeight = pool.Keys.Where(g => g != CardRarity.Standard).Sum(Weight);
        if (guaranteedWeight == 0) return false;

        // 缺档的基础权重落回 4 级。整根都没出 3 级以上时，只在有牌的高档内按权重补一次。
        var common = pool.Keys.Min();
        CardRarity Roll(bool guaranteed)
        {
            int roll = random.Next(guaranteed ? guaranteedWeight : 100);
            for (int g = guaranteed ? 1 : 0; g < Weights.Length; g++)
            {
                var grade = (CardRarity)g;
                if (guaranteed && !pool.ContainsKey(grade)) continue;
                roll -= Weights[g];
                if (roll < 0) return pool.ContainsKey(grade) ? grade : common;
            }
            throw new InvalidOperationException("祈祷档案概率配置不完整。");
        }
        var grades = new CardRarity[RewardCount];
        for (int i = 0; i < grades.Length; i++) grades[i] = Roll(false);
        if (UntilZero == 1 && pool.ContainsKey(CardRarity.Grade0) && !grades.Contains(CardRarity.Grade0))
            grades[^1] = CardRarity.Grade0;
        else if (grades.All(g => g == CardRarity.Standard))
            grades[^1] = Roll(true);

        // 每个等级独立洗牌，抽完该档所有不同的牌后才开始下一轮。
        var next = state.Copy(collection:true);
        next.candles--;
        next.prayers++;
        if (grades.Contains(CardRarity.Grade0)) next.lastZero = next.prayers;
        next.results = new string[RewardCount];
        int index = 0;
        foreach (var group in grades.GroupBy(g => g))
        {
            var bucket = pool[group.Key];
            int count = group.Count();
            for (int i = 0; i < count; i++)
            {
                int used = i % bucket.Count;
                if (used == 0) DeckRules.ShuffleCards(bucket, random);
                var id = bucket[used];
                next.results[index++] = id;
                next.owned.TryGetValue(id, out int n);
                next.owned[id] = n + 1;
            }
        }
        DeckRules.ShuffleCards(next.results, random);
        // 在播放动画之前同次写入扣款、保底、收藏和待展示档案。恢复展示不再发牌。
        return Commit(next);
    }
}
