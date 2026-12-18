using System.Collections.Generic;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 特效绑定地格。换边后保留相同的燃烧区域，重叠时只画一层。
    internal sealed class BoardFire
    {
        private readonly bool[] burning = new bool[BoardState.Size];
        internal readonly HashSet<int> Preview = new();
        internal int Center { get; private set; } = -1;
        private int radius;

        internal bool IsBurning(int cell) => burning[cell];

        internal void Sync(BattleRules battle)
        {
            for (int i = 0; i < burning.Length; i++)
                burning[i] = battle != null && battle.IsBurning(i);
        }

        // 全部战区格都可作为施法中心，但只有当前落点周围的格子应当高亮。
        internal void Aim(int cell, int range = 0)
        {
            if (Center == cell && radius == range)
                return;
            Center = cell;
            radius = range;
            Preview.Clear();
            if (Center >= 0)
                Preview.UnionWith(BoardState.Area(Center, radius));
        }
    }

    internal sealed partial class BoardOverlay
    {
        internal readonly BoardFire Fire = new();
        private static readonly Color Ember = new Color32(255, 117, 51, 255);
        private static readonly Color Flame = new Color32(255, 225, 137, 255);

        internal Material CardFireMaterial { get; set; }

        private void DrawFirePreview(BoardGeometry geometry, Rect[] cells)
        {
            // 沿真实棋盘四边描线，格内有立绘时也能看清落点和范围。最外圈按战区边缘截断。
            foreach (int cell in Fire.Preview)
            {
                bool focus = Fire.Center == cell;
                float inset = focus ? 0.02f : 0.005f;
                var a = geometry.TilePoint(cell, inset, inset);
                var b = geometry.TilePoint(cell, 1 - inset, inset);
                var d = geometry.TilePoint(cell, inset, 1 - inset);
                var e = geometry.TilePoint(cell, 1 - inset, 1 - inset);
                Color color = focus ? Flame : Ember;
                float thickness = focus ? 3.5f : 1.7f;
                Line(a, b, color, thickness);
                Line(b, e, color, thickness);
                Line(e, d, color, thickness);
                Line(d, a, color, thickness);
                if (focus)
                {
                    var center = cells[cell].center;
                    Disc(center, 12, Fade(Ink, 0.8f));
                    Disc(center, 11, Flame, 2);
                    Diamond(center, 10, Ember);
                    Diamond(center, 4, Paper);
                }
            }
        }
    }
}
