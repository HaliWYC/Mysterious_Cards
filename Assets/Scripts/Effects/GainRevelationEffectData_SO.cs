using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Gain Revelation", menuName = "Mysterious_Cards/Effects/Gain Revelation")]
    public sealed class GainRevelationEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), InspectorName("获得启示点"), Tooltip("为己方增加启示点，超出上限的部分不保留。绑定 Owner 玩家槽。")]
        private int amount = 1;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.GainRevelation, amount, targetIndex);
    }
}
