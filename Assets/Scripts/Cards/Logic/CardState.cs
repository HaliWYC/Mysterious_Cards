using System.Collections.Generic;

namespace Mysterious_Cards.Cards
{
    // 每张牌从建库起持有局内唯一编号。未抽取时回合为 -1，起手为 0。
    public sealed class HandCard
    {
        public int Id { get; }
        public int OwnerId { get; }
        public CardDefinition Card { get; }
        public int DrawnTurn { get; internal set; }
        public bool IsSealed { get; internal set; }

        internal HandCard(int id, int ownerId, CardDefinition card, int drawnTurn)
        {
            Id = id;
            OwnerId = ownerId;
            Card = card;
            DrawnTurn = drawnTurn;
        }
    }

    public class CardState
    {
        private readonly Dictionary<string, int> uses = new();

        public int Id { get; }
        public int OwnerId { get; }
        public CardDefinition Card { get; private protected set; }

        // 准备阶段预置的单位和英雄没有手牌来源。
        internal HandCard Origin { get; }
        public int SourceHandId => Origin?.Id ?? 0;

        internal CardState(int id, int ownerId, CardDefinition card, HandCard origin = null)
        {
            Origin = origin;
            Id = id;
            OwnerId = ownerId;
            Card = card;
        }

        public int Uses(string entryId) => uses.TryGetValue(entryId, out int count) ? count : 0;

        internal void RestoreUses(string entryId, int count)
        {
            if (count > 0)
                uses[entryId] = count;
        }

        internal void RecordUse(string entryId)
        {
            uses[entryId] = Uses(entryId) + 1;
        }
    }
}
