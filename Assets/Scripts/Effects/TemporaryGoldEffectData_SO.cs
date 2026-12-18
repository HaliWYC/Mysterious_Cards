using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Temporary Gold", menuName = "Mysterious_Cards/Effects/Temporary Gold")]
    public sealed class TemporaryGoldEffectData_SO : EffectData_SO
    {
        [SerializeField, Min(1), Tooltip("绑定到 Owner 目标槽。对手回合获得的临时金镑在下个己方回合生效。")]
        private int amount = 1;

        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.TemporaryGold, amount, targetIndex);
    }
}
