using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Predict Harm", menuName = "Mysterious_Cards/Effects/Predict Harm")]
    public sealed class PredictHarmEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(0), InspectorName("命中后获得的护甲"), Tooltip("预言敌方下回合首名将受伤的友军。绑定 Ally 槽。")]
        private int armor = 4;

        public override EffectDefinition Build(int targetIndex) => new(EffectType.PredictHarm, armor, targetIndex);
    }
}
