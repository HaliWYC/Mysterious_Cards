using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.Localization;

[CreateAssetMenu(fileName = "SequenceDataSO", menuName = "Mysterious_Cards/Sequence/SequenceData")]
public class SequenceData_SO : ScriptableObject
{
    [SerializeField]
    private PathwayType pathway = PathwayType.None;

    [SerializeField]
    private SequenceRank rank = SequenceRank.Sequence9;

    [SerializeField]
    private LocalizedString sequenceName = new();

    [SerializeField, Min(1), Tooltip("本序列的消化进度上限。")]
    private int digestionLimit = 10;

    [SerializeField, Min(1), Tooltip("每隔多少个己方回合自动获得一点消化进度。")]
    private int digestionInterval = 2;

    [SerializeField, Tooltip("首次晋升后显示的英雄立绘，留空沿用默认立绘。")]
    private Sprite artwork;

    [SerializeField, Tooltip("起始序列可引用同途径的序列 8。留空表示当前没有下一阶。")]
    private SequenceData_SO nextSequence;

    [SerializeField, Min(0), Tooltip("有配方时于寻找材料支付一次。没有配方则在晋升时支付。")]
    private int goldCost;

    [SerializeField, Min(0), Tooltip("晋升到本序列时增加的灵性上限，不回复当前灵性。")]
    private int spiritBonus;

    [SerializeField, Tooltip("指定配方后，先支付金镑收集材料，再选能力开始晋升。")]
    private AdvancementRecipe_SO recipe;

    [SerializeField, Tooltip("起始序列按战斗配置选择。晋升时从本序列候选中选择一项。")]
    private List<CardAbilityEntry> candidates = new();

    public AdvancementRecipe_SO Recipe => recipe;
    public Sprite GoatArtwork => recipe ? recipe.goatArtwork : null;
    public Sprite RoseArtwork => recipe ? recipe.roseArtwork : null;
    public Sprite Artwork => artwork;
    public SequenceData_SO NextSequence => nextSequence;
    public int GoldCost => goldCost;
    public int SpiritBonus => spiritBonus;
    public PathwayType Pathway => pathway;
    public SequenceRank Rank => rank;
    public LocalizedString SequenceName => sequenceName;
    public int DigestionLimit => digestionLimit;
    public int DigestionInterval => digestionInterval;
    public IReadOnlyList<CardAbilityEntry> Candidates => candidates;

    // 预览沿同途径逐阶读取。只接受相邻的更高阶，避免错误引用形成循环。
    internal IEnumerable<SequenceData_SO> Promotions()
    {
        var current = this;
        while (current.nextSequence && current.nextSequence.pathway == pathway &&
               (int)current.nextSequence.rank == (int)current.rank - 1)
        {
            current = current.nextSequence;
            yield return current;
        }
    }
}
