using System;

namespace Mysterious_Cards.Combat
{
    // 换图、重载和重复收到同一回合的快照时，不重播横幅，也不重置倒计时。
    internal sealed class TurnDisplay
    {
        private readonly TurnClock local = new();
        private BattleRules match;
        private int announced;
        private double started;
        private double? pausedAt;
        private double snapshotAt, snapshotSeconds;
        private bool offline;
        private float gearStart, previousUnwind;
        private bool winding;
        private const float WindSeconds = 0.72f;
        private const double WarningSeconds = 20;

        internal bool Timed { get; private set; }
        internal double Remaining { get; private set; }
        internal float Progress { get; private set; }
        internal float GearTurns { get; private set; }
        internal float Unwind { get; private set; }
        internal double BannerAge { get; private set; } = double.PositiveInfinity;
        internal bool Urgent => Timed && Remaining <= WarningSeconds;
        // 还剩 20 秒时立即变红，随后逐渐加深。暂停时色调和机芯一起停住。
        internal float Urgency => Urgent ? 1f - 0.30f * (float)(Remaining / WarningSeconds) : 0;

        // 只将服务器余量换算到本机单调时钟，两台机器无需对时。
        internal void Receive(RoomReply reply, double now)
        {
            snapshotSeconds = reply.TurnRemainingMs / 1000.0;
            snapshotAt = now;
            offline = !reply.Online[1 - reply.Seat];
        }

        // 交接回合的占卜先于新回合横幅。仍在同一回合时保留原横幅的进度。
        internal void Pause(BattleRules battle, double now)
        {
            pausedAt = now;
            local.Sync(battle, now, paused: true);
        }

        internal bool Tick(BattleRules battle, GameFlow flow, double now)
        {
            if (pausedAt.HasValue)
            {
                started += now - pausedAt.Value;
                pausedAt = null;
            }
            if (match != battle)
            {
                match = battle;
                announced = 0;
                BannerAge = double.PositiveInfinity;
            }
            bool active = !battle.IsFinished && battle.OpeningPlayer < 0 && battle.TurnNumber > 0;
            if (active && announced != battle.TurnNumber)
            {
                // 只在同局实际换手时回卷，提前结束就从当时的松紧程度接着上弦。
                winding = Timed && announced > 0 && battle.TurnNumber == announced + 1;
                gearStart = announced == 0 ? 0 : GearTurns;
                previousUnwind = winding ? Unwind : 0;
                announced = battle.TurnNumber;
                started = now;
            }
            BannerAge = active ? now - started : double.PositiveInfinity;
            Timed = active && flow?.SinglePlayer != true;
            bool online = flow?.Online == true;
            if (!online)
                local.Sync(battle, now, !Timed);
            if (!Timed)
            {
                // 单人仅让齿轮缓慢空转，不显示时间，也不消耗发条。
                Remaining = Progress = Unwind = 0;
                GearTurns = active ? gearStart + (float)(BannerAge / 16) : 0;
                return false;
            }

            if (online)
            {
                if (!flow.Reconnecting)
                    Remaining = Math.Max(0, snapshotSeconds - (offline ? 0 : now - snapshotAt));
            }
            else
                Remaining = local.Remaining(now);
            int duration = TurnClock.DurationSeconds(announced);
            Progress = (float)Math.Clamp(1 - Remaining / duration, 0, 1);
            // 机芯与秒针都按本回合已用时间求值。暂停、重连或掉帧时无需补播动画。
            float elapsed = Progress * duration;
            float t = Math.Min(1, elapsed / WindSeconds);
            float wound = winding ? t * t * (3 - 2 * t) : 1;
            Unwind = previousUnwind * (1 - wound) + Progress * wound;
            float reverse = winding ? (0.30f + 0.36f * previousUnwind) * wound : 0;
            GearTurns = gearStart + elapsed / 6 - reverse;
            return !online && local.Expired(now);
        }
    }
}
