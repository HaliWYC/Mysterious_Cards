using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class PlayerState
    {
        private readonly int recovery;
        private readonly List<HandCard> hand = new();
        private readonly List<HandCard> discard = new();
        private readonly List<HandCard> removed = new();
        private readonly Dictionary<CardType, int> counters = new();
        private readonly Dictionary<CreatureType, int> startingUnits = new();
        private Queue<HandCard> deck;
        private int cardSerial;
        private DeckRules rules;

        public int Gold { get; private set; }
        public int MaxGold { get; private set; }
        // Gold 包含本回合可用的临时金镑。对手回合获得的奖励在下次回满后到账。
        public int TemporaryGold { get; private set; }
        public int PendingGold { get; private set; }
        public int Spirituality { get; private set; }
        public int MaxSpirituality { get; private set; }
        public int Revelation { get; private set; }
        public int MaxRevelation => 3;
        public int TurnsTaken { get; private set; }
        public int Fatigue { get; private set; }
        public int NextFatigue => DeckCount == 0 && rules?.DrawsPerTurn > 0 && Fatigue < int.MaxValue ? Fatigue + 1 : 0;
        public int HandLimit => mirrorHandLimit ?? rules?.HandLimit ?? 0;
        private int? mirrorHandLimit;
        // 镜像只保存数量，不在客户端构造牌库、弃牌堆或重新洗牌。
        private int? mirrorDeckCount;
        private int? mirrorDiscardCount;
        public int DeckCount => mirrorDeckCount ?? deck?.Count ?? 0;
        public int DiscardCount => mirrorDiscardCount ?? discard.Count;
        public IReadOnlyList<HandCard> Hand { get; }
        public IReadOnlyList<HandCard> Removed { get; }
        public int CounterCount(CardType type) => counters.TryGetValue(type, out int n) ? n : 0;
        internal int StartingUnits(CreatureType tag) => startingUnits.TryGetValue(tag, out int n) ? n : 0;

        internal void AddCounter(CardType type) => counters[type] = CounterCount(type) + 1;

        internal bool ConsumeCounter(CardType type)
        {
            if (CounterCount(type) == 0)
                return false;
            counters[type]--;
            return true;
        }

        internal PlayerState(int gold, int spirituality, int recovery)
        {
            if (gold < 0 || spirituality < 0 || recovery < 0)
                throw new ArgumentException("测试资源不能为负数。");

            Gold = MaxGold = gold;
            Spirituality = MaxSpirituality = spirituality;
            this.recovery = recovery;
            Hand = hand.AsReadOnly();
            Removed = removed.AsReadOnly();
        }

        internal void Prepare(int owner, DeckRules config, Queue<CardDefinition> cards)
        {
            rules = config;
            MaxSpirituality = config.SpiritCap;
            // 起手前统计各类别的单位副本数。未指定类别时每张单位只计一次。
            foreach (var unit in cards.OfType<UnitDefinition>())
            {
                startingUnits[CreatureType.Unspecified] = StartingUnits(CreatureType.Unspecified) + 1;
                foreach (var tag in unit.CreatureTypes)
                    startingUnits[tag] = StartingUnits(tag) + 1;
            }
            deck = new Queue<HandCard>(cards.Select(card => NewCard(owner, card, -1)));
            Draw(config.OpeningHand, 0);
        }

        // 初始套牌、晋升备牌和衍生牌分用同一计数器。奇偶区分双方，移动副本不换编号。
        internal HandCard NewCard(int owner, CardDefinition card, int turn) =>
            new(2 * cardSerial++ + owner + 1, owner, card, turn);

        internal void AddPromotionCards(int owner, IReadOnlyList<CardDefinition> cards, Random random)
        {
            if (cards == null || cards.Count == 0)
                return;
            foreach (var card in cards)
                deck.Enqueue(NewCard(owner, card, -1));
            Reshuffle(random);
        }

        internal IReadOnlyList<HandCard> PeekTop(int count) =>
            deck == null ? Array.Empty<HandCard>() : Array.AsReadOnly(deck.Take(count).ToArray());

        internal void ReorderTop(IEnumerable<HandCard> order, int count) =>
            deck = new Queue<HandCard>(order.Concat(deck.Skip(count)));

        // 寻物只把选中的副本提到最前，同名副本与其余牌的相对顺序都保持不变。
        internal void PutOnTop(HandCard selected)
        {
            if (!deck.Contains(selected))
                throw new InvalidOperationException("所选副本不在牌库中。");
            deck = new Queue<HandCard>(deck.Where(c => c != selected).Prepend(selected));
        }

        internal void Reshuffle(Random random)
        {
            var cards = deck.ToArray();
            DeckRules.ShuffleCards(cards, random);
            deck = new Queue<HandCard>(cards);
        }

        internal void EndTurn()
        {
            Gold -= TemporaryGold;
            TemporaryGold = 0;
            foreach (var card in hand)
                card.IsSealed = false;
        }

        internal int GrantTemporaryGold(int amount, bool deferred)
        {
            int gain = Math.Min(amount, int.MaxValue - (deferred ? PendingGold : Gold));
            if (deferred)
                PendingGold += gain;
            else
            {
                Gold += gain;
                TemporaryGold += gain;
            }
            return gain;
        }

        internal int GainRevelation(int amount)
        {
            int gain = Math.Min(MaxRevelation - Revelation, amount);
            Revelation += gain;
            return gain;
        }

        internal void SpendRevelation() => Revelation--;

        // 整批抽完实际存在的牌，返回进入手牌与因满手弃置的数量。
        internal (int drawn, HandCard[] overflow) Draw(int count, int turn)
        {
            int available = Math.Min(count, DeckCount);
            int drawn = Math.Min(available, HandLimit - hand.Count);
            var overflow = available == drawn ? Array.Empty<HandCard>() : new HandCard[available - drawn];
            for (int i = 0; i < available; i++)
            {
                var card = deck.Dequeue();
                card.DrawnTurn = turn;
                if (i < drawn)
                    hand.Add(card);
                else
                {
                    discard.Add(card);
                    overflow[i - drawn] = card;
                }
            }
            return (drawn, overflow);
        }

        internal HandCard FindCard(int handId)
        {
            foreach (var card in hand)
                if (card.Id == handId)
                    return card;

            return null;
        }

        internal void Discard(HandCard card)
        {
            if (card != null)
                discard.Add(card);
        }

        internal void BeginTurn()
        {
            TurnsTaken++;
            if (rules != null && TurnsTaken > 1)
                MaxGold = (int)Math.Min(rules.GoldCap, (long)MaxGold + rules.GoldGrowth);
            Gold = MaxGold;
            GrantTemporaryGold(PendingGold, false);
            PendingGold = 0;
            Spirituality = (int)Math.Min(MaxSpirituality, (long)Spirituality + recovery);
        }

        // 扩容和恢复独立，后续晋升可显式决定是否需要额外恢复。
        internal void IncreaseSpiritualityLimit(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));

            MaxSpirituality = (int)Math.Min(int.MaxValue, (long)MaxSpirituality + amount);
        }

        internal void AddFatigue()
        {
            if (Fatigue < int.MaxValue)
                Fatigue++;
        }

        internal void ResetFatigue() => Fatigue = 0;

        internal FailureReason Check(ResourceCost cost)
        {
            if (cost.Gold > Gold)
                return FailureReason.Gold;
            return cost.Spirituality > Spirituality ? FailureReason.Spirituality : FailureReason.None;
        }

        internal void Pay(ResourceCost cost)
        {
            TemporaryGold = Math.Max(0, TemporaryGold - cost.Gold);
            Gold -= cost.Gold;
            Spirituality -= cost.Spirituality;
        }

        // 只在整条指令已经验证成功后调用。
        internal void Play(HandCard card, bool countered = false)
        {
            hand.Remove(card);
            if (countered)
                removed.Add(card);
            else if (card.Card.CardType == CardType.Event)
                Discard(card);
            Pay(card.Card.BaseCost);
        }
    }
}
