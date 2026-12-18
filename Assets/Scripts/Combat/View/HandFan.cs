using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 升起时沿每张牌自己的纵轴延长可见部分，底边不动，重叠处的分界线也不横移。
    internal static class HandFan
    {
        internal const float Rise = 48;
        private const float Overlap = 9;

        private static float Offset(int index, int count)
        {
            return (2 * index - count + 1) / Mathf.Max(5f, count - 1);
        }

        internal static float Angle(int index, int count, bool opponent)
        {
            return Offset(index, count) * (opponent ? -6 : 6);
        }

        internal static Rect Slot(Rect screen, int index, int count, bool opponent, float lift = 0)
        {
            float step = Mathf.Min(opponent ? 76 : 99, (opponent ? 520f : 792f) / Mathf.Max(1, count - 1));
            float x = screen.center.x + (index - (count - 1) * 0.5f) * step;
            float t = Offset(index, count);
            if (opponent)
                return new Rect(x - 41, screen.yMin + 23 - 5 * t * t - 104, 82, 104);

            // 底端多留七个像素至屏外，旋转后的牌角仍覆盖到屏幕底边。
            float visible = 50 - 6 * t * t;
            // 满手时压缩牌宽，右上费用仍在自己的可见区域内。
            float width = step + Overlap;
            var slot = new Rect(x - width / 2, screen.yMax - visible, width, visible + 7);
            var center = slot.center;
            slot.height += lift;
            var rotation = Quaternion.Euler(0, 0, Angle(index, count, false));
            slot.center = center + (Vector2)(rotation * Vector2.down) * (lift / 2);
            return slot;
        }

        internal static Vector2 CostCenter(Rect face, bool spirit)
        {
            const float inset = 17;
            return new Vector2(spirit ? face.xMax - inset : face.xMin + inset, face.yMin + inset);
        }

        // 随手牌旋转角标的位置，数字始终朝上。右侧被下一张遮住的部分不参与布局。
        internal static Vector2 CostCenter(Rect screen, int index, int count, float lift, bool spirit)
        {
            var slot = Slot(screen, index, count, false, lift);
            return CostCenter(slot, Angle(index, count, false), index + 1 < count, spirit);
        }

        internal static Vector2 CostCenter(Rect slot, float angle, bool overlapped, bool spirit)
        {
            var visible = slot;
            if (overlapped)
                visible.width -= Overlap;
            var rotation = Quaternion.Euler(0, 0, angle);
            return slot.center + (Vector2)(rotation * (CostCenter(visible, spirit) - slot.center));
        }

        // 从最后绘制的一张开始，逆旋转到各自的局部矩形，牌角和重叠处都按可见牌命中。
        internal static int Hit(Rect screen, Vector2 point, int count, float lift = 0)
        {
            if (!screen.Contains(point) || point.y < screen.yMax - 58 - lift)
                return -1;

            for (int i = count - 1; i >= 0; i--)
            {
                var slot = Slot(screen, i, count, false, lift);
                var local = Quaternion.Euler(0, 0, -Angle(i, count, false)) * (point - slot.center);
                if (slot.Contains(slot.center + (Vector2)local))
                    return i;
            }
            return -1;
        }
    }

    internal sealed partial class BoardOverlay
    {
        private static readonly Color Bronze = new Color32(163, 120, 70, 255);
        private const float HandBorder = 4;

        internal void DrawHands(Rect screen, PlayerState owner, int opponents, int hovered, int draggedId,
            float lift, bool[] playable, Texture2D back, CombatText terms)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            var matrix = GUI.matrix;
            Rect Place(Rect face, float angle, float widthScale = 1)
            {
                GUI.matrix = matrix * Matrix4x4.TRS(face.center, Quaternion.Euler(0, 0, angle),
                    new Vector3(widthScale, 1, 1));
                return Box(Vector2.zero, face.width, face.height);
            }

            for (int i = 0; i < opponents; i++)
            {
                var face = DrawSlot(screen, i, opponents, true, 0, out float angle, out float progress);
                if (progress <= 0)
                    break;
                // 对手的飞牌全程只读取牌背。收进上沿时再把罗盘移到可见处。
                DrawHandBack(Place(face, angle), back, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.76f, 1, progress)));
            }

            var hand = owner.Hand;
            for (int i = 0; i < hand.Count; i++)
            {
                var copy = hand[i];
                var face = DrawSlot(screen, i, hand.Count, false, lift, out float angle, out float progress);
                if (progress <= 0)
                    break;
                float flip = Mathf.InverseLerp(0.18f, 0.52f, progress);
                float width = Mathf.Max(0.025f, Mathf.Abs(Mathf.Cos(Mathf.PI * flip)));
                var rect = Place(face, angle, width);
                if (flip < 0.5f)
                {
                    DrawHandBack(rect, back, 0);
                    continue;
                }

                float dim = draggedId >= 0 ? (copy.Id == draggedId ? 0.90f : 0.68f) :
                    playable[i] ? 0 : 0.32f * Mathf.InverseLerp(0.78f, 1, progress);
                // 专属框用满牌槽宽度，向屏幕下方延伸。徽记、费用和手势保留原来的上沿。
                var frame = Box(rect.center, rect.width, rect.width / CardManager.PathwayFrameAspect);
                frame.y = rect.y - 6 * Mathf.InverseLerp(0.76f, 1, progress);
                bool pathway = portraitFrames.TryDrawPathway(frame, copy.Card, Portrait(copy.Card), hot: i == hovered, dim: dim);
                if (!pathway)
                {
                    var tint = playable[i] ? Brass : Bronze;
                    var inner = HandFrame(rect, i == hovered ? Paper : tint);
                    // 只平移已滑出画面的部分，让收起时仍可看到人物眼睛或法术主体。
                    float hidden = Mathf.Max(0, face.yMax - screen.yMax - 10);
                    DrawPortrait(inner, copy.Card, Bronze, draggedId >= 0,
                        hidden * (copy.Card is UnitDefinition ? 0.25f : 0.45f));
                    if (dim > 0)
                        Shape(draggedId >= 0 ? rect : inner, Fade(Ink, dim), 0, 3);
                }

                var at = new Vector2(rect.center.x - 4, pathway ? frame.yMin + frame.height * 0.24f : rect.yMin + 17);
                if (copy.IsSealed)
                {
                    // 锁定标记留在两枚费用之间，收起手牌时也能看到。
                    Disc(at, 13, Ink);
                    Disc(at, 12, Coral, 1.5f);
                    Shape(Box(at - Vector2.up * 3, 9, 10), Coral, 2, 4);
                    Shape(Box(at + Vector2.up * 3, 14, 10), Coral, 0, 2);
                    Disc(at + Vector2.up * 3, 2, Ink);
                }
                else if (owner.CounterCount(copy.Card.CardType) > 0)
                {
                    Disc(at, 12, Ink);
                    Disc(at, 11, Coral, 1.5f);
                    Line(at + new Vector2(-5, -5), at + new Vector2(5, 5), Coral, 3);
                    Line(at + new Vector2(-5, 5), at + new Vector2(5, -5), Coral, 3);
                }
                GUI.matrix = matrix;
                if (flip >= 1)
                    DrawCosts(HandFan.CostCenter(face, angle, i + 1 < hand.Count, false),
                        HandFan.CostCenter(face, angle, i + 1 < hand.Count, true), copy.Card);
            }
            GUI.matrix = matrix;
            if (ShowingOverflow)
            {
                DrawOverflow(screen, back, false, otherOverflow, drawAge - HandDuration(OtherDraws));
                DrawOverflow(screen, back, true, ownOverflow, drawAge - HandDuration(OwnDraws));
            }
            if (ShowingCountered)
                DrawCountered(screen, terms.Text("keyword.Counter"));
            if (vanished.Count > 0)
                DrawVanished(screen, terms.Text("keyword.Evanescent"));
        }

        private static void DrawHandBack(Rect rect, Texture2D back, float crop)
        {
            var inner = HandFrame(rect, Bronze);
            if (back)
            {
                var art = inner;
                float height = Mathf.Min(inner.height, inner.width * back.height / back.width * 0.56f);
                art.yMin = Mathf.Lerp(inner.yMin, inner.yMax - height, crop);
                Graphics.DrawTexture(art, back, new Rect(0, crop * 0.43f, 1, 1 - crop * 0.44f), 0, 0, 0, 0,
                    GUI.color, UnityEngine.UI.Graphic.defaultGraphicMaterial);
            }
            else
                Diamond(Vector2.up * (39 * crop), 12, Bronze, 2);
            Shape(inner, Bronze, 1);
        }

        private static Rect HandFrame(Rect rect, Color tint)
        {
            Shape(Box(rect.center + new Vector2(0, 2), rect.width + 8, rect.height + 7), Fade(Color.black, 0.4f), 0, 6);
            Shape(rect, Ink, 0, 3);
            Shape(rect, tint, 1.5f, 3);
            return Box(rect.center, rect.width - 2 * HandBorder, rect.height - 2 * HandBorder);
        }

        internal void DrawCosts(Rect face, CardDefinition card)
        {
            DrawCosts(HandFan.CostCenter(face, false), HandFan.CostCenter(face, true), card);
        }

        // 只读取出牌时一次性支付的费用。场上主动技能的灵性由技能按钮单独显示。
        private void DrawCosts(Vector2 gold, Vector2 spirit, CardDefinition card)
        {
            DrawCost(gold, card, false);
            DrawCost(spirit, card, true);
        }

        private void DrawCost(Vector2 center, CardDefinition card, bool spirit, float opacity = 1)
        {
            var fill = Fade(Ink, opacity);
            var tint = Fade(spirit ? Jade : Brass, opacity);
            if (spirit)
            {
                Disc(center, 13, fill);
                Disc(center, 12, tint, 1.5f);
            }
            else
            {
                Diamond(center, 22, fill);
                Diamond(center, 20, tint, 1.5f);
            }
            DrawCostNumber(center, spirit ? card.BaseCost.Spirituality : card.BaseCost.Gold, tint);
        }

        // 角标不随扇形旋转。数字共用牌面的内置字体，按同一中心排版，双位数缩小以避开菱形边线。
        private readonly GUIStyle costLabel = new()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
#if UNITY_EDITOR_OSX
            // Unity 6000.6 的 macOS Game 视图中，内置粗体数字的可见字形比行框中心偏左。
            contentOffset = new Vector2(1.25f, 0),
#endif
        };

        private void DrawCostNumber(Vector2 center, int value, Color color)
        {
            costLabel.fontSize = value < 10 ? 16 : 12;
            costLabel.normal.textColor = color;
            content.text = value.ToString();
            GUI.Label(Box(center, 24, 24), content, costLabel);
        }
    }
}
