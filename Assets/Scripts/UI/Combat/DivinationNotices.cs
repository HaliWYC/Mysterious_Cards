using System;
using System.Collections.Generic;

namespace Mysterious_Cards.Combat
{
    // 发动提醒可与行动并存。只有公开的最终结果独占画面，同一批依次播放。
    internal sealed class DivinationNotices
    {
        internal const float ResultSeconds = BattleEvent.DivinationSeconds;
        internal const float AlertSeconds = 3.2f;

        internal sealed class Notice
        {
            internal readonly BattleEvent Fact;
            internal readonly bool Protected;
            internal readonly int Count, Revealed, Armor;
            internal float Age;

            internal Notice(BattleEvent fact, bool guarded = false, int count = 1, int? revealed = null, int armor = 0)
            {
                Fact = fact;
                Protected = guarded;
                Armor = armor;
                Count = count;
                Revealed = revealed ?? (fact.UsedRevelation ? 1 : 0);
            }

            internal bool Hit => Fact.Kind is BattleEventType.ScryCorrect or BattleEventType.DreamCorrect
                or BattleEventType.GoldCorrect or BattleEventType.HarmCorrect;
            internal bool Dream => Fact.Kind is BattleEventType.DreamStarted or BattleEventType.DreamCorrect
                or BattleEventType.DreamFailed;
            internal bool Gold => Fact.Kind is BattleEventType.GoldStarted or BattleEventType.GoldCorrect
                or BattleEventType.GoldFailed;
            internal bool Harm => Fact.Kind is BattleEventType.HarmStarted or BattleEventType.HarmCorrect
                or BattleEventType.HarmFailed;
            internal string Name => Dream ? "dream" : Gold ? "goldDivination" : Harm ? "dangerOmen" : Fact.EntryId;
        }

        private readonly List<Notice> results = new();
        private readonly Notice[] gold = new Notice[2];
        private readonly Notice[] harm = new Notice[2];
        private readonly Notice[] readings = new Notice[2];
        internal int ResultCount => results.Count;
        internal int ResultIndex { get; private set; }
        internal Notice Current => ResultCount == 0 ? null : results[ResultIndex];
        internal bool Waiting => Current?.Age >= ResultSeconds;
        internal Notice Gold(int viewer) => gold[1 - viewer];
        internal Notice Harm(int viewer) => harm[1 - viewer];
        internal Notice Reading(int viewer) => readings[1 - viewer];

        internal void Clear()
        {
            FinishResults();
            gold[0] = gold[1] = harm[0] = harm[1] = readings[0] = readings[1] = null;
        }

        internal void FinishResults()
        {
            results.Clear();
            ResultIndex = 0;
        }

        // 不把猜测内容或候选牌交给提示层。重连仅还原仍在生效的提醒。
        internal void Sync(BattleRules battle)
        {
            for (int owner = 0; owner < 2; owner++)
            {
                SyncForecast(ref gold[owner], owner, BattleEventType.GoldStarted, battle.PendingGoldForecasts(owner));
                SyncForecast(ref harm[owner], owner, BattleEventType.HarmStarted, battle.PendingHarmForecasts(owner));

                if (battle.Hero(owner)?.HasPendingPrediction == true)
                {
                    if (readings[owner]?.Dream != true)
                        readings[owner] = new Notice(new BattleEvent { Kind = BattleEventType.DreamStarted, PlayerId = owner });
                }
                else if (battle.HasPendingScry && battle.CurrentPlayer == owner && battle.LastResult != null)
                {
                    if (readings[owner]?.Fact.Kind == BattleEventType.ScryStarted)
                        continue;
                    readings[owner] = null;
                    foreach (var fact in battle.LastResult.Events)
                        if (fact.Kind == BattleEventType.ScryStarted)
                            readings[owner] = new Notice(fact);
                }
                else
                    readings[owner] = null;
            }
        }

        private static void SyncForecast(ref Notice alert, int owner, BattleEventType kind, (int count, int revealed) pending)
        {
            if (pending.count == 0)
                alert = null;
            else if (alert?.Count != pending.count || alert.Revealed != pending.revealed)
                alert = new Notice(new BattleEvent { Kind = kind, PlayerId = owner },
                    count: pending.count, revealed: pending.revealed);
        }

        internal void Record(IReadOnlyList<BattleEvent> events)
        {
            foreach (var fact in events)
            {
                if (!fact.IsDivinationResult)
                    continue;
                bool guarded = false;
                int armor = fact.Kind == BattleEventType.HarmCorrect ? fact.Armor : 0;
                foreach (var other in events)
                {
                    if (other.SourceId != fact.SourceId)
                        continue;
                    if (other.Kind == BattleEventType.DivinationProtected)
                        guarded = true;
                    if (fact.Kind == BattleEventType.GoldCorrect && other.Kind == BattleEventType.Armor)
                        armor += other.Amount;
                }
                results.Add(new Notice(fact, guarded, armor: armor));
            }
        }

        // 最后一条留到双方都看完。切到下一条时从零开始，掉帧也不能跳过整条结果。
        internal void Advance(float elapsed)
        {
            if (Current == null || Waiting)
                return;
            Current.Age = Math.Min(ResultSeconds, Current.Age + elapsed);
            if (Waiting && ResultIndex + 1 < ResultCount)
                ResultIndex++;
        }

        internal void TickAlerts(int viewer, float elapsed)
        {
            if (Gold(viewer) is { } g) g.Age += elapsed;
            if (Harm(viewer) is { } h) h.Age += elapsed;
            if (Reading(viewer) is { } r) r.Age += elapsed;
        }
    }
}
