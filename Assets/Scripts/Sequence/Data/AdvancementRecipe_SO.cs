using Mysterious_Cards.Combat;
using UnityEngine;

// 本批配方支持一只专属猎物和一朵地面采集物，序列引用资产，运行中不会修改配置。
[CreateAssetMenu(fileName = "New Potion Recipe", menuName = "Mysterious_Cards/Sequence/Potion Recipe")]
public sealed class AdvancementRecipe_SO : ScriptableObject
{
    [Min(1), InspectorName("成年霍纳奇斯灰山羊生命")] public int goatHealth = 5;
    [Min(1), InspectorName("材料刷新间隔（己方回合）")] public int refreshTurns = 5;
    [Min(1), InspectorName("晋升时长（己方回合）")] public int duration = 2;
    [InspectorName("成年霍纳奇斯灰山羊")] public Sprite goatArtwork;
    [InspectorName("完整人脸玫瑰")] public Sprite roseArtwork;

    internal AdvancementRecipe Build() => new(goatHealth, refreshTurns, duration);
}
