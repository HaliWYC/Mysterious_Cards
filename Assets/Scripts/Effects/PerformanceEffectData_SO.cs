using System;
using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "Performance", menuName = "Mysterious_Cards/Effects/Performance")]
    public sealed class PerformanceEffectData_SO : EffectData_SO
    {
        [SerializeField] private EffectType type = EffectType.ConjureKnives;
        [SerializeField, Min(0), Tooltip("效果量。压轴表演为最多追加次数，永不谢幕为每次永久增加的伤害。")]
        private int amount;
        [SerializeField, Min(0), Tooltip("帷幕之后的隐匿回合数，或钢丝舞者单回合计入的最大移动格数。")]
        private int duration;

        public override EffectDefinition Build(int targetIndex)
        {
            if (type is < EffectType.ReduceCrisisCooldown or > EffectType.PreciseReturn)
                throw new InvalidOperationException(name + " 请选择表演类效果。");
            return new EffectDefinition(type, amount, targetIndex, duration: duration);
        }
    }
}
