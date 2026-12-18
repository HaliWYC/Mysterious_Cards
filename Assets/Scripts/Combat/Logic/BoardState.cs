using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public class BoardState
    {
        // 0..48 是可占用的战区。后面两行仅为瞄准入口，不加入移动与部署格集合。
        public const int Rows = 7;
        public const int HomeRows = 2;
        public const int Columns = 7;
        public const int Size = Rows * Columns;
        public const int TargetCount = Size + 2 * Columns;

        private readonly UnitState[] cells = new UnitState[Size];
        private readonly UnitState[] reserves = new UnitState[2];

        public static int BackRow(int ownerId) => ownerId == 0 ? 0 : Rows - 1;

        public static int DeploymentRow(int ownerId, ActionType type)
        {
            int row = type == ActionType.Ranged ? 0 : HomeRows - 1;
            return ownerId == 0 ? row : Rows - 1 - row;
        }

        // 渗透仅增加对面同类型的部署排。归属、费用、容量和之后的回合都跟随出牌方。
        public static bool IsDeploymentRow(int ownerId, UnitDefinition unit, int row) =>
            row == DeploymentRow(ownerId, unit.ActionType) ||
            unit.CanInfiltrate && row == DeploymentRow(1 - ownerId, unit.ActionType);

        internal static IEnumerable<int> DeploymentCells(int ownerId, UnitDefinition unit)
        {
            for (int row = 0; row < Rows; row++)
                if (IsDeploymentRow(ownerId, unit, row))
                    for (int col = 0; col < Columns; col++)
                        yield return Index(row, col);
        }

        public static int Index(int row, int column)
        {
            if (row < 0 || row >= Rows || column < 0 || column >= Columns)
                return -1;

            return row * Columns + column;
        }

        public static bool Contains(int cell) => cell >= 0 && cell < Size;

        // 方形范围按行列裁切，预览和结算都不包含场外入口。
        public static IEnumerable<int> Area(int center, int radius)
        {
            if (!Contains(center) || radius < 0)
                yield break;
            int row = center / Columns, column = center % Columns;
            radius = Math.Min(radius, Math.Max(Rows, Columns) - 1);
            for (int r = Math.Max(0, row - radius); r <= Math.Min(Rows - 1, row + radius); r++)
                for (int c = Math.Max(0, column - radius); c <= Math.Min(Columns - 1, column + radius); c++)
                    yield return Index(r, c);
        }
        public static bool IsTarget(int cell) => cell >= 0 && cell < TargetCount;
        public static bool IsReserve(int cell) => cell >= Size && cell < TargetCount;
        public static int ReserveOwner(int cell) => IsReserve(cell) ? (cell - Size) / Columns : -1;

        public static int Reserve(int ownerId, int column) =>
            ownerId is 0 or 1 && column >= 0 && column < Columns ? Size + ownerId * Columns + column : -1;

        // 坐标保持原战区行列不变，场外入口在 -1 和 Rows 行，均距各自后排一格。
        private static int TargetRow(int cell) => Contains(cell) ? cell / Columns : ReserveOwner(cell) == 0 ? -1 : Rows;

        public UnitState At(int cell) => Contains(cell) ? cells[cell] : null;
        public UnitState TargetAt(int cell) => IsReserve(cell) ? reserves[ReserveOwner(cell)] : At(cell);
        public int Position(UnitState unit) => unit == null ? -1 : Array.IndexOf(cells, unit);

        // 守望只保护同排左右和身后三格。朝向由守望者的阵营决定，场外英雄逐列判定。
        // 相邻的守望者不会互相保护。晋升材料只归采集方所有，不算友军。
        public bool Protects(int from, int cell)
        {
            var guard = At(from);
            var target = TargetAt(cell);
            if (guard is not { TauntActive: true } || target is not { IsIngredient: false, TauntActive: false } ||
                guard.OwnerId != target.OwnerId || Distance(from, cell) != 1)
                return false;

            int rowOffset = TargetRow(cell) - TargetRow(from);
            return rowOffset == 0 || rowOffset == (guard.OwnerId == 0 ? -1 : 1);
        }

        public int TauntProtector(int cell)
        {
            var target = TargetAt(cell);
            if (target == null || target.IsIngredient || target.TauntActive)
                return -1;

            int row = TargetRow(cell), col = cell % Columns;
            for (int r = row - 1; r <= row + 1; r++)
            for (int c = col - 1; c <= col + 1; c++)
            {
                int index = Index(r, c);
                if (Protects(index, cell))
                    return index;
            }
            return -1;
        }

        internal void SetReserve(int ownerId, UnitState hero)
        {
            reserves[ownerId] = hero;
        }

        internal void Set(int cell, UnitState unit)
        {
            cells[cell] = unit;
        }

        public static int Distance(int from, int to)
        {
            if (!IsTarget(from) || !IsTarget(to))
                return int.MaxValue;

            return Math.Max(Math.Abs(TargetRow(from) - TargetRow(to)), Math.Abs(from % Columns - to % Columns));
        }

        // 斜步只检查目的格。两侧正交格的占用不影响该步。
        private bool CanStep(int from, int to) => Contains(from) && Contains(to) && Distance(from, to) == 1 && At(to) == null;

        internal FailureReason CheckPath(int from, IReadOnlyList<int> path, int range)
        {
            if (path.Count == 0)
                return FailureReason.NoPath;
            if (path.Count > range)
                return FailureReason.OutOfRange;

            foreach (var cell in path)
            {
                if (!Contains(cell))
                    return FailureReason.OutOfBounds;
                if (At(cell) != null)
                    return FailureReason.Occupied;
                if (!CanStep(from, cell))
                    return FailureReason.NoPath;

                from = cell;
            }

            return FailureReason.None;
        }

        // 返回逐步落点，不含起点。格子代价只用于等步路线择优，不消耗额外移动力。
        public int[] FindPath(int from, int to) => FindPath(from, to, null);

        public int[] FindPath(int from, int to, Func<int, int> cellCost)
        {
            if (!Contains(from) || !Contains(to) || from == to || At(to) != null)
                return Array.Empty<int>();

            return Search(from, to, false, cellCost);
        }

        public int[] FindApproachPath(int from, int target) => FindApproachPath(from, target, null);

        public int[] FindApproachPath(int from, int target, Func<int, int> cellCost)
        {
            var actor = At(from);
            var enemy = TargetAt(target);
            if (actor == null || enemy == null || !enemy.IsAttackTargetFor(actor.OwnerId) || Distance(from, target) <= 1)
                return Array.Empty<int>();

            return Search(from, target, true, cellCost);
        }

        // 同轴绕障时先向棋盘内侧尝试。正居中且完全对称时，保留原来的负方向优先。
        private static int Direction(int delta, int start, int size) =>
            delta != 0 ? Math.Sign(delta) : start < size / 2 ? 1 : -1;

        private int[] Search(int from, int to, bool approach, Func<int, int> cellCost)
        {
            int row = from / Columns;
            int column = from % Columns;
            int rowDelta = TargetRow(to) - row;
            int columnDelta = to % Columns - column;
            // 仅在步数、代价、偏离与转弯均相同时按访问次序择路。优先往目标列靠拢，
            // 同一列的候选中先横走，再尝试前后。左右翻转时访问次序随目标一起翻转。
            int side = Direction(columnDelta, column, Columns);
            int forward = Direction(rowDelta, row, Rows);
            ReadOnlySpan<int> horizontal = stackalloc int[] { side, 0, -side };
            ReadOnlySpan<int> vertical = stackalloc int[] { 0, forward, -forward };
            var scores = new (int Steps, long Cost, int Offset, int Turns)[Size];
            var costs = cellCost == null ? null : new int[Size];
            var previous = new int[Size];
            Array.Fill(previous, -1);
            var queue = new Queue<int>(Size);
            previous[from] = from;
            queue.Enqueue(from);
            int end = -1;

            // 广度优先逐层处理。出队前允许同层的其他前驱改善路线，不能首次发现终点就返回。
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                var score = scores[cell];
                if (end >= 0 && score.Steps >= scores[end].Steps)
                    break;

                foreach (int dc in horizontal)
                foreach (int dr in vertical)
                {
                    int next = Index(cell / Columns + dr, cell % Columns + dc);
                    if (!Contains(next) || !CanStep(cell, next))
                        continue;

                    bool first = previous[next] == -1;
                    if (!first && scores[next].Steps <= score.Steps)
                        continue;
                    if (first && costs != null)
                    {
                        costs[next] = cellCost(next);
                        if (costs[next] < 0)
                            throw new ArgumentOutOfRangeException(nameof(cellCost), $"格子 {next} 的代价不能为负。");
                    }

                    // 同一路径查询中，叉积绝对值与落点到起终点连线的距离成正比。
                    int offset = Math.Abs((next / Columns - row) * columnDelta - (next % Columns - column) * rowDelta);
                    int turn = cell != from && next - cell != cell - previous[cell] ? 1 : 0;
                    var candidate = (score.Steps + 1, score.Cost + (costs?[next] ?? 0),
                        score.Offset + offset, score.Turns + turn);
                    if (!first && candidate.CompareTo(scores[next]) >= 0)
                        continue;

                    previous[next] = cell;
                    scores[next] = candidate;
                    if (first)
                        queue.Enqueue(next);

                    bool reached = approach ? Distance(next, to) == 1 : next == to;
                    if (reached && (end < 0 || candidate.CompareTo(scores[end]) < 0))
                        end = next;
                }
            }

            if (end < 0)
                return Array.Empty<int>();

            var path = new int[scores[end].Steps];
            for (int i = path.Length - 1; i >= 0; i--)
            {
                path[i] = end;
                end = previous[end];
            }
            return path;
        }

        internal FailureReason CheckRay(UnitState source, UnitState target, out int blocker, int cell = -1,
            int? spellRange = null)
        {
            blocker = -1;
            int from = Position(source);
            if (!Contains(from) || target == null)
                return FailureReason.InvalidTarget;

            int range = spellRange ?? source.AbilityRange;
            if (cell != -1)
                return TargetAt(cell) == target ? TraceRay(source, from, cell, range, out blocker) : FailureReason.InvalidTarget;
            if (!target.IsOffBoard)
                return TraceRay(source, from, Position(target), range, out blocker);

            // 自动选取没有鼠标落列。先验同列，再验两条对角线；手选只检查提交的入口。
            int column = from % Columns;
            int middle = Reserve(target.OwnerId, column);
            if (TargetAt(middle) != target)
                return FailureReason.InvalidTarget;
            var reason = TraceRay(source, from, middle, range, out blocker);
            if (reason != FailureReason.Blocked)
                return reason;

            int offset = Distance(from, middle);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int diagonal = Reserve(target.OwnerId, column + offset * sign);
                if (diagonal >= 0 && TraceRay(source, from, diagonal, range, out _) == FailureReason.None)
                {
                    blocker = -1;
                    return FailureReason.None;
                }
            }
            return reason;
        }

        private FailureReason TraceRay(UnitState source, int from, int to, int range, out int blocker)
        {
            blocker = -1;
            if (!IsTarget(to))
                return FailureReason.InvalidTarget;
            int dr = TargetRow(to) - from / Columns;
            int dc = to % Columns - from % Columns;
            int distance = Distance(from, to);
            if (distance == 0 || (dr != 0 && dc != 0 && Math.Abs(dr) != Math.Abs(dc)))
                return FailureReason.NotAligned;
            if (distance > range)
                return FailureReason.OutOfRange;

            for (int i = 1; i < distance; i++)
            {
                int cell = Index(from / Columns + i * Math.Sign(dr), from % Columns + i * Math.Sign(dc));
                var unit = At(cell);
                if (unit != null && unit.BlocksRayFor(source.OwnerId))
                {
                    blocker = cell;
                    return FailureReason.Blocked;
                }
            }

            return FailureReason.None;
        }
    }
}
