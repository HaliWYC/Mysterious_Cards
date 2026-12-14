using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public class PlayerState
    {
        private readonly int recovery;
        private readonly List<HandCard> hand = new();
        private readonly List<HandCard> discard = new();
        private Queue<CardDefinition> deck;
        private DeckRules rules;
        private int ownerId;
        private int nextHandId;

        public int Gold { get; private set; }
        public int MaxGold { get; private set; }
        public int Spirituality { get; private set; }
        public int MaxSpirituality { get; private set; }
        public int TurnsTaken { get; private set; }
        public int Fatigue { get; private set; }
        public int NextFatigue => DeckCount == 0 && rules?.DrawsPerTurn > 0 && Fatigue < int.MaxValue ? Fatigue + 1 : 0;
        public int HandLimit => rules?.HandLimit ?? 0;
        public int DeckCount => deck?.Count ?? 0;
        public int DiscardCount => discard.Count;
        public IReadOnlyList<HandCard> Hand { get; }

        internal PlayerState(int gold, int spirituality, int recovery)
        {
            if (gold < 0 || spirituality < 0 || recovery < 0)
                throw new ArgumentException("测试资源不能为负数。");

            Gold = MaxGold = gold;
            Spirituality = MaxSpirituality = spirituality;
            this.recovery = recovery;
            Hand = hand.AsReadOnly();
        }

        internal void Prepare(int owner, DeckRules config, Queue<CardDefinition> cards)
        {
            ownerId = owner;
            rules = config;
            deck = cards;
            MaxSpirituality = config.SpiritCap;
            // 双方各取连续奇数、偶数，不因对方的抽牌次数改变本方实例编号。
            nextHandId = owner + 1;
            Draw(config.OpeningHand, 0);
        }

        // 整批抽完实际存在的牌，返回进入手牌与因满手弃置的数量。
        internal (int drawn, int full) Draw(int count, int turn)
        {
            int available = Math.Min(count, DeckCount);
            int drawn = Math.Min(available, HandLimit - hand.Count);
            for (int i = 0; i < available; i++)
            {
                var card = new HandCard(nextHandId, ownerId, deck.Dequeue(), turn);
                nextHandId += 2;
                if (i < drawn)
                    hand.Add(card);
                else
                    discard.Add(card);
            }
            return (drawn, available - drawn);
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

        internal FailureReason Check(ResourceCost cost)
        {
            if (cost.Gold > Gold)
                return FailureReason.Gold;
            return cost.Spirituality > Spirituality ? FailureReason.Spirituality : FailureReason.None;
        }

        internal void Pay(ResourceCost cost)
        {
            Gold -= cost.Gold;
            Spirituality -= cost.Spirituality;
        }

        // 只在整条指令已经验证成功后调用。
        internal void Play(HandCard card)
        {
            hand.Remove(card);
            if (card.Card.CardType == CardType.Event)
                Discard(card);
            Pay(card.Card.BaseCost);
        }
    }
}
