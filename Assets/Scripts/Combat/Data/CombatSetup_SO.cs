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

        public bool HasValidStats => maxHealth > 0 && attack >= 0 && armor >= 0;

        internal UnitDefinition Build()
        {
            return new UnitDefinition(HeroCardId, maxHealth, attack, armor,
                baseMovementRange: 2, baseMovesPerTurn: 1, baseAttacksPerTurn: 2, baseAbilityRange: 0,
                abilities: Array.Empty<AbilityDefinition>(), actionType: ActionType.Melee,
                cardAffiliation: new CardAffiliation(CardAffiliationType.Neutral));
        }
    }

    [Header("卡牌定义与双方牌组")]
    public CardData_SO[] cards;
    [InspectorName("P1 牌组")] public DeckData_SO p1Deck;
    [InspectorName("P2 牌组")] public DeckData_SO p2Deck;
    [Tooltip("正式构筑按卡牌 ID 与稀有度限制副本数。当前 26 张测试牌组含五张同名卡，关闭此项。")]
    public bool enforceCopyLimits = true;

    [Header("洗牌与抽牌")]
    public bool shuffle = true;
    [Tooltip("默认随机洗牌。使用当前测试牌组时，勾选并设为 68020 可让双方起手抽到三种新魔法与斥候。")]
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

    [Header("双方英雄（场外开局，首次进场自选后排空格，不计普通单位容量）")]
    [InspectorName("英雄立绘")] public Sprite heroArtwork;
    [InspectorName("P1 英雄")] public HeroSetup p1Hero = new();
    [InspectorName("P2 英雄")] public HeroSetup p2Hero = new();

    [Header("先手与场上普通单位容量")]
    [Range(0, 1)] public int firstPlayer = 1;
    [Min(1)] public int capacity = 8;

    [Header("金镑 · 起始上限、己方回合增长与封顶")]
    [Min(0)] public int gold = 1;
    [Min(0)] public int goldGrowth = 1;
    [Min(0)] public int goldCap = 10;

    [Header("灵性 · 初始值、上限与每己方回合恢复")]
    [Min(0)] public int spirituality = 6;
    [Min(0)] public int spiritCap = 6;
    [Min(0)] public int recovery = 2;

    public BattleRules CreateBattle(IReadOnlyDictionary<string, CardDefinition> definitions)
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
        int deckSeed = fixedSeed ? seed : Guid.NewGuid().GetHashCode();
        battle.PrepareDecks(p1Deck.CardIds(cards), p2Deck.CardIds(cards), rules, deckSeed);

        if (!battle.BeginTurn(firstPlayer, 1))
            throw new InvalidOperationException($"{name} 首回合初始化失败。");
        return battle;
    }

    private void PlaceHero(BattleRules battle, int ownerId, HeroSetup hero)
    {
        string label = $"{name} P{ownerId + 1} 英雄";
        if (hero == null || !hero.HasValidStats)
            throw new ArgumentException($"{label} 缺少配置或基础数值无效。");

        battle.SpawnReserveHero(ownerId, hero.Build());
    }
}
