using System.Linq;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Ability;
using UnityEngine;
using UnityEngine.InputSystem;

// 战场指令与手牌分开。选择层只持有本次点击的能力及预检结果，结算仍由 CombatManager 提交。
public partial class CombatUI
{
    private int clickRevision = -1;
    private Vector2Int pendingDirection;
    private double directionDeadline;
    private const double DiagonalDelay = 0.075;
    private int PreviewCell
    {
        get
        {
            if (manager.CellEvent && !manager.Legal.Contains(hover))
                return -1;
            if (manager.PlannedPath is { } path)
                return path.Length > 0 ? path[^1] : -1;
            // 受保护的单位与场外入口不显示白色焦点，原始悬停格留给守望关系高亮。
            return manager.Mode == ActionKind.Move &&
                manager.Preview(hover, out _, out _) is FailureReason.Taunted or FailureReason.Stealthed
                ? -1 : hover;
        }
    }

    internal AdvancementPanel Advancement { get; private set; }
    private AbilityCarousel opening;
    private DreamPanel dream;
    private int openingPress = AbilityCarousel.None;
    private bool potionPress;
    private bool portraitPress;
    private bool overPortrait;
    private bool withdrawing;
    private int lastJournalCount;
    internal int JournalOffset { get; private set; }
    internal AbilityCarousel Carousel { get; private set; }
    private int abilityPress;
    private int scryPress = ScryPanel.None;
    private ScryPanel scry;
    private bool Scrying => scry != null && battle.HasPendingScry;
    private bool rotating;
    private bool JournalVisible => !ShowingResult && !IsInspecting && !MenuOpen;

    // 在图标上悬停只改变说明层，不选中角色也不改变行动。翻页后同一行读取新的记录。
    internal int JournalHover => JournalVisible && !IsDragging && Carousel == null &&
        pressed < 0 && pressedCard == null && !portraitPress && Pointer.current != null
        ? BattleJournal.Hit(screen, pointer, manager.Journal.Count) : -1;

    private void ScrollJournal()
    {
        float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
        if (wheel != 0)
            JournalOffset = Mathf.Clamp(JournalOffset + (wheel > 0 ? -1 : 1), 0, manager.Journal.MaxOffset);
    }

    private bool HandlePotion(Pointer device, Vector2 point)
    {
        bool over = BoardOverlay.OverPotion(screen, point);
        if (!potionPress)
        {
            if (!over || !device.press.wasPressedThisFrame || board.Overlay.AdvanceLabel == null ||
                revision != manager.Revision || pressed >= 0 || portraitPress || pressedCard != null || IsDragging ||
                manager.Mode is ActionKind.Play or ActionKind.Activate)
                return false;
            potionPress = true;
            pressedRevision = revision;
            handPointer = device;
            ClearTooltip();
        }

        pointer = point;
        if (device != handPointer || pressedRevision != manager.Revision ||
            (!device.press.isPressed && !device.press.wasReleasedThisFrame))
        {
            ReleasePointer();
            return true;
        }
        if (!device.press.wasReleasedThisFrame)
            return true;

        ReleasePointer();
        if (over && !battle.IsFinished)
        {
            manager.CancelSelection();
            Refresh();
            Advancement = new AdvancementPanel(battle, terms);
            board.Overlay.FinishDraw();
            SetChoiceLayer(true);
        }
        return true;
    }

    private void CloseAdvancement()
    {
        Advancement = null;
        SetChoiceLayer(false);
    }

    private void UpdateAdvancement(Pointer device)
    {
        var position = device.position.ReadValue();
        pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
        int hit = Advancement.Hit(pointer);
        if (device.press.wasPressedThisFrame)
            Advancement.Press = hit;
        if (!device.press.wasReleasedThisFrame)
            return;
        int pressedItem = Advancement.Press;
        Advancement.Press = AdvancementPanel.None;
        if (hit != pressedItem)
            return;

        if (hit == AdvancementPanel.Cancel)
            CloseAdvancement();
        else if (hit == AdvancementPanel.Confirm)
        {
            var panel = Advancement;
            CloseAdvancement();
            if (panel.ShowRecipe)
                manager.SeekMaterials();
            else
                manager.AdvanceHero(panel.Step.Candidates[panel.Selected].EntryId);
        }
        else if (hit >= 0)
            Advancement.Selected = hit;
    }

