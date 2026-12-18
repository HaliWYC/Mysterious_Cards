using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    internal sealed partial class BoardOverlay
    {
        private const float FlightTime = 0.60f;
        private const float DrawInterval = 0.21f;
        private double? drawStart;
        private float drawAge;
        internal int OwnDraws { get; private set; }
        internal int OtherDraws { get; private set; }

        private readonly List<HandCard> ownOverflow = new();
        private readonly List<HandCard> otherOverflow = new();
        internal bool ShowingOverflow => ownOverflow.Count > 0 || otherOverflow.Count > 0;
        private CardDefinition countered;
        internal bool ShowingCountered => countered != null;
        private readonly List<HandCard> vanished = new();
        private bool vanishedFromBelow;

        internal void BeginDraw(BattleRules battle, IReadOnlyList<BattleEvent> events, bool opening)
        {
            FinishDraw();
            foreach (var fact in events)
            {
                bool own = fact.PlayerId == battle.ViewerId;
                if (fact.Kind == BattleEventType.Drawn)
                {
                    if (own)
                        OwnDraws += fact.Amount;
                    else
                        OtherDraws += fact.Amount;
                }
                else if (fact.Kind == BattleEventType.HandFull)
                    (own ? ownOverflow : otherOverflow).AddRange(fact.Overflow);
                else if (fact.Kind == BattleEventType.Vanished && fact.Overflow != null)
                {
                    // 消逝只结算一方的手牌，与下一回合的抽牌同时播放。
                    vanishedFromBelow = own;
                    vanished.AddRange(fact.Overflow);
                }
                else if (fact.Kind == BattleEventType.Countered)
                    // 反制来自本次打出的副本，不计入牌库离堆动画或满手弃牌。
                    countered = battle.GetCard(fact.SourceId)?.Card;
            }

            // 起手早于首回合事件。两侧都按实际手牌数发放，先手首抽只播一次。
            if (opening)
            {
                OwnDraws = battle.Player(battle.ViewerId).Hand.Count;
                OtherDraws = battle.Player(1 - battle.ViewerId).Hand.Count;
            }
        }

        internal void FinishDraw()
        {
            OwnDraws = OtherDraws = 0;
            ownOverflow.Clear();
            otherOverflow.Clear();
            vanished.Clear();
            countered = null;
            drawStart = null;
            drawAge = 0;
        }

        // 同一侧先让能入手的卡落下，再按抽取顺序展示每一张超出上限的卡。
        private static float HandDuration(int count) => count == 0 ? 0 : FlightTime + (count - 1) * DrawInterval;

        private void UpdateDraw()
        {
            float duration = Mathf.Max(HandDuration(OwnDraws) + ownOverflow.Count * TearDuration,
                HandDuration(OtherDraws) + otherOverflow.Count * TearDuration);
            if (ShowingCountered || vanished.Count > 0)
                duration = Mathf.Max(duration, TearDuration);
            if (duration == 0)
                return;
            // 开局还要卸载引导场景。首个可见帧才开始计时。
            drawStart ??= PresentationTime;
            drawAge = (float)(PresentationTime - drawStart.Value);
            if (drawAge >= duration)
                FinishDraw();
        }

        private int PendingOverflow(bool lower)
        {
            int count = (lower ? ownOverflow : otherOverflow).Count;
            float elapsed = drawAge - HandDuration(lower ? OwnDraws : OtherDraws);
            return count - Mathf.Clamp(Mathf.CeilToInt(elapsed / TearDuration), 0, count);
        }

        internal float DrawProgress(int order) =>
            order < 0 ? 1 : Mathf.Clamp01((drawAge - order * DrawInterval) / FlightTime);

        // 同一扇面只画一次。旧牌先向左让位，新牌沿弧线依次飞向末尾，落地时复用原牌位和倾角。
        private Rect DrawSlot(Rect screen, int index, int count, bool opponent, float lift,
            out float angle, out float progress)
        {
            int previous = count - (opponent ? OtherDraws : OwnDraws);
            progress = DrawProgress(index - previous);
            var slot = HandFan.Slot(screen, index, count, opponent, lift);
            angle = HandFan.Angle(index, count, opponent);
            if (previous < count && index < previous && drawAge < DrawInterval)
            {
                float slide = Mathf.SmoothStep(0, 1, drawAge / DrawInterval);
                var from = HandFan.Slot(screen, index, previous, opponent, lift);
                slot = new Rect(Vector2.Lerp(from.position, slot.position, slide), Vector2.Lerp(from.size, slot.size, slide));
                angle = Mathf.Lerp(HandFan.Angle(index, previous, opponent), angle, slide);
            }

            // 牌槽只负责可见区域的交互。沿各自纵轴向屏外补齐牌面，不移动可见角和费用锚点。
            static float FramedHeight(float faceWidth) => (faceWidth - 2 * HandBorder) / CardManager.PortraitAspect + 2 * HandBorder;
            float extra = FramedHeight(slot.width) - slot.height;
            var center = slot.center + (Vector2)(Quaternion.Euler(0, 0, angle) * Vector2.up) * (opponent ? -extra / 2 : extra / 2);
            float width = slot.width;
            if (progress < 1)
            {
                float travel = Mathf.SmoothStep(0, 1, progress);
                float arc = 4 * travel * (1 - travel);
                center = Vector2.Lerp(DeckCenter(screen, !opponent), center, travel);
                center.y += arc * (opponent ? 95 : -116);
                angle = Mathf.Lerp(DeckAngle(!opponent), angle, travel) + arc * (opponent ? 8 : -12);
                width = Mathf.Lerp(Mathf.Lerp(DeckSize.x, width, travel), opponent ? 86 : 110, arc);
            }
            return Box(center, width, FramedHeight(width));
        }
    }
}
