using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Combat;
using UnityEngine;

// 选择只在当前房间内保留。准备时只发初始牌、晋升备牌和能力 ID，收藏和套牌名留在本机。
internal sealed partial class GameFlow
{
    private DeckCollection.Record roomDeck;
    private IReadOnlyList<DeckCollection.Record> roomChoices;
    private bool choosingRoomDeck;
    private int roomChoicePage;
    private const int ChoicesPerPage = 5;

    private void ClearRoomDeck()
    {
        roomDeck = null;
        roomChoices = null;
        choosingRoomDeck = false;
    }

    private void ReadyWithDeck()
    {
        if (!CanReady) return;
        if (roomDeck != null && !Room.SupportsDecks)
        {
            Notify("房主版本不支持自组套牌，请重新选择测试套牌");
            return;
        }
        if (roomDeck?.sequence8.Length > 0 && !Room.SupportsClownDeck)
        {
            Notify("房主版本不支持小丑备牌，请更新房主版本或选择其他套牌");
            return;
        }
        notice = null;
        Submit(new RoomRequest { Op = "ready", Deck = roomDeck?.sequence9, ClownDeck = roomDeck?.sequence8,
            Ability = roomDeck?.ability });
    }

    private void DrawRoomDeck()
    {
        var r = Center(1031,512,406,65);
        bool canChange = CanReady && (Room.SupportsDecks || roomDeck != null);
        if (canChange && Clicked(r))
        {
            try
            {
                var library = new DeckCollection(deckSetup, deckUI, DraftKey, Wallet);
                roomChoices = library.Records.OrderByDescending(d => d.Playable).ToArray();
                roomChoicePage = roomDeck == null ? 0 :
                    (roomChoices.TakeWhile(d => d.id != roomDeck.id).Count() + 1) / ChoicesPerPage;
                if (roomChoicePage > roomChoices.Count / ChoicesPerPage) roomChoicePage = 0;
                choosingRoomDeck = true;
                notice = null;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Notify("套牌读取失败，请返回大厅检查存档");
            }
        }
        if (!painting) return;
        Frame(r,canChange && Hot(r) ? Mint : Rim,Ink);
        Seal(Center(860,512,42,46),roomDeck == null ? 5 : 9);
        text.alignment = TextAnchor.MiddleLeft;
        Label(new Rect(892,482,252,33),roomDeck?.name ?? "默认测试套牌",
            roomDeck?.name.Length > 12 ? 15 : 18,Paper,true);
        string message = !Room.SupportsDecks ? "房主版本仅支持测试套牌" :
            roomDeck == null ? "开局选择能力" : roomDeck.AbilityName+"   ·   24 + "+roomDeck.sequence8.Length+" 张";
        Label(new Rect(892,515,250,25),message,15,Muted);
        text.alignment = TextAnchor.MiddleCenter;
        if (canChange) Label(Center(1179,512,103,45),"选择套牌",18,Gold,true);
    }

    private void DrawRoomChoices(Rect bounds)
    {
        if (ScreenPage != Page.Lobby || !CanReady) { choosingRoomDeck = false; return; }
        Fill(bounds,Shadow);
        var menu = Center(720,450,700,693);
        Frame(menu,Brass,Ink,2);
        Label(Center(720,164,588,57),"选择对战套牌",29,Paper,true);
        Label(Center(720,215,625,37),"占卜家需配满 24 张，晋升时洗入自选的 0–12 张小丑备牌",17,Muted);
        int first = roomChoicePage * ChoicesPerPage;
        for (int i=0; i<ChoicesPerPage && first+i <= roomChoices.Count; i++)
        {
            int index = first+i;
            var deck = index == 0 ? null : roomChoices[index-1];
            var r = Center(720,289+i*85,601,70);
            bool selected = deck?.id == roomDeck?.id;
            bool playable = deck == null || deck.Playable && Room.SupportsDecks;
            if (playable && Clicked(r))
            {
                roomDeck = deck;
                choosingRoomDeck = false;
                return;
            }
            Frame(r,selected ? Gold : playable && Hot(r) ? Mint : Rim, Navy,selected ? 2 : 1);
            Seal(Center(463,r.center.y,46,48),index == 0 ? 5 : 9);
            text.alignment = TextAnchor.MiddleLeft;
            Label(new Rect(511,r.y+5,337,33),deck?.name ?? "默认测试套牌",19,playable ? Paper : Muted,true);
            Label(new Rect(511,r.y+37,340,26),deck == null ? "开局选择能力" :
                deck.AbilityName+"   ·   "+deck.Total+"/24   ·   小丑 "+deck.sequence8.Length+"/12",16,Muted);
            text.alignment = TextAnchor.MiddleCenter;
            string action = selected ? "已选择" : playable ? "选择" : deck.Missing ? "缺少档案" : deck.Total < 24 ? "未配满" : "不可用";
            Label(Center(943,r.center.y,135,35),action,17,playable ? Gold : Muted);
        }
        if (roomChoices.Count == 0) Label(Center(720,455,566,53),"还没有自组套牌，可在大厅的「档案馆」中新建",18,Muted);
        int pages = roomChoices.Count / ChoicesPerPage + 1;
        if (pages > 1)
        {
            if (Keycap(Center(577,684,124,45),"上一页",enabled:roomChoicePage>0)) roomChoicePage--;
            Label(Center(720,684,123,42),$"{roomChoicePage+1} / {pages}",17,Gold);
            if (Keycap(Center(863,684,124,45),"下一页",enabled:roomChoicePage+1<pages)) roomChoicePage++;
        }
        if (Keycap(Center(720,743,180,51),"取消") || !painting && up && !menu.Contains(cursor))
            choosingRoomDeck = false;
    }
}
