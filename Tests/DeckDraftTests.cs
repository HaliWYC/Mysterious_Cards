using System;
using System.Linq;
using Mysterious_Cards.Cards;

internal static partial class CombatTests
{
    private static void RunDeckDraftTests()
    {
        DeckDraftCard Entry(string id, int sequence = 9, int owned = 3, CardRarity rarity = CardRarity.Standard,
            PathwayType path = PathwayType.None, int gold = 0, int spirit = 0, CardType type = CardType.Event,
            string title = null, string keywords = "", string[] keywordIds = null) =>
            new(id, title ?? id, type, rarity, new ResourceCost(gold, spirit),
                path == PathwayType.None ? new CardAffiliation(CardAffiliationType.Neutral)
                    : new CardAffiliation(CardAffiliationType.Pathway, path), sequence, owned, keywords, keywordIds: keywordIds);

        Test("构筑-1", "4、3、2 级各两张，1、0 级各一张，拥有多余副本不会放宽上限", () =>
        {
            var cards = Enum.GetValues(typeof(CardRarity)).Cast<CardRarity>()
                .Select(r => Entry(r.ToString(), owned: 99, rarity: r)).ToArray();
            var draft = new DeckDraft(cards);
            // 旧卡表的稀有度 0 对应 4 级档案，筛选的第一个选项是「全部」。
            Equal(0, (int)CardRarity.Standard);
            Equal(CardRarity.Standard, draft.Pool(9, new DeckDraftFilter { Rarity = 1 }).Single().Rarity);
            foreach (var card in cards)
            {
                int limit = card.Rarity is CardRarity.Grade0 or CardRarity.Grade1 ? 1 : 2;
                Equal(limit, card.Limit);
                for (int i = 0; i < limit; i++) Equal(true, draft.Add(9, card.Id));
                Equal(false, draft.Add(9, card.Id));
                Equal("已到达同名牌上限", draft.BlockReason(9, card.Id));
                Equal(99, card.Owned);
                Equal(limit, draft.Count(card.Id));
            }
            Equal((8, 5), (draft.Total(9), draft.Selected(9).Count));
        });

        Test("构筑-2", "收藏不足与同名上限分开，移除一张立即释放名额，未拥有不能添加", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a", owned: 1), Entry("b", owned: 0) });
            Equal("未拥有", draft.BlockReason(9, "b"));
            Equal(false, draft.Add(9, "b"));
            Equal(true, draft.Add(9, "a"));
            Equal("已用完现有副本", draft.BlockReason(9, "a"));
            Equal(false, draft.Add(9, "a"));
            Equal(true, draft.Remove(9, "a"));
            Equal(null, draft.BlockReason(9, "a"));
            Equal(0, draft.Selected(9).Count);
        });

        Test("构筑-3", "各阶段牌数互相独立，允许纯中立晋升牌组，满额不能再添加", () =>
        {
            var ranks = new[] { 9, 8, 7 };
            var draft = new DeckDraft(ranks.SelectMany(s => Enumerable.Range(0, 25).Select(i => Entry($"{s}-{i}", s))));
            foreach (int s in ranks)
            {
                int capacity = s == 9 ? 24 : 12;
                Equal(capacity, DeckDraft.Capacity(s));
                for (int i = 0; i < capacity; i++) Equal(true, draft.Add(s, $"{s}-{i}"));
                Equal("本阶段已满", draft.BlockReason(s, $"{s}-24"));
                Equal(false, draft.Add(s, $"{s}-24"));
                Equal(capacity, draft.Export(s).Length);
            }
            Equal((24, 12, 12), (draft.Total(9), draft.Total(8), draft.Total(7)));
        });