    private void HandleHeroDrag(Pointer device, Vector2 point)
    {
        if (device != handPointer || (!device.press.isPressed && !device.press.wasReleasedThisFrame))
        {
            ReleasePointer();
            return;
        }

        dragPoint = point;
        if (!IsDragging && (point - pressPoint).sqrMagnitude >= DragThreshold * DragThreshold)
        {
            manager.BeginHeroEntry();
            IsDragging = manager.Mode == ActionKind.Return;
            pressedRevision = manager.Revision;
        }
        if (!device.press.wasReleasedThisFrame)
            return;

        if (IsDragging)
            manager.DropHero(hover);
        ReleasePointer();
    }

    private void ShowHeroEntry(FailureReason reason)
    {
        var hero = battle.Hero(battle.CurrentPlayer);
        if (hero.IsDreaming)
        {
            hud.instruction.color = Paper;
            hud.instruction.text = Text("test.dreamSleep");
            hud.detail.text = Text("test.waitForecast");
            return;
        }
        if (hero.AdvancingTurns > 0)
        {
            hud.instruction.color = Paper;
            hud.instruction.text = string.Format(Text("test.advancingTurns"), hero.AdvancingTurns);
            hud.detail.text = Text("test.restHero");
            return;
        }
        bool first = hero.ReturnCell < 0;
        var allowed = manager.PreviewHeroSwitch(hero);
        bool valid = IsDragging && manager.Legal.Contains(hover);
        string hint = valid ? "test.dropHero" : first ? "test.dragHero" : "test.dragReturn";
        if (allowed != FailureReason.None)
            hint = allowed == FailureReason.Occupied ? first ? "test.rowFull" : "test.returnBlocked" : "fail." + allowed;
        else if (IsDragging && !valid && hover >= 0 && first)
            hint = reason == FailureReason.WrongRow ? "test.backRow" :
                reason == FailureReason.None ? "test.dropCancel" : "fail." + reason;

        hud.instruction.color = allowed != FailureReason.None || IsDragging && !valid ? Coral : Jade;
        hud.instruction.text = Text(hint);
        hud.detail.text = !IsDragging && board.Overlay.ScryReady ? Text("test.scryOpen") :
            Text("test.heroCost") + (first ? "" : "   " + CombatText.Location(hero.ReturnCell));
    }

    private void ClickBoard(int cell)
    {
        var target = battle.Board.TargetAt(cell);
        // 填目标槽时友军也可能是合法目标，必须先交给能力或手牌处理。
        if (!battle.IsFinished && manager.InspectingUnit &&
            (manager.Mode == null || manager.Mode == ActionKind.Move) && target == manager.Selected)
        {
            manager.CancelSelection();
            return;
        }
        // 选定己方再点隐匿敌军，与拖到该敌军松手共用同一条非法目标提示。
        if (manager.Mode == ActionKind.Move && !battle.IsFinished &&
            (target == null || target.IsHostileTo(battle.CurrentPlayer)))
        {
            manager.DropOnCell(cell);
            return;
        }
        bool selecting = manager.Mode == null || manager.Mode == ActionKind.Move;
        manager.SelectCell(cell);
        if (selecting && manager.Mode == ActionKind.Move)
            clickRevision = manager.Revision;
    }

    private void SyncOpening()
    {
        int owner = battle.OpeningPlayer;
        openingPress = AbilityCarousel.None;
        if (owner < 0 || battle.FixedViewer.HasValue && owner != battle.ViewerId)
        {
            if (opening != null)
                SetChoiceLayer(false);
            opening = null;
            return;
        }
        var hero = battle.Hero(owner);
        if (opening?.SourceCard != hero.Card)
        {
            var side = battle.FixedViewer.HasValue ? terms.OwnerName(owner)
                : Text(owner == battle.CurrentPlayer ? "test.firstSeat" : "test.secondSeat");
            opening = new AbilityCarousel(hero, hero.Card.Abilities, new FailureReason[hero.Card.Abilities.Count], terms, side);
        }
        SetChoiceLayer(true);
    }

