using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunMaterialTests()
    {
        var agile = Auto("agile", AbilityTrigger.Advance, Self, new EffectDefinition(EffectType.Modify, 0,
            modifiers: new UnitStatModifiers { MovementRange = 1 }));
        var knife = new AbilityDefinition("knife", 4, AbilityTrigger.Activate, new[] { Enemy },
            new[] { damage }, cost: new ResourceCost(0, 1), range: 4);
        var scry = Active("scry", Owner, new EffectDefinition(EffectType.Scry, 3));
        var ranged = Ranged();
        var shot = Auto("shot", AbilityTrigger.Unseal, Enemy, damage);
        var mixed = new AbilityDefinition("mixed", 1, AbilityTrigger.Unseal, new[] { Enemy, Enemy },
            new[] { damage, mark, new EffectDefinition(EffectType.AddStatus, 0, targetIndex: 1,
                modifiers: new UnitStatModifiers { Attack = -1 }, duration: 2, statusId: "test.mark") });
        var cards = new CardDefinition[]
        {
            ranged, Unit("wall"), Unit("runner", distance: 10, attack: 5), Unit("fatal", attack: 30),
            new("shot", new[] { shot }),
            new("bolt", new[] { shot }, requiresCaster: true, spellRange: 4),
            new("scratch", new[] { Auto("scratch", AbilityTrigger.Unseal, Enemy, new OnceDamageEffectDefinition(1)) }),
            new("mixed", new[] { mixed }),
            new("mark", new[] { Auto("mark", AbilityTrigger.Unseal, Enemy, mark) }),
            new("mend", new[] { Auto("mend", AbilityTrigger.Unseal, Ally, heal) })
        };

        // 首个己方回合自然满消化。固定起手，保留牌顶三张，以便排除空牌库造成的占卜失败。
        BattleRules Field(Action<BattleRules> deploy = null, bool onBoard = false, int gold = 3,
            int capacity = 24, int limit = 1, AdvancementRecipe recipe = null, int drawsPerTurn = 0)
        {
            var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8, new[] { agile, knife },
                recipe: recipe ?? new AdvancementRecipe());
            var seer = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 0, new[] { scry },
                cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
                digestionLimit: limit, digestionInterval: 1, advancement: step);
            var battle = new BattleRules(cards, capacity, gold, spirituality: 6, recovery: 0);
            if (onBoard)
                battle.SpawnHero(0, seer, 0);
            else
                battle.SpawnReserveHero(0, seer);
            battle.SpawnReserveHero(1, seer);
            deploy?.Invoke(battle);
            var ids = new[] { "shot", "shot", "bolt", "scratch", "scratch", "mark", "mend", "runner", "mixed",
                "wall", "caster", "shot" };
            battle.PrepareDecks(ids, ids, new DeckRules(9, drawsPerTurn, 10, false, 0, 10, 6, false, false), 42);
            Equal(true, battle.BeginTurn(0, 1));
            return battle;
        }

        void Next(BattleRules b) => Equal(true, b.BeginTurn(1 - b.CurrentPlayer, b.TurnNumber + 1));
        void Pass(BattleRules b, int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                Next(b);
                Next(b);
            }
        }
        BattleAction Seek(BattleRules b) => BattleAction.SeekMaterials(b.CurrentPlayer, b.Hero(b.CurrentPlayer).Id);
        BattleAction Choose(BattleRules b, string id = "agile") =>
            BattleAction.Advance(b.CurrentPlayer, b.Hero(b.CurrentPlayer).Id, id);
        HandCard Copy(BattleRules b, string id) => b.Player(b.CurrentPlayer).Hand.First(c => c.Card.CardId == id);
        UnitState Goat(BattleRules b) => b.Board.At(b.Materials(0).GoatCell);
        bool Public(int cell) => BoardState.Contains(cell) &&
            cell / BoardState.Columns >= BoardState.HomeRows && cell / BoardState.Columns < BoardState.Rows - BoardState.HomeRows;

        // 公共区只留两处候选，不依赖随机数把哪一格分给山羊。两格两侧各有一个施法者。
        void Lanes(BattleRules b)
        {
            foreach (int cell in Enumerable.Range(0, BoardState.Size).Where(Public))
                if (cell != 15 && cell != 19 && cell != 22 && cell != 26)
                    b.Spawn("wall", 0, cell);
            foreach (int column in new[] { 1, 5 })
            {
                b.Spawn("caster", 0, BoardState.Index(1, column));
                b.Spawn("caster", 1, BoardState.Index(3, column));
            }
        }
        void Gather(BattleRules b)
        {
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int rose = state.RoseCell, goat = state.GoatCell;
            Accept(b, BattleAction.Move(0, b.Board.At(rose - 7).Id, rose));
            Accept(b, Cast(b, goat - 7, "hit", goat));
            Accept(b, Hit(b, goat - 7, goat));
            Equal(true, state.Complete);
        }

        Test("寻材校验", "未消化、金镑不足、非本人、空位不足与重复申请都不能扣费或提前晋升", () =>
        {
            var partial = Field(limit: 2);
            Reject(partial, Seek(partial), FailureReason.NotDigested);
            var poor = Field(gold: 2);
            Reject(poor, Seek(poor), FailureReason.Gold);
            var crowded = Field(b => { Lanes(b); b.Spawn("wall", 0, 15); });
            Reject(crowded, Seek(crowded), FailureReason.NoMaterialSpace);
            Equal(false, crowded.Materials(0).Started);
            var reading = Field();
            Accept(reading, BattleAction.Activate(0, reading.Hero(0).Id, "scry"));
            Reject(reading, Seek(reading), FailureReason.Busy);

            var battle = Field(gold: 6);
            Reject(battle, BattleAction.SeekMaterials(0, battle.Hero(1).Id));
            Reject(battle, Choose(battle), FailureReason.MissingMaterials);
            var before = Snapshot(battle);
            for (int i = 0; i < 10; i++)
                Equal(true, battle.Preview(Seek(battle)).Success);
            Equal(before, Snapshot(battle));
            var paid = Accept(battle, Seek(battle)).Events.Single(e => e.Kind == BattleEventType.MaterialsSought);
            Equal(3, paid.Gold);
            var unpreviewed = Field(gold: 6);
            Accept(unpreviewed, Seek(unpreviewed));
            Equal(Snapshot(unpreviewed), Snapshot(battle));
            Reject(battle, Seek(battle), FailureReason.MaterialsStarted);
            Reject(battle, Choose(battle), FailureReason.MissingMaterials);
            Equal((3, true, false), (battle.Player(0).Gold, battle.Materials(0).Started, battle.Materials(1).Started));
        });

        Test("双方材料", "同途径四个地点分离，双方独立收集，山羊不占单位容量", () =>
        {
            var battle = Field(capacity: 1);
            Accept(battle, Seek(battle));
            Accept(battle, PlayFromHand(Copy(battle, "runner"), Front(0)));
            Next(battle);
            Accept(battle, Seek(battle));
            var a = battle.Materials(0);
            var b = battle.Materials(1);
            var cells = new[] { a.GoatCell, a.RoseCell, b.GoatCell, b.RoseCell };
            Equal(true, cells.All(Public));
            Equal(4, cells.Distinct().Count());
            Equal((0, 1), (battle.RoseOwnerAt(a.RoseCell), battle.RoseOwnerAt(b.RoseCell)));
            Equal((0, 1), (Goat(battle).OwnerId, battle.Board.At(b.GoatCell).OwnerId));
            Reject(battle, PlayEvent(Copy(battle, "shot"), Goat(battle)));
            var own = battle.Board.At(b.GoatCell);
            Accept(battle, PlayEvent(Copy(battle, "shot"), own));
            Accept(battle, PlayEvent(Copy(battle, "shot"), own));
            Equal((false, true, -1, 5), (a.HasCrystal, b.HasCrystal, b.GoatCell, Goat(battle).CurrentHealth));
            Reject(battle, Choose(battle));
        });

        Test("灰山羊", "双方不可跨越，归属方可用伤害技能与普攻击杀，山羊不行动也不反击", () =>
        {
            var b = Field(Lanes);
            Accept(b, Seek(b));
            int cell = b.Materials(0).GoatCell;
            var goat = Goat(b);
            var actor = b.Board.At(cell - 7);
            Equal(false, BattleRules.MatchesSlot(goat, 0, Active("characters", EnemyCharacter, damage), 0));
            Equal(true, BattleRules.MatchesSlot(goat, 0, shot, 0));
            Equal((true, 0, 5, false), (goat.IsIngredient, goat.Attack, goat.CurrentHealth, goat.HasActionsLeft));
            Equal((UnitActions.None, UnitActions.None), b.ActionsAt(cell));
            Reject(b, Hit(b, cell, cell + 7));
            Reject(b, BattleAction.Move(0, actor.Id, cell, cell - 6));
            Reject(b, Cast(b, cell - 7, "heal", cell));
            Reject(b, Cast(b, cell - 7, "mark", cell));
            var melee = Accept(b, Hit(b, cell - 7, cell));
            Equal(false, melee.Events.Any(e => e.Kind == BattleEventType.Counter));
            Equal((3, 10), (goat.CurrentHealth, actor.CurrentHealth));
            Next(b);
            Reject(b, Hit(b, cell + 7, cell));
            Reject(b, Cast(b, cell + 7, "hit", cell));
            Reject(b, BattleAction.Move(1, b.Board.At(cell + 7).Id, cell));
            Next(b);
            Accept(b, Cast(b, cell - 7, "hit", cell));
            Equal((true, true), (goat.IsDead, b.Materials(0).HasCrystal));
            Equal(null, b.Board.At(cell));
        });

        Test("敌方角色", "角色槽排除中立材料，普通敌方伤害槽仍可选取它", () =>
        {
            var hit = Active("characters", EnemyCharacter, damage);
            var cast = Auto("bolt", AbilityTrigger.Unseal, EnemyCharacter, damage);
            var bolt = new CardDefinition("bolt", new[] { cast });
            Equal(EnemyCharacter, bolt.PlayTargets.Single());
            Throws<NotSupportedException>(() => Unit("bad", abilities: new[] { cast }));
            Throws<NotSupportedException>(() => Auto("bad", AbilityTrigger.TurnStart, EnemyCharacter, damage));
            var b = new BattleRules(new CardDefinition[] { bolt, Ranged(new[] { hit, Active("hit", Enemy, damage) }),
                new UnitDefinition("neutral", 5, 0, 0, 0, 0, 0, 0, Array.Empty<AbilityDefinition>()) });
            var actor = b.Spawn("caster", 0, 21);
            var neutral = b.SpawnNeutral("neutral", 22);
            Equal(true, b.BeginTurn(0, 1));
            Equal(FailureReason.NeedEnemy, b.PreviewAbility(actor, hit));
            Reject(b, Cast(b, 21, hit.EntryId, 22), FailureReason.NeedEnemy);
            var spell = BattleAction.Play(0, bolt.CardId);
            spell.Targets = new[] { neutral.Id };
            Reject(b, spell, FailureReason.NeedEnemy);
            Accept(b, Cast(b, 21, "hit", 22));
            Equal(2, neutral.CurrentHealth);
        });

        Test("多目标材料", "只允许向伤害槽放入山羊，混合效果保留伤害与其他目标的标记", () =>
        {
            var b = Field(Lanes);
            Accept(b, Seek(b));
            var goat = Goat(b);
            var foe = b.Board.At(b.Materials(0).GoatCell + 7);
            var card = Copy(b, "mixed");
            Reject(b, PlayEvent(card, foe, goat), FailureReason.NeedEnemy);
            Reject(b, PlayEvent(card, goat, goat), FailureReason.NeedEnemy);
            Accept(b, PlayEvent(card, goat, foe));
            Equal((2, 0, 1), (goat.CurrentHealth, goat.Statuses.Count, foe.Statuses.Count));
        });

        Test("材料射线", "山羊只挡所属方射线，玫瑰双向通透，伤害法术可击杀，材料不能担任施法者", () =>
        {
            var b = Field(Lanes);
            Accept(b, Seek(b));
            int g = b.Materials(0).GoatCell, r = b.Materials(0).RoseCell;
            var shotThrough = Cast(b, g - 7, "hit", g + 7);
            Equal(g, b.Preview(shotThrough).BlockerCell);
            Reject(b, shotThrough, FailureReason.Blocked);
            var goat = Goat(b);
            BattleAction Bolt(UnitState caster, UnitState target)
            {
                var spell = PlayEvent(Copy(b, "bolt"), target);
                spell.SourceId = caster.Id;
                return spell;
            }
            Reject(b, Bolt(b.Board.At(g - 7), b.Board.At(g + 7)), FailureReason.Blocked);
            Reject(b, Bolt(goat, b.Board.At(g + 7)));
            Reject(b, PlayEvent(Copy(b, "mark"), goat));
            Reject(b, PlayEvent(Copy(b, "mend"), goat));
            Accept(b, Bolt(b.Board.At(g - 7), goat));
            Accept(b, Cast(b, r - 7, "hit", r + 7));
            Next(b);
            Reject(b, Bolt(b.Board.At(g + 7), goat));
            Accept(b, Bolt(b.Board.At(g + 7), b.Board.At(g - 7)));
            Accept(b, Cast(b, g + 7, "hit", g - 7));
            Accept(b, Cast(b, r + 7, "hit", r - 7));
            Next(b);
            Accept(b, PlayEvent(Copy(b, "shot"), goat));
            Equal(true, b.Materials(0).HasCrystal);
            Accept(b, shotThrough);
        });

        Test("人脸玫瑰", "敌方停留、预览和无效移动均不采集，己方路过即可采集且只触发一次", () =>
        {
            var b = Field(Lanes);
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int r = state.RoseCell;
            Equal(null, b.Board.At(r));
            var runner = b.Board.At(r - 7);
            var enemy = b.Board.At(r + 7);
            Next(b);
            Accept(b, BattleAction.Move(1, enemy.Id, r));
            Equal((false, 0), (state.HasRose, b.RoseOwnerAt(r)));
            Accept(b, BattleAction.Move(1, enemy.Id, r + 7));
            Next(b);
            var through = BattleAction.Move(0, runner.Id, r, r - 6);
            Equal(true, b.Preview(through).Success);
            Reject(b, BattleAction.Move(0, runner.Id, r, r + 7), FailureReason.Occupied);
            Equal((false, 0), (state.HasRose, b.RoseOwnerAt(r)));
            var result = Accept(b, through);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.RoseCollected && e.Cell == r));
            Equal((true, -1, -1, runner), (state.HasRose, state.RoseCell, b.RoseOwnerAt(r), b.Board.At(r - 6)));
            Equal(null, b.Board.At(r));
            var back = Accept(b, BattleAction.Move(0, runner.Id, r));
            Equal(false, back.Events.Any(e => e.Kind == BattleEventType.RoseCollected));
            Reject(b, Choose(b));
            Pass(b, 5);
            Equal((true, -1, runner), (state.HasRose, state.RoseCell, b.Board.At(r)));
        });

        Test("接敌途经", "走近攻击经过玫瑰，停在相邻格攻击山羊，两件材料各结算一次", () =>
        {
            var b = Field(battle =>
            {
                foreach (int cell in Enumerable.Range(0, BoardState.Size).Where(Public))
                    if (cell != 16 && cell != 17)
                        battle.Spawn("wall", 0, cell);
                battle.Spawn("runner", 0, 8);
                battle.Spawn("runner", 0, 11);
            });
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int r = state.RoseCell;
            var actor = b.Board.At(r == 16 ? 8 : 11);
            var attack = BattleAction.Approach(0, actor.Id, Goat(b).Id, r, r - 7);
            Equal(true, b.Preview(attack).Success);
            Equal(false, state.HasRose);
            var result = Accept(b, attack);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.RoseCollected && e.Cell == r));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.CrystalCollected));
            Equal((true, actor), (state.Complete, b.Board.At(r - 7)));
        });

        Test("接敌采摘", "仅有己方山羊可选时预览可用，走近攻击落在玫瑰上一次取得两份材料", () =>
        {
            var b = Field(battle =>
            {
                foreach (int cell in Enumerable.Range(0, BoardState.Size).Where(Public))
                    if (cell != 16 && cell != 17)
                        battle.Spawn("wall", 0, cell);
                battle.Spawn("runner", 0, 8);
                battle.Spawn("runner", 0, 11);
                battle.Spawn("caster", 0, 9);
            });
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int g = state.GoatCell, r = state.RoseCell;
            int from = r == 16 ? 8 : 11;
            var actor = b.Board.At(from);
            Equal(true, (b.ActionsAt(from).ready & UnitActions.Melee) != 0);
            Equal(FailureReason.None, b.PreviewAbility(b.Board.At(9), ranged.Abilities[0]));
            Equal(true, b.Preview(b.MeleeAt(actor, g)).Success);
            var attack = BattleAction.Approach(0, actor.Id, Goat(b).Id, r);
            Equal(true, b.Preview(attack).Success);
            Equal((false, false), (state.HasCrystal, state.HasRose));
            var result = Accept(b, attack);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.RoseCollected));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.CrystalCollected));
            Equal((true, actor), (state.Complete, b.Board.At(r)));
            Pass(b, 6);
            Equal((true, -1, -1), (state.Complete, state.GoatCell, state.RoseCell));
        });

        Test("材料刷新", "每次实际伤害重置山羊的五回合计时，玫瑰独立刷新，满血重生不发结晶", () =>
        {
            var b = Field();
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int g = state.GoatCell, r = state.RoseCell;
            Equal((5, 5), (state.GoatTurns, state.RoseTurns));
            Next(b);
            Equal((5, 5), (state.GoatTurns, state.RoseTurns));
            Next(b);
            Pass(b, 3);
            Equal((1, 1), (state.GoatTurns, state.RoseTurns));
            Accept(b, PlayEvent(Copy(b, "scratch"), Goat(b)));
            Equal((5, 1), (state.GoatTurns, state.RoseTurns));
            Pass(b);
            Equal((g, 4, 4, 5), (state.GoatCell, Goat(b).CurrentHealth, state.GoatTurns, state.RoseTurns));
            Equal(true, Public(state.RoseCell) && state.RoseCell != r && state.RoseCell != g);
            Equal(-1, b.RoseOwnerAt(r));
            Pass(b, 3);
            Accept(b, PlayEvent(Copy(b, "scratch"), Goat(b)));
            Pass(b, 4);
            Equal((g, 3, 1), (state.GoatCell, Goat(b).CurrentHealth, state.GoatTurns));
            var stale = PlayEvent(Copy(b, "shot"), Goat(b));
            Pass(b);
            Reject(b, stale, FailureReason.InvalidTarget);
            Equal(1, b.LastResult.Events.Count(e => e.Kind == BattleEventType.GoatRefreshed));
            Equal((5, 5, false), (Goat(b).CurrentHealth, state.GoatTurns, state.HasCrystal));
            Equal(true, Public(state.GoatCell) && state.GoatCell != g && state.GoatCell != state.RoseCell);
            Equal(null, b.Board.At(g));
            Equal(1, Enumerable.Range(0, BoardState.Size).Count(i => b.Board.At(i)?.IsIngredient == true));
        });

        Test("配方与满场", "按配置设置生命、刷新与晋升时长，公共区被占满时保留材料，腾出位置后再刷新", () =>
        {
            Throws<ArgumentException>(() => new AdvancementRecipe(goatHealth: 0));
            Throws<ArgumentException>(() => new AdvancementRecipe(refreshTurns: 0));
            Throws<ArgumentException>(() => new AdvancementRecipe(duration: 0));
            var b = Field(Lanes, recipe: new AdvancementRecipe(3, 2, 1));
            Accept(b, Seek(b));
            var state = b.Materials(0);
            int g = state.GoatCell, r = state.RoseCell;
            Equal((3, 2, 2), (Goat(b).CurrentHealth, state.GoatTurns, state.RoseTurns));
            Pass(b, 2);
            Equal((g, r, 1, 1), (state.GoatCell, state.RoseCell, state.GoatTurns, state.RoseTurns));
            Accept(b, BattleAction.Move(0, b.Board.At(r - 7).Id, r));
            Accept(b, BattleAction.Move(0, b.Board.At(r).Id, r - 7));
            Pass(b);
            Equal((r, 2, true), (state.GoatCell, state.GoatTurns, state.HasRose));
            Accept(b, PlayEvent(Copy(b, "shot"), Goat(b)));
            Accept(b, Choose(b));
            Equal(1, b.Hero(0).AdvancingTurns);
            Pass(b);
            Equal(SequenceRank.Sequence8, b.Hero(0).HeroSequence);
        });

        Test("场内晋升倒计时", "付费一次，集齐后可自行决定时机。仅英雄休眠，第二个己方回合醒来并获得一次被动", () =>
        {
            var b = Field(battle => { Lanes(battle); battle.Spawn("wall", 1, 1); }, onBoard: true);
            var hero = b.Hero(0);
            Gather(b);
            Equal(0, b.Player(0).Gold);
            Reject(b, Choose(b, "unknown"));
            var advance = Accept(b, Choose(b));
            Equal(1, advance.Events.Count(e => e.Kind == BattleEventType.AdvancementStarted));
            Equal(0, advance.Events.Count(e => e.Kind == BattleEventType.Advanced));
            Equal((2, 2, 6), (hero.AdvancingTurns, hero.MovementRange, b.Player(0).MaxSpirituality));
            Equal(SequenceRank.Sequence9, hero.HeroSequence);
            Equal((true, false, 0, 0), (hero.IsSleeping, hero.HasActionsLeft, hero.MovesLeft, hero.AttacksLeft));
            Equal((UnitActions.None, UnitActions.None), b.ActionsAt(0));
            Reject(b, Choose(b, "knife"));
            Reject(b, BattleAction.Move(0, hero.Id, 7));
            Reject(b, Hit(b, 0, 1));
            Reject(b, BattleAction.Withdraw(0, hero.Id));
            Reject(b, BattleAction.Activate(0, hero.Id, "scry"));
            var spell = PlayEvent(Copy(b, "bolt"), b.Board.At(1));
            spell.SourceId = hero.Id;
            Reject(b, spell);
            Accept(b, PlayFromHand(Copy(b, "runner"), 13));
            Next(b);
            Equal(2, hero.AdvancingTurns);
            var counter = Accept(b, Hit(b, 1, 0));
            Equal(false, counter.Events.Any(e => e.Kind == BattleEventType.Counter));
            Equal((28, 10), (hero.CurrentHealth, b.Board.At(1).CurrentHealth));
            Next(b);
            Equal((1, true), (hero.AdvancingTurns, hero.IsSleeping));
            Reject(b, BattleAction.Move(0, hero.Id, 7), FailureReason.Advancing);
            Reject(b, BattleAction.Activate(0, hero.Id, "scry"));
            Accept(b, BattleAction.Move(0, b.Board.At(13).Id, 6));
            Next(b);
            Equal(1, hero.AdvancingTurns);
            Next(b);
            Equal(1, b.LastResult.Events.Count(e => e.Kind == BattleEventType.Advanced));
            Equal((0, false, 3, 28, 0), (hero.AdvancingTurns, hero.IsSleeping, hero.MovementRange, hero.CurrentHealth, hero.Digestion));
            Equal(SequenceRank.Sequence8, hero.HeroSequence);
            Equal((6, 8), (b.Player(0).Spirituality, b.Player(0).MaxSpirituality));
            Equal(true, hero.Card.Abilities.SequenceEqual(new[] { scry, agile }));
            Accept(b, Hit(b, 0, 1));
            Reject(b, Seek(b));
            Reject(b, Choose(b));
            Pass(b);
            Equal((3, 0), (hero.MovementRange, hero.Digestion));
            Pass(b);
            Equal((3, 1), (hero.MovementRange, hero.Digestion));
        });

        Test("场外晋升倒计时", "收齐可以延后晋升，休眠期间不能进场或占卜，完成后才习得新能力", () =>
        {
            var b = Field(Lanes);
            var hero = b.Hero(0);
            Gather(b);
            Pass(b, 5);
            Equal((0, true, false), (hero.AdvancingTurns, b.Materials(0).Complete, hero.IsSleeping));
            Reject(b, Seek(b));
            Accept(b, BattleAction.Activate(0, hero.Id, "scry"));
            var choice = b.ScryFor(0);
            int answer = Enumerable.Range(0, 3).Single(i => choice.Cards[i] == b.Player(0).PeekTop(1).Single().Card);
            Equal(true, b.GuessScry(0, answer));
            Reject(b, Choose(b, "knife"), FailureReason.Busy);
            Equal(true, b.FinishScry(0, false, 0, 1, 2));
            Equal(3, hero.ScryCooldown("scry"));
            Accept(b, Choose(b, "knife"));
            Equal(3, b.Player(0).Gold);
            Reject(b, BattleAction.Return(0, hero.Id, 0));
            Pass(b);
            Reject(b, BattleAction.Activate(0, hero.Id, "scry"), FailureReason.Advancing);
            Reject(b, BattleAction.Return(0, hero.Id, 0));
            Equal(false, hero.Card.Abilities.Contains(knife));
            Pass(b);
            CheckReserve(b, 0, hero);
            Equal(true, hero.Card.Abilities.SequenceEqual(new[] { scry, knife }));
            Equal((2, false, 1), (hero.MovementRange, hero.IsSleeping, hero.ScryCooldown("scry")));
            Accept(b, BattleAction.Return(0, hero.Id, 0));
            Pass(b);
            Equal(true, hero.HasScryLeft);
        });

        Test("晋升重置疲劳", "仅完成晋升的一方清零，保留回合开始时已受的伤害，下次空抽从一点开始", () =>
        {
            var b = Field(Lanes, drawsPerTurn: 1);
            var owner = b.Player(0);
            var hero = b.Hero(0);
            Pass(b, 4);
            Equal((1, 29), (owner.Fatigue, hero.CurrentHealth));
            Gather(b);
            Accept(b, Choose(b));
            Equal(1, owner.Fatigue);
            Pass(b);
            Equal((2, 27, 1), (owner.Fatigue, hero.CurrentHealth, hero.AdvancingTurns));
            Pass(b);
            Equal(3, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Fatigue).Amount);
            Equal(SequenceRank.Sequence8, hero.HeroSequence);
            Equal((0, 1, 24, 3), (owner.Fatigue, owner.NextFatigue, hero.CurrentHealth, b.Player(1).Fatigue));
            Pass(b);
            Equal((1, 23, 4), (owner.Fatigue, hero.CurrentHealth, b.Player(1).Fatigue));
        });

        Test("晋升前疲劳致死", "最后一轮仪式仍先抽牌，致命疲劳阻止晋升和清零", () =>
        {
            var b = Field(Lanes, drawsPerTurn: 1);
            Pass(b, 4);
            Gather(b);
            Accept(b, Choose(b));
            Pass(b);
            var hero = b.Hero(0);
            hero.LoseHealth(hero.CurrentHealth - 3);
            Pass(b);
            Equal((true, true, 3, SequenceRank.Sequence9), (b.IsFinished, hero.IsDead, b.Player(0).Fatigue, hero.HeroSequence));
            Equal(false, b.LastResult.Events.Any(e => e.Kind == BattleEventType.Advanced));
        });

        Test("晋升中阵亡", "英雄仍可受到致命攻击，立即结束对局，不获得晋升能力", () =>
        {
            var b = Field(battle => { Lanes(battle); battle.Spawn("fatal", 1, 1); }, onBoard: true);
            Gather(b);
            Accept(b, Choose(b));
            Next(b);
            Accept(b, Hit(b, 1, 0));
            Equal((true, 1, true), (b.IsFinished, b.WinnerId, b.Hero(0).IsDead));
            Equal(false, b.BeginTurn(0, b.TurnNumber + 1));
            Equal(SequenceRank.Sequence9, b.Hero(0).HeroSequence);
            Equal(false, b.Hero(0).Card.Abilities.Contains(agile));
        });
    }
}
