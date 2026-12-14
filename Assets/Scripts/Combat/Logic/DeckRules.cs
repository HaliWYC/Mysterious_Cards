using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    // 每局开局时冻结配置。双方共用规则，各自持有独立的牌序与资源。
    public sealed class DeckRules
    {
        public int OpeningHand { get; }
        public int DrawsPerTurn { get; }
        public int HandLimit { get; }
        public bool FirstPlayerDraws { get; }
        public int GoldGrowth { get; }
        public int GoldCap { get; }
        public int SpiritCap { get; }
        public bool Shuffle { get; }
        public bool EnforceCopyLimits { get; }

        public DeckRules(int openingHand, int drawsPerTurn, int handLimit, bool firstPlayerDraws,
            int goldGrowth, int goldCap, int spiritCap, bool shuffle = true, bool enforceCopyLimits = true)
        {
            if (openingHand < 0 || drawsPerTurn < 0 || handLimit <= 0 || openingHand > handLimit)
                throw new ArgumentException("起手、抽牌数或手牌上限无效。");
            if (goldGrowth < 0 || goldCap < 0 || spiritCap < 0)
                throw new ArgumentException("资源成长与上限不能为负数。");

            OpeningHand = openingHand;
            DrawsPerTurn = drawsPerTurn;
            HandLimit = handLimit;
            FirstPlayerDraws = firstPlayerDraws;
            GoldGrowth = goldGrowth;
            GoldCap = goldCap;
            SpiritCap = spiritCap;
            Shuffle = shuffle;
            EnforceCopyLimits = enforceCopyLimits;
        }

        public static int CopyLimit(CardRarity rarity) => rarity switch
        {
            CardRarity.Standard or CardRarity.Grade3 or CardRarity.Grade2 => 2,
            CardRarity.Grade1 or CardRarity.Grade0 => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(rarity))
        };

        internal Queue<CardDefinition> Build(IEnumerable<string> ids,
            IReadOnlyDictionary<string, CardDefinition> definitions, int seed, int ownerId)
        {
            if (ids == null)
                throw new ArgumentNullException(nameof(ids));

            var cards = new List<CardDefinition>();
            var counts = new Dictionary<string, int>();
            foreach (string id in ids)
            {
                if (id == null || !definitions.TryGetValue(id, out var card))
                    throw new ArgumentException($"P{ownerId + 1} 牌组含未注册卡牌 {id}。");

                counts.TryGetValue(id, out int count);
                if (EnforceCopyLimits && count >= CopyLimit(card.CardRarity))
                    throw new ArgumentException($"P{ownerId + 1} 的 {id} 超过同卡上限。");
                counts[id] = count + 1;
                cards.Add(card);
            }

            if (cards.Count < OpeningHand)
                throw new ArgumentException($"P{ownerId + 1} 的牌组不足以发起手牌。");

            if (Shuffle)
            {
                // 各方独立洗牌，修改一方的牌组长度不会改变另一方的顺序。
                var random = new Random(ownerId == 0 ? seed : seed ^ 0x5f356495);
                for (int i = cards.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (cards[i], cards[j]) = (cards[j], cards[i]);
                }
            }

            return new Queue<CardDefinition>(cards);
        }
    }
}