    private void UpdateOpening(Pointer device, bool back)
    {
        if (device == null || back)
        {
            openingPress = opening.Selected = AbilityCarousel.None;
            return;
        }
        var position = device.position.ReadValue();
        pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
        int hit = opening.Hit(pointer);
        if (device.press.wasPressedThisFrame)
            openingPress = hit;
        if (!device.press.wasReleasedThisFrame)
            return;
        int last = openingPress;
        openingPress = AbilityCarousel.None;
        if (hit != last)
            return;
        if (hit >= 0)
            opening.Selected = hit;
        else if (hit == AbilityCarousel.Close && opening.Selected >= 0)
        {
            manager.ChooseOpening(battle.OpeningPlayer, opening.Entry(opening.Selected).EntryId);
            Refresh();
        }
    }

    private void ChooseAbility(AbilityDefinition entry)
    {
        if (!entry.IsDream)
        {
            manager.StartAction(ActionKind.Activate, entry);
            return;
        }
        manager.CancelSelection();
        Refresh();
        dream = new DreamPanel(entry, terms);
        SetChoiceLayer(true);
    }

    private void CloseDream()
    {
        if (dream == null)
            return;
        dream = null;
        SetChoiceLayer(false);
    }

    private void UpdateDream(Pointer device, bool back)
    {
        if (back || device == null || revision != manager.Revision)
        {
            CloseDream();
            return;
        }
        var position = device.position.ReadValue();
        pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
        int hit = dream.Hit(pointer);
        if (device.press.wasPressedThisFrame)
            dream.Press = hit;
        if (!device.press.wasReleasedThisFrame)
            return;
        int last = dream.Press;
        dream.Press = -1;
        if (hit != last || hit == -1)
            return;
        var entry = dream.Entry;
        CloseDream();
        if (hit >= 0)
            manager.Predict(entry, BattleRules.PredictionTypes[hit]);
        Refresh();
    }

    private void RightClickBoard(int cell)
    {
        var unit = battle.Board.TargetAt(cell);
        if (unit == null || unit.IsIngredient || unit.AdvancingTurns > 0 || unit.OwnerId != battle.CurrentPlayer || battle.IsFinished)
            return;

        var entries = unit.Card.Abilities.Where(a => a.Trigger == AbilityTrigger.Activate &&
            (!unit.IsOffBoard || a.IsScry)).ToArray();
        if (entries.Length == 0)
            return;
        manager.SelectCell(cell, false);
        var reasons = entries.Select(manager.PreviewAbility).ToArray();
        if (entries.Length == 1)
        {
            if (reasons[0] == FailureReason.None)
                ChooseAbility(entries[0]);
            else
                manager.ReportUnavailable(reasons[0]);
            return;
        }

        Carousel = new AbilityCarousel(unit, entries, reasons, terms);
        abilityPress = AbilityCarousel.None;
        rotating = false;
        SetChoiceLayer(true);
    }

    private void SetChoiceLayer(bool open)
    {
        var canvas = GetComponent<CanvasGroup>();
        canvas.interactable = !open && scenes && !scenes.IsBusy;
        canvas.alpha = open ? 0 : 1;
        if (!open)
            return;

        ClearTooltip();
        board.HideAim();
        board.Prepare(-1, -1, -1, null, null, -1, null, null);
    }

    private void UpdateOffer(Pointer device, bool back)
    {
        var offer = manager.Offer;
        if (!back && device != null)
        {
            var position = device.position.ReadValue();
            pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
            int hit = offer.Hit(pointer);
            if (device.press.wasPressedThisFrame)
                offer.Press = hit;
            if (!device.press.wasReleasedThisFrame)
                return;
            int pressedOption = offer.Press;
            offer.Press = RevelationPanel.None;
            if (pressedOption != hit || hit == RevelationPanel.None)
                return;
            if (hit is RevelationPanel.Even or RevelationPanel.Odd)
            {
                offer.Action.Parity = hit;
                return;
            }
            if (hit != RevelationPanel.Cancel)
            {
                SetChoiceLayer(false);
                manager.CommitOffer(hit == RevelationPanel.Reveal);
                Refresh();
                if (battle.HasPendingScry && battle.LocalTurn)
                    OpenScry();
                return;
            }
        }
        manager.CancelSelection();
        SetChoiceLayer(false);
        Refresh();
    }

