using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Ability
{
    // 一张卡的本地能力条目。AbilityId 可以重复，EntryId 在本卡内唯一。
    public class AbilityDefinition
    {
        public string EntryId { get; }
        public int AbilityId { get; }
        public AbilityTrigger Trigger { get; }
        public IReadOnlyList<AbilityTargetType> Targets { get; }
        public IReadOnlyList<EffectDefinition> Effects { get; }
        public ResourceCost Cost { get; }

        public AbilityDefinition(string entryId, int abilityId, AbilityTrigger trigger,
            IEnumerable<AbilityTargetType> targets, IEnumerable<EffectDefinition> effects, ResourceCost cost = default)
        {
            if (string.IsNullOrWhiteSpace(entryId) || entryId != entryId.Trim())
                throw new ArgumentException("条目ID不能为空或带首尾空格。", nameof(entryId));

            if (abilityId <= 0)
                throw new ArgumentOutOfRangeException(nameof(abilityId));

            if (!Enum.IsDefined(typeof(AbilityTrigger), trigger))
                throw new NotSupportedException($"无对应触发器 {trigger}。");

            if (!cost.IsValid || (trigger != AbilityTrigger.Activate && (cost.Gold != 0 || cost.Spirituality != 0)))
                throw new ArgumentException("发动费用无效或为自动触发重复配置了费用。", nameof(cost));

            var slots = new List<AbilityTargetType>(targets ?? throw new ArgumentNullException(nameof(targets)));
            var copy = new List<EffectDefinition>(effects ?? throw new ArgumentNullException(nameof(effects)));
            if (slots.Count == 0 || copy.Count == 0)
                throw new ArgumentException("请配置目标槽和对应的效果。");

            foreach (var slot in slots)
            {
                if (!Enum.IsDefined(typeof(AbilityTargetType), slot))
                    throw new NotSupportedException($"无对应目标处理器 {slot}。");

                // 启封由卡牌定义区分事件和单位。遗响及回合触发仍须自动确定目标。
                if (trigger != AbilityTrigger.Activate && trigger != AbilityTrigger.Unseal &&
                    (slot == AbilityTargetType.Ally || slot == AbilityTargetType.Enemy))
                    throw new NotSupportedException("自动触发不支持手动选取目标。");

                if (trigger == AbilityTrigger.Echoes && slot == AbilityTargetType.Self)
                    throw new NotSupportedException("遗响不能以已经死亡的自身为目标。");
            }

            var used = new bool[slots.Count];
            foreach (var effect in copy)
            {
                if (effect == null || effect.TargetIndex < 0 || effect.TargetIndex >= slots.Count)
                    throw new ArgumentException("效果为空或引用了无效目标槽。", nameof(effects));

                used[effect.TargetIndex] = true;
            }

            if (Array.IndexOf(used, false) >= 0)
                throw new ArgumentException("存在没有效果使用的目标槽。", nameof(targets));

            EntryId = entryId;
            AbilityId = abilityId;
            Trigger = trigger;
            Targets = slots.AsReadOnly();
            Effects = copy.AsReadOnly();
            Cost = cost;
        }
    }
}
