using System.IO;
using System.Linq;
using Mysterious_Cards.Combat;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

public static class ExportRoomConfig
{
    [MenuItem("Mysterious Cards/导出联机对战配置")]
    public static void Export()
    {
        var s = AssetDatabase.LoadAssetAtPath<CombatSetup_SO>("Assets/GameData/Combat/CombatSetup.asset");
        var defs = DefinitionBuilder.Build(s.cards);
        s.CreateBattle(defs);
        var c = new GameConfig
        {
            RandomFirstPlayer = s.randomFirstPlayer, FirstPlayer = s.firstPlayer,
            Capacity = s.capacity, Gold = s.gold, Spirit = s.spirituality,
            Recovery = s.recovery, Opening = s.openingHand, Draw = s.drawsPerTurn, Limit = s.handLimit,
            Growth = s.goldGrowth, GoldCap = s.goldCap, SpiritCap = s.spiritCap, FirstDraw = s.firstPlayerDraws,
            Shuffle = s.shuffle, EnforceCopies = s.enforceCopyLimits,
            Decks = new[] { s.p1Deck.CardIds(s.cards).ToArray(), s.p2Deck.CardIds(s.cards).ToArray() },
            ClownDeck = s.ClownDeckIds(),
            Units = s.OpeningUnits.Select(u => new GameConfig.Placement
                { Id = u.card.CardId, Seat = u.ownerId, Cell = BoardState.Index(u.row, u.column) }).ToArray(),
            Cards = Convert(s.cards.Select(card => defs[card.CardId])),
            Heroes = Convert(new[] { s.p1Hero.Build(), s.p2Hero.Build() })
        };
        string json = JsonConvert.SerializeObject(c, Formatting.Indented,
            new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Ignore }) + "\n";
        JsonConvert.DeserializeObject<GameConfig>(json).CreateBattle(1);
        int saved = CombatAssetSave.Save(s.cards.Cast<Object>().Concat(new Object[]
            { s, s.p1Deck, s.p2Deck, s.p1Hero.sequence, s.p2Hero.sequence }).ToArray());
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Server"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "game.json");
        bool changed = WriteIfChanged(path, json);

        // 编辑器临时房间由缓存里的程序建房，程序只读同目录的配置。已有房间仍沿用旧规则。
        int updated = 0;
        foreach (string rid in new[] { "osx-arm64", "osx-x64", "win-x64" })
        {
            string cached = Path.Combine(Application.dataPath, "../Logs/RoomHost", rid, "game.json");
            if (File.Exists(cached) && WriteIfChanged(cached, json))
                updated++;
        }
        Debug.Log($"导出联机对战配置 {c.Cards.Length} 张卡，规则{(changed ? "已更新" : "无变化")}。\n" +
            $"已保存 {saved} 个改动的资产，更新 {updated} 份编辑器建房配置。新建房间后生效。" +
            $"描述保存在客户端语言表中。\n{path}");
    }

    private static bool WriteIfChanged(string path, string content)
    {
        if (File.Exists(path) && File.ReadAllText(path) == content)
            return false;
        File.WriteAllText(path, content);
        return true;
    }

    static GameConfig.Card[] Convert(object definitions) =>
        JsonConvert.DeserializeObject<GameConfig.Card[]>(JsonConvert.SerializeObject(definitions));
}
