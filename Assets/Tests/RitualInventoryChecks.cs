#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using Newtonsoft.Json;
using UnityEngine;

public static partial class DeckStudioChecks
{
    // 控制基础抽取的百分位，未指定时每张都落在 4 级，确保真正走到保底分支。
    private sealed class RitualRolls : System.Random
    {
        internal readonly Queue<int> Percentiles = new();
        internal int Guaranteed;
        public override int Next(int maxValue)
        {
            if (maxValue == 100) return Percentiles.Count == 0 ? 0 : Percentiles.Dequeue();
            if (maxValue == 50) return Guaranteed;
            return 0;
        }
    }

    private static void CheckInventory(CardManager catalog)
    {
        var key = "Prayer.Checks." + Guid.NewGuid().ToString("N");
        var dice = new RitualRolls();
        RitualInventory Load() => new(key, 6000, dice);
        DeckDraftCard Card(string id, CardRarity grade) =>
            new(id, id, CardType.Event, grade, default, default, 9, 0);
        var common = Enumerable.Range(0, 5).Select(i => Card("basic" + i, CardRarity.Standard)).ToArray();
        var full = common.Concat(new[] { Card("3",CardRarity.Grade3), Card("2",CardRarity.Grade2),
            Card("1",CardRarity.Grade1), Card("0",CardRarity.Grade0) }).ToArray();
        try
        {
            var inventory = Load();
            var stale = Load();
            Check(inventory.Coins == 6000 && inventory.Candles == 0 && !inventory.Pray(full) &&
                !inventory.SetSkip(true), "初始零蜡烛，不能提前跳过仪式");
            Check(!inventory.Buy(0) && !inventory.Buy(-1) && !inventory.Buy(61) &&
                !inventory.Buy(int.MaxValue) && inventory.Buy(60) &&
                inventory.Coins == 0 && inventory.Candles == 60 && !inventory.Buy(1),
                "100 金币一根，拒绝零、负数、超余额及溢出购买");
            Check(!stale.Buy(1) && stale.ReadOnly && Load().Candles == 60, "旧界面不能覆盖已购买的蜡烛");
            Check(!inventory.Pray(common) && inventory.Candles == 60 && inventory.Prayers == 0,
                "无任何 3 级或以上档案时不消耗蜡烛");

            bool valid = true;
            for (int i = 1; i <= 50; i++)
            {
                bool zero = i == 10 || i == 50;
                valid &= inventory.Pray(full) && inventory.Results.Distinct().Count() == 5 &&
                    inventory.Results.Contains(zero ? "0" : "3") &&
                    inventory.UntilZero == (i < 10 ? 10-i : i == 50 ? 40 : 50-i);
                if (i == 1)
                {
                    var restored = Load();
                    Check(restored.Results.SequenceEqual(inventory.Results) &&
                        Enumerable.Range(0,5).All(restored.IsNew) &&
                        restored.Results.All(id => restored.Count(id) == 1) &&
                        !restored.Pray(full) && !restored.Pray(full,replaceResults:true) && restored.Candles == 59,
                        "中断后恢复同五张档案和首获标记，不重复扣费、发放");
                    Check(restored.SetSkip(true) && !restored.CanTrade &&
                        !restored.Pray(common,replaceResults:true) && restored.Candles == 59 &&
                        Load().Results.SequenceEqual(inventory.Results),
                        "结果页勾选跳过不清空卡面，连续祈祷失败不扣费且保留原结果");
                    inventory = restored;
                }
                valid &= inventory.CloseResults() && !inventory.Pray(full,replaceResults:true);
                if (i == 9 || i == 49) inventory = Load();
            }
            Check(valid && Load().Skip && inventory.Count("0") == 2 && inventory.Count("3") == 48,
                "跨重载保留跳过偏好，逐根保底且首 10 根、后续 40 根必出 0 级");
            foreach (int n in new[] { 49,50,80,94,98 }) dice.Percentiles.Enqueue(n);
            Check(inventory.Pray(full) && inventory.Results.Count(id => id.StartsWith("basic")) == 1 &&
                new[] {"3","2","1","0"}.All(id => inventory.Results.Contains(id)) && inventory.UntilZero == 40,
                "50/30/14/4/2 分档边界正确，提前获得 0 级重置 40 根计数");
            inventory.CloseResults();
            dice.Guaranteed = 48;
            Check(inventory.Pray(full) && inventory.Results.Contains("0") && inventory.UntilZero == 40,
                "单根保底按高档的相对权重选择，可直接获得 0 级");
            inventory.CloseResults();
            dice.Guaranteed = 0;
            var sparse = new[] { common[0], common[1], full.Last() };
            foreach (int n in new[] { 50,80,94,97,79 }) dice.Percentiles.Enqueue(n);
            Check(inventory.Pray(sparse) && inventory.Results.Count(id => id == "0") == 1 &&
                sparse.Take(2).All(c => inventory.Results.Count(id => id == c.Id) == 2),
                "空档基础权重回到 4 级，唯一高档仍保底，同档抽尽后才重复");
            inventory.CloseResults();
            var only = new[] { Card("unique", CardRarity.Grade3) };
            Check(inventory.Pray(only) && Enumerable.Range(0,5).Count(inventory.IsNew) == 1 &&
                inventory.Count("unique") == 5 && inventory.CloseResults() && inventory.Pray(only) &&
                !Enumerable.Range(0,5).Any(inventory.IsNew) && inventory.Count("unique") == 10,
                "重复卡真实累积，首获一份只显示一个新标记");
            inventory.CloseResults();
            Check(inventory.Pray(catalog.Cards.Values) && inventory.Results.All(id =>
                catalog.Entries.TryGetValue(id, out var c) && !c.Card.IsToken) &&
                inventory.Results.Any(id => catalog.Cards[id].Rarity != CardRarity.Standard),
                "当前正式卡池只发放可构筑档案，至少一张 3 级或以上");

            var invalid = PlayerPrefs.GetString(key).Replace("\"version\":2", "\"version\":999");
            PlayerPrefs.SetString(key, invalid);
            var damaged = Load();
            Check(damaged.ReadOnly && !damaged.Buy(1) && !damaged.CanTrade && PlayerPrefs.GetString(key) == invalid,
                "不兼容的祈祷记录保留原文，不覆盖");

            PlayerPrefs.DeleteKey(key);
            CheckTrading(key, full.Skip(common.Length - 1).ToArray());
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    private static void CheckTrading(string key, DeckDraftCard[] cards)
    {
        Check(cards.Select(c => RitualInventory.CraftCost(c.Rarity)).SequenceEqual(new[] {40,100,240,600,1600}) &&
            cards.Select(c => RitualInventory.DismantleValue(c.Rarity)).SequenceEqual(new[] {15,30,80,150,400}),
            "4 至 0 级分别按配置消耗和返还文稿");
        var card = cards[1];
        var inventory = new RitualInventory(key, 100, 100);
        var trial = new DeckDraftCard(card.Id, card.Name, card.Type, card.Rarity, default, default, 9, 2);
        Check(!inventory.Dismantle(trial) && inventory.Craft(trial) && inventory.Manuscripts == 0 &&
            inventory.Count(card.Id) == 1 && !inventory.Craft(trial) && inventory.Dismantle(trial) &&
            inventory.Manuscripts == 30 && inventory.Count(card.Id) == 0 && !inventory.Dismantle(trial),
            "免费试玩不计入收藏，文稿刚好足够可编纂，单张可拆至零");
        inventory = new RitualInventory(key, 0, 999);
        Check(inventory.Manuscripts == 30 && inventory.Buy(1) && inventory.Pray(new[] {card}) &&
            inventory.Count(card.Id) == 5 && !Enumerable.Range(0,5).Any(inventory.IsNew),
            "重载不重复发放初始文稿，拆空后再祈祷不重复标新");

        // 旧存档含未关闭结果，五个等级各四份。
        string Legacy(int prayers) => JsonConvert.SerializeObject(new {
            version = 1, coins = 500, candles = 1, prayers, lastZero = 2, skip = true,
            owned = cards.ToDictionary(c => c.Id, c => 4), results = new[] {"3","3","3","3","2"}
        });
        PlayerPrefs.SetString(key, Legacy(5));
        Check(new RitualInventory(key, 0, 600).ReadOnly, "旧档收藏与祈祷发放总数不符时不迁移");
        PlayerPrefs.SetString(key, Legacy(4));
        inventory = new RitualInventory(key, 0, 600);
        var missing = new DeckDraftCard("missing", "missing", CardType.Event, CardRarity.Standard, default, default, 9, 0);
        Check(inventory.Manuscripts == 600 && inventory.Coins == 500 && inventory.Candles == 1 &&
            inventory.Prayers == 4 && inventory.UntilZero == 38 && inventory.Skip && inventory.IsNew(0) &&
            !inventory.IsNew(1) && !inventory.IsNew(4) && !inventory.CanTrade &&
            !inventory.Craft(missing) && !inventory.Dismantle(card) && inventory.Surplus(cards).All(n => n == 0) &&
            !inventory.DismantleSurplus(cards) && inventory.CloseResults(),
            "旧档保留资源、保底、结果和首获标记，未关闭禁止编纂和拆解");
        var stale = new RitualInventory(key, 0);
        var repeated = cards.Concat(cards);
        Check(inventory.Surplus(repeated).SequenceEqual(new[] {2,2,2,3,3}) &&
            inventory.DismantleSurplus(repeated) && !inventory.DismantleSurplus(cards) &&
            !stale.Dismantle(card) && stale.ReadOnly, "批量按等级和同名上限留本，去重且旧界面不能覆盖");
        inventory = new RitualInventory(key, 0);
        Check(inventory.Manuscripts == 2500 && cards.All(c => inventory.Count(c.Id) == c.Limit && !inventory.Craft(c)) &&
            inventory.Dismantle(cards[4]) && inventory.Craft(cards[4]) && inventory.Manuscripts == 1300,
            "批量拆解跨重载正确结算，各等级禁止超限编纂，手动拆后可重新编纂");
        var incomplete = PlayerPrefs.GetString(key).Replace("\"manuscripts\":1300", "\"manuscripts\":-1");
        PlayerPrefs.SetString(key, incomplete);
        Check(new RitualInventory(key, 0, 600).ReadOnly, "新版文稿余额异常时不重发初始文稿");

        PlayerPrefs.SetString(key, Legacy(4));
        inventory = new RitualInventory(key, 0, int.MaxValue-40);
        Check(inventory.CloseResults() && !inventory.Dismantle(cards[4]) && !inventory.DismantleSurplus(cards) &&
            inventory.Manuscripts == int.MaxValue-40 && cards.All(c => inventory.Count(c.Id) == 4) &&
            new RitualInventory(key, 0).Count(cards[0].Id) == 4, "余额溢出拒绝单拆和批量拆解，不部分扣牌");
    }
}
#endif
