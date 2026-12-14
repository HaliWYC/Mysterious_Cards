using System;
using System.Collections.Generic;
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
            var visible = slot;
            if (index + 1 < count)
                visible.width -= Overlap;
            var rotation = Quaternion.Euler(0, 0, Angle(index, count, false));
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

        internal void DrawHands(Rect screen, IReadOnlyList<HandCard> hand, int opponents, int hovered, int draggedId,
            float lift, bool[] playable, Texture2D back, Func<string, string> text, string blocked)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            var matrix = GUI.matrix;
            Rect Place(Rect slot, float angle)
            {
                var rotation = Quaternion.Euler(0, 0, angle);
                GUI.matrix = matrix * Matrix4x4.TRS(slot.center, rotation, Vector3.one);
                return Box(Vector2.zero, slot.width, slot.height);
            }

            for (int i = 0; i < opponents; i++)
            {
                var rect = Place(HandFan.Slot(screen, i, opponents, true), HandFan.Angle(i, opponents, true));
                var inner = HandFrame(rect, Bronze);
                if (back)
                {
                    // 取牌背中段的罗盘，按原图比例把眼睛留在屏幕内。
                    var art = inner;
                    art.yMin = art.yMax - Mathf.Min(inner.height, inner.width * back.height / back.width * 0.56f);
                    Graphics.DrawTexture(art, back, new Rect(0, 0.43f, 1, 0.56f), 0, 0, 0, 0, GUI.color,
                        UnityEngine.UI.Graphic.defaultGraphicMaterial);
                }
                else
                    Diamond(new Vector2(0, 39), 12, Bronze, 2);
                Shape(inner, Bronze, 1);
            }

            for (int i = 0; i < hand.Count; i++)
            {
                var slot = HandFan.Slot(screen, i, hand.Count, false, lift);
                var rect = Place(slot, HandFan.Angle(i, hand.Count, false));
                var copy = hand[i];
                // 角色的眼睛在图像中上部，收起时多留一截画面到屏外。魔法图案保持居中。
                rect.height += copy.Card is UnitDefinition ? Mathf.Lerp(52, 20, lift / HandFan.Rise) : 20;
                var tint = playable[i] ? Brass : Bronze;
                var inner = HandFrame(rect, i == hovered ? Paper : tint);
                DrawPortrait(inner, copy.Card, Bronze, draggedId >= 0);
                if (draggedId >= 0)
                    Shape(rect, Fade(Ink, copy.Id == draggedId ? 0.90f : 0.68f), 0, 3);
                else if (!playable[i])
                    Shape(inner, Fade(Ink, 0.32f));

                GUI.matrix = matrix;
                DrawCosts(HandFan.CostCenter(screen, i, hand.Count, lift, false),
                    HandFan.CostCenter(screen, i, hand.Count, lift, true), copy.Card);
            }
            GUI.matrix = matrix;

            if (draggedId < 0 && hovered >= 0 && hovered < hand.Count)
            {
                var slot = HandFan.Slot(screen, hovered, hand.Count, false);
                DrawRaisedHand(slot.center.x, screen.yMax - 106, hand[hovered].Card, text, blocked);
            }
        }

        private static Rect HandFrame(Rect rect, Color tint)
        {
            Shape(Box(rect.center + new Vector2(0, 2), rect.width + 8, rect.height + 7), Fade(Color.black, 0.4f), 0, 6);
            Shape(rect, Ink, 0, 3);
            Shape(rect, tint, 1.5f, 3);
            return Box(rect.center, rect.width - 8, rect.height - 8);
        }

        internal void DrawCosts(Rect face, CardDefinition card)
        {
            DrawCosts(HandFan.CostCenter(face, false), HandFan.CostCenter(face, true), card);
        }

        // 只读取出牌时一次性支付的费用。场上主动技能的灵性由技能按钮单独显示。
        private void DrawCosts(Vector2 gold, Vector2 spirit, CardDefinition card)
        {
            Diamond(gold, 22, Ink);
            Diamond(gold, 20, Brass, 1.5f);
            Disc(spirit, 13, Ink);
            Disc(spirit, 12, Jade, 1.5f);
            DrawCostNumber(gold, card.BaseCost.Gold, Brass);
            DrawCostNumber(spirit, card.BaseCost.Spirituality, Jade);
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

        private void DrawRaisedHand(float x, float bottom, CardDefinition card, Func<string, string> text, string blocked)
        {
            float warning = string.IsNullOrEmpty(blocked) ? 0 : 24;
            var rect = new Rect(x - 100, bottom - 312 - warning, 200, 312 + warning);
            var inner = HandFrame(rect, Brass);
            var face = new Rect(inner.x, inner.y, inner.width, 252);
            DrawFace(card, face, Brass, false);
            DrawCosts(rect, card);
            string name = text("test." + card.CardId);
            if (card is UnitDefinition unit)
                DrawCaption(face, name, Paper, unit.BaseAttack, unit.BaseArmor, unit.BaseMaxHealth, Color.white);
            else
                Text(new Vector2(x, face.yMax - 20), face.width - 8, name, Paper, 20, true, true);

            label.fontSize = 15;
            label.fontStyle = FontStyle.Normal;
            label.normal.textColor = Paper;
            label.wordWrap = true;
            GUI.Label(new Rect(inner.x + 4, face.yMax, inner.width - 8, inner.yMax - face.yMax - warning),
                text("test." + card.CardId + ".desc"), label);
            label.wordWrap = false;
            if (warning > 0)
                Text(new Vector2(x, inner.yMax - 14), inner.width - 8, blocked, Coral, 14, true);
        }
    }
}
