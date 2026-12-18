using System;
using System.Collections.Generic;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEngine;

[CreateAssetMenu(fileName = "CombatSetup", menuName = "Mysterious_Cards/Combat/Setup")]
public class CombatSetup_SO : ScriptableObject
{
    public const string HeroCardId = "hero";

    [Serializable]
    public struct Placement
    {
        public CardData_SO card;
        [Range(0, 1)] public int ownerId;
        [Range(0, BoardState.Rows - 1)] public int row;
        [Range(0, BoardState.Columns - 1)] public int column;
    }

    [Serializable]
    public sealed class HeroSetup
    {
        // 保留旧资产的坐标字段，场外开局不使用预设进场格。
        [HideInInspector] public int row;
        [HideInInspector] public int column;
        [Min(1)] public int maxHealth = 30;
        [Min(0)] public int attack = 2;
        [Min(0)] public int armor;
        [Min(0), InspectorName("基础步幅"), Tooltip("英雄进场后每次移动最多走几格，晋升和状态加成另计。")]
        public int movementRange = 2;
        [InspectorName("起始序列")] public SequenceData_SO sequence;
        [InspectorName("开局候选能力 ID"), Tooltip("按展示顺序填写起始序列的候选 Entry Id。填多项时开局选一，单项自动装备。中立英雄留空。")]
        public string[] entryIds = Array.Empty<string>();

        public bool HasValidStats => maxHealth > 0 && attack >= 0 && armor >= 0 && movementRange >= 0;

        public UnitDefinition Build()
        {
            var affiliation = new CardAffiliation(CardAffiliationType.Neutral);
            var abilities = Array.Empty<AbilityDefinition>();
            if (sequence)
            {
                abilities = DefinitionBuilder.BuildStartingAbilities(sequence, entryIds);
                affiliation = new CardAffiliation(CardAffiliationType.Pathway, sequence.Pathway);
            }
            else if (entryIds is { Length: > 0 })
                throw new ArgumentException("已选能力缺少起始序列。");

            return new UnitDefinition(HeroCardId, maxHealth, attack, armor,
                baseMovementRange: movementRange, baseMovesPerTurn: 1, baseAttacksPerTurn: 1, baseAbilityRange: 0,
                abilities: abilities, actionType: ActionType.Melee, cardAffiliation: affiliation,
                digestionLimit: sequence ? sequence.DigestionLimit : 10,
                digestionInterval: sequence ? sequence.DigestionInterval : 2,
                advancement: sequence ? DefinitionBuilder.BuildAdvancement(sequence) : null);
        }
    }

    [Header("卡牌定义与双方牌组")]
    public CardData_SO[] cards;
    [InspectorName("P1 牌组")] public DeckData_SO p1Deck;
    [InspectorName("P2 牌组")] public DeckData_SO p2Deck;
    [InspectorName("小丑测试备牌"), Tooltip("双方默认测试套牌共用此配置。每项一张，完成晋升后洗入各自牌库。自组套牌仅加入玩家实际选好的备牌。")]
    public CardData_SO[] clownDeck = Array.Empty<CardData_SO>();
    [Tooltip("正式构筑按卡牌 ID 与稀有度限制副本数。测试牌组含五张同名卡，须关闭此项。")]
    public bool enforceCopyLimits = true;

    [Header("洗牌与抽牌")]
    public bool shuffle = true;
    [Tooltip("固定洗牌和随机先手。更改牌组后，同一个种子的起手可能改变。测试种子见开发手册的场景管理章节。")]
    public bool fixedSeed;
    public int seed = 1;
    [Min(0)] public int openingHand = 4;
    [Min(0)] public int drawsPerTurn = 1;
    [Min(1)] public int handLimit = 10;
    public bool firstPlayerDraws = true;

    [Header("调试布阵，关闭时仅登记双方场外英雄")]
    public bool usePlacement;
    public Placement[] placement;
    public Placement[] OpeningUnits => usePlacement && placement != null ? placement : Array.Empty<Placement>();

