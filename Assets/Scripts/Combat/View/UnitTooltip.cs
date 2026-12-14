using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 仅在达到悬停延迟时整理一次文字。CombatUI 在对局或语言改变时丢弃这份快照。
    internal sealed class UnitTooltip
    {
        internal const float Width = 328;
        internal const float SkillHeight = 43;
        internal const float StatusHeight = 22;
        internal readonly UnitState Unit;
        internal readonly string Name;
        internal readonly string Owner;
        internal readonly string Hint;
        internal readonly string Health;
        internal readonly string Attack;
        internal readonly string Armor;
        internal readonly string[] Values;
        internal readonly string[] Labels;
        internal readonly string[] Statuses;
        internal readonly List<(string name, string target, string cost, string effects)> Skills = new();
        internal readonly string SkillTitle;
        internal readonly string StatusTitle;
        internal Rect Bounds { get; private set; }
        internal float Scale { get; private set; }
        internal Vector2 Anchor { get; private set; }

        internal UnitTooltip(UnitState unit, CombatText terms, string hint)
        {
            Unit = unit;
            Name = terms.Text("test." + unit.Card.CardId) + "  #" + unit.Id;
            string type = terms.Text(unit.Definition.ActionType == ActionType.Ranged ? "test.ranged" : "test.melee");
            Owner = $"P{unit.OwnerId + 1}  ·  " + type;
            Hint = unit.IsSleeping && !unit.IsOffBoard ? terms.Text("test.sleep") : hint;
            Health = terms.Text("board.health") + $"  {unit.CurrentHealth}/{unit.MaxHealth}";
            Attack = terms.Text("board.attack") + "  " + unit.Attack;
            Armor = terms.Text("board.armor") + "  " + unit.CurrentArmor;
            Labels = new[] { terms.Text("test.moves"), terms.Text("test.attacks"),
                terms.Text("test.steps"), terms.Text("test.range") };
            Values = new[] { $"{unit.MovesLeft} / {unit.MaxMovesPerTurn}", $"{unit.AttacksLeft} / {unit.MaxAttacksPerTurn}",
                unit.MovementRange.ToString(), unit.AbilityRange.ToString() };

            StatusTitle = terms.Text("test.state");
            Statuses = unit.Statuses.Count == 0 ? new[] { terms.Text("test.none") } :
                unit.Statuses.Select(terms.Status).GroupBy(s => s)
                    .Select(g => g.Count() == 1 ? g.Key : g.Key + "  ×" + g.Count()).ToArray();
            SkillTitle = terms.Text("test.skills");
            foreach (var entry in unit.Card.Abilities.OrderByDescending(a => a.Trigger == AbilityTrigger.Activate))
            {
                string cost = entry.Trigger == AbilityTrigger.Activate ? terms.Cost(entry.Cost) : "";
                Skills.Add((terms.AbilityName(entry), terms.Targets(entry), cost, terms.Effects(entry)));
            }
            if (Skills.Count == 0)
                Skills.Add((terms.Text("test.noSkills"), "", "", ""));
        }

        // 只在提示出现或窗口改变时查一次。紧贴当前牌的左右两侧择优放置，避免指向相邻牌。
        internal void Place(Rect screen, BoardView board, int cell, bool commands)
        {
            var card = board.CardBounds(cell);
            float height = 215 + StatusHeight * Statuses.Length + SkillHeight * Skills.Count;
            Scale = Mathf.Min(1, (screen.height - 264) / height);
            var size = new Vector2(Width, height) * Scale;
            int best = int.MaxValue;

            for (int side = 0; side < 2; side++)
            {
                bool left = (card.center.x < screen.center.x) == (side == 0);
                const float gap = 17;
                float x = left ? card.xMin - gap - size.x : card.xMax + gap;
                if (x < screen.xMin + (commands ? 254 : 12))
                    continue;

                bool nearHud = x < screen.xMin + 254;
                float top = nearHud ? screen.yMin + 132 : screen.yMin + 66;
                float bottom = nearHud ? screen.yMax - 132 : screen.yMax - 94;
                float y = Mathf.Clamp(card.center.y - size.y / 2, top, bottom - size.y);
                var area = new Rect(new Vector2(x, y), size);
                // 回合按钮下方到牌堆之间的空白可用于后排角色。
                float rightMargin = area.yMin > screen.center.y + 62 ? 116 : 212;
                if (area.xMax > screen.xMax - rightMargin)
                    continue;

                int covered = 0;
                for (int i = 0; i < BoardState.Size; i++)
                    if (i != cell && board.BoundAt(i) != null && area.Overlaps(board.CardBounds(i)))
                        covered++;

                if (covered >= best)
                    continue;

                best = covered;
                Bounds = area;
                Anchor = new Vector2(left ? Width : 0, Mathf.Clamp((card.center.y - y) / Scale, 14, height - 14));
                if (best == 0)
                    return;
            }
        }
    }

    internal sealed partial class BoardOverlay
    {
        // 只在 Repaint 中绘制，沿用场上的卡图和字体，不创建按钮或射线命中区。
        internal void DrawTooltip(UnitTooltip tip)
        {
            var matrix = GUI.matrix;
            var alignment = label.alignment;
            GUI.matrix = matrix * Matrix4x4.TRS(tip.Bounds.position, Quaternion.identity, Vector3.one * tip.Scale);
            try
            {
                DrawTooltipPanel(tip);
            }
            finally
            {
                label.alignment = alignment;
                GUI.matrix = matrix;
            }
        }

        private void DrawTooltipPanel(UnitTooltip tip)
        {
            var rect = new Rect(Vector2.zero, tip.Bounds.size / tip.Scale);
            var unit = tip.Unit;
            var team = unit.OwnerId == 0 ? Coral : Jade;
            var shadow = rect;
            shadow.position += new Vector2(2, 5);
            Shape(shadow, Fade(Color.black, 0.46f), 0, 8);
            Shape(rect, Ink, 0, 7);
            Shape(rect, Bronze, 1.5f, 7);
            Diamond(tip.Anchor, 11, Ink);
            Diamond(tip.Anchor, 11, Brass, 1.5f);
            Diamond(tip.Anchor, 5, team);

            Vector2 At(float x, float y) => rect.position + new Vector2(x, y);
            void Field(float x, float y, float width, string value, Color color, int size = 14, bool bold = false)
            {
                Text(At(x + width / 2, y), width, value, color, size, bold);
            }
            void Divider(float y)
            {
                Line(At(16, y), At(rect.width - 16, y), Fade(Brass, 0.36f));
            }

            DrawPortrait(new Rect(At(15, 14), new Vector2(54, 70)), unit.Card, team);
            label.alignment = TextAnchor.MiddleLeft;
            Field(82, 27, 136, tip.Name, Paper, 20, true);
            label.alignment = TextAnchor.MiddleRight;
            Field(218, 27, 94, tip.Owner, team, 14, true);
            label.alignment = TextAnchor.MiddleLeft;
            Field(82, 56, 97, tip.Health, BoardView.HealthColor(unit), 15, true);
            Field(181, 56, 65, tip.Attack, Brass, 15, true);
            Field(250, 56, 66, tip.Armor, Armor, 15, true);
            float hp = Mathf.Clamp01((float)unit.CurrentHealth / Mathf.Max(1, unit.MaxHealth));
            Shape(new Rect(At(82, 74), new Vector2(230, 4)), Fade(team, 0.18f));
            Shape(new Rect(At(82, 74), new Vector2(230 * hp, 4)), team);

            label.alignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < tip.Labels.Length; i++)
            {
                float x = 14 + i * 75;
                Field(x, 106, 75, tip.Labels[i], Silver, 13);
                Field(x, 127, 75, tip.Values[i], Paper, 16, true);
            }
            Divider(145);
            label.alignment = TextAnchor.MiddleLeft;
            Field(16, 163, 75, tip.StatusTitle, Brass, 14, true);
            label.alignment = TextAnchor.MiddleRight;
            Field(100, 163, 212, tip.Hint, unit.IsSleeping || !unit.HasActionsLeft ? Coral : team, 14, true);
            label.alignment = TextAnchor.MiddleLeft;
            float y = 184;
            foreach (var status in tip.Statuses)
            {
                Field(16, y, 296, status, unit.Statuses.Count == 0 ? Silver : Paper);
                y += UnitTooltip.StatusHeight;
            }
            Divider(y - 5);
            Field(16, y + 12, 296, tip.SkillTitle, Brass, 14, true);
            y += 36;
            foreach (var skill in tip.Skills)
            {
                Field(16, y, 86, skill.name, Paper, 15, true);
                Field(108, y, 114, skill.target, Silver, 13);
                label.alignment = TextAnchor.MiddleRight;
                Field(222, y, 90, skill.cost, Jade, 14);
                label.alignment = TextAnchor.MiddleLeft;
                Field(16, y + 18, 296, skill.effects, Silver);
                y += UnitTooltip.SkillHeight;
            }
        }
    }
}
