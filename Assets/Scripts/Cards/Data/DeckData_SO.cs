using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

// 牌组只引用定义资产。顺序、手牌实例及用牌记录由各自对局维护。
[CreateAssetMenu(fileName = "Deck", menuName = "Mysterious_Cards/Cards/Deck")]
public class DeckData_SO : ScriptableObject
{
    [Serializable]
    public struct Entry
    {
        public CardData_SO card;
        [Min(1)] public int count;
    }

    public Entry[] entries = Array.Empty<Entry>();

    public IEnumerable<string> CardIds(CardData_SO[] catalog)
    {
        if (entries == null || entries.Length == 0)
            throw new ArgumentException($"{name} 牌组为空。");

        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (!entry.card || Array.IndexOf(catalog, entry.card) < 0)
                throw new ArgumentException($"{name} 第 {i + 1} 项未引用开局卡表中的卡牌。");
            if (entry.count <= 0)
                throw new ArgumentException($"{name} 第 {i + 1} 项的数量必须为正。");

            for (int copy = 0; copy < entry.count; copy++)
                yield return entry.card.CardId;
        }
    }
}
