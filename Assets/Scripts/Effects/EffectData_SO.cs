using UnityEngine;

namespace Mysterious_Cards.Effects
{
    // 参数属于效果资产；在本卡条目中指定目标槽，再生成只读定义。
    public abstract class EffectData_SO : ScriptableObject
    {
        public abstract EffectDefinition Build(int targetIndex);
    }
}
