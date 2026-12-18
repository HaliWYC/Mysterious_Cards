#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// 隔离工程中使用 -batchmode -executeMethod DeckStudioChecks.Begin -deckCheckOutput <截图目录>。
// 从 Boot 进入 Play，走与实际玩家相同的菜单输入。存档仅使用本次检查独有的键。
public static partial class DeckStudioChecks
{
    private enum Phase { Prepare, Entering, Exercise, Leaving }
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string TestKey = "DeckStudioChecks." + Guid.NewGuid().ToString("N");
    private static Phase phase;
    private static string output, error, step = "Boot";
    private static double deadline;
    private static int frame, passed, originalSize = -1, standardSize = -1;
    private static bool done, inspectionOnly;
    private static EditorWindow view;
    private static PropertyInfo sizeIndex;
    private static GameFlow flow;
    private static Mouse mouse;
    private static MouseState pointer;
    private static Keyboard keyboard;
    private static InputSettings.BackgroundBehavior background;
    private static InputSettings.EditorInputBehaviorInPlayMode inputRouting;

    private static void FeedPointer()
    {
        // 编辑器也有自己的输入更新，按键边沿只交给 Play 模式的动态帧。
        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        mouse.MakeCurrent();
        InputSystem.QueueStateEvent(mouse, pointer);
    }

    // 与战场回归相同，隔离批处理中的系统指针事件，避免覆盖虚拟鼠标的按下或松开。
    private static void IgnoreOtherPointers(InputEventPtr input, InputDevice device)
    {
        if (device is UnityEngine.InputSystem.Pointer && device != mouse && (input.IsA<StateEvent>() || input.IsA<DeltaStateEvent>()))
            input.handled = true;
    }

    // 复用同一隔离工程、虚拟输入和截图流程，独立检查战场档案，无需打包。
    public static void BeginInspection()
    {
        inspectionOnly = true;
        Begin();
    }

    public static void Begin()
    {
        if (!Application.isBatchMode || !EditorSettings.enterPlayModeOptionsEnabled ||
            !EditorSettings.enterPlayModeOptions.HasFlag(EnterPlayModeOptions.DisableDomainReload))
            throw new InvalidOperationException("请用隔离工程的批处理 Play 模式检查套牌构筑，保持禁用域重载。");

        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-deckCheckOutput");
        output = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Logs/DeckStudioChecks";
        Directory.CreateDirectory(output);
        deadline = EditorApplication.timeSinceStartup + 120;
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }

    private static void OnLog(string message, string trace, LogType type)
    {
        if (error == null && type is LogType.Error or LogType.Exception or LogType.Assert)
            error = message + "\n" + trace;
    }

    // 仅选择已有预设，不创建或修改 Game View 的分辨率列表。
    private static void ChooseSize()
    {
        var assembly = typeof(EditorWindow).Assembly;
        view = EditorWindow.GetWindow(assembly.GetType("UnityEditor.GameView"));
        view.Focus();
        sizeIndex = view.GetType().GetProperty("selectedSizeIndex", Instance);
        originalSize = (int)sizeIndex.GetValue(view);
        var sizes = assembly.GetType("UnityEditor.GameViewSizes");
        var singleton = typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance").GetValue(null);
        var method = sizes.GetMethods(Instance).First(m => m.Name == "GetGroup" &&
            m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsEnum);
        var group = method.Invoke(singleton, new[] { Enum.Parse(method.GetParameters()[0].ParameterType, "Standalone") });
        var labels = (string[])group.GetType().GetMethod("GetDisplayTexts", Instance).Invoke(group, null);
        int wide = Array.FindIndex(labels, s => s.Contains("1920") && s.Contains("1080"));
        standardSize = Array.FindIndex(labels, s => s.Contains("1024") && s.Contains("768"));
        if (wide >= 0) sizeIndex.SetValue(view, wide);
    }

    private static void Tick()
    {
        try
        {
            if (error != null) throw new InvalidOperationException(error);
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(step);
            if (EditorApplication.isCompiling) return;
            if (phase == Phase.Prepare)
            {
                EditorSceneManager.OpenScene(GameScenes.Boot);
                ChooseSize();
                phase = Phase.Entering;
                EditorApplication.EnterPlaymode();
                return;
            }
            if (phase == Phase.Leaving)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Finish(null);
                return;
            }
            if (!Application.isPlaying || Time.frameCount == frame) return;
            frame = Time.frameCount;
            view.Repaint();
            if (phase == Phase.Entering)
            {
                var t = TransitionManager.Instance;
                if (!t || t.IsBusy || !t.Current || t.Current.View == null || !t.Combat || !t.UI || Screen.height < 300)
                    return;
                // 批处理跳过了 StartMatch 中的菜单创建。
                flow = new GameFlow(t.Combat) { DraftKey = TestKey, RitualKey = TestKey+".Prayer" };
                typeof(CombatManager).GetProperty(nameof(CombatManager.Flow), Instance).SetValue(t.Combat, flow);
                background = InputSystem.settings.backgroundBehavior;
                inputRouting = InputSystem.settings.editorInputBehaviorInPlayMode;
                // 隔离工程在后台运行，虚拟鼠标和键盘事件应交给游戏视图，避免被编辑器窗口截走。
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                mouse = InputSystem.AddDevice<Mouse>();
                InputSystem.onEvent += IgnoreOtherPointers;
                InputSystem.onBeforeUpdate += FeedPointer;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                phase = Phase.Exercise;
                t.Combat.StartCoroutine(prayerOnly ? ExercisePrayer(t) : inspectionOnly ? InspectBattle(t) : Exercise(t.Combat));
            }
            else if (done)
            {
                ReleaseInput();
                phase = Phase.Leaving;
                EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception ex) { Finish(ex); }
    }

    private static void ReleaseInput()
    {
        InputSystem.onEvent -= IgnoreOtherPointers;
        InputSystem.onBeforeUpdate -= FeedPointer;
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        InputSystem.settings.backgroundBehavior = background;
        InputSystem.settings.editorInputBehaviorInPlayMode = inputRouting;
    }

    private static void Finish(Exception failure)
    {
        if (phase == Phase.Exercise) ReleaseInput();
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= OnLog;
        if (PlayerPrefs.HasKey(TestKey) || PlayerPrefs.HasKey(TestKey+".Prayer"))
        {
            PlayerPrefs.DeleteKey(TestKey+".Prayer");
            PlayerPrefs.DeleteKey(TestKey);
            PlayerPrefs.Save();
        }
        if (view && originalSize >= 0) sizeIndex.SetValue(view, originalSize);
        if (failure == null) Debug.Log($"DeckStudioChecks PASS {passed} checks · {output}");
        else Debug.LogError($"DeckStudioChecks FAIL {step} · {failure}");
        EditorApplication.Exit(failure == null ? 0 : 1);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException($"{label} · {flow.ScreenPage}, S{flow.DraftSequence}, {flow.PoolCount} cards");
        passed++;
        Debug.Log("DeckStudioChecks OK " + label);
    }

    private static void Point(float x, float y, MouseButton button = MouseButton.Left, bool pressed = false)
    {
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var position = new Vector2(Screen.width / 2f + (x - 720) * scale, Screen.height / 2f - (y - 450) * scale);
        pointer = new MouseState { position = position }.WithButton(button, pressed);
    }

    private static IEnumerator Click(float x, float y, MouseButton button = MouseButton.Left)
    {
        step = $"{flow.ScreenPage} {button} ({x},{y})";
        var control = button == MouseButton.Right ? mouse.rightButton : mouse.leftButton;
        Point(x, y);
        yield return null;
        Point(x, y, button, true);
        // 批处理编辑器的输入更新与协程帧不一定同步，等待按键真正生效再松开。
        yield return new WaitUntil(() => control.isPressed);
        yield return new WaitForEndOfFrame();
        Point(x, y, button);
        yield return new WaitUntil(() => !control.isPressed);
        yield return new WaitForEndOfFrame();
        yield return null;
    }

    private static IEnumerator Escape()
    {
        step = "Escape";
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        yield return null;
    }

    private static IEnumerator DragThumb(float x, float start, float end)
    {
        step = $"Drag ({x},{start}) to ({x},{end})";
        Point(x,start);
        yield return null;
        Point(x,start,pressed:true);
        yield return null;
        Point(x,end,pressed:true);
        yield return null;
        Point(x,end);
        yield return null;
        yield return null;
    }

    private static GameFlow.DeckLayout Layout => GameFlow.EditorLayout;
    private static IEnumerator ClickBackFromEditor() => Click(Layout.Mid-106,849);
    private static IEnumerator ClickReset() => Click(Layout.Reset.center.x,Layout.Reset.center.y);
    private static IEnumerator ClickFilter() => Click(Layout.FilterButton.center.x,Layout.FilterButton.center.y);
    private static IEnumerator ClickOption(float x, float y) => Click(Layout.FilterButton.x+x,Layout.FilterButton.yMax+7+y);
    private static IEnumerator ClickCard(int col = 0, int row = 0, MouseButton button = MouseButton.Left)
        => Click(Layout.CardX(col),Layout.CardY(row),button);

    private static IEnumerator ChooseSequence(int? sequence, bool capture = false)
    {
        yield return Click(Layout.SequenceButton.center.x, Layout.SequenceButton.center.y);
        if (capture) yield return Capture("Sequences");
        var target = Layout.SequenceChoice(sequence).center;
        yield return Click(target.x, target.y);
    }

    private static IEnumerator Search(string query, int expected = 1)
    {
        yield return ClickReset();
        // 原先独立关键词按钮的位置也应能直接输入搜索文字。
        yield return Click(Layout.SearchBox.xMax-80,GameFlow.DeckLayout.ToolbarY);
        step = "search " + query;
        foreach (char ch in query) InputSystem.QueueTextEvent(keyboard, ch);
        yield return null;
        yield return null;
        Check(flow.PoolCount == expected, $"搜索「{query}」得到 {expected} 张牌");
    }

    private static IEnumerator Capture(string name)
    {
        step = "capture " + name;
        Point(709, 17);
        yield return new WaitForSecondsRealtime(.35f);
        yield return new WaitForEndOfFrame();
        CaptureFrame(name);
        yield return null;
        yield return null;
    }

    private static void CaptureFrame(string name)
    {
        var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        try
        {
            image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
            image.Apply(false);
            if (name == "Draft" || name == "Draft43")
                CheckListArtwork(image);
            if (name == "FramePalette") CheckRenderedFrames(image);
            if (name is "FoolFrames" or "FoolFrames43") CheckRenderedFoolFrames(image);
            if (name is "Craft" or "Crafted" or "Unowned")
            {
                // 仅采样庇护的立绘内部，避免把卡框的颜色算进未持有的灰度效果。
                float scale = Mathf.Min(image.width/1440f, image.height/900f);
                float chroma = 0;
                int samples = 0;
                for (int y = 210; y < 660; y += 5)
                for (int x = 120; x < 360; x += 5)
                {
                    var c = image.GetPixel(Mathf.RoundToInt(image.width/2f + (x-720)*scale),
                        Mathf.RoundToInt(image.height/2f + (450-y)*scale));
                    chroma += c.maxColorComponent - Mathf.Min(c.r,c.g,c.b);
                    samples++;
                }
                chroma /= samples;
                Check(name == "Crafted" ? chroma > .16f : chroma < .12f, $"{name} 庇护立绘的持有状态显色 {chroma:F2}");
            }
            if (name == "ArchiveReferences")
            {
                // 正文羊皮纸上只有引用的卡名是纯白。验证实际渲染，避免标签正确但字被遮住。
                float scale = Mathf.Min(image.width / 1440f, image.height / 900f);
                int white = 0;
                for (int y = 240; y < 650; y += 2)
                    for (int x = 522; x < 969; x += 2)
                    {
                        var pixel = image.GetPixel(Mathf.RoundToInt(image.width/2f + (x-720)*scale),
                            Mathf.RoundToInt(image.height/2f + (450-y)*scale));
                        if (pixel.r > .94f && pixel.g > .94f && pixel.b > .94f) white++;
                    }
                Check(white > 35, "小丑正文的飞刀引用有可见白色字形");
            }
            var bytes = image.EncodeToPNG();
            Check(bytes.Length > 10000, $"{name} {image.width}×{image.height}");
            File.WriteAllBytes(Path.Combine(output, name + ".png"), bytes);
        }
        finally { UnityEngine.Object.Destroy(image); }
    }

