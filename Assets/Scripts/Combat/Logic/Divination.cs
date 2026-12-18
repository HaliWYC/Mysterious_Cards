using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Combat
{
    // 界面只拿到乱序后的牌面。副本编号、抽取回合和正确答案均留在规则层。
    public sealed class ScryChoice
    {
        public int SourceId { get; }
        public string EntryId { get; }
        public bool ReadsHand { get; }
        public bool IsDiscovery { get; }
        public bool Revealed { get; internal set; }
        public bool Protected { get; internal set; }
        public int RejectedIndex { get; internal set; } = -1;
        public IReadOnlyList<CardDefinition> Cards { get; }
        public int GuessIndex { get; internal set; } = -1;
        public bool? Correct { get; internal set; }
        public int Cooldown { get; internal set; }
        public int DigestionDelta { get; internal set; }

        internal ScryChoice(int sourceId, AbilityDefinition ability, HandCard[] choices)
        {
            SourceId = sourceId;
            EntryId = ability.EntryId;
            ReadsHand = ability.Effects[0].Type == EffectType.ReadHand;
            IsDiscovery = ability.Effects[0].Type == EffectType.Discover;
            Cards = Array.AsReadOnly(choices.Select(c => c.Card).ToArray());
        }
    }

    public partial class BattleRules
    {
        public static readonly IReadOnlyList<CardType> PredictionTypes =
            Array.AsReadOnly(new[] { CardType.Unit, CardType.Event });

        // 实际打出才结算。若双方的反制落在同一张牌上，两边都兑现，副本只移除一次。
        private bool CounterPlay(CardType actual)
        {
            bool countered = Player(CurrentPlayer).ConsumeCounter(actual);
            var reader = Hero(1 - CurrentPlayer);
            if (reader?.PendingPrediction is not CardType prediction)
                return countered;

            bool correct = actual == prediction;
            int before = reader.Digestion;
            reader.ResolveDream(correct);
            if (!correct && !ProtectFailure(reader, reader))
                Player(reader.OwnerId).AddCounter(prediction);
            Log(correct ? BattleEventType.DreamCorrect : BattleEventType.DreamFailed, reader,
                amount: reader.Digestion - before, entry: prediction.ToString());
            // 只在这里入队。由打出指令完成付费和反制后按序结算。
            if (correct)
                CollectFulfillment(reader.OwnerId);
            return correct || countered;
        }

        private void CollectFulfillment(int owner)
        {
            // 依入场顺序触发。睡眠只限制主动行动，同名单位各自结算。
            foreach (var unit in Living(owner))
                if (!unit.IsOffBoard && !unit.IsDying)
                    Collect(unit, AbilityTrigger.Fulfillment);
        }

        // 只在失败结算时检查场面。解梦人可在休眠中提供保护，多张不重复触发。
        private UnitState TakeProtection(UnitState reader)
        {
            var ally = Living(reader.OwnerId).FirstOrDefault(u => !u.IsOffBoard && !u.IsDying &&
                u.Card.Abilities.Any(a => a.Trigger == AbilityTrigger.Passive &&
                    a.Effects[0].Type == EffectType.ProtectDivination));
            if (ally != null)
                reader.ClearFailures();
            return ally;
        }

        private bool ProtectFailure(UnitState reader, CardState source)
        {
            var ally = TakeProtection(reader);
            if (ally == null)
                return false;
            Log(BattleEventType.DivinationProtected, source, ally);
            return true;
        }

        private sealed class ScrySession
        {
            internal readonly CardState Source;
            internal readonly EffectDefinition Effect;
            internal readonly HandCard[] Choices;
            internal readonly int AnswerId;
            internal readonly ScryChoice View;
            internal UnitState Protector;

            internal ScrySession(CardState source, AbilityDefinition ability, HandCard[] choices, Random random, bool revealed)
            {
                Source = source;
                Effect = ability.Effects[0];
                AnswerId = Effect.Type == EffectType.Discover ? 0 : choices[0].Id;
                DeckRules.ShuffleCards(choices, random);
                // 寻物随机抽取整副牌库中的候选，只有确认后才移动牌库内的真实副本。
                Choices = Effect.Type == EffectType.Discover ? choices.Take(Effect.Amount).ToArray() : choices;
                View = new ScryChoice(source.Id, ability, Choices) { Revealed = revealed };
            }
        }

        private ScrySession pendingScry;
        private Random[] scryRandom;
        // 联机客户端只持有自己的展示选项，没有答案与桌面下的副本。
        private ScryChoice mirrorScry;
        private bool mirrorHandChoices;

        public ScryChoice ScryFor(int playerId) =>
            playerId == CurrentPlayer ? pendingScry?.View ?? mirrorScry : null;

        private IEnumerable<CardDefinition> Decoys(int opponent)
        {
            var hand = Player(opponent).Hand;
            var rank = Hero(opponent)?.HeroSequence ?? SequenceRank.Sequence9;
            return definitions.Values.Where(card => !card.IsToken && card.Sequence >= (int)rank &&
                !hand.Any(copy => copy.Card.CardId == card.CardId));
        }

        private bool HasHandChoices(int owner)
        {
            if (IsMirror)
                return mirrorHandChoices;
            var hand = Player(1 - owner).Hand;
            int needed = EffectDefinition.ScryChoices - 1;
            return hand.Count != 0 && Decoys(1 - owner).Take(needed).Count() == needed;
        }

        // 预览不消耗随机数。没有唯一的手牌答案或不足三张牌时，不扣费也不占用次数。
        private FailureReason CheckScry(UnitState source, AbilityDefinition ability)
        {
            if (source.ScryCooldown(ability.EntryId) > 0)
                return FailureReason.ScryCooldown;
            if (ability.IsDream)
                return FailureReason.None;
            var effect = ability.Effects[0];
            if (effect.Type == EffectType.Scry)
                return Player(CurrentPlayer).DeckCount < effect.Amount ? FailureReason.EmptyDeck : FailureReason.None;

            return HasHandChoices(CurrentPlayer) ? FailureReason.None : FailureReason.NoHandChoices;
        }

        private void BeginScry(CardState source, AbilityDefinition ability, bool revealed)
        {
            var random = scryRandom[CurrentPlayer];
            var effect = ability.Effects[0];
            HandCard[] choices;
            if (effect.Type == EffectType.ReadHand)
            {
                var hand = Player(1 - CurrentPlayer).Hand;
                var decoys = Decoys(1 - CurrentPlayer).OrderBy(card => card.CardId, StringComparer.Ordinal).ToArray();
                DeckRules.ShuffleCards(decoys, random);
                choices = new HandCard[effect.Amount];
                choices[0] = hand[random.Next(hand.Count)];
                // 负号只用于本次占卜的假牌，绝不加入手牌或牌库。
                for (int i = 1; i < choices.Length; i++)
                    choices[i] = new HandCard(-i, 1 - CurrentPlayer, decoys[i - 1], -1);
            }
            else if (effect.Type == EffectType.Discover)
                choices = Player(CurrentPlayer).PeekTop(Player(CurrentPlayer).DeckCount).ToArray();
            else
                choices = Player(CurrentPlayer).PeekTop(effect.Amount).ToArray();

            pendingScry = new ScrySession(source, ability, choices, random, revealed);
            if (!pendingScry.View.IsDiscovery)
                Log(BattleEventType.ScryStarted, source, entry: ability.EntryId, usedRevelation: revealed);
        }

        public bool GuessScry(int playerId, int index)
        {
            var view = ScryFor(playerId);
            if (IsMirror || view == null || view.Correct.HasValue || index < 0 || index >= view.Cards.Count ||
                index == view.RejectedIndex)
                return false;

            if (view.IsDiscovery)
            {
                events.Clear();
                FinishDiscovery(index);
                Finish(FailureReason.None);
                return true;
            }
            ResolveGuess(index);
            return true;
        }

        private void FinishDiscovery(int index)
        {
            var session = pendingScry;
            pendingScry = null;
            Player(CurrentPlayer).PutOnTop(session.Choices[index]);
            if (session.View.Revealed)
                DrawCards(1, session.Source);
        }

        private void ResolveGuess(int index)
        {
            var session = pendingScry;
            var view = session.View;
            bool correct = index >= 0 && session.Choices[index].Id == session.AnswerId;
            if (!correct && index >= 0 && view.Revealed && view.ReadsHand && view.RejectedIndex < 0)
            {
                // 仅禁掉第一次选错的选项。费用已付，但还不能开始冷却、触发应验或累计失败。
                view.RejectedIndex = index;
                return;
            }
            view.GuessIndex = index;
            view.Correct = correct;
            view.Cooldown = correct ? session.Effect.SuccessCooldown : session.Effect.FailureCooldown;
            var reader = (UnitState)session.Source;
            int before = reader.Digestion;
            session.Protector = correct ? null : TakeProtection(reader);
            view.Protected = session.Protector != null;
            if (view.Protected)
                reader.StartCooldown(view.EntryId, view.Cooldown);
            else
                reader.ResolveScry(view.EntryId, correct, view.Cooldown);
            view.DigestionDelta = reader.Digestion - before;
            if (!correct && !view.ReadsHand && !view.Protected && !view.Revealed)
                Player(CurrentPlayer).Reshuffle(scryRandom[CurrentPlayer]);
        }

        // 结果确认之前维持战局锁。重排参数是展示位置的完整排列，首项将成为下一张抽牌。
        public bool FinishScry(int playerId, bool seal = false, params int[] order)
        {
            var view = ScryFor(playerId);
            if (IsMirror || view == null || !view.Correct.HasValue || order == null)
                return false;

            var choices = pendingScry.Choices;
            if (view.Correct.Value && !view.ReadsHand)
            {
                if (seal || order.Length != choices.Length || order.Any(i => i < 0 || i >= choices.Length) ||
                    order.Distinct().Count() != choices.Length)
                    return false;

                Player(playerId).ReorderTop(order.Select(i => choices[i]), choices.Length);
            }
            else
            {
                if (order.Length != 0 || seal && !view.Correct.Value)
                    return false;
                if (seal)
                    choices[view.GuessIndex].IsSealed = true;
            }

            events.Clear();
            return Finish(CloseScry() ? FailureReason.None : FailureReason.TriggerLimit).Success;
        }

        // 重排或封禁确认后才允许抽牌。到期自动收尾也走这里，保留原牌序。
        private bool CloseScry()
        {
            var session = pendingScry;
            pendingScry = null;
            // 只有最终确认或超时才向双方公开结果。候选、猜测位置和答案始终留在私有会话中。
            var view = session.View;
            bool correct = view.Correct == true;
            if (session.Protector != null)
                Log(BattleEventType.DivinationProtected, session.Source, session.Protector);
            Log(correct ? BattleEventType.ScryCorrect : BattleEventType.ScryFailed, session.Source,
                amount: view.DigestionDelta, entry: view.EntryId, usedRevelation: view.Revealed);
            if (!correct)
                return true;
            CollectFulfillment(CurrentPlayer);
            return ResolveQueue();
        }
    }
}
