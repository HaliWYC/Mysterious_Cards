using System;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 地图以 XZ 为桌面。透视只影响投影，所有行动仍使用 BoardState 的行列。
    internal sealed class BoardGeometry
    {
        public const float Pitch = 45f;
        // 逻辑命中范围含两排场外英雄。背景另按实际窗口铺满，不受此框限制。
        public static readonly Rect Table = new(190, 31, 1060, 813);
        private static readonly float Sin = Mathf.Sin(Pitch * Mathf.Deg2Rad);
        private static readonly float Cos = Mathf.Cos(Pitch * Mathf.Deg2Rad);
        // 近边为远边的 (1 + r) / (1 - r) 倍。保留桌面纵深，卡图始终按自身比例裁切。
        private const float DepthRatio = 0.16f;
        private const float FarMargin = 34;
        private const float NearMargin = 44;
        public const float GroundHeight = -0.20f;
        private const float Gap = 0.02f;

        private const float CardWidth = 0.938f;
        private const float CardLength = 0.946f;
        private const float Thickness = 0.012f;
        private readonly float[] edges = new float[BoardState.Rows + 1];
        private readonly Vector3 origin;
        private readonly Vector2 step;
        private readonly Vector2 principal;
        private readonly float distance;
        private readonly float focal;
        public float PixelsPerUnit => focal / distance;
        private float Length(int cell)
        {
            int row = cell / BoardState.Columns;
            return edges[row] - edges[row + 1];
        }

        public Vector3 TileSize(int cell) => new(step.x * (1 - Gap), 0.067f, Length(cell) * (1 - Gap));
        public Vector3 CardSize(int cell) => new(step.x * CardWidth, Thickness, Length(cell) * CardLength);

        // 只调整显示尺寸。棋盘索引、距离及技能射线始终使用原行列。
        public int ViewerId { get; private set; }
        private float Facing => ViewerId == 0 ? -1f : 1f;

        public void SetViewer(int viewerId)
        {
            if (viewerId != 0 && viewerId != 1)
                throw new ArgumentOutOfRangeException(nameof(viewerId));
            ViewerId = viewerId;

            // 同一视角下，投影宽度与相机深度成反比，高度则是前后边深度倒数之差。
            // 让相邻边的深度成等比数列，七排的投影宽高比就一致，远处仍然显小。
            for (int i = 0; i <= BoardState.Rows; i++)
            {
                float t = (ViewerId == 0 ? BoardState.Rows - i : i) / (float)BoardState.Rows;
                float depth = (1 + DepthRatio) * Mathf.Pow((1 - DepthRatio) / (1 + DepthRatio), t);
                edges[i] = Facing * distance * (depth - 1) / Cos;
            }
        }

        public BoardGeometry(Vector3 origin, Vector2 cellSize, int viewerId = 1)
        {
            if (cellSize.x <= 0 || cellSize.y <= 0)
                throw new ArgumentOutOfRangeException(nameof(cellSize));

            this.origin = origin;
            step = cellSize;
            float width = step.x * BoardState.Columns;
            float length = step.y * BoardState.Rows;
            // 近边较宽。先依近边宽度、全场高度取较小缩放，再补偿远近两半的投影高度差。
            distance = length * Cos / (2 * DepthRatio);
            SetViewer(viewerId);
            float scale = Mathf.Min((Table.width - 130) * (1 - DepthRatio) / width,
                (Table.height - FarMargin - NearMargin) * (1 - DepthRatio * DepthRatio) / (length * Sin));
            focal = scale * distance;
            float halfHeight = scale * length * Sin / (2 * (1 - DepthRatio * DepthRatio));
            principal = Table.center - Vector2.up * (halfHeight * DepthRatio + (NearMargin - FarMargin) / 2);
        }

        // 偏轴透视让光轴通过棋盘原点，窗口宽高比不改变瞄准点。
        public void Layout(Camera camera, float scale, Vector2 offset)
        {
            var size = new Vector2(Screen.width, Screen.height);
            var center = offset + principal * scale;
            camera.orthographic = false;
            camera.transform.rotation = Quaternion.Euler(Pitch, ViewerId == 0 ? 180 : 0, 0);
            camera.transform.position = origin - camera.transform.forward * distance;
            camera.fieldOfView = 2 * Mathf.Atan(size.y / (2 * focal * scale)) * Mathf.Rad2Deg;
            var projection = Matrix4x4.Perspective(camera.fieldOfView, size.x / size.y,
                camera.nearClipPlane, camera.farClipPlane);
            projection.m02 = 1 - 2 * center.x / size.x;
            projection.m12 = 2 * center.y / size.y - 1;
            camera.projectionMatrix = projection;
        }

        // 远端两角最宽，近端决定地面下沿。整片底板同时覆盖逻辑画布外的宽屏区域。
        public void FitGround(Transform ground, Rect viewport)
        {
            const float top = GroundHeight;
            var left = World(viewport.min, top);
            var right = World(new Vector2(viewport.xMax, viewport.yMin), top);
            var near = World(viewport.max, top);
            // 四边各留出少量余量，避免相机边界上的浮点舍入露出底色。
            var size = new Vector3(Mathf.Abs(right.x - left.x) + 0.1f, 0.23f, Mathf.Abs(left.z - near.z) + 0.1f);
            ground.localScale = size;
            ground.position = new Vector3((left.x + right.x) / 2, left.y - size.y / 2, (left.z + near.z) / 2);
        }

        // 地图与地砖共用同一套世界坐标采样。保持原画宽高比，居中裁掉溢出的部分。
        public void ConfigureSurface(Material material, Rect viewport)
        {
            var art = material.mainTexture;
            float factor = Mathf.Max(viewport.width / art.width, viewport.height / art.height);
            float width = art.width * factor;
            float height = art.height * factor;
            var shift = principal - viewport.center;
            material.SetFloat("_TileAspect", step.y * Sin / step.x);
            material.SetVector("_Ground", new Vector4(origin.x, origin.z,
                step.x * BoardState.Columns / 2, step.y * BoardState.Rows / 2));
            // 手绘道具有固定的上下方向。换边时左右互换，同时保留竖直朝向。
            material.SetVector("_Projection", new Vector4(PixelsPerUnit / width,
                Facing * PixelsPerUnit * Sin / height, Facing * Cos / distance, Sin / distance));
            material.SetVector("_Framing", new Vector4(0.5f + shift.x / width, 0.5f - shift.y / height,
                PixelsPerUnit * Cos / height, origin.y));
        }

        public Vector3 GridWorld(float row, float column)
        {
            int index = Mathf.Clamp(Mathf.FloorToInt(row), 0, BoardState.Rows - 1);
            float z = Mathf.LerpUnclamped(edges[index], edges[index + 1], row - index);
            return origin + new Vector3((column - BoardState.Columns * 0.5f) * step.x, 0, z);
        }

        public Vector2 GridPoint(float row, float column, float height = 0)
        {
            var delta = (GridWorld(row, column) - origin) * Facing;
            return principal + new Vector2(delta.x, -delta.z * Sin - height * Cos)
                * (focal / (distance + delta.z * Cos - height * Sin));
        }

        public Vector2 CardPoint(int cell, float x, float y) =>
            GridPoint(cell / BoardState.Columns + 0.5f + (y - 0.5f) * CardLength,
                cell % BoardState.Columns + 0.5f + (x - 0.5f) * CardWidth, Thickness);

        // Tooltip 只在牌面内触发，反投影到牌片顶面，排除格边和斜边外的空白。
        public bool ContainsCard(int cell, Vector2 point)
        {
            var delta = World(point, Thickness) - Center(cell);
            var size = CardSize(cell);
            return Mathf.Abs(delta.x) <= size.x / 2 && Mathf.Abs(delta.z) <= size.z / 2;
        }

        public Vector3 Center(int cell) =>
            GridWorld(cell / BoardState.Columns + 0.5f, cell % BoardState.Columns + 0.5f);

        public void PlaceCard(Transform card, int cell)
        {
            card.localScale = CardSize(cell);
            card.SetPositionAndRotation(Center(cell) + Vector3.up * (Thickness / 2),
                Quaternion.Euler(0, ViewerId == 0 ? 180 : 0, 0));
        }

        // 像素射线与指定高度的水平面求交。牌面、箭身和格底在同一屏幕坐标对齐。
        public float ScaleAt(Vector2 point, float top) =>
            (focal * Sin + (point.y - principal.y) * Cos) / (distance * Sin - top);

        public Vector3 World(Vector2 point, float top)
        {
            var delta = (point - principal) / ScaleAt(point, top);
            return origin + new Vector3(delta.x * Facing, top, (-delta.y - top * Cos) * Facing / Sin);
        }

        public Vector3 Size(Rect rect, float depth, float top = 0)
        {
            float scale = ScaleAt(rect.center, top);
            var far = World(rect.center - Vector2.up * rect.height * 0.5f, top);
            var near = World(rect.center + Vector2.up * rect.height * 0.5f, top);
            return new Vector3(rect.width / scale, depth, Mathf.Abs(far.z - near.z));
        }

        // 用反投影取行列，独立处理格缝。桌面左右的斜边之外永远不能释放魔法。
        public int HitTest(Vector2 point, bool includeGaps)
        {
            if (!Table.Contains(point))
                return -1;
            var local = World(point, 0) - origin;
            float x = local.x / step.x + BoardState.Columns * 0.5f;
            if (local.z > edges[0] || local.z <= edges[BoardState.Rows])
                return -1;
            int row = 0;
            while (row + 1 < BoardState.Rows && local.z <= edges[row + 1])
                row++;
            float y = row + Mathf.InverseLerp(edges[row], edges[row + 1], local.z);
            int col = Mathf.FloorToInt(x);
            if (!includeGaps && Mathf.Min(Mathf.Min(x - col, col + 1 - x),
                    Mathf.Min(y - row, row + 1 - y)) < Gap / 2)
                return -1;
            return BoardState.Index(row, col);
        }

        // 只供路径和提示图标使用，取梯形内的安全范围。
        public Rect Cell(int cell)
        {
            int row = cell / BoardState.Columns;
            var center = GridPoint(row + 0.5f, cell % BoardState.Columns + 0.5f);
            int col = cell % BoardState.Columns;
            var a = GridPoint(row + Gap / 2, col + Gap / 2);
            var b = GridPoint(row + Gap / 2, col + 1 - Gap / 2);
            var c = GridPoint(row + 1 - Gap / 2, col + Gap / 2);
            var d = GridPoint(row + 1 - Gap / 2, col + 1 - Gap / 2);
            // 换边后，原来的左上角会出现在右下角。取四边到格心的最短距离。
            float halfWidth = Mathf.Min(
                Mathf.Min(Mathf.Abs(a.x - center.x), Mathf.Abs(b.x - center.x)),
                Mathf.Min(Mathf.Abs(c.x - center.x), Mathf.Abs(d.x - center.x)));
            var half = new Vector2(halfWidth, Mathf.Min(Mathf.Abs(a.y - center.y), Mathf.Abs(c.y - center.y)));
            return new Rect(center - half, 2 * half);
        }

        // 瞄准点和反馈锚定在牌面中心。此矩形不参与牌面绘制或点击判定。
        public Rect CardBounds(int cell)
        {
            var size = new Vector2(Mathf.Abs(CardPoint(cell, 1, 0.5f).x - CardPoint(cell, 0, 0.5f).x),
                Mathf.Abs(CardPoint(cell, 0.5f, 1).y - CardPoint(cell, 0.5f, 0).y));
            return new Rect(CardPoint(cell, 0.5f, 0.5f) - size / 2, size);
        }

        // 场外英雄行保持可读的固定高度，列中心延续战区的透视方向。
        public Rect PlayerCell(int side, int column)
        {
            if (side < 0 || side > 1 || column < 0 || column >= BoardState.Columns)
                throw new ArgumentOutOfRangeException();

            float y = side == ViewerId ? Table.yMax - 15 : Table.y + 16;
            float width = step.x * ScaleAt(new Vector2(principal.x, y), 0);
            var center = new Vector2(principal.x + Facing * (column + 0.5f - BoardState.Columns * 0.5f) * width, y);
            var size = new Vector2(width - 4, 25);
            return new Rect(center - size / 2, size);
        }
    }
}
