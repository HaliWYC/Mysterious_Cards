#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

public static partial class DeckStudioChecks
{
    private static void CheckRenderedFrames(Texture2D image)
    {
        float scale = Mathf.Min(image.width/1440f,image.height/900f);
        Color Border(int column)
        {
            // 上边正中主色带，避开折角、锁和费用图标。
            float x = Layout.CardX(column);
            float y = Layout.CardY(0) - Layout.ArtScale * (CardManager.FrameSet.ArtHeight/2f + 4);
            return image.GetPixel(Mathf.RoundToInt(image.width/2f + (x-720)*scale),
                Mathf.RoundToInt(image.height/2f + (450-y)*scale));
        }
        var silver = Border(0);
        var green = Border(1);
        var blue = Border(2);
        Check(silver.r > .58f && Mathf.Abs(silver.b - silver.r) < .18f &&
            green.g > green.b + .16f && green.g > green.r + .25f &&
            blue.b > blue.g + .15f && blue.b > blue.r + .35f,
            "实际卡池中绘出银白、绿、蓝三档卡框");
    }

    // 在两行可见牌中找一对相邻的愚者单位，便于同时检查触手与攻击、生命图标的位置。
    private static int FoolPairIndex(List<DeckDraftCard> cards)
    {
        bool Eligible(int index) => cards[index].Type == CardType.Unit &&
            cards[index].Affiliation.Pathway == PathwayType.Fool;
        for (int i = 0; i + 1 < Mathf.Min(cards.Count, 10); i++)
            if (i % 5 < 4 && Eligible(i) && Eligible(i + 1)) return i;
        return -1;
    }

    private static void CheckRenderedFoolFrames(Texture2D image)
    {
        int first = FoolPairIndex(flow.Draft.Pool(8, new DeckDraftFilter()));
        float scale = Mathf.Min(image.width/1440f, image.height/900f);
        foreach (var layout in new[] { Layout, new GameFlow.DeckLayout(1440) })
        {
            var normal = layout.CardFrame(0,0,false);
            var special = layout.CardFrame(1,0,true);
            var last = layout.CardFrame(4,1,true);
            Check(special.height > normal.height * 1.09f &&
                Mathf.Approximately(special.width, special.height * CardManager.PathwayFrameAspect) &&
                Mathf.Approximately(normal.yMax, special.yMax), "途径框等比外扩，卡名与基础框底部对齐");
            Check(special.yMin >= layout.Grid.yMin && layout.Pitch - special.width >= 10 &&
                special.yMax + GameFlow.DeckLayout.TitleHeight + GameFlow.DeckLayout.ReasonHeight <= last.yMin &&
                last.yMax + GameFlow.DeckLayout.TitleHeight + GameFlow.DeckLayout.ReasonHeight <= layout.Grid.yMax,
                "两排专属卡不覆盖相邻牌、卡名或限制提示");
        }
        // 对比左右弧边上的亮色区域，排除深色底、中央锁和下方立绘，避免依赖个别像素。
        float Chroma(int index)
        {
            var frame = Layout.CardFrame(index % 5,index / 5,true);
            float cx = frame.center.x, top = frame.yMin, width = frame.width, height = frame.height;
            float total = 0;
            int count = 0;
            for (int y = 4; y <= 12; y++)
            for (int x = -46; x <= 46; x++)
            {
                if (Mathf.Abs(x) < 20) continue;
                var c = image.GetPixel(Mathf.RoundToInt(image.width/2f + (cx + width*x/100f - 720)*scale),
                    Mathf.RoundToInt(image.height/2f + (450 - top - height*y/100f)*scale));
                if (c.maxColorComponent < .35f) continue;
                total += c.maxColorComponent - Mathf.Min(c.r, Mathf.Min(c.g,c.b));
                count++;
            }
            Check(count > 10, "愚者专属框顶部弧边可见");
            return total / count;
        }
        Check(Chroma(first + 1) > Chroma(first) + .08f, "愚者 0 级彩框与 1 级灰框同屏可辨");
    }