    private static IEnumerator InspectBattle(TransitionManager t)
    {
        step = "战场卡牌档案";
        var original = t.Current.setup;
        var setup = UnityEngine.Object.Instantiate(original);
        var deck = ScriptableObject.CreateInstance<DeckData_SO>();
        try
        {
            flow.StartLocal(GameFlow.Mode.Local);
            yield return Capture("DreamOpening");
            var opening = (AbilityCarousel)typeof(CombatUI).GetField("opening", Instance).GetValue(t.UI);
            Check(opening is { Opening: true, ScryLayout: true } && opening.Correct == "占卜成功" &&
                opening.Incorrect == "占卜失败", "开局占卜与档案使用相同的四字结果标签");

            // 测试只替换内存副本的起手与站位，使用正式卡牌、能力及本地化。
            setup.p1Hero.entryIds = setup.p2Hero.entryIds = new[] { "readHand" };
            setup.usePlacement = true;
            // 让守卫保护秘术师，覆盖普通卡的战场状态引用。
            var front = Array.FindIndex(setup.placement, p => p.row == 5 && p.column == 3);
            setup.placement[front].card = setup.cards.Single(c => c.CardId == "guard");
            setup.randomFirstPlayer = setup.shuffle = setup.firstPlayerDraws = false;
            setup.firstPlayer = 1;
            deck.entries = new[] { "dowsing", "guard", "endlessEncore", "fireball", "mistwalker" }.Select(id =>
                new DeckData_SO.Entry { card = setup.cards.Single(c => c.CardId == id), count = 1 }).ToArray();
            setup.openingHand = deck.entries.Length;
            setup.p1Deck = setup.p2Deck = deck;
            t.Current.setup = setup;
            t.Combat.StartMatch(t.Current);
            yield return new WaitForSecondsRealtime(2);
            for (int row = 0; row < BoardState.Rows; row++)
            {
                var rect = t.Combat.View.CardBounds(BoardState.Index(row, BoardState.Columns / 2));
                Check(Mathf.Abs(rect.width / rect.height - CardManager.PortraitAspect) < .001f,
                    $"第 {row + 1} 排投影后的卡面比例为 7∶10");
            }
            Check(t.Combat.Hand.Any(c => c.Card.CardId == "endlessEncore"), "实牌永不谢幕已在手中");
            foreach (var step in CardInspectionChecks.Run(t.Combat, keyboard,
                state => pointer = state, Check, CaptureFrame))
                yield return step;
            yield return InspectKnives(t, setup);

            // 在隔离对局中真实打出卡牌。反制事件引用打出后的实例编号，与手牌副本编号不同。
            var encore = t.Combat.Hand.Single(c => c.Card.CardId == "endlessEncore");
            var battle = t.Combat.Battle;
            var overlay = t.Combat.View.Overlay;
            battle.Player(encore.OwnerId).AddCounter(encore.Card.CardType);
            var play = BattleAction.Play(encore.OwnerId, encore.Card.CardId, handId: encore.Id);
            play.Targets = new[] { battle.Board.At(BoardState.Index(1, 6)).Id };
            var result = battle.Execute(play);
            Check(result.Success && result.Events.Any(e => e.Kind == BattleEventType.Countered &&
                battle.GetCard(e.SourceId)?.Origin == encore), $"反制永不谢幕，事件对应同一张牌（{result.Reason}）");
            overlay.BeginDraw(battle, result.Events, false);
            Check(overlay.ShowingCountered, "反制回放使用本次出牌的实例");
            yield return new WaitForEndOfFrame();
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            CaptureFrame("FoolTear");
            overlay.FinishDraw();
            Check(!t.Combat.Hand.Contains(encore), "被反制的永不谢幕正常移除");

            // 起手只拿前两张，余下三张可在同一次卜杖寻物中对照专属框和基础框。
            setup.openingHand = 2;
            t.Combat.StartMatch(t.Current);
            battle = t.Combat.Battle;
            var dowsing = t.Combat.Hand.Single(c => c.Card.CardId == "dowsing");
            var discover = battle.Execute(BattleAction.Play(dowsing.OwnerId, dowsing.Card.CardId, handId:dowsing.Id));
            Check(discover.Success && battle.HasPendingScry, "卜杖寻物展示剩余三张备选卡");
            var panel = new ScryPanel(battle, new CombatText(false,t.UI.tables,setup));
            int special = panel.Choice.Cards.ToList().FindIndex(CardManager.UsesFoolFrame);
            Check(special >= 0 && panel.Choice.Cards.Count == 3, "备选卡中包含愚者专属框");
            var face = panel.Slot(special);
            Check(face.height > panel.Slot((special+1)%3).height && face.yMin > 260 && face.yMax < 620 &&
                panel.Hit(new Vector2(face.center.x,face.yMin+8)) == special,
                "占卜专属框避开上下文字，突出的徽记可选");
            yield return Capture("FoolDiscovery");
        }
        finally
        {
            t.Current.setup = original;
            t.Combat.StartMatch(t.Current);
            UnityEngine.Object.Destroy(deck);
            UnityEngine.Object.Destroy(setup);
        }
        done = true;
    }

    private static IEnumerator InspectKnives(TransitionManager t, CombatSetup_SO setup)
    {
        var battle = t.Combat.Battle;
        var ally = battle.Board.At(BoardState.Index(6,3));
        var zh = new CombatText(false,t.UI.tables,setup);
        var allyTip = new UnitTooltip(ally,zh,t.Combat.View.Overlay,"",battle);
        var allyEntry = new DeckArchiveEntry(ally.Card,zh,allyTip,null);
        Check(allyEntry.RichDescription.Contains("<b><color=#FFFFFF>守卫</color></b>") &&
            allyEntry.Derivatives.Count == 0, "守望状态引用守卫，但不把守卫列作衍生物");
        var hero = battle.Hero(battle.ViewerId);
        hero.Advance(hero.Definition.Advancement.Candidates.Single(a => a.ConjuresKnives));
        foreach (bool english in new[] { false, true })
        {
            var terms = new CombatText(english, t.UI.tables, setup);
            var tip = new UnitTooltip(hero, terms, t.Combat.View.Overlay, "", battle);
            var entry = new DeckArchiveEntry(hero.Card, terms, tip, null);
            string vanish = terms.Text("keyword.Evanescent");
            Check(!entry.KeywordIds.Contains("keyword.Evanescent") && !entry.Description.Contains(vanish) &&
                !entry.KeywordSummary.Contains(vanish) && entry.Derivatives.All(d => d.Description.Contains(vanish)),
                "战场英雄档案与悬停不带消逝，轻重飞刀各自保留");
            Check(entry.Derivatives.Select(d => d.Entry?.Definition.CardId).SequenceEqual(new[] { "lightKnife", "heavyKnife" }) &&
                entry.Derivatives.All(d => d.Artwork && d.Entry.Tags.Length > 0 && d.Description.Length > 0 &&
                    entry.RichDescription.Contains("<b><color=#FFFFFF>" + d.Name + "</color></b>")),
                "小丑说明白字加粗引用两张飞刀，衍生牌各有完整档案");
            Check(entry.Keywords.Take(entry.KeywordIds.Length).Select(k => k.Id).SequenceEqual(entry.KeywordIds) &&
                entry.Keywords.Select(k => k.Id).SequenceEqual(entry.KeywordIds.Concat(
                    entry.Derivatives.SelectMany(d => d.Entry.KeywordIds)).Distinct()) &&
                entry.Keywords.Any(k => k.Id == "keyword.Token") && !entry.KeywordIds.Contains("keyword.Token"),
                "衍生物关键词在本体之后去重，不改变构筑关键词");
        }
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var screen = new Rect(Vector2.zero, new Vector2(Screen.width,Screen.height) / scale) { center = new Vector2(720,450) };
        var portrait = BoardOverlay.HeroPortrait(screen).center;
        Point(Mathf.RoundToInt(portrait.x),Mathf.RoundToInt(portrait.y));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        Check(t.UI.IsInspecting && t.UI.InspectedCard == hero.Card, "Shift 打开小丑当前档案");
        yield return Click(990, 321);
        yield return Capture("ArchiveReferences");
        yield return Click(990, 665);
        yield return Click(1376, 764);
        yield return Capture("ArchiveDerivatives");
        yield return Escape();
    }

    // 只采样卡名和数量之间的图像区。没有画出切片时，这里每行都是同一块底色。
    private static void CheckListArtwork(Texture2D image)
    {
        float scale = Mathf.Min(image.width / 1440f, image.height / 900f);
        int distinct = 0;
        for (int row = 0; row < 10; row++)
        {
            int y = Mathf.RoundToInt(image.height / 2f + (450 - 351 - row * 41) * scale);
            float low = 1, high = 0;
            for (float x = Layout.List.xMax-94; x < Layout.List.xMax-36; x += 2)
            {
                float light = image.GetPixel(Mathf.RoundToInt(image.width / 2f + (x - 720) * scale), y).grayscale;
                low = Mathf.Min(low, light);
                high = Mathf.Max(high, light);
            }
            if (high - low > .08f) distinct++;
        }
        Check(distinct >= 5, $"左栏显示卡图切片 {image.width}×{image.height}");
    }

    private static IEnumerator OpenSavedDeck(int index = 0, bool delete = false)
    {
        var row = GameFlow.LibraryRow(index);
        var point = (delete ? GameFlow.LibraryDelete(row) : row).center;
        return Click(point.x,point.y);
    }