    private readonly System.Collections.Generic.HashSet<int> goldCells = new();
    private int goldPress = -1;
    private bool PickingGold => battle.LocalTurn && !battle.IsFinished && battle.HasPendingGoldTarget;

    // 选人期间复用战区的高亮和场外入口。合法性由同一条战斗指令预检。
    private void PrepareGoldTargets()
    {
        goldCells.Clear();
        goldPress = -1;
        if (!PickingGold)
            return;
        LowerHand();
        board.HideAim();
        for (int cell = 0; cell < BoardState.TargetCount; cell++)
        {
            var target = battle.Board.TargetAt(cell);
            if (target != null && battle.Preview(BattleAction.GoldTarget(battle.CurrentPlayer, target.Id)).Success)
                goldCells.Add(cell);
        }
    }

    private void UpdateGoldTarget(Pointer device)
    {
        if (revision != manager.Revision)
            Refresh();
        if (device != null)
        {
            var position = device.position.ReadValue();
            pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
            hover = board.HitTest(pointer);
            if (BoardOverlay.HeroPortrait(screen, false).Contains(pointer))
            {
                int enemy = 1 - battle.CurrentPlayer;
                var hero = battle.Hero(enemy);
                hover = hero.IsOffBoard ? BoardState.Reserve(enemy, BoardState.Columns / 2) : battle.Board.Position(hero);
            }
            if (!goldCells.Contains(hover))
                hover = -1;
            if (device.press.wasPressedThisFrame)
                goldPress = hover;
            if (device.press.wasReleasedThisFrame)
            {
                int previous = goldPress;
                goldPress = -1;
                if (hover >= 0 && hover == previous)
                {
                    manager.ChooseGoldTarget(battle.Board.TargetAt(hover).Id);
                    board.Prepare(-1, -1, -1, null, null, -1, null, null);
                    Refresh();
                    return;
                }
            }
        }
        board.Prepare(battle.CurrentPlayer, -1, hover, goldCells, null, -1, null, null, targeting: true);
    }

    // 亮牌时费用已支付。重载 UI 时从战局恢复题目或已提交的结果。
    private void OpenScry()
    {
        RefreshHeroResources(battle.CurrentPlayer);
        scry = new ScryPanel(battle, terms);
        scryPress = ScryPanel.None;
        board.Overlay.FinishDraw();
        SetChoiceLayer(true);
    }

    private void UpdateScry(Pointer device, bool back)
    {
        if (back)
        {
            scryPress = ScryPanel.None;
            if (scry.Ordering && scry.CanGoBack)
                scry.Order.RemoveAt(scry.Order.Count - 1);
            return;
        }
        if (device == null)
            return;

        var position = device.position.ReadValue();
        pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
        int hit = scry.Hit(pointer);
        if (device.press.wasPressedThisFrame)
            scryPress = hit;
        if (!device.press.wasReleasedThisFrame)
            return;
        int pressedIndex = scryPress;
        scryPress = ScryPanel.None;
        if (hit == ScryPanel.None || hit != pressedIndex)
            return;

        if (!scry.Choice.Correct.HasValue)
        {
            if (manager.GuessScry(hit))
            {
                if (!battle.HasPendingScry)
                {
                    scry = null;
                    SetChoiceLayer(false);
                    Refresh();
                    return;
                }
                RefreshHeroResources(battle.CurrentPlayer);
                scry = new ScryPanel(battle, terms);
            }
            return;
        }
        if (scry.Ordering && hit != ScryPanel.Accept)
        {
            if (hit == ScryPanel.Secondary)
                scry.Order.RemoveAt(scry.Order.Count - 1);
            else
                scry.Order.Add(hit);
            return;
        }

        bool seal = scry.Choice.ReadsHand && scry.Choice.Correct == true && hit == ScryPanel.Accept;
        if (manager.FinishScry(seal, scry.Order.ToArray()))
        {
            scry = null;
            if (manager.ResolvingDivination)
                SuspendInteraction();
            else
                SetChoiceLayer(false);
        }
    }

