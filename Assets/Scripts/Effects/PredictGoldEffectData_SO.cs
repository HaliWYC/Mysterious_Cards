using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Predict Gold", menuName = "Mysterious_Cards/Effects/Predict Gold")]
    public sealed class PredictGoldEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0), InspectorName("猜对增加消化进度"), Tooltip("下个对手回合结束时判断剩余金镑的奇偶。绑定 Owner 玩家槽。")]
        private int digestion = 1;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.PredictGold, digestion, targetIndex);
    }
}
