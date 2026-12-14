using System.Collections.Generic;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 只管理选择界面。索引始终指向原单位的主动能力，不创建手牌或战斗指令。
    internal sealed class AbilityCarousel
    {
        internal const int None = -1, Previous = -2, Next = -3, Close = -4;
        private const float Duration = 0.20f;
        private static readonly Vector2 Middle = new(720, 426);
        internal static readonly Rect Face = new(-124, -192, 248, 384);
        internal readonly string Title, Source, SourceCardId, TurnHint, Cancel;
        internal readonly (string name, string cost, string targets, string effects, string blocked)[] Details;
        private readonly IReadOnlyList<AbilityDefinition> entries;
        private readonly IReadOnlyList<FailureReason> reasons;
        private int destination;
        private float start;
        private double startedAt;

        internal AbilityCarousel(UnitState unit, IReadOnlyList<AbilityDefinition> entries,
            IReadOnlyList<FailureReason> reasons, CombatText terms)
        {
            this.entries = entries;
            this.reasons = reasons;
            Title = terms.Text("test.chooseAbility");
            SourceCardId = unit.Card.CardId;
            Source = terms.Text("test." + SourceCardId) + "  #" + unit.Id + "     ·     " +
                terms.Text("test.range") + "  " + unit.AbilityRange + "     ·     " +
                terms.Text("test.attacks") + $"  {unit.AttacksLeft}/{unit.MaxAttacksPerTurn}";
            TurnHint = terms.Text("test.rotateAbility");
            Cancel = terms.Text("test.cancel") + "    Esc";
            Details = new (string, string, string, string, string)[Count];
            for (int i = 0; i < Count; i++)
            {
                var entry = entries[i];
                string error = reasons[i] == FailureReason.None ? null : terms.Text("fail." + reasons[i]);
                Details[i] = (terms.AbilityName(entry), terms.Cost(entry.Cost), terms.Targets(entry),
                    terms.Effects(entry), error);
            }
        }

        internal int Count => entries.Count;
        internal AbilityDefinition Entry(int index) => entries[index];
        internal FailureReason Reason(int index) => reasons[index];
        internal bool IsRotating => start != destination && Time.unscaledTimeAsDouble - startedAt < Duration;
        private float Position => Mathf.SmoothStep(start, destination,
            (float)(Time.unscaledTimeAsDouble - startedAt) / Duration);
        private int Wrap(int i) => (i % Count + Count) % Count;
        internal int Focus => Wrap(Mathf.FloorToInt(Position + 0.5f) + 1);
        internal int Visible => Mathf.Min(3, Count);

        // 保留未取模的转角，让最后一张也能沿同一方向平滑过渡到第一张。
        internal void Rotate(int direction)
        {
            if (Count <= 3 || direction == 0)
                return;

            start = Position;
            destination += direction < 0 ? -1 : 1;
            startedAt = Time.unscaledTimeAsDouble;
        }

        // 每帧只取最靠近正面的三个槽。边缘牌转到侧面、宽度归零后才切换内容。
        // 轨迹、投影宽度、倾角都由同一角度决定。两张时绕屏幕中线对称放置。
        internal int Slot(int slot, out Matrix4x4 matrix)
        {
            float position = Position;
            int first = Mathf.FloorToInt(position + 0.5f);
            float offset = first + slot - position - (Visible - 1) * 0.5f;
            float angle = offset * Mathf.PI / 3;
            float depth = Mathf.Cos(angle);
            float width = (1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(offset) - 1) * 2)) * (0.64f + 0.36f * depth);
            var center = Middle + new Vector2(Mathf.Sin(angle) * 334, (1 - depth) * 44);
            matrix = Matrix4x4.TRS(center, Quaternion.Euler(0, 0, offset * 4),
                new Vector3(width, 0.82f + 0.18f * depth, 1));
            return width < 0.03f ? None : Wrap(first + slot);
        }

        internal Vector2 Center(int index)
        {
            if (index == Close)
                return new Vector2(Middle.x, Count > 3 ? 766 : 704);
            if (Count > 3 && (index == Previous || index == Next))
                return Middle + Vector2.right * (index == Previous ? -464 : 464);

            for (int slot = 0; index >= 0 && slot < Visible; slot++)
                if (Slot(slot, out var matrix) == index)
                    return matrix.MultiplyPoint3x4(Vector3.zero);
            return new Vector2(-1, -1);
        }

        internal int Hit(Vector2 point)
        {
            if (Count > 3)
            {
                if ((point - Center(Previous)).sqrMagnitude <= 32 * 32)
                    return Previous;
                if ((point - Center(Next)).sqrMagnitude <= 32 * 32)
                    return Next;
            }
            if (new Rect(Center(Close) - new Vector2(82, 22), new Vector2(164, 44)).Contains(point))
                return Close;
            // 轮转期间允许反向滚动和取消，不把正在经过指针的下一张牌当作选择。
            if (IsRotating)
                return None;

            for (int slot = 0; slot < Visible; slot++)
            {
                int index = Slot(slot, out var matrix);
                if (index >= 0 && Face.Contains(matrix.inverse.MultiplyPoint3x4(point)))
                    return index;
            }
            return None;
        }
    }

    internal sealed partial class BoardOverlay
    {
        internal void DrawCarousel(Rect screen, AbilityCarousel carousel, Vector2 pointer)
        {
            var matrix = GUI.matrix;
            int hover = carousel.Hit(pointer);
            Shape(screen, Fade(new Color32(4, 8, 16, 255), 0.82f));
            var heading = new Vector2(screen.center.x, 136);
            Text(heading, 326, carousel.Title, Paper, 36, true, true);
            Text(heading + Vector2.up * 47, 560, carousel.Source, Brass, 17, true);
            for (int side = -1; side <= 1; side += 2)
            {
                var d = Vector2.right * side;
                Line(heading + d * 182, heading + d * 350, Fade(Brass, 0.48f));
                Diamond(heading + d * 175, 8, Brass, 1.5f);
                Diamond(heading + d * 350, 5, Brass);
            }

            try
            {
                for (int slot = 0; slot < carousel.Visible; slot++)
                {
                    int index = carousel.Slot(slot, out var transform);
                    if (index == AbilityCarousel.None)
                        continue;
                    GUI.matrix = matrix * transform;
                    DrawAbilityCard(carousel, index, index == hover);
                }
            }
            finally
            {
                GUI.matrix = matrix;
            }

            if (carousel.Count > 3)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int key = sign < 0 ? AbilityCarousel.Previous : AbilityCarousel.Next;
                    var center = carousel.Center(key);
                    Disc(center, 30, hover == key ? Bronze : Ink);
                    Disc(center, 30, Brass, 1.5f);
                    Disc(center, 25, Fade(Brass, 0.4f), 1);
                    var x = Vector2.right * sign * 6;
                    var y = Vector2.up * 11;
                    Line(center - x - y, center + x, Paper, 2.5f);
                    Line(center - x + y, center + x, Paper, 2.5f);
                }

                var dots = new Vector2(screen.center.x, 667);
                float spacing = Mathf.Min(26, 320f / carousel.Count);
                for (int i = 0; i < carousel.Count; i++)
                {
                    var p = dots + Vector2.right * (spacing * (i - (carousel.Count - 1) * 0.5f));
                    Diamond(p, 9, Brass, i == carousel.Focus ? 0 : 1);
                }
                Text(dots + Vector2.up * 35, 420, carousel.TurnHint, Silver, 16);
            }

            var cancel = carousel.Center(AbilityCarousel.Close);
            var button = Box(cancel, 164, 44);
            Shape(button, hover == AbilityCarousel.Close ? Bronze : Ink, 0, 5);
            Shape(button, Brass, 1, 5);
            Text(cancel, 150, carousel.Cancel, Paper, 17, true);
        }

        // 使用现有图集作衬景，配上能力专用的金属印章。缺图也可通过印章、名称和目标识别。
        private void DrawAbilityCard(AbilityCarousel carousel, int index, bool hover)
        {
            var data = carousel.Details[index];
            var id = carousel.Entry(index).EntryId;
            var (art, tint) = id switch
            {
                "shot" => ("channel", Jade),
                "heal" => ("ward", Brass),
                "cleanse" => ("aegis", Armor),
                "link" => ("pact", Coral),
                _ => (carousel.SourceCardId, Violet)
            };
            bool ready = data.blocked == null;
            bool focus = hover && ready;
            var edge = focus ? Paper : ready ? Brass : Bronze;
            var face = AbilityCarousel.Face;
            var origin = Vector2.zero;
            Shape(Box(Vector2.up * 8, face.width + 10, face.height + 12), Fade(Color.black, 0.56f), 0, 14);
            if (focus)
                Shape(Box(origin, face.width + 12, face.height + 12), Fade(tint, 0.42f), 6, 12);
            Shape(face, Ink, 0, 8);
            Shape(face, edge, focus ? 3 : 2, 8);
            Shape(Box(origin, 234, 370), Fade(Brass, 0.48f), 1, 4);
            var picture = Box(new Vector2(0, -83), 226, 196);
            var sprite = Artwork(art);
            if (!sprite && art != carousel.SourceCardId)
                sprite = Artwork(carousel.SourceCardId);
            if (sprite)
                DrawArtwork(picture, sprite, false);
            Shape(picture, Fade(Ink, !ready ? 0.74f : focus ? 0.02f : 0.18f));
            Shape(picture, edge, 1);
            DrawCorners(picture, 16, edge);

            var price = new Vector2(0, -166);
            Shape(Box(price, 114, 31), Ink, 0, 3);
            Shape(Box(price, 114, 31), Bronze, 1, 3);
            Text(price, 104, data.cost, ready ? Jade : Silver, 17, true);
            DrawAbilitySeal(new Vector2(0, picture.yMax), id, ready ? tint : Silver);
            Text(new Vector2(0, 69), 212, data.name, ready ? Paper : Silver, 27, true);
            Text(new Vector2(0, 101), 210, data.targets, ready ? tint : Silver, 17, true);
            Text(new Vector2(0, 131), 216, data.effects, ready ? Paper : Silver, 16);
            if (ready)
            {
                var foot = new Vector2(0, 162);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var d = Vector2.right * sign;
                    Line(foot + d * 12, foot + d * 77, Fade(Brass, 0.45f));
                    Diamond(foot + d * 77, 4, Bronze);
                }
                Diamond(foot, 9, edge, 1);
                Diamond(foot, 4, tint);
            }
            else
                Text(new Vector2(0, 161), 210, data.blocked, Coral, 15, true);
        }

        private static void DrawAbilitySeal(Vector2 at, string id, Color tint)
        {
            Disc(at, 30, Ink);
            Disc(at, 30, Brass, 1.5f);
            Disc(at, 25, Fade(tint, 0.6f), 1);
            var x = Vector2.right;
            var y = Vector2.up;
            switch (id)
            {
                case "shot":
                    Diamond(at, 19, tint, 2);
                    Line(at - x * 17, at + x * 17, tint, 2);
                    Line(at - y * 17, at + y * 17, tint, 2);
                    Diamond(at, 7, Paper);
                    break;
                case "heal":
                    Diamond(at, 24, tint, 1);
                    Shape(Box(at, 7, 23), tint);
                    Shape(Box(at, 23, 7), tint);
                    break;
                case "cleanse":
                    Disc(at + y, 14, tint);
                    Disc(at - y * 5 + x * 5, 12, Ink);
                    Diamond(at + x * 6 - y * 6, 8, Paper);
                    break;
                case "link":
                    Diamond(at - x * 7, 16, tint, 2);
                    Diamond(at + x * 7, 16, Brass, 2);
                    break;
                default:
                    Diamond(at, 22, tint, 1);
                    Shape(Box(at, 33, 16), tint, 2, 8);
                    Disc(at, 5, Paper);
                    break;
            }
        }
    }
}
