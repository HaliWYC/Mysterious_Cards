using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        // 奇偶只存于权威战局。双方都能在自己的回合预言多次，按出牌顺序分别兑现。
        private readonly Queue<(CardState source, int parity, bool revealed, int digestion)> goldForecasts = new();
        // 同一个选敌交互用于必选的占卜奖励和可放弃的精准击杀追击。
        // 追击次数包含当前这次选择，0 表示普通占卜，不能取消。
        private readonly Queue<(CardState source, int damage, int replays)> goldTargets = new();
        private int mirrorGoldTargets, mirrorGoldDamage, mirrorReplays;
        private readonly (int count, int revealed)[] mirrorForecasts = new (int, int)[2];
        public int PendingGoldTargets => IsMirror ? mirrorGoldTargets : goldTargets.Count;
        public bool HasPendingGoldTarget => PendingGoldTargets > 0;
        public int PendingGoldDamage => IsMirror ? mirrorGoldDamage : goldTargets.Count > 0 ? goldTargets.Peek().damage : 0;
        public int PendingReplays => IsMirror ? mirrorReplays : goldTargets.Count > 0 ? goldTargets.Peek().replays : 0;

        // 对手只能看到施法次数和启示次数。换手或断线重连不需要回放此前的出牌事件。
        public (int count, int revealed) PendingGoldForecasts(int owner)
        {
            if (IsMirror)
                return mirrorForecasts[owner];
            int count = 0, revealed = 0;
            foreach (var forecast in goldForecasts)
            {
                if (forecast.source.OwnerId != owner)
                    continue;
                count++;
                if (forecast.revealed)
                    revealed++;
            }
            return (count, revealed);
        }

        // 敌方临时金镑清零前取样。己方回满后才扣款，避免下一次补满抵销惩罚。
        private void ResolveGoldForecasts(int endingGold)
        {
            while (goldForecasts.Count > 0 && goldForecasts.Peek().source.OwnerId == CurrentPlayer)
            {
                var (source, parity, revealed, digestion) = goldForecasts.Dequeue();
                var reader = Hero(CurrentPlayer);
                if (parity != endingGold % 2)
                {
                    bool protectedReading = ProtectFailure(reader, source);
                    var player = Player(CurrentPlayer);
                    int loss = protectedReading || revealed || player.Gold == 0 ? 0 : 1;
                    player.Pay(new ResourceCost(loss, 0));
                    Log(BattleEventType.GoldFailed, source, gold: -loss, usedRevelation: revealed);
                    continue;
                }

                int before = reader.Digestion;
                reader.GainSeerDigestion(digestion);
                Log(BattleEventType.GoldCorrect, source, amount: reader.Digestion - before, usedRevelation: revealed);
                int attack = reader.Attack;
                if (attack > 0)
                {
                    int armor = reader.CurrentArmor;
                    reader.ChangeArmor(attack);
                    Log(BattleEventType.Armor, source, reader, reader.CurrentArmor - armor);
                    goldTargets.Enqueue((source, attack, 0));
                }
                if (revealed)
                {
                    DrawCards(1, source);
                    if (IsFinished)
                        return;
                }
                CollectFulfillment(CurrentPlayer);
            }
        }

        private UnitState DefaultGoldTarget() => PendingReplays > 0
            ? instances.OfType<UnitState>().FirstOrDefault(u => !u.IsDead && u.IsAttackTargetFor(CurrentPlayer))
            : Living(1 - CurrentPlayer).Where(u => !u.IsStealthed).OrderByDescending(u => u.IsHero).FirstOrDefault();

        private FailureReason CheckGoldTarget(BattleAction action)
        {
            if (!HasPendingGoldTarget || action.SourceId != 0 || action.Targets?.Length != 1 ||
                action.Cell != -1 || action.Path is { Length: > 0 } || action.CardId != null ||
                action.EntryId != null || action.HandId != 0 || (int)action.Prediction != -1)
                return FailureReason.InvalidTarget;
            if (PendingReplays > 0 && action.Targets[0] == 0 && action.TargetCells == null)
                return FailureReason.None;
            var target = GetUnit(action.Targets[0]);
            if (target == null || target.IsDead || target.IsIngredient && PendingReplays == 0 ||
                action.TargetCells != null && SelectedCell(target, action.TargetCells, 0) < 0)
                return FailureReason.InvalidTarget;
            if (!target.IsHostileTo(CurrentPlayer))
                return FailureReason.NeedEnemy;
            return target.IsHiddenFrom(CurrentPlayer) ? FailureReason.Stealthed : FailureReason.None;
        }

        private void ResolveGoldTarget(UnitState target)
        {
            var (source, damage, replays) = goldTargets.Dequeue();
            if (target == null)
                return;
            if (ResolveHarmForecasts(source, target) || TryEvade(target, source))
            {
                NotifyBlockedHit(source, target);
                return;
            }
            if (Damage(source, target, damage) && replays > 1)
                goldTargets.Enqueue((source, damage, replays - 1));
            CheckDeaths();
        }
    }
}
