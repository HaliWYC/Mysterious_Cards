using UnityEngine;
using UnityEngine.Localization;

namespace Mysterious_Cards.Ability
{
    // 关键词模板只定义触发语义和显示信息，不保存本局订阅或某张卡的效果。
    public abstract class Ability_SO : ScriptableObject
    {
        [SerializeField, Min(1)] private int abilityId;
        [SerializeField] private LocalizedString abilityName = new();
        [SerializeField, InlineDescription] private LocalizedString description = new();

        public int AbilityId => abilityId;
        public LocalizedString AbilityName => abilityName;
        public LocalizedString Description => description;
        public abstract AbilityTrigger Trigger { get; }
    }
}
