using Mysterious_Cards.Cards;
using UnityEngine;

internal sealed partial class GameFlow
{
    private readonly ScrollArea libraryArea = new();
    private const int LibraryPitch = 94, LibraryHeight = 84;

    private static Rect LibraryView(DeckLayout page) =>
        Rect.MinMaxRect(page.List.x,238,page.List.xMax,804);

    internal static Rect LibraryRow(int index, float offset = 0)
    {
        var view = LibraryView(EditorLayout);
        return new Rect(view.x,view.y + index * LibraryPitch - offset,view.width,LibraryHeight);
    }

    internal static Rect LibraryDelete(Rect row) => Center(row.xMax-28,row.y+64,48,30);

    private void LayoutLibrary()
    {
        libraryArea.Place(LibraryView(layout),layout.ListRail);
        libraryArea.Resize(Mathf.Max(0,(SavedCount-1)*LibraryPitch + LibraryHeight));
    }

    private void DrawLibrary()
    {
        var page = layout;
        var view = libraryArea.View;
        Fill(Rect.MinMaxRect(view.x-18,116,page.Divider,892),SoftShade);
        Fill(new Rect(page.Divider,117,1,771),Rim);
        if (Keycap(Center(page.Mid,150,view.width-8,56),"＋  新建套牌",true,20,enabled:!collection.ReadOnly))
        {
            changingAbility = false;
            hovered = null;
            Navigate(Page.DeckMode);
            return;
        }
        if (Keycap(Center(page.Mid,849,166,50),"返回大厅",size:17)) { DeckBack(); return; }

        Caption(Center(view.x+46,210,92,34),"我的套牌",19,Paper);
        Rule(view.center.x+12,210,view.width-178,Rim);
        Caption(Center(view.xMax-31,210,62,32),$"{SavedCount} 套",16,Gold);
        if (SavedCount == 0)
        {
            Seal(Center(page.Mid,435,110,114),5);
            Caption(Center(page.Mid,523,view.width,38),collection.ReadOnly ? "无法读取套牌" : "还没有套牌",21,Paper);
            Label(Center(page.Mid,561,view.width,34),collection.ReadOnly ? "原存档已保留" : "点击上方「新建套牌」开始构筑",15,Muted);
            return;
        }

        DrawRail(libraryArea);
        if (painting) BeginPage(libraryArea);
        for (int i=(int)(libraryArea.Offset/LibraryPitch); i<SavedCount; i++)
        {
            var row = LibraryRow(i,libraryArea.Offset);
            if (row.y >= view.yMax) break;
            var deck = collection.Records[i];
            var remove = LibraryDelete(row);
            if (!painting)
            {
                if (!view.Contains(cursor) || !row.Contains(cursor)) continue;
                if (remove.Contains(cursor))
                {
                    if (Clicked(remove))
                    {
                        hovered = null;
                        deleteTarget = deck;
                        popup = Popup.Delete;
                    }
                }
                else if (Clicked(row) && collection.Edit(deck.id)) BeginEditor();
                return;
            }
            bool hot = view.Contains(cursor) && DeckHot(row);
            bool deleting = hot && remove.Contains(cursor);
            row.position -= view.position;
            DrawLibraryRow(row,deck,hot && !deleting,deleting);
        }
        if (painting) EndPage();
    }

    // 取整套牌（含晋升备牌）中最稀有的立绘。同级按原顺序，避免封面随筛选变化。
    private DeckArchiveEntry LibraryPortrait(DeckCollection.Record deck)
    {
        DeckArchiveEntry cover = null;
        void Consider(string[] ids)
        {
            foreach (string id in ids)
                if (id != null && collection.Entries.TryGetValue(id,out var entry) && entry.Artwork &&
                    (cover == null || entry.Card.CardRarity > cover.Card.CardRarity))
                    cover = entry;
        }
        Consider(deck.sequence9);
        Consider(deck.sequence8);
        Consider(deck.sequence7);
        return cover;
    }

    private void DrawLibraryRow(Rect row, DeckCollection.Record deck, bool hot, bool deleting)
    {
        Color background = hot ? (Color)new Color32(19,54,66,255) : Ink;
        Color status = deck.Playable ? Mint : deck.Missing ? Rose : Gold;
        Frame(row,hot ? Mint : Rim,background,hot ? 2 : 1);

        // 封面沿用卡图的构筑裁切位置。空草稿及已移除的卡图回退到初始能力。
        var entry = LibraryPortrait(deck);
        if (entry != null)
        {
            float width = row.width * .49f;
            DrawDeckStrip(new Rect(row.xMax-width-2,row.y+2,width,row.height-4),entry,background);
            if (deck.name.Length > 9)
                Fill(new Rect(row.xMax-width-2,row.y+2,width,34),new Color32(6,9,18,140));
        }
        else
        {
            var portrait = deckSetup.heroArtwork;
            foreach (var option in abilities)
                if (option.Id == deck.ability && option.Artwork) { portrait = option.Artwork; break; }
            Portrait(new Rect(row.xMax-82,row.y+2,80,80),portrait,.42f);
        }

        Seal(Center(row.x+19,row.y+20,26,32),9);
        text.alignment = TextAnchor.MiddleLeft;
        Caption(new Rect(row.x+36,row.y+5,row.width-45,29),deck.name,deck.name.Length > 11 ? 15 : 18,hot ? Glow : Paper);
        Caption(new Rect(row.x+37,row.y+33,row.width-47,21),deck.AbilityName,14,Muted,false);
        Caption(new Rect(row.x+37,row.y+54,64,24),deck.Playable ? "可对战" : deck.Missing ? "缺牌" : "草稿",14,status);
        Caption(new Rect(row.x+100,row.y+54,80,24),$"{deck.Total} / {DeckDraft.Capacity(9)}",14,Paper);
        text.alignment = TextAnchor.MiddleCenter;

        var remove = LibraryDelete(row);
        Frame(remove,deleting ? Rose : Rim,Ink);
        Label(remove,"删除",14,deleting ? Rose : Muted);
    }
}
