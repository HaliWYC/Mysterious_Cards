#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

public static partial class DeckStudioChecks
{
    private static void CheckManuscriptTrial(TransitionManager t, CardManager catalog)
    {
        var hall = t.UI.hall;
        using var defaults = new GameFlow(t.Current.setup,t.UI);
        Check(defaults.RitualKey == "Prayer.Local.v1.Manuscripts.2000.v1" &&
            defaults.DraftKey == "DeckStudio.Draft.v1.Manuscripts.2000.v1",
            "编纂试玩版的收藏和套牌使用独立存档");
        Check(flow.Wallet.Coins == 2000 && flow.Wallet.Manuscripts == 0 && hall.dust == 0 &&
            flow.Wallet.Candles == 0 && flow.Wallet.Prayers == 0 && catalog.Cards.Values.All(c => c.Owned == 0),
            "首次进入仅有 2000 金币，文稿、粉尘、蜡烛和档案均为零");
        string key = TestKey + ".TwentyCandles";
        try
        {
            var wallet = new RitualInventory(key,hall.coins,new System.Random(2000),hall.shards);
            Check(!wallet.Buy(21) && wallet.Buy(20) && wallet.Coins == 0 && !wallet.Buy(1),
                "2000 金币恰好购买 20 根蜡烛");
            var cards = catalog.Cards.Values;
            for (int i = 0; i < 20; i++)
                if (!wallet.Pray(cards) || !wallet.CloseResults()) throw new System.InvalidOperationException("第 " + (i+1) + " 次祈祷失败");
            Check(wallet.Candles == 0 && wallet.Prayers == 20 && cards.Sum(c => wallet.Count(c.Id)) == 100,
                "20 根蜡烛发放 100 份档案");
            var extras = wallet.Surplus(cards).Sum();
            Check(extras > 0 && wallet.DismantleSurplus(cards) && wallet.Manuscripts > 0 &&
                cards.Sum(c => wallet.Count(c.Id)) == 100 - extras, "拆解多余副本获得首笔文稿");
            var card = cards.OrderBy(c => RitualInventory.CraftCost(c.Rarity)).First();
            if (wallet.Count(card.Id) == card.Limit) Check(wallet.Dismantle(card),"单独拆解一份档案");
            int balance = wallet.Manuscripts;
            int count = wallet.Count(card.Id);
            Check(wallet.Craft(card),"用拆解获得的文稿编纂档案");
            var loaded = new RitualInventory(key,hall.coins,hall.shards);
            Check(loaded.Coins == 0 && loaded.Candles == 0 && loaded.Prayers == 20 &&
                loaded.Count(card.Id) == count+1 && loaded.Manuscripts == balance-RitualInventory.CraftCost(card.Rarity),
                "重启后保留交易结果，初始资源不会重新发放");
        }
        finally { PlayerPrefs.DeleteKey(key); PlayerPrefs.Save(); }
    }

    private static bool prayerOnly;
    public static void BeginPrayer()
    {
        prayerOnly = true;
        Begin();
    }

    private static void CheckInvocation()
    {
        for (int line = 0; line < 3; line++)
        {
            float at = 2.6f + line;
            float Opacity(int glyph) => GameFlow.InvocationOpacity(at,line,glyph);
            Check(Opacity(3) > .99f && Mathf.Abs(Opacity(4) - .5f) < .02f &&
                Opacity(5) > .05f && Opacity(5) < .2f && Opacity(6) < .001f,
                $"尊名第 {line+1} 段逐字渐显，后两个字的亮度依次递减");
        }
        Check(GameFlow.InvocationOpacity(2.6f,1,0)==0 && GameFlow.InvocationOpacity(3.6f,2,0)==0 &&
            GameFlow.InvocationOpacity(5.35f,2,8)==1 && GameFlow.InvocationOpacity(5.35f,0,9)==1 &&
            Mathf.Abs(GameFlow.InvocationOpacity(6.21f,0,0)-.5f)<.01f &&
            GameFlow.InvocationOpacity(6.42f,2,8)==0,"三段尊名依次浮现，完整停留后共同淡出");
    }

