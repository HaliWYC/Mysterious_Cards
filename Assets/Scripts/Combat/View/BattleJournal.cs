using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 一条记录只对应一次已提交的指令。菜单中的结算明细另存，换图和重载界面不影响本局日志。
    internal sealed class BattleJournal
    {
        internal const int Visible = 6;
        private const int RowHeight = 75;
        private const int Width = 52;
        private const int Height = 62;
        private readonly List<Entry> entries = new();

        internal int Count => entries.Count;
        internal int MaxOffset => Mathf.Max(0, Count - Visible);
        internal Entry this[int index] => entries[index];

        // 对齐左侧英雄头像。滚轮覆盖整列，只有图标本身会唤出提示。
        internal static Rect Bounds(Rect screen) =>
            new(screen.xMin + 57 - Width / 2, 158, Width, (Visible - 1) * RowHeight + Height);

        internal static Rect Icon(Rect screen, int row)
        {
            var column = Bounds(screen);
            return new Rect(column.x, column.y + row * RowHeight, Width, Height);
        }

        internal static int Hit(Rect screen, Vector2 point, int count)
        {
            var column = Bounds(screen);
            if (!column.Contains(point))
                return -1;
            int row = Mathf.FloorToInt((point.y - column.y) / RowHeight);
            return row < count && Icon(screen, row).Contains(point) ? row : -1;
        }

        internal sealed class Entry
        {
            internal readonly int Turn;
            internal readonly BattleEvent Fact;
            internal readonly CardState Source;
            internal readonly UnitState Caster;
            internal readonly UnitState[] Targets;

            internal Entry(BattleRules battle, BattleAction action, ActionResult result, BattleEvent fact)
            {
                Turn = battle.TurnNumber;
                Fact = fact;
                Source = battle.GetCard(fact.SourceId);
                if (fact.Kind == BattleEventType.Played)
                    Caster = battle.GetUnit(action.SourceId);

                // 保留手选顺序和同一角色的重复选取。自动选取时合并同一目标受到的多个效果。
                if (action.Targets is { Length: > 0 })
                    Targets = action.Targets.Select(battle.GetUnit).ToArray();
                else if (fact.Kind == BattleEventType.Activated || Source.Card is not UnitDefinition)
                    Targets = result.Events.Where(e => e.SourceId == fact.SourceId && e.TargetId > 0)
                        .Select(e => e.TargetId).Distinct().Select(battle.GetUnit).ToArray();
                else
                    Targets = System.Array.Empty<UnitState>();
            }
        }

        internal void Clear() => entries.Clear();

        internal void Record(BattleRules battle, BattleAction action, ActionResult result)
        {
            if (!result.Success)
                return;

            // 接敌时移动事件可能先于攻击，打出单位后也可能自动触发启封。
            foreach (var fact in result.Events)
            {
                if (fact.Kind != BattleEventType.Played && fact.Kind != BattleEventType.Melee &&
                    fact.Kind != BattleEventType.Activated)
                    continue;

                entries.Add(new Entry(battle, action, result, fact));
                return;
            }
        }
    }

    internal sealed partial class BoardOverlay
    {
        // 只有悬停的那一项需要文字。滚动、换局或切换语言后按实际事件重新组织。
        private JournalTip journalTip;

        private sealed class JournalTip
        {
            internal readonly BattleJournal.Entry Entry;
            internal readonly CombatText Language;
            internal readonly string Action;
            internal readonly string Turn;
            internal readonly string Title;
            internal readonly string Caster;
            internal readonly string[] Targets;

            internal JournalTip(BattleJournal.Entry entry, CombatText terms)
            {
                Entry = entry;
                Language = terms;
                string Name(CardState unit) => unit is UnitState { IsHero: true }
                    ? $"P{unit.OwnerId + 1}  " + terms.Text("test.hero")
                    : $"P{unit.OwnerId + 1}  " + terms.Text("test." + unit.Card.CardId) + "  #" + unit.Id;

                string verb = entry.Fact.Kind switch
                {
                    BattleEventType.Played => terms.Text("log.Played"),
                    BattleEventType.Melee => terms.Text("test.journalAttack"),
                    _ => terms.Text("test.journalCast")
                };
                Action = $"P{entry.Fact.PlayerId + 1}   {verb}";
                Turn = terms.Text("test.turn") + " " + entry.Turn.ToString("00");
                if (entry.Fact.Kind == BattleEventType.Activated)
                {
                    Title = terms.Text("test." + entry.Fact.EntryId);
                    Caster = Name(entry.Source);
                }
                else
                {
                    Title = entry.Source is UnitState unit ? Name(unit) : terms.Text("test." + entry.Source.Card.CardId);
                    if (entry.Caster != null)
                        Caster = Name(entry.Caster);
                }
                Targets = entry.Targets.Select(Name).ToArray();
            }
        }

        internal void DrawJournal(Rect screen, BattleJournal journal, CombatText terms, int offset, int hoverRow)
        {
            int count = Mathf.Min(journal.Count, BattleJournal.Visible);
            int newest = journal.Count - 1 - Mathf.Clamp(offset, 0, journal.MaxOffset);
            for (int row = 0; row < count; row++)
            {
                var entry = journal[newest - row];
                var icon = BattleJournal.Icon(screen, row);
                var team = entry.Fact.PlayerId == 0 ? Coral : Jade;
                Shape(Box(icon.center, icon.width + 6, icon.height + 6), Ink, 0, 5);
                if (row == hoverRow)
                    Shape(Box(icon.center, icon.width + 9, icon.height + 9), Brass, 2, 6);
                DrawPortrait(icon, entry.Source.Card, team);
                DrawJournalBadge(icon.max - new Vector2(10, 10), entry.Fact.Kind, team);
            }

            if (hoverRow < 0 || hoverRow >= count)
            {
                journalTip = null;
                return;
            }

            var hovered = journal[newest - hoverRow];
            if (journalTip?.Entry != hovered || journalTip.Language != terms)
                journalTip = new JournalTip(hovered, terms);
            DrawJournalTip(screen, BattleJournal.Icon(screen, hoverRow), journalTip, journal.MaxOffset > 0);
        }

        // 右下角用叠牌、交叉线和星芒区分打牌、普攻与能力，阵营色始终来自事件发起方。
        private static void DrawJournalBadge(Vector2 center, BattleEventType kind, Color team)
        {
            Disc(center, 12, Ink);
            Disc(center, 12, team, 1.5f);
            var x = Vector2.right;
            var y = Vector2.up;
            if (kind == BattleEventType.Played)
            {
                Shape(Box(center - x * 2 - y, 8, 10), Brass, 1.5f);
                Shape(Box(center + x * 2 + y, 8, 10), Ink);
                Shape(Box(center + x * 2 + y, 8, 10), Paper, 1.5f);
            }
            else if (kind == BattleEventType.Melee)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var d = x * side - y;
                    Line(center - d * 5, center + d * 5, Paper, 2);
                    Line(center - x * side * 6 + y * 2, center - x * side * 2 + y * 6, Brass, 2);
                }
            }
            else
            {
                Line(center - x * 7, center + x * 7, Brass, 2);
                Line(center - y * 8, center + y * 8, Brass, 2);
                Diamond(center, 7, Paper);
                Diamond(center, 3, Ink);
            }
        }

        private void DrawJournalTip(Rect screen, Rect icon, JournalTip tip, bool scroll)
        {
            const float width = 258;
            const float targetHeight = 42;
            float body = tip.Caster == null ? 87 : 108;
            float height = body + tip.Targets.Length * targetHeight + (scroll ? 28 : 0);
            // 英雄状态与下方指令区之间留出安全边距。多目标按实际选取顺序逐行绘制。
            float top = screen.yMin + 142;
            const float bottom = 628;
            float scale = Mathf.Min(1, (bottom - top) / height);
            float y = Mathf.Clamp(icon.center.y - height * scale / 2, top, bottom - height * scale);
            var corner = new Vector2(icon.xMax + 22, y);
            var matrix = GUI.matrix;
            var alignment = label.alignment;
            GUI.matrix = matrix * Matrix4x4.TRS(corner, Quaternion.identity, Vector3.one * scale);
            try
            {
                var team = tip.Entry.Fact.PlayerId == 0 ? Coral : Jade;
                var rect = new Rect(0, 0, width, height);
                Shape(new Rect(2, 5, width, height), Fade(Color.black, 0.46f), 0, 8);
                Shape(rect, Ink, 0, 7);
                Shape(rect, Bronze, 1.5f, 7);
                var anchor = new Vector2(0, (icon.center.y - y) / scale);
                Diamond(anchor, 11, Ink);
                Diamond(anchor, 11, Brass, 1.5f);
                Diamond(anchor, 5, team);
                label.alignment = TextAnchor.MiddleLeft;
                Text(new Vector2(81, 21), 128, tip.Action, team, 16, true);
                label.alignment = TextAnchor.MiddleRight;
                Text(new Vector2(width - 62, 21), 90, tip.Turn, Silver, 14);
                label.alignment = TextAnchor.MiddleLeft;
                Line(new Vector2(16, 39), new Vector2(width - 16, 39), Fade(Brass, 0.4f));
                Text(new Vector2(width / 2, 62), width - 32, tip.Title, Paper, 20, true);
                if (tip.Caster != null)
                    Text(new Vector2(width / 2, 86), width - 32, tip.Caster, Silver, 15);

                for (int i = 0; i < tip.Targets.Length; i++)
                {
                    var unit = tip.Entry.Targets[i];
                    var tint = unit.OwnerId == 0 ? Coral : Jade;
                    float center = body + targetHeight * i + 13;
                    Text(new Vector2(26, center), 22, "→", Brass, 18, true);
                    DrawPortrait(new Rect(44, center - 16, 26, 32), unit.Card, tint);
                    Text(new Vector2(161, center), 162, tip.Targets[i], tint, 16, true);
                }

                if (scroll)
                    Text(new Vector2(width / 2, height - 18), width - 32, tip.Language.Text("test.journalScroll"), Silver, 13);
            }
            finally
            {
                GUI.matrix = matrix;
                label.alignment = alignment;
            }
        }
    }
}
