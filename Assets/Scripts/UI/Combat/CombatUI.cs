using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Tables;

[RequireComponent(typeof(CanvasGroup))]
public partial class CombatUI : MonoBehaviour
{
    public CombatHud hud;
    [Serializable]
    public struct OwnedCard
    {
        public CardData_SO card;
        [Min(0)] public int count;
    }

    [Serializable]
    public struct DeckStripFocus
    {
        public Sprite artwork;
        [Range(0, 1), InspectorName("距顶部比例")] public float fromTop;
    }

    [Serializable]
    public sealed class PathwayStrip
    {
        [InspectorName("途径")] public PathwayType pathway;
        [InspectorName("显示名称"), Tooltip("留空时读取途径的语言表名称。")]
        public string displayName;
        [InspectorName("背景立绘")] public Sprite artwork;
        [Range(0,1), InspectorName("距顶部比例")] public float fromTop = .46f;
        [InspectorName("途径符号"), Tooltip("符号在横条右端对齐，可替换为独立的透明底图标。未开放途径在名称与符号之间显示锁。")]
        public Sprite symbol;
    }

    [Serializable]
    public sealed class HallArtwork
    {
        public Texture2D background, modes, icons;
        public Texture2D deckTable, deckBindings, deckRelics;
        [InspectorName("套牌清单立绘取景"), Tooltip("只为需要调整横条位置的卡图设置焦点，0 表示顶部，1 表示底部。")]
        public DeckStripFocus[] deckStripFocus = Array.Empty<DeckStripFocus>();
        [InspectorName("途径图集材质"), Tooltip("仅对材质主贴图中的徽记着色，不影响单独替换的图标。")]
        public Material pathwayInk;
        [InspectorName("途径横条"), Tooltip("按所属旧日分组，组内按配置顺序排列。愚者默认使用英雄立绘和祈祷徽记。仅配置外观不会开放新途径。")]
        public PathwayStrip[] pathwayStrips = Array.Empty<PathwayStrip>();
        [Header("大厅展示数据（尚未接入账号）")]
        public string playerName = "灰雾旅人";
        [Min(0)] public int coins = 1000;
        [Min(0), InspectorName("初始文稿")] public int shards = 10000;
        [Min(0)] public int dust = 72;
        [HideInInspector] public string saveSlot; // 试玩包可单独开档，空值沿用原有收藏与套牌。
        [HideInInspector] // 保留原场景的序列化字段，实际数量统一读取本机收藏。
        public OwnedCard[] collection = Array.Empty<OwnedCard>();
    }
    [InspectorName("游戏大厅")] public HallArtwork hall = new();

    public StringTable[] tables;

    private static readonly Color Paper = new Color32(237, 231, 218, 255);
    private static readonly Color Jade = new Color32(108, 224, 201, 255);
    private static readonly Color Coral = new Color32(237, 147, 126, 255);
    private static readonly Color Muted = new Color32(161, 183, 197, 255);

    private TransitionManager scenes;
    private CombatManager manager;
    private CombatText terms;
    private BattleRules battle => manager.Battle;
    private BoardView board => manager.View;
    private Font font;
    private float scale;
    private Vector2 offset;
    private int hover = -1;
    internal const float TooltipDelay = 0.45f;
    private UnitState hoveredUnit;
    private HandCard hoveredHand;
    private int hoveredTerrainCell = -1;
    private double failureUntil;
    private double showTooltipAt;
    private UnitTooltip tooltip;
    private DeckArchiveEntry inspection;
    private GameFlow standaloneArchive;
    private GameFlow archiveView => manager.Flow ?? (standaloneArchive ??= new GameFlow(scenes.Current.setup, this));
    internal UnitTooltip CurrentTooltip => tooltip;
    internal CardDefinition InspectedCard => inspection?.Definition;
    private int lastNoticeFrame = -1;
    internal UnitState TooltipUnit => tooltip?.Unit;
    internal HandCard TooltipHand => tooltip?.Hand;
    internal string TooltipHint => tooltip?.Hint;
    internal Rect TooltipBounds => tooltip?.Bounds ?? default;
    private int[] pathPreview;
    private UnitState previewUnit;
    private HandCard HeldCard => IsDragging && pressedCard != null && manager.PlayingCopy == pressedCard ? pressedCard : null;
    private int handHover = -1;
    internal int HandHover => handHover;
    internal float HandLift { get; private set; }
    private bool canPlayHand;
    private bool[] playable;
    private Rect screen;
    private Vector2 pointer;
    internal int OpponentHandCount => battle.Player(1 - battle.ViewerId).Hand.Count;
    internal bool MenuOpen => hud.debugPanel.gameObject.activeSelf;
    private int revision;
    private int pressed = -1;
    private int pressedRevision;
    private const float DragThreshold = 8;
    private Vector2 pressPoint;
    private Vector2 dragPoint;
    private HandCard pressedCard;
    private Pointer handPointer;
    private bool fromUnit;
    private bool reviewing;
    internal bool ShowingResult => manager && battle.IsFinished && !reviewing && !manager.ActionLocked;
    internal bool IsDragging { get; private set; }
    private bool InspectingHand => handHover >= 0 && handHover < manager.Hand.Count && !IsDragging &&
        (!manager.Mode.HasValue || manager.Mode == ActionKind.Move);
    internal bool IsInspecting => inspection != null;

    internal void Bind(TransitionManager owner)
    {
        scenes = owner;
        manager = scenes.Combat;
        playable = new bool[hud.samples.Length];
        hud.debugPanel.gameObject.SetActive(false);
        // 保留场景序列化引用。手牌和战区详情均由悬停浮层绘制。
        hud.commands.gameObject.SetActive(false);
        hud.move.gameObject.SetActive(false);
        hud.heroSwitch.gameObject.SetActive(false);
        hud.heroNote.transform.parent.gameObject.SetActive(false);
        board.SetUnitsVisible(true);
        hover = handHover = -1;
        HandLift = 0;
        if (!font)
        {
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
            var preferred = new[] { "Arial Unicode MS", "Microsoft YaHei", "Noto Sans CJK SC", "Heiti SC", "PingFang SC", "Songti SC" };
            string family = preferred.FirstOrDefault(installed.Contains);
            if (family != null)
                font = Font.CreateDynamicFontFromOSFont(family, 18);
            else
                Debug.LogWarning("未找到测试字体，使用默认字体。请检查简体中文字符。");
            hud.SetFont(font);
        }

        Layout();
        SetLanguage(scenes.English);
    }

    internal void SetInput(bool enabled)
    {
        if (!enabled)
        {
            ReleasePointer();
            if (manager)
            {
                manager.CancelCharge();
                board?.Overlay.FinishDraw();
            }
        }
        GetComponent<CanvasGroup>().interactable = enabled && !Scrying && opening == null && dream == null &&
            manager?.Offer == null && manager?.ActionLocked != true;
    }

    private void OnEnable() => revision = -1;

