using System;
using UnityEngine;
using UnityEngine.Localization;

namespace Mysterious_Cards.Cards
{
    // 共享资产只保存规则标识和文案。对局中的增删只作用于 UnitState。
    [CreateAssetMenu(fileName = "New Unit Keyword", menuName = "Mysterious_Cards/Cards/Unit Keyword")]
    public sealed class UnitKeywordData_SO : ScriptableObject
    {
        [SerializeField, InspectorName("关键词规则"), Tooltip("每个资产只选一项规则。Vigil 表示守望。")]
        private UnitKeyword keyword = UnitKeyword.Vigil;
        [SerializeField, InspectorName("显示名称")] private LocalizedString keywordName = new();
        [SerializeField, InlineDescription] private LocalizedString description = new();

        public UnitKeyword Keyword => keyword;
        public LocalizedString KeywordName => keywordName;
        public LocalizedString Description => description;

        public UnitKeyword Build()
        {
            if (keyword == UnitKeyword.None || !Enum.IsDefined(typeof(UnitKeyword), keyword))
                throw new ArgumentException($"{name} 必须指定一项有效的单位关键词。");
            if (keywordName == null || keywordName.IsEmpty || description == null || description.IsEmpty)
                throw new ArgumentException($"{name} 缺少关键词名称或描述。");
            return keyword;
        }
    }
}
