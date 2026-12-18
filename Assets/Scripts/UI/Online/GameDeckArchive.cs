using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed partial class GameFlow
{
    private ArchiveTypography archiveType;
    private readonly ScrollArea bodyArea = new(new Rect(516,176,459,504),990);
    private readonly ScrollArea wordsArea = new(new Rect(1073,235,292,549),1376);
    private static readonly Rect ArchiveBounds = new(25,119,1384,692);

    // 直接进入战场的隔离测试没有大厅对象，只绑定画册纹理，不启动菜单、读档或联网。
    internal GameFlow(CombatSetup_SO setup, CombatUI ui) => BindHall(setup, ui);

    internal void ResetArchive()
    {
        dragging = null;
        pressed = null;
        bodyArea.Offset = wordsArea.Offset = 0;
    }

    internal bool DismissArchive(Vector2 point, Pointer pointer)
    {
        cursor = point;
        down = pointer.press.wasPressedThisFrame;
        up = pointer.press.wasReleasedThisFrame;
        if (dragging != null)
        {
            dragging.Drag(point.y);
            if (!pointer.press.isPressed) dragging = null;
            return false;
        }
        float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
        if (Scroll(bodyArea, wheel) || Scroll(wordsArea, wheel)) return false;
        if (down) pressed = ArchiveBounds.Contains(point) ? null : ArchiveBounds;
        return up && pressed.HasValue && !ArchiveBounds.Contains(point);
    }

    internal void DrawBattleArchive(Rect screen, Font font, DeckArchiveEntry entry)
    {
        painting = true;
        text.font = font;
        (archiveType ??= new ArchiveTypography()).Begin();
        try
        {
            Fill(screen, Shadow);
            Caption(Center(720,69,540,57),entry.Terms.Text("archive.title"),30,Paper);
            DrawOpenBook(entry);
            var live = entry.Live;
            string info = live.Unit == null ? entry.Terms.Text("test.hand") : live.Owner;
            if (!live.IsMaterial)
                info += "    ·    " + string.Format(entry.Terms.Text("test.sequence"), entry.Definition.Sequence);
            Label(Center(734,743,458,39),info,17,Sepia,true);
            Caption(Center(720,848,800,42),entry.Terms.Text("archive.close"),17,Paper,false);
        }
        finally { archiveType.End(); painting = false; }
    }

    private void InspectDeckCard(string id)
    {
        FocusSearch(false);
        notice = null;
        DetailId = id;
        ResetArchive();
        hovered = null;
    }

    private void DrawCardHint()
    {
        if (!painting || popup != Popup.None || panel != HallPanel.None || dragging != null) return;
        if (DeckHot(layout.SurplusButton))
        {
            var help = Center(layout.SurplusButton.x+92,layout.SurplusButton.yMax+26,184,43);
            Bind(help,Binding.Key);
            Label(help,"拆解多余档案",16,Paper);
            return;
        }
        if (DeckHot(layout.Reset))
        {
            var hintRect = Center(layout.Reset.center.x-37,layout.Reset.yMax+25,138,42);
            Bind(hintRect,Binding.Key);
            Label(hintRect,"重置筛选",16,Paper);
            return;
        }
        if (hovered == null || Now - hoverStart < CombatUI.TooltipDelay) return;
        var card = collection.Cards[hovered];
        var entry = collection.Entries[hovered];
        var unit = entry.Card as UnitCardData_SO;
        if (card.Owned == 0 && CanCraft(card) && DeckHot(DeckLayout.CraftHint(hoveredFrame,unit,unit && unit.BaseArmor > 0)))
        {
            var tip = Center(hoveredFrame.center.x,cursor.y-54,196,46);
            Bind(tip,Binding.Key);
            Label(tip,$"编纂需 {RitualInventory.CraftCost(card.Rarity)} 文稿",16,Paper);
            return;
        }
        DrawCardSummary(entry, card, hoveredFrame, layout.Grid.xMax + 24);
    }

    private void DrawCardSummary(DeckArchiveEntry entry, DeckDraftCard card, Rect anchor, float rightEdge)
    {
        string rules = entry.KeywordSummary;
        bool rich = text.richText;
        text.richText = true;
        text.wordWrap = true;
        text.fontSize = 17;
        text.fontStyle = FontStyle.Normal;
        const float width = 426, padding = 33;
        float h = rules.Length == 0 ? 105 : Mathf.Min(700,131+text.CalcHeight(new GUIContent(rules),width-2*padding));
        text.wordWrap = false;
        float x = anchor.xMax + 12;
        if (x + width > rightEdge) x = anchor.xMin - width - 12;
        float y = Mathf.Clamp(cursor.y-74,122,886-h);
        Bind(new Rect(x,y,width,h),Binding.Book);
        Caption(Center(x+width/2,y+38,width-2*padding,33),entry.Name,19,Glow);
        Caption(Center(x+width/2,y+67,width-2*padding,27),
            $"{CardManager.GradeName(card.Rarity)}档案   ·   序列 {card.Sequence}   ·   同名限 {card.Limit} 张",16,CardManager.FrameColor(card.Rarity));
        if (rules.Length > 0) Rule(x+width/2,y+89,width-2*padding,Rim);
        text.alignment = TextAnchor.UpperLeft;
        text.wordWrap = true;
        if (rules.Length > 0) Label(new Rect(x+padding,y+103,width-2*padding,h-123),rules,17,Paper);
        text.richText = rich;
        text.alignment = TextAnchor.MiddleCenter;
        text.wordWrap = false;
    }

    private void DrawArchivePage()
    {
        var c = collection.Cards[DetailId];
        var entry = collection.Entries[DetailId];
        if (Keycap(Center(99,849,123,55),"返回",size:18,icon:6)) { DeckBack(); return; }
        if (painting) DrawOpenBook(entry,c.Owned == 0,Trading ? tradeAction : 0);
        if (ScreenPage != Page.Decks)
        {
            Caption(Center(734,743,458,39),$"拥有 {c.Owned}    ·    同名限 {c.Limit} 张    ·    序列 {c.Sequence}",18,Sepia,false);
            if (ScreenPage == Page.DeckLibrary) DrawTradeButtons(c);
            return;
        }
        string reason = Draft.BlockReason(DraftSequence,c.Id);
        int count = Draft.Count(c.Id);
        Caption(Center(734,743,458,39),$"拥有 {c.Owned}    ·    已加入 {count} / {c.Limit}    ·    序列 {c.Sequence}",18,Sepia,false);
        if (Keycap(Center(615,849,190,57),"移除一张",size:18,enabled:count>0 && c.Sequence == DraftSequence))
            ChangeCopies(c.Id,false);
        if (Keycap(Center(852,849,244,57),reason ?? "加入套牌",true,18,enabled:reason==null))
            ChangeCopies(c.Id,true);
        DrawTradeButtons(c);
    }

    private void DrawAbilityArchive()
    {
        if (Keycap(Center(99,849,123,55),"返回",size:18,icon:6)) { DeckBack(); return; }
        bool promotion = ScreenPage is Page.DeckAbility or Page.DeckPromotion && previewRank != 9;
        var options = AbilityOptions;
        int index = System.Array.IndexOf(options, abilityDetail);
        if (painting)
        {
            DrawOpenBook(abilityDetail.Archive);
            Caption(Center(745,743,458,39),promotion ? AbilityAccessLabel(previewRank) : "开局能力",18,Sepia,false);
            Label(Center(720,849,120,48),$"{index+1} / {options.Length}",18,Gold,true);
        }
        if (Keycap(Center(582,849,137,51),"上一篇",enabled:index>0)) InspectAbility(options[index-1]);
        else if (Keycap(Center(858,849,137,51),"下一篇",enabled:index+1<options.Length)) InspectAbility(options[index+1]);
    }

    private void DrawOpenBook(DeckArchiveEntry entry, bool grey = false, int action = 0)
    {
        Fill(ArchiveBounds,SoftShade);
        Bind(new Rect(25,122,431,677),Binding.Tray);
        bool character = entry.Ability != null || entry.Live?.Unit?.IsHero == true || entry.Live?.IsMaterial == true;
        var bounds = new Rect(63,164,355,539);
        // 让途径框占用画托的内边距，保留底部宝石的空间。
        var pathway = Center(bounds.center.x,424,378,567);
        float progress = action == 0 ? 1 : TradeProgress;
        Rect face;
        if (character || !deckFrames.TryDrawPathway(pathway, entry.Definition, entry.Artwork,
            grey:grey, action:action, progress:progress))
        {
            face = character && entry.Artwork ? FitArt(bounds, entry.Artwork) : FitAspect(bounds, CardManager.PortraitAspect);
            Frame(Center(face.center.x,face.center.y,face.width+10,face.height+10),Gold,Ink,2);
            if (!(grey || action != 0) || !DrawManuscriptPortrait(face,entry.Artwork,grey,action,progress))
            {
                Portrait(face,entry.Artwork);
                if (grey) Fill(face,Shade);
            }
        }
        else face = CardManager.PathwayPortrait(pathway);
        if (action != 0) DrawPaperFragments(face,action,progress);
        if (character)
            Caption(Center(241,742,335,46),entry.TypeName,19,Gold);
        else
            Seal(Center(241,742,67,70),8+(int)entry.Definition.CardRarity);
        Bind(new Rect(455,119,584,692),Binding.Paper);
        Bind(new Rect(1036,119,373,692),Binding.Book);
        DrawCardPage(entry);
        DrawKeywordPage(entry);
    }

    private void DrawCardPage(DeckArchiveEntry entry)
    {
        BeginPage(bodyArea);
        float w = bodyArea.View.width;
        float y = DrawCardRecord(entry, -bodyArea.Offset, w, false);
        y = DrawDerivatives(entry, y, w);
        EndPage();
        bodyArea.Resize(y + bodyArea.Offset + (entry.Derivatives.Count > 0 ? 12 : 8));
        DrawRail(bodyArea);
        Rule(745,709,410,Copper);
    }

    private const int DerivativeGap = 13;

    private float DrawDerivatives(DeckArchiveEntry entry, float y, float w)
    {
        foreach (var item in entry.Derivatives)
        {
            y += DerivativeGap;
            Rule(w/2,y,w-26,Copper);
            y += DerivativeGap;
            if (item.Entry != null)
            {
                y = DrawCardRecord(item.Entry, y, w, true);
                continue;
            }

            // 地形没有费用和行动属性，只列出图示与地形规则。
            float top = y;
            if (item.Artwork) Portrait(FitArt(new Rect(7,y,76,105),item.Artwork),item.Artwork);
            y += Paragraph(new Rect(101,y,w-110,0),item.Name,20,Copper,true) + 6;
            y += Paragraph(new Rect(101,y,w-110,0),item.RichDescription,18,Sepia,rich:true);
            y = Mathf.Max(top + 108, y);
        }
        return y;
    }

    // 衍生牌也展示完整的牌名、类型、途径、标签、费用、数值和规则。缩略图只占用标题左侧。
    private float DrawCardRecord(DeckArchiveEntry entry, float y, float width, bool child)
    {
        float descriptionTop = y + 155;
        float x = child && entry.Artwork ? 116 : 0;
        float w = width - x;
        if (x > 0)
        {
            var bounds = new Rect(6, y + 3, 99, 147);
            var face = FitAspect(bounds, CardManager.PortraitAspect);
            var pathway = CardManager.PathwayAround(face);
            pathway.y = bounds.y;
            if (deckFrames.TryDrawPathway(pathway, entry.Definition, entry.Artwork, pageHeight:pageHeight))
                descriptionTop = pathway.yMax + 5;
            else
            {
                Frame(Center(face.center.x, face.center.y, face.width + 4, face.height + 4), Copper, Ink);
                Portrait(face, entry.Artwork);
            }
        }
        float Line(string value, int size, Color color, bool bold)
        {
            var rect = new Rect(x,y,w,0);
            if (archiveType.Active) return archiveType.Draw(rect, value, size, color, bold, centered: true);
            text.wordWrap = true;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            rect.height = text.CalcHeight(new GUIContent(value), w) + 4;
            Label(rect,value,size,color,bold);
            text.wordWrap = false;
            return rect.height;
        }
        if (!child) y += 7;
        y += Line(entry.Name, child ? 22 : entry.Name.Length > 14 ? 23 : 32, Sepia, true) + (child ? 0 : 11);
        if (entry.Ability != null)
        {
            y += Line("英雄能力    ·    " + entry.AffiliationName,19,Copper,true) + 17;
            Rule(width/2,y,width-26,Copper);
            y += 17;
            return y + Paragraph(new Rect(6,y,width-12,0),entry.RichDescription,19,Sepia,rich:true);
        }
        y += Line(entry.TypeName + "    ·    " + entry.AffiliationName, child ? 16 : 19, Copper, true);
        if (entry.Tags.Length > 0)
        {
            y += child ? 0 : 7;
            y += Line(string.Join("    ·    ",entry.Tags),child ? 15 : 17,Sepia,false);
        }
        y += child ? 2 : 14;
        DrawRecordStats(entry, x, y, w);
        y = Mathf.Max(y + (child ? 89 : 104), descriptionTop);
        return y + Paragraph(new Rect(6,y,width-12,0),entry.RichDescription,child ? 18 : 19,Sepia,rich:true);
    }

    private void DrawRecordStats(DeckArchiveEntry entry, float left, float y, float width)
    {
        var def = entry.Definition;
        var terms = entry.Terms;
        var unit = def as UnitDefinition;
        var source = entry.Live?.Unit;
        bool hero = source?.IsHero == true, material = entry.Live?.IsMaterial == true;
        float middle = left + width / 2;
        Bind(Center(middle,y+42,width-2,86),Binding.Tray);
        void Stat(int index, string name, int amount)
        {
            float step = hero ? 116 : unit != null ? (width-49)/5 : 126;
            float x = middle + (index - (hero || material ? 3 : unit != null ? 2 : .5f)) * step;
            ValueSeal(x,y+32,index,amount);
            StatCaption(Center(x,y+60,76,24),name,15,Paper);
        }
        if (!hero && !material)
        {
            Stat(0,terms.Text("test.gold"),def.BaseCost.Gold);
            Stat(1,terms.Text("test.spirit"),def.BaseCost.Spirituality);
        }
        if (unit != null)
        {
            if (!material) Stat(2,terms.Text("board.attack"),source?.Attack ?? unit.BaseAttack);
            Stat(3,terms.Text("board.health"),source?.CurrentHealth ?? unit.BaseMaxHealth);
            if (!material) Stat(4,terms.Text("board.armor"),source?.CurrentArmor ?? unit.BaseArmor);
        }
    }

    private void DrawKeywordPage(DeckArchiveEntry entry)
    {
        Caption(Center(1220,182,255,44),entry.Terms.Text("archive.keywords"),24,Glow);
        Rule(1220,216,240,Brass);
        BeginPage(wordsArea);
        float y = -wordsArea.Offset;
        float width = wordsArea.View.width;
        for (int i = 0; i < entry.Keywords.Count; i++)
        {
            if (i == entry.KeywordIds.Length)
            {
                Rule(width/2,y,width-26,Brass);
                y += 12;
                y += Paragraph(new Rect(8,y,width-16,0),entry.Terms.Text("archive.derivativeKeywords"),17,Glow,true) + 10;
            }
            var term = entry.Keywords[i];
            DeckDiamond(12,y+15,9,Gold);
            y += Paragraph(new Rect(30,y,width-38,0),term.Name,20,Gold,true) + 6;
            y += Paragraph(new Rect(8,y,width-16,0),entry.KeywordDescriptions[i],17,Paper,rich:true) + 25;
        }
        if (entry.Keywords.Count == 0)
        {
            Seal(Center(width/2,181,95,95),7);
            Label(Center(width/2,263,width-16,40),entry.Terms.Text("archive.empty"),17,Muted);
        }
        EndPage();
        wordsArea.Resize(y + wordsArea.Offset);
        DrawRail(wordsArea);
    }
}
