using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mysterious_Cards.Combat;

namespace Mysterious_Cards.Cards
{
    // 构筑只读卡表，拥有数量不会随加入或移除而改变。存档只需记录稳定 ID。
    public sealed class DeckDraftCard
    {
        public string Id { get; }
        public string Name { get; }
        public CardType Type { get; }
        public CardRarity Rarity { get; }
        public ResourceCost Cost { get; }
        public CardAffiliation Affiliation { get; }
        public int Sequence { get; }
        public int Owned { get; internal set; }
        public int Limit { get; }
        public string SearchText { get; }
        public string SortKey { get; }
        public IReadOnlyList<string> KeywordIds { get; }

        public DeckDraftCard(string id, string name, CardType type, CardRarity rarity, ResourceCost cost,
            CardAffiliation affiliation, int sequence, int owned, string searchText = "", string sortKey = null,
            IEnumerable<string> keywordIds = null)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Trim() != id)
                throw new ArgumentException("构筑卡牌 ID 无效。", nameof(id));
            if (sequence < 0 || sequence > 9) throw new ArgumentOutOfRangeException(nameof(sequence));
            if (owned < 0) throw new ArgumentOutOfRangeException(nameof(owned));
            Id = id;
            Name = string.IsNullOrWhiteSpace(name) ? id : name;
            Type = type;
            Rarity = rarity;
            Cost = cost;
            Affiliation = affiliation;
            Sequence = sequence;
            Owned = owned;
            Limit = DeckRules.CopyLimit(rarity);
            SortKey = string.IsNullOrWhiteSpace(sortKey) ? Name : sortKey;
            SearchText = Name + " " + searchText;
            KeywordIds = Array.AsReadOnly((keywordIds ?? Array.Empty<string>())
                .Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.Ordinal).ToArray());
        }
    }

    public sealed class DeckDraftFilter
    {
        // 两行各自多选，空集合表示不限制。数字 10 对应 10+。
        public HashSet<int> Gold { get; } = new();
        public HashSet<int> Spirit { get; } = new();
        public string Search = "";
        // 精确筛选使用词条 ID，避免「启示」同时命中「可启示」。
        public string KeywordId;
        public int? Sequence; // null 表示全部，0 是真实的序列号。
        // 0 为全部。稀有度按 CardRarity + 1，类型为单位 / 魔法，拥有为无 / 有，
        // 模式为仅当前，途径为当前 / 相邻 / 中立。
        public int Rarity, Type, Ownership, Mode, Path;

        public void Reset()
        {
            Gold.Clear();
            Spirit.Clear();
            Search = "";
            KeywordId = null;
            Sequence = null;
            Rarity = Type = Ownership = Mode = Path = 0;
        }

        internal bool Matches(DeckDraftCard card, PathwayType pathway, string[] words)
        {
            if (Gold.Count > 0 && !Gold.Contains(Math.Min(10, card.Cost.Gold))) return false;
            if (Spirit.Count > 0 && !Spirit.Contains(Math.Min(10, card.Cost.Spirituality))) return false;
            if (Rarity != 0 && Rarity != (int)card.Rarity + 1) return false;
            if (Type == 1 && card.Type != CardType.Unit || Type == 2 && card.Type != CardType.Event) return false;
            if (Ownership == 1 && card.Owned > 0 || Ownership == 2 && card.Owned == 0) return false;
            if (!string.IsNullOrEmpty(KeywordId) && !card.KeywordIds.Contains(KeywordId, StringComparer.Ordinal)) return false;
            var source = card.Affiliation;
            if (Mode == 1 && (DeckDraft.Capacity(card.Sequence) == 0 || !DeckDraft.Allows(source, pathway))) return false;
            if (Path == 1 && source.Pathway != pathway || Path == 3 && !source.IsNeutral) return false;
            // 首版仅开放愚者。错误和门可按相邻途径查看，不放宽实际构筑限制。
            if (Path == 2 && !(pathway == PathwayType.Fool && source.Pathway is PathwayType.Error or PathwayType.Door))
                return false;
            foreach (var word in words)
                if (card.SearchText.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }
    }

    // 低序列开局和两份晋升备牌分别计数。草稿可不满，每次修改仍须遵守构筑限制。
    public sealed class DeckDraft
    {
        private static readonly StringComparer ByName = StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), true);
        private readonly Dictionary<string, DeckDraftCard> catalog;
        private readonly PathwayType pathway;
        private readonly Dictionary<int, List<DeckDraftCard>> sections = new()
        {
            [9] = new(), [8] = new(), [7] = new()
        };
        private readonly Stack<(DeckDraftCard card, int index, bool added)> history = new();

        public DeckDraft(IEnumerable<DeckDraftCard> cards, PathwayType pathway = PathwayType.Fool)
        {
            catalog = cards.ToDictionary(c => c.Id, StringComparer.Ordinal);
            this.pathway = pathway;
        }

        public static int Capacity(int sequence) => sequence switch { 9 => 24, 8 or 7 => 12, _ => 0 };
        public int Total(int sequence) => sections.TryGetValue(sequence, out var section) ? section.Count : 0;
        public bool CanUndo => history.Count > 0;

        public int Count(string id)
        {
            if (id == null || !catalog.TryGetValue(id, out var card)
                || !sections.TryGetValue(card.Sequence, out var section)) return 0;
            int n = 0;
            foreach (var copy in section)
                if (copy == card) n++;
            return n;
        }

        internal static bool Allows(CardAffiliation affiliation, PathwayType pathway) =>
            affiliation.IsValid && (affiliation.IsNeutral || affiliation.Pathway == pathway);

        public string BlockReason(int sequence, string id)
        {
            if (!sections.ContainsKey(sequence)) return "此阶段尚未开放";
            if (id == null || !catalog.TryGetValue(id, out var card)) return "卡牌已不可用";
            if (card.Sequence != sequence) return "非本序列档案";
            if (!Allows(card.Affiliation, pathway)) return "途径不符";
            if (card.Owned == 0) return "未拥有";
            int copies = Count(id);
            if (copies >= card.Limit) return "已到达同名牌上限";
            if (copies >= card.Owned) return "已用完现有副本";
            if (Total(sequence) >= Capacity(sequence)) return "本阶段已满";
            return null;
        }

        public bool Add(int sequence, string id)
        {
            if (BlockReason(sequence, id) != null) return false;
            var section = sections[sequence];
            var card = catalog[id];
            history.Push((card, section.Count, true));
            section.Add(card);
            return true;
        }

        public bool Remove(int sequence, string id)
        {
            if (id == null || !catalog.TryGetValue(id, out var card)
                || !sections.TryGetValue(sequence, out var section)) return false;
            int index = section.LastIndexOf(card);
            if (index < 0) return false;
            history.Push((card, index, false));
            section.RemoveAt(index);
            return true;
        }

        // 编纂与拆解已单独入账。撤销构筑步骤时不能凭空补回拆掉的副本。
        internal int UpdateOwned(string id, int owned)
        {
            if (owned < 0) throw new ArgumentOutOfRangeException(nameof(owned));
            var card = catalog[id];
            int old = card.Owned;
            card.Owned = owned;
            if (owned >= old || owned >= card.Limit || !sections.TryGetValue(card.Sequence, out var section))
                return 0;
            int removed = Math.Max(0, Count(id) - owned);
            if (removed > 0 || history.Any(step => step.card == card && !step.added))
                history.Clear();
            for (int i = 0; i < removed; i++) section.RemoveAt(section.LastIndexOf(card));
            return removed;
        }

        public int Undo()
        {
            if (!CanUndo) return -1;
            var (card, index, added) = history.Pop();
            var section = sections[card.Sequence];
            if (added) section.RemoveAt(index);
            else section.Insert(index, card);
            return card.Sequence;
        }

        public string[] Export(int sequence) => sections[sequence].Select(c => c.Id).ToArray();

        // 卡表、稀有度或收藏变化后，只跳过失效的副本，不能把旧草稿中的数值带回来。
        public int Restore(int sequence, IEnumerable<string> ids)
        {
            var section = sections[sequence];
            section.Clear();
            history.Clear();
            int skipped = 0;
            foreach (var id in ids ?? Array.Empty<string>())
            {
                if (BlockReason(sequence, id) != null) skipped++;
                else section.Add(catalog[id]);
            }
            return skipped;
        }

        public List<DeckDraftCard> Selected(int sequence) => sections[sequence].Distinct()
            .OrderBy(c => c.Cost.Gold).ThenBy(c => c.Cost.Spirituality)
            .ThenBy(c => c.SortKey, ByName).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();

        public List<DeckDraftCard> Pool(DeckDraftFilter filter, bool descending = false) =>
            Pool(filter.Sequence, filter, descending);

        public List<DeckDraftCard> Pool(int? sequence, DeckDraftFilter filter, bool descending = false)
        {
            var words = (filter.Search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var list = catalog.Values.Where(c => (!sequence.HasValue || c.Sequence == sequence) && filter.Matches(c, pathway, words))
                .OrderBy(c => c.SortKey, ByName).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
            if (descending) list.Reverse();
            return list;
        }
    }
}
