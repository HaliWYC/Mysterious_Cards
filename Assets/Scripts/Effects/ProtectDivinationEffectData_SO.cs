using UnityEngine;

namespace Mysterious_Cards.Effects
{
    [CreateAssetMenu(fileName = "New Protect Divination", menuName = "Mysterious_Cards/Effects/Protect Divination")]
    public sealed class ProtectDivinationEffectData_SO : EffectData_SO
    {
        public override EffectDefinition Build(int targetIndex) =>
            new(EffectType.ProtectDivination, 0, targetIndex);
    }
}
