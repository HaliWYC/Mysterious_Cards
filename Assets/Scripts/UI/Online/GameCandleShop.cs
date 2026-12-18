using System.Linq;
using UnityEngine;

internal sealed partial class GameFlow
{
    private const string StandardCandle = "标准祈祷仪式蜡烛";
    private enum CounterStep { Shelf, Quantity, Receipt }
    private CounterStep checkout;
    private int candleAmount;
    private double quantityAt;
    private bool showingOdds;
    private static readonly Rect CandleDisplay = Center(720,540,388,355);
    private static readonly Rect PurchaseKey = Center(720,815,256,61);
    private static readonly Rect OddsKey = Center(1305,824,162,51);

    private void ResetShop()
    {
        showingOdds = false;
        checkout = CounterStep.Shelf;
        candleAmount = 1;
        quantityAt = Now;
    }

    private bool CancelShop()
    {
        if (showingOdds) { showingOdds = false; return true; }
        if (checkout == CounterStep.Shelf) return false;
        ResetShop();
        return true;
    }

    private void ShopControls()
    {
        if (showingOdds) { DrawCandleOdds(); return; }
        bool choosing = checkout == CounterStep.Quantity;
        bool receipt = checkout == CounterStep.Receipt;
        if (Keycap(BackKey, choosing ? "取消" : "返回",size:19,icon:6))
        { RitualBack(null); return; }
        if (Keycap(ShopKey,"前往祈祷",size:18)) { OpenRitual(Page.Prayer); return; }
        if (Keycap(OddsKey,"祈祷规则",size:17))
        {
            prayerCatalog = prayerCatalog.RefreshRarities();
            showingOdds = true;
            return;
        }
        if (painting)
        {
            Bind(Center(1071,70,323,61),Binding.Tray);
            ImageCell(Center(963,70,44,44),deckUI.hall.icons,0,3);
            Caption(Center(1024,70,88,40),inventory.Coins.ToString("N0"),19,Glow);
            DrawCandle(Center(1113,69,39,42));
            Caption(Center(1168,70,66,40),$"× {inventory.Candles}",19,Paper);
            Caption(Center(720,135,380,52),"神 秘 学 商 店",32,Paper);
            Rule(720,180,277,Brass);
            Caption(Center(720,226,455,56),StandardCandle,29,Glow);
            DrawCandleGroup(candleAmount, (float)(Now-quantityAt));
        }

        if (receipt)
        {
            Caption(Center(720,303,421,52),$"已购入 {candleAmount} 根",23,Mint);
            if (Keycap(PurchaseKey,"前往祈祷",true,21)) { OpenRitual(Page.Prayer); return; }
            if (Keycap(Center(453,815,187,55),"继续购买",size:18)) ResetShop();
            return;
        }
        if (!choosing)
        {
            if (painting)
            {
                ImageCell(Center(674,295,47,47),deckUI.hall.icons,0,3);
                Caption(Center(754,295,114,48),RitualInventory.Price.ToString(),26,Paper);
            }
            if (Clicked(CandleDisplay) || Keycap(PurchaseKey,"选择数量",true,22))
            {
                checkout = CounterStep.Quantity;
                quantityAt = Now;
            }
            return;
        }

        int maximum = inventory.Coins / RitualInventory.Price;
        if (Keycap(Center(611,309,59,54),"−",size:27,enabled:candleAmount>1)) ChangeQuantity(-1);
        if (Keycap(Center(829,309,59,54),"+",size:27,enabled:candleAmount<maximum)) ChangeQuantity(1);
        Caption(Center(720,309,145,52),$"{candleAmount} 根",24,Paper);
        int total = candleAmount * RitualInventory.Price;
        if (Keycap(PurchaseKey,"",true,enabled:maximum>=candleAmount && !inventory.ReadOnly))
        {
            if (inventory.Buy(candleAmount)) checkout = CounterStep.Receipt;
            else Notify("购买未完成，请检查本机记录");
            return;
        }
        if (!painting) return;
        bool funded = maximum >= candleAmount;
        var tone = funded ? Sepia : Muted;
        Label(Center(675,815,95,49),funded ? "确认购买" : "金币不足",19,tone,true);
        ImageCell(Center(749,814,40,40),deckUI.hall.icons,0,3);
        Label(Center(804,815,74,49),total.ToString(),21,tone,true);
    }

