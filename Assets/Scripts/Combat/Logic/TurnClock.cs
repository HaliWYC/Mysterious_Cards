using System;

namespace Mysterious_Cards.Combat
{
    // 本地对局和房间各自持有一只钟。由调用方传入单调时间，避免依赖帧率或系统日期。
    public sealed class TurnClock
    {
        private BattleRules current;
        private int turn;
        private bool running;
        private double deadline;
        private double held;

        // TurnNumber 在双方每次交接时递增。
        public static int DurationSeconds(int turn) => turn <= 6 ? 60 : turn <= 14 ? 70 : 80;

        public void Sync(BattleRules battle, double nowSeconds, bool paused = false)
        {
            int nextTurn = battle?.TurnNumber ?? 0;
            if (current != battle || turn != nextTurn)
            {
                current = battle;
                turn = nextTurn;
                held = DurationSeconds(turn);
                running = false;
            }

            if (turn == 0 || battle.IsFinished)
            {
                held = 0;
                running = false;
                return;
            }

            // 开局选择不耗时。局内选择（包括已亮牌的占卜）始终使用当前回合的剩余时间。
            bool start = !paused && battle.OpeningPlayer < 0;
            if (running == start)
                return;
            if (start)
                deadline = nowSeconds + held;
            else
                held = Remaining(nowSeconds);
            running = start;
        }

        public double Remaining(double nowSeconds) => running ? Math.Max(0, deadline - nowSeconds) : held;
        public bool Expired(double nowSeconds) => running && nowSeconds >= deadline;
    }
}
