using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 场上画布与悬浮预览共用图集、裁切规则和渐变蒙版。资源归当前地图视图所有。
    internal sealed partial class BoardOverlay : IDisposable
    {
        private static readonly Color Armor = new Color32(146, 207, 250, 255);
        private const float NarrowWidth = 68;
        private readonly Dictionary<string, Sprite> artwork = new();
        private readonly Dictionary<(PathwayType, SequenceRank), Sprite> sequenceArt = new();
        private readonly CardManager.FrameSet portraitFrames = new();
        private Texture2D captionFade;

        internal void RegisterPortrait(SequenceData_SO sequence)
        {
            if (!sequence)
                return;
            if (sequence.Artwork)
                sequenceArt[(sequence.Pathway, sequence.Rank)] = sequence.Artwork;
            if (sequence.GoatArtwork)
                SetArtwork(AdvancementRecipe.GoatCardId, sequence.GoatArtwork);
            if (sequence.RoseArtwork)
                SetArtwork(AdvancementRecipe.RoseCardId, sequence.RoseArtwork);
        }

        internal Sprite Portrait(CardDefinition card)
        {
            if (card is UnitDefinition hero && hero.CardId == CombatSetup_SO.HeroCardId &&
                sequenceArt.TryGetValue((hero.CardAffiliation.Pathway, hero.Rank), out var sprite))
                return sprite;
            return Artwork(card.CardId);
        }

        internal Material ShieldMaterial { get; set; }

        private void DrawPortraitEffects(Rect face, UnitState unit, bool avatar = false)
        {
            if (unit.IsStealthed)
            {
                Shape(Box(face.center, face.width - 4, face.height - 4), CardFrame.Mist);
                float y = avatar ? face.yMin + 11 : face.yMax - 34 * CaptionScale(face);
                DrawStealthBadge(new Vector2(face.xMin + 20, y), unit.StealthTurns);
            }
            if (unit.HasShield && ShieldMaterial && Event.current.type == EventType.Repaint)
                Graphics.DrawTexture(BoardCard.ShieldBounds(face), Texture2D.whiteTexture, BoardCard.ShieldUV,
                    0, 0, 0, 0, Color.white, ShieldMaterial);
        }

        private void DrawStealthBadge(Vector2 center, int turns)
        {
            var badge = Box(center, turns > 0 ? 36 : 22, 18);
            Shape(badge, Ink, 0, 7);
            Shape(badge, Fade(CardFrame.MistLight, 0.7f), 1, 7);
            var eye = turns > 0 ? center - Vector2.right * 7 : center;
            foreach (var (from, to) in CardFrame.ClosedEye)
                Line(eye + from * 0.5f, eye + to * 0.5f, CardFrame.MistLight, 2);
            if (turns > 0)
                Text(center + Vector2.right * 8, 15, turns.ToString(), CardFrame.MistLight, 13, true);
        }

        internal Texture2D CaptionFade
        {
            get
            {
                if (!captionFade)
                    captionFade = CreateCaptionFade();
                return captionFade;
            }
        }

        public void Dispose()
        {
            portraitFrames.Dispose();
            if (captionFade)
                UnityEngine.Object.Destroy(captionFade);
        }

        // 一张渐变蒙版供整张地图使用。底部托住牌名，右侧多向上延伸一行给护甲。
        private static Texture2D CreateCaptionFade()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Card Caption Fade",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (size - 1f);
                float v = y / (size - 1f);
                float top = Mathf.Lerp(0.66f, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.54f, 0.88f, u)));
                float alpha = Mathf.SmoothStep(0.91f, 0, Mathf.InverseLerp(0.19f, top, v));
                texture.SetPixel(x, y, Fade(Color.white, alpha));
            }
            texture.Apply(false, true);
            return texture;
        }

        internal void SetArtwork(string id, Sprite sprite)
        {
            if (sprite)
                artwork[id] = sprite;
            else
                artwork.Remove(id);
        }

        internal Sprite Artwork(string id) => artwork.TryGetValue(id, out var sprite) ? sprite : null;

        private static Vector2 PortraitSize(float height) => new(height * CardManager.PortraitAspect, height);

        private static Rect PortraitBox(Vector2 center, float height) => Box(center, height * CardManager.PortraitAspect, height);

        // 按图框比例居中裁切，不拉宽人物。只使用当前 Sprite 的 UV 区域。
        internal static Rect Crop(Sprite sprite, float aspect, bool alignTop = false) =>
            CardManager.PortraitCrop(sprite, aspect, alignTop ? 0 : 0.5f);

        private static void DrawArtwork(Rect rect, Sprite sprite, bool soften, bool alignTop = false, float hiddenTop = 0)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            var crop = Crop(sprite, rect.width / rect.height, alignTop);
            // 手牌下端已离屏时只平移可见窗口，仍按整张立绘的比例取样。
            if (hiddenTop > 0)
            {
                crop.yMax -= crop.height * hiddenTop / rect.height;
                rect.height -= hiddenTop;
            }
            // 用界面共用材质采样 sRGB 图集，避免线性空间下深色部位发灰。保留拖拽透明度。
            var material = UnityEngine.UI.Graphic.defaultGraphicMaterial;
            var texture = sprite.texture;
            var tint = GUI.color;
            if (!soften)
            {
                Graphics.DrawTexture(rect, texture, crop, 0, 0, 0, 0, tint, material);
                return;
            }

            // 只在拖牌时柔化手牌区。先缩进取样范围，再沿四向偏移，避免采到图集中相邻的牌。
            var center = crop.center;
            var step = new Vector2(crop.width / rect.width, crop.height / rect.height) * 1.5f;
            crop.size -= step * 2;
            for (int i = 0; i < 4; i++)
            {
                var delta = i < 2 ? Vector2.right * step.x : Vector2.up * step.y;
                crop.center = center + (i % 2 == 0 ? delta : -delta);
                // 依次混合 1、1/2、1/3、1/4，四个方向最终等权重。
                Graphics.DrawTexture(rect, texture, crop, 0, 0, 0, 0, Fade(tint, tint.a / (i + 1)), material);
            }
        }

        private static Color Accent(CardDefinition card)
        {
            if (card.CardId == CombatSetup_SO.HeroCardId)
                return Brass;
            if (card is not UnitDefinition unit)
                return card.CardId switch
                {
                    "aegis" => Armor,
                    "pact" => Coral,
                    "channel" => Jade,
                    _ => Violet
                };
            if (unit.ActionType == ActionType.Ranged)
                return Armor;
            return card.CardId == "guard" ? Jade : Brass;
        }

        private void DrawPortrait(Rect rect, CardDefinition card, Color frame, bool soften = false, float hiddenTop = 0)
        {
            Shape(rect, Ink);
            var sprite = Portrait(card);
            if (sprite)
                DrawArtwork(rect, sprite, soften, card.CardId == AdvancementRecipe.GoatCardId, hiddenTop);
            else
                DrawCrest(rect, card, Accent(card));

            Shape(rect, frame, 1.5f);
        }

        // 没有卡图时，使用几何纹章区分测试卡。以牌宽为基准，让两种尺寸共用一套图案。
        private static void DrawCrest(Rect rect, CardDefinition card, Color color)
        {
            bool large = rect.width > 100;
            var matrix = GUI.matrix;
            float scale = Mathf.Min(rect.width / 64, rect.height / 86);
            GUI.matrix = matrix * Matrix4x4.TRS(rect.center, Quaternion.identity, Vector3.one * scale);
            var center = Vector2.zero;
            Shape(Box(center, 56, 80), Color.Lerp(Ink, color, 0.12f), 0, 12);
            Shape(Box(center, 56, 80), Fade(color, 0.42f), 1, 12);
            Shape(Box(center, 48, 48), Fade(color, 0.3f), 1, 24);
            Diamond(center, 36, Fade(color, 0.25f), 1);
            if (large)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var direction = Vector2.up * sign;
                    Diamond(direction * 32, 6, color, 1);
                    Diamond(direction * 32, 2, Paper);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var anchor = direction * 32 + Vector2.right * (19 * side);
                        Line(anchor, direction * 17 + Vector2.right * (25 * side), Fade(color, 0.6f));
                        Diamond(anchor, 3, Brass);
                    }
                }
            }

            Shape(Box(center, 36, 36), Ink, 0, 18);
            Shape(Box(center, 36, 36), Fade(color, 0.8f), 1, 18);
            if (card.CardId == CombatSetup_SO.HeroCardId)
                DrawCrown(center, 1, Brass);
            else if (card is not UnitDefinition unit)
                DrawSpellCrest(card.CardId, color);
            else if (unit.ActionType == ActionType.Ranged)
            {
                Diamond(center, 20, color, 1.5f);
                Shape(Box(center, 22, 13), Brass, 1.5f, 7);
                Shape(Box(center, 7, 7), Paper, 0, 4);
            }
            else if (card.CardId == "guard")
            {
                Shape(Box(new Vector2(0, -4), 20, 12), color, 2);
                Line(new Vector2(-10, 1), new Vector2(0, 12), color, 2);
                Line(new Vector2(10, 1), new Vector2(0, 12), color, 2);
                Shape(Box(center, 3, 14), Brass);
            }
            else
            {
                Diamond(center, 16, color, 1.5f);
                Line(new Vector2(-10, 10), new Vector2(10, -10), Paper, 2);
                Diamond(new Vector2(8, -8), 8, Brass);
            }
            GUI.matrix = matrix;
        }

        private static void DrawSpellCrest(string id, Color color)
        {
            var center = Vector2.zero;
            switch (id)
            {
                case "aegis":
                    // 星幕
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Line(new Vector2(0, -12), new Vector2(sign * 12, 0), color, 2);
                        Line(new Vector2(sign * 12, 0), new Vector2(sign * 12, 6), color, 2);
                        Diamond(new Vector2(sign * 8, 8), 3, Brass);
                    }
                    Diamond(center, 8, Paper);
                    Shape(Box(center, 2, 18), Paper);
                    Shape(Box(center, 16, 2), Paper);
                    break;
                case "pact":
                    // 双生契
                    Diamond(Vector2.left * 6, 13, color, 2);
                    Diamond(Vector2.right * 6, 13, Brass, 2);
                    Diamond(center, 5, Paper);
                    break;
                case "channel":
                    // 导引术
                    Line(new Vector2(-9, 9), new Vector2(8, -8), Paper, 2.5f);
                    Line(new Vector2(-3, -7), new Vector2(9, -9), color, 3);
                    Line(new Vector2(9, -9), new Vector2(7, 3), color, 3);
                    Diamond(new Vector2(-8, 8), 6, Brass);
                    Diamond(new Vector2(5, 9), 3, color);
                    Diamond(new Vector2(-9, -5), 3, color);
                    break;
                default:
                    Diamond(center, 18, color, 1.5f);
                    Shape(Box(center, 24, 24), Brass, 1, 12);
                    Shape(Box(center, 3, 14), Paper);
                    Shape(Box(center, 14, 3), Paper);
                    break;
            }
        }

        private static void DrawCrown(Vector2 center, float scale, Color tint)
        {
            Vector2 Point(float x, float y) => center + new Vector2(x, y) * scale;
            float stroke = 1.8f * scale;
            for (int side = -1; side <= 1; side += 2)
            {
                var tip = Point(11 * side, -6);
                var middle = Point(5 * side, 0);
                Line(Point(0, -9), middle, tint, stroke);
                Line(middle, tip, tint, stroke);
                Line(tip, Point(8 * side, 6), tint, stroke);
                Diamond(tip, 3 * scale, tint);
            }
            Diamond(Point(0, -9), 4 * scale, Paper);
            Diamond(Point(0, 1), 3 * scale, tint);
            Line(Point(-8, 6), Point(8, 6), tint, stroke);
            Line(Point(-8, 9), Point(8, 9), tint, scale);
        }

        // 拖动中的法术仅显示卡图。单位保留底部渐变托住攻甲血。
        private void DrawFace(CardDefinition card, Rect rect, Color tint, bool dragging)
        {
            DrawPortrait(rect, card, tint);
            if (dragging && card is not UnitDefinition)
                return;

            float width = rect.width - 3;
            float height = (card is UnitDefinition ? 38 : 34) * CaptionScale(rect);
            var fade = new Rect(rect.x + 1.5f, rect.yMax - height - 1.5f, width, height);
            var color = Color.Lerp(Ink, tint, 0.06f);
            GUI.DrawTexture(fade, CaptionFade, ScaleMode.StretchToFill, true, 0,
                QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color, 0, 0);
        }

        private static float CaptionScale(Rect rect) => Mathf.Clamp(rect.width / 90, 0.95f, 1.6f);

        // 详情图在数值之间显示名称，拖拽时只显示攻甲血。
        private void DrawCaption(Rect rect, string name, Color nameColor, int? attack, int armor, int health,
            Color healthColor)
        {
            float scale = CaptionScale(rect);
            float inset = 13 * scale;
            float y = rect.yMax - inset;
            float right = rect.xMax - inset;
            if (attack.HasValue)
                DrawStat(CombatSymbol.Attack, new Vector2(rect.xMin + inset, y), 23 * scale, attack.Value, Brass);
            DrawStat(CombatSymbol.Health, new Vector2(right, y), 23 * scale, health, healthColor);
            if (armor > 0)
                DrawStat(CombatSymbol.Armor, new Vector2(right, y - 21 * scale), 18 * scale, armor, Armor);
            if (!string.IsNullOrEmpty(name))
            {
                float extra = attack.HasValue ? 0 : 24 * scale;
                Text(new Vector2(rect.center.x - extra / 2, y), rect.width - 58 * scale + extra, name, Fade(nameColor, 0.93f),
                    Mathf.RoundToInt(13 * scale), true, true);
            }
        }

        // 直接使用牌面的投影坐标，换边后四个金色落点标记仍与牌角重合。
        internal void DrawLanding(BoardGeometry geometry, int cell)
        {
            for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            {
                var corner = geometry.CardPoint(cell, x, y);
                var across = geometry.CardPoint(cell, 1 - x, y);
                var along = geometry.CardPoint(cell, x, 1 - y);
                Line(corner, Vector2.Lerp(corner, across, 0.24f), Paper, 2.5f);
                Line(corner, Vector2.Lerp(corner, along, 0.18f), Paper, 2.5f);
            }

            var center = geometry.CardPoint(cell, 0.5f, 0.5f);
            Diamond(center, 16, Ink);
            Diamond(center, 14, Brass, 2);
            Diamond(center, 6, Paper);
        }

        // 英雄来自本局实例。返场时使用当前血量、护甲和修正后的攻击，不显示出牌费用。
        internal void DrawHeldHero(Rect face, UnitState hero, bool legal)
        {
            Shape(Box(face.center + new Vector2(3, 6), face.width + 6, face.height + 6), Fade(Ink, 0.55f), 0, 5);
            DrawFace(hero.Card, face, legal ? Brass : Silver, true);
            DrawPortraitEffects(face, hero);
            DrawCaption(face, null, Paper, hero.Attack, hero.CurrentArmor, hero.CurrentHealth, BoardView.HealthColor(hero));
            DrawCrown(face.center - Vector2.up * (face.height / 2 - 9), 0.78f, Brass);
        }

        internal void DrawDeployment(Rect face, CardDefinition card, bool legal)
        {
            // 场外英雄的合法列和悬停提示统一由 DrawFrame 绘制。
            var tint = legal ? Jade : Silver;
            if (face.width <= 0)
                return;

            if (DrawPathwayCard(face, card, legal)) return;
            Shape(Box(face.center + new Vector2(3, 6), face.width + 6, face.height + 6), Fade(Ink, 0.55f), 0, 5);
            DrawFace(card, face, legal && card is UnitDefinition ? Brass : tint, true);
            DrawCosts(face, card);
            if (card is UnitDefinition unit)
                DrawCaption(face, null, Paper, unit.BaseAttack, unit.BaseArmor, unit.BaseMaxHealth, Color.white);
        }

        // 拖牌和占卜候选使用与构筑卡池相同的角标锚点。
        private bool DrawPathwayCard(Rect face, CardDefinition card, bool hot)
        {
            if (!portraitFrames.TryDrawPathway(face, card, Portrait(card), hot)) return false;
            DrawCosts(CardManager.PathwayCost(face, false), CardManager.PathwayCost(face, true), card);
            if (card is UnitDefinition unit)
            {
                float size = Mathf.Clamp(face.width * .19f, 21, 36);
                var health = CardManager.PathwayStat(face, true);
                DrawStat(CombatSymbol.Attack, CardManager.PathwayStat(face, false), size, unit.BaseAttack, Brass);
                DrawStat(CombatSymbol.Health, health, size, unit.BaseMaxHealth, Color.white);
                if (unit.BaseArmor > 0)
                    DrawStat(CombatSymbol.Armor, health - Vector2.up * size, size * .8f, unit.BaseArmor, Armor);
            }
            return true;
        }

        // 无需指定单位的事件以整个战区为落点，场外英雄行不计入范围。
        internal void DrawEventArea(BoardGeometry geometry, bool hovering)
        {
            var tint = hovering ? Jade : Fade(Jade, 0.75f);
            float width = hovering ? 4 : 3;
            var a = geometry.GridPoint(0, 0);
            var b = geometry.GridPoint(0, BoardState.Columns);
            var c = geometry.GridPoint(BoardState.Rows, BoardState.Columns);
            var d = geometry.GridPoint(BoardState.Rows, 0);
            Line(a, b, tint, width);
            Line(b, c, tint, width);
            Line(c, d, tint, width);
            Line(d, a, tint, width);
        }

        private static void DrawCorners(Rect rect, float length, Color tint)
        {
            float stroke = rect.width < NarrowWidth ? 2 : 4;
            float inset = (length - stroke) / 2;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            {
                var corner = rect.center + new Vector2(x * rect.width, y * rect.height) * 0.5f;
                Shape(Box(corner - Vector2.right * (inset * x), length, stroke), tint);
                Shape(Box(corner - Vector2.up * (inset * y), stroke, length), tint);
            }
        }

        // 放大查看保留名称、阵营和单位编号。
        internal void DrawInspection(Rect rect, UnitState unit, CombatText terms)
        {
            var tint = TeamColor(unit.OwnerId);
            Shape(rect, Ink);
            Shape(rect, Fade(tint, 0.62f), 1, 4);
            float width = Mathf.Min(rect.width - 10, (rect.height - 72) * CardManager.PortraitAspect);
            float height = width / CardManager.PortraitAspect;
            float bottom = Mathf.Min(24, (rect.height - height) / 4);
            var face = new Rect(rect.center.x - width / 2, rect.yMax - bottom - height, width, height);
            DrawFace(unit.Definition, face, unit.IsHero ? Brass : tint, false);
            DrawPortraitEffects(face, unit);
            DrawCaption(face, terms.UnitName(unit), unit.IsHero ? Brass : Paper,
                unit.IsIngredient ? null : unit.Attack, unit.CurrentArmor, unit.CurrentHealth, BoardView.HealthColor(unit));
            if (unit.IsDead)
            {
                Shape(face, Fade(Ink, 0.72f));
                Shape(Box(face.center, width, 32), Fade(Ink, 0.88f));
                Text(face.center, width, terms.Text("log.Died"), Paper, 16, true);
            }
            var heading = new Vector2(rect.center.x, (rect.y + face.y) / 2);
            Text(heading, width, $"{terms.OwnerName(unit.OwnerId)}    #{unit.Id}", tint, 19, true);
            float margin = unit.IsNeutralCreature ? 88 : 58;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var direction = Vector2.right * sign;
                Diamond(heading + direction * margin, 5, tint);
                Line(heading + direction * (margin + 10), heading + direction * (width / 2 - 10), Fade(tint, 0.52f));
            }
        }
    }
}
