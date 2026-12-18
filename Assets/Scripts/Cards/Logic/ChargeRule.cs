using System;

namespace Mysterious_Cards.Cards
{
    // 一条规则只负责获取共鸣。多条规则相加，同一实例的主动能力共用这份点数。
    public sealed class ChargeRule
    {
        public ChargeTrigger Trigger { get; }
        public int Amount { get; }
        public ChargeCount Count { get; }
        public CreatureType Creature { get; }
        public int Every { get; }

        public ChargeRule(ChargeTrigger trigger, int amount = 1, ChargeCount count = ChargeCount.Fixed,
            CreatureType creature = CreatureType.Unspecified, int every = 1)
        {
            if (!Enum.IsDefined(typeof(ChargeTrigger), trigger) || !Enum.IsDefined(typeof(ChargeCount), count) ||
                !Enum.IsDefined(typeof(CreatureType), creature))
                throw new ArgumentException("无效的共鸣触发时机、计数方式或生物类别。");
            if (amount <= 0 || every <= 0)
                throw new ArgumentException("共鸣点数和每组数量必须为正数。");
            if (count == ChargeCount.Fixed && (creature != CreatureType.Unspecified || every != 1))
                throw new ArgumentException("固定获得共鸣时不按生物类别或数量分组。");

            Trigger = trigger;
            Amount = amount;
            Count = count;
            Creature = creature;
            Every = every;
        }
    }
}
