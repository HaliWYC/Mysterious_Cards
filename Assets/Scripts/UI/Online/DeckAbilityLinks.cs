using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

// 仅用于构筑界面的推荐。衍生物和关键词仍由能力本身的效果决定。
public sealed class DeckAbilityLinks : ScriptableObject
{
    [Serializable]
    private sealed class Link
    {
        [InspectorName("能力 ID"), Tooltip("填写所属序列 Candidates 中的 Entry Id。")]
        public string entryId = "";
        [InspectorName("所属序列")]
        public SequenceData_SO sequence = null;
        [InspectorName("相关档案"), Tooltip("拖入可构筑的卡牌资产，按列表顺序展示。清空列表可取消推荐。")]
        public CardData_SO[] cards = Array.Empty<CardData_SO>();
    }

    [SerializeField, InspectorName("能力与相关档案")]
    private Link[] links = Array.Empty<Link>();

    internal string[] For(SequenceData_SO sequence, string entryId, CardData_SO[] catalog)
    {
        if (!sequence || string.IsNullOrWhiteSpace(entryId) || catalog == null || links == null)
            return Array.Empty<string>();

        var ids = new List<string>();
        foreach (var link in links)
        {
            if (link == null || link.sequence != sequence || link.entryId != entryId || link.cards == null)
                continue;
            foreach (var card in link.cards)
            {
                if (!card || card.IsToken || string.IsNullOrWhiteSpace(card.CardId) || Array.IndexOf(catalog, card) < 0)
                    continue;
                if (!ids.Contains(card.CardId)) ids.Add(card.CardId);
            }
        }
        return ids.ToArray();
    }
}
