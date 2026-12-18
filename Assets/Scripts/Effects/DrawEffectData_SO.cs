using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Draw", menuName = "Mysterious_Cards/Effects/Draw")]
    public class DrawEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), Tooltip("为来源卡的拥有者抽牌，绑定到 Owner 目标槽。")]
        private int amount = 1;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(EffectType.Draw, amount, targetIndex);
        }
    }
}
