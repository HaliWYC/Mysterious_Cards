using System;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Keyword Effect", menuName = "Mysterious_Cards/Effects/Unit Keyword")]
    public sealed class KeywordEffectData_SO : EffectData_SO
    {
        private enum Operation { [InspectorName("赋予")] Grant, [InspectorName("移除")] Remove }

        [SerializeField, InspectorName("操作")] private Operation operation;
        [SerializeField, InspectorName("关键词"), Tooltip("效果仅改变目标单位。重复赋予不叠加，移除也可去掉自带的关键词。")]
        private UnitKeywordData_SO keyword;

        public UnitKeywordData_SO Keyword => keyword;

        public override EffectDefinition Build(int targetIndex)
        {
            if (!keyword)
                throw new ArgumentException($"{name} 未指定关键词资产。");
            var type = operation switch
            {
                Operation.Grant => EffectType.GrantKeyword,
                Operation.Remove => EffectType.RemoveKeyword,
                _ => throw new ArgumentException($"{name} 无效的关键词操作。")
            };
            return new EffectDefinition(type, 0, targetIndex, keyword: keyword.Build());
        }
    }
}
