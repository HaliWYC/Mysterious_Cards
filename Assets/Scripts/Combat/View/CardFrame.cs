using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.UI;

namespace Mysterious_Cards.Combat
{
    // 与牌面共用世界空间画布。身份标记一直保留，瞄准时只在四角额外加亮。
    // 编辑器 Play 中 Graphic 不一定会自动补齐渲染组件，创建牌框时就要挂上。
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CardFrame : Graphic
    {
        internal bool Friendly { get; private set; }
        internal bool Eligible { get; private set; }
        internal bool Focused { get; private set; }
        internal bool Dimmed { get; private set; }
        internal bool Targeting { get; private set; }
        internal bool Sleeping { get; private set; }
        internal bool Exhausted { get; private set; }
        internal bool TauntActive { get; private set; }
        internal bool WatchLinked { get; private set; }
        internal int Charges { get; private set; }
        // 共鸣连续瞄准期间保留施法者的余额。被瞄准的一侧仍让出右上角。
        internal bool ShowCharges => Charges > 0 && !Eligible && !Dimmed;
        internal int StealthTurns { get; private set; }
        internal UnitActions Remaining { get; private set; }
        internal UnitActions Ready { get; private set; }

        // 场内牌面和英雄头像共用闭眼纹样，坐标以徽记中心为原点，向下为正。
        internal static readonly Color32 Mist = new(40, 43, 92, 98);
        internal static readonly Color32 MistLight = new(205, 222, 255, 255);
        internal static readonly (Vector2 from, Vector2 to)[] ClosedEye =
        {
            (new(-14, -7), new(-7, -1)), (new(-8, -1.5f), new(0, 0)),
            (new(0, 0), new(8, -1.5f)), (new(7, -1), new(14, -7)),
            (new(-9, -2), new(-13, 4)), (new(0, 0), new(0, 7)), (new(9, -2), new(13, 4))
        };

        internal void SetUnit(UnitState unit, bool friendly, (UnitActions remaining, UnitActions ready) actions)
        {
            Friendly = friendly;
            Sleeping = friendly && unit.IsSleeping;
            Exhausted = friendly && !unit.IsIngredient && !Sleeping && !unit.HasActionsLeft;
            TauntActive = unit.TauntActive;
            Charges = unit.Charges;
            StealthTurns = unit.StealthTurns;
            Remaining = actions.remaining;
            Ready = actions.ready;
            color = unit.IsNeutralCreature ? BoardOverlay.Silver : BoardOverlay.SideColor(friendly);
            SetVerticesDirty();
        }

        internal void SetTarget(bool eligible, bool focused, bool dimmed, bool targeting, bool watchLinked = false)
        {
            if (Eligible == eligible && Focused == focused && Dimmed == dimmed && Targeting == targeting &&
                WatchLinked == watchLinked)
                return;

            Eligible = eligible;
            Focused = focused;
            Dimmed = dimmed;
            Targeting = targeting;
            WatchLinked = watchLinked;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float w = rect.width, h = rect.height;
            Color32 ink = new(8, 19, 29, 255);
            Color32 team = Dimmed ? Color.Lerp(color, ink, 0.45f) : color;
            Color32 light = Focused ? Color.white : new Color32(255, 220, 112, 255);

            // 左上角为原点。牌边、行动图案和瞄准角标共用一个网格。
            void Vertex(float x, float y, Color32 tint) =>
                mesh.AddVert(new Vector3(rect.xMin + x, rect.yMax - y), tint, Vector2.zero);

            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
            {
                int start = mesh.currentVertCount;
                Vertex(a.x, a.y, tint);
                Vertex(b.x, b.y, tint);
                Vertex(c.x, c.y, tint);
                Vertex(d.x, d.y, tint);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }

            void Band(float left, float right, float top, float bottom, Color32 tint, float shift = 0) =>
                Quad(new(left, top), new(right, top), new(right + shift, bottom), new(left + shift, bottom), tint);

            void Rim(float width, Color32 tint)
            {
                Band(0, w, 0, width, tint);
                Band(0, w, h - width, h, tint);
                Band(0, width, width, h - width, tint);
                Band(w - width, w, width, h - width, tint);
            }

            // 雾色只覆盖立绘。隐匿徽记放在攻击值上方，与护甲分列，给上沿的行动提示留空。
            if (StealthTurns != 0)
            {
                Band(7, w - 7, 7, h - 7, Mist);
                float end = StealthTurns > 0 ? 68 : 42;
                Band(5, end, 117, 145, ink);
                Quad(new(5, 145), new(end, 145), new(end - 6, 151), new(5, 151), ink);
                var center = new Vector2(24, 134);
                foreach (var (from, to) in ClosedEye)
                {
                    var normal = Vector2.Perpendicular(to - from).normalized * 2;
                    Quad(center + from - normal, center + to - normal,
                        center + to + normal, center + from + normal, MistLight);
                }
            }
            Rim(7, WatchLinked ? new Color32(255, 214, 112, 255) : ink);
            Rim(WatchLinked ? 3 : 5, team);
            if (Focused)
                Rim(7, light);

            // 堡垒以牌顶为中线。城垛探出牌框，拱门收窄到行动与共鸣图标之间。
            if (TauntActive)
            {
                Color32 brass = Dimmed ? new Color32(152, 128, 86, 255) :
                    WatchLinked ? new Color32(255, 251, 198, 255) : new Color32(255, 209, 102, 255);
                float x = w / 2;
                Band(x - 18, x + 18, -13, 0, ink);
                Quad(new(x - 18, 0), new(x + 18, 0), new(x + 15, 3), new(x - 15, 3), ink);
                Band(x - 15, x + 15, 3, 13, ink);

                for (int i = -1; i <= 1; i++)
                    Band(x + i * 12 - 4, x + i * 12 + 4, -11, -5, brass);
                Band(x - 16, x + 16, -5, -1, brass);
                Quad(new(x - 16, -1), new(x + 16, -1), new(x + 12, 2), new(x - 12, 2), brass);
                Band(x - 12, x + 12, 2, 11, brass);
                Quad(new(x - 5, 4), new(x - 2, 1), new(x + 2, 1), new(x + 5, 4), ink);
                Band(x - 5, x + 5, 4, 11, ink);
            }

            // 右上角沿用主动能力的四芒星。双方均可查看积存点数，只有己方可发动时高亮。
            Color32 muted = new(132, 147, 164, 255);
            Color32 star = Friendly && (Ready & UnitActions.Ability) != 0 ? new Color32(222, 170, 255, 255) : muted;
            if (ShowCharges)
            {
                Band(w - 64, w - 5, 5, 30, ink);
                Quad(new(w - 64, 30), new(w - 5, 30), new(w - 5, 37), new(w - 57, 37), ink);
                Star(w - 51, 21, 11, star);
            }

            // 瞄准时让出两角给目标与选取顺序。
            if (Friendly && !Targeting && !Eligible)
            {
                if (Sleeping)
                {
                    Band(5, 64, 5, 42, ink);
                    SleepZ(10, 14, 23);
                    SleepZ(40, 9, 17);
                }
                else
                    Actions();
            }

            void SleepZ(float x, float y, float size)
            {
                Color32 moon = new(210, 210, 255, 255);
                float stroke = size * 0.27f;
                Band(x, x + size, y, y + stroke, moon);
                Band(x + size - stroke, x + size, y + stroke, y + size - stroke, moon, stroke - size);
                Band(x, x + size, y + size - stroke, y + size, moon);
            }

            void Actions()
            {
                // 左上角只给剩余行动留位置。共用一块半透明切角底，单个图标也靠左。
                const float slot = 29;
                bool move = (Remaining & UnitActions.Move) != 0;
                bool melee = (Remaining & UnitActions.Melee) != 0;
                float x = 5;
                if (move || melee)
                {
                    float right = x + (move && melee ? 2 : 1) * slot;
                    Color32 tab = new(6, 16, 26, 229);
                    Band(x, right, 5, 27, tab);
                    Quad(new(x, 27), new(right, 27), new(right - 7, 34), new(x, 34), tab);
                }
                if (move)
                {
                    bool canMove = (Ready & UnitActions.Move) != 0;
                    Color32 boot = canMove ? new Color32(91, 244, 201, 255) : muted;
                    Color32 cuff = canMove ? new Color32(173, 255, 232, 255) : muted;
                    // 前倾的靴筒、凸出的鞋头和分开的鞋跟。
                    Band(x + 7, x + 21, 8, 13, cuff, -1);
                    Band(x + 8, x + 18, 13, 20, boot, -3);
                    Quad(new(x + 5, 20), new(x + 15, 20), new(x + 24, 23), new(x + 4, 23), boot);
                    Quad(new(x + 4, 23), new(x + 24, 23), new(x + 26, 27), new(x + 4, 27), boot);
                    Band(x + 4, x + 11, 27, 31, boot);
                    Band(x + 16, x + 26, 27, 31, boot, -2);
                    x += slot;
                }
                if (melee)
                {
                    bool canStrike = (Ready & UnitActions.Melee) != 0;
                    Color32 sword = canStrike ? new Color32(255, 194, 67, 255) : muted;
                    Color32 edge = canStrike ? new Color32(255, 233, 155, 255) : muted;
                    // 剑刃分出亮面，护手与短柄交叉。
                    Quad(new(x + 10, 18), new(x + 19, 9), new(x + 26, 8), new(x + 13, 21), edge);
                    Quad(new(x + 13, 21), new(x + 26, 8), new(x + 25, 15), new(x + 16, 24), sword);
                    Quad(new(x + 4, 17), new(x + 7, 14), new(x + 20, 27), new(x + 17, 30), sword);
                    Quad(new(x + 3, 28), new(x + 11, 20), new(x + 14, 23), new(x + 6, 31), sword);
                    Band(x + 3, x + 8, 26, 31, sword);
                }
                if (!ShowCharges && (Remaining & UnitActions.Ability) != 0)
                {
                    Band(w - 41, w - 5, 5, 41, ink);
                    Star(w - 23, 23, 16, star);
                }
            }

            void Star(float x, float y, float radius, Color32 tint)
            {
                float inner = radius * 0.32f;
                int first = mesh.currentVertCount;
                Vertex(x, y, tint);
                Vertex(x, y - radius, tint);
                Vertex(x + inner, y - inner, tint);
                Vertex(x + radius, y, tint);
                Vertex(x + inner, y + inner, tint);
                Vertex(x, y + radius, tint);
                Vertex(x - inner, y + inner, tint);
                Vertex(x - radius, y, tint);
                Vertex(x - inner, y - inner, tint);
                for (int i = 0; i < 8; i++)
                    mesh.AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % 8);
            }

            if (!Eligible)
                return;

            // 角标贴着外沿，给左上选取序号、底部攻防数值留空间。
            float stroke = Focused ? 11 : 9;
            float length = Focused ? 43 : 34;
            for (int i = 0; i < 4; i++)
            {
                bool left = i % 2 == 0, top = i < 2;
                float x = left ? 0 : w - length;
                float y = top ? 0 : h - length;
                Band(x, x + length, top ? 0 : h - stroke, top ? stroke : h, light);
                Band(left ? 0 : w - stroke, left ? stroke : w, y, y + length, light);
            }
        }
    }
}
