using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 在虚拟画布上叠加信息，避免相机俯角拉伸文字。这里不接收点击。
    internal sealed partial class BoardOverlay
    {
        private static readonly Color Coral = new Color32(237, 147, 126, 255);
        private static readonly Color Jade = new Color32(108, 224, 201, 255);
        private static readonly Color Brass = new Color32(234, 191, 120, 255);
        private static readonly Color Silver = new Color32(157, 184, 202, 255);
        private static readonly Color Ink = new Color32(10, 19, 27, 255);
        private static readonly Color Paper = new Color32(237, 231, 218, 255);
        private static readonly Color Danger = new Color32(255, 96, 86, 255);
        private static readonly Color Violet = new Color32(218, 156, 255, 255);
        private readonly List<(string message, Color color)>[] messages = new List<(string, Color)>[BoardState.TargetCount];
        private ActionResult feedback;
        private float startedAt;

        private readonly GUIContent content = new();
        private readonly GUIStyle label = new()
        {
            alignment = TextAnchor.MiddleCenter,
            clipping = TextClipping.Clip
        };

        private static Color Fade(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Rect Box(Vector2 center, float width, float height)
        {
            return new Rect(center.x - width / 2, center.y - height / 2, width, height);
        }

        private static void Shape(Rect rect, Color color, float border = 0, float radius = 0)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color, border, radius);
        }

        private static void Line(Vector2 from, Vector2 to, Color color, float thickness = 1)
        {
            var delta = to - from;
            var matrix = GUI.matrix;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            GUI.matrix = matrix * Matrix4x4.TRS(from, Quaternion.Euler(0, 0, angle), Vector3.one);
            Shape(new Rect(0, -thickness / 2, delta.magnitude, thickness), color);
            GUI.matrix = matrix;
        }

        private static void Diamond(Vector2 center, float size, Color color, float border = 0)
        {
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, 45), Vector3.one);
            Shape(Box(Vector2.zero, size, size), color, border);
            GUI.matrix = matrix;
        }

        private void Text(Vector2 center, float width, string value, Color color, int size, bool bold = false,
            bool shadow = false)
        {
            label.normal.textColor = color;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            content.text = value;
            while (label.fontSize > 10 && label.CalcSize(content).x > width)
                label.fontSize--;

            if (shadow)
            {
                label.normal.textColor = Fade(Color.black, 0.42f);
                GUI.Label(Box(center + new Vector2(0, 2), width, size + 8), content, label);
                label.normal.textColor = Fade(Color.black, 0.76f);
                GUI.Label(Box(center + new Vector2(0, 1), width, size + 8), content, label);
                label.normal.textColor = color;
            }
            GUI.Label(Box(center, width, size + 8), content, label);
        }

        private void DrawFrame(BoardGeometry geometry, Rect[] slots, int currentPlayer, Func<string, string> text,
            BoardState board, UnitState selected, int hover, ISet<int> legal, ISet<int> chosen, bool aiming)
        {
            for (int side = 0; side < 2; side++)
            {
                var color = side == 0 ? Coral : Jade;
                int row = side == 0 ? BoardState.HomeRows : BoardState.Rows - BoardState.HomeRows;
                DrawFrontLine(geometry.GridPoint(row, 0), geometry.GridPoint(row, BoardState.Columns), color);

                // 仅在拖动符合退场条件的英雄时，临时恢复已收起的己方场外行。
                var hero = board?.TargetAt(BoardState.Reserve(side, 0));
                bool withdrawing = hero == null && side == currentPlayer && legal?.Contains(BoardState.Reserve(side, 0)) == true;
                if (hero == null && !withdrawing)
                    continue;

                var first = slots[side * BoardState.Columns];
                var last = slots[(side + 1) * BoardState.Columns - 1];
                // 换边会反转场外列顺序。标签按屏幕左右排，目标仍使用原始列号。
                if (first.x > last.x)
                    (first, last) = (last, first);
                var owner = new Vector2(first.xMin - 21, first.center.y);
                Diamond(owner, 22, Fade(Ink, 0.85f));
                Diamond(owner, 22, side == currentPlayer ? color : Fade(Brass, 0.68f), side == currentPlayer ? 2 : 1);
                Text(owner, 26, side == 0 ? "P1" : "P2", color, 13, true, true);
                Text(new Vector2(last.xMax + 25, owner.y), 44, text("test.hero"), Brass, 14, true, true);

                for (int column = 0; column < BoardState.Columns; column++)
                {
                    int cell = BoardState.Reserve(side, column);
                    var slot = slots[cell - BoardState.Size];
                    bool middle = column == BoardState.Columns / 2;
                    bool valid = legal?.Contains(cell) == true;
                    bool numbered = chosen?.Contains(cell) == true;
                    bool marked = !withdrawing && selected == hero || numbered;
                    var tint = marked ? Brass : valid ? side == currentPlayer ? Jade : Danger : color;
                    bool focus = cell == hover;
                    bool active = focus || marked || valid;
                    if (active)
                    {
                        Shape(slot, Fade(Ink, 0.55f), 0, 12);
                        Shape(slot, Fade(tint, focus ? 0.38f : 0.18f), 0, 12);
                        Shape(slot, focus ? Paper : tint, focus ? 2 : 1.5f, 12);
                    }

                    // 选取序号和指向箭头共用窄槽，显示时让出皇冠的位置。
                    if (numbered || (focus && aiming))
                        continue;
                    if (middle && !focus && !aiming && DrawNotice(cell, Box(slot.center, slot.width - 6, 16)))
                        continue;
                    if (!active)
                    {
                        DrawHeroSlot(slot, middle, tint);
                        continue;
                    }

                    if (withdrawing)
                    {
                        if (focus)
                            Text(slot.center, slot.width, text("test.withdraw"), Paper, 13, true);
                        else
                            Diamond(slot.center, 8, Jade);
                        continue;
                    }
                    DrawCrown(slot.center - Vector2.right * 4, 0.68f, marked ? Brass : Paper);
                    if (valid && !focus && !marked)
                        Shape(Box(new Vector2(slot.xMax - 10, slot.center.y), 8, 8), tint, 1.5f, 4);
                }
            }
        }

        // 仅用两道穿过石缝的细线标明公共区，端点镶上对应阵营的颜色。
        private static void DrawFrontLine(Vector2 left, Vector2 right, Color color)
        {
            if (left.x > right.x)
                (left, right) = (right, left);
            Line(left, right, Fade(Brass, 0.32f));
            for (int side = -1; side <= 1; side += 2)
            {
                var end = side < 0 ? left : right;
                var inward = Vector2.left * side;
                Line(end, end + inward * 39, Fade(Brass, 0.65f), 1.5f);
                Diamond(end, 10, Fade(Ink, 0.86f));
                Diamond(end, 10, Fade(Brass, 0.88f), 1);
                Diamond(end, 4, color);
                Diamond(end + inward * 14, 3, Brass);
            }
        }

        // 七个落点共用一个场外英雄。静止时用金线串起冠冕与宝石，瞄准时单独点亮合法列。
        private static void DrawHeroSlot(Rect slot, bool middle, Color tint)
        {
            var center = slot.center;
            var gap = Vector2.right * (middle ? 14 : 9);
            var edge = Vector2.right * (slot.width / 2 - 1);
            if (edge.x > gap.x)
            {
                Line(center - edge, center - gap, Fade(Brass, 0.55f));
                Line(center + gap, center + edge, Fade(Brass, 0.55f));
            }
            if (middle)
            {
                DrawCrown(center, 0.9f, Brass);
                return;
            }

            Diamond(center, 11, Fade(Ink, 0.84f));
            Diamond(center, 11, Fade(Brass, 0.85f), 1);
            Diamond(center, 5, tint);
        }

        public void ShowResult(ActionResult result)
        {
            feedback = result != null && result.Success ? result : null;
            startedAt = Time.unscaledTime;
        }

        // 终局绘制在战场中央，保留两侧的英雄展示位置。
        internal void DrawOutcome(Rect table, int winnerId, string title, string reason, string turn)
        {
            var color = winnerId == 0 ? Coral : winnerId == 1 ? Jade : Brass;
            var center = table.center;
            Shape(table, Fade(Ink, 0.63f));
            Shape(Box(center, 492, 222), Ink, 0, 6);
            Shape(Box(center, 492, 222), Fade(Brass, 0.75f), 1, 6);
            Shape(Box(center, 478, 208), Color.Lerp(Ink, color, 0.07f), 0, 3);
            var crest = center - Vector2.up * 57;
            Shape(Box(crest, 60, 60), Ink, 0, 30);
            Shape(Box(crest, 60, 60), Fade(color, 0.72f), 1.5f, 30);
            DrawCrown(crest, 1.6f, Brass);
            for (int side = -1; side <= 1; side += 2)
            {
                var dir = Vector2.right * side;
                Shape(Box(crest + dir * 110, 129, 1), Fade(color, 0.65f));
                Diamond(crest + dir * 180, 5, color);
                Diamond(crest + dir * 190, 4, color, 1);
            }
            Text(center + Vector2.up * 5, 440, title, color, 39, true);
            Text(center + Vector2.up * 49, 440, reason, Paper, 19);
            Text(center + Vector2.up * 80, 440, turn, Silver, 15, true);
        }

        // 只读取结算事实。死亡数字停在原格，不能覆盖后来绑定到此格的新单位。
        private void CollectFeedback(UnitView[] views, BoardState board, Func<string, string> text)
        {
            if (feedback == null)
                return;

            float t = (Time.unscaledTime - startedAt) / 0.85f;
            if (t >= 1)
            {
                feedback = null;
                return;
            }

            int Locate(int id)
            {
                for (int i = 0; i < views.Length; i++)
                    if (views[i] && views[i].State?.Id == id)
                        return i;

                // 场外英雄只有一份生命与护甲，整排只在中央入口提示一次。
                for (int side = 0; side < 2; side++)
                {
                    int reserve = BoardState.Reserve(side, BoardState.Columns / 2);
                    if (board?.TargetAt(reserve)?.Id == id)
                        return reserve;
                }

                foreach (var item in feedback.Events)
                    if (item.Kind == BattleEventType.Died && item.SourceId == id &&
                        BoardState.Contains(item.Cell) && views[item.Cell] == null)
                        return item.Cell;

                return -1;
            }

            foreach (var items in messages)
                items?.Clear();

            foreach (var item in feedback.Events)
            {
                int cell = Locate(item.TargetId > 0 ? item.TargetId : item.SourceId);
                if (cell < 0)
                    continue;

                void Add(string message, Color color)
                {
                    messages[cell] ??= new List<(string, Color)>();
                    messages[cell].Add((message, color));
                }

                switch (item.Kind)
                {
                    case BattleEventType.Damage:
                    case BattleEventType.Fatigue:
                        if (item.Armor > 0)
                            Add("-" + item.Armor, Armor);
                        if (item.Amount > 0 || item.Armor == 0)
                            Add("-" + item.Amount, Danger);
                        break;
                    case BattleEventType.Heal:
                        Add("+" + item.Amount, Jade);
                        break;
                    case BattleEventType.Armor:
                        Add(item.Amount.ToString("+0;-0;0"), Armor);
                        break;
                    case BattleEventType.Added:
                        Add(text("log.Added"), Violet);
                        break;
                    case BattleEventType.Cleansed:
                        Add(text("log.Cleansed"), Jade);
                        break;
                    case BattleEventType.Died:
                        Add(text("log.Died"), Coral);
                        break;
                    case BattleEventType.Melee:
                        Add(text("test.melee"), Coral);
                        break;
                }
            }
        }

        // 选取序号和短时反馈共用牌顶，给箭尖和下方属性留出空间。
        private static Rect MarkerRow(Rect card) =>
            new(card.x + 2, card.y + 5, card.width - 4, Mathf.Clamp(card.height * 0.18f, 11, 15));

        private bool DrawNotice(int cell, Rect area)
        {
            var items = messages[cell];
            if (feedback == null || items == null || items.Count == 0)
                return false;

            float progress = Mathf.Clamp01((Time.unscaledTime - startedAt) / 0.85f);
            var item = items[Mathf.Min(items.Count - 1, (int)(progress * items.Count))];
            Shape(area, Fade(Ink, 0.94f), 0, 3);
            // 数字颜色与血量、治疗、护甲一致，额外的盾形用来区分护甲变化。
            var center = area.center;
            float width = area.width - 2;
            if (item.color == Armor && area.width >= 30)
            {
                var shield = new Vector2(area.x + 7, center.y);
                Shape(Box(shield - Vector2.up, 8, 6), Armor, 1.5f);
                Line(shield + new Vector2(-3.5f, 1), shield + Vector2.up * 5, Armor, 1.5f);
                Line(shield + new Vector2(3.5f, 1), shield + Vector2.up * 5, Armor, 1.5f);
                center.x += 5;
                width -= 10;
            }
            Text(center, width, item.message, item.color, Mathf.FloorToInt(area.height), true);
            return true;
        }

        private static void DrawEnemyTarget(Rect rect, bool hover)
        {
            var tint = Color.Lerp(Coral, Danger, 0.45f);

            // 准星贴在上沿中央，避开牌面与选取序号。
            var point = new Vector2(rect.center.x, rect.y - 1);
            var accent = hover ? Paper : tint;
            Shape(Box(point, 7, 7), Ink, 0, 3.5f);
            Shape(Box(point, 6, 6), accent, 1, 3);
            Shape(Box(point, 10, 1), accent);
            Shape(Box(point, 1, 8), accent);
        }

        // 箭身随世界中的 LineRenderer 渲染。逻辑画布只补起点和箭尖。
        private static void DrawAim(TargetArrow arrow, bool reserve)
        {
            var tint = arrow.Tint;
            var light = arrow.Valid ? Paper : Silver;
            if (!arrow.Compact)
            {
                Shape(Box(arrow.Start, 10, 10), Ink, 0, 5);
                Shape(Box(arrow.Start, 9, 9), tint, 1.5f, 5);
                Diamond(arrow.Start, 3, light);
            }

            var matrix = GUI.matrix;
            float angle = Mathf.Atan2(arrow.Tangent.y, arrow.Tangent.x) * Mathf.Rad2Deg;
            // 场外入口只有 25 高，缩小箭头，尖端仍指向命中的列中心。
            float size = Mathf.Min(arrow.Size, reserve ? 0.42f : 0.68f);
            var scale = arrow.Compact ? new Vector3(0.32f, 0.45f, 1) : Vector3.one * size;
            GUI.matrix = matrix * Matrix4x4.TRS(arrow.End, Quaternion.Euler(0, 0, angle), scale);
            var tip = new Vector2(-3, 0);
            var wing = new Vector2(-21, 10);
            var other = new Vector2(wing.x, -wing.y);
            Line(wing, tip, Ink, 11);
            Line(other, tip, Ink, 11);
            Line(Vector2.left * 18, tip, Ink, 11);
            Line(wing, tip, tint, 7);
            Line(other, tip, tint, 7);
            Line(Vector2.left * 18, tip, tint, 7);
            Line(new Vector2(-16, -7), tip, light, 2);
            Line(new Vector2(-16, 7), tip, light, 2);
            GUI.matrix = matrix;
        }

        // 已选槽用金底，悬停槽用阵营色。无施法者的魔法没有箭头，按合法落点预览下一序号。
        private void DrawOrder(Rect[] cards, Rect[] slots, IReadOnlyList<int> targets, int hover, Color previewColor)
        {
            for (int i = 0; i <= targets.Count; i++)
            {
                bool preview = i == targets.Count;
                if (preview && !BoardState.IsTarget(hover))
                    break;

                int cell = preview ? hover : targets[i];
                int previous = 0, count = hover == cell ? 1 : 0;
                for (int slot = 0; slot < targets.Count; slot++)
                {
                    if (targets[slot] == cell)
                    {
                        count++;
                        if (slot < i)
                            previous++;
                    }
                }

                bool outside = BoardState.IsReserve(cell);
                var row = outside ? slots[cell - BoardState.Size] : MarkerRow(cards[cell]);
                // 同列重复选取时把序号分摊到可用宽度内，两次选择分居左右，留出箭尖。
                // 极长的重复目标序列只显示最新几项，避免序号挤成一团。
                int visible = Mathf.Max(1, Mathf.FloorToInt((row.width - 2) / 13));
                previous -= Mathf.Max(0, count - visible);
                if (previous < 0)
                    continue;
                count = Mathf.Min(count, visible);
                float width = Mathf.Min(15, (row.width - 2) / count - 1);
                float x = count == 1 ? (outside ? row.xMax - 10 : row.xMin + 9) :
                    Mathf.Lerp(row.xMin + 1 + width / 2, row.xMax - 1 - width / 2, previous / (float)(count - 1));
                var center = new Vector2(x, row.center.y);
                float height = Mathf.Min(15, row.height);
                var color = preview ? previewColor : Brass;
                Shape(Box(center, width + 1, height), Ink, 0, 4);
                Shape(Box(center, width - 1, height - 1), color, preview ? 1.5f : 0, 3);
                Text(center, width, (i + 1).ToString(), preview ? Paper : Ink, 12, true);
            }
        }

        public void Draw(Font font, Func<string, string> text, int currentPlayer, BoardGeometry geometry,
            Rect[] cells, Rect[] slots, Rect[] cards, UnitView[] views, int selected, int hover, ISet<int> legal,
            IList<int> path, ISet<int> chosen, int blocker, IReadOnlyList<int> targets, TargetArrow arrow,
            BoardState board, UnitState selectedUnit)
        {
            label.font = font;
            CollectFeedback(views, board, text);
            DrawFrame(geometry, slots, currentPlayer, text, board, selectedUnit, hover, legal, chosen, arrow.Visible);

            if (path != null && BoardState.Contains(selected))
                DrawPath(cells, selected, path);
            if (arrow.Visible)
                DrawAim(arrow, BoardState.IsReserve(hover));

            // 牌面由 UnitView 显示，格子着色由 TileFeedback 驱动。这里只叠加目标提示与结算反馈。
            int returning = selectedUnit != null && selectedUnit.IsOffBoard ? selectedUnit.ReturnCell : -1;
            for (int i = 0; i < cells.Length; i++)
            {
                if (chosen?.Contains(i) == true)
                    continue;

                bool valid = legal?.Contains(i) == true && blocker != i;
                if (!views[i])
                {
                    if (i == returning)
                        DrawCrown(cells[i].center, 0.8f, Brass);
                    else if (!valid && path?.Contains(i) != true)
                        DrawNotice(i, Box(cells[i].center, cells[i].width - 4, 16));
                    continue;
                }

                if (valid && views[i].State.OwnerId != currentPlayer)
                    DrawEnemyTarget(cells[i], hover == i);
                if (!(hover == i && (targets?.Count > 0 || arrow.Visible)))
                    DrawNotice(i, MarkerRow(cards[i]));
            }

            if (targets != null && targets.Count > 0)
            {
                int next = legal?.Contains(hover) == true ? hover : -1;
                var tint = arrow.Visible ? arrow.Tint : board.TargetAt(next)?.OwnerId == currentPlayer ? Jade : Coral;
                DrawOrder(cards, slots, targets, next, tint);
            }
        }

        // 路径沿格心连接，各步落点使用菱形标记。
        private static void DrawPath(Rect[] cells, int selected, IList<int> path)
        {
            var previous = cells[selected].center;
            foreach (int next in path)
            {
                var target = cells[next].center;
                // 第一段从单位边缘出发，不压住当前生命或状态。
                if (previous == cells[selected].center)
                {
                    var delta = target - previous;
                    var half = cells[selected].size / 2 + Vector2.one * 2;
                    float steps = Mathf.Max(Mathf.Abs(delta.x) / half.x, Mathf.Abs(delta.y) / half.y);
                    if (steps > 1)
                        previous += delta / steps;
                }
                Line(previous, target, Ink, 4);
                Line(previous, target, Brass, 1.75f);
                Diamond(target, 7, Brass);
                previous = target;
            }
        }
    }
}
