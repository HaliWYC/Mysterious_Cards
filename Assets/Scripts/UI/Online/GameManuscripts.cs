using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

internal sealed partial class GameFlow
{
    // 先确认账本已写入，再展示结果。关闭或重绘页面不会再次扣款。
    private const float TradeDuration = 1.4f;
    private double tradeStart;
    private int tradeAction;
    private readonly HashSet<string> surplusAnimation = new();
    private float TradeProgress => Mathf.Clamp01((float)(Now - tradeStart) / TradeDuration);
    internal bool Trading => tradeAction != 0 && TradeProgress < 1;

    private bool CanCraft(DeckDraftCard card) => Wallet.CanTrade && card.Owned < card.Limit &&
        Wallet.Manuscripts >= RitualInventory.CraftCost(card.Rarity);

    private void DrawTradeButtons(DeckDraftCard card)
    {
        var craft = Center(1085,849,198,57);
        var remove = Center(1296,849,198,57);
        int cost = RitualInventory.CraftCost(card.Rarity);
        int value = RitualInventory.DismantleValue(card.Rarity);
        bool canCraft = CanCraft(card);
        bool canRemove = Wallet.CanTrade && card.Owned > 0;
        if (Keycap(craft,$"编纂  −{cost} 文稿",card.Owned == 0,16,7,enabled:canCraft && !Trading))
        {
            if (Wallet.Craft(card)) FinishTrade(1);
            else Notify("编纂未完成，请重新载入收藏");
            return;
        }
        if (Keycap(remove,$"拆解  +{value} 文稿",size:16,icon:0,enabled:canRemove && !Trading))
            popup = Popup.Dismantle;
        if (!painting || Trading) return;
        string tip = DeckHot(craft) && !canCraft ? card.Owned >= card.Limit ? "已达到同名牌上限" : "文稿不足"
            : DeckHot(remove) && !canRemove ? "尚未拥有此档案" : null;
        if (tip == null) return;
        var box = Center(DeckHot(craft) ? craft.center.x : remove.center.x,790,194,42);
        Bind(box, Binding.Key);
        Label(box,tip,16,Paper);
    }

    private void FinishTrade(int action)
    {
        popup = Popup.None;
        pressed = null;
        if (collection.RefreshOwnership() > 0 && ScreenPage == Page.Decks) dirty = true;
        RefreshPool(keepPosition:true);
        if (ScreenPage == Page.Decks) RefreshList();
        tradeAction = action;
        tradeStart = Now;
    }

    private void DrawDismantleDialog()
    {
        bool bulk = popup == Popup.Surplus;
        var card = bulk ? null : collection.Cards[DetailId];
        int copies;
        long value;
        if (bulk)
        {
            int[] extra = Wallet.Surplus(collection.Cards.Values);
            copies = extra.Sum();
            value = 0;
            Caption(Center(720,315,474,46),"拆解多余档案",26,Glow);
            Label(Center(720,356,505,33),"所有序列按同名上限保留，4 至 2 级各留两张，1 和 0 级各留一张",15,Muted);
            for (int i = 0; i < extra.Length; i++)
            {
                var grade = (CardRarity)i;
                float x = 536 + 92*i;
                Seal(Center(x-21,416,34,45),8+i);
                Label(Center(x+14,399,50,30),CardManager.GradeName(grade),15,Paper);
                Label(Center(x+14,428,60,30),"×"+extra[i],17,extra[i] > 0 ? Glow : Muted,true);
                value += (long)extra[i]*RitualInventory.DismantleValue(grade);
            }
            Rule(720,458,450,Rim);
            Caption(Center(720,497,490,45),copies == 0 ? "暂无多余档案" : $"共 {copies} 张    ·    获得 {value} 文稿",21,Mint);
        }
        else
        {
            copies = 1;
            value = RitualInventory.DismantleValue(card.Rarity);
            Caption(Center(720,318,465,46),$"拆解「{card.Name}」？",25,Glow);
            Seal(Center(623,386,56,56),0);
            Caption(Center(756,386,222,41),$"获得 {value} 文稿",22,Mint);
            Label(Center(720,437,476,32),card.Owned == 1 ? "这是最后一份，拆解后将不再持有" :
                $"拆解一份后，还持有 {card.Owned - 1} 份",18,card.Owned == 1 ? Rose : Paper);
            if (ScreenPage == Page.Decks && Draft.Count(card.Id) >= card.Owned)
                Label(Center(720,469,480,32),"当前草稿将移除一张",16,Rose);
            int affected = collection.AffectedDecks(card);
            if (affected > 0)
                Label(Center(720,500,492,32),$"{affected} 套已保存的套牌会缺牌，补齐后可恢复",16,Rose);
        }
        if (Keycap(Center(615,565,184,56),"取消")) { DeckBack(); return; }
        if (!Keycap(Center(825,565,184,56),"确认拆解",true,
            enabled:copies > 0 && Wallet.CanTrade && value <= int.MaxValue - Wallet.Manuscripts)) return;
        surplusAnimation.Clear();
        if (bulk)
            foreach (var item in collection.Cards.Values)
                if (item.Owned > item.Limit) surplusAnimation.Add(item.Id);
        if (bulk ? Wallet.DismantleSurplus(collection.Cards.Values) : Wallet.Dismantle(card))
        {
            FinishTrade(-1);
            if (bulk) Notify($"拆解了 {copies} 份多余档案，获得 {value} 文稿",TradeDuration);
        }
        else
        {
            DeckBack();
            Notify("拆解未完成，请重新载入收藏");
        }
    }
}
