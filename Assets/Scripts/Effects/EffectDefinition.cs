using System;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Effects
{
    public class EffectDefinition
    {
        public const int ScryChoices = 3;

        public EffectType Type { get; }
        public int Amount { get; }
        public int TargetIndex { get; }
        public UnitStatModifiers Modifiers { get; }
        public int Duration { get; }
        public int Radius { get; }
        public UnitKeyword Keyword { get; }
        public string StatusId { get; }
        public bool IsScry => Type == EffectType.Scry || Type == EffectType.ReadHand || Type == EffectType.Dream;
        public int SuccessCooldown { get; }
        public int FailureCooldown { get; }

        public EffectDefinition(EffectType type, int amount, int targetIndex = 0,
            UnitStatModifiers modifiers = default, int duration = 0, string statusId = null,
            int? successCooldown = null, int? failureCooldown = null, int radius = 0,
            UnitKeyword keyword = UnitKeyword.None)
        {
            if (!Enum.IsDefined(typeof(EffectType), type))
                throw new NotSupportedException($"无对应效果处理器 {type}。");

            if (amount < 0 || duration < 0 || targetIndex < 0)
                throw new ArgumentException("效果数值、持续回合和目标槽索引不能为负数。");
            if (radius < 0 || type != EffectType.Fire && radius != 0)
                throw new ArgumentOutOfRangeException(nameof(radius));
            if (type == EffectType.Fire && (amount == 0 || duration == 0))
                throw new ArgumentException("火焰伤害和持续回合数必须为正数。");
            if (amount == 0 && type is EffectType.Discover or EffectType.GainRevelation)
                throw new ArgumentOutOfRangeException(nameof(amount), "候选牌数和获得的启示点数必须为正数。");
            if (type == EffectType.EnsureCrisis && amount is < 1 or > 100)
                throw new ArgumentOutOfRangeException(nameof(amount), "危机感知概率须为 1 到 100。");
            if (type == EffectType.StepAttack && (amount == 0 || duration == 0))
                throw new ArgumentException("逐步增攻须指定每步增量和每回合生效的最大步数。");
            if (amount == 0 && type is EffectType.TemporaryMovement or EffectType.ReduceCrisisCooldown
                or EffectType.ReplayOnPrecision or EffectType.PreciseDraw)
                throw new ArgumentOutOfRangeException(nameof(amount), "行动力、冷却缩减和精准击杀收益须为正数。");

            if (type == EffectType.AddStatus && string.IsNullOrWhiteSpace(statusId))
                throw new ArgumentException("添加状态时须指定状态ID。", nameof(statusId));

            if (type is EffectType.GrantKeyword or EffectType.RemoveKeyword)
            {
                if (keyword == UnitKeyword.None || !Enum.IsDefined(typeof(UnitKeyword), keyword) ||
                    duration != 0 || amount != 0)
                    throw new ArgumentException("赋予或移除关键词须指定一项有效关键词，不填写数值或回合数。");
            }
            else if (keyword != UnitKeyword.None)
                throw new ArgumentException("只有关键词效果可以指定关键词。", nameof(keyword));
            Keyword = keyword;
            Type = type;
            if (type == EffectType.Dream || type == EffectType.CrisisSense)
            {
                if (amount <= 0 || type == EffectType.CrisisSense && amount > 100)
                    throw new ArgumentOutOfRangeException(nameof(amount));
                SuccessCooldown = successCooldown ?? 2;
                FailureCooldown = type == EffectType.Dream ? SuccessCooldown : 0;
                if (SuccessCooldown <= 0 || type == EffectType.Dream && failureCooldown.HasValue && failureCooldown != SuccessCooldown)
                    throw new ArgumentException("梦境与危机感知各使用一个正数冷却。");
            }
            else if (IsScry)
            {
                SuccessCooldown = successCooldown ?? (type == EffectType.ReadHand ? 2 : 3);
                FailureCooldown = failureCooldown ?? (type == EffectType.ReadHand ? 3 : 2);
                if (SuccessCooldown <= 0 || FailureCooldown <= 0)
                    throw new ArgumentException("占卜成功和失败的冷却都须至少为一个己方回合。");
            }
            Amount = amount;
            TargetIndex = targetIndex;
            Modifiers = modifiers;
            Duration = duration;
            Radius = radius;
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
