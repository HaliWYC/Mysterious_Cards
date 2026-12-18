using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 在虚拟画布上叠加信息，避免相机俯角拉伸文字。这里不接收点击。
    internal sealed partial class BoardOverlay
    {
        // 战场动画共用一条时间轴。只扣除结算占用的时间，恢复时从同一帧继续。
        private double? pausedAt;
        private double pausedSeconds;
        internal bool PresentationPaused => pausedAt.HasValue;
        internal double PresentationTime => (pausedAt ?? Time.unscaledTimeAsDouble) - pausedSeconds;

        internal void SetPresentationPaused(bool paused)
        {
            if (paused == PresentationPaused)
                return;
            double now = Time.unscaledTimeAsDouble;
            if (paused)
                pausedAt = now;
            else
            {
                pausedSeconds += now - pausedAt.Value;
                pausedAt = null;
            }
        }

        private static readonly Color Coral = new Color32(237, 147, 126, 255);
        private static readonly Color Jade = new Color32(108, 224, 201, 255);
        private static readonly Color Brass = new Color32(234, 191, 120, 255);
        internal static readonly Color Silver = new Color32(157, 184, 202, 255);
        private static readonly Color Ink = new Color32(10, 19, 27, 255);
        private static readonly Color Paper = new Color32(237, 231, 218, 255);
        private static readonly Color Danger = new Color32(255, 96, 86, 255);
        private static readonly Color Violet = new Color32(218, 156, 255, 255);
        // 标记和颜色都跟随当前观察者。
        internal int ViewerId { get; set; }
        internal bool Targeting { get; set; }
        internal bool SelectingCaster { get; set; }
        internal int WatchHover { get; set; } = -1;
        internal static Color SideColor(bool friendly) =>
            friendly ? new Color32(67, 233, 198, 255) : new Color32(255, 111, 93, 255);
        internal Color TeamColor(int ownerId) => ownerId < 0 ? Silver : SideColor(ownerId == ViewerId);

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

        // 说明允许显式换行，长句按给定宽度折行，仅在仍然放不下时缩小字号。
        private void Paragraph(Rect area, string value, Color color, int size = 15)
        {
            if (string.IsNullOrEmpty(value))
                return;
            label.normal.textColor = color;
            label.fontStyle = FontStyle.Normal;
            label.fontSize = size;
            content.text = value;
            label.wordWrap = true;
            while (label.fontSize > 10 && label.CalcHeight(content, area.width) > area.height)
                label.fontSize--;
            GUI.Label(area, content, label);
            label.wordWrap = false;
        }

        // 两个汉字在菱形的收口处容易碰边，和英雄头像共用横向名牌。
        private void DrawSideTag(Vector2 at, string caption, Color team, Color rim, float stroke)
        {
            var box = Box(at, 38, 22);
            Shape(box, Ink, 0, 5);
            Shape(box, rim, stroke, 5);
            Text(at, 32, caption, team, 13, true);
        }

        private void DrawFrame(BoardGeometry geometry, Rect[] slots, int currentPlayer, Func<string, string> text,
            BoardState board, UnitState selected, int hover, ISet<int> legal, ISet<int> chosen, bool aiming)
        {
            for (int side = 0; side < 2; side++)
            {
                var color = TeamColor(side);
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
                var owner = new Vector2(first.xMin - 25, first.center.y);
                DrawSideTag(owner, text(CombatText.TagKey(side, ViewerId)), color,
                    side == currentPlayer ? color : Fade(Brass, 0.68f), side == currentPlayer ? 1.5f : 1);
                Text(new Vector2(last.xMax + 25, owner.y), 44, text("test.hero"), Brass, 14, true, true);
                if (hero is { AdvancingTurns: > 0 })
                    DrawAdvancingClock(new Vector2(last.xMax + 68, owner.y), hero.AdvancingTurns);
                if (hero is { IsStealthed: true })
                    DrawStealthBadge(new Vector2(last.xMax + (hero.AdvancingTurns > 0 ? 108 : 68), owner.y), hero.StealthTurns);

                for (int column = 0; column < BoardState.Columns; column++)
                {
                    int cell = BoardState.Reserve(side, column);
                    var slot = slots[cell - BoardState.Size];
                    bool middle = column == BoardState.Columns / 2;
                    bool valid = legal?.Contains(cell) == true;
                    bool numbered = chosen?.Contains(cell) == true;
                    bool marked = !withdrawing && selected == hero || numbered;
                    var tint = marked ? Brass : color;
                    bool focus = cell == hover && (!Targeting || valid);
                    if (Targeting && !valid && !marked)
                    {
                        DrawHeroSlot(slot, middle, Fade(color, 0.4f), true);
                        continue;
                    }
                    if (WatchLinked(board, cell))
                    {
                        Shape(slot, Fade(Brass, 0.15f), 0, 10);
                        Shape(slot, Brass, 1.8f, 10);
                    }
                    bool active = focus || marked || valid;
                    if (active)
                    {
                        Shape(slot, Fade(Ink, 0.55f), 0, 12);
                        Shape(slot, Fade(tint, focus ? 0.52f : valid ? 0.32f : 0.18f), 0, 12);
                        var edge = valid && !withdrawing ? Brass : tint;
                        Shape(slot, focus ? Color.white : edge, focus ? 3 : 1.5f, 12);
                    }

                    // 选取序号和指向箭头共用窄槽，显示时让出皇冠的位置。
                    if (numbered || (focus && aiming))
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
                        DrawTarget(new Vector2(slot.xMax - 12, slot.center.y), side == ViewerId, false, false, 0.76f);
                }
            }
        }

        // 从受保护的一端悬停时，列出全部守望者。场外英雄逐列判定。
        internal bool WatchLinked(BoardState board, int cell)
        {
            if (Targeting || WatchHover < 0 || board == null)
                return false;
            if (cell == WatchHover)
                return board.At(cell)?.TauntActive == true || board.TauntProtector(cell) >= 0;
            return board.Protects(WatchHover, cell) || board.Protects(cell, WatchHover);
        }

        // 晋升和普通睡眠共用牌面上的 Zz。额外的时钟让两方都看得见剩余回合数。
        private void DrawAdvancingClock(Vector2 center, int turns)
        {
            Shape(Box(center, 34, 18), Ink, 0, 7);
            Shape(Box(center, 34, 18), Fade(Violet, 0.75f), 1, 7);
            var dial = center - Vector2.right * 7;
            Disc(dial, 5.5f, Violet, 1.3f);
            Line(dial, dial + new Vector2(0, -3), Paper, 1.4f);
            Line(dial, dial + new Vector2(3, 1), Paper, 1.4f);
            Text(center + Vector2.right * 7, 14, turns.ToString(), Paper, 13, true);
        }

        // 花朵是格子的标记。单位站上来时，把它收至攻、血图标之间，换边后仍贴合牌底。
        internal static Rect RoseIcon(BoardGeometry geometry, int cell, Rect tile, bool occupied)
        {
            float size = tile.width * (occupied ? 0.28f : 0.73f);
            var center = occupied
                ? geometry.CardPoint(cell, 0.5f, geometry.ViewerId == 1 ? 0.84f : 0.16f)
                : tile.center - Vector2.up * 3;
            return Box(center, size, size);
        }

        private void DrawRose(Rect icon, int owner, string ownerLabel = null, bool focused = false, bool dimmed = false)
        {
            var center = icon.center;
            float radius = icon.width / 2;
            Color team = TeamColor(owner);
            Disc(center + Vector2.up * 2, radius + 1, Fade(Color.black, 0.46f));
            Disc(center, radius, Ink);
            Disc(center, radius - 1, Fade(team, 0.16f));
            var rose = Artwork(AdvancementRecipe.RoseCardId);
            if (rose)
            {
                float width = icon.width * (radius < 15 ? 0.88f : 0.8f);
                DrawArtwork(Box(center, width, width), rose, false);
            }
            Disc(center, radius, team, radius < 15 ? 1.5f : 2);
            if (ownerLabel != null)
            {
                if (focused && !dimmed)
                    Disc(center, radius + 3, Paper, 1.5f);
                var ownerTag = center + Vector2.up * (radius + 1);
                Shape(Box(ownerTag, 27, 16), Ink, 0, 5);
                Shape(Box(ownerTag, 27, 16), team, 1, 5);
                Text(ownerTag, 25, ownerLabel, team, 11, true);
            }
            if (dimmed)
                Disc(center, radius, Fade(Ink, 0.52f));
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
        private static void DrawHeroSlot(Rect slot, bool middle, Color tint, bool dimmed = false)
        {
            var center = slot.center;
            var gap = Vector2.right * (middle ? 14 : 9);
            var edge = Vector2.right * (slot.width / 2 - 1);
            if (edge.x > gap.x)
            {
                Line(center - edge, center - gap, Fade(Brass, dimmed ? 0.22f : 0.55f));
                Line(center + gap, center + edge, Fade(Brass, dimmed ? 0.22f : 0.55f));
            }
            if (middle)
            {
                DrawCrown(center, 0.9f, dimmed ? Fade(Brass, 0.4f) : Brass);
                return;
            }

            Diamond(center, 11, Fade(Ink, 0.84f));
            Diamond(center, 11, Fade(Brass, dimmed ? 0.3f : 0.85f), 1);
            Diamond(center, 5, tint);
        }

        // 终局绘制在战场中央，保留两侧的英雄展示位置。
        internal void DrawOutcome(Rect table, int winnerId, string title, string reason, string turn)
        {
            var color = winnerId < 0 ? Brass : TeamColor(winnerId);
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

        // 序号沿实际牌面顶边排列。边列的顶角会向内收，换边后取另一对顶角。
        private Rect MarkerRow(BoardGeometry geometry, int cell, float cardHeight, bool repeated)
        {
            float left = ViewerId == 1 ? 0 : 1;
            var a = geometry.CardPoint(cell, left, left);
            var b = geometry.CardPoint(cell, 1 - left, left);
            float y = a.y + (repeated ? cardHeight * 0.12f : 5);
            // 重复选取同一张牌时，右上角留给当前目标图标。
            return new Rect(a.x + 3, y, b.x - a.x - 6 - (repeated ? 26 : 0),
                Mathf.Clamp(cardHeight * 0.18f, 11, 15));
        }

        // 牌面右上角区分敌方目标、友方目标和待指定的施法者，左上角留给已选顺序。
        private static void DrawTarget(Vector2 point, bool friendly, bool caster, bool focus, float scale)
        {
            var color = caster ? Violet : SideColor(friendly);
            float r = (focus ? 12 : 10) * scale;
            var ink = focus ? Ink : color;
            Disc(point, r + 1, Ink);
            Disc(point, r, focus ? Color.white : color, focus ? 0 : 1.6f);
            if (caster)
            {
                Diamond(point, r, ink);
                Diamond(point, r * 0.48f, focus ? Color.white : Ink);
            }
            else if (friendly)
            {
                Shape(Box(point, r * 1.26f, r * 0.36f), ink);
                Shape(Box(point, r * 0.36f, r * 1.26f), ink);
            }
            else
            {
                Disc(point, r * 0.52f, ink, 1.6f);
                Shape(Box(point, r * 0.3f, r * 0.3f), ink);
                for (int side = -1; side <= 1; side += 2)
                {
                    Shape(Box(point + Vector2.right * (r * 0.63f * side), r * 0.44f, 2), ink);
                    Shape(Box(point + Vector2.up * (r * 0.63f * side), 2, r * 0.44f), ink);
                }
            }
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
        private void DrawOrder(BoardGeometry geometry, Rect[] cards, Rect[] slots,
            IReadOnlyList<int> targets, int hover, Color previewColor)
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
                var row = outside ? slots[cell - BoardState.Size] :
                    MarkerRow(geometry, cell, cards[cell].height, count > 1);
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
            IList<int> path, ISet<int> chosen, IReadOnlyList<int> targets, TargetArrow arrow,
            BoardState board, UnitState selectedUnit, BattleRules battle)
        {
            label.font = font;
            DrawFrame(geometry, slots, currentPlayer, text, board, selectedUnit, hover, legal, chosen, arrow.Visible);

            // 格心的路径、落点和瞄准箭头优先于地面标记。
            if (battle != null)
            {
                for (int owner = 0; owner < 2; owner++)
                {
                    int cell = battle.Materials(owner).RoseCell;
                    if (cell < 0)
                        continue;
                    var icon = RoseIcon(geometry, cell, cells[cell], views[cell]);
                    DrawRose(icon, owner, views[cell] ? null : text(CombatText.TagKey(owner, ViewerId)), cell == hover, Targeting);
                }
                DrawFirePreview(geometry, cells);
            }
            DrawFeedback(cards, slots);

            if (path != null && BoardState.Contains(selected))
                DrawPath(cells, selected, path);
            if (arrow.Visible)
                DrawAim(arrow, BoardState.IsReserve(hover));

            // 牌面由 UnitView 显示，格子着色由 TileFeedback 驱动。这里只叠加目标提示与结算反馈。
            int returning = selectedUnit != null && selectedUnit.IsOffBoard ? selectedUnit.ReturnCell : -1;
            for (int i = 0; i < cells.Length; i++)
            {
                if (!views[i])
                {
                    if (i == returning)
                        DrawCrown(cells[i].center, 0.8f, Brass);
                    continue;
                }

                var frame = views[i].Surface.Frame;
                var unit = views[i].State;
                if (frame.Eligible || unit.AdvancingTurns > 0 && !Targeting)
                {
                    // 换边时牌片旋转 180°，从实际投影取右上角，边列也不会漂移。
                    float right = ViewerId == 1 ? 1 : 0;
                    var corner = geometry.CardPoint(i, right, 1 - right);
                    if (frame.Eligible)
                        DrawTarget(corner + new Vector2(-14, 15), !unit.IsAttackTargetFor(ViewerId),
                            SelectingCaster, frame.Focused, 1);
                    else
                        DrawAdvancingClock(corner + new Vector2(-22, 14), unit.AdvancingTurns);
                }
            }

            if (targets != null && targets.Count > 0)
            {
                int next = legal?.Contains(hover) == true ? hover : -1;
                var tint = arrow.Visible ? arrow.Tint : board.TargetAt(next)?.IsAttackTargetFor(currentPlayer) == false ? Jade : Coral;
                DrawOrder(geometry, cards, slots, targets, next, tint);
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
