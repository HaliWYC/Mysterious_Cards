using System.Collections.Generic;
using System.Linq;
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
        internal readonly Rect Face;
        internal readonly bool ScryLayout, ProgressChanges, Opening;
        internal int Selected = None;
        internal readonly string SelectionHint;
        internal readonly string ProgressNote;
        internal readonly CardDefinition SourceCard;
        internal readonly string Title, Source, SourceCardId, TurnHint, Cancel;
        internal readonly string Correct, Incorrect, RepeatMiss, Cooldown, Digestion;
        internal sealed class CardInfo
        {
            internal string name, cost, targets, text, blocked, usage;
            internal string success, failure, hitTime, missTime;
        }

        internal readonly CardInfo[] Details;
        private readonly IReadOnlyList<AbilityDefinition> entries;
        private readonly IReadOnlyList<FailureReason> reasons;
        private int destination;
        private float start;
        private double startedAt;

        internal AbilityCarousel(UnitState unit, IReadOnlyList<AbilityDefinition> entries,
            IReadOnlyList<FailureReason> reasons, CombatText terms, string openingSide = null)
        {
            this.entries = entries;
            this.reasons = reasons;
            Title = terms.Text("test.chooseAbility");
            SourceCard = unit.Card;
            SourceCardId = unit.Card.CardId;
            Source = terms.UnitName(unit) + "  #" + unit.Id + "     ·     " +
                terms.Text("test.range") + "  " + unit.DisplayRange + "     ·     " +
                terms.Text("test.attacks") + $"  {unit.AttacksLeft}/{unit.MaxAttacksPerTurn}";
            ScryLayout = entries.Count <= 3 && entries.Any(a => a.IsScry);
            ProgressChanges = unit.ScryAffectsDigestion;
            ProgressNote = terms.Text(unit.DigestionComplete ? "test.advanceLocked" : "test.scryIndependent");
            Face = ScryLayout ? new Rect(-170, -256, 340, 512) : new Rect(-124, -192, 248, 384);
            if (ScryLayout)
            {
                Correct = terms.Text("test.correct");
                Incorrect = terms.Text("test.incorrect");
                RepeatMiss = terms.Text("test.repeatMiss");
                Cooldown = terms.Text("keyword.Cooldown");
                Digestion = terms.Text("test.digestionProgress");
                Source = terms.UnitName(unit) + "    ·    " + Digestion + $" {unit.Digestion}/{unit.DigestionLimit}    ·    " +
                    (ProgressChanges ? string.Format(terms.Text("test.scryChain"), unit.ConsecutiveFailures) : ProgressNote);
            }
            if (entries.Any(a => a.ChargeCost > 0))
                Source += "    ·    " + terms.ChargeBalance(unit);
            TurnHint = terms.Text(ScryLayout ? "test.scryOnce" : "test.rotateAbility");
            Cancel = terms.Text("test.cancel") + "    Esc";
            Opening = openingSide != null;
            if (Opening)
            {
                Title = string.Format(terms.Text("test.openSeer"), openingSide);
                Source = terms.Text("test.openSeerHint");
                TurnHint = terms.Text("test.seerPick");
                SelectionHint = terms.Text("test.seerChosen");
                Cancel = terms.Text("test.lockSeer");
            }
            Details = new CardInfo[Count];
            for (int i = 0; i < Count; i++)
            {
                var entry = entries[i];
                string error = reasons[i] == FailureReason.None ? null : terms.Text("fail." + reasons[i]);
                if (reasons[i] == FailureReason.ScryCooldown)
                    error = terms.ScryTime(unit.ScryCooldown(entry.EntryId));
                var desc = terms.Description(unit.Card, entry, unit);
                var info = new CardInfo
                {
                    name = terms.AbilityName(entry), cost = terms.Cost(entry.Cost, entry.ChargeCost), targets = terms.Targets(entry),
                    text = desc.text, blocked = error, success = desc.success, failure = desc.failure
                };
                if (!entry.IsScry && ScryLayout)
                {
                    if (entry.ConjuresKnives)
                        info.targets = terms.Text("test.range") + " " + entry.Range;
                    else
                        info.targets += "    ·    " + terms.Text("test.range") + " " + unit.RangeFor(entry);
                    info.usage = terms.Text(entry.ChargeCost > 0 ? "keyword.Charge.desc" : "test.throwRules");
                }
                if (entry.IsScry)
                {
                    var effect = entry.Effects[0];
                    string Turns(int turns) => string.Format(terms.Text("test.scryTurns"), turns);
                    info.hitTime = Turns(effect.SuccessCooldown);
                    info.missTime = Turns(effect.FailureCooldown);
                    if (entry.IsDream)
                        info.usage = terms.ScryRates(entry);
                }
                Details[i] = info;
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
            if (ScryLayout)
            {
                matrix = Matrix4x4.Translate(new Vector3(720 + (slot - (Count - 1) * 0.5f) * 384, 440));
                return slot;
            }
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
                return new Vector2(Middle.x, ScryLayout ? 800 : Count > 3 ? 766 : 704);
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
            var heading = new Vector2(screen.center.x, carousel.ScryLayout ? 88 : 136);
            if (carousel.ScryLayout)
                Shape(Box(heading + Vector2.up * 16, 594, 105), Fade(Ink, 0.94f), 0, 9);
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

            if (carousel.ScryLayout)
            {
                string hint = carousel.Selected < 0 ? carousel.TurnHint :
                    string.Format(carousel.SelectionHint, carousel.Details[carousel.Selected].name);
                Text(new Vector2(720, 741), 680, hint, carousel.Selected < 0 ? Silver : Jade, 18, true);
            }
            var cancel = carousel.Center(AbilityCarousel.Close);
            var button = Box(cancel, 164, 44);
            if (carousel.Opening)
            {
                bool chosen = carousel.Selected >= 0;
                Shape(button, chosen ? hover == AbilityCarousel.Close ? Paper : Brass : Ink, 0, 5);
                Shape(button, chosen ? Brass : Silver, 1, 5);
                Text(cancel, 150, carousel.Cancel, chosen ? Ink : Silver, 18, true);
                return;
            }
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
                "cardThrow" => (carousel.SourceCardId, Coral),
                "readHand" => ("insight", Jade),
                "dream" => ("pact", Violet),
                "pendulum" => ("veil", Violet),
                "shot" => ("channel", Jade),
                "heal" => ("ward", Brass),
                "cleanse" => ("aegis", Armor),
                "link" => ("pact", Coral),
                _ => (carousel.SourceCardId, Violet)
            };
            bool ready = data.blocked == null;
            bool chosen = carousel.Selected == index;
            bool focus = (chosen || hover) && ready;
            var edge = chosen ? Jade : focus ? Paper : ready ? Brass : Bronze;
            var face = carousel.Face;
            var origin = Vector2.zero;
            Shape(Box(Vector2.up * 8, face.width + 10, face.height + 12), Fade(Color.black, 0.56f), 0, 14);
            if (focus)
                Shape(Box(origin, face.width + 12, face.height + 12), Fade(chosen ? Jade : tint, 0.42f), 6, 12);
            Shape(face, Ink, 0, 8);
            Shape(face, edge, focus ? 3 : 2, 8);
            Shape(Box(origin, face.width - 14, face.height - 14), Fade(Brass, 0.48f), 1, 4);
            var picture = carousel.ScryLayout ? Box(new Vector2(0, -169), 318, 152) :
                Box(new Vector2(0, -83), 226, 196);
            var sprite = art == carousel.SourceCardId ? Portrait(carousel.SourceCard) : Artwork(art);
            if (!sprite)
                sprite = Portrait(carousel.SourceCard);
            if (sprite)
                DrawArtwork(picture, sprite, false);
            Shape(picture, Fade(Ink, !ready ? 0.74f : focus ? 0.02f : 0.18f));
            Shape(picture, edge, 1);
            DrawCorners(picture, 16, edge);

            var price = new Vector2(0, picture.yMin + 16);
            Shape(Box(price, 114, 31), Ink, 0, 3);
            Shape(Box(price, 114, 31), Bronze, 1, 3);
            Text(price, 104, data.cost, ready ? Jade : Silver, 17, true);
            DrawAbilitySeal(new Vector2(0, picture.yMax), id, ready ? tint : Silver);
            if (carousel.ScryLayout)
            {
                if (carousel.Entry(index).IsScry)
                    DrawScryDescription(carousel, index, ready, edge);
                else
                {
                    Text(new Vector2(0, -37), 292, data.name, ready ? Paper : Silver, 26, true);
                    Paragraph(Box(new Vector2(0, 8), 294, 52), data.text, Paper, 17);
                    Text(new Vector2(0, 68), 290, data.targets, tint, 18, true);
                    Line(new Vector2(-145, 118), new Vector2(145, 118), Fade(Brass, 0.45f));
                    Paragraph(Box(new Vector2(0, 165), 285, 64), data.usage, Silver, 16);
                    if (!ready)
                        Text(new Vector2(0, 224), 300, data.blocked, Coral, 16, true);
                }
                return;
            }
            Text(new Vector2(0, 69), 212, data.name, ready ? Paper : Silver, 27, true);
            Text(new Vector2(0, 101), 210, data.targets, ready ? tint : Silver, 17, true);
            Paragraph(Box(new Vector2(0, 134), 214, 42), data.text, ready ? Paper : Silver, 16);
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

        private void DrawScryDescription(AbilityCarousel carousel, int index, bool ready, Color edge)
        {
            var data = carousel.Details[index];
            Text(new Vector2(0, -37), 292, data.name, ready ? Paper : Silver, 26, true);
            Paragraph(Box(new Vector2(0, 4), 296, 46), data.text, Paper, 17);

            // 用同一组列标签对齐成功、失败与连续失败，关键词释义留在英雄详情里。
            var alignment = label.alignment;
            label.alignment = TextAnchor.MiddleLeft;
            Text(new Vector2(-111, 51), 70, carousel.Correct, Jade, 15, true);
            Text(new Vector2(-111, 89), 70, carousel.Incorrect, Coral, 15, true);
            Paragraph(new Rect(-73, 32, 219, 38), data.success, Paper);
            Paragraph(new Rect(-73, 70, 219, 38), data.failure, Paper);
            Line(new Vector2(-145, 118), new Vector2(145, 118), Fade(Brass, 0.45f));
            Text(new Vector2(-108, 165), 77, carousel.Cooldown, Silver, 15);
            Text(new Vector2(-108, 193), 77, carousel.Digestion, Silver, 15);
            label.alignment = alignment;

            void Column(float x, string outcome, string time, string progress, Color color)
            {
                Text(new Vector2(x, 138), 70, outcome, color, 14, true);
                Text(new Vector2(x, 165), 70, time, Paper, 15);
                Text(new Vector2(x, 193), 70, progress, color, 17, true);
            }
            bool dream = carousel.Entry(index).IsDream;
            string reward = dream ? "+" + carousel.Entry(index).Effects[0].Amount : "+1";
            Column(-33, carousel.Correct, data.hitTime, carousel.ProgressChanges ? reward : "0", Jade);
            Column(38, carousel.Incorrect, data.missTime, "0", Paper);
            Column(111, carousel.RepeatMiss, data.missTime, carousel.ProgressChanges && !dream ? "-1" : "0", Coral);
            if (dream && ready)
                Text(new Vector2(0, 224), 294, data.usage, Violet, 15, true);
            else if (ready)
            {
                Line(new Vector2(-75, 224), new Vector2(-12, 224), Fade(edge, 0.54f));
                Diamond(new Vector2(0, 224), 8, edge);
                Line(new Vector2(12, 224), new Vector2(75, 224), Fade(edge, 0.54f));
            }
            else
                Text(new Vector2(0, 224), 300, data.blocked, Coral, 16, true);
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
                case "dream":
                    Disc(at - x * 3, 15, tint);
                    Disc(at + x * 3 - y * 5, 13, Ink);
                    Diamond(at + x * 9 - y * 6, 10, Paper);
                    break;
                case "crisisSense":
                    Diamond(at, 32, tint, 2);
                    Shape(Box(at, 36, 18), Paper, 2, 9);
                    Disc(at, 6, tint);
                    Disc(at, 3, Ink);
                    break;
                case "cardThrow":
                    Shape(Box(at, 22, 28), Paper, 0, 3);
                    Diamond(at, 10, tint);
                    break;
                case "agile":
                    for (int i = 0; i < 3; i++)
                        Line(at - x * (16 - 3 * i) + y * (6 * i - 2), at + x * (12 - 4 * i) + y * (6 * i - 11), tint, 3);
                    Diamond(at + x * 12 + y * 2, 8, Paper);
                    break;
                case "pendulum":
                    Line(at - y * 17, at + y * 3, tint, 2);
                    Diamond(at + y * 8, 14, tint);
                    Diamond(at + y * 8, 6, Paper);
                    break;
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
