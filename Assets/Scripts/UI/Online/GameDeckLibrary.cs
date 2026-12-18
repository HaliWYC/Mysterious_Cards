using System.Collections.Generic;
using UnityEngine;

internal sealed partial class GameFlow
{
    private bool DeckScreen => ScreenPage is Page.Decks or Page.DeckLibrary or Page.DeckMode or Page.DeckPath
        or Page.DeckAbility or Page.DeckPromotion;
    internal int SavedCount => collection?.Records.Count ?? 0;
    internal string DraftName => collection?.Name;
    internal string DraftAbility => collection?.AbilityId;
    private DeckAbilityInfo[] abilities;
    private readonly Dictionary<int,DeckAbilityInfo[]> promotionAbilities = new();
    private DeckAbilityInfo[] AbilityOptions => ScreenPage is Page.DeckAbility or Page.DeckPromotion
        && previewRank != 9 ? promotionAbilities[previewRank] : abilities;
    private readonly ScrollArea abilityArea = new();
    private DeckAbilityInfo abilityDetail;
    private bool changingAbility;
    private string renameBuffer;
    private DeckCollection.Record deleteTarget;
    private static readonly string[] DeckModes = { "低序列", "中序列", "高序列", "完整途径" };
    private static readonly string[] Ranges = { "9 — 7", "6 — 4", "3 — 0", "9 — 0" };
    private static readonly int[] ModeCovers = { 0,4,5,2 };
    private static readonly int[] ModeGems = { 9,11,12,13 };

    private void ApplyName()
    {
        string value = renameBuffer.Trim();
        if (value.Length == 0) return;
        dirty |= value != collection.Name;
        collection.Name = value;
        DeckBack();
    }

    private void DrawRecordDialog()
    {
        bool rename = popup == Popup.Rename;
        Caption(Center(720,341,446,55), rename ? "修改套牌名称" : "删除这套牌？",28,Glow);
        if (rename)
        {
            var field = Center(720,450,422,62);
            Frame(field,Brass,selectAll ? Rim : Ink);
            Label(field,renameBuffer+composition+(Now%1 < .55 ? "|" : ""),22,Paper);
            if (Clicked(field)) selectAll = false;
        }
        else
        {
            Label(Center(720,422,471,47),deleteTarget.name,23,Paper,true);
            Label(Center(720,473,470,42),"删除后无法恢复，收藏中的卡牌会保留",17,Muted);
        }
        if (Keycap(Center(616,545,163,55),"取消",size:19)) { DeckBack(); return; }
        if (!Keycap(Center(824,545,163,55),rename ? "确认" : "确认删除",true,19,
            enabled:!rename || !string.IsNullOrWhiteSpace(renameBuffer))) return;
        if (rename) ApplyName();
        else if (collection.Delete(deleteTarget.id)) ShowLibrary();
        else Notify("删除失败，请重新进入档案馆");
    }

    private void DrawSetup()
    {
        if (Keycap(Center(109,849,142,50),"返回",size:18,icon:6)) { DeckBack(); return; }
        if (ScreenPage != Page.DeckMode)
        {
            DrawPathway();
            return;
        }
        Caption(Center(720,181,600,48),"选择对战模式",26,Glow);
        Rule(470,181,220,Rim);
        Rule(970,181,220,Rim);
        for (int i=0; i<DeckModes.Length; i++)
        {
            float x = 240 + 320*i;
            var r = Center(x,495,272,471);
            bool enabled = i == 0;
            if (enabled && Clicked(r)) { pathwayArea.Offset = 0; Navigate(Page.DeckPath); return; }
            if (!painting) continue;
            Frame(r,enabled ? (DeckHot(r) ? Mint : Gold) : Rim,Ink,enabled ? 2 : 1);
            var art = Center(x,426,260,319);
            ImageCell(art,deckUI.hall.modes,ModeCovers[i],4,5);
            if (!enabled) Fill(art,new Color32(4,12,21,164));
            Seal(Center(x,580,55,66),ModeGems[i]);
            Caption(Center(x,644,228,46),DeckModes[i],25,enabled ? Paper : Muted);
            Label(Center(x,689,234,37),"序列 " + Ranges[i] + (enabled ? "" : "   ·   未开放"),17,enabled ? Glow : Muted);
        }
    }

    private void InspectAbility(DeckAbilityInfo ability)
    {
        if (ability.Archive == null) return;
        FocusSearch(false);
        notice = hovered = null;
        ResetArchive();
        abilityDetail = ability;
    }

    // 晋升能力仅作构筑参考，任何查阅操作都不会写入开局能力或改变草稿。
    private bool DrawStageAbilities(float mid, float width)
    {
        var row = Center(mid,173,width,30);
        if (DraftSequence == 9)
        {
            var current = abilities[collection.AbilityIndex];
            var detail = Center(mid+100,173,63,29);
            Label(detail,"档案",15,DeckHot(detail) ? Mint : Paper);
            Fill(Center(mid+68,173,1,16),Rim);
            var change = Center(mid-34,173,191,30);
            Label(change,"能力   " + current.Name + "   ›",16,DeckHot(change) ? Mint : Gold);
            if (Clicked(detail) || !painting && rightClick && row.Contains(cursor))
            {
                InspectAbility(current);
                return true;
            }
            if (!Clicked(change)) return false;
            changingAbility = true;
            OpenAbilities(Page.DeckAbility);
            return true;
        }

        if (!promotionAbilities.TryGetValue(DraftSequence, out var candidates))
        {
            Label(row,"晋升能力暂未开放",16,Muted);
            return false;
        }
        Label(row,$"查看晋升能力    ·    共 {candidates.Length} 项   ›",16,DeckHot(row) ? Mint : Gold);
        if (!Clicked(row) && (painting || !rightClick || !row.Contains(cursor))) return false;
        OpenAbilities(Page.DeckPromotion);
        return true;
    }

    private void SelectStartingAbility(int index)
    {
        if (ScreenPage != Page.DeckAbility || previewRank != 9 || index < 0 || index >= abilities.Length) return;
        if (!changingAbility)
        {
            collection.New(index);
            BeginEditor();
            return;
        }
        if (collection.AbilityIndex != index)
        {
            if (collection.Name == "占卜家·" + collection.AbilityNames[collection.AbilityIndex])
                collection.Name = "占卜家·" + abilities[index].Name;
            collection.AbilityIndex = index;
            dirty = true;
        }
        Navigate(Page.Decks);
        changingAbility = false;
    }
}
