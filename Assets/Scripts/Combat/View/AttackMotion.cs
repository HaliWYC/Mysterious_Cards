using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 一次普攻只有一次撞击。接敌路径属于移动，冲出去的距离只属于表现。
    internal sealed class AttackMotion
    {
        private const float Step = 0.14f;
        private const float Lift = 0.18f;
        private const float Lunge = 0.13f;
        private const float HitStop = 0.055f;
        private const float Return = 0.25f;
        private double previous;
        private float elapsed;
        private readonly float approach;
        private float ContactTime => approach + Lift + Lunge;

        internal readonly BattleAction Action;
        internal readonly int Origin, Home, Target;
        internal bool Contacted => elapsed >= ContactTime;
        internal bool Finished => elapsed >= ContactTime + HitStop + Return;
        internal float ImpactAge => elapsed - ContactTime;
        internal Vector2 Center { get; private set; }
        internal Vector2 Contact { get; private set; }

        internal AttackMotion(BattleAction action, int origin, int target, double now)
        {
            Action = action;
            Origin = origin;
            Home = action.Path is { Length: > 0 } ? action.Path[^1] : origin;
            Target = target;
            approach = (action.Path?.Length ?? 0) * Step;
            previous = now;
        }

        // 时间来自当前棋盘的可暂停时钟。即使掉帧也至少保留一帧完整的撞击姿势。
        internal bool Advance(double now)
        {
            bool before = !Contacted;
            elapsed += Mathf.Clamp((float)(now - previous), 0, 0.05f);
            previous = now;
            if (!before || !Contacted)
                return false;
            elapsed = ContactTime;
            return true;
        }

        internal void Pose(BoardGeometry geometry, Transform attacker, Transform defender, Transform shadow, bool evaded)
        {
            Rect home = geometry.CardBounds(Home);
            Rect target = BoardState.IsReserve(Target)
                ? geometry.PlayerCell(BoardState.ReserveOwner(Target), Target % BoardState.Columns)
                : geometry.CardBounds(Target);
            Vector2 delta = target.center - home.center;
            Vector2 direction = delta.normalized;
            float width = home.width;
            float wind = Mathf.SmoothStep(0, 1, (elapsed - approach) / Lift);
            float charge = Mathf.Clamp01((elapsed - approach - Lift) / Lunge);
            float back = Mathf.Clamp01((ImpactAge - HitStop) / Return);
            float settle = 1 - Mathf.SmoothStep(0, 1, back);
            float travel = charge * charge * (1 - back) * (1 - back);
            float raised = wind * settle;
            Vector3 size = geometry.CardSize(Home);
            if (elapsed < approach)
            {
                int i = Mathf.Min((int)(elapsed / Step), Action.Path.Length - 1);
                int a = i == 0 ? Origin : Action.Path[i - 1], b = Action.Path[i];
                float step = Mathf.SmoothStep(0, 1, elapsed / Step - i);
                Center = Vector2.Lerp(geometry.CardBounds(a).center, geometry.CardBounds(b).center, step);
                size = Vector3.Lerp(geometry.CardSize(a), geometry.CardSize(b), step);
                raised = 0.32f * Mathf.Sin(Mathf.PI * elapsed / approach);
            }
            else
            {
                // 先稍向后蓄力，撞到目标近侧后迅速回弹，最后贴回桌面。
                Vector2 pull = (-direction * 0.14f + Vector2.down * 0.055f) * width;
                Center = home.center + pull * (raised - travel) + delta * (0.48f * travel);
                Center += Vector2.down * (width * 0.062f * Mathf.Sin(Mathf.PI * back));
            }

            float recoil = Mathf.Sin(Mathf.PI * Mathf.Clamp01(ImpactAge / 0.19f));
            Vector2 push = evaded ? new Vector2(-direction.y, direction.x) * 0.18f : direction * 0.09f;
            if (defender && Contacted)
                defender.position = geometry.World(target.center + push * (recoil * width), size.y)
                    - Vector3.up * (size.y / 2);
            Contact = Vector2.Lerp(home.center, target.center, BoardState.IsReserve(Target) ? 0.94f : 0.74f);
            shadow.gameObject.SetActive(attacker && raised > 0);
            if (!attacker)
                return;

            // 从目标投影反算世界坐标，两侧的斜牌和换边后的牌都保持原有透视。
            float lift = size.x * (0.29f * raised - 0.15f * travel);
            float tilt = 5 * raised - 7 * travel;
            var rotation = Quaternion.Euler(0, geometry.ViewerId == 0 ? 180 : 0, 0);
            attacker.SetPositionAndRotation(geometry.World(Center, lift + size.y) - Vector3.up * (size.y / 2),
                rotation * Quaternion.Euler(-direction.y * tilt, 0, direction.x * tilt));
            attacker.localScale = size * (1 + 0.095f * raised - 0.06f * travel);
            shadow.position = geometry.World(Center + new Vector2(0.05f, 0.22f) * (width * raised), 0.004f);
            shadow.localScale = new Vector3(size.x, size.z, 1);
        }
    }
}
