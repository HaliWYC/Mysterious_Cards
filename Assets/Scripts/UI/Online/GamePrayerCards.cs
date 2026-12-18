using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed partial class GameFlow
{
    // 以位置保存翻面状态。同名牌也分别翻开，翻面和查阅均不再写入收藏。
    private const float PrayerFlipTime = .46f, PrayerFocusTime = 1.5f;
    private readonly double[] prayerFlipAt = new double[5];
    private int prayerPress = -1, prayerHover = -1, prayerDetail = -1;
    private double prayerHoverAt;

    private void ResetPrayerCards()
    {
        // 跳过只影响仪式。每批赐予和恢复的未关闭结果都从统一卡背开始。
        System.Array.Clear(prayerFlipAt,0,prayerFlipAt.Length);
        prayerPress = prayerHover = prayerDetail = -1;
        ResetArchive();
    }

    private static Rect PrayerSlot(int i) => Center(720 + (i-2)*214,410,185,258);

    private float PrayerTurn(int i, double now) =>
        prayerFlipAt[i] == 0 ? 0 : Mathf.Clamp01((float)(now-prayerFlipAt[i])/PrayerFlipTime);

    private void StartPrayerFlip(int index, double now)
    {
        // 已翻开或正在翻动的档案保留原时间，避免重播翻面和稀有档案特写。
        if (prayerFlipAt[index] != 0) return;
        prayerFlipAt[index] = now;
        if (index == prayerHover) prayerHoverAt = now + PrayerFlipTime;
    }

    private void PrayerResultControls(double now, int featured)
    {
        if (prayerStep != PrayerStep.Gifts || featured >= 0) return;
        if (CanContinuePrayer(now,featured))
        {
            CandleControls();
            return;
        }

        int hidden = 0;
        foreach (double started in prayerFlipAt)
            if (started == 0) hidden++;
        if (hidden == 0) return;
        if (painting)
        {
            Rule(574,718,98,Brass);
            Rule(866,718,98,Brass);
            Caption(Center(720,718,186,40),$"剩余 {hidden} 份未翻开",19,Paper);
        }
        if (Keycap(Center(720,792,226,62),"全部翻开",true,22))
            for (int i = 0; i < prayerFlipAt.Length; i++)
                StartPrayerFlip(i,now);
    }

    // 绘制与点击使用同一条件，最后一张翻面或 0 级特写期间不能提前点到下一根。
    private bool CanContinuePrayer(double now, int featured)
    {
        if (prayerStep != PrayerStep.Gifts || featured >= 0) return false;
        for (int i = 0; i < prayerFlipAt.Length; i++)
            if (PrayerTurn(i,now) < 1) return false;
        return true;
    }

    // 背面统一取景、尺寸和点击范围。仅在牌面朝上后读取专属框与名称。
    private Rect PrayerFace(int i)
    {
        var slot = PrayerSlot(i);
        if (!prayerCatalog.Entries.TryGetValue(inventory.Results[i], out var entry) ||
            !deckFrames.CanDrawPathway(entry.Definition,entry.Artwork)) return slot;
        var frame = CardManager.PathwayAround(slot);
        frame.y = slot.yMax - frame.height;
        return frame;
    }

    private int PrayerSpotlight(double now, out float phase)
    {
        for (int i = 0; i < prayerFlipAt.Length; i++)
        {
            var elapsed = (float)(now-prayerFlipAt[i]) - PrayerFlipTime;
            if (prayerFlipAt[i] == 0 || elapsed < 0 || elapsed >= PrayerFocusTime) continue;
            if (!prayerCatalog.Cards.TryGetValue(inventory.Results[i],out var card) ||
                card.Rarity != CardRarity.Grade0 || card.Affiliation.Type != CardAffiliationType.Pathway ||
                card.Affiliation.Pathway != PathwayType.Fool) continue;
            phase = elapsed/PrayerFocusTime;
            return i;
        }
        phase = 0;
        return -1;
    }

    private static float PrayerLift(float phase) =>
        Mathf.SmoothStep(0,1,phase/.28f) * Mathf.SmoothStep(0,1,(1-phase)/.28f);

    private static Rect PrayerCloseUp(Rect frame, float lift)
    {
        var center = Vector2.Lerp(frame.center, new Vector2(720,429),lift);
        frame.size *= 1 + .84f * lift;
        frame.center = center;
        return frame;
    }

    private int PrayerHit(double now)
    {
        for (int i = 0; i < prayerFlipAt.Length; i++)
        {
            var hit = PrayerSlot(i);
            if (PrayerTurn(i,now) >= 1)
            {
                hit = PrayerFace(i);
                hit.yMax = 621;
            }
            if (hit.Contains(cursor)) return i;
        }
        return -1;
    }

    private void InputPrayerCards(Pointer pointer, bool back)
    {
        bool right = Mouse.current?.rightButton.wasPressedThisFrame == true;
        if (prayerDetail >= 0)
        {
            if (back || right || (pointer != null && DismissArchive(cursor,pointer)))
            {
                prayerDetail = prayerHover = -1;
                ResetArchive();
            }
            return;
        }
        if (back) { ReturnToRitual(); return; }
        if (pointer == null) return;

        double now = Now;
        int hit = PrayerHit(now);
        int featured = PrayerSpotlight(now,out float phase);
        if (featured >= 0 && PrayerCloseUp(PrayerFace(featured),PrayerLift(phase)).Contains(cursor))
            hit = featured;
        bool open = hit >= 0 && PrayerTurn(hit,now) >= 1;
        if (right)
        {
            pressed = null;
            prayerPress = -1;
            if (hit < 0) { ReturnToRitual(); return; }
            if (open && prayerCatalog.Entries.ContainsKey(inventory.Results[hit]))
            {
                prayerDetail = hit;
                ResetArchive();
            }
            return;
        }
        if (hit < 0 && (down || up))
        {
            prayerPress = -1;
            prayerHover = -1;
            PrayerResultControls(now,featured);
            return;
        }
        if (prayerHover != hit)
        {
            prayerHover = hit;
            prayerHoverAt = now;
        }
        if (pointer.press.wasPressedThisFrame) prayerPress = hit;
        if (pointer.press.wasReleasedThisFrame)
        {
            if (hit >= 0 && hit == prayerPress) StartPrayerFlip(hit,now);
            prayerPress = -1;
        }
    }

    private void DrawPrayerCards(Rect bounds)
    {
        if (prayerDetail >= 0)
        {
            DrawPrayerArchive(bounds,inventory.Results[prayerDetail]);
            return;
        }
        double now = Now;
        int featured = PrayerSpotlight(now,out float phase);
        bool complete = CanContinuePrayer(now,featured);
        PrayerResultControls(now,featured);
        Label(Center(720,224,310,46),"获 得 赐 予",29,Sepia,true);
        Rule(535,224,145,Copper);
        Rule(905,224,145,Copper);
        for (int i = 0; i < prayerFlipAt.Length; i++)
            if (i != featured) DrawPrayerCard(i, PrayerTurn(i,now), featured < 0 && i == prayerHover);
        string hint = complete ? "5 份档案已入藏    ·    右键查看档案    ·    右键空白处返回" :
            "5 份档案已入藏    ·    左键翻开    ·    右键查看档案    ·    右键空白处返回";
        Label(Center(720,628,990,31),hint,17,Sepia);
        if (featured >= 0)
        {
            float lift = PrayerLift(phase);
            Fill(bounds,new Color(.036f,.025f,.109f,lift*.84f));
            DrawPrayerCard(featured,1,false,lift,phase);
        }
        else if (prayerHover >= 0 && PrayerTurn(prayerHover,now) >= 1 &&
                 now-prayerHoverAt >= CombatUI.TooltipDelay)
        {
            string id = inventory.Results[prayerHover];
            if (prayerCatalog.Entries.TryGetValue(id,out var entry))
                DrawCardSummary(entry, prayerCatalog.Cards[id], PrayerFace(prayerHover),bounds.xMax-15);
        }
    }

    private void DrawPrayerCard(int index, float turn, bool hot, float lift = 0, float phase = 0)
    {
        bool front = turn >= .5f;
        var slot = front ? PrayerFace(index) : PrayerSlot(index);
        var target = PrayerCloseUp(slot,lift);
        float raise = Mathf.Sin(turn*Mathf.PI);
        target.y -= 13*raise;
        var matrix = GUI.matrix;
        try
        {
            // 牌边朝向玩家的一瞬切换正反面，立绘、边框与所有角标同步旋转。
            float magnify = target.height/slot.height * (1 + .045f*raise);
            float width = Mathf.Max(.012f,Mathf.Abs(Mathf.Cos(turn*Mathf.PI)));
            GUI.matrix = matrix * Matrix4x4.TRS(target.center,Quaternion.identity,
                new Vector3(magnify*width,magnify,1)) * Matrix4x4.Translate(-slot.center);
            if (!front)
            {
                Fill(Center(slot.center.x+4,slot.center.y+6,slot.width,slot.height),Shade);
                Frame(slot, hot ? Glow : Brass,Navy,3);
                if (prayerBack)
                    Artwork(Rect.MinMaxRect(slot.x+4,slot.y+4,slot.xMax-4,slot.yMax-4),prayerBack,new Rect(0,0,1,1));
                return;
            }
            string id = inventory.Results[index];
            if (!prayerCatalog.Entries.TryGetValue(id,out var entry))
            {
                Frame(slot,Brass,Navy,3);
                Label(slot,"档案暂不可用",18,Paper);
                return;
            }
            if (lift > 0) DrawFoolThreads(slot,lift,phase);
            DrawCardFace(slot,entry,prayerCatalog.Cards[id],hot || lift > .8f);
            if (lift > 0) DrawFoolCrest(slot,lift,phase);
        }
        finally { GUI.matrix = matrix; }

        if (turn < 1 || lift > 0) return;
        string cardId = inventory.Results[index];
        float x = slot.center.x;
        string name = prayerCatalog.Entries[cardId].Name;
        Label(Center(x,567,209,32),name,name.Length > 8 ? 17 : 20,Sepia,true);
        bool first = inventory.IsNew(index);
        Label(Center(x+(first ? 20 : 0),596,146,30),$"拥有  × {inventory.Count(cardId)}",17,Copper,true);
        if (first)
        {
            var mark = Center(x-43,596,31,29);
            Outline(mark,new Color32(143,39,36,255),0,5);
            Outline(Center(mark.center.x,596,27,25),Gold,1,4);
            Label(mark,"新",16,Paper,true);
        }
    }

    // 只为愚者途径的 0 级演出绘制灵体之线。线的两端都收在框内，中段从框后向外展开。
    private void DrawFoolThreads(Rect frame, float lift, float phase)
    {
        for (int side = -1; side <= 1; side += 2)
        for (int strand = 0; strand < 3; strand++)
        {
            Color color = strand == 1 ? Glow : new Color32(212,172,255,255);
            color.a = lift*.76f;
            Vector2 last = default;
            for (int i = 0; i <= 32; i++)
            {
                float u = i/32f;
                float arc = Mathf.Sin(u*Mathf.PI);
                float wave = Mathf.Sin((2*u + phase + strand*.333f)*Mathf.PI*2);
                float dx = (frame.width*.4f + lift*arc*(53 + 32*wave))*side;
                var point = new Vector2(frame.center.x+dx, Mathf.Lerp(frame.y+29,frame.yMax-25,u));
                if (i > 0)
                {
                    Vector2 delta = point-last;
                    var matrix = GUI.matrix;
                    float angle = Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
                    GUI.matrix = matrix * Matrix4x4.TRS(last,Quaternion.Euler(0,0,angle),Vector3.one);
                    Fill(new Rect(0,-.5f,delta.magnitude+.6f,1),color);
                    GUI.matrix = matrix;
                }
                if (i == Mathf.RoundToInt((phase + strand*.333f)%1 * 32)) Diamond(point.x,point.y,4,color);
                last = point;
            }
        }
    }

    private void DrawFoolCrest(Rect frame, float lift, float phase)
    {
        float power = lift*Mathf.Exp(-65*(phase-.53f)*(phase-.53f));
        float x = frame.center.x, y = frame.y+14;
        for (int i = 1; i <= 8; i++)
            Outline(Center(x,y,7*i,7*i),new Color(1,.78f,.97f,.12f*power),0,4*i);
        var flare = new Color(1,.95f,.83f,power);
        Fill(Center(x,y,82*power,1),flare);
        Fill(Center(x,y,1,46*power),flare);
        Diamond(x,y,8*power,flare);
    }

    private void DrawPrayerArchive(Rect bounds, string id)
    {
        var entry = prayerCatalog.Entries[id];
        Fill(bounds, Shadow);
        (archiveType ??= new ArchiveTypography()).Begin();
        try
        {
            Caption(Center(720,69,540,57),entry.Terms.Text("archive.title"),30,Paper);
            DrawOpenBook(entry);
            Label(Center(734,743,458,39),$"拥有 {inventory.Count(id)}    ·    序列 {entry.Definition.Sequence}",17,Sepia,true);
            Caption(Center(720,848,800,42),"右键或点击空白处返回赐予结果",17,Paper,false);
        }
        finally { archiveType.End(); }
    }
}
