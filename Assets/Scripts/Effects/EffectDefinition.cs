using System;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Effects
{
    public class EffectDefinition
    {
        public EffectType Type { get; }
        public int Amount { get; }
        public int TargetIndex { get; }
        public UnitStatModifiers Modifiers { get; }
        public int Duration { get; }
        public string StatusId { get; }

        public EffectDefinition(EffectType type, int amount, int targetIndex = 0,
            UnitStatModifiers modifiers = default, int duration = 0, string statusId = null)
        {
            if (!Enum.IsDefined(typeof(EffectType), type))
                throw new NotSupportedException($"无对应效果处理器 {type}。");

            if (amount < 0 || duration < 0 || targetIndex < 0)
                throw new ArgumentException("效果数值、持续回合和目标槽索引不能为负数。");

            if (type == EffectType.AddStatus && string.IsNullOrWhiteSpace(statusId))
                throw new ArgumentException("添加状态时须指定状态ID。", nameof(statusId));

            Type = type;
            Amount = amount;
            TargetIndex = targetIndex;
            Modifiers = modifiers;
            Duration = duration;
            StatusId = statusId;
        }
    }

    public class OnceDamageEffectDefinition : EffectDefinition
    {
        public OnceDamageEffectDefinition(int amount, int targetIndex = 0)
            : base(EffectType.Damage, amount, targetIndex)
        {
        }
    }
}
