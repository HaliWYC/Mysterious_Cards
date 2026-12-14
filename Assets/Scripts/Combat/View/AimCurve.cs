using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // t 表示飞行时间占比。以画布上的两端为基准，飞行高度先升后降。
    internal readonly struct AimCurve
    {
        private static readonly float HeightProjection = Mathf.Cos(BoardGeometry.Pitch * Mathf.Deg2Rad);
        public readonly Vector2 Start;
        public readonly Vector2 End;
        public readonly float Distance;
        private readonly float rise;

        public AimCurve(Vector2 start, Vector2 end)
        {
            Start = start;
            End = end;
            Distance = Vector2.Distance(start, end);
            // 最大投影高度小于行程的 1/4，保证正上、正下指向时投影速度也不会反向。
            rise = Mathf.Min(Distance * 0.19f, 60);
        }

        private float Lift(float t) => 4 * rise * t * (1 - t);

        // 逻辑画布向下为正，末端斜率由抛物线的一阶导数决定。
        public Vector2 Sample(float t) => Vector2.Lerp(Start, End, t) - Vector2.up * Lift(t);
        public Vector2 EndDirection => (End - Start + Vector2.up * (4 * rise)).normalized;

        // 用棋盘中心的比例约定世界高度，保持同一条弧线的高度按时间呈抛物线变化。
        public float Height(BoardGeometry geometry, float t) => Lift(t) / (geometry.PixelsPerUnit * HeightProjection);

        public Vector3 World(BoardGeometry geometry, float baseHeight, float t)
        {
            // 透视下先确定抛物线的画布位置，沿该像素的视线反算，避免抬高时向两侧漂移。
            return geometry.World(Sample(t), baseHeight + Height(geometry, t));
        }
    }
}
