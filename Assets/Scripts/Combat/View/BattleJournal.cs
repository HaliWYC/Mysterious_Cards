using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 指令与回合开始时完成的晋升各记一次。菜单中的结算明细另存，换图和重载界面不影响本局日志。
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
            internal readonly bool Countered;
            internal readonly BattleEvent Fact;
            internal readonly CardState Source;
            internal readonly CardDefinition SourceCard;
            internal readonly UnitState Caster;
            internal readonly UnitState[] Targets;
            internal readonly BattleEventType? Reading;
            internal bool? ReadingSucceeded;

            internal Entry(BattleRules battle, BattleAction action, ActionResult result, BattleEvent fact)
            {
                Turn = battle.TurnNumber;
                Fact = fact;
                Source = battle.GetCard(fact.SourceId);
                SourceCard = Source.Card;
                // 被反制的法术也会有出牌记录，只有实际发动占卜才等待结果。
                foreach (var start in result.Events)
                    if (start.SourceId == fact.SourceId && start.Kind is
                        BattleEventType.ScryStarted or BattleEventType.DreamStarted or BattleEventType.GoldStarted or
                        BattleEventType.HarmStarted)
                        Reading = start.Kind;
                if (fact.Kind == BattleEventType.Played)
                {
                    Caster = battle.GetUnit(action.SourceId);
                    Countered = result.Events.Any(e => e.Kind == BattleEventType.Countered && e.SourceId == fact.SourceId);
                }

                // 保留手选顺序和同一角色的重复选取。自动选取时合并同一目标受到的多个效果。
                // 同屏换手后也能查看旧日志。危机占卜即使被反制也不记录秘密目标。
                if (SourceCard.Abilities.Any(a => a.Effects[0].Type == EffectType.PredictHarm))
                    Targets = System.Array.Empty<UnitState>();
                else if (action?.Targets is { Length: > 0 })
                    Targets = action.Targets.Select(battle.GetUnit).ToArray();
                else if (fact.Kind == BattleEventType.Activated || Source.Card is not UnitDefinition)
                    Targets = result.Events.Where(e => e.SourceId == fact.SourceId && e.TargetId > 0 &&
                            e.Kind != BattleEventType.Fatigue)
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

            // 同一批次可能先结算梦境再打出牌，或同时结算多个金镑占卜。结果回填原图标。
            bool recorded = false;
            foreach (var fact in result.Events)
            {
                BattleEventType? start = fact.Kind switch
                {
                    BattleEventType.ScryCorrect or BattleEventType.ScryFailed => BattleEventType.ScryStarted,
                    BattleEventType.DreamCorrect or BattleEventType.DreamFailed => BattleEventType.DreamStarted,
                    BattleEventType.GoldCorrect or BattleEventType.GoldFailed => BattleEventType.GoldStarted,
                    BattleEventType.HarmCorrect or BattleEventType.HarmFailed => BattleEventType.HarmStarted,
                    _ => null
                };
                if (start.HasValue)
                {
                    // 联机快照会重建角色对象。用来源副本与本次尚未完成的占卜匹配。
                    var reading = entries.FindLast(e => e.Fact.SourceId == fact.SourceId && e.Reading == start &&
                        !e.ReadingSucceeded.HasValue && (start != BattleEventType.ScryStarted || e.Fact.EntryId == fact.EntryId));
                    if (reading != null)
                        reading.ReadingSucceeded = fact.Kind is BattleEventType.ScryCorrect or BattleEventType.DreamCorrect
                            or BattleEventType.GoldCorrect or BattleEventType.HarmCorrect;
                }

                // 没有玩家指令时只记晋升完成，材料刷新、抽牌与回合触发都留在结算明细。
                if (recorded || fact.Kind != BattleEventType.Advanced && (action == null ||
                    fact.Kind is not (BattleEventType.Played or BattleEventType.Melee or BattleEventType.Activated)))
                    continue;

                entries.Add(new Entry(battle, action, result, fact));
                recorded = true;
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
            internal readonly int ViewerId;
            internal readonly string Heading;
            internal readonly string Turn;
            internal readonly string Caster;
            internal readonly bool? ReadingSucceeded;
            internal readonly string Reading;
            internal readonly string[] Targets;
            internal readonly UnitTooltip Card;

            internal JournalTip(BattleJournal.Entry entry, CombatText terms, BoardOverlay overlay)
            {
                Entry = entry;
                Language = terms;
                ViewerId = terms.ViewerId;
                Card = new UnitTooltip(entry, terms, overlay);
                string Name(CardState unit) => terms.OwnerName(unit.OwnerId) + "  " +
                    (unit is UnitState { IsHero: true } hero
                        ? terms.UnitName(hero)
                        : terms.Text("test." + unit.Card.CardId) + "  #" + unit.Id);

                string sourceName = entry.Source is UnitState { IsHero: false }
                    ? Card.Name + "  #" + entry.Source.Id : Card.Name;
                string verb = entry.Fact.Kind switch
                {
                    BattleEventType.Advanced => terms.Text("log.Advanced"),
                    BattleEventType.Played => terms.Text(entry.Countered ? "log.Countered" : "log.Played"),
                    BattleEventType.Melee => terms.Text("test.journalAttack"),
                    _ => terms.Text("test.journalCast")
                };
                string title = sourceName;
                Turn = terms.Text("test.turn") + " " + entry.Turn.ToString("00");
                if (entry.Fact.Kind == BattleEventType.Advanced)
                {
                    Caster = terms.Text("test.advanceLearned") + "   " + terms.Text("test." + entry.Fact.EntryId);
                }
                else if (entry.Fact.Kind == BattleEventType.Activated)
                {
                    title = terms.Text("test." + entry.Fact.EntryId);
                    Caster = terms.OwnerName(entry.Source.OwnerId) + "  " + sourceName;
                }
                else
                {
                    if (entry.SourceCard.TargetsCell && BoardState.Contains(entry.Fact.Cell))
                        title += "   " + terms.TargetLocation(entry.Fact.Cell);
                    if (entry.Caster != null)
                        Caster = Name(entry.Caster);
                }
                Heading = $"{terms.OwnerName(entry.Fact.PlayerId)}   {verb}   {title}";
                ReadingSucceeded = entry.ReadingSucceeded;
                if (entry.Reading.HasValue)
                    Reading = terms.Text(ReadingSucceeded switch
                    {
                        true => "test.readingSuccess",
                        false => "test.readingFailure",
                        null => "test.readingStarted"
                    });
                var revelation = terms.RevelationStatus(entry.Fact, entry.SourceCard);
                if (revelation != null)
                    Reading = Reading == null ? revelation : Reading + "    ·    " + revelation;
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
                var team = TeamColor(entry.Fact.PlayerId);
                Shape(Box(icon.center, icon.width + 6, icon.height + 6), Ink, 0, 5);
                if (row == hoverRow)
                    Shape(Box(icon.center, icon.width + 9, icon.height + 9), Brass, 2, 6);
                DrawPortrait(icon, entry.SourceCard, team);
                DrawJournalBadge(icon.max - new Vector2(10, 10), entry.Fact.Kind, team);
            }

            if (hoverRow < 0 || hoverRow >= count)
            {
                journalTip = null;
                return;
            }

            var hovered = journal[newest - hoverRow];
            if (journalTip?.Entry != hovered || journalTip.Language != terms || journalTip.ViewerId != terms.ViewerId ||
                journalTip.ReadingSucceeded != hovered.ReadingSucceeded)
                journalTip = new JournalTip(hovered, terms, this);
            DrawJournalTip(screen, BattleJournal.Icon(screen, hoverRow), journalTip, journal.MaxOffset > 0);
        }

        // 右下角用叠牌、交叉线和星芒区分打牌、普攻与能力，阵营色始终来自事件发起方。
        private static void DrawJournalBadge(Vector2 center, BattleEventType kind, Color team)
        {
            Disc(center, 12, Ink);
            Disc(center, 12, team, 1.5f);
            var x = Vector2.right;
            var y = Vector2.up;
            if (kind == BattleEventType.Advanced)
                DrawCrown(center, 0.65f, Brass);
            else if (kind == BattleEventType.Played)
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
            const float width = UnitTooltip.Width;
            const float targetHeight = 42;
            float body = tip.Caster == null ? 45 : 74;
            if (tip.Reading != null)
                body += 27;
            float cardTop = body + tip.Targets.Length * targetHeight;
            float height = cardTop + tip.Card.CardHeight + (scroll ? 28 : 0);
            float top = screen.yMin + 138;
            float bottom = screen.yMax - 162;
            float scale = Mathf.Min(1, (bottom - top) / height);
            float y = Mathf.Clamp(icon.center.y - height * scale / 2, top, bottom - height * scale);
            var corner = new Vector2(icon.xMax + 22, y);
            var matrix = GUI.matrix;
            var alignment = label.alignment;
            GUI.matrix = matrix * Matrix4x4.TRS(corner, Quaternion.identity, Vector3.one * scale);
            try
            {
                var team = TeamColor(tip.Entry.Fact.PlayerId);
                var rect = new Rect(0, 0, width, height);
                Shape(new Rect(2, 5, width, height), Fade(Color.black, 0.46f), 0, 8);
                Shape(rect, Ink, 0, 7);
                Shape(rect, Bronze, 1.5f, 7);
                var anchor = new Vector2(0, (icon.center.y - y) / scale);
                Diamond(anchor, 11, Ink);
                Diamond(anchor, 11, Brass, 1.5f);
                Diamond(anchor, 5, team);
                label.alignment = TextAnchor.MiddleLeft;
                Text(new Vector2(116, 21), 200, tip.Heading, team, 16, true);
                label.alignment = TextAnchor.MiddleRight;
                Text(new Vector2(width - 62, 21), 90, tip.Turn, Silver, 14);
                label.alignment = TextAnchor.MiddleLeft;
                if (tip.Caster != null)
                    Text(new Vector2(width / 2, 49), width - 32, tip.Caster, Silver, 15);
                if (tip.Reading != null)
                {
                    var color = tip.ReadingSucceeded switch { true => Jade, false => Coral, null => Brass };
                    Text(new Vector2(width / 2, body - 23), width - 32, tip.Reading, color, 16, true);
                }

                for (int i = 0; i < tip.Targets.Length; i++)
                {
                    var unit = tip.Entry.Targets[i];
                    var tint = TeamColor(unit.OwnerId);
                    float center = body + targetHeight * i + 13;
                    Text(new Vector2(26, center), 22, "→", Brass, 18, true);
                    DrawPortrait(new Rect(44, center - 16, 26, 32), unit.Card, tint);
                    Text(new Vector2(196, center), 232, tip.Targets[i], tint, 16, true);
                }

                if (scroll)
                    Text(new Vector2(width / 2, height - 18), width - 32, tip.Language.Text("test.journalScroll"), Silver, 13);
                Line(new Vector2(16, cardTop), new Vector2(width - 16, cardTop), Fade(Brass, 0.4f));
                GUI.matrix *= Matrix4x4.Translate(Vector3.up * cardTop);
                DrawTooltipPanel(tip.Card);
            }
            finally
            {
                GUI.matrix = matrix;
                label.alignment = alignment;
            }
        }
    }
}