    private void OnDisable() => ReleasePointer();

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
            ReleasePointer();
    }

    // 切图、重载及失焦都撤销尚在按住的手牌。已松手选定的目标由本局保管。
    private void ReleasePointer(bool cancelDrag = true)
    {
        CloseInspection();
        openingPress = AbilityCarousel.None;
        CloseDream();
        goldPress = -1;
        if (manager && manager.Offer != null)
        {
            manager.CancelSelection();
            SetChoiceLayer(false);
        }
        scryPress = ScryPanel.None;
        potionPress = false;
        if (Advancement != null)
            CloseAdvancement();
        bool choosing = Carousel != null;
        CloseAbilities();
        pendingDirection = default;
        if (manager)
        {
            // 拖回原位、松在界面上、重载或失焦都结束本次拖动。已落下的多目标魔法另有后续步骤。
            if (choosing || cancelDrag && IsDragging &&
                (manager.Mode == ActionKind.Move || manager.Mode == ActionKind.Return ||
                 pressedCard != null && manager.PlayingCopy == pressedCard))
                manager.CancelSelection();
            else
                manager.ClearPath();
        }
        withdrawing = false;
        portraitPress = false;
        ClearTooltip();
        pressedCard = null;
        handPointer = null;
        pressed = -1;
        fromUnit = false;
        IsDragging = false;
        if (cancelDrag)
            LowerHand();
        if (manager)
        {
            manager.View?.HideAim();
            manager.View?.HideDeployment();
        }
    }

    private void OnDestroy()
    {
        standaloneArchive?.Dispose();
        if (font)
            Destroy(font);
    }

    private void SetLanguage(bool english)
    {
        scenes.English = english;
        terms = new CombatText(english, tables, scenes.Current.setup);
        Refresh();
    }

    public string Text(string key) => terms.Text(key);

    private void Layout()
    {
        scale = Mathf.Max(0.01f, Mathf.Min(Screen.width / 1440f, Screen.height / 900f));
        offset = (new Vector2(Screen.width, Screen.height) - new Vector2(1440, 900) * scale) / 2;
        board.Layout(scale, offset);
        var bounds = new Rect(-offset / scale, new Vector2(Screen.width, Screen.height) / scale);
        if (bounds != screen)
        {
            screen = bounds;
            LayoutControls();
            tooltip = null;
        }
    }

    // CanvasScaler 使用 Expand。命中区与绘制共用同一套坐标，超宽窗口也贴住实际屏幕边缘。
    private static void Position(Component control, float x, float y)
    {
        var rect = (RectTransform)control.transform;
        rect.anchoredPosition = new Vector2(x, -y);
    }

    // 默认十槽随 UI 场景保存。测试配置调高上限时复用同一模板补齐额外槽位。
    private void EnsureSlots()
    {
        int first = hud.samples.Length;
        if (first >= manager.Hand.Count)
            return;

        Array.Resize(ref hud.samples, manager.Hand.Count);
        Array.Resize(ref playable, manager.Hand.Count);
        var template = hud.samples[0];
        for (int i = first; i < hud.samples.Length; i++)
        {
            hud.samples[i] = Instantiate(template, template.transform.parent);
            hud.samples[i].name = "Hand Slot " + (i + 1);
        }
    }

    private void LayoutControls()
    {
        EnsureSlots();
        Position(hud.menu, screen.xMax - 52, screen.yMin + 164);
        var turn = BoardOverlay.TurnButton(screen);
        Position(hud.endTurn, turn.center.x, turn.center.y);
        ((RectTransform)hud.endTurn.transform).sizeDelta = turn.size;
        Position(hud.review, screen.xMax - 117, 570);
        Position(hud.reset, MenuOpen ? 505 : screen.xMax - 117, MenuOpen ? 692 : 624);
        ((RectTransform)hud.reset.transform).sizeDelta = MenuOpen ? new Vector2(202, 52) : new Vector2(170, 43);
        // 药瓶上方的材料进度可点击，不能与取消指令的按钮重叠。
        float promptY = 701;
        if (board.Overlay.AdvanceLabel != null)
            promptY = Mathf.Min(promptY, BoardOverlay.AdvancementBadge(screen).yMin - 10 - hud.targeting.rect.height / 2);
        Position(hud.targeting, screen.xMin + 130, promptY);
        Position(hud.handEmpty, screen.center.x, screen.yMax - 30);
        LayoutHand();
    }

    private void LayoutHand()
    {
        for (int i = 0; i < manager.Hand.Count; i++)
        {
            var slot = HandFan.Slot(screen, i, manager.Hand.Count, false, HandLift);
            var rect = (RectTransform)hud.samples[i].transform;
            rect.anchoredPosition = new Vector2(slot.center.x, -slot.center.y);
            rect.sizeDelta = slot.size;
            rect.localRotation = Quaternion.Euler(0, 0, -HandFan.Angle(i, manager.Hand.Count, false));
        }
    }

    private void LowerHand()
    {
        handHover = -1;
        if (HandLift == 0)
            return;
        HandLift = 0;
        if (manager && revision == manager.Revision)
            LayoutHand();
    }

    internal void SetMenuOpen(bool open)
    {
        if (MenuOpen == open || manager.ActionLocked || battle.HasPendingScry || manager.Offer != null)
            return;

        ReleasePointer();
        hover = handHover = -1;
        if (open)
            board.Overlay.FinishDraw();
        hud.debugPanel.gameObject.SetActive(open);
        board.SetUnitsVisible(!open);
        Refresh();
    }

    private void MenuAction(Action action)
    {
        SetMenuOpen(false);
        action();
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ShowLayers()
    {
        bool active = manager.InspectingUnit || manager.Mode.HasValue;
        hud.targeting.gameObject.SetActive(!MenuOpen && !battle.IsFinished && !IsInspecting && !InspectingHand &&
            tooltip?.AtPortrait != true && (active || overPortrait || Time.unscaledTimeAsDouble < failureUntil));
        hud.cancel.gameObject.SetActive(!battle.IsFinished && active);
        hud.review.gameObject.SetActive(!MenuOpen && battle.IsFinished && !manager.AnimatingAttack);
        hud.reset.gameObject.SetActive(MenuOpen || battle.IsFinished && !manager.AnimatingAttack);
        hud.endTurn.gameObject.SetActive(!MenuOpen && !battle.IsFinished);
    }

    private bool TickGameFlow()
    {
        var flow = manager.Flow;
        flow?.BindHall(scenes.Current.setup, this);
        bool consumed = !IsInspecting && flow?.HandleMenu(QuitGame) == true;
        // 档案只接管本机输入。联网、倒计时和结算继续运行，换手前销毁旧视角的快照。
        bool changed = flow?.Tick(MenuOpen || IsInspecting) ?? manager.TickTurn();
        if (IsInspecting && (changed || manager.Revision != revision || manager.ActionLocked ||
            flow?.OnBoard == false || flow?.Blocked == true))
            CloseInspection();
        if (flow == null && !changed && !manager.ActionLocked)
            return true;
        var canvas = GetComponent<CanvasGroup>();
        if (flow != null && !flow.OnBoard)
        {
            canvas.alpha = 0;
            canvas.interactable = canvas.blocksRaycasts = false;
            return false;
        }
        if (manager.ResolvingDivination)
        {
            if (changed || canvas.alpha != 0)
                SuspendInteraction();
            Layout();
            return false;
        }
        if (manager.AnimatingAttack)
        {
            ShowAttack(changed || revision != manager.Revision);
            return false;
        }
        if (changed)
        {
            ClearInteraction();
            SetChoiceLayer(false);
            Refresh();
            if (battle.HasPendingScry && battle.ScryFor(battle.ViewerId) != null)
                OpenScry();
        }
        bool blocked = flow?.Blocked == true;
        canvas.blocksRaycasts = !blocked && !IsInspecting;
        canvas.interactable = !blocked && canvas.alpha > 0;
        return !blocked && !changed && !consumed;
    }

    private void ClearInteraction()
    {
        ReleasePointer(false);
        LowerHand();
        opening = null;
        scry = null;
        hover = handHover = -1;
        pathPreview = null;
        previewUnit = null;
        hud.debugPanel.gameObject.SetActive(false);
        board.SetUnitsVisible(true);
    }

    private void SuspendInteraction()
    {
        ClearInteraction();
        var canvas = GetComponent<CanvasGroup>();
        canvas.alpha = 0;
        canvas.interactable = canvas.blocksRaycasts = false;
    }

    private void ShowAttack(bool refresh)
    {
        if (refresh)
        {
            ClearInteraction();
            Refresh();
        }
        // 保留桌面和双方资源，屏蔽输入及目标预览。碰撞后的染色、闪避和跳字照常推进。
        var canvas = GetComponent<CanvasGroup>();
        canvas.alpha = 1;
        canvas.interactable = canvas.blocksRaycasts = false;
        Layout();
        board.Prepare(battle.ViewerId, -1, -1, null, null, -1, null, null);
    }

    private void LateUpdate()
    {
        if (!scenes || scenes.IsBusy || board == null)
        {
            ClearTooltip();
            return;
        }

        bool escape = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
        bool back = escape || Mouse.current?.rightButton.wasPressedThisFrame == true;
        // 网络等待会阻止棋盘输入，但右键仍可放弃下一次共鸣，包括回包到达的这一帧。
        if (back && manager.Flow is { Online: true, Blocked: true })
            manager.CancelCharge();
        if (!TickGameFlow())
            return;
        Layout();
        if (IsInspecting)
        {
            var input = Pointer.current;
            if (back || input != null && archiveView.DismissArchive(PointerPosition(input), input))
                CloseInspection();
            return;
        }
        bool lastPortrait = overPortrait;
        overPortrait = false;
        int last = hover;
        int lastHand = handHover;
        bool dragging = IsDragging;
        hover = handHover = -1;
        var device = Pointer.current;
        if (opening != null || battle.OpeningPlayer >= 0)
        {
            if (revision != manager.Revision || opening == null &&
                (!battle.FixedViewer.HasValue || battle.OpeningPlayer == battle.ViewerId))
                Refresh();
            if (opening != null)
                UpdateOpening(device, back);
            return;
        }
        if (manager.Offer != null)
        {
            UpdateOffer(device, back);
            return;
        }
        if (dream != null)
        {
            UpdateDream(device, back);
            return;
        }
        if (MenuOpen)
        {
            if (back)
                SetMenuOpen(false);
            return;
        }
        if (Advancement != null)
        {
            if (back || device == null || revision != manager.Revision || battle.HasPendingScry || battle.IsFinished)
                CloseAdvancement();
            else
                UpdateAdvancement(device);
            if (Advancement != null)
                return;
            if (revision != manager.Revision)
                Refresh();
            return;
        }
        bool observing = !battle.LocalTurn && !battle.IsFinished;
        if (PickingGold)
        {
            if (back && battle.PendingReplays > 0)
            {
                goldPress = -1;
                manager.ChooseGoldTarget(0);
                Refresh();
                return;
            }
            UpdateGoldTarget(device);
            return;
        }
        if (!observing && battle.HasPendingScry)
        {
            if (scry?.Choice != battle.ScryFor(battle.CurrentPlayer))
                OpenScry();
            UpdateScry(device, back);
            if (battle.HasPendingScry || manager.ResolvingDivination)
                return;
        }
        else if (Carousel != null)
        {
            if (back || device == null || revision != manager.Revision)
            {
                CloseAbilities();
                manager.CancelSelection();
            }
            else
                UpdateCarousel(device);
            if (Carousel != null)
                return;
        }
        else if (ShowingResult)
            ReleasePointer();
        else if (back && !observing)
        {
            // 右键只处理一层。已有选中、按压或目标时，即使鼠标就在施法者上也只取消。
            bool idle = !manager.InspectingUnit && !manager.Mode.HasValue && !IsDragging &&
                pressed < 0 && pressedCard == null && !portraitPress;
            ReleasePointer();
            if (!idle || escape)
                manager.CancelSelection();
            else if (device != null && !battle.IsFinished)
            {
                var position = device.position.ReadValue();
                pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
                if (BoardOverlay.HeroPortrait(screen).Contains(pointer))
                {
                    var hero = battle.Hero(battle.CurrentPlayer);
                    RightClickBoard(hero.IsOffBoard ? BoardState.Reserve(hero.OwnerId, BoardState.Columns / 2)
                        : battle.Board.Position(hero));
                }
                else if ((!EventSystem.current || !EventSystem.current.IsPointerOverGameObject()) &&
                    HandFan.Hit(screen, pointer, manager.Hand.Count, HandLift) < 0)
                    RightClickBoard(board.HitTest(pointer));
            }
        }
        else if (device == null)
            ReleasePointer();
        else
        {
            var point = PointerPosition(device);
            if (!observing && HandlePotion(device, point))
                return;
            overPortrait = !observing && !battle.IsFinished && battle.Hero(battle.CurrentPlayer).IsOffBoard &&
                (manager.Mode == null || manager.Mode == ActionKind.Move) && BoardOverlay.HeroPortrait(screen).Contains(point);
            if (JournalVisible && !IsDragging && BattleJournal.Bounds(screen).Contains(point))
                ScrollJournal();
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            // EventSystem 使用上一帧牌位。拖出首帧即穿过已收起的手牌，允许直接松到场外英雄。
            int hit = HandFan.Hit(screen, point, manager.Hand.Count, HandLift);
            if (hit >= 0)
            {
                overUI = false;
                // 主动移入或按下时立即收齐手牌，仍可直接拖出。静止指针不打断发牌。
                if (board.Overlay.ShowingOverflow && device.press.wasPressedThisFrame)
                    board.Overlay.FinishDraw();
                if (board.Overlay.OwnDraws > 0)
                {
                    if (device.press.wasPressedThisFrame || pointer != point && revision == manager.Revision)
                        board.Overlay.FinishDraw();
                    else
                        hit = -1;
                }
            }
            bool leaving = pressedCard != null && (point - pressPoint).sqrMagnitude >= DragThreshold * DragThreshold;
            // 多选还未结算时只接受剩余目标或取消，不能再从牌堆抽出第二张。
            if (!battle.IsFinished && !IsDragging && !leaving && !manager.PickingSpellTarget &&
                pressed < 0 && !portraitPress && revision == manager.Revision)
            {
                // 抬起时相邻牌角会经过指针，指针没动或已按住时保留原副本。
                handHover = lastHand >= 0 && (pressedCard != null || hit >= 0 && pointer == point) ? lastHand : hit;
            }
            pointer = point;
            if (!overUI && handHover < 0)
                hover = board.HitTest(point, pressedCard?.Card is { IsAutomaticEvent: true } or { TargetsCell: true },
                    withdrawing ? battle.CurrentPlayer : -1);
            if (Keyboard.current?.shiftKey.wasPressedThisFrame == true && TryInspectCard(device))
                return;
            if (!observing)
                HandlePointer(device, point);
            if (manager.AnimatingAttack)
            {
                ShowAttack(true);
                return;
            }
            if (manager.ResolvingDivination)
            {
                SuspendInteraction();
                return;
            }
            if (device.press.wasPressedThisFrame)
            {
                pendingDirection = default;
                if (manager.PlannedPath != null)
                {
                    manager.ClearPath();
                    pressedRevision = manager.Revision;
                }
            }
            if (!observing && Carousel == null)
            {
                if (!device.press.isPressed && !device.press.wasReleasedThisFrame && !IsDragging)
                    UpdateKeyboardPath();
                UpdateAim(point, overUI);
            }
        }

        // 松手后多目标魔法仍在选取中。牌面恢复清晰，手牌继续收起让出场外英雄行。
        if (handHover < 0 || IsDragging || manager.PickingSpellTarget || manager.Mode == ActionKind.Activate ||
            revision != manager.Revision)
            LowerHand();
        else if (HandLift < HandFan.Rise)
        {
            HandLift = Mathf.MoveTowards(HandLift, HandFan.Rise, HandFan.Rise * Time.unscaledDeltaTime / 0.09f);
            LayoutHand();
        }

        if (revision != manager.Revision)
            Refresh();
        else if (hover != last || dragging != IsDragging || lastHand != handHover || overPortrait != lastPortrait)
            ShowSelection();
        ShowLayers();
        if (manager.Offer != null)
        {
            SetChoiceLayer(true);
            return;
        }
        if (Carousel != null || dream != null)
            return;
        if (battle.HasPendingScry && battle.LocalTurn)
        {
            OpenScry();
            return;
        }
        if (scry != null)
        {
            SetChoiceLayer(false);
            scry = null;
        }
        UpdateTooltip(device);

        // 先完成本帧输入。地砖、落点和屏幕路径共用同一次规则预览。
        int blockerPreview = -1;
        if (manager.PlannedPath != null)
            pathPreview = manager.PlannedPath;
        else
            manager.Preview(hover, out pathPreview, out blockerPreview);
        previewUnit = manager.Mode == ActionKind.Play ? manager.SpellCaster :
            manager.InspectingUnit || manager.Mode.HasValue ? manager.Selected : null;
        bool targeting = manager.Mode == ActionKind.Activate || manager.Mode == ActionKind.Play &&
            manager.Playing is not UnitDefinition && !manager.AutomaticEvent && !manager.CellEvent;
        board.Prepare(battle.IsFinished ? -1 : battle.ViewerId, battle.Board.Position(previewUnit),
            manager.AutomaticEvent ? -1 : PreviewCell, manager.AutomaticEvent ? null : manager.Legal,
            manager.Chosen, blockerPreview, previewUnit, manager.CellEvent ? manager.PlayingCopy : HeldCard, portraitPress && IsDragging,
            targeting, manager.SelectingCaster,
            (manager.Mode == null || manager.Mode == ActionKind.Move) && manager.PlannedPath == null ? hover : -1);
    }

    private void ClearTooltip()
    {
        hoveredUnit = null;
        hoveredHand = null;
        hoveredTerrainCell = -1;
        tooltip = null;
    }

    private Vector2 PointerPosition(Pointer device)
    {
        var p = device.position.ReadValue();
        return (new Vector2(p.x, Screen.height - p.y) - offset) / scale;
    }

    private UnitTooltip HandInfo(HandCard hand)
    {
        var player = battle.Player(battle.ViewerId);
        return new UnitTooltip(hand, terms, board.Overlay, Text(DragHint(hand.Card)), manager.PreviewHand(hand),
            battle.FirstAlly(battle.ViewerId), player.CounterCount(hand.Card.CardType) > 0,
            player.DamageBonus(hand.Card.CardId));
    }

    private UnitState PortraitAtPointer()
    {
        if (BoardOverlay.HeroPortrait(screen).Contains(pointer)) return battle.Hero(battle.ViewerId);
        if (BoardOverlay.HeroPortrait(screen, false).Contains(pointer)) return battle.Hero(1 - battle.ViewerId);
        return null;
    }

    private UnitTooltip UnitInfo(UnitState unit) => unit.IsIngredient
        ? new UnitTooltip(battle, battle.Board.Position(unit), terms, unit)
        : new UnitTooltip(unit, terms, board.Overlay, UnitHint(unit), battle);

    private bool TryInspectCard(Pointer device)
    {
        if (revision != manager.Revision || device.press.isPressed || device.press.wasReleasedThisFrame ||
            IsDragging || pressed >= 0 || pressedCard != null || portraitPress || potionPress ||
            manager.Mode.HasValue && manager.Mode != ActionKind.Move || Scrying || ShowingResult)
            return false;

        // 不用等悬停计时。指向另一张可见牌时查看它，空格则查看已点选的角色。
        UnitTooltip info;
        if (InspectingHand)
        {
            var hand = manager.Hand[handHover];
            info = tooltip?.Hand == hand ? tooltip : HandInfo(hand);
        }
        else
        {
            var unit = PortraitAtPointer();
            if (unit == null && BoardState.Contains(hover) && board.ContainsCard(hover, pointer))
                unit = board.BoundAt(hover);
            unit ??= manager.Selected;
            if (unit == null) return false;
            info = tooltip?.Unit == unit ? tooltip : UnitInfo(unit);
        }
        var card = info.Unit?.Card ?? info.Hand.Card;
        inspection = new DeckArchiveEntry(card, terms, info, board.Overlay.Portrait(card));
        archiveView.ResetArchive();
        pendingDirection = default;
        hover = -1;
        LowerHand();
        SetChoiceLayer(true);
        return true;
    }

    private void CloseInspection()
    {
        if (!IsInspecting) return;
        inspection = null;
        archiveView.ResetArchive();
        SetChoiceLayer(false);
        ClearTooltip();
    }

    // 同名手牌也按各自副本计时。升起扇面不会重置计时，按下或换牌则从头开始。
    private void UpdateTooltip(Pointer device)
    {
        bool background = !Application.isFocused &&
            InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus;
        if (device == null || device.press.isPressed || IsDragging || IsInspecting || background)
        {
            ClearTooltip();
            return;
        }

        var hand = InspectingHand ? manager.Hand[handHover] : null;
        bool onBoard = hand == null && BoardState.Contains(hover) && manager.PlannedPath is not { Length: > 0 };
        var unit = onBoard ? board.BoundAt(hover) : null;
        var hero = PortraitAtPointer();
        bool portrait = hero != null;
        if (portrait) unit = hero;
        // 空格整格可看地面信息；站人后火焰并入单位的提示，玫瑰仍可单独悬停。
        int terrain = onBoard && !portrait &&
            (unit == null ? battle.RoseOwnerAt(hover) >= 0 || battle.IsBurning(hover) :
                battle.RoseOwnerAt(hover) >= 0 && board.ContainsRoseIcon(hover, pointer)) ? hover : -1;
        if (hand == null && !portrait && terrain < 0 && (unit == null || !board.ContainsCard(hover, pointer)))
        {
            ClearTooltip();
            return;
        }

        if (hoveredHand != hand || hoveredUnit != unit || hoveredTerrainCell != terrain ||
            tooltip != null && tooltip.AtPortrait != portrait)
        {
            tooltip = null;
            hoveredHand = hand;
            hoveredUnit = unit;
            hoveredTerrainCell = terrain;
            showTooltipAt = Time.unscaledTimeAsDouble + TooltipDelay;
        }
        if (tooltip != null || Time.unscaledTimeAsDouble < showTooltipAt)
            return;

        if (hand != null)
        {
            tooltip = HandInfo(hand);
            tooltip.PlaceHand(screen, handHover, manager.Hand.Count, HandLift);
        }
        else
        {
            tooltip = terrain >= 0 ? new UnitTooltip(battle, hover, terms, null) : UnitInfo(unit);
            if (portrait)
            {
                bool ownPortrait = unit.OwnerId == battle.ViewerId;
                tooltip.PlaceHero(BoardOverlay.HeroPortrait(screen, ownPortrait), ownPortrait);
            }
            else
                tooltip.Place(screen, board, hover, hud.targeting.gameObject.activeSelf);
        }
    }

    private void HandlePointer(Pointer device, Vector2 point)
    {
        if ((pressed >= 0 || pressedCard != null || portraitPress) && pressedRevision != manager.Revision)
            ReleasePointer();

        if (device.press.wasPressedThisFrame && overPortrait && battle.Hero(battle.CurrentPlayer).AdvancingTurns == 0)
        {
            portraitPress = true;
            pressPoint = point;
            handPointer = device;
            pressedRevision = manager.Revision;
        }
        if (portraitPress)
        {
            HandleHeroDrag(device, point);
            return;
        }

        if (pressedCard == null && device.press.wasPressedThisFrame && handHover >= 0 && handHover < manager.Hand.Count &&
            revision == manager.Revision && hud.samples[handHover].button.IsInteractable())
        {
            pressedCard = manager.Hand[handHover];
            handPointer = device;
            pressPoint = point;
            pressedRevision = manager.Revision;
        }

        if (pressedCard != null)
        {
            HandleHandDrag(device, point);
            return;
        }

        if (device.press.wasPressedThisFrame && hover >= 0)
        {
            pressed = hover;
            pressPoint = point;
            var unit = battle.Board.TargetAt(pressed);
            fromUnit = !battle.IsFinished && (manager.Mode == null || manager.Mode == ActionKind.Move) &&
                unit?.OwnerId == battle.CurrentPlayer && !unit.IsIngredient && !unit.IsSleeping && !unit.IsOffBoard;
            handPointer = device;
            pressedRevision = manager.Revision;
        }

        if (pressed < 0)
            return;
        if (handPointer != device)
        {
            ReleasePointer();
            return;
        }

        // 在跨过拖动阈值后才开始移动预览。用于施法的单击不会生成普攻或移动。
        bool moved = (point - pressPoint).sqrMagnitude >= DragThreshold * DragThreshold;
        if (fromUnit && !IsDragging && moved)
        {
            manager.SelectCell(pressed);
            IsDragging = true;
            withdrawing = manager.BeginWithdrawal();
            if (withdrawing)
                hover = board.HitTest(point, false, battle.CurrentPlayer);
            pressedRevision = manager.Revision;
        }

        if (device.press.wasReleasedThisFrame)
        {
            bool drop = IsDragging && hover >= 0 && hover != pressed;
            bool click = !IsDragging && !moved && hover == pressed;
            // 先提交退场，再撤销本次拖拽临时添加的场外落点。
            if (drop)
                manager.DropOnCell(hover);
            ReleasePointer();
            if (click)
                ClickBoard(hover);
        }
        else if (!device.press.isPressed)
            ReleasePointer();
    }

    private void HandleHandDrag(Pointer device, Vector2 point)
    {
        if (device != handPointer || (!device.press.isPressed && !device.press.wasReleasedThisFrame))
        {
            ReleasePointer();
            return;
        }

        dragPoint = point;
        if (!IsDragging && (point - pressPoint).sqrMagnitude >= DragThreshold * DragThreshold)
        {
            manager.StartAction(ActionKind.Play, card: pressedCard);
            if (manager.PlayingCopy != pressedCard)
            {
                ReleasePointer();
                return;
            }
            IsDragging = true;
            pressedRevision = manager.Revision;
        }

        if (!device.press.wasReleasedThisFrame)
            return;

        // 松手位置重新命中。先清理按压，避免本次松手被当作下一目标的点击。
        var copy = IsDragging ? pressedCard : null;
        ReleasePointer(false);
        if (copy != null)
            manager.DropHand(copy, hover);
    }

    private void UpdateAim(Vector2 point, bool overUI)
    {
        bool skill = manager.Mode == ActionKind.Activate || manager.SpellCaster != null;
        var target = battle.Board.TargetAt(hover);
        bool move = IsDragging && target == null && manager.Legal.Contains(hover);
        bool attack = clickRevision == manager.Revision && manager.Mode == ActionKind.Move && manager.Legal.Contains(hover) &&
            target != null && target.IsAttackTargetFor(battle.CurrentPlayer);
        if (portraitPress || pressedCard != null || overUI || !BoardGeometry.Table.Contains(point) ||
            (!IsDragging && !skill && !attack) || move)
        {
            board.HideAim();
            return;
        }

        int source = battle.Board.Position(manager.SpellCaster ?? manager.Selected);
        bool valid = manager.Legal.Contains(hover);
        board.ShowAim(source, point, hover, valid, valid && target?.IsAttackTargetFor(battle.CurrentPlayer) == false);
    }

    // 世界空间牌面已由相机绘制。这里只叠加路径、悬浮信息和手牌等屏幕提示。
    private void OnGUI()
    {
        if (!scenes || board == null || terms == null || scenes.IsBusy)
            return;
        var flow = manager.Flow;
        if (flow == null || flow.OnBoard)
            DrawBattle();
        if (!IsInspecting)
            flow?.Draw(Application.isEditor ? GUI.skin.font : font, scenes.Current, hall, MenuOpen, QuitGame);
    }

    private void DrawBattle()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        var matrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one * scale);
        try
        {
            // 编辑器会跨脚本重载保留 IMGUI 字体缓存。只让它持有皮肤字体，
            // 避免 UI 卸载后缓存仍指向已销毁的动态中文字体。
            var overlayFont = Application.isEditor ? GUI.skin.font : font;
            if (manager.ResolvingDivination)
            {
                // 背景保留上次同步的棋盘。选人、出牌、换手和终局面板等结算结束再显示。
                terms.ViewerId = battle.ViewerId;
                board.Draw(overlayFont, Text, board.ViewerId, -1, -1, null, null, null);
                board.Overlay.DrawDivinationResult(screen, manager.Divinations, terms, battle);
                return;
            }
            if (!MenuOpen)
            {
                board.Draw(overlayFont, Text, battle.IsFinished ? -1 : battle.ViewerId, battle.Board.Position(previewUnit),
                    manager.AutomaticEvent ? -1 : PreviewCell,
                    manager.AutomaticEvent || manager.CellEvent ? null : manager.Legal,
                    pathPreview, manager.Chosen, manager.TargetCells, previewUnit);
                if (JournalVisible)
                    board.Overlay.DrawJournal(screen, manager.Journal, terms, JournalOffset, JournalHover);
                if (ShowingResult)
                {
                    board.DrawOutcome(battle.WinnerId, terms.Result(battle.WinnerId), ResultDetail(),
                        Text("test.turn") + "  " + battle.TurnNumber.ToString("00"));
                    for (int id = 0; id < 2; id++)
                        board.DrawInspection(new Rect(258 + id * 736, 292, 188, 284), battle.Hero(id), terms);
                }
            }

            // 飞牌在牌库上方，拖拽和提示层仍置顶。
            board.Overlay.DrawTable(screen, battle, hud, pointer, MenuOpen, overlayFont);
            if (battle.OpeningPlayer >= 0)
            {
                if (opening != null)
                    board.Overlay.DrawCarousel(screen, opening, pointer);
                board.Overlay.DrawFirstPlayer(screen, battle, terms);
                return;
            }
            if (!MenuOpen)
            {
                var held = HeldCard;
                board.Overlay.DrawHands(screen, battle.Player(battle.ViewerId), OpponentHandCount, handHover,
                    held?.Id ?? (portraitPress && IsDragging ? 0 : -1), HandLift, playable, hud.cardBack, terms);
                if (dream == null && Advancement == null && Carousel == null && !Scrying && manager.Offer == null)
                {
                    var notices = manager.Divinations;
                    if (lastNoticeFrame != Time.frameCount)
                    {
                        notices.TickAlerts(battle.ViewerId, Mathf.Min(Time.unscaledDeltaTime, 0.1f));
                        lastNoticeFrame = Time.frameCount;
                    }
                    board.Overlay.DrawDivinations(screen, notices, terms, battle.ViewerId, !battle.IsFinished && !manager.AnimatingAttack &&
                        !PickingGold && !IsDragging && !manager.Mode.HasValue && !IsInspecting && JournalHover < 0 && tooltip == null);
                }
                if (held != null)
                    board.DrawDeployment(held, dragPoint, hover, manager.Legal.Contains(hover));
                else if (portraitPress && IsDragging)
                    board.DrawHeroEntry(manager.Selected, dragPoint, hover);
                else if (tooltip != null)
                    board.Overlay.DrawTooltip(tooltip);
            }
            if (IsInspecting)
            {
                archiveView.DrawBattleArchive(screen, overlayFont, inspection);
                return;
            }
            if (manager.Offer != null)
                board.Overlay.DrawRevelation(screen, manager.Offer, terms, pointer);
            else if (PickingGold && !MenuOpen)
                board.Overlay.DrawGoldTarget(screen, battle, terms);
            else if (dream != null)
                board.Overlay.DrawDream(screen, dream, pointer);
            else if (Advancement != null)
                board.Overlay.DrawAdvancement(screen, Advancement, pointer);
            else if (Carousel != null)
                board.Overlay.DrawCarousel(screen, Carousel, pointer);
            else if (!MenuOpen && Scrying)
                board.Overlay.DrawScry(screen, scry, pointer);

            if (!battle.IsFinished)
            {
                bool choosing = MenuOpen || manager.Offer != null || dream != null || Advancement != null || Carousel != null || Scrying;
                board.Overlay.DrawTurn(screen, pointer, hud, manager.Turns, battle.LocalTurn, choosing);
                if (!choosing && !IsDragging && !manager.AnimatingAttack && !manager.Mode.HasValue && !IsInspecting)
                    board.Overlay.DrawTurnBanner(screen, battle, manager.Turns, terms);
            }
        }
        finally
        {
            GUI.matrix = matrix;
        }
    }

    private void ShowHand()
    {
        var player = battle.Player(battle.ViewerId);
        canPlayHand = false;
        hud.sampleTitle.text = Text("test.hand") + $"   {player.Hand.Count} / {player.HandLimit}";
        hud.sampleTitle.color = player.Hand.Count == player.HandLimit ? Coral : Paper;
        hud.handEmpty.gameObject.SetActive(player.Hand.Count == 0 && !MenuOpen);
        hud.handEmpty.text = Text(player.DeckCount == 0 ? "test.noCards" : "test.emptyHand");
        for (int i = 0; i < hud.samples.Length; i++)
        {
            var slot = hud.samples[i];
            bool visible = i < player.Hand.Count;
            slot.gameObject.SetActive(visible);
            playable[i] = false;
            if (!visible)
            {
                slot.Show("", null);
                continue;
            }

            var copy = player.Hand[i];
            // 保留控件的可读数据，画面仅由手牌预览绘制一次。
            slot.title.enabled = false;
            if (slot.subtitle)
                slot.subtitle.enabled = false;
            playable[i] = !battle.IsFinished && manager.PreviewHand(copy) == FailureReason.None;
            canPlayHand |= playable[i];
            slot.Show(Text("test." + copy.Card.CardId), null, false, terms.Cost(copy.Card.BaseCost), draggable: playable[i]);
        }
    }

    private void RefreshHeroResources(int id)
    {
        var player = battle.Player(id);
        var hero = battle.Hero(id);
        var panel = hud.players[id];
        panel.heroLabel.text = terms.UnitName(hero);
        panel.Digestion = new PlayerHud.Resource(Text("test.digestionProgress"), hero.Digestion, hero.DigestionLimit);
        panel.Gold = new PlayerHud.Resource(Text("test.gold"), player.Gold, player.MaxGold);
        // Gold 已包含本回合可用的临时金镑，待入账的只在角标上提示。
        bool pending = player.PendingGold > 0;
        int bonus = pending ? player.PendingGold : player.TemporaryGold;
        panel.GoldBonus = bonus > 0
            ? ("+" + bonus, Text(pending ? "test.pendingGold" : "test.bonusGold") + " " + bonus, pending)
            : default;
        panel.Spirit = new PlayerHud.Resource(Text("test.spirit"), player.Spirituality, player.MaxSpirituality);
        panel.gold.text = panel.Gold.Name + "   " + panel.Gold.Value;
        panel.spirit.text = panel.Spirit.Name + "   " + panel.Spirit.Value;
    }

    private void Refresh()
    {
        CloseInspection();
        if (manager.ResolvingDivination)
        {
            SuspendInteraction();
            return;
        }
        // 行动、换边和语言改变后重新取值，避免沿用旧单位或上一回合的状态。
        ClearTooltip();
        revision = manager.Revision;
        terms.ViewerId = battle.ViewerId;
        board.Overlay.RevelationLabel = Text("test.revelation");
        PrepareGoldTargets();
        bool finished = battle.IsFinished;
        if (!finished)
            reviewing = false;
        hud.title.text = Text("test.title");
        hud.turn.text = Text("test.turn") + "  " + battle.TurnNumber.ToString("00") +
            (finished ? "" : "    " + terms.OwnerName(battle.CurrentPlayer));
        for (int id = 0; id < hud.players.Length; id++)
        {
            var panel = hud.players[id];
            var player = battle.Player(id);
            panel.playerName.text = Text(CombatText.TagKey(id, battle.ViewerId));
            var hero = battle.Hero(id);
            RefreshHeroResources(id);
            panel.heroHealth.text = $"{hero.CurrentHealth} / {hero.MaxHealth}";
            panel.heroHealth.color = BoardView.HealthColor(hero);
            panel.heroArmor.text = hero.CurrentArmor > 0 ? Text("board.armor") + " " + hero.CurrentArmor : "";
            float fraction = hero.MaxHealth > 0 ? Mathf.Clamp01((float)hero.CurrentHealth / hero.MaxHealth) : 0;
            panel.heroBar.rectTransform.anchorMax = new Vector2(fraction, 1);
            panel.handLabel.text = Text("test.hand") + "   " + player.Hand.Count;
            panel.handLabel.color = player.Hand.Count >= player.HandLimit ? Coral : Paper;
            panel.deckLabel.text = Text("test.deck") + "   " + player.DeckCount;
            panel.deckLabel.color = player.DeckCount == 0 ? Coral : Muted;
        }

        var activeHero = battle.Hero(battle.ViewerId);
        board.Overlay.AdvanceLabel = finished || !battle.LocalTurn ? null : AdvancementPanel.Badge(battle, terms);
        board.Overlay.ScryReady = battle.LocalTurn && activeHero.HasScryLeft && activeHero.Card.Abilities.Any(a =>
            a.IsScry && battle.PreviewAbility(activeHero, a) == FailureReason.None);

        hud.menu.Show(MenuOpen ? "×" : "≡", () => SetMenuOpen(!MenuOpen));
        hud.language.Show(scenes.English ? "简体中文" : "English", () => MenuAction(() => SetLanguage(!scenes.English)));
        var flow = manager.Flow;
        if (flow?.Online == true)
        {
            var room = flow.Room;
            bool here = room.Online[1 - room.Seat];
            string caption = !finished ? "投降" : !here ? "对手离线" :
                room.Ready[room.Seat] ? "等待对手" : room.Ready[1 - room.Seat] ? "接受再战" : "再来一局";
            hud.reset.Show(caption, finished ? flow.CanReady ? flow.Restart : null :
                () => MenuAction(flow.ConfirmExit), finished && flow.CanReady);
        }
        else
            hud.reset.Show(Text(finished ? "test.restart" : "test.reset"), () => MenuAction(manager.ResetTest), finished);
        hud.quit.Show(Text("test.quit"), QuitGame);
        bool canEnd = !finished && battle.LocalTurn && battle.OpeningPlayer < 0 && !battle.HasPendingScry && !PickingGold && manager.Offer == null;
        hud.endTurn.Show(battle.LocalTurn ? Text("test.next") : Text("test.enemyTurn"),
            canEnd ? manager.NextTurn : null);
        hud.mapName.text = Text(scenes.Current.mapKey);
        hud.switchMap.Show(Text("test.switchMap"), () => MenuAction(() => scenes.SwitchMap()));
        hud.reloadUI.Show(Text("test.reloadUI"), () => MenuAction(() => scenes.ReloadUI()));
        LayoutControls();
        ShowHand();
        hud.rebind.Show(Text("test.rebind"), () => MenuAction(() => board.Rebind(battle.Board)));
        hud.skip.Show(Text("test.skip"), () => MenuAction(board.ClearFeedback));
        hud.cancel.Show(Text("test.cancel") + "    Esc", finished ? null : manager.CancelSelection);
        hud.review.Show(Text(reviewing ? "test.result" : "test.review"), ToggleReview);
        failureUntil = manager.Failure == FailureReason.None ? 0 : Time.unscaledTimeAsDouble + 1.5;
        if (lastJournalCount != manager.Journal.Count)
        {
            lastJournalCount = manager.Journal.Count;
            JournalOffset = 0;
        }
        ShowSelection();
        ShowLog();
        ShowLayers();
        SyncOpening();
    }

    private string ResultDetail()
    {
        if (battle.WinnerId < 0 || battle.Hero(1 - battle.WinnerId).IsDead)
            return terms.ResultReason(battle.WinnerId);
        return string.Format(Text("test.conceded"), terms.OwnerName(1 - battle.WinnerId));
    }

    private void ToggleReview()
    {
        if (!battle.IsFinished)
            return;

        reviewing = !reviewing;
        Refresh();
    }

    private string UnitHint(UnitState unit)
    {
        if (battle.IsFinished)
            return Text("test.finished");
        if (!battle.LocalTurn || unit.OwnerId != battle.CurrentPlayer)
            return Text("test.wait");
        if (unit.IsSleeping)
            return Text("test.sleep");
        if (unit.IsHero && unit.DigestionComplete && unit.Definition.Advancement != null)
            return board.Overlay.AdvanceLabel;
        if (unit.IsHero && !unit.IsOffBoard && unit.AttacksLeft > 0 &&
            unit.Card.Abilities.Any(a => !a.IsScry && a.Trigger == AbilityTrigger.Activate))
            return Text("test.openSkills");
        if (unit.Turn.ScryUsed && (unit.IsOffBoard || unit.HasActionsLeft))
            return Text("fail.ScryUsed");
        if (unit.HasScryLeft && !manager.InspectingUnit && !manager.Mode.HasValue)
        {
            var reasons = unit.Card.Abilities.Where(a => a.IsScry && unit.ScryCooldown(a.EntryId) == 0)
                .Select(a => battle.PreviewAbility(unit, a)).ToArray();
            return reasons.Contains(FailureReason.None) ? Text("test.scryOpen") : Text("fail." + reasons[0]);
        }
        if (unit.IsOffBoard && !unit.Turn.HasActed)
            return Text("board.reserve");
        // 共鸣的发动机会独立于移动和普攻。即使两项都已用完，也要给出右键入口或实际的阻挡原因。
        if (unit.HasChargeActionLeft)
        {
            if (manager.Mode.HasValue && manager.Mode != ActionKind.Move)
                return Text("test.normal");
            var reason = FailureReason.None;
            foreach (var entry in unit.Card.Abilities)
            {
                if (entry.ChargeCost == 0 || !unit.HasUsesLeft(entry))
                    continue;
                reason = battle.PreviewAbility(unit, entry);
                if (reason == FailureReason.None)
                    return Text(manager.InspectingUnit ? "test.rightSkill" : "test.openSkills");
            }
            if (!unit.HasMovementLeft && unit.AttacksLeft == 0 && reason != FailureReason.None)
                return Text("fail." + reason);
        }
        if (!unit.HasActionsLeft)
            return Text("test.exhausted");
        if (unit.AttacksLeft == 0)
            return Text("test.canMove");
        if (!unit.HasMovementLeft)
            return Text("test.canAttack");
        if (!manager.InspectingUnit && !manager.Mode.HasValue &&
            unit.Card.Abilities.Any(a => a.Trigger == AbilityTrigger.Activate && a.ChargeCost == 0))
            return Text("test.openSkills");
        return Text("test.normal");
    }

    private string Instruction()
    {
        var mode = manager.Mode;

        if (!mode.HasValue && manager.Selected?.IsOffBoard == true)
            return Text("test.reserveHero");
        if (manager.Selected != null && !manager.Selected.HasActionsLeft && (!mode.HasValue || mode == ActionKind.Move))
            return Text("test.exhausted");
        if (!mode.HasValue)
            return Text(manager.Selected != null && canPlayHand ? "test.choose" : "test.select");
        // 没有可移动的格子或普攻目标时，仍可能从当前位置施法。
        if (mode == ActionKind.Move && manager.Legal.Count == 0 &&
            manager.Selected.Card.Abilities.Any(entry => entry.Trigger == AbilityTrigger.Activate &&
                manager.PreviewAbility(entry) == FailureReason.None))
            return Text("test.rightSkill");
        if (manager.Legal.Count == 0)
            return Text("test.noneLegal");
        if (mode == ActionKind.Move)
        {
            if (!manager.Legal.Contains(hover))
                return Text(IsDragging ? "test.dropCancel" : "test.orderUnit");
            if (battle.Board.TargetAt(hover) == null)
                return Text(IsDragging ? "test.dropMove" : "test.clickMove");
            return Text(IsDragging ? "test.dropAttack" : "test.clickAttack");
        }
        return Text("test.select");
    }

    private string DragHint(CardDefinition card)
    {
        if (card is UnitDefinition)
            return "test.deployment";
        if (card.TargetsCell)
            return "test.dragCell";
        if (card.RequiresCaster && !card.UsesHeroCaster)
            return "test.pickCaster";
        if (card.IsAutomaticEvent)
            return "test.castArea";
        return card.PlayTargets[0] == AbilityTargetType.Ally ? "test.dragAlly" : "test.dragEnemy";
    }

    private void ShowHandSelection(FailureReason reason)
    {
        var card = manager.Playing;
        if (manager.PickingSpellTarget)
        {
            string caster = manager.SpellCaster == null ? "" :
                Text("test." + manager.SpellCaster.Card.CardId) + " #" + manager.SpellCaster.Id;
            if (manager.PickingSecondAlly)
                ShowTargets(reason, OmenTargets, "");
            else
                ShowTargets(reason, card.PlayTargets, caster);
            return;
        }

        bool legal = manager.Legal.Contains(hover);
        string hint = DragHint(card);
        if (card.TargetsCell)
        {
            var fire = card.FireEffect;
            hud.instruction.color = legal ? Jade : Muted;
            hud.instruction.text = Text(legal ? "test.dropCell" : hint);
            hud.detail.text = legal ? string.Format(Text("test.fireArea"),
                BoardState.Area(hover, fire.Radius).Count(), fire.Amount, fire.Duration) : Text("test.dropCancel");
            return;
        }
        if (legal)
        {
            if (manager.SelectingCaster)
                hint = card.PlayTargets.Count == 0 ? "test.dropCasterNow" : "test.dropCaster";
            else if (card is UnitDefinition)
                hint = "test.dropUnit";
            else
                hint = card.PlayTargets.Count > 1 ? "test.dropNext" : "test.dropSpell";
        }
        else if (reason != FailureReason.None)
            hint = "fail." + reason;
        else if (hover >= 0)
            hint = "test.dropCancel";

        // 拖动中只提示松手结果、落点或目标，卡牌资料留在悬停提示里。
        string detail = "";
        if (!legal && hover >= 0 && hint != "test.dropCancel")
            detail = Text("test.dropCancel");
        else if (legal && card is UnitDefinition)
            detail = terms.TargetLocation(hover);
        else if (legal && card.IsAutomaticEvent && !card.Abilities.Any(a => a.Targets.Contains(AbilityTargetType.FirstAlly)))
            detail = terms.CardDescription(card) ?? string.Join(" · ", card.Abilities.Select(terms.Effects));
        else if (legal)
        {
            var recipient = card.IsAutomaticEvent ? battle.FirstAlly(battle.CurrentPlayer) : battle.Board.TargetAt(hover);
            if (recipient != null)
                detail = Text("test." + recipient.Card.CardId) + " #" + recipient.Id;
        }
        hud.instruction.color = legal ? Jade : hover >= 0 ? Coral : Muted;
        hud.instruction.text = Text(hint);
        hud.detail.text = detail;
    }

    private static readonly AbilityTargetType[] OmenTargets = { AbilityTargetType.Ally, AbilityTargetType.Ally };

    // 主动能力与手牌魔法复用多选顺序。施法者单独标注，不占用槽号。
    private void ShowTargets(FailureReason reason, IReadOnlyList<AbilityTargetType> slots, string detail)
    {
        int next = manager.ChoiceCount;
        string targetType = Text(slots[next] switch
        {
            AbilityTargetType.Ally => "test.ally",
            AbilityTargetType.EnemyCharacter => "test.chooseEnemyCharacter",
            _ => "test.enemy"
        });
        string hint = next + 1 == slots.Count ? "test.castLast" : "test.castNext";
        if (reason != FailureReason.None)
            hint = "fail." + reason;
        else if (manager.Legal.Count == 0)
            hint = "test.noneLegal";
        hud.instruction.text = manager.PickingSecondAlly
            ? Text("test.omenPickOther") + "\n" + Text(hint)
            : $"{next + 1} / {slots.Count}   {targetType}\n" + Text(hint);

        // 槽号与棋盘上的数字一致。末尾一格仅展示悬停预览，不写入已选目标。
        int first = Math.Max(0, next - 3);
        if (first > 0)
            detail += "   …";
        for (int index = first; index <= next; index++)
        {
            int cell = index < next ? manager.TargetCells[index] : hover;
            var unit = index < next || manager.Legal.Contains(cell) ? battle.Board.TargetAt(cell) : null;
            detail += (index == first ? "   " : "  →  ") + $"[{index + 1}] ";
            if (unit != null && BoardState.IsReserve(cell))
                detail += terms.TargetLocation(cell);
            else if (unit == null)
                detail += "…";
            else
                detail += (slots.Count <= 2 ? Text("test." + unit.Card.CardId) + " " : "") + "#" + unit.Id;
        }
        hud.detail.text = detail;
    }

    private void ShowSelection()
    {
        if (battle.IsFinished)
        {
            hud.instruction.color = battle.WinnerId < 0 ? Paper : board.Overlay.TeamColor(battle.WinnerId);
            hud.instruction.text = terms.Result(battle.WinnerId);
            hud.detail.text = ResultDetail();
            return;
        }
        if (manager.PlannedPath is { } plan)
        {
            bool valid = manager.PathError == FailureReason.None;
            hud.instruction.color = valid ? Jade : Coral;
            hud.instruction.text = valid ? Text(plan.Length > 0 ? "test.confirmPath" : "test.planPath") :
                Text("fail." + manager.PathError);
            hud.detail.text = plan.Length == 0 ? Text("test.undoPath") :
                string.Join(" → ", plan.Select(CombatText.Location));
            return;
        }
        if (InspectingHand)
            return;

        var reason = manager.Preview(hover, out var path, out var blocker);
        hud.instruction.color = reason == FailureReason.None ? Jade : Coral;
        if (overPortrait || manager.Mode == ActionKind.Return)
        {
            ShowHeroEntry(reason);
            return;
        }
        if (withdrawing && BoardState.ReserveOwner(hover) == battle.CurrentPlayer)
        {
            hud.instruction.text = Text("test.dropWithdraw");
            hud.detail.text = Text("test.heroCost");
            return;
        }
        if (manager.Mode == ActionKind.Play)
        {
            ShowHandSelection(reason);
            return;
        }
        if (manager.Mode == ActionKind.Activate)
        {
            var ability = manager.Ability;
            var title = terms.AbilityName(ability);
            if (ability.ChargeCost > 0)
                title += $"  {manager.Selected.Charges} → {manager.Selected.Charges - ability.ChargeCost}";
            ShowTargets(reason, CombatManager.ManualSlots(ability).ToArray(), title);
            return;
        }

        hud.instruction.text = reason == FailureReason.None ? Instruction() : Text("fail." + reason);
        if (reason == FailureReason.Stealthed && battle.Board.TargetAt(hover) is { IsStealthed: true } hidden)
        {
            hud.detail.text = terms.UnitName(hidden) + "   " + terms.StealthTime(hidden.StealthTurns);
            return;
        }
        if (reason == FailureReason.Taunted && battle.Board.At(blocker) is { } protector)
        {
            hud.detail.text = terms.UnitName(protector) + "  #" + protector.Id + "   " + CombatText.Location(blocker);
            return;
        }
        var mode = manager.Mode;
        if (!mode.HasValue && !manager.InspectingUnit && reason != FailureReason.None)
        {
            hud.detail.text = "";
            return;
        }
        string detail = Text("test.turnTip");
        if (!mode.HasValue && manager.Selected?.OwnerId == battle.CurrentPlayer && !manager.Selected.IsOffBoard &&
            reason == FailureReason.None)
        {
            hud.instruction.text = Text(manager.Selected.HasActionsLeft ?
                manager.Selected.Card.Abilities.Any(a => a.Trigger == AbilityTrigger.Activate) ?
                    "test.rightSkill" : "test.orderUnit" : "test.exhausted");
            hud.detail.text = manager.Selected.IsHero && manager.PreviewHeroSwitch() == FailureReason.None
                ? Text("test.dragWithdraw") : "";
            return;
        }
        if (!mode.HasValue && manager.Selected != null)
        {
            detail = Text(battle.Hero(battle.CurrentPlayer).IsOffBoard ? "test.dragHero" : "test.heroGoal");
            if (manager.Selected.IsOffBoard)
                detail = manager.Selected.OwnerId == battle.CurrentPlayer ? Text("test.dragHero") : Text("test.heroRule");
        }
        if (mode == ActionKind.Move)
        {
            var unit = manager.Selected;
            detail = withdrawing ? Text("test.dragWithdraw") : unit.HasMovementLeft ? Text("test.planPath") :
                Text("test.moves") + "  " + unit.MovesLeft + "     " + Text("test.attacks") + "  " + unit.AttacksLeft;
            if (manager.Legal.Contains(hover))
            {
                bool attack = battle.Board.TargetAt(hover) != null;
                string route = path == null || path.Length == 0 ? "" : string.Join(" → ", path.Select(CombatText.Location));
                detail = attack ? (route.Length > 0 ? route + "  →  " : "") +
                    Text("test.melee") + "  " + (BoardState.IsReserve(hover) ? terms.TargetLocation(hover) :
                        "#" + battle.Board.TargetAt(hover).Id) : Text("test.move") + "   " + route;
            }
        }
        if (hover >= 0 && mode != ActionKind.Move && !BoardState.IsReserve(hover))
            detail += "   " + Text("test.cursor") + " " + terms.TargetLocation(hover);
        var hero = battle.Hero(battle.CurrentPlayer);
        if (!mode.HasValue && (manager.Selected == null || manager.Selected == hero) && hero.IsOffBoard &&
            hero.ReturnCell < 0 && manager.PreviewHeroSwitch(hero) == FailureReason.None)
        {
            hud.instruction.text = Text(canPlayHand ? "test.playOrEnter" : "test.dragHero");
            detail = Text(canPlayHand ? "test.zoom" : "test.heroCost");
        }
        int nextFatigue = battle.Player(battle.ViewerId).NextFatigue;
        if (!mode.HasValue && nextFatigue > 0)
            detail = Text("test.nextFatigue") + "  " + nextFatigue;
        hud.detail.text = detail;
    }

    private void ShowLog()
    {
        hud.logTitle.text = Text("test.log");
        hud.execution.text = "Nº  " + battle.ExecutionId.ToString("000");
        var history = manager.History;
        int first = Math.Max(0, history.Count - hud.logs.Length);
        for (int i = 0; i < hud.logs.Length; i++)
        {
            var label = hud.logs[i];
            if (i + first >= history.Count)
            {
                label.text = "";
                continue;
            }

            var item = history[i + first];
            bool ok = item.error == FailureReason.None;
            label.text = ok ? terms.Describe(battle, item.fact) : Text("fail." + item.error);
            bool warning = !ok || item.fact.Kind == BattleEventType.Fatigue || item.fact.Kind == BattleEventType.HandFull;
            label.color = warning ? Coral : i + first == history.Count - 1 ? Paper : Muted;
        }
    }
}
