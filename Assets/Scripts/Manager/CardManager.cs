using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;

// 当前构筑卡池的只读快照。归属、拥有量与同名牌上限均取自本次打开的卡表和收藏。
internal sealed partial class CardManager
{
    private readonly CombatSetup_SO setup;
    private readonly CombatUI ui;
    private readonly RitualInventory inventory;
    internal readonly CombatText Terms;
    internal readonly Dictionary<string, DeckArchiveEntry> Entries = new();
    internal readonly Dictionary<string, DeckDraftCard> Cards = new();

    internal CardManager(CombatSetup_SO setup, CombatUI ui, RitualInventory inventory)
    {
        this.setup = setup;
        this.ui = ui;
        this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        Terms = new CombatText(false, ui.tables, setup);
        var hall = ui.hall;

        var assets = (setup.cards ?? Array.Empty<CardData_SO>())
            .Where(c => c && !c.IsToken && !string.IsNullOrWhiteSpace(c.CardId)).Distinct().ToArray();
        var definitions = DefinitionBuilder.Build(assets);
        foreach (var card in assets)
        {
            var id = card.CardId;
            var entry = new DeckArchiveEntry(card, definitions[id], Terms, hall?.deckStripFocus);
            Entries.Add(id, entry);
            int count = inventory.Count(id);
            var pinyin = Pinyin(entry.Name);
            Cards.Add(id, new DeckDraftCard(id, entry.Name, card.CardType, card.CardRarity, card.BaseCost,
                card.CardAffiliation, card.Sequence, count, entry.SearchText + "\n" + pinyin, pinyin, entry.KeywordIds));
        }
    }

    internal DeckDraft CreateDraft(PathwayType pathway) => new(Cards.Values, pathway);

    // 逐帧比对已有的资产引用和定义，不分配临时集合。等级和途径决定卡框与构筑限制。
    internal CardManager RefreshRarities()
    {
        foreach (var pair in Entries)
        {
            var entry = pair.Value;
            if (entry.Card && (entry.Card.CardRarity != entry.Definition.CardRarity ||
                entry.Card.CardAffiliation.Type != entry.Definition.CardAffiliation.Type ||
                entry.Card.CardAffiliation.Pathway != entry.Definition.CardAffiliation.Pathway))
                return new CardManager(setup, ui, inventory);
        }
        return this;
    }

    // 不同平台的 Mono 对汉字的默认排序不一致。按当前中文卡名中的读音构造检索和排序键，
    // 未登记的字保留原文，仍可按本地化卡名查找。
    private static string Pinyin(string name)
    {
        var key = new StringBuilder();
        foreach (char c in name)
            key.Append(c switch
            {
                '守' => "shou", '卫' or '帷' or '危' => "wei", '斥' => "chi", '候' => "hou",
                '秘' => "mi", '术' => "shu", '师' => "shi", '庇' => "bi", '护' => "hu",
                '月' => "yue", '露' => "lu", '占' => "zhan", '卜' or '部' => "bu",
                '雾' or '物' => "wu", '幕' => "mu", '行' => "xing", '者' => "zhe",
                '隐' => "yin", '火' => "huo", '弹' => "dan", '命' => "ming", '运' => "yun",
                '的' => "de", '解' or '接' => "jie", '读' => "du", '俱' => "ju", '乐' => "le",
                '待' => "dai", '员' => "yuan", '神' => "shen", '学' => "xue", '爱' => "ai",
                '好' => "hao", '杖' => "zhang", '寻' => "xun", '梦' => "meng", '人' => "ren",
                '金' => "jin", '镑' => "bang", '黄' => "huang", '水' => "shui", '晶' => "jing",
                '吊' => "diao", '坠' => "zhui", '机' => "ji",
                '险' => "xian", '预' => "yu", '演' => "yan", '替' => "ti", '身' => "shen",
                '生' => "sheng", '死' => "si", '一' => "yi", '线' => "xian", '磨' => "mo",
                '利' => "li", '纸' => "zhi", '牌' => "pai", '飞' => "fei", '刀' => "dao",
                '助' => "zhu", '手' => "shou", '压' => "ya", '轴' => "zhou", '表' => "biao",
                '翻' => "fan", '滚' => "gun", '钢' => "gang", '丝' => "si", '舞' => "wu",
                '之' => "zhi", '后' => "hou", '永' => "yong", '不' => "bu", '谢' => "xie",
                _ => c.ToString()
            });
        return key.ToString();
    }
}
