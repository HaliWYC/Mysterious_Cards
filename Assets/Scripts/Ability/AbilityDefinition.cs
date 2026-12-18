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
        // 0 沿用单位能力射程，非零由本条主动能力单独指定。
        public int Range { get; }
        // 正数表示改用单位自身的共鸣发动，独立于普通攻击次数。
        public int ChargeCost { get; }
        public RevelationEffect Revelation { get; }
        public bool IsScry => Effects[0].IsScry;
        public bool ConjuresKnives => Effects[0].Type == EffectType.ConjureKnives;
        public bool IsDream => Effects[0].Type == EffectType.Dream;

        internal static bool IsManualTarget(AbilityTargetType slot) =>
            slot is AbilityTargetType.Ally or AbilityTargetType.Enemy or AbilityTargetType.EnemyCharacter;

        public AbilityDefinition(string entryId, int abilityId, AbilityTrigger trigger,
            IEnumerable<AbilityTargetType> targets, IEnumerable<EffectDefinition> effects, ResourceCost cost = default,
            int range = 0, int chargeCost = 0, RevelationEffect revelation = RevelationEffect.None)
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
                if (slot == AbilityTargetType.Cell && trigger != AbilityTrigger.Unseal)
                    throw new NotSupportedException("选格效果需要由出牌时的启封触发。");

                // 启封由卡牌定义区分事件和单位。遗响及回合触发仍须自动确定目标。
                if (trigger != AbilityTrigger.Activate && trigger != AbilityTrigger.Unseal && IsManualTarget(slot))
                    throw new NotSupportedException("自动触发不支持手动选取目标。");

                if (trigger == AbilityTrigger.Echoes && slot == AbilityTargetType.Self)
                    throw new NotSupportedException("遗响不能以已经死亡的自身为目标。");
            }

            var used = new bool[slots.Count];
            foreach (var effect in copy)
            {
                if (effect == null || effect.TargetIndex < 0 || effect.TargetIndex >= slots.Count)
                    throw new ArgumentException("效果为空或引用了无效目标槽。", nameof(effects));

                bool forOwner = effect.Type is EffectType.Draw or EffectType.TemporaryGold or EffectType.Discover
                    or EffectType.PredictGold or EffectType.GainRevelation || effect.IsScry;
                if ((slots[effect.TargetIndex] == AbilityTargetType.Cell) != (effect.Type == EffectType.Fire))
                    throw new ArgumentException("火焰效果须与战区格目标槽配对。", nameof(effects));
                if ((slots[effect.TargetIndex] == AbilityTargetType.Owner) != forOwner)
                    throw new ArgumentException($"效果 {effect.Type} 与目标槽不匹配。抽牌、资源、发现和占卜使用 Owner 玩家槽。", nameof(effects));

                if (effect.Type == EffectType.PredictHarm &&
                    (trigger != AbilityTrigger.Unseal || copy.Count != 1 || slots[effect.TargetIndex] != AbilityTargetType.Ally))
                    throw new ArgumentException("危机占卜须单独启封，指定一名友方角色。", nameof(effects));
                if (effect.Type is EffectType.Discover or EffectType.PredictGold &&
                    (trigger != AbilityTrigger.Unseal || copy.Count != 1))
                    throw new ArgumentException("发现和金镑占卜须各自作为独立的启封效果。", nameof(effects));

                var target = slots[effect.TargetIndex];
                if (effect.Type is EffectType.ReduceCrisisCooldown or EffectType.EnsureCrisis &&
                    (trigger != AbilityTrigger.Unseal || target != AbilityTargetType.Hero))
                    throw new ArgumentException("危机感知修正须在启封时指定己方英雄。", nameof(effects));
                if (effect.Type == EffectType.RetreatStealth && target != AbilityTargetType.Ally)
                    throw new ArgumentException("攻击后移动的隐匿效果须指定友方角色。", nameof(effects));
                if ((trigger == AbilityTrigger.ActiveMove) != (effect.Type == EffectType.StepAttack) ||
                    trigger == AbilityTrigger.ActiveMove && (copy.Count != 1 || target != AbilityTargetType.Self))
                    throw new ArgumentException("按步数获得攻击力需要独立的自身移动触发。", nameof(effects));
                if (effect.Type == EffectType.ConjureKnives &&
                    (trigger != AbilityTrigger.Activate || target != AbilityTargetType.Self || copy.Count != 1))
                    throw new ArgumentException("生成纸牌飞刀须作为独立的自身主动能力。", nameof(effects));
                if (effect.Type is EffectType.ReplayOnPrecision or EffectType.PreciseDraw or EffectType.PreciseReturn &&
                    (trigger != AbilityTrigger.Unseal || target != AbilityTargetType.Enemy || copy.Count != 2 ||
                     copy[0].Type != EffectType.Damage || copy[0].TargetIndex != effect.TargetIndex))
                    throw new ArgumentException("精准击杀奖励须紧跟同一敌方目标的伤害效果。", nameof(effects));

                // 占卜需等待玩家猜牌，不能在一串自动结算的中途挂起。
                if (effect.IsScry &&
                    (trigger != AbilityTrigger.Activate || copy.Count != 1 ||
                     effect.Type != EffectType.Dream && effect.Amount != EffectDefinition.ScryChoices))
                    throw new ArgumentException("占卜须单独发动，卡牌占卜与灵摆占卜各展示三张牌。", nameof(effects));

                if ((trigger == AbilityTrigger.Passive) != (effect.Type is EffectType.CrisisSense or EffectType.ProtectDivination) ||
                    trigger == AbilityTrigger.Passive && (copy.Count != 1 || slots[effect.TargetIndex] != AbilityTargetType.Self))
                    throw new ArgumentException("危机感知与占卜保护须各自作为独立的自身被动能力。", nameof(effects));

                used[effect.TargetIndex] = true;
            }

            if (Array.IndexOf(used, false) >= 0)
                throw new ArgumentException("存在没有效果使用的目标槽。", nameof(targets));

            if (range < 0 || range > 0 && trigger != AbilityTrigger.Activate)
                throw new ArgumentException("独立射程只能为主动能力配置非负值。", nameof(range));
            if (chargeCost < 0 || chargeCost > 0 && (trigger != AbilityTrigger.Activate || copy[0].IsScry))
                throw new ArgumentException("只有非占卜主动能力可消耗共鸣，费用不能为负数。", nameof(chargeCost));
            bool validRevelation = revelation switch
            {
                RevelationEffect.None => true,
                RevelationEffect.Retry => copy[0].Type == EffectType.ReadHand,
                RevelationEffect.Preserve => copy[0].Type == EffectType.Scry,
                RevelationEffect.Draw => copy[0].Type == EffectType.Discover,
                RevelationEffect.DivineGold => copy[0].Type == EffectType.PredictGold,
                RevelationEffect.SecondAlly => copy[0].Type == EffectType.PredictHarm,
                _ => false
            };
            if (!validRevelation)
                throw new ArgumentException($"启示 {revelation} 与效果 {copy[0].Type} 不匹配。", nameof(revelation));
            Revelation = revelation;
            ChargeCost = chargeCost;
            Range = range;
            EntryId = entryId;
            AbilityId = abilityId;
            Trigger = trigger;
            Targets = slots.AsReadOnly();
            Effects = copy.AsReadOnly();
            Cost = cost;
        }
    }
}