    // 使用 UI 场景内的真实横条和符号，避免测试替身掩盖漏配、错序或锁定途径误选。
    private static IEnumerator CheckPathwayScrolling(TransitionManager t)
    {
        var hall = t.UI.hall;
        var paths = Enum.GetValues(typeof(PathwayType)).Cast<PathwayType>().Where(p => p != PathwayType.None);
        Check(hall.pathwayStrips.Select(strip => strip.pathway).SequenceEqual(paths),"场景列出全部途径，顺序与灰雾档案一致");
        var groups = GameFlow.GroupPathways(hall.pathwayStrips).ToArray();
        var expected = new[] { "Mysteries", "Almighty", "Darkness", "Calamity", "Origin", "Knowledge", "Light", "Anarchy", "Devils" };
        Check(groups.Select(g => g.Key).SequenceEqual(expected.Select(name => "oldOne." + name)) &&
              groups.Select(g => g.Count()).SequenceEqual(new[] { 3, 5, 3, 2, 2, 2, 1, 2, 2 }) &&
              groups.SelectMany(g => g).Select(strip => strip.pathway).SequenceEqual(paths),
              "九个旧日的名称、归属、顺序和途径数与灰雾档案一致");
        var partial = new[] { hall.pathwayStrips[4], null, hall.pathwayStrips[2], hall.pathwayStrips[4], new CombatUI.PathwayStrip() };
        var restored = GameFlow.GroupPathways(partial).ToArray();
        Check(restored[0].First() == partial[2] && restored[1].First() == partial[0] &&
              restored.Select(g => g.Key).SequenceEqual(groups.Select(g => g.Key)) &&
              restored.Zip(groups,(a,b) => a.OrderBy(s => s.pathway).Select(s => s.pathway).SequenceEqual(b.Select(s => s.pathway))).All(ok => ok),
              "缺少美术配置时按归属补齐途径，忽略空项与重复项，保留组内配置顺序");
        Check(hall.pathwayInk && hall.pathwayInk.mainTexture && hall.pathwayInk.shader.isSupported,"途径图集与着色材质可用");
        foreach (var strip in hall.pathwayStrips)
            if (strip.symbol && strip.symbol.texture == hall.pathwayInk.mainTexture)
                Check(strip.symbol.name == strip.pathway.ToString(),strip.pathway + " 对应正确的途径徽记");

        yield return Click(653,777);
        yield return Click(Layout.Mid,150);
        yield return Click(240,450);
        yield return Click(140,207);
        yield return DragThumb(262,204,222);
        yield return Click(140,207);
        Check(flow.ScreenPage==GameFlow.Page.DeckPath && flow.DraftAbility==null,"旧日标题停在顶部时不会误选下方的愚者");
        yield return DragThumb(262,222,201);
        yield return Click(97,406);
        Check(flow.ScreenPage==GameFlow.Page.DeckPath && flow.DraftAbility==null,"点击锁不会选择其他途径");
        // 分别滚到上帝、永恒之暗、根源之神和末屏的光之钥。
        foreach (var (y, image) in new[] { (312.24f,"PathList4"), (471.14f,"PathList9"), (639.96f,"PathList14"), (790f,"PathListEnd") })
        {
            yield return DragThumb(262,204,y);
            yield return Capture(image);
            yield return Click(140,746);
            Check(flow.ScreenPage==GameFlow.Page.DeckPath && flow.DraftAbility==null,"未开放途径不能进入构筑 " + image);
        }
        if (standardSize >= 0)
        {
            // 让最长的「命运之轮途径」完整入屏，同时确认缺少徽记也不会解锁。
            int wide = (int)sizeIndex.GetValue(view);
            var last = hall.pathwayStrips.Last();
            var icon = last.symbol;
            try
            {
                sizeIndex.SetValue(view,standardSize);
                last.symbol = null;
                for (int i = 0; i < 20; i++) yield return null;
                yield return Capture("PathList43");
                yield return Click(161,746);
                Check(flow.ScreenPage==GameFlow.Page.DeckPath && flow.DraftAbility==null,"缺少符号的途径依旧锁定");
            }
            finally
            {
                last.symbol = icon;
                sizeIndex.SetValue(view,wide);
            }
            for (int i = 0; i < 20; i++) yield return null;
        }
        yield return DragThumb(262,775,201);
        Point(140,287);
        pointer.scroll = Vector2.down * 120;
        yield return null;
        Point(140,287);
        yield return null;
        yield return Capture("PathPinned");
        yield return Click(140,287);
        Check(flow.ScreenPage==GameFlow.Page.DeckPath,"向下滚动后愚者移出视窗");
        pointer.scroll = Vector2.up * 120;
        yield return null;
        Point(140,287);
        yield return null;
        yield return Click(212,287);
        Check(flow.ScreenPage==GameFlow.Page.DeckAbility,"滚回首项，点击愚者徽记打开能力列表");
        yield return Click(420,600);
        yield return DragThumb(262,204,790);
        yield return Click(213,746);
        Check(Preview.Id=="cardThrow" && flow.DraftAbility==null,"滚动途径、点击锁定徽记不影响能力预览和草稿");
        yield return Escape();
        yield return Click(140,287);
        Check(flow.ScreenPage==GameFlow.Page.DeckPath,"从能力页返回时保持途径列表的滚动位置");
        yield return DragThumb(262,775,201);
        if (standardSize >= 0)
        {
            int wide = (int)sizeIndex.GetValue(view);
            try
            {
                sizeIndex.SetValue(view,standardSize);
                for (int i = 0; i < 20; i++) yield return null;
                yield return Capture("Path43");
            }
            finally { sizeIndex.SetValue(view,wide); }
            for (int i = 0; i < 20; i++) yield return null;
        }
        yield return Click(62,287);
        Check(flow.ScreenPage==GameFlow.Page.DeckAbility,"点击途径名称与点击徽记进入同一页");
        yield return Escape();
        yield return Escape();
        yield return Escape();
        yield return Click(Layout.Mid,849);
        Check(flow.ScreenPage==GameFlow.Page.Home && !PlayerPrefs.HasKey(TestKey),"浏览途径后退出不落盘");
    }