    // 给组合键留一个短窗口，松开或按空格时立即落定。按住同一个键不连续走格。
    private void UpdateKeyboardPath()
    {
        var keys = Keyboard.current;
        if (keys == null || !manager.InspectingUnit || manager.Mode != ActionKind.Move ||
            !manager.Selected.HasMovementLeft || revision != manager.Revision || battle.IsFinished ||
            !Application.isFocused && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus ||
            keys.ctrlKey.isPressed || keys.altKey.isPressed || keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed)
        {
            pendingDirection = default;
            return;
        }

        int Delta(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
        var step = new Vector2Int(Delta(keys.dKey.wasPressedThisFrame, keys.aKey.wasPressedThisFrame),
            Delta(keys.sKey.wasPressedThisFrame, keys.wKey.wasPressedThisFrame));
        var held = new Vector2Int(Delta(keys.dKey.isPressed, keys.aKey.isPressed),
            Delta(keys.sKey.isPressed, keys.wKey.isPressed));
        bool confirm = keys.spaceKey.wasPressedThisFrame;
        double now = Time.unscaledTimeAsDouble;
        void Add(Vector2Int direction)
        {
            int sign = board.ViewerId == 0 ? -1 : 1;
            manager.PlanStep(direction.y * sign, direction.x * sign);
        }

        if (pendingDirection != Vector2Int.zero)
        {
            bool overlap = Vector2.Dot(held, pendingDirection) > 0;
            if (overlap && now < directionDeadline && step == Vector2Int.zero && !confirm)
                return;
            if (overlap && now < directionDeadline && step != Vector2Int.zero &&
                Vector2.Dot(step, pendingDirection) == 0)
                step += pendingDirection;
            else
                Add(pendingDirection);
            pendingDirection = default;
        }
        if (step != Vector2Int.zero)
        {
            if (!confirm && step.sqrMagnitude == 1 && Vector2.Dot(held, step) > 0)
            {
                pendingDirection = step;
                directionDeadline = now + DiagonalDelay;
            }
            else
                Add(step);
        }
        if (confirm)
            manager.ConfirmPath();
    }

    private void CloseAbilities()
    {
        if (Carousel == null)
            return;
        Carousel = null;
        SetChoiceLayer(false);
    }

    private void UpdateCarousel(Pointer device)
    {
        var position = device.position.ReadValue();
        pointer = (new Vector2(position.x, Screen.height - position.y) - offset) / scale;
        var keys = Keyboard.current;
        float scroll = Mouse.current?.scroll.ReadValue().y ?? 0;
        if (scroll != 0 || keys?.leftArrowKey.wasPressedThisFrame == true || keys?.rightArrowKey.wasPressedThisFrame == true)
        {
            Carousel.Rotate(scroll > 0 || keys?.leftArrowKey.wasPressedThisFrame == true ? -1 : 1);
            abilityPress = AbilityCarousel.None;
        }

        if (device.press.wasPressedThisFrame)
        {
            pressPoint = pointer;
            abilityPress = Carousel.Hit(pointer);
            rotating = false;
        }
        if (device.press.isPressed && Carousel.Count > 3 && Mathf.Abs(pointer.x - pressPoint.x) >= 82)
        {
            Carousel.Rotate(pointer.x < pressPoint.x ? 1 : -1);
            pressPoint = pointer;
            rotating = true;
        }
        if (!device.press.wasReleasedThisFrame || rotating)
            return;

        int hit = Carousel.Hit(pointer);
        if (hit != abilityPress)
            return;
        if (hit == AbilityCarousel.Close)
        {
            CloseAbilities();
            manager.CancelSelection();
        }
        else if (hit == AbilityCarousel.Previous || hit == AbilityCarousel.Next)
            Carousel.Rotate(hit == AbilityCarousel.Next ? 1 : -1);
        else if (hit >= 0 && Carousel.Reason(hit) == FailureReason.None)
        {
            var entry = Carousel.Entry(hit);
            CloseAbilities();
            ChooseAbility(entry);
        }
    }
}
