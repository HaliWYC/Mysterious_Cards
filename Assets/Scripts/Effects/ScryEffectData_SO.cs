using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Scry", menuName = "Mysterious_Cards/Effects/Scry")]
    public class ScryEffectData_SO : EffectData_SO
    {
        [SerializeField, Tooltip("勾选时猜对方手牌，否则猜己方牌库顶。两者均绑定 Owner 目标槽。")]
        private bool readHand;

        [SerializeField, Min(1), Tooltip("猜对后第几个己方回合可再次发动。")]
        private int successCooldown = 3;

        [SerializeField, Min(1), Tooltip("猜错后第几个己方回合可再次发动。")]
        private int failureCooldown = 2;

        public override EffectDefinition Build(int targetIndex)
        {
            return new EffectDefinition(readHand ? EffectType.ReadHand : EffectType.Scry,
                EffectDefinition.ScryChoices, targetIndex,
                successCooldown: successCooldown, failureCooldown: failureCooldown);
        }
    }
}
