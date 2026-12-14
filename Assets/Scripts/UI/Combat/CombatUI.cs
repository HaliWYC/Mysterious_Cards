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
    private double showTooltipAt;
    private UnitTooltip tooltip;
    internal UnitState TooltipUnit => tooltip?.Unit;
    internal Rect TooltipBounds => tooltip?.Bounds ?? default;
    private int[] pathPreview;
    private int blockerPreview;
    private UnitState previewUnit;
    private HandCard HeldCard => IsDragging && pressedCard != null && manager.PlayingCopy == pressedCard ? pressedCard : null;
    private int handHover = -1;
    internal int HandHover => handHover;
    internal float HandLift { get; private set; }
    private bool canPlayHand;
    private bool[] playable;
    private Rect screen;
    private Vector2 pointer;
    internal int OpponentHandCount => battle.Player(1 - battle.CurrentPlayer).Hand.Count;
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
    internal bool ShowingResult => manager && battle.IsFinished && !reviewing;
    internal bool IsDragging { get; private set; }
    private bool InspectingHand => handHover >= 0 && handHover < manager.Hand.Count && !IsDragging &&
        (!manager.Mode.HasValue || manager.Mode == ActionKind.Move);
    internal bool IsInspecting => !MenuOpen && !IsDragging && Keyboard.current?.shiftKey.isPressed == true &&
        BoardState.IsTarget(hover) && manager && board?.BoundAt(hover) != null;

    internal void Bind(TransitionManager owner)
    {
        scenes = owner;
        manager = scenes.Combat;
        playable = new bool[hud.samples.Length];
        hud.debugPanel.gameObject.SetActive(false);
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
            ReleasePointer();
        GetComponent<CanvasGroup>().interactable = enabled;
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
        CloseAbilities();
        pendingDirection = default;
        if (manager)
            manager.ClearPath();
        if (withdrawing && manager)
            manager.EndWithdrawal();
        withdrawing = false;
        if (cancelDrag && portraitPress && manager && manager.Mode == ActionKind.Return)
            manager.Cancel();
        portraitPress = false;
        if (cancelDrag && pressedCard != null && IsDragging && manager && manager.PlayingCopy == pressedCard)
            manager.Cancel();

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
        if (font)
            Destroy(font);
    }

    private void SetLanguage(bool english)
    {
        scenes.English = english;
        terms = new CombatText(english, tables, manager.Cards);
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
        Position(hud.endTurn, screen.xMax - 88, screen.center.y);
        Position(hud.review, screen.xMax - 117, 570);
        Position(hud.reset, MenuOpen ? 935 : screen.xMax - 117, MenuOpen ? 692 : 624);
        ((RectTransform)hud.reset.transform).sizeDelta = MenuOpen ? new Vector2(202, 52) : new Vector2(170, 43);
        Position(hud.commands, screen.xMin + 130, 398);
        Position(hud.targeting, screen.xMin + 130, 701);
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
        if (MenuOpen == open)
            return;

        ReleasePointer();
        hover = handHover = -1;
        hud.debugPanel.gameObject.SetActive(open);
        board.SetUnitsVisible(!open);
        Refresh();
    }

    private void MenuAction(Action action)
    {
        SetMenuOpen(false);
        action();
    }

    private void ShowLayers()
    {
        bool focused = manager.InspectingUnit && manager.Selected != null;
        // 原面板仅保留手牌说明。棋盘上的角色详情交给悬停提示。
        hud.commands.gameObject.SetActive(!MenuOpen && !ShowingResult && !IsInspecting && manager.Playing != null);
        hud.targeting.gameObject.SetActive(!MenuOpen && !battle.IsFinished && !IsInspecting && !InspectingHand &&
            (focused || manager.Mode.HasValue || handHover >= 0 || overPortrait));
        hud.cancel.gameObject.SetActive(!battle.IsFinished && (focused || manager.Mode.HasValue));
        hud.review.gameObject.SetActive(!MenuOpen && battle.IsFinished);
        hud.reset.gameObject.SetActive(MenuOpen || battle.IsFinished);
        hud.endTurn.gameObject.SetActive(!MenuOpen && !battle.IsFinished);
    }

    private void LateUpdate()
    {
        if (!scenes || scenes.IsBusy || board == null)
        {
            ClearTooltip();
            return;
        }

        Layout();
        bool lastPortrait = overPortrait;
        overPortrait = false;
        int last = hover;
        int lastHand = handHover;
        bool dragging = IsDragging;
        hover = handHover = -1;
        var device = Pointer.current;
        bool escape = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
        bool back = escape || Mouse.current?.rightButton.wasPressedThisFrame == true;
        if (MenuOpen)
        {
            if (back)
                SetMenuOpen(false);
            return;
        }
        if (Carousel != null)
        {
            if (back || device == null || revision != manager.Revision)
            {
                CloseAbilities();
                if (back)
                    manager.CancelSelection();
            }
            else
                UpdateCarousel(device);
            if (Carousel != null)
                return;
        }
        else if (ShowingResult)
            ReleasePointer();
        else if (back)
        {
            // 右键只处理一层。已有选中、按压或目标时，即使鼠标就在施法者上也只取消。
            bool idle = !manager.InspectingUnit && !manager.Mode.HasValue && !IsDragging &&
                pressed < 0 && pressedCard == null && !portraitPress;
            ReleasePointer();
            if (!idle || escape)
                manager.CancelSelection();
            else if (device != null && !battle.IsFinished &&
                (!EventSystem.current || !EventSystem.current.IsPointerOverGameObject()))
            {
                var position = device.position.ReadValue();
                pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
                if (HandFan.Hit(screen, pointer, manager.Hand.Count, HandLift) < 0)
                    RightClickBoard(board.HitTest(pointer));
            }
        }
        else if (device == null)
            ReleasePointer();
        else
        {
            var position = device.position.ReadValue();
            var point = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
            overPortrait = !battle.IsFinished && battle.Hero(battle.CurrentPlayer).IsOffBoard &&
                (manager.Mode == null || manager.Mode == ActionKind.Move) && BoardOverlay.HeroPortrait(screen).Contains(point);
            if (JournalVisible && !IsDragging && BattleJournal.Bounds(screen).Contains(point))
                ScrollJournal();
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            // EventSystem 使用上一帧牌位。拖出首帧即穿过已收起的手牌，允许直接松到场外英雄。
            int hit = HandFan.Hit(screen, point, manager.Hand.Count, HandLift);
            if (hit >= 0)
                overUI = false;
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
                hover = board.HitTest(point, pressedCard?.Card.IsAutomaticEvent == true,
                    withdrawing ? battle.CurrentPlayer : -1);
            HandlePointer(device, point);
            if (device.press.wasPressedThisFrame)
            {
                pendingDirection = default;
                if (manager.PlannedPath != null)
                {
                    manager.ClearPath();
                    pressedRevision = manager.Revision;
                }
            }
            if (Carousel == null)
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
        if (Carousel != null)
            return;
        UpdateTooltip(device);

        // 先完成本帧输入。地砖、落点和屏幕路径共用同一次规则预览。
        if (manager.PlannedPath != null)
        {
            pathPreview = manager.PlannedPath;
            blockerPreview = -1;
        }
        else
            manager.Preview(hover, out pathPreview, out blockerPreview);
        previewUnit = manager.Mode == ActionKind.Play ? manager.SpellCaster :
            manager.InspectingUnit || manager.Mode.HasValue ? manager.Selected : null;
        board.Prepare(battle.IsFinished ? -1 : battle.CurrentPlayer, battle.Board.Position(previewUnit),
            manager.AutomaticEvent ? -1 : PreviewCell, manager.AutomaticEvent ? null : manager.Legal,
            manager.Chosen, blockerPreview, previewUnit, HeldCard, portraitPress && IsDragging);
    }

    private void ClearTooltip()
    {
        hoveredUnit = null;
        tooltip = null;
    }

    // 以同一单位连续悬停的时间计时。只读当前战区，不经过选择、技能或拖放指令。
    private void UpdateTooltip(Pointer device)
    {
        bool background = !Application.isFocused &&
            InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus;
        if (device == null || device.press.isPressed || IsDragging || IsInspecting || background || manager.PlannedPath is { Length: > 0 } ||
            !BoardState.Contains(hover))
        {
            ClearTooltip();
            return;
        }

        var unit = board.BoundAt(hover);
        if (unit == null || !board.ContainsCard(hover, pointer))
        {
            ClearTooltip();
            return;
        }

        if (hoveredUnit != unit)
        {
            tooltip = null;
            hoveredUnit = unit;
            showTooltipAt = Time.unscaledTimeAsDouble + TooltipDelay;
        }
        if (tooltip != null || Time.unscaledTimeAsDouble < showTooltipAt)
            return;

        tooltip = new UnitTooltip(unit, terms, UnitHint(unit));
        tooltip.Place(screen, board, hover, hud.commands.gameObject.activeSelf || hud.targeting.gameObject.activeSelf);
    }

    private void HandlePointer(Pointer device, Vector2 point)
    {
        if ((pressed >= 0 || pressedCard != null || portraitPress) && pressedRevision != manager.Revision)
            ReleasePointer();

        if (device.press.wasPressedThisFrame && overPortrait)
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
                unit?.OwnerId == battle.CurrentPlayer && !unit.IsSleeping && !unit.IsOffBoard;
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
            target != null && target.OwnerId != battle.CurrentPlayer;
        if (portraitPress || pressedCard != null || overUI || !BoardGeometry.Table.Contains(point) ||
            (!IsDragging && !skill && !attack) || move)
        {
            board.HideAim();
            return;
        }

        int source = battle.Board.Position(manager.SpellCaster ?? manager.Selected);
        bool valid = manager.Legal.Contains(hover);
        board.ShowAim(source, point, hover, valid, valid && target?.OwnerId == battle.CurrentPlayer);
    }

    // 世界空间牌面已由相机绘制。这里只叠加路径、悬浮信息和手牌等屏幕提示。
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !scenes || board == null || terms == null || scenes.IsBusy)
            return;

        var matrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one * scale);
        try
        {
            // 编辑器会跨脚本重载保留 IMGUI 字体缓存。只让它持有皮肤字体，
            // 避免 UI 卸载后缓存仍指向已销毁的动态中文字体。
            var overlayFont = Application.isEditor ? GUI.skin.font : font;
            if (!MenuOpen)
            {
                board.Draw(overlayFont, Text, battle.IsFinished ? -1 : battle.CurrentPlayer, battle.Board.Position(previewUnit),
                    manager.AutomaticEvent ? -1 : PreviewCell,
                    manager.AutomaticEvent ? null : manager.Legal, pathPreview, manager.Chosen, blockerPreview, manager.TargetCells, previewUnit);
                if (JournalVisible)
                    board.Overlay.DrawJournal(screen, manager.Journal, terms, JournalOffset, JournalHover);
                if (ShowingResult)
                {
                    board.DrawOutcome(battle.WinnerId, terms.Result(battle.WinnerId), terms.ResultReason(battle.WinnerId),
                        Text("test.turn") + "  " + battle.TurnNumber.ToString("00"));
                    for (int id = 0; id < 2; id++)
                        board.DrawInspection(new Rect(258 + id * 736, 292, 188, 284), battle.Hero(id), Text);
                }
                else if (IsInspecting)
                    board.DrawInspection(new Rect(screen.xMin + 16, 235, 228, 360), board.BoundAt(hover), Text);

                string blocked = InspectingHand && !playable[handHover] ? hud.detail.text : null;
                var held = HeldCard;
                board.Overlay.DrawHands(screen, manager.Hand, OpponentHandCount, handHover,
                    held?.Id ?? (portraitPress && IsDragging ? 0 : -1), HandLift, playable, hud.cardBack, Text, blocked);
                if (held != null)
                    board.DrawDeployment(held, dragPoint, hover, manager.Legal.Contains(hover));
                else if (portraitPress && IsDragging)
                    board.DrawHeroEntry(manager.Selected, dragPoint, hover);
                else if (tooltip != null)
                    board.Overlay.DrawTooltip(tooltip);
            }
            board.Overlay.DrawTable(screen, battle, hud, pointer, MenuOpen, scenes.English, overlayFont);
            if (Carousel != null)
                board.Overlay.DrawCarousel(screen, Carousel, pointer);
        }
        finally
        {
            GUI.matrix = matrix;
        }
    }

    private void ShowHand()
    {
        var player = battle.Player(battle.CurrentPlayer);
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

    private void Refresh()
    {
        // 行动、换边和语言改变后重新取值，避免沿用旧单位或上一回合的状态。
        ClearTooltip();
        revision = manager.Revision;
        bool finished = battle.IsFinished;
        if (!finished)
            reviewing = false;
        hud.title.text = Text("test.title");
        hud.turn.text = Text("test.turn") + "  " + battle.TurnNumber.ToString("00") +
            (finished ? "" : "    P" + (battle.CurrentPlayer + 1));
        for (int id = 0; id < hud.players.Length; id++)
        {
            var panel = hud.players[id];
            var player = battle.Player(id);
            panel.playerName.text = (!finished && id == battle.CurrentPlayer ? "> " : "") + "P" + (id + 1);
            var hero = battle.Hero(id);
            panel.heroLabel.text = Text(hero.IsOffBoard ? "board.reserve" : "test.hero");
            panel.heroHealth.text = $"{hero.CurrentHealth} / {hero.MaxHealth}";
            panel.heroHealth.color = BoardView.HealthColor(hero);
            panel.heroArmor.text = Text("board.armor") + " " + hero.CurrentArmor;
            float fraction = hero.MaxHealth > 0 ? Mathf.Clamp01((float)hero.CurrentHealth / hero.MaxHealth) : 0;
            panel.heroBar.rectTransform.anchorMax = new Vector2(fraction, 1);
            panel.gold.text = Text("test.gold") + $"   {player.Gold} / {player.MaxGold}";
            panel.spirit.text = Text("test.spirit") + $"   {player.Spirituality} / {player.MaxSpirituality}";
            panel.handLabel.text = Text("test.hand") + "   " + player.Hand.Count;
            panel.handLabel.color = player.Hand.Count >= player.HandLimit ? Coral : Paper;
            panel.deckLabel.text = Text("test.deck") + "   " + player.DeckCount;
            panel.deckLabel.color = player.DeckCount == 0 ? Coral : Muted;
        }

        hud.menu.Show(MenuOpen ? "×" : "≡", () => SetMenuOpen(!MenuOpen));
        hud.language.Show(scenes.English ? "简体中文" : "English", () => MenuAction(() => SetLanguage(!scenes.English)));
        hud.reset.Show(Text(finished ? "test.restart" : "test.reset"), () => MenuAction(manager.ResetTest), finished);
        hud.endTurn.Show(Text("test.next"), finished ? null : manager.NextTurn);
        hud.mapName.text = Text(scenes.Current.mapKey);
        hud.switchMap.Show(Text("test.switchMap"), () => MenuAction(() => scenes.SwitchMap()));
        hud.reloadUI.Show(Text("test.reloadUI"), () => MenuAction(() => scenes.ReloadUI()));
        LayoutControls();
        ShowHand();
        hud.rebind.Show(Text("test.rebind"), () => MenuAction(() => board.Rebind(battle.Board)));
        hud.skip.Show(Text("test.skip"), () => MenuAction(board.ClearFeedback));
        hud.cancel.Show(Text("test.cancel") + "    Esc", finished ? null : manager.CancelSelection);
        hud.review.Show(Text(reviewing ? "test.result" : "test.review"), ToggleReview);
        if (manager.Playing != null)
            ShowHandDetails(manager.Playing);
        if (lastJournalCount != manager.Journal.Count)
        {
            lastJournalCount = manager.Journal.Count;
            JournalOffset = 0;
        }
        ShowSelection();
        ShowLog();
        ShowLayers();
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
        if (unit.OwnerId != battle.CurrentPlayer)
            return Text("test.wait");
        if (unit.IsSleeping)
            return Text("test.sleep");
        if (unit.IsOffBoard && !unit.Turn.HasActed)
            return Text("board.reserve");
        if (!unit.HasActionsLeft)
            return Text("test.exhausted");
        if (unit.AttacksLeft == 0)
            return Text("test.canMove");
        if (!unit.HasMovementLeft)
            return Text("test.canAttack");
        if (!manager.InspectingUnit && !manager.Mode.HasValue &&
            unit.Card.Abilities.Any(a => a.Trigger == AbilityTrigger.Activate))
            return Text("test.openSkills");
        return Text("test.normal");
    }

    // 预览只读定义。在手牌结算前不创建单位，也不显示上次选中单位的操作按钮。
    private void ShowHandDetails(CardDefinition card)
    {
        hud.unitName.text = Text("test." + card.CardId);
        hud.unitMeta.color = Jade;
        hud.unitMeta.text = terms.Cost(card.BaseCost);
        hud.health.color = Paper;
        hud.health.text = hud.stats.text = hud.moves.text = hud.attacks.text = "";
        hud.range.text = hud.hint.text = "";
        hud.status.text = Text(DragHint(card));
        if (card is UnitDefinition unit)
        {
            hud.health.text = Text("test.hp") + "   " + unit.BaseMaxHealth;
            hud.stats.color = new Color32(234, 191, 120, 255);
            hud.stats.text = Text("board.attack") + $" {unit.BaseAttack}    " + Text("board.armor") + $" {unit.BaseArmor}";
            hud.moves.text = Text("test.moves") + "   " + unit.BaseMovesPerTurn;
            hud.attacks.text = Text("test.attacks") + "   " + unit.BaseAttacksPerTurn;
            hud.range.text = Text("test.steps") + " " + unit.BaseMovementRange + "   " + Text("test.range") + " " + unit.BaseAbilityRange;
            hud.hint.color = Muted;
            hud.hint.text = Text("test." + card.CardId + ".desc");
        }
        else
        {
            // 自动选取时显示实际受益人。多选时保留卡牌说明，避免把两个效果理解为同一目标。
            if (card.IsAutomaticEvent && card.Abilities.Any(a => a.Targets.Contains(AbilityTargetType.FirstAlly)) &&
                battle.FirstAlly(battle.CurrentPlayer) is UnitState first)
            {
                hud.health.text = Text("test.first");
                hud.stats.color = Jade;
                hud.stats.text = Text("test." + first.Card.CardId) + "  #" + first.Id;
            }
            if (card.RequiresCaster)
            {
                hud.health.text = Text("test.spellRange") + "   " + card.SpellRange;
                if (manager.SpellCaster != null)
                {
                    hud.stats.color = Jade;
                    hud.stats.text = Text("test." + manager.SpellCaster.Card.CardId) + "  #" + manager.SpellCaster.Id;
                }
            }
            if (manager.PickingSpellTarget || card.PlayTargets.Count > 1)
                hud.status.text = Text("test." + card.CardId + ".desc").Replace("\n", "  →  ");
        }
        // 手牌说明只读，能力选择不复用手牌或效果按钮。
        for (int i = 0; i < hud.entries.Length; i++)
        {
            var slot = hud.entries[i];
            slot.gameObject.SetActive(i < card.Abilities.Count);
            if (i >= card.Abilities.Count)
                continue;
            var entry = card.Abilities[i];
            string hint = entry.Trigger == AbilityTrigger.Activate ? terms.Cost(entry.Cost) : terms.Targets(entry);
            slot.Show(terms.AbilityName(entry) + "  " + hint, null, false, terms.Effects(entry));
        }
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
        if (mode == ActionKind.Move && manager.Legal.Count == 0 && manager.Selected.AttacksLeft > 0 &&
            manager.Selected.Card.Abilities.Any(entry => entry.Trigger == AbilityTrigger.Activate &&
                battle.Player(battle.CurrentPlayer).Check(entry.Cost) == FailureReason.None))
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
        if (card.RequiresCaster)
            return "test.pickCaster";
        if (card.IsAutomaticEvent)
            return "test.castArea";
        return card.PlayTargets[0] == AbilityTargetType.Ally ? "test.dragAlly" : "test.dragEnemy";
    }

    private void ShowHandSelection(FailureReason reason)
    {
        var card = manager.Playing;
        string caption = Text("test." + card.CardId);
        if (manager.PickingSpellTarget)
        {
            if (manager.SpellCaster != null)
                caption += "  #" + manager.SpellCaster.Id;
            ShowTargets(reason, card.PlayTargets, caption);
            return;
        }

        bool legal = manager.Legal.Contains(hover);
        string hint = DragHint(card);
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

        string detail = caption + "  ·  " + terms.Cost(card.BaseCost);
        if (manager.SelectingCaster)
            detail += "   " + Text("test.spellRange") + " " + card.SpellRange;
        else if (card is UnitDefinition)
            detail += "   " + (legal ? terms.TargetLocation(hover) : Text("test." + card.CardId + ".desc"));
        else if (legal && !manager.AutomaticEvent && battle.Board.TargetAt(hover) is UnitState recipient)
            detail += "   " + Text("test." + recipient.Card.CardId) + " #" + recipient.Id;

        if (!legal && hover >= 0 && hint != "test.dropCancel")
            detail = Text("test.dropCancel");
        hud.instruction.color = legal ? Jade : hover >= 0 ? Coral : Muted;
        hud.instruction.text = Text(hint);
        hud.detail.text = detail;
    }

    // 主动能力与手牌魔法复用多选顺序。施法者单独标注，不占用槽号。
    private void ShowTargets(FailureReason reason, IReadOnlyList<AbilityTargetType> slots, string detail)
    {
        int next = manager.ChoiceCount;
        string targetType = Text(slots[next] == AbilityTargetType.Ally ? "test.ally" : "test.enemy");
        string hint = next + 1 == slots.Count ? "test.castLast" : "test.castNext";
        if (reason != FailureReason.None)
            hint = "fail." + reason;
        else if (manager.Legal.Count == 0)
            hint = "test.noneLegal";
        hud.instruction.text = $"{next + 1} / {slots.Count}   {targetType}\n" + Text(hint);

        // 槽号与棋盘上的数字一致。末尾一格仅展示悬停预览，不写入已选目标。
        int first = Math.Max(0, next - 3);
        if (first > 0)
            detail += "   …";
        for (int index = first; index <= next; index++)
        {
            int cell = index < next ? manager.TargetCells[index] : hover;
            var unit = index < next || manager.Legal.Contains(cell) ? battle.Board.TargetAt(cell) : null;
            detail += (index == first ? "   " : "  →  ") + $"[{index + 1}] ";
            if (BoardState.IsReserve(cell))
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
            hud.instruction.color = battle.WinnerId == 0 ? Coral : battle.WinnerId == 1 ? Jade : Paper;
            hud.instruction.text = terms.Result(battle.WinnerId);
            hud.detail.text = terms.ResultReason(battle.WinnerId);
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
        {
            var copy = manager.Hand[handHover];
            var check = manager.PreviewHand(copy);
            hud.instruction.color = check == FailureReason.None ? Jade : Coral;
            hud.instruction.text = Text("test." + copy.Card.CardId) + "    " + terms.Cost(copy.Card.BaseCost);
            hud.detail.text = check == FailureReason.None ? Text(DragHint(copy.Card)) :
                Text(check == FailureReason.Occupied ? "test.deploymentFull" : "fail." + check);
            return;
        }

        var reason = manager.Preview(hover, out var path, out _);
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
            ShowTargets(reason, CombatManager.ManualSlots(manager.Ability).ToArray(), Text("test." + manager.Ability.EntryId));
            return;
        }

        hud.instruction.text = reason == FailureReason.None ? Instruction() : Text("fail." + reason);
        var mode = manager.Mode;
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
        if (!mode.HasValue && manager.Selected?.IsOffBoard == true && manager.Selected.OwnerId == battle.CurrentPlayer &&
            manager.Selected.ReturnCell < 0 && manager.PreviewHeroSwitch() == FailureReason.None)
        {
            hud.instruction.text = Text(canPlayHand ? "test.playOrEnter" : "test.dragHero");
            detail = Text(canPlayHand ? "test.zoom" : "test.heroCost");
        }
        int nextFatigue = battle.Player(battle.CurrentPlayer).NextFatigue;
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