    // 各级同屏仅用于验收。按卡池显示顺序分配测试等级，避免依赖正式卡表的稀有度分布。
    private static IEnumerator CheckFramePalette(TransitionManager t)
    {
        var original = t.Current.setup;
        var preview = Object.Instantiate(original);
        var copies = new List<CardData_SO>();
        var saved = PlayerPrefs.GetString(TestKey);
        try
        {
            var grades = new[] { CardRarity.Standard, CardRarity.Grade3, CardRarity.Grade2 };
            var catalog = new DeckCollection(original, t.UI, TestKey, flow.Wallet);
            var rarity = typeof(CardData_SO).GetField("cardRarity", Instance);
            CardData_SO Copy(DeckDraftCard entry, CardRarity grade)
            {
                int slot = System.Array.FindIndex(preview.cards, c => c && c.CardId == entry.Id);
                var copy = Object.Instantiate(preview.cards[slot]);
                preview.cards[slot] = copy;
                copies.Add(copy);
                rarity.SetValue(copy, grade);
                return copy;
            }
            foreach (var entry in catalog.Draft.Pool(9, new DeckDraftFilter()).Take(10))
                Copy(entry, grades[copies.Count % grades.Length]);
            var promotion = catalog.Draft.Pool(8, new DeckDraftFilter());
            int first = FoolPairIndex(promotion);
            Check(first >= 0, "小丑卡池中有相邻的愚者单位可对照");
            var gray = Copy(promotion[first], CardRarity.Grade1);
            var color = Copy(promotion[first + 1], CardRarity.Grade0);
            t.Current.setup = preview;
            yield return Click(653, 777);
            yield return OpenSavedDeck();
            yield return ChooseSequence(9);
            Check(flow.ScreenPage == GameFlow.Page.Decks && flow.Draft.Pool(9, new DeckDraftFilter())
                .Take(3).Select(c => c.Rarity).SequenceEqual(grades), "预览首排依次展示 4、3、2 级档案");
            yield return Capture("FramePalette");
            Check(Mathf.Abs(CardManager.FrameSet.ArtWidth - CardManager.FrameSet.ArtHeight * CardManager.PortraitAspect) <= 1,
                "基础框开口与统一立绘比例一致");
            Check(!copies.Take(10).Any(CardManager.UsesFoolFrame), "4、3、2 级沿用基础框");
            var neutral = copies.First(c => c.CardAffiliation.IsNeutral);
            var previousGrade = neutral.CardRarity;
            rarity.SetValue(neutral, CardRarity.Grade0);
            Check(!CardManager.UsesFoolFrame(neutral), "中立 0 级档案不会套用愚者框");
            rarity.SetValue(neutral, previousGrade);
            yield return Click(Layout.Mid, 236);
            yield return ChooseSequence(8);
            var pairView = flow.Draft.Pool(8, new DeckDraftFilter()).Skip(first).Take(2).ToArray();
            Check(flow.DraftSequence == 8 && pairView.Select(c => c.Rarity).SequenceEqual(new[] { CardRarity.Grade1, CardRarity.Grade0 }) &&
                pairView.All(c => c.Limit == 1) && CardManager.UsesFoolFrame(gray) && CardManager.UsesFoolFrame(color),
                "愚者 1、0 级单位使用专属框且各限一张");
            yield return Capture("FoolFrames");
            if (standardSize >= 0)
            {
                int wide = (int)sizeIndex.GetValue(view);
                sizeIndex.SetValue(view, standardSize);
                for (int i = 0; i < 20; i++) yield return null;
                yield return Capture("FoolFrames43");
                sizeIndex.SetValue(view, wide);
                for (int i = 0; i < 20; i++) yield return null;
            }
            var expanded = Layout.CardFrame((first + 1) % 5, first / 5, true);
            yield return Click(expanded.center.x, expanded.yMin + 10, MouseButton.Right);
            Check(flow.DetailId == color.CardId, "右键点击突出部分的徽记打开 0 级愚者单位档案");
            yield return Capture("FoolArchive");
            yield return Escape();
            yield return Click(Layout.Mid - Layout.TabStep, 236);
            yield return ChooseSequence(9);
            Check(flow.DraftSequence == 9 && flow.DetailId == null, "退出专属卡档案后回到占卜家牌组");
            using (var set = new CardManager.FrameSet())
            {
                var silver = set.For(copies[0]);
                Check(silver == set.For(copies[3]) && silver != set.For(copies[1]),
                    "同等级复用卡框，异级取独立框");
                var chosen = flow.Draft.Export(9);
                yield return ClickFilter();
                yield return ClickOption(155,50);
                yield return ClickOption(155,100);
                yield return Escape();
                int before = flow.PoolCount;
                rarity.SetValue(copies[0],CardRarity.Grade2);
                yield return null;
                yield return null;
                Check(flow.PoolCount == before - 1 && set.For(copies[0]) == set.For(copies[2]) &&
                    flow.Draft.Export(9).SequenceEqual(chosen), "构筑中改变稀有度立即切换卡框与筛选，保留原选择");
                yield return ClickReset();
                var pair = copies.First(c => flow.Draft.Count(c.CardId) == 2);
                rarity.SetValue(pair,CardRarity.Grade1);
                yield return null;
                yield return null;
                var changed = flow.Draft.Pool(9,new DeckDraftFilter()).Single(c => c.Id == pair.CardId);
                Check(changed.Limit == 1 && changed.Owned == 2 && flow.Draft.Count(changed.Id) == 1 &&
                    flow.Draft.Total(9) == chosen.Length-1 && flow.Draft.BlockReason(9,changed.Id) == "已到达同名牌上限",
                    "两张改限一张时只跳过草稿中的多余副本，真实持有量仍为两张");
            }
            yield return ClickBackFromEditor();
            yield return Click(563,565); // 放弃临时更改
            yield return Click(Layout.Mid, 849);
            Check(flow.ScreenPage == GameFlow.Page.Home && PlayerPrefs.GetString(TestKey) == saved,
                "卡框预览退出后，已保存的套牌保持原样");
        }
        finally
        {
            t.Current.setup = original;
            foreach (var card in copies) Object.Destroy(card);
            Object.Destroy(preview);
        }
    }
}
#endif
