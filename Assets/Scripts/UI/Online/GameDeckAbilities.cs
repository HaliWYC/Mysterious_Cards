using System;
using Mysterious_Cards.Cards;
using UnityEngine;

internal sealed partial class GameFlow
{
    private const int AbilityHeader = 52, AbilityPitch = 81, RelatedPerPage = 4;
    private readonly ScrollArea abilityTextArea = new();
    private int previewRank, previewIndex, relatedPage;
    private bool relatedCollapsed, expandRelatedOnReturn;
    private float derivativesTop;
    private DeckAbilityInfo PreviewAbility => AbilityOptions[previewIndex];

    // 是否属于当前模式与构筑校验共用同一份序列范围。锁仅限制选用，不影响阅读。
    private static string AbilityAccessLabel(int rank) => DeckDraft.Capacity(rank) == 0
        ? "不属于当前模式" : rank == 9 ? "初始能力" : "对局中晋升时选择";

    private void OpenAbilities(Page page)
    {
        pathwayArea.Show(activePathwayTop - PathwayHeader, PathwayHeader + FeaturedPathwayHeight);
        Navigate(page);
        hovered = null;
        abilityArea.Offset = 0;
        abilityArea.Place(new Rect(282,136,288,653),586);
        Preview(page == Page.DeckPromotion ? DraftSequence : 9, changingAbility ? collection.AbilityIndex : 0);
        float top = 0, selected = 0;
        for (int rank = 9; rank >= 0; rank--)
        {
            int count = RankAbilities(rank).Length;
            if (count == 0) continue;
            if (rank == previewRank) selected = top + AbilityHeader + previewIndex * AbilityPitch;
            top += AbilityHeader + count * AbilityPitch;
        }
        abilityArea.Resize(top);
        abilityArea.Show(selected, AbilityPitch);
    }

    private void Preview(int rank, int index)
    {
        previewRank = rank;
        previewIndex = index;
        derivativesTop = abilityTextArea.Offset = 0;
        relatedPage = 0;
        relatedCollapsed = true;
        expandRelatedOnReturn = false;
    }

    private DeckAbilityInfo[] RankAbilities(int rank) => rank == 9 ? abilities :
        promotionAbilities.TryGetValue(rank, out var group) ? group : Array.Empty<DeckAbilityInfo>();

    private void DrawPathway()
    {
        if (DrawPathwayList()) return;
        if (ScreenPage == Page.DeckPath)
        {
            if (!painting) return;
            Bind(new Rect(276,122,1138,684),Binding.Paper);
            Seal(Center(845,391,134,141),5);
            Label(Center(845,501,630,49),"选择途径",29,Sepia,true);
            Rule(845,538,300,Copper);
            Label(Center(845,581,630,41),"点击左侧的途径，查看各序列的能力",19,Copper);
            return;
        }
        if (DrawAbilityGroups()) return;
        var option = PreviewAbility;
        if (DrawAbilityPreview(option)) return;
        bool canStart = ScreenPage == Page.DeckAbility && previewRank == 9;
        var message = previewRank == 9 && !canStart ? "返回占卜家牌组后可更换初始能力" :
            canStart ? "初始能力    ·    " + option.Name : AbilityAccessLabel(previewRank);
        Caption(Center(807,849,740,46),message,19,canStart ? Gold : Muted);
        if (ScreenPage == Page.DeckAbility &&
            Keycap(Center(1288,849,226,57),changingAbility ? "确认更换" : "开始构筑",true,20,enabled:canStart))
            SelectStartingAbility(previewIndex);
    }

    private bool DrawAbilityGroups()
    {
        DrawRail(abilityArea);
        var view = abilityArea.View;
        if (painting) BeginPage(abilityArea);
        float y = -abilityArea.Offset;
        for (int rank = 9; rank >= 0; rank--)
        {
            var group = RankAbilities(rank);
            if (group.Length == 0) continue;
            bool locked = DeckDraft.Capacity(rank) == 0;
            bool start = rank == 9;
            if (painting)
            {
                string name = group[0].Archive?.TypeName ?? $"序列 {rank}";
                text.alignment = TextAnchor.MiddleLeft;
                Caption(new Rect(3,y+3,204,42),name,18,Paper);
                text.alignment = TextAnchor.MiddleCenter;
                Label(new Rect(212,y+3,76,42),locked ? "模式外" : start ? "初始" : "晋升",16,start ? Gold : Muted,true);
                Fill(new Rect(0,y+44,view.width,1),Rim);
            }
            y += AbilityHeader;
            for (int i = 0; i < group.Length; i++, y += AbilityPitch)
            {
                var rect = new Rect(view.x,view.y+y,view.width,AbilityPitch-8);
                if (!rect.Overlaps(view)) continue;
                if (!painting)
                {
                    if (view.Contains(cursor) && (rightClick ? rect.Contains(cursor) : Clicked(rect)))
                    {
                        Preview(rank,i);
                        return true;
                    }
                    continue;
                }
                bool selected = rank == previewRank && i == previewIndex;
                bool hot = view.Contains(cursor) && DeckHot(rect);
                rect.position -= view.position;
                Frame(rect,selected || hot ? Mint : start ? Gold : Rim,
                    start ? new Color32(34,60,77,255) : Ink,selected ? 2 : 1);
                var art = new Rect(6,y+6,62,61);
                Portrait(art,group[i].Artwork,.4f);
                if (!start) Fill(art,new Color32(5,14,26,113));
                if (locked) Seal(Center(37,y+36,42,46),1);
                text.alignment = TextAnchor.MiddleLeft;
                Caption(new Rect(83,y+6,186,61),group[i].Name,19,start ? Glow : Muted);
                text.alignment = TextAnchor.MiddleCenter;
                if (selected) DeckDiamond(view.width-18,y+36,9,Mint);
            }
        }
        if (painting) EndPage();
        abilityArea.Resize(y + abilityArea.Offset);
        return false;
    }

