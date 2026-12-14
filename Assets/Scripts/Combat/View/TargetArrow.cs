using UnityEngine;
using UnityEngine.Rendering;

namespace Mysterious_Cards.Combat
{
    // 相机中的箭身和逻辑画布上的箭尖共用一条抛物线。
    internal sealed class TargetArrow
    {
        internal const int Segments = 32;
        private static readonly Color Enemy = new Color32(255, 110, 86, 255);
        private static readonly Color Ally = new Color32(77, 234, 197, 255);
        private static readonly Color Inactive = new Color32(147, 169, 187, 255);

        private readonly BoardGeometry geometry;
        private readonly LineRenderer rim;
        private readonly LineRenderer ribbon;
        private readonly Vector3[] points = new Vector3[Segments + 1];

        internal bool Visible => ribbon && ribbon.enabled;
        internal bool Valid { get; private set; }
        internal Color Tint { get; private set; }
        internal Vector2 Start => curve.Start;
        internal Vector2 End => curve.End;
        internal Vector2 Tangent => curve.EndDirection;
        internal float Size { get; private set; }
        internal bool Compact { get; private set; }
        private AimCurve curve;

        public TargetArrow(BoardGeometry geometry, Transform outline, Transform shaft, Material dark, Material color)
        {
            this.geometry = geometry;
            rim = CreateLine(outline, dark, 4);
            ribbon = CreateLine(shaft, color, 0);
        }

        private LineRenderer CreateLine(Transform parent, Material material, float border)
        {
            var line = parent.gameObject.AddComponent<LineRenderer>();
            line.enabled = false;
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            // 凸起的中段略宽。沿同一列瞄准时仍能看出高度变化。
            line.widthCurve = new AnimationCurve(new Keyframe(0, 3 + border),
                new Keyframe(0.5f, 8 + border), new Keyframe(0.93f, 5 + border), new Keyframe(1, 0));
            line.positionCount = points.Length;
            return line;
        }

        internal Vector2 Sample(float t) => curve.Sample(t);

        internal void Show(Rect source, Rect? target, Vector2 pointer, bool valid, bool friendly)
        {
            Color tint = !valid ? Inactive : friendly ? Ally : Enemy;
            var point = valid && target.HasValue ? target.Value.center : pointer;
            if (Visible && Start == source.center && End == point && Tint == tint)
                return;

            curve = new AimCurve(source.center, point);
            if (curve.Distance < 1)
            {
                Hide();
                return;
            }

            Tint = tint;
            Valid = valid;
            Compact = curve.Distance < 32;
            Size = Mathf.Clamp(curve.Distance / 86f, 0.55f, 1);
            ribbon.sharedMaterial.color = tint;
            // 透视相机的视线不平行，内外层每个顶点都按自己的高度反算。
            PlaceLine(rim, 0.2f);
            PlaceLine(ribbon, 0.24f);
            ribbon.enabled = rim.enabled = true;
        }

        private void PlaceLine(LineRenderer line, float baseHeight)
        {
            float scale = geometry.ScaleAt(Sample(0.5f), baseHeight + curve.Height(geometry, 0.5f));
            line.widthMultiplier = (Compact ? 0.45f : 1) / scale;
            for (int i = 0; i <= Segments; i++)
                points[i] = curve.World(geometry, baseHeight, i / (float)Segments);
            line.SetPositions(points);
        }

        internal void Hide()
        {
            if (!Visible)
                return;

            ribbon.enabled = rim.enabled = false;
            Valid = false;
        }
    }
}
