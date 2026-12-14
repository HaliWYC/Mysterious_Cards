using System.Linq;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

// 战场指令与手牌分开。选择层只持有本次点击的能力及预检结果，结算仍由 CombatManager 提交。
public partial class CombatUI
{
    private int clickRevision = -1;
    private Vector2Int pendingDirection;
    private double directionDeadline;
    private const double DiagonalDelay = 0.075;
    private int PreviewCell => manager.PlannedPath is { } path ? path.Length > 0 ? path[^1] : -1 : hover;

    private bool portraitPress;
    private bool overPortrait;
    private bool withdrawing;
    private int lastJournalCount;
    internal int JournalOffset { get; private set; }
    internal AbilityCarousel Carousel { get; private set; }
    private int abilityPress;
    private bool rotating;
    private bool JournalVisible => !ShowingResult && !IsInspecting && manager.Playing == null && !MenuOpen;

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
        hud.detail.text = Text("test.heroCost") + (first ? "" : "   " + CombatText.Location(hero.ReturnCell));
    }

    private void ClickBoard(int cell)
    {
        // 填目标槽时友军也可能是合法目标，必须先交给能力或手牌处理。
        if (manager.Mode == ActionKind.Move && manager.InspectingUnit && !battle.IsFinished &&
            battle.Board.TargetAt(cell)?.OwnerId != battle.CurrentPlayer)
        {
            manager.DropOnCell(cell);
            return;
        }
        bool selecting = manager.Mode == null || manager.Mode == ActionKind.Move;
        manager.SelectCell(cell);
        if (selecting && manager.Mode == ActionKind.Move)
            clickRevision = manager.Revision;
    }

    private void RightClickBoard(int cell)
    {
        var unit = battle.Board.TargetAt(cell);
        if (unit == null || unit.OwnerId != battle.CurrentPlayer || unit.IsOffBoard || battle.IsFinished)
            return;

        var entries = unit.Card.Abilities.Where(a => a.Trigger == AbilityTrigger.Activate).ToArray();
        if (entries.Length == 0)
            return;
        manager.SelectCell(cell, false);
        var reasons = entries.Select(manager.PreviewAbility).ToArray();
        if (entries.Length == 1)
        {
            if (reasons[0] == FailureReason.None)
                manager.StartAction(ActionKind.Activate, entries[0]);
            else
                manager.ReportUnavailable(reasons[0]);
            return;
        }

        Carousel = new AbilityCarousel(unit, entries, reasons, terms);
        abilityPress = AbilityCarousel.None;
        rotating = false;
        ClearTooltip();
        board.HideAim();
        board.Prepare(-1, -1, -1, null, null, -1, null, null);
        // 屏蔽原来的 UGUI 操作，避免同一次按压穿过能力卡触发战场按钮。
        var canvas = GetComponent<CanvasGroup>();
        canvas.interactable = false;
        canvas.alpha = 0;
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
        var canvas = GetComponent<CanvasGroup>();
        canvas.alpha = 1;
        canvas.interactable = scenes && !scenes.IsBusy;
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
            manager.StartAction(ActionKind.Activate, entry);
        }
    }
}