    private bool DrawAbilityPreview(DeckAbilityInfo option)
    {
        var entry = option.Archive;
        var ids = option.RelatedIds;
        if (painting)
        {
            Bind(new Rect(600,119,816,692),Binding.Paper);
            Frame(Center(710,205,86,86),Copper,Ink,2);
            Portrait(Center(710,205,82,82),option.Artwork,.4f);
            Label(Center(1008,186,440,47),option.Name,28,Sepia,true);
            if (entry != null) Label(Center(1008,229,493,38),entry.TypeName,17,Copper,true);
            Rule(1008,259,674,Copper);
            if (entry != null) DrawAbilityText(entry,ids.Length > 0 && !relatedCollapsed);
        }
        int derivatives = entry?.Derivatives.Count ?? 0;
        if (entry != null && Keycap(Center(1287,derivatives > 0 ? 187 : 201,133,46),"完整档案",size:16))
        {
            InspectAbility(option);
            return true;
        }
        if (derivatives > 0)
        {
            var jump = Center(1287,232,136,37);
            bool atChildren = abilityTextArea.Offset > 0 &&
                abilityTextArea.Offset >= Mathf.Min(derivativesTop,abilityTextArea.Max) - 1;
            Label(jump,atChildren ? "回到能力  ↑" : $"衍生物  {derivatives}  ↓",16,DeckHot(jump) ? Sepia : Copper,true);
            if (Clicked(jump))
            {
                if (atChildren)
                {
                    if (expandRelatedOnReturn) relatedCollapsed = false;
                    expandRelatedOnReturn = false;
                    abilityTextArea.Offset = 0;
                }
                else
                {
                    expandRelatedOnReturn = !relatedCollapsed;
                    relatedCollapsed = true;
                    abilityTextArea.Offset = derivativesTop;
                }
                return true;
            }
        }
        if (ids.Length == 0) return false;

        float y = relatedCollapsed ? 745 : 530;
        var toggle = Center(1008,y,245,43);
        if (Clicked(toggle))
        {
            expandRelatedOnReturn = false;
            relatedCollapsed = !relatedCollapsed;
            return true;
        }
        Rule(786,y,219,Copper);
        Rule(1230,y,219,Copper);
        Label(toggle,relatedCollapsed ? "相关档案   ▸" : "相关档案   ▾",20,DeckHot(toggle) ? Sepia : Copper,true);
        return DrawRelatedCards(ids);
    }

    private bool DrawRelatedCards(string[] ids)
    {
        if (relatedCollapsed || ids.Length == 0) return false;
        int first = relatedPage * RelatedPerPage;
        int count = Math.Min(RelatedPerPage,ids.Length-first);
        if (ids.Length > RelatedPerPage)
        {
            if (Keycap(Center(680,648,49,54),"‹",size:26,enabled:first > 0)) { relatedPage--; return true; }
            if (Keycap(Center(1336,648,49,54),"›",size:26,enabled:first+count < ids.Length)) { relatedPage++; return true; }
        }
        for (int i = 0; i < count; i++)
        {
            string id = ids[first+i];
            float x = 1008 + (i-(count-1)*.5f)*148;
            var hit = Center(x,661,143,216);
            if (!painting && (rightClick ? hit.Contains(cursor) : Clicked(hit)))
            {
                InspectDeckCard(id);
                return true;
            }
            if (!painting) continue;
            var related = collection.Entries[id];
            bool special = deckFrames.CanDrawPathway(related.Definition, related.Artwork);
            var frame = special ? Center(x,644,124,186) : Center(x,650,119,166);
            DrawCardFace(frame,related,collection.Cards[id],DeckHot(hit));
            Label(Center(x,754,145,31),related.Name,related.Name.Length > 7 ? 14 : 16,DeckHot(hit) ? Copper : Sepia,true);
        }
        return false;
    }

    // 预览独立滚动。翻阅完整档案或相关卡牌后，仍回到同一段说明。
    private void DrawAbilityText(DeckArchiveEntry entry, bool showRelated)
    {
        var area = abilityTextArea;
        area.Place(new Rect(666,275,684,showRelated ? 228 : 447),1364);
        (archiveType ??= new ArchiveTypography()).Begin();
        BeginPage(area);
        try
        {
            float w = area.View.width, y = -area.Offset;
            y += Paragraph(new Rect(1,y,w-2,0),entry.RichDescription,19,Sepia,rich:true);
            // 衍生牌特有的词条跟在牌后面，避免把「消逝」等规则读作能力本身的限制。
            void Glossary(int first, int end)
            {
                if (first >= end) return;
                Rule(w/2,y+12,w-26,Copper);
                y += 22;
                for (int i = first; i < end; i++)
                {
                    float h = Paragraph(new Rect(0,y,120,0),entry.Keywords[i].Name,17,Copper,true);
                    y += Mathf.Max(h,Paragraph(new Rect(126,y,w-128,0),entry.KeywordDescriptions[i],17,Sepia,rich:true)) + 7;
                }
            }
            Glossary(0,entry.KeywordIds.Length);
            // 跳转后首张衍生牌从正文区上沿开始，略去分隔线及其上下间距。
            derivativesTop = y + area.Offset + 2 * DerivativeGap;
            y = DrawDerivatives(entry,y,w);
            Glossary(entry.KeywordIds.Length,entry.Keywords.Count);
            area.Resize(y+area.Offset+5);
        }
        finally { EndPage(); archiveType.End(); }
        DrawRail(area);
    }
}
