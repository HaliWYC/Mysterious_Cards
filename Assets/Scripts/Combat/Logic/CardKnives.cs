using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Combat
{
    public partial class PlayerState
    {
        // 以本局席位和牌名为单位。回手保留原副本，未来生成的同名牌也继承成长。
        private readonly Dictionary<string, int> damageBonuses = new();
        internal IReadOnlyDictionary<string, int> DamageBonuses => damageBonuses;
        public int DamageBonus(string cardId) => damageBonuses.TryGetValue(cardId, out int value) ? value : 0;

        internal bool ReturnAndGrow(HandCard card, int amount)
        {
            if (card == null || !discard.Remove(card))
                return false;
            string id = card.Card.CardId;
            damageBonuses[id] = (int)Math.Min(int.MaxValue, (long)DamageBonus(id) + amount);
            if (hand.Count >= HandLimit)
            {
                discard.Add(card);
                return false;
            }
            hand.Add(card);
            return true;
        }

        internal HandCard CreateToken(int owner, CardDefinition card, int turn)
        {
            var copy = NewCard(owner, card, turn);
            (hand.Count < HandLimit ? hand : removed).Add(copy);
            return copy;
        }

        internal HandCard[] RemoveEvanescent()
        {
            var expired = hand.Where(c => c.Card.Evanescent).ToArray();
            foreach (var copy in expired)
            {
                hand.Remove(copy);
                removed.Add(copy);
            }
            return expired;
        }
    }

    public partial class BattleRules
    {
        private static readonly string[] KnifePair = { "lightKnife", "heavyKnife" };
        private bool HasKnifePair() => KnifePair.All(id =>
            definitions.TryGetValue(id, out var card) && card.UsesHeroCaster && card.Evanescent);

        private void ConjureKnives(CardState source)
        {
            var player = Player(source.OwnerId);
            int before = player.Hand.Count;
            foreach (string id in KnifePair)
            {
                bool full = player.Hand.Count >= player.HandLimit;
                var copy = player.CreateToken(source.OwnerId, definitions[id], TurnNumber);
                if (full)
                    Log(BattleEventType.Vanished, source, amount: 1, overflow: new[] { copy });
            }
            Log(BattleEventType.Conjured, source, amount: player.Hand.Count - before);
        }

        private int AdjustedDamage(CardState source, int amount) =>
            (int)Math.Min(int.MaxValue, (long)amount + Player(source.OwnerId).DamageBonus(source.Card.CardId));

        private void ResolvePreciseReward(CardState source, EffectDefinition effect)
        {
            if (!HasDecks)
                return;
            if (effect.Type == EffectType.PreciseDraw)
                DrawCards(effect.Amount, source);
            else if (Player(source.OwnerId).ReturnAndGrow(source.Origin, effect.Amount))
                Log(BattleEventType.Recovered, source, amount: effect.Amount);
        }
    }
}
