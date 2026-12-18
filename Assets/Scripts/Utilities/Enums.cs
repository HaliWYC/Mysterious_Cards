#region Cards
public enum CardType
{
    Unit = 0, Building = 1, Location = 2, Event = 3, Story = 4, Item = 5
}
public enum CreatureType
{
    Unspecified = 0, // 尚未配置，不是一种有效生物类别

    Human = 1,      // 人类
    Beast = 2,      // 野兽
    Plant = 3,      // 植物

    Undead = 4,     // 不死生物
    Spirit = 5,     // 灵体
    Wraith = 6,     // 怨魂

    Construct = 7   // 构装体／人工造物
}
public enum ItemType
{
    SealArtifact = 0, Consumable = 1, Food = 2, Drink = 3
}

public enum CardRarity
{
    // 4 级档案沿用 Standard 和原始序号，保持既有卡表、联机数据及筛选顺序兼容。
#if UNITY_EDITOR
    [UnityEngine.InspectorName("4 级档案")]
#endif
    Standard = 0,
#if UNITY_EDITOR
    [UnityEngine.InspectorName("3 级档案")]
#endif
    Grade3 = 1,
#if UNITY_EDITOR
    [UnityEngine.InspectorName("2 级档案")]
#endif
    Grade2 = 2,
#if UNITY_EDITOR
    [UnityEngine.InspectorName("1 级档案")]
#endif
    Grade1 = 3,
#if UNITY_EDITOR
    [UnityEngine.InspectorName("0 级档案")]
#endif
    Grade0 = 4
}

public enum CardAffiliationType
{
    Unspecified = 0, // 尚未配置，不是合法的中立牌
    Neutral = 1,     // 中立牌
    Pathway = 2      // 途径牌，具体途径另存
}

public enum AbilityTargetType
{
    Self = 0, Ally = 1, Enemy = 2, FirstAlly = 3, Owner = 4, AllEnemies = 5, Cell = 6, Hero = 7,
    EnemyCharacter = 8 // 敌方单位与英雄，排除材料生物
}

public enum ActionType
{
    Melee = 0, Ranged = 1
}

// 关键词的数值同时用于卡表和房间快照。每项占用一个独立的位。
[System.Flags]
public enum UnitKeyword
{
    None = 0,
    Vigil = 1
}

public enum AbilityTrigger
{
    Unseal = 0, Echoes = 1, Activate = 2, TurnStart = 3, Advance = 4, Passive = 5, Fulfillment = 6,
    HeroProtected = 7, ActiveMove = 8
}

public enum ChargeTrigger { CardPlayed = 0, TurnStart = 1, TurnEnd = 2, Deployed = 3, PreciseKill = 4 }
public enum ChargeCount { Fixed = 0, AlliedUnits = 1, StartingDeck = 2 }

// 每个能力条目独立配置。None 时不展示启示选项。
public enum RevelationEffect { None = 0, Retry = 1, Preserve = 2, Draw = 3, DivineGold = 4, SecondAlly = 5 }

public enum EffectType
{
    Damage = 0, Heal = 1, Armor = 2, RemoveArmor = 3, AddStatus = 4, Cleanse = 5, Modify = 6,
    Draw = 7, Shield = 8, Scry = 9, ReadHand = 10, Dream = 11, CrisisSense = 12, Stealth = 13, Fire = 14,
    TemporaryGold = 15, Discover = 16, ProtectDivination = 17, PredictGold = 18, GainRevelation = 19,
    GrantKeyword = 20, RemoveKeyword = 21, PredictHarm = 22,
    ReduceCrisisCooldown = 23, EnsureCrisis = 24, TemporaryMovement = 25, StepAttack = 26,
    RetreatStealth = 27, ReplayOnPrecision = 28, ConjureKnives = 29, PreciseDraw = 30, PreciseReturn = 31
}
#endregion

[System.Flags]
public enum ClownAct { None = 0, Safe = 1, Precision = 2, Dance = 4 }

#region Sequence

public enum PathwayType
{
    None = 0,           // 未指定途径，不属于22条途径之一

    Fool = 1,           // 愚者
    Error = 2,          // 错误
    Door = 3,           // 门

    Visionary = 4,      // 空想家
    Sun = 5,            // 太阳
    Tyrant = 6,         // 暴君
    WhiteTower = 7,     // 白塔
    HangedMan = 8,      // 倒吊人

    Darkness = 9,       // 黑暗
    Death = 10,         // 死神
    TwilightGiant = 11, // 黄昏巨人

    RedPriest = 12,     // 红祭司
    Demoness = 13,      // 魔女

    Mother = 14,        // 母亲
    Moon = 15,          // 月亮

    Hermit = 16,        // 隐者
    Paragon = 17,       // 完美者

    WheelOfFortune = 18,// 命运之轮

    BlackEmperor = 19,  // 黑皇帝
    Justiciar = 20,     // 审判者

    Abyss = 21,         // 深渊
    Chained = 22        // 被缚者
}

public enum SequenceRank
{
    Sequence9 = 9,
    Sequence8 = 8,
    Sequence7 = 7,
    Sequence6 = 6,
    Sequence5 = 5,
    Sequence4 = 4,
    Sequence3 = 3,
    Sequence2 = 2,
    Sequence1 = 1,
    Sequence0 = 0
}

#endregion