    private static IEnumerator ExercisePrayer(TransitionManager t)
    {
        yield return new WaitForSecondsRealtime(.5f);
        var catalog = new CardManager(t.Current.setup,t.UI,flow.Wallet);
        if (t.UI.hall.saveSlot == "Manuscripts.2000.v1")
            CheckManuscriptTrial(t,catalog);
        CheckInventory(catalog);
        CheckInvocation();
        T Field<T>(string field) => (T)typeof(GameFlow).GetField(field,Instance).GetValue(flow);
        string Stage() => Field<object>("prayerStep").ToString();
        double[] Flips() => Field<double[]>("prayerFlipAt");
        bool AllBacks() => Stage()=="Gifts" && Flips().All(time=>time==0);
        bool ReadyToContinue(double now)
        {
            var featured = typeof(GameFlow).GetMethod("PrayerSpotlight",Instance).Invoke(flow,new object[]{now,0f});
            return (bool)typeof(GameFlow).GetMethod("CanContinuePrayer",Instance).Invoke(flow,new[]{(object)now,featured});
        }
        RitualInventory Reload() => new(flow.RitualKey,t.UI.hall.coins);
        var opening = t.UI.hall.coins;
        yield return Capture("Hall");
        yield return Click(393,777);
        Check(flow.ScreenPage == GameFlow.Page.Prayer && Stage()=="Ready" && Reload().Candles==0,
            "大厅祈祷初始没有蜡烛");
        yield return Capture("Empty");
        yield return Click(720,752);
        Check(Stage()=="Ready" && Reload().Prayers==0, "没有蜡烛时点击灯座不会开始祈祷");
        yield return Click(491,851);
        Check(flow.ScreenPage==GameFlow.Page.Shop, "空库存可前往商店");
        yield return Capture("Counter");
        yield return Click(1305,824);
        yield return Capture("Odds");
        yield return Escape();
        yield return Click(720,530);
        yield return Click(829,309);
        yield return Escape();
        Check(Reload().Coins==opening, "选择数量后取消不扣金币");
        yield return Click(720,815);
        for (int i=0;i<5;i++) yield return Click(829,309);
        yield return Click(611,309);
        yield return Capture("Shop");
        yield return Click(720,815);
        Check(Reload().Candles==5 && Reload().Coins==opening-500, "柜台确认一次扣除五根蜡烛的总价");
        yield return Capture("Receipt");
        yield return Click(720,815);
        yield return Click(930,851);
        Check(!Reload().Skip && Stage()=="Ready", "第一次祈祷前不能跳过");
        yield return Capture("Ritual");
        yield return Click(720,752);
        yield return Capture("Lit");
        yield return Escape();
        Check(Reload().Candles==5 && Stage()=="Ready", "落笔前取消不消耗蜡烛");
        yield return Click(720,752);
        // 持续按住模拟一个自由笔画，截图辅助检查笔尖、书写区域和抬笔时机。
        for (int i=0;i<=52;i++)
        {
            float a = i * 2*Mathf.PI/52;
            Point(720+225*Mathf.Sin(a),415+121*Mathf.Sin(2*a),pressed:true);
            yield return null;
        }
        yield return new WaitForEndOfFrame();
        Check(Stage()=="Drawing" && Reload().Candles==5, "书写尚未扣费");
        CaptureFrame("Writing");
        Point(720,415);
        yield return new WaitUntil(()=>Stage()=="Invocation");
        var snapshot = Reload();
        Check(snapshot.Prayers==1 && snapshot.Candles==4 && snapshot.Results.Length==5 &&
            snapshot.Results.All(id=>catalog.Entries.ContainsKey(id)),"抬笔一次保存整份结果");
        foreach (var moment in new[] { (1.45f,"Mist"),(3.6f,"InvocationLetters"),(5.35f,"Invocation"),(6.9f,"Clear") })
        {
            yield return new WaitUntil(()=>Time.realtimeSinceStartupAsDouble-Field<double>("ritualStart")>=moment.Item1);
            yield return new WaitForEndOfFrame();
            CaptureFrame(moment.Item2);
        }
        yield return new WaitUntil(()=>Stage()=="Gifts");
        yield return Capture("Backs");
        yield return Click(292,410,MouseButton.Right);
        Check(Field<int>("prayerDetail")==-1 && Field<double[]>("prayerFlipAt").All(t=>t==0) &&
            !ReadyToContinue(Time.realtimeSinceStartupAsDouble),
            "右键卡背不泄露档案");
        int featured = System.Array.FindIndex(snapshot.Results,
            id=>catalog.Cards[id].Rarity==CardRarity.Grade0 && catalog.Cards[id].Affiliation.Pathway==PathwayType.Fool);
        if (featured>=0)
        {
            yield return Click(292+214*featured,410);
            yield return new WaitForSecondsRealtime(.76f);
            yield return Capture("Revelation");
            yield return new WaitForSecondsRealtime(.98f);
        }
        int lastHidden = featured==4 ? 3 : 4;
        for (int i=0;i<5;i++)
            if (i!=featured && i!=lastHidden) yield return Click(292+214*i,410);
        yield return new WaitForSecondsRealtime(2);
        yield return Capture("PartialPrayer");
        yield return Click(720,752);
        yield return Click(720,850);
        yield return Click(930,851);
        Check(Stage()=="Gifts" && !Reload().Skip && Reload().Candles==4 &&
            Reload().Results.SequenceEqual(snapshot.Results) && !ReadyToContinue(Time.realtimeSinceStartupAsDouble) &&
            Field<double[]>("prayerFlipAt").Count(time=>time==0)==1,
            "只翻开四张时，蜡烛、再次祈祷文字和跳过选框均不可用");
        var previous = Flips().ToArray();
        yield return Click(720,792);
        double flipTime = Flips()[lastHidden];
        Check(flipTime > 0 && Enumerable.Range(0,5).All(i=>i==lastHidden || Flips()[i]==previous[i]),
            "部分翻开后点全部翻开，仅翻动剩下一份");
        Check(!ReadyToContinue(flipTime+.24) && ReadyToContinue(flipTime+2.1),
            "最后一张翻到一半时不能继续，翻面及特写结束后才可再次祈祷");
        yield return new WaitForSecondsRealtime(2);
        yield return Capture("Gifts");
        int inspect = featured<0 ? 0 : featured;
        float x = 292+214*inspect;
        Point(x,410);
        yield return new WaitForSecondsRealtime(.65f);
        yield return new WaitForEndOfFrame();
        CaptureFrame("PrayerTooltip");
        yield return Click(x,410,MouseButton.Right);
        Check(Field<int>("prayerDetail")==inspect,"右键已翻开档案进入详情");
        yield return Capture("PrayerArchive");
        yield return Click(1260,757,MouseButton.Right);
        Check(Stage()=="Gifts" && Field<int>("prayerDetail")==-1,"查阅后保留翻牌结果");
        yield return Click(720,752);
        Check(Stage()=="Lit" && Reload().Results.Length==0 && Reload().Candles==4,
            "未勾选跳过，赐予页点击蜡烛直接开始下一次书写，尚未扣费");
        yield return Escape();
        Check(Stage()=="Ready" && Reload().Candles==4, "连续祈祷点燃后取消，无额外消耗");
        yield return Click(930,851);
        Check(Reload().Skip,"首次祈祷后可保存跳过偏好");
        yield return Capture("Skip");
        yield return Click(720,752);
        Check(AllBacks() && Reload().Prayers==2 && Reload().Candles==3 &&
            !ReadyToContinue(Field<double>("ritualStart")),"勾选跳过后直接进入赐予页，五份均为卡背");
        var second = Reload();
        yield return Click(720,752);
        Check(AllBacks() && Reload().Prayers==2 && Reload().Candles==3 && Reload().Results.SequenceEqual(second.Results),
            "双击蜡烛不误耗下一根或自动翻面");
        yield return Capture("SkipBacks");
        yield return Click(292,410);
        double first = Flips()[0];
        Check(first>0 && Flips().Skip(1).All(time=>time==0),"跳过仪式后仍可逐张翻开");
        yield return Click(720,792);
        Check(Flips()[0]==first && Flips().Skip(1).All(time=>time>first) && Flips().Skip(1).Distinct().Count()==1,
            "全部翻开时保留已启动的单张翻面，其余四张同步翻面");
        yield return new WaitUntil(()=>ReadyToContinue(Time.realtimeSinceStartupAsDouble));
        Check(Reload().Prayers==2 && Reload().Candles==3 && Reload().Results.SequenceEqual(second.Results),
            "全部翻开不重复发放或消耗蜡烛");
        yield return Click(930,851);
        Check(!Reload().Skip && Reload().Results.SequenceEqual(second.Results) &&
            ReadyToContinue(Time.realtimeSinceStartupAsDouble), "赐予页取消跳过不会盖回已翻开的五张档案");
        yield return Click(930,851);
        yield return Click(292,410,MouseButton.Right);
        Check(Field<int>("prayerDetail")==0, "全部翻开后右键可查阅档案");
        yield return Escape();
        yield return Capture("ContinuePrayer");
        yield return Click(720,752);
        var saved = Reload();
        Check(AllBacks() && saved.Prayers==3 && saved.Candles==2 && saved.Results.Length==5 &&
            !ReadyToContinue(Field<double>("ritualStart")) && Field<int>("prayerHover")==-1,
            "跳过后连续祈祷，上一批保留在收藏，新一批从五张卡背开始");
        var restored = new GameFlow(t.Combat) { RitualKey = flow.RitualKey, DraftKey = TestKey };
        flow.Dispose();
        flow = restored;
        typeof(CombatManager).GetProperty(nameof(CombatManager.Flow), Instance).SetValue(t.Combat, flow);
        yield return null;
        yield return null;
        yield return Click(653,777);
        Check(flow.ScreenPage == GameFlow.Page.Home && !flow.Wallet.CanTrade &&
            flow.Wallet.Results.SequenceEqual(saved.Results), "有未关闭的祈祷结果时，构筑不会提前拆解祈祷所得");
        yield return Click(393,777);
        Check(AllBacks() && !ReadyToContinue(Time.realtimeSinceStartupAsDouble) &&
            Reload().Results.SequenceEqual(saved.Results) && Reload().Candles==2,
            "重进祈祷恢复同一批卡背，没重复扣费或发奖");
        yield return Click(720,792);
        Check(Flips()[0]>0 && Flips().Distinct().Count()==1, "五份都未翻时可一键全部翻开");
        yield return new WaitUntil(()=>ReadyToContinue(Time.realtimeSinceStartupAsDouble));
        yield return Click(1260,757,MouseButton.Right);
        Check(Stage()=="Ready" && Reload().Results.Length==0 && Reload().Candles==2,"空白处右键返回，无额外消耗");
        yield return Escape();
        var library = new DeckCollection(t.Current.setup,t.UI,TestKey,flow.Wallet);
        var rewards = snapshot.Results.Concat(second.Results).Concat(saved.Results).ToArray();
        Check(flow.ScreenPage==GameFlow.Page.Home && !PlayerPrefs.HasKey(TestKey) &&
            library.Cards.Values.Sum(c => c.Owned) == rewards.Length &&
            library.Cards.Values.All(c => c.Owned == rewards.Count(id => id == c.Id)),
            "收藏和套牌存档分开，构筑读取连续三批祈祷的真实副本");
        if (standardSize>=0)
        {
            sizeIndex.SetValue(view,standardSize);
            for (int i=0;i<20;i++) yield return null;
        }
        yield return Click(393,777);
        if (standardSize>=0) yield return Capture("Prayer43");
        yield return Click(720,752);
        if (standardSize>=0) yield return Capture("Backs43");
        for (int i=0; i<5; i++) yield return Click(292+214*i,410);
        yield return new WaitUntil(()=>ReadyToContinue(Time.realtimeSinceStartupAsDouble));
        Check(Flips().Distinct().Count()==5,"跳过后可以完全手动逐张翻开");
        if (standardSize>=0) yield return Capture("Gifts43");
        yield return Click(720,752);
        var last = Reload();
        Check(AllBacks() && last.Candles==0,"最后一根蜡烛也先显示卡背");
        yield return Click(720,792);
        yield return new WaitUntil(()=>ReadyToContinue(Time.realtimeSinceStartupAsDouble));
        yield return Click(720,752);
        Check(Stage()=="Gifts" && ReadyToContinue(Time.realtimeSinceStartupAsDouble) &&
            last.Prayers==5 && last.Candles==0 &&
            Reload().Results.SequenceEqual(last.Results) && catalog.Cards.Keys.Sum(last.Count)==25,
            "蜡烛耗尽保留末批赐予，点击空灯座不消耗也不重复发放");
        yield return Click(491,851);
        Check(flow.ScreenPage==GameFlow.Page.Shop && Reload().CanTrade, "蜡烛耗尽可从赐予页直接前往商店");
        done = true;
    }
}
#endif
