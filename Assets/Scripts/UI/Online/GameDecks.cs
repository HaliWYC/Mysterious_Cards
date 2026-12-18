using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed partial class GameFlow
{
    private string draftKey;
    internal string DraftKey { get => draftKey ?? CollectionKey("DeckStudio.Draft.v1"); set => draftKey = value; }
    internal DeckDraft Draft => collection?.Draft;
    internal int DraftSequence { get; private set; } = 9;
    internal string DetailId { get; private set; }
    internal int PoolCount => pool?.Count ?? 0;

    private CombatSetup_SO deckSetup;
    private CombatUI deckUI;
    private DeckCollection collection;
    private readonly DeckDraftFilter Filter = new();
    private List<DeckDraftCard> pool, included;
    private static readonly string[] Stages = { "占卜家", "小丑", "魔术师" };
    private enum Popup { None, Filters, Sequence, Rename, Delete, Exit, Dismantle, Surplus }
    private Popup popup;
    private int category = -1;
    private bool descending, dirty, inSearch, selectAll;
    private string composition = "";
    private string hovered;
    private Rect hoveredFrame;
    private double hoverStart;
    private bool rightClick;
    // 保持五列两行。宽屏增加左栏和列间空间，卡图与框等比缩放，输入与绘制共用坐标。
    internal readonly struct DeckLayout
    {
        private const int GridTop = 238, BasicHeight = 244, PathwayHeight = 270;
        internal const int TitleHeight = 24, ReasonHeight = 18;
        internal const int Row = 4 + PathwayHeight + TitleHeight + ReasonHeight, ToolbarY = 211;
        internal readonly Rect List, Grid;
        internal readonly float Divider, Pitch, ArtScale;
        internal float Mid => List.center.x + 13;
        internal float TabStep => (List.width + 14) / 3;
        internal float GridRail => Grid.xMax + 12;
        internal float ListRail => List.xMax + 12;
        internal Rect FilterButton => Center(Grid.x+46,ToolbarY,92,43);
        internal Rect SurplusButton => Center(Grid.x+40,150,72,57);
        internal Rect SequenceButton => Center(Grid.xMax-144,ToolbarY,146,43);
        internal Rect SequenceChoice(int? seq)
        {
            int i = 9 - seq.GetValueOrDefault();
            float x = SequenceButton.center.x;
            return seq.HasValue ? Center(x + (i%2 == 0 ? -42 : 42), 334+i/2*48,81,44)
                : Center(x,284,167,44);
        }
        // 优先贴右下角。常规单位给生命让位，有护甲时把文稿放在生命左侧。
        internal static Rect CraftHint(Rect hit, bool unit = false, bool armor = false)
        {
            if (!unit || hit.height == PathwayHeight) return Center(hit.xMax-20,hit.yMax-21,38,38);
            return armor ? Center(hit.xMax-68,hit.yMax-26,38,38) : Center(hit.xMax-21,hit.yMax-67,38,38);
        }
        internal Rect Reset => Center(Grid.xMax-28,ToolbarY,67,43);
        internal Rect SearchBox => Rect.MinMaxRect(Grid.x+186,ToolbarY-21,Grid.xMax-228,ToolbarY+21);
        internal float FeeX(int i) => Mathf.Lerp(Grid.x+274, Grid.xMax-24, i/10f);
        internal float CardX(int col) => Grid.x + (col+.5f)*Pitch;
        // 对齐底边和卡名，让徽记往上伸，给专属框内的立绘留出与基础框相近的空间。
        private float CardBottom(int row) => Grid.y + row*Row + 3 + PathwayHeight;
        internal float CardTitleY(int row) => CardBottom(row) + TitleHeight/2f;
        internal Rect CardFrame(int col, int row, bool pathway)
        {
            float h = pathway ? PathwayHeight : (CardManager.FrameSet.ArtHeight + 2*CardManager.FrameSet.Edge)*ArtScale;
            float w = pathway ? h*CardManager.PathwayFrameAspect : (CardManager.FrameSet.ArtWidth + 2*CardManager.FrameSet.Edge)*ArtScale;
            return Center(CardX(col), CardBottom(row)-h/2, w, h);
        }
        internal float CardY(int row) => CardFrame(0,row,false).center.y;

        internal DeckLayout(float width)
        {
            float extra = Mathf.Clamp((width - 1440) / 2, 0, 230);
            Divider = 382 - .44f * extra;
            List = Rect.MinMaxRect(40-extra, 330, Divider-44, 804);
            Grid = Rect.MinMaxRect(Divider+20, GridTop, 1378+extra, GridTop+Row*2);
            Pitch = Grid.width/5;
            ArtScale = Mathf.Min((float)BasicHeight/(CardManager.FrameSet.ArtHeight+2*CardManager.FrameSet.Edge),
                (Pitch-16)/(CardManager.FrameSet.ArtWidth+2*CardManager.FrameSet.Edge));
        }
    }
    internal static DeckLayout EditorLayout => new(Screen.width / UiScale);
    private DeckLayout layout = new(1440);
    private bool CollectionScreen => ScreenPage is Page.DeckLibrary or Page.Decks;
    private Rect FilterButton => layout.FilterButton;
    private Rect SearchBox => layout.SearchBox;
    private readonly ScrollArea cardsArea = new();
    private readonly ScrollArea listArea = new();
    private readonly CardManager.FrameSet deckFrames = new();
    private ScrollArea dragging;

    internal void BindHall(CombatSetup_SO setup, CombatUI ui)
    {
        deckSetup = setup;
        deckUI = ui;
        if (collection == null) return;
        if (CollectionScreen) LayoutEditor();
#if UNITY_EDITOR
        // Play 中 Inspector 允许调整等级。仅在变化时更新草稿、筛选与上限，绝不自动保存。
        if (collection.RefreshRarities() && pool != null)
        {
            pressed = null;
            if (popup is Popup.Dismantle or Popup.Surplus) DeckBack();
            RefreshPool(keepPosition:true);
            RefreshList();
            if (ScreenPage != Page.DeckLibrary && collection.Skipped > 0)
            {
                dirty = true;
                Notify($"档案等级已变化，草稿中已跳过 {collection.Skipped} 张超限副本");
            }
        }
#endif
    }

    private void LayoutEditor()
    {
        layout = EditorLayout;
        cardsArea.Place(layout.Grid,layout.GridRail);
        listArea.Place(layout.List,layout.ListRail);
        if (ScreenPage == Page.DeckLibrary) LayoutLibrary();
    }

    private void OpenDecks()
    {
        try
        {
            if (Wallet.ReadOnly) { Notify("本机收藏无法读取，请重新载入游戏"); return; }
            if (Wallet.Results.Length != 0) { Notify("上次祈祷尚未结束，请先到祈祷桌翻开并收取档案"); return; }
            collection = new DeckCollection(deckSetup, deckUI, DraftKey, Wallet);
            LoadPathwayStrips();
            abilities = DeckAbilityInfo.Read(deckSetup, collection.Terms);
            promotionAbilities.Clear();
            if (deckSetup.p1Hero.sequence)
                foreach (var sequence in deckSetup.p1Hero.sequence.Promotions())
                    if (sequence.Candidates is { Count: > 0 })
                        promotionAbilities[(int)sequence.Rank] = DeckAbilityInfo.Read(deckSetup, collection.Terms, sequence);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Notify("无法读取套牌，请检查卡牌配置");
            return;
        }
        cardsArea.Offset = libraryArea.Offset = 0;
        descending = false;
        Filter.Reset();
        ShowLibrary();
        if (collection.ReadOnly) Notify("套牌存档版本不兼容或文件损坏，已保留原存档，暂时无法保存");
    }

    private void BeginEditor()
    {
        Navigate(Page.Decks);
        LayoutEditor();
        dirty = false;
        DetailId = null;
        popup = Popup.None;
        RefreshPool(keepPosition:true);
        SwitchStage(9);
        if (collection.Skipped > 0) Notify($"已跳过 {collection.Skipped} 张缺少或不符合条件的档案，原套牌保留至重新保存", 4);
    }

    private void SwitchStage(int sequence)
    {
        DraftSequence = sequence;
        listArea.Offset = 0;
        hovered = null;
        RefreshList();
    }

    private void RefreshPool(bool keepPosition = false)
    {
        hovered = null;
        if (!keepPosition) cardsArea.Offset = 0;
        pool = Draft.Pool(Filter, descending);
        cardsArea.Resize((pool.Count + 4) / 5 * DeckLayout.Row);
    }

    private void RefreshList()
    {
        included = Draft.Selected(DraftSequence);
        listArea.Resize(included.Count * 41);
    }

    private void ChangeCopies(string id, bool add)
    {
        if (ScreenPage != Page.Decks) return;
        if (!(add ? Draft.Add(DraftSequence, id) : Draft.Remove(DraftSequence, id))) return;
        dirty = true;
        RefreshList();
        if (add) listArea.Show(included.FindIndex(c => c.Id == id) * 41, 41);
    }

    private void DeckBack()
    {
        if (Trading) return;
        if (popup != Popup.None)
        {
            FocusSearch(false);
            popup = Popup.None;
            category = -1;
            return;
        }
        if (inSearch) { FocusSearch(false); return; }
        if (abilityDetail != null) { abilityDetail = null; ResetArchive(); return; }
        if (DetailId != null) { DetailId = null; hovered = null; return; }
        switch (ScreenPage)
        {
            case Page.DeckLibrary:
                included = pool = null;
                collection = null;
                abilities = null;
                promotionAbilities.Clear();
                pathwayRows.Clear();
                pathwayHeaders.Clear();
                Navigate(Page.Home);
                break;
            case Page.DeckPromotion: Navigate(Page.Decks); break;
            case Page.DeckAbility:
                Navigate(changingAbility ? Page.Decks : Page.DeckPath);
                changingAbility = false;
                break;
            case Page.DeckPath: Navigate(Page.DeckMode); break;
            case Page.DeckMode: ShowLibrary(); break;
            default:
                if (dirty) popup = Popup.Exit;
                else ShowLibrary();
                break;
        }
    }

    private void ShowLibrary()
    {
        FocusSearch(false);
        dragging = null;
        popup = Popup.None;
        changingAbility = dirty = false;
        // 关闭编辑只清空内存中的草稿，浏览与拆解不应再引用刚才的套牌。
        collection.EndEdit();
        Navigate(Page.DeckLibrary);
        LayoutEditor();
        SwitchStage(9);
        RefreshPool(keepPosition:true);
    }

    private void SaveDraft(bool exit)
    {
        if (!collection.Save()) { Notify("草稿未保存，已保留原存档"); return; }
        dirty = false;
        if (exit) ShowLibrary();
        else Notify(Draft.Total(9) == DeckDraft.Capacity(9) ? "套牌已保存，可用于好友房间" : "草稿已保存，配满 24 张后可用于好友房间", 1.8f);
    }

    private void FocusSearch(bool focus)
    {
        if (inSearch == focus) return;
        inSearch = focus;
        selectAll = false;
        composition = "";
        if (keyboard == null) return;
        if (focus) keyboard.onIMECompositionChange += Composing;
        else keyboard.onIMECompositionChange -= Composing;
        keyboard.SetIMEEnabled(focus);
        if (focus) keyboard.SetIMECursorPosition(new Vector2(Screen.width, Screen.height) / 2
            + ((popup == Popup.Rename ? new Vector2(507,427) : SearchBox.position) + new Vector2(42, 42) - new Vector2(720,450)) * UiScale);
    }

    private void Composing(UnityEngine.InputSystem.LowLevel.IMECompositionString value) => composition = value.ToString();

    private void SearchCharacter(char ch)
    {
        if (!inSearch || char.IsControl(ch) || keyboard.ctrlKey.isPressed ||
            keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed) return;
        SetInput((selectAll ? "" : InputValue) + ch);
    }

    private string InputValue => popup == Popup.Rename ? renameBuffer : Filter.Search;

    private void SetInput(string value)
    {
        selectAll = false;
        if (popup == Popup.Rename) renameBuffer = value.Substring(0, Math.Min(value.Length, 15));
        else
        {
            Filter.Search = value.Substring(0, Math.Min(value.Length, 40));
            RefreshPool();
        }
    }

    private void SearchKeys()
    {
        if (!inSearch || keyboard == null || composition.Length > 0) return;
        bool command = keyboard.ctrlKey.isPressed || keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed;
        if (command && keyboard.aKey.wasPressedThisFrame) selectAll = true;
        else if (command && keyboard.vKey.wasPressedThisFrame)
        {
            var pasted = GUIUtility.systemCopyBuffer.Trim().Replace('\n',' ').Replace('\r',' ');
            SetInput((selectAll ? "" : InputValue) + pasted);
        }
        else if (keyboard.backspaceKey.wasPressedThisFrame || keyboard.deleteKey.wasPressedThisFrame)
        {
            var s = InputValue;
            SetInput(selectAll || s.Length < 2 ? "" : s.Substring(0, s.Length - 1));
        }
        else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            if (popup == Popup.Rename) ApplyName();
            else FocusSearch(false);
        }
    }

    private bool DeckHot(Rect r) => popup == Popup.None && Hot(r) && dragging == null;

    private bool HandleDeckInput(Pointer pointer)
    {
        if (Trading) { pressed = null; return true; }
        rightClick = Mouse.current?.rightButton.wasPressedThisFrame == true;
        if ((down || rightClick) && popup != Popup.Rename) FocusSearch(false);
        if (dragging != null)
        {
            dragging.Drag(cursor.y);
            if (!pointer.press.isPressed) dragging = null;
            return true;
        }
        if (panel != HallPanel.None) return false;
        if (rightClick && popup != Popup.None) { DeckBack(); return true; }
        if (popup == Popup.Rename) { SearchKeys(); return false; }
        if (popup != Popup.None) return false;
        float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
        if (abilityDetail != null || DetailId != null)
        {
            if (rightClick) { DeckBack(); return true; }
            return Scroll(bodyArea, wheel) || Scroll(wordsArea, wheel);
        }
        if (ScreenPage is Page.DeckPath or Page.DeckAbility or Page.DeckPromotion)
        {
            if (rightClick && ScreenPage == Page.DeckPath) { DeckBack(); return true; }
            if (Scroll(pathwayArea, wheel)) return true;
            if (ScreenPage == Page.DeckPath) return false;
            if (!rightClick) return Scroll(abilityArea, wheel) || Scroll(abilityTextArea, wheel);
            if (!DrawAbilityGroups() && !DrawRelatedCards(PreviewAbility.RelatedIds)) DeckBack();
            return true;
        }
        if (!CollectionScreen)
        {
            if (rightClick) DeckBack();
            return rightClick;
        }
        SearchKeys();
        if (rightClick)
        {
            pressed = null;
            DrawDeckGrid();
            if (DetailId == null && ScreenPage == Page.Decks) DrawDeckList();
            return true;
        }
        return Scroll(cardsArea, wheel) || Scroll(ScreenPage == Page.DeckLibrary ? libraryArea : listArea, wheel);
    }

    private sealed class ScrollArea
    {
        internal Rect View { get; private set; }
        internal Rect Rail { get; private set; }
        internal float Offset, Max;
        internal ScrollArea() { }
        internal ScrollArea(Rect view, float x) => Place(view,x);
        internal void Place(Rect view, float x)
        {
            View = view;
            Rail = new Rect(x - 11, view.y + 13, 22, view.height - 26);
        }
        internal void Resize(float height)
        {
            Max = Mathf.Max(0, height - View.height);
            Offset = Mathf.Clamp(Offset, 0, Max);
        }
        internal void Show(float y, float height) => Offset = Mathf.Clamp(
            Mathf.Clamp(Offset, y + height - View.height, y), 0, Max);
        internal void Drag(float y) => Offset = Mathf.InverseLerp(Rail.y, Rail.yMax, y) * Max;
    }

    private bool Scroll(ScrollArea area, float wheel)
    {
        if (area.Max <= 0) return false;
        if (down && area.Rail.Contains(cursor))
        {
            dragging = area;
            pressed = null;
            area.Drag(cursor.y);
            return true;
        }
        if (wheel == 0 || !(area.View.Contains(cursor) || area.Rail.Contains(cursor))) return false;
        hovered = null;
        if (area == pathwayArea) { ScrollPathways(wheel > 0); return false; }
        float amount = area == cardsArea ? DeckLayout.Row / 2 : area == abilityArea ? 120 : 55;
        area.Offset = Mathf.Clamp(area.Offset - Mathf.Clamp(wheel, -1, 1) * amount, 0, area.Max);
        return false;
    }

    private void DrawRail(ScrollArea area)
    {
        if (!painting || area.Max <= 0) return;
        float x = area.Rail.center.x, y = area.Rail.y + area.Rail.height * area.Offset / area.Max;
        Fill(Center(x, area.Rail.center.y, 2, area.Rail.height), Rim);
        Diamond(x,y,16,Ink);
        Diamond(x,y,13,Gold);
        Diamond(x,y,10,area.Rail.Contains(cursor) || dragging == area ? Paper : Rose);
    }

    private void DrawDecks(Rect bounds, Action quit)
    {
        var hall = deckUI.hall;
        if (!painting && panel != HallPanel.None) { DrawPanel(bounds, hall, quit); return; }
        if (!painting && popup != Popup.None) { DrawDeckPopup(bounds); return; }
        HeaderControls(bounds, out var profile, out var archive, out var settings);
        if (Clicked(profile)) panel = HallPanel.Profile;
        if (Clicked(archive)) panel = HallPanel.Archive;
        if (Clicked(settings)) panel = HallPanel.Settings;
        if (painting)
        {
            Fill(new Rect(bounds.xMin,bounds.yMin,bounds.width,109), Shadow);
            Fill(new Rect(bounds.xMin,bounds.yMin+108,bounds.width,1),Rim);
            DrawPlayer(profile, deckSetup.heroArtwork, hall.playerName);
            DrawTool(archive, false);
            DrawTool(settings, true);
            string heading = abilityDetail != null ? "能 力 档 案" : DetailId != null ? "卡 牌 档 案" : ScreenPage switch
            {
                Page.DeckLibrary => "档 案 馆",
                Page.DeckPromotion => "晋 升 能 力",
                Page.Decks => "套 牌 构 筑",
                _ => changingAbility ? "更 换 能 力" : "新 建 套 牌"
            };
            float center = Mathf.Min(720, bounds.xMax - 750);
            if (abilityDetail != null || DetailId != null)
                (archiveType ??= new ArchiveTypography()).Begin();
            Caption(Center(center, profile.center.y,250,57), heading, 28, Paper);
        }
        if (abilityDetail != null)
        {
            try { DrawAbilityArchive(); }
            finally { archiveType?.End(); }
        }
        else if (DetailId != null)
        {
            try { DrawArchivePage(); }
            finally { archiveType?.End(); }
        }
        else if (!CollectionScreen) DrawSetup();
        else
        {
            var page = ScreenPage;
            if (page == Page.DeckLibrary) DrawLibrary();
            else DrawDeckList();
            if (!painting && (ScreenPage != page || popup != Popup.None || abilityDetail != null)) return;
            DrawDeckToolbar();
            DrawDeckGrid();
            DrawCardHint();
        }
        if (painting) DrawBalances(hall, archive, settings);
        if (painting && popup != Popup.None) DrawDeckPopup(bounds);
        if (panel != HallPanel.None) DrawPanel(bounds, hall, quit);
    }

    private void DrawDeckList()
    {
        float mid = layout.Mid, width = layout.List.width;
        Fill(Rect.MinMaxRect(layout.List.x-18,116,layout.Divider,892),SoftShade);
        Fill(new Rect(layout.Divider,117,1,771),Rim);
        var title = Center(mid,141,width+10,35);
        Seal(Center(title.x+14,142,37,40),9);
        Caption(Center(mid,141,width-53,34), collection.Name, collection.Name.Length > 11 ? 16 : 20,
            DeckHot(title) ? Glow : Paper);
        Seal(Center(title.xMax-14,141,28,30),7);
        if (Clicked(title))
        {
            popup = Popup.Rename;
            renameBuffer = collection.Name;
            FocusSearch(true);
            selectAll = true;
            return;
        }
        if (DrawStageAbilities(mid,width)) return;
        for (int i = 0; i < 3; i++)
        {
            int seq = 9 - i;
            float x = mid + (i-1) * layout.TabStep;
            var tab = Center(x,245,layout.TabStep-8,104);
            int count = Draft.Total(seq), max = DeckDraft.Capacity(seq);
            bool active = DraftSequence == seq;
            if (active || DeckHot(tab))
            {
                Fill(tab, SoftShade);
                Fill(Center(x,296,88,2),active ? Gold : Rim);
            }
            var gem = Center(x,218,39,43);
            Seal(gem,8);
            Seal(gem,active ? 12 : 9,(float)count/max);
            Caption(Center(x,250,80,25), Stages[i], 18, active ? Glow : Paper);
            Caption(Center(x,275,80,24), $"{count} / {max}", 15, count == max ? Mint : active ? Glow : Muted);
            if (Clicked(tab)) { SwitchStage(seq); return; }
        }
        Rule(mid,304,width-24,Rim);
        if (included.Count == 0)
        {
            Seal(Center(mid,492,116,116), 5);
            Caption(Center(mid,583,279,40), DraftSequence == 9 ? "初始牌组" : Stages[9-DraftSequence] + "晋升套牌",22,Gold);
            string help = pool.Count == 0 ? "尚未加入卡牌" :
                !pool.Any(c => c.Sequence == DraftSequence) ? "当前没有本序列档案" :
                !pool.Any(c => c.Sequence == DraftSequence && c.Owned > 0) ? "通过编纂或祈祷获得档案" : "点击右侧卡面加入套牌";
            Label(Center(mid,625,284,35),help,16,Muted);
        }
        else
        {
            DrawRail(listArea);
            if (painting) BeginPage(listArea);
            for (int i = 0; i < included.Count; i++)
            {
                float y = 21 + i * 41 - listArea.Offset;
                if (y < -20 || y > listArea.View.height + 20) continue;
                var c = included[i];
                var hit = Center(listArea.View.center.x, listArea.View.y + y, listArea.View.width, 40);
                if (!painting)
                {
                    if (!listArea.View.Contains(cursor)) continue;
                    if (rightClick && hit.Contains(cursor)) { InspectDeckCard(c.Id); return; }
                    if (Clicked(hit)) { ChangeCopies(c.Id,false); return; }
                    continue;
                }
                bool hot = DeckHot(hit) && listArea.View.Contains(cursor);
                Color background = hot ? new Color32(23,56,63,255) : Ink;
                Color edge = Color.Lerp(Ink,CardManager.FrameColor(c.Rarity),hot ? 1 : .62f);
                Frame(new Rect(0,y-19,hit.width,38),edge,background);
                float end = hit.width - 31;
                int nameSize = c.Name.Length > 7 ? 15 : 17;
                // 长牌名只与渐变最暗的部分重叠，避免遮住人物面部。
                float start = Mathf.Max(end - hit.width*.47f, 62 + Mathf.Min(c.Name.Length * nameSize, 137) - 12);
                DrawDeckStrip(new Rect(start,y-18,end-start,36), collection.Entries[c.Id], background);
                Fill(new Rect(end,y-18,1,36),edge);
                Label(Center(16,y,28,34),c.Cost.Gold.ToString(),18,Glow,true);
                Label(Center(43,y,28,34),c.Cost.Spirituality.ToString(),18,BlueInk,true);
                text.alignment = TextAnchor.MiddleLeft;
                Caption(new Rect(62,y-17,137,34),c.Name,nameSize,Paper,false);
                text.alignment = TextAnchor.MiddleCenter;
                if (c.Limit == 1) Seal(Center(end+15,y,28,28),14);
                else Caption(Center(end+15,y,30,34),Draft.Count(c.Id).ToString(),18,Gold);
            }
            if (painting) EndPage();
        }
        if (Keycap(Center(mid-106,849,77,48),"返回",size:16)) { DeckBack(); return; }
        if (Keycap(Center(mid-20,849,80,48),"撤销",size:16,enabled:Draft.CanUndo))
        {
            int seq = Draft.Undo();
            if (seq != DraftSequence) SwitchStage(seq);
            else RefreshList();
            dirty = true;
        }
        if (Keycap(Center(mid+84,849,119,48),Draft.Total(9) == DeckDraft.Capacity(9) ? "保存套牌" : "保存草稿",true,16,enabled:!collection.ReadOnly))
            SaveDraft(false);
    }

    private void DrawDeckToolbar()
    {
        var grid = layout.Grid;
        const int bar = DeckLayout.ToolbarY;
        Fill(new Rect(grid.x-6,grid.y-3,grid.width+26,1),Rim);
        if (Keycap(layout.SurplusButton,"",icon:0))
        {
            popup = Popup.Surplus;
            return;
        }
        Caption(Center(grid.x+126,150,85,36),"标  准",21,Paper);
        if (Keycap(FilterButton,"筛选",popup == Popup.Filters || HasFilters(),17,4))
        {
            category = -1;
            popup = Popup.Filters;
            return;
        }
        if (Keycap(Center(grid.x+137,bar,77,43),descending ? "Z–A" : "A–Z"))
        {
            descending = !descending;
            RefreshPool();
        }
        for (int row = 0; row < 2; row++)
        {
            float y = 131 + row * 38;
            var values = row == 0 ? Filter.Gold : Filter.Spirit;
            Color tint = row == 0 ? Glow : BlueInk;
            Caption(Center(grid.x+210,y,70,31),row == 0 ? "金镑" : "灵性",18,tint);
            for (int i = 0; i <= 10; i++)
            {
                var rect = Center(layout.FeeX(i),y,61,37);
                bool selected = values.Contains(i);
                if (selected || DeckHot(rect))
                {
                    Fill(Center(rect.center.x,y,56,35), selected ? tint : SoftShade);
                    Fill(Center(rect.center.x,y+17,56,2),tint);
                }
                Label(rect,i == 10 ? "10+" : i.ToString(),18,selected ? Ink : tint,true);
                if (!Clicked(rect)) continue;
                if (!values.Add(i)) values.Remove(i);
                RefreshPool();
            }
        }

        Fill(SearchBox,SoftShade);
        Fill(new Rect(SearchBox.x,SearchBox.yMax,SearchBox.width,1),inSearch ? Glow : Rim);
        Seal(Center(SearchBox.x+28,bar,32,32),2);
        if (Clicked(SearchBox)) FocusSearch(true);
        string query = Filter.Search + composition;
        var queryBox = Rect.MinMaxRect(SearchBox.xMin + 52, SearchBox.yMin, SearchBox.xMax - 72, SearchBox.yMax);
        if (selectAll) Fill(Center(queryBox.center.x,bar,queryBox.width,26),Rim);
        if (inSearch && Now % 1 < .55) query += "|";
        text.alignment = TextAnchor.MiddleLeft;
        Label(queryBox,query.Length == 0 && !inSearch ? "搜索卡名、标签或关键词" : query,17,
            inSearch || query.Length > 0 ? Paper : Muted);
        text.alignment = TextAnchor.MiddleCenter;
        Label(Center(SearchBox.xMax - 36,bar,70,32), $"{PoolCount} 张",16,Gold);
        var sequence = layout.SequenceButton;
        if (Keycap(sequence,Filter.Sequence.HasValue ? $"序列 {Filter.Sequence}   ▾" : "全部序列  ▾",
            popup == Popup.Sequence || Filter.Sequence.HasValue,16))
            popup = Popup.Sequence;
        if (Keycap(layout.Reset,"",icon:3))
        {
            Filter.Reset();
            RefreshPool();
        }
    }

    private static readonly string[] Categories = { "稀有度","卡牌类型","拥有情况","模式","途径" };
    private static readonly string[][] Options =
    {
        new[] { "全部" }.Concat(Enum.GetValues(typeof(CardRarity)).Cast<CardRarity>().Select(CardManager.GradeName)).ToArray(),
        new[] { "全部","单位","魔法" },
        new[] { "全部","未拥有","已拥有" },
        new[] { "全部","仅当前模式" },
        new[] { "全部","当前途径","相邻途径","中立" }
    };

    private bool HasFilters() => Filter.Rarity + Filter.Type + Filter.Ownership + Filter.Mode + Filter.Path > 0;

    private ref int Option(int i)
    {
        switch (i)
        {
            case 0: return ref Filter.Rarity;
            case 1: return ref Filter.Type;
            case 2: return ref Filter.Ownership;
            case 3: return ref Filter.Mode;
            default: return ref Filter.Path;
        }
    }

    // 筛选菜单与工具栏按钮左对齐。选项在当前分类下方展开，其他分类随之下移。
    private void DrawFilterMenu()
    {
        const float topInset = 24, rowHeight = 53, optionHeight = 46, footerHeight = 88;
        int count = category < 0 ? 0 : Options[category].Length;
        int columns = count is 2 or 4 ? 2 : 3;
        int rows = (count + columns - 1) / columns;
        var book = new Rect(FilterButton.xMin, FilterButton.yMax + 7, 310,
            topInset + Categories.Length * rowHeight + rows * optionHeight + footerHeight);
        Fill(new Rect(book.x+14,book.y+12,book.width-24,book.height-24),Ink);
        Bind(book,Binding.Book);
        float x = book.center.x, y = book.y + topInset;
        for (int i = 0; i < Categories.Length; i++)
        {
            bool open = category == i;
            var row = new Rect(book.x + 28, y, book.width - 56, rowHeight);
            if (Clicked(row)) { category = open ? -1 : i; return; }
            if (painting)
            {
                int choice = Option(i);
                var color = open || Hot(row) ? Glow : Paper;
                text.alignment = TextAnchor.MiddleLeft;
                Label(new Rect(row.x + 8,y,100,rowHeight),Categories[i],18,color,true);
                text.alignment = TextAnchor.MiddleRight;
                Label(new Rect(row.xMax - 144,y,105,rowHeight),Options[i][choice],16,choice == 0 ? Muted : Mint);
                text.alignment = TextAnchor.MiddleCenter;
                Label(Center(row.xMax-14,row.center.y,28,32),open ? "–" : "+",21,Gold);
            }
            y += rowHeight;
            if (open)
            {
                float w = row.width / columns;
                for (int j = 0; j < count; j++)
                {
                    var button = Center(row.x + (j % columns + .5f) * w,
                        y + (j / columns + .5f) * optionHeight, w-4, optionHeight-5);
                    bool selected = Keycap(button,Options[i][j],j == Option(i) || Hot(button),16);
                    if (i == 0 && j > 0)
                        Fill(Center(button.center.x,button.yMax-7,button.width-28,3),CardManager.FrameColor((CardRarity)(j-1)));
                    if (!selected) continue;
                    Option(i) = j;
                    category = -1;
                    RefreshPool();
                    return;
                }
                y += rows * optionHeight;
            }
            Fill(Center(x,y,row.width,1),Rim);
        }
        var close = Center(x,y+39,144,44);
        if (Keycap(close,"收起",Hot(close)) || (!painting && up && !book.Contains(cursor))) DeckBack();
    }

    private void DrawDeckPopup(Rect bounds)
    {
        if (popup == Popup.Sequence)
        {
            var book = Center(layout.SequenceButton.center.x,395,212,314);
            Bind(book, Binding.Book);
            for (int i = 10; i >= 0; i--)
            {
                int? choice = i == 10 ? (int?)null : i;
                var r = layout.SequenceChoice(choice);
                if (!Keycap(r,choice.HasValue ? $"序列 {i}" : "全部序列",Filter.Sequence == choice || Hot(r),16)) continue;
                Filter.Sequence = choice;
                RefreshPool();
                DeckBack();
                return;
            }
            if (!painting && up && !book.Contains(cursor)) DeckBack();
            return;
        }
        if (popup == Popup.Filters)
        {
            DrawFilterMenu();
            return;
        }

        Fill(bounds,Shadow);
        Bind(Center(720,450,578,408), Binding.Book);
        if (popup is Popup.Dismantle or Popup.Surplus) { DrawDismantleDialog(); return; }
        if (popup is Popup.Delete or Popup.Rename) { DrawRecordDialog(); return; }
        Seal(Center(720,341,96,96),7);
        Caption(Center(720,427,445,51),"保存这次构筑？",29,Glow);
        Label(Center(720,480,460,40),"未满 24 张的套牌会保存为草稿",19,Paper);
        if (Keycap(Center(563,565,140,55),"放弃修改")) { ShowLibrary(); return; }
        if (Keycap(Center(720,565,140,55),"继续编辑")) { DeckBack(); return; }
        if (Keycap(Center(877,565,140,55),"保存并离开",true,enabled:!collection.ReadOnly)) SaveDraft(true);
    }

    // 构筑和祈祷共用立绘、边框及属性锚点。未持有的灰度效果只作用于构筑卡池。
    private void DrawCardFace(Rect frame, DeckArchiveEntry entry, DeckDraftCard c, bool hot,
        bool dim = false, bool locked = false, bool brush = false)
    {
        float x = frame.center.x, y = frame.center.y;
        float inset = frame.height * CardManager.FrameSet.Edge / (CardManager.FrameSet.ArtHeight + 2*CardManager.FrameSet.Edge);
        var face = Rect.MinMaxRect(frame.x+inset,frame.y+inset,frame.xMax-inset,frame.yMax-inset);
        float progress = brush ? TradeProgress : 1;
        bool special = deckFrames.TryDrawPathway(frame, entry.Definition, entry.Artwork,
            hot, pageHeight:pageHeight, grey:dim, action:brush ? -1 : 0, progress:progress);
        if (!special)
        {
            Fill(Center(x+3,y+4,frame.width,frame.height),Shadow);
            if (hot) Frame(Center(x,y,frame.width+5,frame.height+5),Paper,Ink,2);
            else Fill(face,Ink);
            bool rendered = (dim || brush) && DrawManuscriptPortrait(face,entry.Card.Artwork,dim,brush ? -1 : 0,progress);
            if (!rendered) Portrait(face,entry.Card.Artwork);
            Stamp(frame,deckFrames.For(entry.Card),new Rect(0,0,1,1));
            if (dim && !rendered) Fill(face, new Color32(12,21,32,178));
        }
        float sealScale = special ? CardManager.PathwayBounds(frame).width / 205f : Mathf.Min(1,frame.height/(CardManager.FrameSet.ArtHeight + 2*CardManager.FrameSet.Edge));
        float insetStat = 21 * sealScale;
        var costPoint = special ? CardManager.PathwayCost(frame, true) : new Vector2(face.xMax-insetStat, face.y+insetStat);
        if (entry.Card is UnitCardData_SO unit)
        {
            var stat = special ? CardManager.PathwayStat(frame, true) : face.max - new Vector2(insetStat,insetStat);
            ValueSeal(2*x-stat.x,stat.y,2,unit.BaseAttack,sealScale);
            ValueSeal(stat.x,stat.y,3,unit.BaseMaxHealth,sealScale);
            if (unit.BaseArmor > 0) ValueSeal(stat.x,stat.y-36*sealScale,4,unit.BaseArmor,sealScale);
        }
        ValueSeal(2*x-costPoint.x,costPoint.y,0,c.Cost.Gold,sealScale);
        ValueSeal(costPoint.x,costPoint.y,1,c.Cost.Spirituality,sealScale);
        if (locked)
            Seal(Center(x,costPoint.y+2,43*sealScale,45*sealScale),1);
    }

    private void DrawDeckGrid()
    {
        var view = cardsArea.View;
        float cx = view.center.x;
        if (pool.Count == 0)
        {
            bool empty = Filter.Sequence.HasValue && !collection.Cards.Values.Any(c => c.Sequence == Filter.Sequence);
            Bind(Center(cx,550,556,304),Binding.Book);
            Seal(Center(cx,495,114,114),15);
            Caption(Center(cx,590,458,45),empty ? $"暂时没有序列 {Filter.Sequence} 的档案" : "没有符合筛选条件的档案",22,Glow);
            if (Keycap(Center(cx,645,175,45),"重置筛选")) { Filter.Reset(); RefreshPool(); }
            return;
        }
        DrawRail(cardsArea);
        string current = null;
        if (painting) BeginPage(cardsArea);
        int first = (int)(cardsArea.Offset / DeckLayout.Row) * 5;
        const int title = DeckLayout.TitleHeight, note = DeckLayout.ReasonHeight;
        for (int i = first; i < Mathf.Min(first + 15, pool.Count); i++)
        {
            var c = pool[i];
            var entry = collection.Entries[c.Id];
            var hit = layout.CardFrame(i%5, i/5, deckFrames.CanDrawPathway(entry.Definition, entry.Artwork));
            hit.y -= cardsArea.Offset;
            var label = new Rect(hit.x,hit.yMax,hit.width,title+note);
            bool inside = view.Contains(cursor);
            bool hot = inside && (DeckHot(hit) || DeckHot(label));
            bool canCraft = c.Owned == 0 && CanCraft(c);
            var unit = entry.Card as UnitCardData_SO;
            var hintBox = DeckLayout.CraftHint(hit,unit,unit && unit.BaseArmor > 0);
            if (hot) { current = c.Id; hoveredFrame = hit; }
            if (!painting)
            {
                if (!inside) continue;
                if ((rightClick && hot) || Clicked(label) || (ScreenPage == Page.DeckLibrary && Clicked(hit))) { InspectDeckCard(c.Id); return; }
                if (canCraft && hintBox.Contains(cursor))
                {
                    if (Clicked(hintBox)) InspectDeckCard(c.Id);
                    return;
                }
                if (ScreenPage == Page.Decks && c.Sequence == DraftSequence && Clicked(hit))
                {
                    if (c.Owned == 0) InspectDeckCard(c.Id);
                    else ChangeCopies(c.Id,true);
                    return;
                }
                continue;
            }
            var frame = new Rect(hit.position-view.position,hit.size);
            float x = frame.center.x;
            string reason = ScreenPage == Page.Decks ? Draft.BlockReason(DraftSequence,c.Id) : null;
            DrawCardFace(frame, entry, c, hot, c.Owned == 0, reason != null && c.Sequence == DraftSequence && c.Owned > 0,
                Trading && surplusAnimation.Contains(c.Id));
            if (canCraft)
            {
                var icon = new Rect(hintBox.position-view.position,hintBox.size);
                Bind(icon,hot && hintBox.Contains(cursor) ? Binding.Lit : Binding.Key);
                Seal(Center(icon.center.x,icon.center.y,30,30),0);
            }
            float titleY = frame.yMax + title/2f;
            Fill(Center(x,titleY,frame.width,title),hot ? Ink : Shadow);
            Caption(Center(x-18,titleY,frame.width-39,title),c.Name,c.Name.Length > 7 ? 15 : 17,Paper);
            Caption(Center(frame.xMax-21,titleY,42,title),"×"+c.Owned,15,Gold);
            if (reason != null) Caption(Center(x,titleY+(title+note)/2f,frame.width,note),
                c.Sequence == DraftSequence && canCraft ? "可编纂" : reason,14,
                c.Sequence != DraftSequence ? Muted : canCraft ? Mint : Glow);
        }
        if (painting)
        {
            EndPage();
            if (hovered != current) { hovered = current; hoverStart = Now; }
        }
        Fill(Center(cx,view.yMax+1,view.width,1),Rim);
        Caption(Center(cx,view.yMax+15,665,28),ScreenPage == Page.DeckLibrary
            ? "点击档案查看、编纂或拆解    ·    选择左侧套牌开始构筑"
            : "左键卡面加入    ·    左栏点击移除    ·    右键或点击卡名查看档案",16,Paper,false);
    }
}