    private void ChangeQuantity(int delta)
    {
        candleAmount += delta;
        quantityAt = Now;
    }

    // 前排和后排随购买数量增减。超过十根仍保留十根陈列，实际数量与总价以选择器为准。
    private void DrawCandleGroup(int amount, float age)
    {
        int visible = Mathf.Min(10,amount);
        float arrival = Mathf.Clamp01(age/.26f);
        float bounce = motion ? Mathf.Sin(arrival*Mathf.PI) * (1-arrival) : 0;
        int front = visible < 4 ? visible : (visible+1)/2;
        float size = visible == 1 ? 302 : visible == 2 ? 240 : visible == 3 ? 185 :
            visible < 6 ? 210 : visible == 6 ? 188 : visible < 9 ? 164 : 136;
        if (motion && checkout == CounterStep.Shelf && CandleDisplay.Contains(cursor)) size *= 1.05f;
        for (int row=1; row>=0; row--)
        {
            int count = row==0 ? front : visible-front;
            if (count == 0) continue;
            // 两排都落在桌垫上，后排从前排的间隙露出。
            float offset = visible == front*2 ? (row == 1 ? -.25f : .25f) : 0;
            for (int i=0; i<count; i++)
            {
                float x = 720 + (i-(count-1)*.5f+offset)*size*.92f;
                float y = 725 - row*45 - bounce*(i == count-1 ? 45 : 19);
                Outline(Center(x,y-8,size*.78f,size*.14f), new Color(0,0,0,.36f),0,size*.08f);
                DrawCandle(Center(x,y-size/2,size*.95f,size));
            }
        }
    }

    private void DrawCandleOdds()
    {
        if (!painting)
        {
            if (Clicked(Center(720,717,172,56))) showingOdds = false;
            return;
        }
        Fill(new Rect(720-Screen.width/UiScale/2,450-Screen.height/UiScale/2,Screen.width/UiScale,Screen.height/UiScale),Shade);
        Bind(Center(720,437,825,676),Binding.Book);
        Caption(Center(720,174,676,52),StandardCandle,28,Glow);
        Caption(Center(720,230,676,47),"单份档案的基础概率",20,Paper);
        Rule(720,264,585,Brass);
        var cards = prayerCatalog.Cards.Values;
        bool highestOnly = true;
        for (int i=0;i<5;i++)
        {
            var grade = (CardRarity)i;
            int count = cards.Count(c=>c.Rarity==grade);
            if (count>0 && i>0 && i<4) highestOnly = false;
            float x = 720+(i-2)*135;
            Caption(Center(x,299,125,41),CardManager.GradeName(grade),20,CardManager.FrameColor(grade));
            Caption(Center(x,344,130,48),RitualInventory.Weight(grade)+"%",25,Paper);
            Caption(Center(x,386,127,39),count>0 ? count+" 种" : "暂无",17,Muted,false);
        }
        Rule(720,421,585,Brass);
        Caption(Center(720,460,712,41),"每根至少获得一份 3 级或更高档案，同档抽完才会重复。",19,Paper,false);
        Caption(Center(720,498,714,41),"空档基础概率转入 4 级，保底仅从有牌的相应等级中抽取。",18,Paper,false);
        Caption(Center(720,542,714,41),"前 10 根内必出 0 级，每次获得 0 级后最多再用 40 根。",18,Paper,false);
        bool zero = cards.Any(c=>c.Rarity==CardRarity.Grade0);
        string hint = !zero ? "当前暂无 0 级档案" : highestOnly ? "当前只有 0 级符合每根保底，每根必出 0 级。" :
            $"至多再用 {inventory.UntilZero} 根可获得 0 级档案。";
        Caption(Center(720,619,706,53),hint,22,Glow);
        Keycap(Center(720,717,172,56),"返回",size:19);
    }
}