    [Header("战场显示")]
    [Tooltip("上排为攻击、生命、护甲，下排为星光、治疗和雾气。两张地图共用。")]
    public Texture2D combatSymbols;
    [Tooltip("资源图集。每行从左至右为魔药、金镑、灵性，上排为空，下排为满。")]
    public Texture2D resourceSymbols;
    [Tooltip("占卜图集。上排为奇数和偶数，下排为普通和启示吊坠。")]
    public Texture2D revelationSymbols;
    [Tooltip("卡面与英雄头像共用的半透明护罩。")]
    public Material shieldMaterial;
    [Tooltip("角色站在火中时，在立绘边缘显示火舌，保留阵营框和数字。")]
    public Shader cardFireShader;
    [Tooltip("满手时展示溢出的卡面并沿中线撕开。")]
    public Shader cardTearShader;

    [Header("双方英雄（场外开局，首次进场自选后排空格，不计普通单位容量）")]
    [InspectorName("英雄立绘")] public Sprite heroArtwork;
    [InspectorName("P1 英雄")] public HeroSetup p1Hero = new();
    [InspectorName("P2 英雄")] public HeroSetup p2Hero = new();

    [Header("先手与场上普通单位容量")]
    [InspectorName("随机先手"), Tooltip("每局重新决定先后手。单人模式固定由玩家先手，联机由房间服务器统一决定。")]
    public bool randomFirstPlayer = true;
    [Range(0, 1), InspectorName("固定先手（0 为 P1，1 为 P2）"), Tooltip("仅在关闭随机先手后生效。")]
    public int firstPlayer = 1;
    [Min(1)] public int capacity = 8;

    [Header("金镑 · 起始上限、己方回合增长与封顶")]
    [Min(0)] public int gold = 1;
    [Min(0)] public int goldGrowth = 1;
    [Min(0)] public int goldCap = 10;

    [Header("灵性 · 初始值、上限与每己方回合恢复")]
    [Min(0)] public int spirituality = 6;
    [Min(0)] public int spiritCap = 6;
    [Min(0)] public int recovery = 2;

    public string[] ClownDeckIds() => Array.ConvertAll(clownDeck ?? Array.Empty<CardData_SO>(), card =>
        card && Array.IndexOf(cards, card) >= 0 ? card.CardId : throw new ArgumentException($"{name} 的小丑备牌引用无效。"));

    public BattleRules CreateBattle(IReadOnlyDictionary<string, CardDefinition> definitions, int? forcedSeed = null,
        int? forcedFirstPlayer = null)
    {
        if (definitions.ContainsKey(HeroCardId))
            throw new ArgumentException($"{name} 的测试卡表使用了英雄保留 ID {HeroCardId}。");

        var battle = new BattleRules(definitions.Values, capacity, gold, spirituality, recovery);
        foreach (var item in OpeningUnits)
        {
            if (!item.card || Array.IndexOf(cards, item.card) < 0)
                throw new ArgumentException($"{name} ({item.row},{item.column}) 未引用当前卡表中的卡。");

            battle.Spawn(item.card.CardId, item.ownerId, BoardState.Index(item.row, item.column));
        }

        // 英雄在普通布置之后登记，保留已有单位的入场顺序和实例编号。
        PlaceHero(battle, 0, p1Hero);
        PlaceHero(battle, 1, p2Hero);

        if (!p1Deck || !p2Deck)
            throw new ArgumentException($"{name} 需要为双方指定牌组。");

        var rules = new DeckRules(openingHand, drawsPerTurn, handLimit, firstPlayerDraws,
            goldGrowth, goldCap, spiritCap, shuffle, enforceCopyLimits);
        int deckSeed = forcedSeed ?? (fixedSeed ? seed : Guid.NewGuid().GetHashCode());
        var reserve = ClownDeckIds();
        battle.PrepareDecks(p1Deck.CardIds(cards), p2Deck.CardIds(cards), rules, deckSeed, reserve, reserve);

        battle.BeginMatch(forcedFirstPlayer ?? (randomFirstPlayer ? (int?)null : firstPlayer));
        return battle;
    }

    private void PlaceHero(BattleRules battle, int ownerId, HeroSetup hero)
    {
        string label = $"{name} P{ownerId + 1} 英雄";
        if (hero == null || !hero.HasValidStats)
            throw new ArgumentException($"{label} 缺少配置或基础数值无效。");

        UnitDefinition definition;
        try
        {
            definition = hero.Build();
        }
        catch (ArgumentException error)
        {
            throw new ArgumentException($"{label}：{error.Message}", error);
        }
        battle.SpawnReserveHero(ownerId, definition);
    }
}
