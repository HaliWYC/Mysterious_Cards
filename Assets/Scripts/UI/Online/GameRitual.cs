using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed partial class GameFlow
{
    // 大厅、祈祷、套牌编辑器和好友房均读取同一份本机收藏。
    private string CollectionKey(string key)
    {
        string slot = deckUI?.hall?.saveSlot;
        return string.IsNullOrEmpty(slot) ? key : key + "." + slot;
    }

    private string ritualKey;
    internal string RitualKey { get => ritualKey ?? CollectionKey("Prayer.Local.v1"); set => ritualKey = value; }
    private RitualInventory inventory;
    internal RitualInventory Wallet => inventory ??= new RitualInventory(RitualKey, deckUI.hall.coins, deckUI.hall.shards);
    private CardManager prayerCatalog;
    private Texture2D prayerBack => deckUI.hud.cardBack;
    private bool RitualScreen => ScreenPage is Page.Shop or Page.Prayer;
    private enum PrayerStep { Ready, Lit, Drawing, Invocation, Gifts }
    private PrayerStep prayerStep;
    private double litAt, ritualStart;
    private readonly List<Vector2> strokes = new();
    private static readonly Rect Wick = Center(720,752,146,146);
    private static readonly Rect SkipBox = Center(930,851,171,48);
    private static readonly Rect BackKey = Center(113,70,144,54);
    private static readonly Rect ShopKey = Center(1327,70,144,54);
    private Page ritualOrigin;
    private bool quillActive;
    private Rect PrayerSheet
    {
        get
        {
            // 与画纸四周的印线对齐，宽屏和 4:3 都可写到纸边。
            var size = RitualSurface.size;
            return Center(720,450-.04f*size.y, size.x*.771f, size.y*.506f);
        }
    }
    private static Rect RitualSurface => Center(720,450,Mathf.Min(1760,Screen.width / UiScale),
        Mathf.Min(1020,Screen.height / UiScale));

    private void OpenRitual(Page page)
    {
        if (!RitualScreen) ritualOrigin = ScreenPage;
        if (Wallet.ReadOnly) { Notify("无法读取本机收藏，已保留原记录"); return; }
        try { prayerCatalog = new CardManager(deckSetup,deckUI,Wallet); }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            Notify("无法读取档案，请检查卡牌配置");
            return;
        }
        Navigate(page);
        pressed = null;
        ResetShop();
        PrepareRitual();
        if (page == Page.Prayer && inventory.Results.Length != 0)
        {
            ResetPrayerCards();
            prayerStep = PrayerStep.Gifts;
        }
    }

    private void PrepareRitual()
    {
        pressed = null;
        strokes.Clear();
        SetQuill(false);
        prayerStep = PrayerStep.Ready;
    }

    private bool ReturnToRitual()
    {
        if (!inventory.CloseResults())
        {
            inventory = null;
            Navigate(ritualOrigin);
            Notify("本机收藏已变化，请重新进入祈祷查看");
            return false;
        }
        PrepareRitual();
        ResetPrayerCards();
        return true;
    }

    private void RitualBack(Pointer pointer)
    {
        pressed = null;
        if (ScreenPage == Page.Shop && CancelShop()) return;
        if (prayerStep == PrayerStep.Gifts) { InputPrayerCards(pointer,true); return; }
        if (prayerStep == PrayerStep.Invocation) return;
        if (prayerStep is PrayerStep.Drawing or PrayerStep.Lit) { PrepareRitual(); return; }
        Navigate(ritualOrigin);
        prayerCatalog = null;
    }

    private void HandleRitual(Pointer pointer)
    {
        if (prayerStep == PrayerStep.Gifts) { InputPrayerCards(pointer,false); return; }
        if (prayerStep == PrayerStep.Invocation)
        {
            if (Now-ritualStart >= 7.5) prayerStep = PrayerStep.Gifts;
            return;
        }
        if (Mouse.current?.rightButton.wasPressedThisFrame == true)
        {
            RitualBack(pointer);
            return;
        }
        if (ScreenPage == Page.Shop) { ShopControls(); return; }
        var sheet = PrayerSheet;
        SetQuill(prayerStep is PrayerStep.Lit or PrayerStep.Drawing && sheet.Contains(cursor));
        if (down && prayerStep == PrayerStep.Lit && sheet.Contains(cursor))
        {
            pressed = null;
            prayerStep = PrayerStep.Drawing;
        }
        if (prayerStep == PrayerStep.Drawing)
        {
            var pt = new Vector2(Mathf.Clamp(cursor.x,sheet.xMin,sheet.xMax),Mathf.Clamp(cursor.y,sheet.yMin,sheet.yMax));
            if (strokes.Count == 0 || (pt-strokes[^1]).sqrMagnitude >= 4)
            {
                // 长时间连续画线时稀释旧采样，保留笔迹并限制每帧的绘制开销。
                if (strokes.Count >= 1536)
                {
                    int half = strokes.Count/2;
                    for (int i=0;i<half;i++) strokes[i] = strokes[i*2];
                    strokes.RemoveRange(half,strokes.Count-half);
                }
                strokes.Add(pt);
            }
            if (up) CommitPrayer();
            else if (!pointer.press.isPressed) PrepareRitual();
            return;
        }
        if (up || down) PrayerControls();
    }

    private void CommitPrayer()
    {
        SetQuill(false);
        prayerCatalog = prayerCatalog.RefreshRarities();
        bool again = prayerStep == PrayerStep.Gifts;
        if (!inventory.Pray(prayerCatalog.Cards.Values, replaceResults:again))
        {
            if (!again) PrepareRitual();
            Notify(inventory.ReadOnly ? "收藏无法保存，请重新载入" : "没有可满足保底的档案，未消耗蜡烛");
            return;
        }
        // 仅这里发放。动画、翻牌、查看详情、意外退出后恢复都不再抽取。
        ResetPrayerCards();
        ritualStart = Now;
        prayerStep = inventory.Skip ? PrayerStep.Gifts : PrayerStep.Invocation;
    }

    private void SetQuill(bool active)
    {
        if (active == quillActive) return;
        if (active && !Cursor.visible) return;
        Cursor.visible = !active;
        quillActive = active;
    }

    private void DrawRitual(Rect bounds)
    {
        bool shop = ScreenPage == Page.Shop;
        DrawRitualBackground(bounds,shop);
        if (shop) { ShopControls(); return; }

        float age = prayerStep == PrayerStep.Invocation ? (float)(Now-ritualStart) : 0;
        if (prayerStep == PrayerStep.Gifts || age >= 5.8f)
        {
            DrawPrayerCards(bounds);
        }
        else if (age < 2)
        {
            if (prayerStep == PrayerStep.Ready) PrayerControls();
            else
            {
                Fill(bounds,new Color(.07f,.03f,.15f,.12f));
                DrawFoolEmblem(Center(720,407,285,285),.18f);
                DrawLitCandle();
                if (prayerStep == PrayerStep.Lit) PrayerControls();
                else DrawInk(age);
                if (quillActive) DrawQuill();
            }
        }
        if (prayerStep == PrayerStep.Invocation) DrawRitualMist(bounds,age);
    }

    private void PrayerControls()
    {
        bool ready = prayerStep == PrayerStep.Ready;
        bool empty = inventory.Candles == 0;
        if (Keycap(BackKey,ready ? "返回" : "取消",size:19,icon:6))
        { RitualBack(null); return; }
        if (ready && Keycap(ShopKey,"商店",size:19)) { OpenRitual(Page.Shop); return; }
        if (painting)
        {
            Caption(Center(720,86,365,66),"赐 予 仪 式",35,Paper);
            if (ready)
            {
                DrawFoolEmblem(Center(720,378,256,256),.21f);
                string hint = empty ? "请先在商店购买祈祷蜡烛" :
                    inventory.Skip ? "点击蜡烛，跳过仪式，直接领取 5 份待翻开的档案" : "点燃蜡烛，向愚者祈祷";
                Label(Center(720,551,650,48),hint,25,Sepia,true);
                Rule(720,595,222,Copper);
            }
            else
            {
                Label(Center(720,546,660,46),"请在纸上写下你的祈求",24,Sepia,true);
                Label(Center(720,590,770,39),"轻点或随意画一笔，抬笔消耗一根蜡烛",18,Copper);
            }
        }
        if (ready) CandleControls();
        else Caption(Center(720,851,224,41),$"祈祷蜡烛   × {inventory.Candles}",22,Paper);
    }

    // 祈祷桌和全部翻开后的赐予页共用同一根蜡烛及跳过设置。
    private void CandleControls()
    {
        bool again = prayerStep == PrayerStep.Gifts;
        bool empty = inventory.Candles == 0;
        if (painting)
        {
            if (empty) DrawSpentCandle();
            else DrawCandle(Wick);
        }
        if (inventory.Prayers > 0)
        {
            if (Clicked(SkipBox))
            {
                if (!inventory.SetSkip(!inventory.Skip)) Notify("未能保存跳过动画设置");
                return;
            }
            if (painting)
            {
                Frame(Center(867,851,25,25),SkipBox.Contains(cursor) ? Glow : Brass,Ink,2);
                if (inventory.Skip) DrawRitualCheck(867,851);
                Caption(Center(945,851,121,40),"跳过动画",19,Paper);
            }
        }
        if (empty && Keycap(Center(491,851,196,54),"前往商店",true,20))
        {
            if (again && !ReturnToRitual()) return;
            OpenRitual(Page.Shop);
            return;
        }

        // 赐予页只有全部翻面和特写结束后，才会显示并响应下一根蜡烛。
        var caption = Center(720,850,220,48);
        if (!empty && (Clicked(Wick) || Clicked(caption)))
        {
            if (inventory.Skip) { CommitPrayer(); return; }
            if (again && !ReturnToRitual()) return;
            litAt = Now;
            prayerStep = PrayerStep.Lit;
            return;
        }
        string action = again && !empty ? $"再次祈祷  ·  余 {inventory.Candles} 根" : $"祈祷蜡烛   × {inventory.Candles}";
        bool hot = !empty && (Wick.Contains(cursor) || caption.Contains(cursor));
        Caption(caption,action,22,hot ? Glow : Paper);
    }
}