    private static IEnumerator CreateDraft(int abilityIndex, bool capture = false)
    {
        yield return Click(Layout.Mid,150);
        Check(flow.ScreenPage == GameFlow.Page.DeckMode, "新建套牌选择模式");
        if (capture) yield return Capture("Modes");
        yield return Click(240, 450);
        Check(flow.ScreenPage == GameFlow.Page.DeckPath, "低序列选择途径");
        if (capture) yield return Capture("Path");
        yield return Click(141,287);
        Check(flow.ScreenPage == GameFlow.Page.DeckAbility, "愚者途径选择占卜能力");
        if (capture)
        {
            Check(RelatedCollapsed && Preview.RelatedIds.Length > 0, "初次进入能力选择时相关档案收起");
            yield return Click(1008,650);
            Check(flow.ScreenPage == GameFlow.Page.DeckAbility && flow.DetailId == null && RelatedCollapsed,
                "收起后单击不会点到隐藏的档案");
            yield return Capture("Abilities");
            yield return Click(1287,201);
            Check(AbilityDetail?.Id == "readHand" && flow.SavedCount == 0,"新建页查阅开局能力不会选定或保存");
            yield return Capture("SeerAbility");
            yield return Click(720,437,MouseButton.Right);
            yield return Click(1008,745);
            Check(!RelatedCollapsed, "点击相关档案后才显示推荐牌");
            yield return Click(420,386,MouseButton.Right);
            Check(Preview.Id == "dream" && AbilityDetail == null && RelatedCollapsed,"右键更换候选后收起相关档案");
            yield return Capture("DreamAbility");
            yield return Click(420,600);
            yield return Click(1288,849);
            Check(Preview.Id == "cardThrow" && flow.ScreenPage == GameFlow.Page.DeckAbility &&
                flow.SavedCount == 0,"预览晋升能力不能开始构筑");
            yield return Click(1008,745);
            yield return Capture("AbilityLinks");
            yield return Click(1287,232);
            Check(RelatedCollapsed, "跳转到衍生物时暂时收起已展开的相关档案");
            yield return Capture("AbilityDerivatives");
            yield return Click(1287,232);
            Check(!RelatedCollapsed && Preview.Archive.Derivatives.Count == 2 && flow.DraftAbility == null,
                "回到同一能力后保留主动展开状态，不创建草稿");
            yield return CheckManyAbilities();
        }
        yield return Click(420,224 + 81 * abilityIndex);
        Check(flow.ScreenPage == GameFlow.Page.DeckAbility, "单击只预览能力");
        yield return Click(1288,849);
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.DraftSequence == 9 &&
            flow.Draft.Total(9) == 0 && !flow.Draft.CanUndo, "确认能力后进入空白编辑页");
    }

    private static DeckAbilityInfo AbilityDetail =>
        (DeckAbilityInfo)typeof(GameFlow).GetField("abilityDetail",Instance).GetValue(flow);
    private static DeckAbilityInfo Preview =>
        (DeckAbilityInfo)typeof(GameFlow).GetProperty("PreviewAbility",Instance).GetValue(flow);
    private static bool RelatedCollapsed =>
        (bool)typeof(GameFlow).GetField("relatedCollapsed",Instance).GetValue(flow);

    // 仅在预览缓存内扩充候选数，不向序列资产或套牌存档写入测试能力。
    private static IEnumerator CheckManyAbilities()
    {
        var byRank = (System.Collections.Generic.Dictionary<int,DeckAbilityInfo[]>)
            typeof(GameFlow).GetField("promotionAbilities",Instance).GetValue(flow);
        var original = byRank[8];
        byRank.TryGetValue(6,out var prior);
        try
        {
            byRank[8] = Enumerable.Range(0,9).Select(i =>
            {
                var item = original[i % original.Length];
                return new DeckAbilityInfo { Id = "preview" + i, Name = item.Name + " " + (i+1),
                    Description = item.Description, Archive = item.Archive, Artwork = item.Artwork };
            }).ToArray();
            byRank[6] = new[] { new DeckAbilityInfo {
                Id = "locked", Name = original[1].Name, Archive = original[1].Archive, Artwork = original[1].Artwork,
                RelatedIds = flow.Draft.Pool(new DeckDraftFilter()).Take(5).Select(x => x.Id).ToArray()
            } };
            yield return null;
            yield return null;
            yield return DragThumb(586,151,785);
            yield return Click(420,748);
            yield return Click(1288,849);
            Check(Preview.Id=="locked" && flow.ScreenPage==GameFlow.Page.DeckAbility && flow.SavedCount==0,
                "模式外能力可查看、不能确认");
            Check(RelatedCollapsed, "切换候选后相关档案不自动展开");
            yield return Click(1008,745);
            yield return Click(1336,648);
            yield return Click(1008,650,MouseButton.Right);
            Check(flow.DetailId==Preview.RelatedIds[4],"锁定能力的相关档案支持翻页与右键查阅");
            yield return Escape();
            yield return Click(420,615);
            Check(Preview.Id=="preview8", "滚动后可以查看第九项能力");
            yield return Click(1287,201);
            Check(AbilityDetail?.Id=="preview8","长列表打开完整档案");
            yield return Escape();
            yield return Click(420,534);
            Check(Preview.Id=="preview7","退出详情保留能力列表的滚动位置");
            yield return DragThumb(586,769,142);
            yield return Click(420,224);
        }
        finally
        {
            byRank[8] = original;
            if (prior == null) byRank.Remove(6); else byRank[6] = prior;
        }
    }

    private static void CheckAbilities(CombatSetup_SO setup, CombatUI ui, DeckCollection catalog)
    {
        CheckKeywordIndex(catalog);
        var choices = DeckAbilityInfo.Read(setup, catalog.Terms);
        Check(choices.Length == 3 && choices.Select(a => a.Name).SequenceEqual(catalog.AbilityNames) &&
            choices.Select(a => a.Id).SequenceEqual(setup.p1Hero.entryIds), "起始能力的名称与顺序对应构筑存档");
        var terms = new CombatText(false, ui.tables, setup);
        var adept = catalog.Entries["adept"];
        var definition = DefinitionBuilder.Build(new[] { adept.Card })["adept"];
        var mark = definition.Abilities.Single(a => a.EntryId == "mark");
        int duration = mark.Effects.Single().Duration;
        string weak = terms.Description(definition, mark).text;
        var english = new CombatText(true, ui.tables, setup);
        CheckCardEffects(catalog, setup, english, TransitionManager.Instance.Combat.View.Overlay);
        Check(weak.Contains($"持续 {duration} 回合") && adept.Description.Contains(weak) &&
            english.Description(definition, mark).text.Contains($"for {duration} turn"),
            "虚弱的中英文说明及档案与状态时长一致");
        var hero = new UnitState(1, 0, setup.p1Hero.Build(), isHero: true);
        Check(choices.All(c => c.Archive.Description.StartsWith("驱动：") &&
            c.Archive.RichDescription.Contains("占卜成功：") && c.Archive.RichDescription.Contains("占卜失败：") &&
            c.Archive.KeywordIds.Contains("keyword.Cooldown") &&
            c.Archive.Derivatives.Count == 0 && c.Archive.KeywordIds.Contains("keyword.Counter") == (c.Id=="dream") &&
            c.Archive.KeywordIds.Contains("keyword.Seal") == (c.Id=="readHand")),
            "开局能力档案区分封禁和反制，不混入同序列其他能力");
        var promotion = DeckAbilityInfo.Read(setup, catalog.Terms, setup.p1Hero.sequence.NextSequence);
        Check(promotion.Select(a => a.Id).SequenceEqual(hero.Definition.Advancement.Candidates.Select(a => a.EntryId)) &&
            promotion.All(a => a.Artwork && a.Archive.TypeName.Contains("小丑") &&
                a.Description.Contains(terms.Description(hero.Card,a.Archive.Ability,hero).text)),
            "晋升档案与实际候选顺序、配图和能力说明一致");
        var blades = promotion.Single(a => a.Id=="cardThrow").Archive;
        Check(blades.Description.StartsWith("驱动：") && promotion.Where(a => a.Id!="cardThrow").All(a =>
            a.Archive.Description.StartsWith("被动：") && a.Archive.KeywordIds.Contains("cardAbility.Passive")) &&
            promotion.Single(a => a.Id=="agile").Archive.Description.Contains("晋升时生效"),
            "英雄沿用驱动与被动格式，身手敏捷注明晋升时机");
        Check(blades.Derivatives.Select(d => d.Entry.Definition.CardId).SequenceEqual(new[] { "lightKnife", "heavyKnife" }) &&
            blades.Derivatives.All(d => blades.RichDescription.Contains("<color=#FFFFFF>"+d.Name+"</color>") &&
                d.Artwork && d.Description.Length > 0) &&
            blades.Keywords.Select(k => k.Id).SequenceEqual(blades.KeywordIds.Concat(
                blades.Derivatives.SelectMany(d => d.Entry.KeywordIds)).Distinct()) &&
            blades.Description.Contains("不占普攻"), "纸牌飞刀含轻重刀档案、每回合限制及去重后的衍生关键词");
        var englishBlades = DeckAbilityInfo.Read(setup, english, setup.p1Hero.sequence.NextSequence)
            .Single(a => a.Id=="cardThrow").Archive;
        foreach (var entry in new[] { blades, englishBlades })
        {
            const string key = "keyword.Evanescent";
            string word = entry.Terms.Text(key);
            Check(!entry.Description.Contains(word) && !entry.KeywordIds.Contains(key) &&
                entry.Derivatives.All(d => d.Description.Contains(word) && d.Entry.KeywordIds.Contains(key)) &&
                entry.Keywords.Count(k => k.Id == key) == 1, entry.Name + "仅在衍生牌上显示消逝，释义去重");
        }
        var sense = promotion.Single(a => a.Id=="crisisSense").Archive;
        Check(sense.KeywordIds.Contains("keyword.Cooldown") && sense.KeywordIds.Contains("keyword.Shield") &&
            sense.Description.Contains(sense.Ability.Effects[0].Amount + "%") && sense.Derivatives.Count == 0,
            "危机感知读取配置概率，显示护罩和冷却，无其他能力的衍生牌");
        // 仅修改临时副本，在普通候选上挂载重复引用，检查非飞刀能力也能展开衍生牌和关键词。
        var next = UnityEngine.Object.Instantiate(setup.p1Hero.sequence.NextSequence);
        try
        {
            using var copy = new SerializedObject(next);
            var extras = copy.FindProperty("candidates").GetArrayElementAtIndex(0).FindPropertyRelative("derivatives");
            extras.arraySize = 2;
            for (int i = 0; i < 2; i++) extras.GetArrayElementAtIndex(i).objectReferenceValue = catalog.Entries["guard"].Card;
            copy.ApplyModifiedPropertiesWithoutUndo();
            var extra = new DeckArchiveEntry(terms,next,promotion[0].Archive.Ability,next.Candidates[0],
                promotion[0].Description,promotion[0].Artwork);
            Check(extra.Derivatives.Count==1 && extra.Keywords.Count(k=>k.Id=="keyword.Vigil")==1 &&
                !extra.KeywordIds.Contains("keyword.Vigil") && promotion[0].Archive.Derivatives.Count==0,
                "配置衍生牌可追加词条，重复引用只显示一次，不影响原候选");
        }
        finally { UnityEngine.Object.Destroy(next); }
        foreach (var ability in hero.Card.Abilities)
        {
            var choice = choices.Single(a => a.Id == ability.EntryId);
            var description = terms.Description(hero.Card, ability, hero);
            string progress = ability.IsDream
                ? string.Format(terms.Text("test.dreamProgress"), ability.Effects[0].Amount)
                : terms.Text("test.scryProgressRule");
            var expected = new[] { description.text, description.success, description.failure, terms.ScryRates(ability), progress };
            Check(choice.Artwork && choice.Cost == terms.Cost(ability.Cost, ability.ChargeCost) &&
                expected.All(s => !string.IsNullOrWhiteSpace(s) && choice.Description.Contains(s)) &&
                choice.Description.Contains("可启示") == (ability.Revelation != RevelationEffect.None),
                choice.Name + " 展示原配图、费用、启示、成败、冷却和消化");
        }
    }

    private static void CheckCardEffects(DeckCollection catalog, CombatSetup_SO setup, CombatText english, BoardOverlay overlay)
    {
        var terms = catalog.Entries["dreamInterpreter"].Terms;
        var cards = setup.cards.Where(card => card).Distinct().OrderBy(card => card.CardId).ToArray();
        var definitions = DefinitionBuilder.Build(cards);
        // 衍生牌不能加入构筑，但玩家会在手牌中查阅同一份档案。
        var entries = cards.Select(card => catalog.Entries.TryGetValue(card.CardId, out var entry)
            ? entry : new DeckArchiveEntry(card, definitions[card.CardId], terms, null)).ToArray();
        var translated = cards.Select(card => new DeckArchiveEntry(card, definitions[card.CardId], english, null)).ToArray();
        string Tooltip(DeckArchiveEntry entry) => CardInspectionChecks.PlainText(entry.KeywordSummary);
        File.WriteAllText(Path.Combine(output, "CardEffects.txt"), string.Join("\n\n",
            entries.Select(e => $"【{e.Name} · {e.Card.CardId}】\n悬停\n{Tooltip(e)}\n档案\n{e.Description}")));
        Check(entries.Concat(translated).All(e => !string.IsNullOrWhiteSpace(Tooltip(e)) &&
            !Tooltip(e).Contains("[") && !e.Description.Contains("[") &&
            !Tooltip(e).Contains("{0}") && !e.Description.Contains("{0}")),
            $"中英文 {entries.Length} 种牌的档案与悬停无缺失的文案或未替换的参数");
        Check(translated.All(e => !(e.KeywordIds.Contains("test.revelation") && e.KeywordIds.Contains("keyword.Revelation"))),
            "英文同名的启示资源与可启示能力按实际机制区分");
        string sense = english.Text("test.crisisSense");
        Check(sense == "Danger Sense" && new[] { "test.dangerRehearsal.desc", "test.thinLine.desc",
                "test.primed", "fail.CrisisUnavailable", "log.Evaded" }.All(key =>
                english.Text(key).Contains(sense) && !english.Text(key).Contains("Crisis Sense")),
            "危机感知在能力、相关卡牌、强化状态、限制和日志中使用同一个英文名");
        foreach (var entry in entries.Concat(translated).Where(e => e.Card.CardId is "stuntDouble" or "tightropeDancer"))
        {
            string passiveLine = (entry.Terms == english ? "Passive: " : "被动：") +
                entry.Terms.Description(entry.Definition, entry.Definition.Abilities.Single()).text;
            Check(entry.KeywordIds.Contains("cardAbility.Passive") && Tooltip(entry) == passiveLine &&
                entry.Description.Contains("\n" + passiveLine) &&
                !entry.KeywordIds.Any(id => id is "cardAbility.HeroProtected" or "cardAbility.ActiveMove"),
                entry.Name + "的触发条件保留在被动正文中");
        }
        var battle = new BattleRules(definitions.Values, gold: definitions["knifeAssistant"].BaseCost.Gold);
        var play = BattleAction.Play(0, "knifeAssistant", BoardState.Index(BoardState.BackRow(0), 0));
        Check(battle.BeginTurn(0, 1), "飞刀助手的档案与日志检查开始");
        var result = battle.Execute(play);
        var journal = new BattleJournal.Entry(battle, play, result, result.Events.Single(e => e.Kind == BattleEventType.Played));
        foreach (var entry in entries.Concat(translated).Where(e => e.Card.CardId == "knifeAssistant"))
        {
            var rules = ((UnitDefinition)entry.Definition).ChargeRules;
            string Gain(string key, ChargeTrigger trigger) =>
                string.Format(entry.Terms.Text(key), rules.Single(rule => rule.Trigger == trigger).Amount);
            bool en = entry.Terms == english;
            var drive = entry.Definition.Abilities.Single(a => a.ChargeCost > 0);
            string Header(int points) => en ? $"Activate ({points} Resonance): " : $"驱动（共鸣{points}）：";
            var lines = new[] { (en ? "Unseal: " : "启封：") + Gain("archive.deployResonance", ChargeTrigger.Deployed),
                (en ? "Passive: " : "被动：") + Gain("archive.preciseResonance", ChargeTrigger.PreciseKill),
                Header(drive.ChargeCost) + entry.Terms.Text("test.knifeAssistant.desc") };
            var logTip = new UnitTooltip(journal, entry.Terms, overlay);
            var unit = battle.Board.At(play.Cell);
            var live = new UnitTooltip(unit, entry.Terms, overlay, "", battle);
            var current = new DeckArchiveEntry(entry.Definition, entry.Terms, live, entry.Artwork);
            var balance = entry.Terms.ChargeBalance(unit);
            Check(new[] { "cardAbility.Unseal", "cardAbility.Activate", "keyword.Charge", "keyword.Precision" }
                    .All(id => entry.KeywordIds.Contains(id)) &&
                Tooltip(entry).Split('\n').SequenceEqual(lines) &&
                logTip.SkillLines.Select(line => CardInspectionChecks.PlainText(line.text)).SequenceEqual(lines) &&
                new[] { entry.Description, current.Description }.All(text => text.Contains(string.Join("\n", lines))) &&
                Tooltip(current).Split('\n').SequenceEqual(lines.Append(balance)) && current.Description.Contains(balance),
                entry.Name + "在悬停、档案和日志中显示单次共鸣消耗，省略重复目标，战场保留实时共鸣");
            var mixed = new AbilityDefinition(drive.EntryId, drive.AbilityId, drive.Trigger, drive.Targets,
                drive.Effects, new ResourceCost(0, 1), chargeCost: 2);
            var mixedLine = new CardEffectText.Skill(entry.Terms, mixed, "…").Line;
            Check(mixedLine == Header(mixed.ChargeCost) + entry.Terms.Cost(mixed.Cost) + "  ·  …",
                entry.Name + "的驱动按配置显示多点共鸣，额外灵性费用单列");
        }
        Check(entries.Where(e => e.KeywordIds.Contains("keyword.Precision"))
                .All(e => e.Description.Contains("若精准击杀") && !e.Description.Contains("精准击杀时")),
            "精准击杀保留原关键词，效果条件统一为若精准击杀");
        foreach (var entry in entries.Concat(translated))
        {
            if (entry.Definition.Abilities.Count == 0)
            {
                Check(entry.Keywords.All(k => Tooltip(entry).Contains(k.Name) && Tooltip(entry).Contains(k.Description)),
                    entry.Name + "独立特性直接说明生效条件");
                continue;
            }
            Check(CardInspectionChecks.ShowsEffects(Tooltip(entry), entry.Definition, entry.Terms) &&
                CardInspectionChecks.ShowsEffects(entry.Description, entry.Definition, entry.Terms),
                entry.Name + "的构筑悬停和档案都展示卡牌自身效果");
        }
        var dream = catalog.Entries["dreamInterpreter"];
        var skill = dream.Definition.Abilities.Single();
        string title = terms.Text("cardAbility.Passive"), body = dream.Description;
        int actions = body.IndexOf(terms.Text("test.attacks"), StringComparison.Ordinal);
        int passive = body.IndexOf(title, StringComparison.Ordinal);
        int effect = body.IndexOf(terms.Description(dream.Definition, skill).text, StringComparison.Ordinal);
        Check(actions >= 0 && passive > actions && effect > passive &&
            passive == body.LastIndexOf(title, StringComparison.Ordinal) &&
            !body.Contains("解梦") && !Tooltip(dream).Contains("解梦") && Tooltip(dream).Contains(title),
            "解梦人只在行动次数之后、效果之前列出被动，隐藏内部能力名");
    }

    private static void CheckKeywordIndex(DeckCollection catalog)
    {
        var entries = catalog.Entries;
        var terms = entries["guard"].Terms;
        foreach (var id in new[] { "goldDivination", "dangerOmen" })
        {
            var divination = entries[id];
            Check(divination.RichDescription.Contains("占卜成功：") && divination.RichDescription.Contains("占卜失败：") &&
                !divination.Keywords.Any(k => k.Name is "占卜" or "占卜成功" or "占卜失败"),
                divination.Name + "的占卜结果使用普通文字");
        }
        string sample = terms.ArchiveKeywords.FormatArchive("守卫施放火弹术。占卜家占卜失败。", entries["guard"].Keywords, "守卫");
        Check(sample.StartsWith("守卫施放") && sample.Contains("<b><color=#FFFFFF>火弹术</color></b>") &&
            sample.EndsWith("。占卜家占卜失败。"), "只突出其他牌名，不误标同名词、自身和占卜家");
        Check(entries.Values.All(e => !e.SearchText.Contains("<b>") && !e.SearchText.Contains("<color=") &&
            e.Keywords.Select(k => k.Id).Distinct().Count() == e.Keywords.Count),
            "档案关键词去重，搜索不混入富文本");
        Check(entries["guard"].RichDescription.Contains("守望</color></b>") &&
            entries["mistwalker"].RichDescription.Contains("渗透</color></b>") &&
            entries["mistwalker"].RichDescription.Contains("隐匿</color></b>"),
            "配置赋予的固有关键词与效果正文均加粗");
        Check(entries["dowsing"].RichDescription.Contains("可启示</color></b>") &&
            !entries["dowsing"].KeywordIds.Contains("test.revelation") &&
            catalog.Cards["citrinePendant"].KeywordIds.Contains("test.revelation") &&
            !catalog.Cards["citrinePendant"].KeywordIds.Contains("keyword.Revelation"),
            "整词匹配区分可启示与启示");
        Check(entries["fireball"].Derivatives.Any(d => d.RichDescription.Contains("燃烧</color></b>")) &&
            !entries["fireball"].KeywordIds.Contains("cardAbility.Unseal"), "地形衍生说明加粗，法术不计为单位启封");
        var filter = new DeckDraftFilter { Search = "精准击杀" };
        Check(catalog.Draft.Pool(8, filter).Select(c => c.Id).OrderBy(id => id)
                .SequenceEqual(new[] { "endlessEncore", "finale", "knifeAssistant", "sharpenCard" }) &&
            catalog.Draft.Pool(9, filter).Count == 0, "小丑四张精准击杀牌，按序列分开检索");
        filter.Search = "共鸣";
        Check(entries["scout"].Keywords.Single(k => k.Id == "keyword.Charge").Description == "每次驱动需要消耗的点数，可累积。",
            "共鸣词条说明点数可以累积，具体消耗由驱动标注");
        Check(catalog.Draft.Pool(9, filter).Single().Id == "scout" &&
            catalog.Draft.Pool(8, filter).Single().Id == "knifeAssistant" &&
            catalog.Draft.Pool(7, filter).Count == 0, "共鸣搜索受序列限制，空卡池仍为空");
    }

    // 用正式卡表和输入处理器检查从能力生成到拖放的完整链路，结束后还原大厅对局。
    private static void CheckBladeHand(CombatManager manager, CombatScene scene)
    {
        var setup = scene.setup;
        var game = new BattleRules(DefinitionBuilder.Build(setup.cards).Values);
        var hero = game.SpawnHero(0, setup.p1Hero.Build(), 0);
        var target = game.SpawnHero(1, setup.p2Hero.Build(), 3);
        hero.ChooseStartingAbility(hero.Definition.Abilities.First());
        var skill = hero.Definition.Advancement.Candidates.Single(a => a.ConjuresKnives);
        hero.Advance(skill);
        string[] deck = { "guard" };
        game.PrepareDecks(deck, deck, new DeckRules(1, 0, 10, false, 0, 10, 10), 1);
        Check(game.BeginTurn(0, 1), "小丑测试回合开始");
        var model = typeof(CombatManager).GetField("battle", Instance);
        var original = manager.Battle;
        try
        {
            model.SetValue(manager, game);
            scene.Bind(game);
            manager.SelectCell(0, false);
            int attacks = hero.AttacksLeft;
            manager.StartAction(ActionKind.Activate, skill);
            Check(manager.Hand.Select(copy => copy.Card.CardId).SequenceEqual(new[] { "guard", "lightKnife", "heavyKnife" }) &&
                hero.AttacksLeft == attacks && !hero.CanConjure, "发动一次生成轻重飞刀，保留普攻");
            var heavy = manager.Hand.Last();
            manager.StartAction(ActionKind.Play, card: heavy);
            Check(manager.SpellCaster == hero && !manager.SelectingCaster && !manager.PickingSpellTarget &&
                manager.Legal.Contains(3) && !manager.Legal.Contains(0), "重刀直接瞄准敌人，自动选用场内英雄");
            int health = target.CurrentHealth;
            manager.DropHand(heavy, 3);
            Check(target.CurrentHealth == health - 2 && manager.Hand.Count == 2, "拖放重刀造成两点伤害");
            manager.NextTurn();
            Check(game.Player(0).Removed.Single().Card.CardId == "lightKnife" &&
                game.LastResult.Events.Any(f => f.Kind == BattleEventType.Vanished && f.Amount == 1),
                "换手只消逝未使用的轻刀");
        }
        finally
        {
            manager.CancelSelection();
            manager.View.Overlay.FinishDraw();
            manager.Journal.Clear();
            model.SetValue(manager, original);
            scene.Bind(original);
        }
    }

    private static void CheckLegacyDraft(CombatSetup_SO setup, CombatUI ui)
    {
        // 旧版只有一份草稿。查看、编辑均不应改写原始存档，保存第二套时才迁移。
        string key = TestKey + ".Legacy";
        const string legacy = "{\"version\":1,\"ability\":\"pendulum\",\"sequence9\":[\"dowsing\",\"dowsing\"],\"sequence8\":[],\"sequence7\":[]}";
        try
        {
            PlayerPrefs.SetString(key, legacy);
            var catalog = new DeckCollection(setup, ui, key, flow.Wallet);
            Check(catalog.Records.Count == 1 && catalog.Edit(catalog.Records[0].id) &&
                catalog.AbilityId == "pendulum" && catalog.Draft.Count("dowsing") == 2 &&
                PlayerPrefs.GetString(key) == legacy, "旧版草稿可读且打开时保留原存档");
            var old = catalog.Records[0];
            catalog.New(catalog.AbilityIndex);
            Check(catalog.Name != old.name && catalog.Draft.Total(9) == 0, "同一能力的新套牌名称自动区分");
            foreach (var card in catalog.Draft.Pool(9, new DeckDraftFilter()))
                for (int i = 0; i < card.Limit; i++)
                    if (!catalog.Draft.Add(9, card.Id)) break;
            Check(catalog.Draft.Total(9) == DeckDraft.Capacity(9) && catalog.Save(), "新建并保存完整初始牌组");
            var migrated = new DeckCollection(setup, ui, key, flow.Wallet);
            Check(migrated.Records.Count == 2 && !migrated.Records[0].Playable && migrated.Records[1].Playable &&
                migrated.Records[0].id == old.id && migrated.Records[0].sequence9.SequenceEqual(old.sequence9) &&
                migrated.Records[1].sequence9.SequenceEqual(catalog.Draft.Export(9)), "迁移保留旧草稿，只有配满初始牌的套牌可对战");
            var required = migrated.Cards[migrated.Records[1].sequence9[0]];
            string saved = PlayerPrefs.GetString(key);
            Check(migrated.Edit(migrated.Records[1].id) && migrated.AffectedDecks(required) >= 1,
                "拆解前能找到受影响的已保存套牌");
            Check(flow.Wallet.Dismantle(required) && migrated.RefreshOwnership() == 1 &&
                migrated.Draft.Total(9) == DeckDraft.Capacity(9)-1 && !migrated.Draft.CanUndo &&
                migrated.Records[1].Missing && !migrated.Records[1].Playable &&
                !new DeckCollection(setup, ui, key, flow.Wallet).Records[1].Playable &&
                PlayerPrefs.GetString(key) == saved, "收藏缺少一张时旧套牌失去对战资格，保留原记录");
            Check(flow.Wallet.Craft(required) && migrated.RefreshOwnership() == 0 && migrated.Records[1].Playable &&
                new DeckCollection(setup, ui, key, flow.Wallet).Records[1].Playable &&
                PlayerPrefs.GetString(key) == saved, "补齐后重新获得对战资格，无需重写旧套牌");
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    private static DeckCollection PrepareCollection(TransitionManager t)
    {
        var wallet = flow.Wallet;
        var catalog = new DeckCollection(t.Current.setup, t.UI, TestKey, wallet);
        Check(wallet.Manuscripts == 10000 && catalog.Cards.Values.All(c => c.Owned == 0),
            "新收藏拥有一万文稿，套牌未获赠试玩副本");
        // 在本次回归的独立账本里实际编纂测试所需副本。庇护留到编辑器中编纂。
        foreach (var card in catalog.Cards.Values.Where(c => c.Id != "ward"))
            for (int i = 0; i < card.Limit; i++)
                if (!wallet.Craft(card)) throw new InvalidOperationException("编纂测试副本失败 " + card.Id);
        foreach (int sequence in new[] { 9, 8 })
        {
            var duplicate = catalog.Draft.Pool(sequence,new DeckDraftFilter())
                .First(c => c.Id != "ward" && c.Rarity != CardRarity.Standard);
            Check(wallet.Buy(1) && wallet.Pray(new[] { duplicate }) && wallet.CloseResults() &&
                wallet.Count(duplicate.Id) == duplicate.Limit + 5, $"准备序列 {sequence} 的五张祈祷所得的多余档案");
        }
        return new DeckCollection(t.Current.setup, t.UI, TestKey, wallet);
    }

    private static IEnumerator CheckTradingUI(DeckCollection catalog)
    {
        var wallet = flow.Wallet;
        var ward = catalog.Cards["ward"];
        int initial = wallet.Manuscripts;
        int cost = RitualInventory.CraftCost(ward.Rarity);
        int refund = RitualInventory.DismantleValue(ward.Rarity);
        yield return ClickFilter();
        yield return ClickOption(155, 156);
        yield return ClickOption(155, 206);
        yield return Escape();
        Check(flow.PoolCount == 1 && flow.Draft.BlockReason(9, ward.Id) == "未拥有" &&
            !flow.Draft.Add(9, ward.Id), "未拥有筛选只剩庇护，零副本不能加入套牌");
        yield return Capture("CraftHint");
        var icon = GameFlow.DeckLayout.CraftHint(Layout.CardFrame(0,0,false)).center;
        yield return Click(icon.x,icon.y);
        Check(flow.DetailId == ward.Id && wallet.Manuscripts == initial, "快捷图标仅打开详情，不直接扣款");
        yield return Capture("Craft");
        yield return Click(1085,849);
        yield return CaptureTrade("Crafting");
        yield return Capture("Crafted");
        Check(wallet.Manuscripts == initial-cost && wallet.Count(ward.Id) == 1 &&
            flow.Draft.BlockReason(9,ward.Id) == null && flow.PoolCount == 0, "编纂刷新余额、加入资格及未拥有筛选");
        yield return Click(1296,849);
        yield return Capture("Dismantle");
        yield return Click(615,565);
        Check(wallet.Count(ward.Id) == 1 && wallet.Manuscripts == initial-cost && flow.DetailId == ward.Id,
            "取消拆解后仍在档案页，收藏不变");
        yield return Click(1296,849);
        yield return Click(825,565);
        yield return CaptureTrade("Dismantling");
        yield return Capture("Unowned");
        Check(wallet.Count(ward.Id) == 0 && wallet.Manuscripts == initial-cost+refund &&
            flow.PoolCount == 1 && flow.Draft.BlockReason(9,ward.Id) == "未拥有", "拆解最后一张后回到未拥有筛选");
        for (int i = 0; i <= ward.Limit; i++)
        {
            yield return Click(1085,849);
            yield return new WaitUntil(() => !flow.Trading);
        }
        int balance = initial - cost * (ward.Limit + 1) + refund;
        Check(wallet.Count(ward.Id) == ward.Limit && wallet.Manuscripts == balance,
            "达到同名上限后继续点击编纂不扣文稿");
        yield return Escape();
        Check(flow.DetailId == null && flow.PoolCount == 0, "从详情返回保留实时筛选");
        yield return ClickReset();
        yield return ChooseSequence(9);
        int expected = catalog.Cards.Values.Where(c => c.Owned > c.Limit)
            .Sum(c => (c.Owned-c.Limit) * RitualInventory.DismantleValue(c.Rarity));
        var button = Layout.SurplusButton.center;
        yield return Click(button.x,button.y);
        yield return Capture("Surplus");
        yield return Click(615,565);
        Check(wallet.Manuscripts == balance && wallet.Surplus(catalog.Cards.Values).Sum() == 10, "取消批量拆解不入账");
        yield return Click(button.x,button.y);
        yield return Click(825,565);
        yield return CaptureTrade("DismantlingSurplus");
        var reloaded = new RitualInventory(flow.RitualKey,0);
        Check(reloaded.Manuscripts == balance + expected &&
            catalog.Cards.Values.All(c => reloaded.Count(c.Id) == c.Limit), "批量拆解覆盖未显示的档案，保留各自上限并持久化");
        var other = catalog.Cards["endlessEncore"];
        yield return Search(other.Name);
        yield return ClickCard(button:MouseButton.Right);
        Check(flow.DetailId == other.Id && flow.DraftSequence != other.Sequence, "在初始牌组中查阅小丑档案");
        yield return Click(1296,849);
        yield return Click(825,565);
        yield return CaptureTrade("PathwayBrush");
        yield return Click(1085,849);
        yield return CaptureTrade("PathwayPaper");
        yield return Click(852,849);
        Check(wallet.Count(other.Id) == other.Limit && flow.Draft.Count(other.Id) == 0 &&
            wallet.Manuscripts == balance + expected + RitualInventory.DismantleValue(other.Rarity)
                - RitualInventory.CraftCost(other.Rarity), "异序列档案允许拆解和编纂，详情页仍不可加入");
        yield return Escape();
        yield return ClickReset();
    }

    private static IEnumerator CaptureTrade(string name)
    {
        Check(flow.Trading, name + " 动画已开始");
        Point(709,17);
        if (name != "DismantlingSurplus" && Environment.GetCommandLineArgs().Contains("-deckAnimationFrames"))
            yield return CapturePortraitFrames(name);
        else yield return new WaitForSecondsRealtime(.64f);
        yield return new WaitForEndOfFrame();
        if (flow.Trading) CaptureFrame(name);
        yield return new WaitUntil(() => !flow.Trading);
    }

    // 可选的动画回看。只读取 Play 画面，不修改游戏时钟或交易状态。
    private static IEnumerator CapturePortraitFrames(string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(output,name)).FullName;
        float scale = Mathf.Min(Screen.width/1440f, Screen.height/900f);
        var rect = new Rect(Screen.width/2 - Mathf.RoundToInt(712*scale),Screen.height/2 - Mathf.RoundToInt(366*scale),
            2*Mathf.RoundToInt(232*scale),2*Mathf.RoundToInt(357*scale));
        var image = new Texture2D((int)rect.width,(int)rect.height,TextureFormat.RGB24,false);
        double start = Time.realtimeSinceStartupAsDouble;
        int last = -40;
        bool captured = false;
        try
        {
            do
            {
                yield return new WaitForEndOfFrame();
                int ms = (int)((Time.realtimeSinceStartupAsDouble - start)*1000);
                if (ms-last < 40 && flow.Trading) continue;
                last = ms;
                image.ReadPixels(rect,0,0,false);
                image.Apply(false);
                File.WriteAllBytes(Path.Combine(folder,$"{ms:D5}.jpg"),image.EncodeToJPG(94));
                if (!captured && ms >= 620) { CaptureFrame(name); captured = true; }
            } while (flow.Trading);
        }
        finally { UnityEngine.Object.Destroy(image); }
    }

    private static IEnumerator Exercise(CombatManager manager)
    {
        yield return new WaitForSecondsRealtime(.5f);
        Check(flow.ScreenPage == GameFlow.Page.Home && !PlayerPrefs.HasKey(TestKey), "进入大厅");
        var t = TransitionManager.Instance;
        yield return CheckPathwayScrolling(t);
        yield return Click(653,777);
        Check(flow.ScreenPage == GameFlow.Page.DeckLibrary && flow.PoolCount > 0 && flow.SavedCount == 0,
            "没有套牌时仍显示档案收藏");
        yield return Search("秘术师");
        yield return ClickCard();
        Check(flow.DetailId == "adept", "列表页查阅未拥有档案");
        yield return Escape();
        yield return ClickReset();
        yield return Capture("EmptyLibrary");
        yield return CreateDraft(0);
        yield return Capture("FreshCollection");
        yield return ClickCard();
        Check(flow.DetailId != null && flow.Draft.Total(9) == 0 && flow.Wallet.Manuscripts == 10000,
            "空收藏从卡面进入编纂，不加牌也不扣文稿");
        yield return Escape();
        yield return ClickBackFromEditor();
        yield return Click(Layout.Mid,849);
        var filterCatalog = PrepareCollection(t);
        CheckAbilities(t.Current.setup, t.UI, filterCatalog);
        yield return Click(653, 777);
        Check(flow.ScreenPage == GameFlow.Page.DeckLibrary && flow.SavedCount == 0, "首次进入套牌管理，列表为空");
        CheckBladeHand(manager, t.Current);
        yield return CreateDraft(0, true);
        Check(flow.DraftAbility == "readHand" && flow.DraftName == "占卜家·卡牌占卜" &&
            !PlayerPrefs.HasKey(TestKey), "首个能力决定默认名称，新建不自动落盘");
        var allCards = manager.Cards.Where(c => !c.IsToken).ToList();
        var cards = allCards.Where(c => c.Sequence == 9).ToList();
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.DraftSequence == 9 &&
            flow.Draft.Total(9) == 0 && flow.PoolCount == allCards.Count, "初始显示所有序列且排除衍生牌");
        yield return Capture("Editor");
        yield return CheckTradingUI(filterCatalog);
        yield return ChooseSequence(9, true);
        Check(flow.PoolCount == cards.Count, "序列筛选只显示占卜家档案");

        yield return Click(Layout.FeeX(1), 131);
        Check(flow.PoolCount == cards.Count(c => c.BaseCost.Gold == 1), "金镑筛选");
        yield return Click(Layout.FeeX(1), 169);
        var match = cards.Single(c => c.BaseCost.Gold == 1 && c.BaseCost.Spirituality == 1);
        Check(flow.PoolCount == 1, "金镑与灵性取交集");
        yield return ClickCard();
        Check(flow.Draft.Count(match.CardId) == 1, "加入一张");
        yield return Click(Layout.List.center.x, 351);
        Check(flow.Draft.Total(9) == 0, "左侧移除");
        yield return Click(Layout.Mid-20, 849);
        Check(flow.Draft.Count(match.CardId) == 1, "撤销移除");
        yield return ClickCard();
        yield return ClickCard();
        Check(flow.Draft.Count(match.CardId) == 2 && flow.Draft.BlockReason(9, match.CardId) == "已到达同名牌上限",
            "达到上限后拒绝第三张");
        yield return Capture("Limit");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.DetailId == match.CardId, "已锁卡牌右键仍可查阅");
        yield return Capture("Detail");
        yield return Click(96, 849);
        Check(flow.DetailId == null && flow.PoolCount == 1, "从详情返回保留筛选");
        yield return ClickReset();
        Check(flow.PoolCount == allCards.Count, "重置费用与序列");

        yield return ClickFilter();
        yield return ClickOption(155, 50);
        yield return Capture("Filters");
        yield return ClickOption(155, 146);
        yield return Escape();
        Check(flow.ScreenPage == GameFlow.Page.Decks &&
            flow.PoolCount == allCards.Count(c => c.CardRarity == CardRarity.Grade1), "1 级档案按当前配置筛选");
        yield return ClickReset();
        yield return ClickFilter();
        yield return ClickOption(155, 103);
        yield return ClickOption(155, 153);
        yield return ClickOption(155, 328);
        Check(flow.PoolCount == allCards.Count(c => c is UnitCardData_SO), "在筛选按钮下方展开卡牌类型，选单位并收起");
        yield return ClickReset();
        yield return ClickFilter();
        yield return ClickOption(155, 156);
        yield return ClickOption(155, 206);
        Check(flow.PoolCount == 0, "已补齐收藏，未拥有筛选为空");
        yield return ClickOption(155, 156);
        yield return ClickOption(71, 206);
        yield return ClickOption(155, 209);
        yield return ClickOption(219, 259);
        Check(flow.PoolCount == allCards.Count, "切换至仅当前模式后仍显示全部可用牌");
        yield return ClickFilter();
        yield return ClickReset();
        yield return ClickFilter();
        yield return ClickOption(155, 262);
        yield return Capture("FilterPaths");
        yield return ClickCard(4);
        Check(flow.Draft.Total(9) == 2 && flow.PoolCount == allCards.Count, "点击菜单外的卡面只关闭筛选，不误加牌");
        yield return Search("雾行者");
        yield return Click(Layout.CardX(0), Layout.CardTitleY(0));
        Check(flow.DetailId == "mistwalker", "查阅单位基础属性与多个关键词");
        yield return Capture("Unit");
        yield return Escape();
        yield return Search("火弹术");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.DetailId == "fireball", "查阅带地形衍生物的法术");
        yield return Capture("Terrain");
        yield return Escape();
        yield return Search("秘术师");
        Point(Layout.CardX(0), Layout.CardY(0));
        yield return new WaitForSecondsRealtime(CombatUI.TooltipDelay + .2f);
        yield return new WaitForEndOfFrame();
        CaptureFrame("AdeptHover");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.DetailId == "adept", "查看秘术师的驱动与虚弱说明");
        yield return Capture("Weakness");
        yield return Escape();
        yield return Search("解梦人");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.DetailId == "dreamInterpreter", "查看解梦人的被动效果与说明");
        yield return Capture("DreamInterpreter");
        yield return Escape();
        yield return Search("可启示", 3);
        yield return Search("共鸣", 2);
        yield return ChooseSequence(9);
        Point(Layout.CardX(0), Layout.CardY(0));
        yield return new WaitForSecondsRealtime(CombatUI.TooltipDelay + .2f);
        yield return new WaitForEndOfFrame();
        CaptureFrame("ResonanceFilter");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.PoolCount == 1 && flow.DetailId == "scout", "序列 9 搜索共鸣，只显示斥候");
        yield return Escape();
        yield return Click(Layout.Mid, 236);
        Check(flow.PoolCount == 1 && flow.DraftSequence == 8 && flow.Draft.BlockReason(8,"scout") == "非本序列档案",
            "切换小丑备牌后保留序列 9 的共鸣搜索，斥候不可加入");
        yield return ClickCard();
        yield return ClickCard();
        Check(flow.Draft.Count("scout") == 0 && flow.DetailId == null, "双击异序列卡面不更改套牌");
        yield return ClickCard(button: MouseButton.Right);
        Check(flow.DetailId == "scout", "异序列档案仍能查阅");
        yield return Escape();
        yield return Click(Layout.Mid-Layout.TabStep, 236);
        Check(flow.PoolCount == 1 && flow.Draft.BlockReason(9,"scout") == null, "返回原序列保留关键词并恢复加入资格");
        int gold = cards.First(c => c.BaseCost.Gold != filterCatalog.Cards["scout"].Cost.Gold).BaseCost.Gold;
        yield return Click(Layout.FeeX(gold), 131);
        Check(flow.PoolCount == 0, "共鸣与其他费用取交集");
        yield return Click(Layout.SearchBox.center.x,GameFlow.DeckLayout.ToolbarY);
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl, Key.A));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Backspace));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
        Check(flow.PoolCount == cards.Count(c => c.BaseCost.Gold == gold), "清空搜索词，保留费用");
        yield return ClickReset();
        Check(flow.PoolCount == allCards.Count, "重置高级筛选和搜索");
        yield return ChooseSequence(9);
        yield return Click(Layout.Grid.x+137,GameFlow.DeckLayout.ToolbarY);
        yield return Click(Layout.CardX(0), Layout.CardTitleY(0));
        var first = flow.Draft.Pool(9, new DeckDraftFilter(), true).First();
        Check(flow.DetailId == first.Id, "倒序后点卡名查阅");
        yield return Escape();
        Check(flow.DetailId == null && flow.ScreenPage == GameFlow.Page.Decks, "退出详情");
        yield return Click(Layout.Grid.x+137,GameFlow.DeckLayout.ToolbarY);

        foreach (int sequence in new[] { 8, 7 })
        {
            yield return ChooseSequence(sequence);
            yield return Click(Layout.Mid + (8-sequence)*Layout.TabStep, 236);
            Check(flow.DraftSequence == sequence && flow.PoolCount == manager.Cards.Count(c => c.Sequence == sequence && !c.IsToken) &&
                flow.Draft.Total(sequence) == 0 && flow.Draft.Total(9) == 2, $"序列 {sequence} 独立筛选，排除衍生牌");
            if (sequence == 8)
            {
                Check(flow.PoolCount == 10 && flow.Draft.BlockReason(8, "lightKnife") != null &&
                    flow.Draft.BlockReason(8, "heavyKnife") != null, "小丑开放 10 种卡牌，轻重飞刀不能构筑");
                yield return ClickCard();
                Check(flow.Draft.Total(8) == 1 && flow.Draft.Total(9) == 2, "小丑备牌独立计数");
                yield return Capture("Promotion");
                string initial = flow.DraftAbility, title = flow.DraftName;
                var reserve = flow.Draft.Export(8);
                yield return Click(Layout.Mid,173);
                Check(flow.ScreenPage==GameFlow.Page.DeckPromotion && AbilityDetail==null && RelatedCollapsed,
                    "晋升能力一览默认收起相关档案");
                yield return Capture("PromotionGallery");
                yield return Click(420,600);
                Check(Preview.Id=="cardThrow" && flow.ScreenPage==GameFlow.Page.DeckPromotion && AbilityDetail==null,
                    "晋升候选直接在右栏显示纸牌飞刀详情");
                var links = Preview.RelatedIds;
                Check(links.Distinct().Count()==links.Length && links.All(filterCatalog.Cards.ContainsKey),
                    "相关档案均来自可构筑卡池且已去重");
                if (links.Length > 0)
                {
                    int balance = flow.Wallet.Manuscripts;
                    yield return Click(1287,232);
                    yield return Click(1287,232);
                    Check(RelatedCollapsed, "从衍生物返回不会自动打开相关档案");
                    yield return Click(1008,745);
                    yield return Click(1008-(Math.Min(4,links.Length)-1)*74,650);
                    Check(flow.DetailId==links[0],"从右栏打开第一张相关档案");
                    yield return Click(1085,849);
                    yield return Click(852,849);
                    Check(flow.Wallet.Manuscripts==balance && !flow.Trading && flow.Draft.Export(8).SequenceEqual(reserve),
                        "相关档案只读，不扣文稿或向套牌加牌");
                    yield return Escape();
                    Check(Preview.Id=="cardThrow" && flow.DetailId==null,"关闭相关档案回到原能力");
                    yield return Click(1008,530);
                    yield return Capture("InlineAbility");
                }
                yield return Click(1287,201);
                Check(AbilityDetail?.Id=="cardThrow","从预览打开完整档案");
                yield return Capture("ClownAbility");
                yield return DragThumb(990,210,650);
                yield return Capture("ClownAbilityCards");
                yield return Click(858,849);
                Check(AbilityDetail?.Id=="crisisSense","能力翻页只切换档案");
                yield return Capture("ClownSense");
                yield return Click(99,849);
                Check(flow.ScreenPage==GameFlow.Page.DeckPromotion && AbilityDetail==null,"档案返回晋升能力一览");
                yield return Click(420,519,MouseButton.Right);
                Check(Preview.Id=="agile","右键可查阅身手敏捷");
                yield return Click(420,305);
                yield return Click(1288,849);
                Check(flow.ScreenPage==GameFlow.Page.DeckPromotion && flow.DraftAbility==initial,"晋升页查阅初始能力不能更换套牌能力");
                yield return Click(109,849);
                Check(flow.ScreenPage==GameFlow.Page.Decks && AbilityDetail==null && flow.DraftSequence==8 && flow.PoolCount==10 &&
                    flow.DraftAbility==initial && flow.DraftName==title && flow.Draft.Export(8).SequenceEqual(reserve),
                    "查阅晋升能力不改变初始能力、名称、备牌和筛选");
                yield return Search("共鸣", 2);
                yield return ChooseSequence(8);
                yield return ClickCard(button: MouseButton.Right);
                Check(flow.DetailId == "knifeAssistant", "打开飞刀助手查看启封、被动和驱动");
                yield return Capture("KnifeAssistant");
                yield return Escape();
                yield return ClickReset();
            }
            else
            {
                yield return Click(Layout.Mid,173);
                Check(AbilityDetail==null && flow.ScreenPage==GameFlow.Page.Decks,
                    "魔术师尚无能力，不误入占卜家选择页");
            }
        }
        yield return Click(Layout.Mid-Layout.TabStep, 236);
        Check(flow.PoolCount == 0, "切换到占卜家后仍保留序列 7 空结果");
        yield return ChooseSequence(null);
        Check(flow.PoolCount == allCards.Count, "从空结果切回全部序列");
        yield return ChooseSequence(9);
        Check(flow.DraftSequence == 9 && flow.PoolCount == cards.Count, "返回占卜家");
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 5; col++)
                yield return ClickCard(col,row);
        var saved = flow.Draft.Export(9);
        Check(saved.Distinct().Count() >= 10, "两行卡牌均可加入");
        yield return Capture("Draft");
        yield return Click(Layout.Mid+100,173);
        Check(AbilityDetail?.Id=="readHand","切回初始阶段后可以查看当前能力");
        yield return Click(858,849);
        yield return Escape();
        Check(flow.DraftAbility=="readHand" && flow.Draft.Export(9).SequenceEqual(saved),"翻阅档案不会更换初始能力");
        yield return Click(Layout.Mid, 171);
        Check(flow.ScreenPage == GameFlow.Page.DeckAbility, "标题打开完整能力选择页");
        yield return Click(420,305);
        Check(flow.DraftAbility == "readHand" && Preview.Id == "pendulum","更换前只预览，不写入当前套牌");
        yield return Click(1288,849);
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.DraftAbility == "pendulum" &&
            flow.Draft.Export(9).SequenceEqual(saved), "切换灵摆占卜保留当前草稿");
        yield return Click(Layout.Mid, 142);
        const string firstName = "暮色灵摆";
        foreach (char ch in firstName) InputSystem.QueueTextEvent(keyboard, ch);
        yield return null;
        yield return null;
        yield return Click(824, 545);
        Check(flow.DraftName == firstName && flow.DraftAbility == "pendulum", "改名替换已选中的默认名称，保留占卜能力");
        yield return Click(Layout.Mid+84, 849);
        Check(!string.IsNullOrEmpty(PlayerPrefs.GetString(TestKey)), "独立键保存草稿");
        var firstSave = new DeckCollection(t.Current.setup, t.UI, TestKey, flow.Wallet);
        Check(firstSave.Records.Count == 1 && firstSave.Records[0].ability == "pendulum" &&
            firstSave.Records[0].name == firstName && firstSave.Records[0].sequence8.Length == 1,
            "切换并保存起始能力和未配满的小丑备牌");
        string firstId = firstSave.Records[0].id;
        yield return ClickBackFromEditor();
        Check(flow.ScreenPage == GameFlow.Page.DeckLibrary && flow.SavedCount == 1, "保存后退回管理列表");
        yield return Click(Layout.Mid, 849);
        Check(flow.ScreenPage == GameFlow.Page.Home, "管理列表退回大厅");
        yield return Click(653, 777);
        yield return OpenSavedDeck();
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.DraftAbility == "pendulum" &&
            flow.DraftName == firstName && flow.Draft.Export(9).SequenceEqual(saved) &&
            flow.Draft.Export(8).SequenceEqual(firstSave.Records[0].sequence8),
            "重开构筑保留已添加的卡牌与副本");
        yield return ChooseSequence(9);
        yield return DragThumb(Layout.GridRail,Layout.Grid.y+15,Layout.Grid.yMax-12);
        var last = flow.Draft.Pool(9,new DeckDraftFilter()).Last();
        yield return ClickCard((cards.Count-1)%5,1, MouseButton.Right);
        Check(flow.DetailId == last.Id, "滚动到最后一张并按正确位置查阅");
        yield return Escape();
        for (int i=0; i<cards.Count-10; i++)
            yield return ClickCard(i%5,i/5);
        Check(flow.Draft.Total(9) == saved.Length + cards.Count - 10, "滚动后加入剩余卡牌");
        yield return DragThumb(Layout.ListRail,344,792);
        yield return Capture("ListBottom");
        yield return Click(Layout.List.xMax-65,783,MouseButton.Right);
        Check(flow.DetailId == flow.Draft.Selected(9).Last().Id, "滚到底部后右键立绘切片查阅末张牌");
        yield return Escape();
        yield return DragThumb(Layout.ListRail,786,335);
        yield return Capture("ListTop");
        var firstAdded = flow.Draft.Selected(9).First();
        yield return Click(Layout.List.center.x,351,MouseButton.Right);
        Check(flow.DetailId == firstAdded.Id, "左侧清单滚动和右键查阅");
        yield return Escape();
        yield return ClickBackFromEditor();
        yield return Click(720,565);
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.Draft.Total(9)>saved.Length, "取消离开保留未保存的改动");
        yield return ClickBackFromEditor();
        yield return Click(563,565);
        Check(flow.ScreenPage == GameFlow.Page.DeckLibrary, "放弃未保存的修改后回到管理列表");
        yield return OpenSavedDeck();
        Check(flow.Draft.Export(9).SequenceEqual(saved),"放弃后重开恢复上次本机草稿");
        if (standardSize >= 0)
        {
            int wide = (int)sizeIndex.GetValue(view);
            sizeIndex.SetValue(view, standardSize);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("Draft43");
            yield return Search("秘术师");
            yield return ClickCard(button: MouseButton.Right);
            Check(flow.DetailId == "adept", "4:3 窗口打开含五项属性的单位档案");
            yield return Capture("Archive43");
            yield return Escape();
            sizeIndex.SetValue(view, wide);
            for (int i = 0; i < 20; i++) yield return null;
        }
        yield return ClickBackFromEditor();
        yield return Click(Layout.Mid, 849);
        Check(flow.ScreenPage == GameFlow.Page.Home && !flow.Hosting && !flow.Online, "返回大厅无联机副作用");
        yield return CheckFramePalette(t);
        foreach (var entry in filterCatalog.Entries.Values)
        {
            var values = new[] { entry.Name, entry.AffiliationName, entry.Description }
                .Concat(entry.Tags)
                .Concat(entry.Keywords.SelectMany(k => new[] { k.Name, k.Description }));
            Check(values.All(v => !string.IsNullOrWhiteSpace(v) && !v.Contains("[")),
                "卡名、归属、描述与关键词 " + entry.Card.CardId);
        }
        yield return Click(653, 777);
        yield return CreateDraft(2);
        Check(flow.DraftAbility == "dream" && flow.DraftName != firstName, "另一份草稿独立选择梦境占卜法");
        string secondName = flow.DraftName;
        yield return ChooseSequence(9);
        yield return ClickCard();
        var secondCards = flow.Draft.Export(9);
        yield return ClickBackFromEditor();
        yield return Click(877, 565);
        Check(flow.ScreenPage == GameFlow.Page.DeckLibrary && flow.SavedCount == 2, "保存并离开后管理页同时显示两份套牌");
        var two = new DeckCollection(t.Current.setup, t.UI, TestKey, flow.Wallet);
        Check(two.Records.Count == 2 && two.Records[0].id == firstId && two.Records[0].sequence9.SequenceEqual(saved) &&
            two.Records[1].id != firstId && two.Records[1].name == secondName && two.Records[1].ability == "dream" &&
            secondCards.Length == 1 && two.Records[1].sequence9.SequenceEqual(secondCards), "保存第二份不会覆盖第一份");
        string secondId = two.Records[1].id;
        yield return Capture("Library");
        Check(flow.PoolCount==cards.Count && flow.Draft.Total(9)==0,"保存并离开保留序列筛选，清空临时草稿");
        yield return DragThumb(Layout.GridRail,Layout.Grid.y+15,Layout.Grid.yMax-12);
        yield return ClickCard((cards.Count-1)%5,1);
        Check(flow.DetailId==last.Id,"列表左键查阅持有档案");
        yield return Click(852,849);
        Check(flow.Draft.Total(9)==0 && flow.DetailId==last.Id,"浏览收藏不能加入套牌");
        yield return Escape();
        yield return OpenSavedDeck(1);
        yield return ClickCard((cards.Count-1)%5,1,MouseButton.Right);
        Check(flow.DraftName==secondName && flow.PoolCount==cards.Count && flow.DetailId==last.Id,
            "选择第二套牌后保留右侧序列筛选和滚动位置");
        yield return Escape();
        yield return ClickBackFromEditor();
        yield return ClickCard((cards.Count-1)%5,1,MouseButton.Right);
        Check(flow.DetailId==last.Id,"再次回到收藏时保留滚动位置");
        yield return Escape();
        yield return ClickReset();
        yield return OpenSavedDeck();
        Check(flow.DraftName == firstName && flow.Draft.Export(9).SequenceEqual(saved), "管理页第一项打开对应的套牌");
        yield return Click(Layout.List.center.x, 351);
        var revised = flow.Draft.Export(9);
        yield return Click(Layout.Mid+84, 849);
        yield return ClickBackFromEditor();
        var edited = new DeckCollection(t.Current.setup, t.UI, TestKey, flow.Wallet);
        Check(edited.Records.Count == 2 && edited.Records[0].id == firstId && revised.Length == saved.Length - 1 &&
            edited.Records[0].sequence9.SequenceEqual(revised) && edited.Records[1].id == secondId &&
            edited.Records[1].sequence9.SequenceEqual(secondCards), "编辑旧套牌保持编号、顺序和另一套牌内容");
        string beforeDelete = PlayerPrefs.GetString(TestKey);
        yield return OpenSavedDeck(delete:true);
        yield return Click(616, 545);
        Check(flow.SavedCount == 2 && PlayerPrefs.GetString(TestKey) == beforeDelete, "取消删除不改动存档");
        yield return OpenSavedDeck(delete:true);
        yield return Click(824, 545);
        var remaining = new DeckCollection(t.Current.setup, t.UI, TestKey, flow.Wallet);
        Check(flow.SavedCount == 1 && remaining.Records.Count == 1 && remaining.Records[0].id == secondId &&
            remaining.Records[0].sequence9.SequenceEqual(secondCards), "确认删除仅移除选中套牌");
        yield return OpenSavedDeck();
        Check(flow.ScreenPage == GameFlow.Page.Decks && flow.DraftName == secondName && flow.DraftAbility == "dream" &&
            flow.Draft.Export(9).SequenceEqual(secondCards), "删除后首项可正常编辑");
        yield return ClickBackFromEditor();
        yield return Click(Layout.Mid, 849);
        Check(flow.ScreenPage == GameFlow.Page.Home && !flow.Hosting && !flow.Online, "多套牌管理返回大厅无联机副作用");
        CheckLegacyDraft(t.Current.setup, t.UI);
        yield return CheckLibraryAndOwnership(t);
        if (Environment.GetCommandLineArgs().Contains("-deckRoomCheck"))
            yield return CheckLobby(manager, t);
        done = true;
    }

    private static IEnumerator CheckLibraryAndOwnership(TransitionManager t)
    {
        var catalog = new DeckCollection(t.Current.setup, t.UI, TestKey, flow.Wallet);
        catalog.New(1);
        catalog.Name = "灵摆与应验";
        foreach (var c in catalog.Draft.Pool(9,new DeckDraftFilter()))
            for (int i=0; i<c.Limit; i++) if (!catalog.Draft.Add(9,c.Id)) break;
        Check(catalog.Draft.Add(8, "endlessEncore") && !catalog.Draft.Add(8, "endlessEncore") &&
            catalog.Save() && catalog.Records.Last().Playable, "准备 24 张套牌与一张 0 级小丑备牌，拒绝第二张同名牌");
        yield return Click(653,777);
        yield return Capture("LibraryReady");
        var before = PlayerPrefs.GetString(TestKey);
        yield return OpenSavedDeck(1);
        Check(flow.Draft.Total(9) == 24 && flow.DraftName == catalog.Name, "档案馆可以直接打开完整套牌");
        yield return Capture("LibraryEditing");
        yield return ClickBackFromEditor();
        yield return Search("永不谢幕");
        yield return ClickCard();
        yield return Click(1296,849);
        yield return Click(825,565);
        yield return new WaitUntil(() => !flow.Trading);
        var records = (DeckCollection)typeof(GameFlow).GetField("collection",Instance).GetValue(flow);
        Check(flow.ScreenPage==GameFlow.Page.DeckLibrary && records.Records[1].Missing &&
            !records.Records[1].Playable && records.CurrentId==null && flow.DraftAbility==null,
            "独立拆解同步完整套牌的缺牌状态，不保留上一套草稿");
        yield return Click(1085,849);
        yield return new WaitUntil(() => !flow.Trading);
        Check(records.Records[1].Playable && PlayerPrefs.GetString(TestKey)==before,
            "从收藏编纂补齐恢复对战资格，保存的套牌内容不变");
        yield return Escape();
        yield return OpenSavedDeck();
        Check(flow.PoolCount==1 && flow.Draft.Pool(new DeckDraftFilter()).Count>1,"切换套牌时保留搜索");
        yield return ClickBackFromEditor();
        yield return Click(Layout.Mid,849);
        if (Environment.GetCommandLineArgs().Contains("-deckRoomCheck")) yield break;

        // 仅向回归专用存档追加草稿，保证末项在首屏之外。
        for (int i=0; i<6; i++)
        {
            catalog.New(i % 3);
            if (!catalog.Save()) throw new InvalidOperationException("写入滚动列表测试草稿失败");
        }
        yield return Click(653,777);
        yield return DragThumb(Layout.ListRail,255,795);
        yield return Click(Layout.List.center.x,762);
        Check(flow.ScreenPage==GameFlow.Page.Decks && flow.DraftName==catalog.Records.Last().name,
            "滚动套牌列表后可以编辑末项");
        yield return ClickBackFromEditor();
        yield return Click(Layout.List.center.x,762);
        Check(flow.DraftName==catalog.Records.Last().name,"回到档案馆后保留套牌列表位置");
        yield return ClickBackFromEditor();
        yield return Click(Layout.Mid,849);
    }

    // 显式传 -deckRoomCheck -roomUrl ws://127.0.0.1:端口/ws 才会创建本机测试房间。
    private static IEnumerator CheckLobby(CombatManager manager, TransitionManager t)
    {
        step = "好友房间选牌";
        var url = new Uri(flow.Address);
        Check(url.IsLoopback && url.Scheme == "ws" && Environment.GetCommandLineArgs().Contains("-roomUrl"),
            "联机回归只连接指定的本机房间工具");
        var ready = new DeckCollection(t.Current.setup,t.UI,TestKey,flow.Wallet).Records.Single(record => record.Playable);
        flow.Navigate(GameFlow.Page.Multi);
        yield return Click(1020,425);
        yield return new WaitUntil(() => flow.Room != null || !flow.Online);
        Check(flow.Room?.SupportsDecks == true && flow.Room.SupportsClownDeck && flow.CanReady, "房主可在准备前选牌");
        using var guest = new RoomSocket(url,new RoomRequest { Op = "join", Code = flow.Room.Code });
        yield return new WaitUntil(() => flow.Room.Online[1]);
        yield return Click(1179,512);
        yield return Click(720,459);
        yield return Capture("RoomChoice");
        yield return Click(720,374);
        yield return Click(1030,592);
        yield return new WaitUntil(() => flow.Room.Ready[0]);
        guest.Send(new RoomRequest { Op="ready", Deck=ready.sequence9, Ability="dream" });
        yield return new WaitUntil(() => flow.OnBoard);
        Check(manager.Battle.OpeningPlayer < 0 && manager.Battle.Hero(0).Card.Abilities.Single().EntryId == "pendulum" &&
            manager.Battle.Hero(1).Card.Abilities.Single().EntryId == "dream",
            "双方使用各自预选的能力并跳过开局选技");
        Check(manager.Hand.Count + manager.Battle.Player(0).DeckCount == 24 &&
            flow.Room.State.Players[1].Hand == null, "24 张牌同步到战场，隐藏对手手牌");
        flow.Leave();
        yield return new WaitUntil(() => !flow.Online);
    }
}
#endif
