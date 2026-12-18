using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    internal sealed partial class BoardOverlay
    {
        private const float RevealTime = 0.34f;
        private const float HoldTime = 0.44f;
        private const float RipTime = 0.12f;
        private const float FallTime = 0.42f;
        private const float TearDuration = RevealTime + HoldTime + RipTime + FallTime;

        internal Material TearMaterial { get; set; }
        private static readonly int CropId = Shader.PropertyToID("_Crop");
        private static readonly int PieceId = Shader.PropertyToID("_Piece");

        // 已打出的牌在战场中央正面亮出，沿用满手弃牌的裂口与两半下落轨迹。
        private void DrawCountered(Rect screen, string caption)
        {
            if (drawAge >= TearDuration)
                return;

            float flight = Mathf.SmoothStep(0, 1, drawAge / RevealTime);
            var center = screen.center + Vector2.up * (64 * (1 - flight));
            var size = PortraitSize(Mathf.Lerp(125, 185, flight));
            float height = DrawTearingCard(countered, drawAge, center, size, 0);

            float alpha = Mathf.InverseLerp(TearDuration, TearDuration - FallTime, drawAge);
            var badge = Box(center - Vector2.up * (height / 2 + 23), 132, 32);
            Shape(badge, Fade(Ink, 0.95f * alpha), 0, 5);
            Shape(badge, Fade(Coral, alpha), 1.5f, 5);
            Text(badge.center, 120, caption, Fade(Paper, alpha), 18, true);
        }

        private void DrawVanished(Rect screen, string caption)
        {
            if (drawAge >= TearDuration)
                return;

            float lift = Mathf.SmoothStep(0, 1, drawAge / RevealTime);
            float inset = Mathf.Lerp(20, 134, lift);
            var center = new Vector2(screen.center.x, vanishedFromBelow ? screen.yMax - inset : screen.yMin + inset);
            float gap = Mathf.Min(110, (screen.width - 160) / Mathf.Max(1, vanished.Count - 1));
            float height = 129;
            for (int i = 0; i < vanished.Count; i++)
            {
                float x = (i - (vanished.Count - 1) * 0.5f) * gap;
                height = Mathf.Max(height, DrawTearingCard(vanished[i].Card, drawAge,
                    center + Vector2.right * x, PortraitSize(129), 0));
            }
            float alpha = Mathf.InverseLerp(TearDuration, TearDuration - FallTime, drawAge);
            var badge = Box(center + Vector2.up * ((height/2 + 19.5f) * (vanishedFromBelow ? -1 : 1)), 112, 29);
            Shape(badge, Fade(Ink, 0.95f * alpha), 0, 5);
            Shape(badge, Fade(Brass, alpha), 1.5f, 5);
            Text(badge.center, 106, caption, Fade(Paper, alpha), 17, true);
        }

        // 溢出牌已经弃置，双方都能看到。它只在牌库一侧展示，不占手牌槽或点击区域。
        private void DrawOverflow(Rect screen, Texture2D back, bool lower, List<HandCard> cards, float elapsed)
        {
            if (elapsed <= 0 || elapsed >= cards.Count * TearDuration)
                return;

            int index = Mathf.FloorToInt(elapsed / TearDuration);
            var card = cards[index].Card;
            float age = elapsed - index * TearDuration;
            float flight = Mathf.SmoothStep(0, 1, age / RevealTime);
            float flip = Mathf.InverseLerp(0.06f, RevealTime - 0.04f, age);
            var center = DeckCenter(screen, lower) + new Vector2(-187, lower ? -164 : 164) * flight;
            center.y += (lower ? -1 : 1) * 34 * (4 * flight * (1 - flight));
            var size = PortraitSize(Mathf.Lerp(DeckSize.y, 185, flight));
            float angle = DeckAngle(lower) * (1 - flight);
            DrawTearingCard(card, age, center, size, angle, flip, back);
        }

        private float DrawTearingCard(CardDefinition card, float age, Vector2 center, Vector2 size,
            float angle, float flip = 1, Texture2D back = null)
        {
            float width = Mathf.Max(0.025f, Mathf.Abs(Mathf.Cos(Mathf.PI * flip)));
            float rip = Mathf.InverseLerp(RevealTime + HoldTime, RevealTime + HoldTime + RipTime, age);
            float fall = Mathf.InverseLerp(TearDuration - FallTime, TearDuration, age);
            float alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.32f, 1, fall));
            var face = Box(Vector2.zero, size.x, size.y);
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                if (flip < 0.5f)
                {
                    GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, angle), new Vector3(width, 1, 1));
                    DrawHandBack(face, back, 0);
                    return face.height;
                }

                var sprite = Artwork(card.CardId);
                if (portraitFrames.CanDrawPathway(card, sprite))
                    face = CardManager.PathwayAround(face);
                bool split = rip > 0;
                for (int side = split ? -1 : 0; side <= 1; side += 2)
                {
                    // 上缘先分开，两半向外翻转，略有先后地落下。
                    float spread = 1 - (1 - fall) * (1 - fall);
                    var offset = new Vector2(side * (rip * 1.5f + 52 * spread),
                        (side < 0 ? 83 : 64) * fall * fall - 13 * spread);
                    float tilt = angle + side * (rip + 21 * fall);
                    GUI.matrix = matrix * Matrix4x4.TRS(center + offset, Quaternion.Euler(0, 0, tilt),
                        new Vector3(width, 1, 1));
                    var tear = new Vector2(side, rip * 1.06f);
                    GUI.color = Fade(color, color.a * alpha);
                    bool pathway = portraitFrames.TryDrawPathway(face, card, sprite, tear: tear);
                    if (!pathway && sprite && TearMaterial && TearMaterial.shader.isSupported)
                    {
                        GUI.color = color;
                        var crop = Crop(sprite, face.width / face.height);
                        TearMaterial.SetVector(CropId, new Vector4(crop.x, crop.y, crop.width, crop.height));
                        TearMaterial.SetVector(PieceId, new Vector4(tear.x, tear.y, alpha, 0));
                        Graphics.DrawTexture(face, sprite.texture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, color, TearMaterial);
                    }
                    else if (!pathway)
                    {
                        // 自定义测试卡可能没有图集，按半张宽度裁切同一个替代纹章。
                        GUI.color = Fade(color, alpha);
                        var clip = side == 0 ? face : Box(Vector2.right * (side * face.width / 4), face.width / 2, face.height);
                        GUI.BeginGroup(clip);
                        DrawPortrait(new Rect(face.position - clip.position, face.size), card, Brass);
                        GUI.EndGroup();
                    }

                    if (flip >= 1)
                    {
                        GUI.color = color;
                        Vector2 Cost(bool spirit) => pathway ? CardManager.PathwayCost(face, spirit) : HandFan.CostCenter(face, spirit);
                        if (side <= 0)
                            DrawCost(Cost(false), card, false, alpha);
                        if (side >= 0)
                            DrawCost(Cost(true), card, true, alpha);
                    }
                }
                return face.height;
            }
            finally
            {
                GUI.color = color;
                GUI.matrix = matrix;
            }
        }
    }
}