        Test("构筑-4", "严格按序列、英雄途径、卡牌 ID 校验，错误操作不进入撤销历史", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a"), Entry("b", 8, path: PathwayType.Fool),
                Entry("c", 7, path: PathwayType.Door), Entry("d", 6) });
            Equal(false, draft.Add(9, "b"));
            Equal(false, draft.Add(8, "a"));
            Equal(false, draft.Add(7, "c"));
            Equal(false, draft.Add(6, "d"));
            Equal(false, draft.Add(9, "invalid"));
            Equal(false, draft.CanUndo);
            Equal(true, draft.Add(9, "a"));
            Equal(true, draft.Add(8, "b"));
            Equal(true, draft.Remove(9, "a"));
            Equal(false, draft.Remove(9, "b"));
            Equal(9, draft.Undo());
            Equal((1, 1), (draft.Total(9), draft.Total(8)));
            Equal(8, draft.Undo());
            Equal(9, draft.Undo());
            Equal(-1, draft.Undo());
            Equal((0, 0), (draft.Total(9), draft.Total(8)));
        });

        Test("构筑-5", "恢复草稿按新卡表剔除缺失、错阶、超量、跨途径副本，并保留其他阶段", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a"), Entry("b", 8), Entry("c", rarity: CardRarity.Grade1),
                Entry("d", path: PathwayType.Error), Entry("e", owned: 0) });
            draft.Add(8, "b");
            draft.Add(9, "a");
            Equal(7, draft.Restore(9, new[] { "a", "c", "a", null, "x", "c", "b", "d", "e", "a" }));
            Equal("a,c,a", string.Join(",", draft.Export(9)));
            Equal(false, draft.CanUndo);
            Equal(1, draft.Total(8));
            draft.Remove(9, "c");
            draft.Undo();
            Equal("a,c,a", string.Join(",", draft.Export(9)));
            Equal(0, draft.Restore(9, null));
            Equal(0, draft.Total(9));
        });

        Test("构筑-6", "同费用行多选并集，金镑与灵性取交集，10+ 含更高的费用", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a", gold: 1, spirit: 1), Entry("b", gold: 1, spirit: 0),
                Entry("c", gold: 3, spirit: 1), Entry("d", gold: 10, spirit: 11),
                Entry("e", gold: 13, spirit: 10), Entry("f", 8, gold: 1, spirit: 1) });
            var filter = new DeckDraftFilter();
            string Pool() => string.Concat(draft.Pool(9, filter).Select(c => c.Id));
            filter.Gold.Add(1);
            Equal("ab", Pool());
            filter.Spirit.Add(1);
            Equal("a", Pool());
            filter.Gold.Add(3);
            Equal("ac", Pool());
            filter.Spirit.Add(0);
            Equal("abc", Pool());
            filter.Reset();
            filter.Gold.Add(10);
            filter.Spirit.Add(10);
            Equal("de", Pool());
        });

        Test("构筑-7", "可浏览未拥有及相邻途径，限定本模式时仅列出本途径和中立", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a", path: PathwayType.Fool, type: CardType.Unit),
                Entry("b", rarity: CardRarity.Grade1, owned: 0), Entry("c", path: PathwayType.Error),
                Entry("d", path: PathwayType.Door), Entry("e", path: PathwayType.Sun) });
            var filter = new DeckDraftFilter { Path = 2 };
            string Pool() => string.Concat(draft.Pool(9, filter).Select(c => c.Id));
            Equal("cd", Pool());
            filter.Mode = 1;
            Equal("", Pool());
            filter.Path = 0;
            Equal("ab", Pool());
            filter.Path = 1;
            filter.Type = 1;
            filter.Ownership = 2;
            Equal("a", Pool());
            filter.Path = 3;
            filter.Type = 2;
            filter.Ownership = 1;
            filter.Rarity = 4;
            Equal("b", Pool());
            filter.Reset();
            Equal("abcde", Pool());
        });

        Test("构筑-8", "中文卡名按拼音正反序，牌组优先按费用，关键词和标签可组合检索", () =>
        {
            var draft = new DeckDraft(new[] { Entry("guard", gold: 3, title: "守卫", keywords: "人类 守望"),
                Entry("seer", gold: 2, title: "占卜", keywords: "抽牌"), Entry("scout", gold: 1, title: "斥候", keywords: "人类 共鸣") });
            var filter = new DeckDraftFilter();
            Equal("斥候守卫占卜", string.Concat(draft.Pool(9, filter).Select(c => c.Name)));
            Equal("占卜守卫斥候", string.Concat(draft.Pool(9, filter, true).Select(c => c.Name)));
            filter.Search = " 人类   守望 ";
            Equal("guard", draft.Pool(9, filter).Single().Id);
            draft.Restore(9, new[] { "guard", "seer", "scout" });
            Equal("斥候占卜守卫", string.Concat(draft.Selected(9).Select(c => c.Name)));
        });

        Test("构筑-9", "关键词按稳定 ID 精确匹配，可叠加费用及文字搜索并重置", () =>
        {
            const string reveal = "keyword.Revelation";
            var ids = new[] { "keyword.Discover", reveal, null, "  ", reveal };
            var card = Entry("a", gold: 1, keywords: "可启示 发现", keywordIds: ids);
            ids[0] = "changed";
            Equal(2, card.KeywordIds.Count);
            Equal(true, card.KeywordIds.Contains("keyword.Discover"));
            var draft = new DeckDraft(new[] { card, Entry("b", gold: 2, keywords: "可启示", keywordIds: new[] { reveal }),
                Entry("c", gold: 1, keywords: "启示", keywordIds: new[] { "test.revelation" }),
                Entry("d", keywords: "可启示") });
            var filter = new DeckDraftFilter { Search = "启示" };
            string Pool() => string.Concat(draft.Pool(9, filter).Select(c => c.Id));
            Equal("abcd", Pool());
            filter.KeywordId = "keyword.Revel";
            Equal("", Pool());
            filter.KeywordId = "keyword.revelation";
            Equal("", Pool());
            filter.KeywordId = reveal;
            Equal("ab", Pool());
            filter.Gold.Add(1);
            Equal("a", Pool());
            filter.KeywordId = "";
            Equal("ac", Pool());
            filter.KeywordId = "test.revelation";
            Equal("c", Pool());
            filter.Reset();
            Equal("abcd", Pool());
        });

        Test("构筑-10", "序列筛选与添加目标分离，序列 0 和全部不混淆", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a"), Entry("b",8,owned:0), Entry("c",0) });
            var filter = new DeckDraftFilter();
            string View() => string.Concat(draft.Pool(filter).Select(c => c.Id));
            Equal("abc", View());
            Equal("非本序列档案", draft.BlockReason(9,"b"));
            Equal(false, draft.Add(9,"b"));
            Equal(false, draft.CanUndo);
            filter.Sequence = 0;
            Equal("c", View());
            filter.Mode = 1;
            Equal("", View());
            filter.Mode = 0;
            filter.Ownership = 1;
            Equal("", View());
            filter.Sequence = 8;
            Equal("b", View());
            draft.UpdateOwned("b",1);
            Equal("", View());
            Equal(true, draft.Add(8,"b"));
            Equal(false, draft.Add(9,"b"));
            filter.Reset();
            Equal("abc", View());
        });

        Test("构筑-11", "拆解后不可撤销出未持有的副本，编纂和拆解多余不丢失正常撤销历史", () =>
        {
            var draft = new DeckDraft(new[] { Entry("a",owned:3), Entry("b",8,owned:1) });
            draft.Add(9,"a");
            draft.Add(9,"a");
            Equal(0, draft.UpdateOwned("a",2));
            Equal(0, draft.UpdateOwned("b",2));
            Equal(9, draft.Undo());
            Equal(0, draft.UpdateOwned("a",1));
            Equal(1, draft.Count("a"));
            draft.Remove(9,"a");
            Equal(0, draft.UpdateOwned("a",0));
            Equal(-1, draft.Undo());
            draft.Add(8,"b");
            draft.Add(8,"b");
            Equal(1, draft.UpdateOwned("b",1));
            Equal(1, draft.Total(8));
            Equal(-1, draft.Undo());
            Equal(false, draft.Add(8,"b"));
        });
    }
}
