using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

// 编译时只引用纯规则源码。以下卡牌和数值只用于回归。
internal static partial class CombatTests
{
    private static int total;
    private static int failed;

    private static void Test(string id, string description, Action check)
    {
        total++;
        try
        {
            check();
            Console.WriteLine($"PASS {id} {description}");
        }
        catch (Exception error)
        {
            failed++;
            Console.Error.WriteLine($"FAIL {id} {description}\n{error}");
        }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"期望 {expected}，实际 {actual}");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new Exception($"未拒绝无效配置，应抛出 {typeof(T).Name}");
    }

    private static readonly EffectDefinition damage = new OnceDamageEffectDefinition(3);
    private static readonly EffectDefinition heal = new(EffectType.Heal, 5);
    private static readonly EffectDefinition cleanse = new(EffectType.Cleanse, 0);
    private static readonly EffectDefinition mark = new(EffectType.AddStatus, 0,
        modifiers: new UnitStatModifiers { Attack = -1 }, duration: 2, statusId: "test.mark");

    private static AbilityDefinition Active(string id, AbilityTargetType target, params EffectDefinition[] effects)
        => new(id, 1, AbilityTrigger.Activate, new[] { target }, effects);

    private static AbilityDefinition Auto(string id, AbilityTrigger trigger, AbilityTargetType target, EffectDefinition effect)
        => new(id, 10 + (int)trigger, trigger, new[] { target }, new[] { effect });

    private static UnitDefinition Unit(string id, int armor = 0, int attack = 2, int distance = 2,
        AbilityDefinition[] abilities = null, ResourceCost cost = default, int moves = 2)
        => new(id, 10, attack, armor, distance, moves, 2, 3, abilities ?? Array.Empty<AbilityDefinition>(), baseCost: cost);

    private static UnitDefinition Ranged(AbilityDefinition[] abilities = null, int range = 3, string id = "caster")
        => new(id, 10, 2, 0, 2, 2, 2, range, abilities ?? new[]
        {
            Active("hit", Enemy, damage),
            Active("mark", Enemy, mark),
            Active("heal", Ally, heal),
            Active("clean", Ally, cleanse)
        }, ActionType.Ranged);

    private static CardDefinition Support(EffectDefinition effect)
        => new("support", new[] { Auto("give", AbilityTrigger.Unseal, FirstAlly, effect) });

    private static int Front(int owner) =>
        BoardState.Index(BoardState.DeploymentRow(owner, ActionType.Melee), 0);

    private static BattleRules Ready(params (int cell, int owner, UnitDefinition card)[] placements)
    {
        var battle = new BattleRules(placements.Select(p => p.card).Distinct());
        foreach (var p in placements)
            battle.Spawn(p.card.CardId, p.owner, p.cell);
        Equal(true, battle.BeginTurn(0, 1));
        return battle;
    }

    // 下标只用于布置与查看，真实意图传实例 ID。
    private static BattleAction Cast(BattleRules battle, int from, string entry, params int[] cells)
    {
        var source = battle.Board.At(from);
        return BattleAction.Activate(source.OwnerId, source.Id, entry, cells.Select(i => battle.Board.At(i).Id).ToArray());
    }

    private static BattleAction Hit(BattleRules battle, int from, int to)
    {
        var source = battle.Board.At(from);
        return BattleAction.Melee(source.OwnerId, source.Id, battle.Board.At(to).Id);
    }

    private static string Snapshot(BattleRules battle)
    {
        var scry = battle.ScryFor(battle.CurrentPlayer);
        var values = new List<string>
        {
            $"{battle.CurrentPlayer}/{battle.TurnNumber}/{battle.ExecutionId}/{battle.IsFinished}/{battle.WinnerId}",
            $"{battle.PendingGoldTargets}/{battle.PendingGoldDamage}",
            scry == null ? "-" : $"{scry.EntryId}/{scry.GuessIndex}/{scry.Correct}/{scry.RejectedIndex}/{scry.Revealed}/{scry.Protected}/" +
                string.Join(",", scry.Cards.Select(card => card.CardId))
        };
        values.AddRange(battle.Fires.Select(f =>
            $"fire/{f.Center}/{f.Radius}/{f.OwnerId}/{f.SourceId}/{f.Damage}/{f.TurnsP1}/{f.TurnsP2}"));
        for (int side = 0; side < 2; side++)
        {
            var player = battle.Player(side);
            values.Add($"{player.Gold}/{player.MaxGold}/{player.TemporaryGold}/{player.PendingGold}/" +
                $"{player.Spirituality}/{player.MaxSpirituality}/{player.TurnsTaken}/{player.Revelation}");
            values.Add($"{player.DeckCount}/{player.DiscardCount}/{player.Fatigue}/" +
                string.Join(",", player.Hand.Select(c => $"{c.Id}:{c.OwnerId}:{c.Card.CardId}:{c.DrawnTurn}:{c.IsSealed}")));
            if (battle.HasDecks)
                values.Add(string.Join(",", player.PeekTop(player.DeckCount).Select(c => c.Id)));
            var hero = battle.Hero(side);
            var materials = battle.Materials(side);
            values.Add($"{materials.Started}/{materials.GoatCell}/{materials.RoseCell}/{materials.GoatTurns}/" +
                $"{materials.RoseTurns}/{materials.Choice?.EntryId}/{hero?.HeroSequence}/{hero?.AdvancingTurns}");
            if (hero != null && (hero.IsDead || hero.IsOffBoard))
                Record("hero" + side, hero);
            for (int column = 0; column < BoardState.Columns; column++)
                values.Add(battle.Board.TargetAt(BoardState.Reserve(side, column))?.Id.ToString() ?? "-");
        }

        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            var u = battle.Board.At(cell);
            if (u != null)
                Record(cell.ToString(), u);
        }

        void Record(string cell, UnitState u)
        {
            var t = u.Turn;
            values.Add($"{cell}/{u.Id}/{u.OwnerId}/{u.CurrentHealth}/{u.MaxHealth}/{u.CurrentArmor}/{u.HasShield}/{u.Attack}/" +
                $"{u.IsSleeping}/{u.IsDead}/{u.IsOffBoard}/{u.ReturnCell}/{u.MovementRange}/{u.AbilityRange}/" +
                $"{u.MovesLeft}/{u.TemporaryMovement}/{u.AttacksLeft}/{t.TurnNumber}/{t.MovesUsed}/{t.AttacksUsed}/{t.ActionsSpent}/{t.ScryUsed}/" +
                $"{u.Digestion}/{u.ConsecutiveFailures}/{u.Charges}/{t.ChargeUsed}/{u.StealthTurns}/" +
                $"{u.CompletedActs}/{t.StepsMoved}/{t.HasAttacked}/{t.MovedAfterAttack}/{t.Dance}/" +
                string.Join(",", u.Statuses.Select(s => $"{s.SourceId}:{s.Effect.StatusId}:{s.RemainingTurns}")) + "/" +
                string.Join(",", u.Card.Abilities.Select(a => $"{u.Uses(a.EntryId)}:{u.ScryCooldown(a.EntryId)}")));
        }

        return string.Join("|", values);
    }

    private static ActionResult Accept(BattleRules battle, BattleAction action)
    {
        int before = battle.ExecutionId;
        var result = battle.Execute(action);
        if (!result.Success)
            throw new Exception($"合法动作被拒绝，原因 {result.Reason}");

        Equal(before + 1, battle.ExecutionId);
        Equal(battle.ExecutionId, result.ExecutionId);
        return result;
    }

    private static void Reject(BattleRules battle, BattleAction action, FailureReason? expected = null)
    {
        string before = Snapshot(battle);
        var last = battle.LastResult;
        var preview = battle.Preview(action);
        Equal(false, preview.Success);
        Equal(0, preview.Events.Count);
        Equal(before, Snapshot(battle));
        var result = battle.Execute(action);
        Equal(false, result.Success);
        Equal(false, result.Reason == FailureReason.None);
        Equal(expected ?? preview.Reason, result.Reason);
        Equal(preview.Reason, result.Reason);
        Equal(0, result.Events.Count);
        Equal(last, battle.LastResult);
        Equal(before, Snapshot(battle));
    }

    private static void HealthAndArmor()
    {
        Test("C-01", "定义重复使用，伤害与增益仅影响目标实例", () =>
        {
            var card = Unit("guard", armor: 3);
            var effects = new[] { new OnceDamageEffectDefinition(5),
                new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { Attack = 2 }) };
            var abilities = new[] { Active("alter", Ally, effects) };
            var caster = Ranged(abilities);
            effects[0] = damage;
            abilities[0] = null;
            var battle = Ready((0, 0, caster), (1, 0, card), (2, 0, card));
            var a = battle.Board.At(1);
            var b = battle.Board.At(2);
            Accept(battle, Cast(battle, 0, "alter", 1));
            Equal((8, 0, 4), (a.CurrentHealth, a.CurrentArmor, a.Attack));
            Equal((10, 3, 2), (b.CurrentHealth, b.CurrentArmor, b.Attack));
            Equal((10, 3, 2), (card.BaseMaxHealth, card.BaseArmor, card.BaseAttack));
            Equal(true, a.Id != b.Id);
        });

        Test("C-02", "护甲先消耗，第二次伤害不恢复护甲", () =>
        {
            var caster = Ranged(new[] { Active("hit", Enemy, new OnceDamageEffectDefinition(5)) });
            var battle = Ready((0, 0, caster), (3, 1, Unit("guard", armor: 3)));
            var target = battle.Board.At(3);
            Accept(battle, Cast(battle, 0, "hit", 3));
            Equal((8, 0), (target.CurrentHealth, target.CurrentArmor));
            Accept(battle, Cast(battle, 0, "hit", 3));
            Equal((3, 0), (target.CurrentHealth, target.CurrentArmor));
        });

        Test("C-03", "移除过量护甲不伤生命", () =>
        {
            var caster = Ranged(new[] { Active("strip", Enemy, new EffectDefinition(EffectType.RemoveArmor, 5)) });
            var battle = Ready((0, 0, caster), (1, 1, Unit("guard", armor: 3)));
            var target = battle.Board.At(1);
            Accept(battle, Cast(battle, 0, "strip", 1));
            Equal((10, 0), (target.CurrentHealth, target.CurrentArmor));
        });

        Test("C-04", "最大生命归零，护甲不能阻止死亡", () =>
        {
            var lethal = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = -10 });
            var caster = Ranged(new[] { Active("reduce", Enemy, lethal) });
            var battle = Ready((0, 0, caster), (1, 1, Unit("guard", armor: 3)));
            var target = battle.Board.At(1);
            var result = Accept(battle, Cast(battle, 0, "reduce", 1));
            Equal((0, 0, true), (target.MaxHealth, target.CurrentHealth, target.IsDead));
            Equal(null, battle.Board.At(1));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Died));
        });

        Test("C-05", "死亡目标不能通过治疗或移除减益复活", () =>
        {
            var lethal = new EffectDefinition(EffectType.AddStatus, 0, statusId: "test.fatal",
                modifiers: new UnitStatModifiers { MaxHealth = -10 });
            var caster = Ranged(new[] { Active("reduce", Ally, lethal), Active("heal", Ally, heal), Active("clean", Ally, cleanse) });
            var battle = Ready((0, 0, caster), (1, 0, Unit("guard")));
            var target = battle.Board.At(1);
            var healing = Cast(battle, 0, "heal", 1);
            var cleansing = Cast(battle, 0, "clean", 1);
            Accept(battle, Cast(battle, 0, "reduce", 1));
            Reject(battle, healing);
            Reject(battle, cleansing);
            Equal(true, battle.GetUnit(target.Id).IsDead);
            Equal(null, battle.Board.At(1));
        });
    }

    private static void MovementAndMelee()
    {
        Test("C-06", "移动次数与每次可走格数分别计数", () =>
        {
            var battle = Ready((7, 0, Unit("scout")));
            var actor = battle.Board.At(7);
            Reject(battle, BattleAction.Move(0, actor.Id));
            Accept(battle, BattleAction.Move(0, actor.Id, 8));
            Equal(1, actor.MovesLeft);
            Reject(battle, BattleAction.Move(0, actor.Id, 9, 10, 11));
            Accept(battle, BattleAction.Move(0, actor.Id, 9, 10));
            Equal(actor, battle.Board.At(10));
            Equal(0, actor.MovesLeft);
            Reject(battle, BattleAction.Move(0, actor.Id, 11));
        });

        Test("C-07", "移动范围一格可斜走", () =>
        {
            var battle = Ready((0, 0, Unit("scout", distance: 1)));
            var actor = battle.Board.At(0);
            Accept(battle, BattleAction.Move(0, actor.Id, 8));
            Equal(actor, battle.Board.At(8));
            Equal(1, actor.Turn.MovesUsed);
        });

        Test("C-08", "斜移允许穿过两侧已占用的角", () =>
        {
            var battle = Ready((0, 0, Unit("scout", distance: 1)), (1, 0, Unit("friend")), (7, 1, Unit("foe")));
            var actor = battle.Board.At(0);
            var path = battle.Board.FindPath(0, 8);
            Equal(8, path.Single());
            Accept(battle, BattleAction.Move(0, actor.Id, path));
            Equal(actor, battle.Board.At(8));
        });

        Test("C-09", "实际经过敌友占用格或跳步均被拒，允许合法绕行", () =>
        {
            var battle = Ready((0, 0, Unit("scout")), (1, 0, Unit("friend")), (7, 1, Unit("foe")));
            int id = battle.Board.At(0).Id;
            Reject(battle, BattleAction.Move(0, id, 1, 2), FailureReason.Occupied);
            Reject(battle, BattleAction.Move(0, id, 7, 14), FailureReason.Occupied);
            Reject(battle, BattleAction.Move(0, id, 2));
            Reject(battle, BattleAction.Move(0, id, 8, 8));
            var path = battle.Board.FindPath(0, 2);
            Equal("8,2", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, id, path));
        });

        Test("直线寻路", "斥候从 (5,2) 到 (3,2) 直走两步，无障碍横向和正斜同理", () =>
        {
            int from = BoardState.Index(5, 2);
            int to = BoardState.Index(3, 2);
            var battle = Ready((from, 0, Unit("scout")));
            var path = battle.Board.FindPath(from, to);
            Equal("30,23", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, battle.Board.At(from).Id, path));
            Equal("30,37", string.Join(",", battle.Board.FindPath(to, from)));
            Equal("24,25,26,27", string.Join(",", battle.Board.FindPath(23, 27)));
            Equal("26,25,24", string.Join(",", battle.Board.FindPath(27, 24)));
            Equal("31,39,47", string.Join(",", battle.Board.FindPath(23, 47)));
        });

        Test("镜像寻路", "双方两步偏移一列先斜走，偏移两列一行先横走，左右镜像", () =>
        {
            var board = new BoardState();
            foreach (int forward in new[] { -1, 1 })
            foreach (int side in new[] { -1, 1 })
            {
                int row = 3 - 2 * forward;
                int from = BoardState.Index(row, 3);
                int diagonal = BoardState.Index(row + forward, 3 + side);
                int verticalTarget = BoardState.Index(3, 3 + side);
                Equal(true, board.FindPath(from, verticalTarget).SequenceEqual(new[] { diagonal, verticalTarget }));

                int horizontal = BoardState.Index(row, 3 + side);
                int horizontalTarget = BoardState.Index(row + forward, 3 + 2 * side);
                Equal(true, board.FindPath(from, horizontalTarget).SequenceEqual(new[] { horizontal, horizontalTarget }));
            }
        });

        Test("镜像绕障", "首选左右格被占或代价较高时先走前后，接敌也遵守同一规则", () =>
        {
            int from = BoardState.Index(5, 3);
            int ahead = BoardState.Index(4, 3);
            foreach (int side in new[] { -1, 1 })
            {
                int diagonal = BoardState.Index(4, 3 + side);
                int target = BoardState.Index(3, 3 + side);
                int horizontal = BoardState.Index(5, 3 + side);
                int across = BoardState.Index(4, 3 + 2 * side);
                var board = new BoardState();
                Equal(ahead, board.FindPath(from, target, cell => cell == diagonal ? 1 : 0)[0]);
                Equal(diagonal, board.FindPath(from, across, cell => cell == horizontal ? 1 : 0)[0]);
                var attack = Ready((from, 0, Unit("scout")), (target, 1, Unit("foe")));
                Equal(diagonal, attack.Board.FindApproachPath(from, target).Single());
                Equal(ahead, attack.Board.FindApproachPath(from, target, cell => cell == diagonal ? 1 : 0).Single());

                foreach (int owner in new[] { 0, 1 })
                {
                    var walk = Ready((from, 0, Unit("scout")), (diagonal, owner, Unit("blocker")));
                    Equal(true, walk.Board.FindPath(from, target).SequenceEqual(new[] { ahead, target }));
                    var sideways = Ready((from, 0, Unit("scout")), (horizontal, owner, Unit("blocker")));
                    Equal(true, sideways.Board.FindPath(from, across).SequenceEqual(new[] { diagonal, across }));
                    var melee = Ready((from, 0, Unit("scout")), (target, 1, Unit("foe")), (diagonal, owner, Unit("blocker")));
                    Equal(ahead, melee.Board.FindApproachPath(from, target).Single());
                }
            }
        });

        Test("整盘镜像", "左右翻转棋盘、目标与挡路单位后，跨列路径逐格对应", () =>
        {
            int Mirror(int cell) => BoardState.Index(cell / BoardState.Columns, BoardState.Columns - 1 - cell % BoardState.Columns);
            var wall = Unit("wall");
            var left = Ready((8, 0, wall), (17, 1, wall), (22, 1, wall), (24, 0, wall), (32, 0, wall));
            var right = Ready((Mirror(8), 0, wall), (Mirror(17), 1, wall), (Mirror(22), 1, wall),
                (Mirror(24), 0, wall), (Mirror(32), 0, wall));
            for (int from = 0; from < BoardState.Size; from++)
            for (int to = 0; to < BoardState.Size; to++)
            {
                if (from % BoardState.Columns == to % BoardState.Columns || left.Board.At(from) != null || left.Board.At(to) != null)
                    continue;

                var first = left.Board.FindPath(from, to);
                var second = right.Board.FindPath(Mirror(from), Mirror(to));
                Equal(true, first.Select(Mirror).SequenceEqual(second));
            }
        });

        Test("绕障寻路", "敌友均不可穿过或停留，在同样短的路线上贴近连线、减少折返", () =>
        {
            var battle = Ready((37, 0, Unit("scout")), (30, 0, Unit("friend")), (29, 1, Unit("foe")));
            Equal(0, battle.Board.FindPath(37, 30).Length);
            Equal(0, battle.Board.FindPath(37, 29).Length);
            var path = battle.Board.FindPath(37, 23);
            Equal("31,23", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, battle.Board.At(37).Id, path));

            var board = new BoardState();
            var diagonal = board.FindPath(36, 10);
            Equal(4, diagonal.Length);
            Equal(23, diagonal[1]);
            Equal(true, diagonal.SequenceEqual(board.FindPath(36, 10)));
            var directions = diagonal.Zip(diagonal.Prepend(36), (next, last) => next - last).ToArray();
            Equal(2, directions.Zip(directions.Skip(1), (a, b) => a != b).Count(changed => changed));
        });

        Test("格子代价", "等步优先低总代价，不因代价高绕远或改变默认路线", () =>
        {
            var board = new BoardState();
            Equal("31,23", string.Join(",", board.FindPath(37, 23, cell => cell == 31 ? 0 : int.MaxValue)));
            Equal("30,23", string.Join(",", board.FindPath(37, 23)));
            Throws<ArgumentOutOfRangeException>(() => board.FindPath(37, 23, cell => -1));

            var wall = Unit("wall");
            var battle = Ready((37, 0, Unit("scout")), (29, 0, wall), (31, 1, wall));
            var path = battle.Board.FindPath(37, 23, cell => cell == 30 ? int.MaxValue : 0);
            Equal("30,23", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, battle.Board.At(37).Id, path));
        });

        Test("接敌", "走到最短相邻空格，直线优先且不进入敌格，贴身不再移动", () =>
        {
            var battle = Ready((37, 0, Unit("scout")), (16, 1, Unit("foe")));
            var path = battle.Board.FindApproachPath(37, 16);
            Equal("30,23", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, battle.Board.At(37).Id, path));
            Equal(0, battle.Board.FindApproachPath(23, 16).Length);
            Accept(battle, Hit(battle, 23, 16));
        });

        Test("接敌障碍", "避开已占相邻格，目标无效或不可达时不移动", () =>
        {
            var friend = Unit("friend");
            var battle = Ready((37, 0, Unit("scout")), (23, 0, friend), (16, 1, Unit("foe")));
            var path = battle.Board.FindApproachPath(37, 16, cell => cell == 22 ? 1 : 0);
            Equal("30,24", string.Join(",", path));
            Equal(0, battle.Board.FindApproachPath(37, 23).Length);
            Equal(0, battle.Board.FindApproachPath(37, 9).Length);
            Equal(0, battle.Board.FindApproachPath(37, -1).Length);
            var boxed = Ready((0, 0, Unit("scout")), (1, 0, friend), (7, 0, friend), (8, 0, friend), (24, 1, Unit("foe")));
            Equal(0, boxed.Board.FindApproachPath(0, 24).Length);
        });

        Test("C-10", "7×7 战区边界不绕行，不索引越界", () =>
        {
            var battle = Ready((6, 0, Unit("scout")));
            int id = battle.Board.At(6).Id;
            Equal((7, 7, 49), (BoardState.Rows, BoardState.Columns, BoardState.Size));
            Equal(-1, BoardState.Index(0, 7));
            Equal(-1, BoardState.Index(6, -1));
            Equal(35, BoardState.Index(5, 0));
            Equal(48, BoardState.Index(6, 6));
            foreach (int cell in new[] { 6, 7, -1, 49, int.MaxValue })
                Reject(battle, BattleAction.Move(0, id, cell));
            Equal(0, battle.Board.FindPath(6, -1).Length);
            Equal(6, battle.Board.FindPath(6, 7).Length);
            Equal(6, battle.Board.FindPath(41, 42).Length);
            Equal(0, battle.Board.FindPath(48, 49).Length);
        });

        Test("玩家位", "战区上下两行均不可布置、打出、寻路或移动", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            {
                var battle = new BattleRules(new[] { Unit("guard"), Ranged() });
                int row = owner == 0 ? -1 : BoardState.Rows;
                int edge = BoardState.Index(owner == 0 ? 0 : BoardState.Rows - 1, 3);
                var actor = battle.Spawn("guard", owner, edge);
                for (int col = 0; col < BoardState.Columns; col++)
                {
                    int cell = row * BoardState.Columns + col;
                    Equal(-1, BoardState.Index(row, col));
                    Equal(false, BoardState.Contains(cell));
                    Throws<ArgumentException>(() => battle.Spawn("guard", owner, cell));
                }

                Equal(true, battle.BeginTurn(owner, 1));
                for (int col = 0; col < BoardState.Columns; col++)
                {
                    int cell = row * BoardState.Columns + col;
                    Equal(null, battle.Board.At(cell));
                    Equal(0, battle.Board.FindPath(edge, cell).Length);
                    Reject(battle, BattleAction.Move(owner, actor.Id, cell), FailureReason.OutOfBounds);
                    Reject(battle, BattleAction.Play(owner, "guard", cell), FailureReason.OutOfBounds);
                    Reject(battle, BattleAction.Play(owner, "caster", cell), FailureReason.OutOfBounds);
                }
            }
        });

        Test("边角移动", "穿过敌友夹角进入第六、七行，沿原路返回", () =>
        {
            var wall = Unit("wall");
            var battle = Ready((32, 0, Unit("scout")), (33, 0, wall), (39, 1, wall), (41, 1, wall), (47, 0, wall));
            var actor = battle.Board.At(32);
            var path = battle.Board.FindPath(32, 48);
            Equal("40,48", string.Join(",", path));
            Accept(battle, BattleAction.Move(0, actor.Id, path));
            Equal(actor, battle.Board.At(48));
            Equal(null, battle.Board.At(32));
            Accept(battle, BattleAction.Move(0, actor.Id, 40, 32));
            Equal(actor, battle.Board.At(32));
            Equal(0, actor.MovesLeft);
        });

        Test("开局距离", "两方前排相距四格，先手移动一次两格后仍不能近战", () =>
        {
            Equal(2, BoardState.HomeRows);
            var guard = Unit("guard", moves: 1);
            foreach (int owner in new[] { 0, 1 })
            {
                int from = Front(owner) + 3;
                int to = Front(1 - owner) + 3;
                int step = owner == 0 ? BoardState.Columns : -BoardState.Columns;
                var battle = new BattleRules(new[] { guard });
                var actor = battle.Spawn(guard.CardId, owner, from);
                battle.Spawn(guard.CardId, 1 - owner, to);
                Equal(true, battle.BeginTurn(owner, 1));
                Equal(4, BoardState.Distance(from, to));
                Equal((1, 2), (actor.MovesLeft, actor.MovementRange));
                Reject(battle, BattleAction.Move(owner, actor.Id, from + step, from + 2 * step, from + 3 * step),
                    FailureReason.OutOfRange);
                Accept(battle, BattleAction.Move(owner, actor.Id, from + step, from + 2 * step));
                int cell = battle.Board.Position(actor);
                Equal(2, BoardState.Distance(cell, to));
                Reject(battle, BattleAction.Move(owner, actor.Id, cell + step), FailureReason.NoMoves);
                Reject(battle, Hit(battle, cell, to), FailureReason.OutOfRange);
            }
        });

        Test("C-11", "八方向均可近战，不可攻击自己", () =>
        {
            foreach (int cell in new[] { 9, 10, 11, 16, 18, 23, 24, 25 })
            {
                var battle = Ready((17, 0, Unit("a")), (cell, 1, Unit("b")));
                Reject(battle, Hit(battle, 17, 17));
                Accept(battle, Hit(battle, 17, cell));
                Equal(8, battle.Board.At(cell).CurrentHealth);
                Equal(8, battle.Board.At(17).CurrentHealth);
            }
        });

        Test("C-12", "双方互伤均致死，只消耗主动方攻击", () =>
        {
            var card = Unit("duelist", attack: 10);
            var battle = Ready((17, 0, card), (25, 1, card));
            var a = battle.Board.At(17);
            var b = battle.Board.At(25);
            var result = Accept(battle, Hit(battle, 17, 25));
            Equal((true, true), (a.IsDead, b.IsDead));
            Equal((1, 0), (a.Turn.AttacksUsed, b.Turn.AttacksUsed));
            Equal(2, result.Events.Count(e => e.Kind == BattleEventType.Died));
            Equal(null, battle.Board.At(17));
            Equal(null, battle.Board.At(25));
        });

        Test("C-13", "近战可先移动后攻击，也可再移动", () =>
        {
            var battle = Ready((7, 0, Unit("a")), (9, 1, Unit("b")));
            var actor = battle.Board.At(7);
            Reject(battle, Hit(battle, 7, 9));
            Accept(battle, BattleAction.Move(0, actor.Id, 8));
            Accept(battle, Hit(battle, 8, 9));
            Accept(battle, BattleAction.Move(0, actor.Id, 7));
            Equal((0, 1), (actor.MovesLeft, actor.AttacksLeft));
        });
    }

    private static void RangedActions()
    {
        Test("C-14", "远程先移动再近战和施法，攻击用尽后仍可移动", () =>
        {
            var battle = Ready((7, 0, Ranged()), (9, 1, Unit("foe")));
            var actor = battle.Board.At(7);
            Accept(battle, BattleAction.Move(0, actor.Id, 8));
            Accept(battle, Hit(battle, 8, 9));
            Accept(battle, Cast(battle, 8, "hit", 9));
            Equal((1, 0, 5), (actor.MovesLeft, actor.AttacksLeft, battle.Board.At(9).CurrentHealth));
            Reject(battle, Hit(battle, 8, 9), FailureReason.NoAttacks);
            Reject(battle, Cast(battle, 8, "hit", 9), FailureReason.NoAttacks);
            Accept(battle, BattleAction.Move(0, actor.Id, 7));
            Equal((0, 0), (actor.MovesLeft, actor.AttacksLeft));
        });

        Test("C-15", "远程先近战再走位，仍可从新位置贴身发动能力", () =>
        {
            var battle = Ready((7, 0, Ranged()), (8, 1, Unit("foe")));
            var actor = battle.Board.At(7);
            Accept(battle, Hit(battle, 7, 8));
            Equal((1, 2), (actor.AttacksLeft, actor.MovesLeft));
            Accept(battle, BattleAction.Move(0, actor.Id, 0));
            Accept(battle, Cast(battle, 0, "hit", 8));
            Equal((0, 1, 5), (actor.AttacksLeft, actor.MovesLeft, battle.Board.At(8).CurrentHealth));
        });

        Test("C-16", "满血也可治疗，治疗与净化均耗攻击，随后可移动", () =>
        {
            foreach (string entry in new[] { "heal", "clean" })
            {
                var battle = Ready((7, 0, Ranged()), (8, 0, Unit("friend")), (9, 1, Ranged(id: "foe")));
                var actor = battle.Board.At(7);
                var ally = battle.Board.At(8);
                Equal(true, battle.BeginTurn(1, 2));
                Accept(battle, Cast(battle, 9, "mark", 8));
                Equal(1, ally.Statuses.Count);
                Equal(true, battle.BeginTurn(0, 3));
                Accept(battle, Cast(battle, 7, entry, 8));
                Equal(10, ally.CurrentHealth);
                Equal(entry == "clean" ? 0 : 1, ally.Statuses.Count);
                Equal((1, 2), (actor.AttacksLeft, actor.MovesLeft));
                Accept(battle, BattleAction.Move(0, actor.Id, 0));
                Equal((1, 1), (actor.AttacksLeft, actor.MovesLeft));
            }
        });

        Test("C-17", "移动用尽后可以施加状态、治疗或净化", () =>
        {
            foreach (string entry in new[] { "mark", "heal", "clean" })
            {
                var battle = Ready((0, 0, Ranged()), (8, 0, Unit("friend")), (9, 1, Unit("foe")));
                var actor = battle.Board.At(0);
                Accept(battle, BattleAction.Move(0, actor.Id, 1));
                Accept(battle, BattleAction.Move(0, actor.Id, 7));
                Reject(battle, BattleAction.Move(0, actor.Id, 0), FailureReason.NoMoves);
                Accept(battle, Cast(battle, 7, entry, entry == "mark" ? 9 : 8));
                Equal((0, 1, 1), (actor.MovesLeft, actor.AttacksLeft, actor.Uses(entry)));
            }
        });

        Test("C-18", "额外次数按各自已用量结算，移动与施法顺序不限", () =>
        {
            var extra = Support(new EffectDefinition(EffectType.Modify, 0,
                modifiers: new UnitStatModifiers { MovesPerTurn = 1, AttacksPerTurn = 1 }));
            foreach (bool moveFirst in new[] { true, false })
            {
                var battle = new BattleRules(new[] { extra, Ranged(), Unit("foe") });
                var actor = battle.Spawn("caster", 0, 7);
                battle.Spawn("foe", 1, 9);
                Equal(true, battle.BeginTurn(0, 1));
                Accept(battle, moveFirst ? BattleAction.Move(0, actor.Id, 8) : Cast(battle, 7, "hit", 9));
                Accept(battle, BattleAction.Play(0, extra.CardId));
                Equal((3, 3), (actor.MaxMovesPerTurn, actor.MaxAttacksPerTurn));
                Accept(battle, moveFirst ? Cast(battle, 8, "hit", 9) : BattleAction.Move(0, actor.Id, 8));
                Equal((2, 2), (actor.MovesLeft, actor.AttacksLeft));
            }
        });

        Test("C-19", "远程被动互伤不耗次，下回合仍有完整行动", () =>
        {
            var battle = Ready((0, 0, Unit("a")), (8, 1, Ranged()));
            var defender = battle.Board.At(8);
            Accept(battle, Hit(battle, 0, 8));
            Equal(8, battle.Board.At(0).CurrentHealth);
            Equal((0, 0), (defender.Turn.AttacksUsed, defender.Turn.MovesUsed));
            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, BattleAction.Move(1, defender.Id, 7));
            Accept(battle, Hit(battle, 7, 0));
            Equal((1, 1), (defender.MovesLeft, defender.AttacksLeft));
        });

        Test("双远程残局", "每回合移动一次两格，双方可追击施法、施法撤退，追击者最终击杀目标", () =>
        {
            var shot = new AbilityDefinition("hit", 1, AbilityTrigger.Activate, new[] { Enemy },
                new[] { damage }, new ResourceCost(0, 1));
            var caster = new UnitDefinition("caster", 10, 2, 0, 2, 1, 2, 3, new[] { shot }, ActionType.Ranged);
            var battle = Ready((0, 0, caster), (4, 1, caster));
            var first = battle.Board.At(0);
            var second = battle.Board.At(4);

            Reject(battle, Cast(battle, 0, "hit", 4), FailureReason.OutOfRange);
            Accept(battle, BattleAction.Move(0, first.Id, 1));
            Accept(battle, Cast(battle, 1, "hit", 4));
            Accept(battle, Cast(battle, 1, "hit", 4));
            Equal((0, 0, 8, 4), (first.MovesLeft, first.AttacksLeft, battle.Player(0).Spirituality, second.CurrentHealth));

            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, Cast(battle, 4, "hit", 1));
            Accept(battle, BattleAction.Move(1, second.Id, 5, 6));
            Reject(battle, Cast(battle, 6, "hit", 1), FailureReason.OutOfRange);
            Equal((0, 1, 9, 7), (second.MovesLeft, second.AttacksLeft, battle.Player(1).Spirituality, first.CurrentHealth));

            Equal(true, battle.BeginTurn(0, 3));
            Accept(battle, BattleAction.Move(0, first.Id, 2, 3));
            Accept(battle, Cast(battle, 3, "hit", 6));
            var result = Accept(battle, Cast(battle, 3, "hit", 6));
            Equal(true, second.IsDead);
            Equal(null, battle.Board.At(6));
            Equal(6, result.Events.Single(e => e.Kind == BattleEventType.Died).Cell);
        });

        Test("C-20", "射程三可命中斜向三格，中心八个方向均可选", () =>
        {
            foreach (var pair in new[] { (0, 24), (17, 1), (17, 3), (17, 5), (17, 15), (17, 19), (17, 29), (17, 31), (17, 33),
                (24, 0), (24, 3), (24, 6), (24, 21), (24, 27), (24, 42), (24, 45), (24, 48) })
            {
                var (from, to) = pair;
                var battle = Ready((from, 0, Ranged()), (to, 1, Unit("foe")));
                Accept(battle, Cast(battle, from, "hit", to));
                Equal(7, battle.Board.At(to).CurrentHealth);
            }
        });

        Test("边界射程", "首尾两行纵向及对角线相距六格，两个方向均按实际射程校验", () =>
        {
            foreach (var (from, to) in new[] { (0, 48), (48, 0), (3, 45), (45, 3) })
            {
                var foe = Unit("foe");
                var shortRange = Ready((from, 0, Ranged(range: 5)), (to, 1, foe));
                Reject(shortRange, Cast(shortRange, from, "hit", to), FailureReason.OutOfRange);
                var exact = Ready((from, 0, Ranged(range: 6)), (to, 1, foe));
                Accept(exact, Cast(exact, from, "hit", to));
                Equal(7, exact.Board.At(to).CurrentHealth);
            }
        });

        Test("C-21", "偏移 (2,1) 不属于射线", () =>
        {
            var battle = Ready((0, 0, Ranged()), (15, 1, Unit("foe")));
            Reject(battle, Cast(battle, 0, "hit", 15), FailureReason.NotAligned);
        });

        Test("C-22", "偏移 (4,4) 超出射程三", () =>
        {
            var battle = Ready((0, 0, Ranged()), (32, 1, Unit("foe")));
            Reject(battle, Cast(battle, 0, "hit", 32), FailureReason.OutOfRange);
        });

        Test("C-23", "射线穿过友军，敌军挡伤害与治疗，可选阻挡者", () =>
        {
            var friend = Unit("friend");
            var foe = Unit("foe");
            var battle = Ready((0, 0, Ranged(range: 4)), (8, 0, friend), (16, 1, foe), (24, 1, foe), (32, 0, friend));
            var hit = Cast(battle, 0, "hit", 24);
            Equal(16, battle.Preview(hit).BlockerCell);
            Reject(battle, hit, FailureReason.Blocked);
            Reject(battle, Cast(battle, 0, "heal", 32), FailureReason.Blocked);
            Accept(battle, Cast(battle, 0, "hit", 16));
            Equal((10, 7, 10), (battle.Board.At(8).CurrentHealth, battle.Board.At(16).CurrentHealth, battle.Board.At(24).CurrentHealth));
        });

        Test("自动目标", "主动远程自动选取友军仍需通过距离与遮挡，显式自身不查射线", () =>
        {
            var armor = new EffectDefinition(EffectType.Armor, 1);
            var caster = Ranged(new[] { Active("aid", FirstAlly, armor), Active("self", Self, armor) });
            foreach (int cell in new[] { 6, 2 })
            {
                var battle = Ready((cell, 0, Unit("friend")), (1, 1, Unit("enemy")), (0, 0, caster));
                Reject(battle, Cast(battle, 0, "aid"), cell == 6 ? FailureReason.OutOfRange : FailureReason.Blocked);
                Accept(battle, Cast(battle, 0, "self"));
                Equal((1, 0), (battle.Board.At(0).CurrentArmor, battle.Board.At(cell).CurrentArmor));
            }
        });

        Test("C-24", "共享能力仍按各自的射程判断", () =>
        {
            var shared = new[] { Active("hit", Enemy, damage) };
            var battle = Ready((0, 0, Ranged(shared, 2, "near")), (21, 0, Ranged(shared, 3, "far")), (24, 1, Unit("foe")));
            Reject(battle, Cast(battle, 0, "hit", 24), FailureReason.OutOfRange);
            Accept(battle, Cast(battle, 21, "hit", 24));
            Reject(battle, Cast(battle, 0, "hit", 24), FailureReason.OutOfRange);
            Equal((0, 1), (battle.Board.At(0).Uses("hit"), battle.Board.At(21).Uses("hit")));
        });
    }

    private static void Abilities()
    {
        var paid = new AbilityDefinition("paid", 1, AbilityTrigger.Activate, new[] { Enemy },
            new[] { damage, mark }, new ResourceCost(2, 3));

        Test("C-25", "拒绝错误控制方、休眠、目标、费用、次数与未支持效果", () =>
        {
            var caster = Ranged(new[] { paid });
            var foe = Unit("foe");
            var battle = Ready((0, 0, caster), (1, 1, foe));
            var actor = battle.Board.At(0);
            var target = battle.Board.At(1);
            Reject(battle, BattleAction.Move(0, -1, 7), FailureReason.NoSource);
            Reject(battle, BattleAction.Move(1, actor.Id, 7), FailureReason.WrongTurn);
            Reject(battle, BattleAction.Move(0, target.Id, 8), FailureReason.WrongOwner);
            Reject(battle, BattleAction.Activate(0, actor.Id, "paid", int.MaxValue));
            Reject(battle, BattleAction.Activate(0, actor.Id, "unknown", target.Id));
            Reject(battle, Cast(battle, 0, "paid", 0));
            Reject(battle, Cast(battle, 0, "paid", 1, 1), FailureReason.InvalidTarget);
            Accept(battle, BattleAction.Play(0, caster.CardId, 2));
            var sleeping = battle.Board.At(2);
            Reject(battle, Cast(battle, 2, "paid", 1), FailureReason.Sleeping);
            Reject(battle, BattleAction.Move(0, sleeping.Id, 3), FailureReason.Sleeping);
            Reject(battle, Hit(battle, 2, 1), FailureReason.Sleeping);
            Accept(battle, Cast(battle, 0, "paid", 1));
            Accept(battle, Cast(battle, 0, "paid", 1));
            Reject(battle, Cast(battle, 0, "paid", 1), FailureReason.NoAttacks);

            foreach (var (gold, spirit, reason) in new[] { (1, 5, FailureReason.Gold), (5, 2, FailureReason.Spirituality) })
            {
                var poor = new BattleRules(new[] { caster, foe }, gold: gold, spirituality: spirit);
                poor.Spawn(caster.CardId, 0, 0);
                poor.Spawn(foe.CardId, 1, 1);
                Equal(true, poor.BeginTurn(0, 1));
                Reject(poor, Cast(poor, 0, "paid", 1), reason);
            }

            Throws<NotSupportedException>(() => new EffectDefinition((EffectType)999, 1));
            Throws<ArgumentException>(() => Active("bad", Enemy, new OnceDamageEffectDefinition(1, 1)));
            Throws<ArgumentException>(() => Ranged(new[] { paid, paid }));
        });

        Test("C-26", "多效果主动能力只支付一次费用、一次攻击", () =>
        {
            var battle = Ready((0, 0, Ranged(new[] { paid })), (1, 1, Unit("foe")));
            var source = battle.Board.At(0);
            var result = Accept(battle, Cast(battle, 0, "paid", 1));
            Equal((8, 7), (battle.Player(0).Gold, battle.Player(0).Spirituality));
            Equal((1, 1), (source.Turn.AttacksUsed, source.Uses("paid")));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Activated));
        });

        Test("C-27", "同一目标先伤害后添加状态，净化保留其他来源修正", () =>
        {
            var boost = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { Attack = 3 });
            var battle = Ready((0, 0, Ranged(new[] { paid })), (1, 1, Unit("foe")),
                (2, 1, Ranged(new[] { Active("boost", Ally, boost), Active("clean", Ally, cleanse) }, id: "ally")));
            var result = Accept(battle, Cast(battle, 0, "paid", 1));
            var target = battle.Board.At(1);
            Equal((7, 1), (target.CurrentHealth, target.Attack));
            Equal(battle.Board.At(0).Id, target.Statuses.Single().SourceId);
            Equal("Damage,Added", string.Join(",", result.Events.Select(e => e.Kind)
                .Where(kind => kind == BattleEventType.Damage || kind == BattleEventType.Added)));
            Equal(true, battle.BeginTurn(1, 2));
            var strengthened = Accept(battle, Cast(battle, 2, "boost", 1));
            Equal(3, strengthened.Events.Single(e => e.Kind == BattleEventType.Modified).Modifiers.Attack);
            Equal(4, target.Attack);
            Accept(battle, Cast(battle, 2, "clean", 1));
            Equal((0, 5), (target.Statuses.Count, target.Attack));
            // 净化后仍能从当时的事件读取减益量，持续回合数不是属性变化值。
            var applied = result.Events.Single(e => e.Kind == BattleEventType.Added);
            Equal((-1, 2), (applied.Modifiers.Attack, applied.Amount));
        });

        Test("C-28", "二槽预检不扣费，结算中跳过死亡目标并继续治疗", () =>
        {
            foreach (int harm in new[] { 3, 10 })
            {
                var both = new AbilityDefinition("both", 1, AbilityTrigger.Activate, new[] { Enemy, Ally },
                    new[] { new OnceDamageEffectDefinition(harm), mark, new EffectDefinition(EffectType.Heal, 5, 1) },
                    new ResourceCost(2, 3));
                var caster = Ranged(new[] { Active("setup", Ally, damage), both });
                var battle = Ready((8, 0, caster), (9, 1, Unit("foe")), (7, 0, Unit("friend")));
                var target = battle.Board.At(9);
                Accept(battle, Cast(battle, 8, "setup", 7));
                Equal(7, battle.Board.At(7).CurrentHealth);
                Reject(battle, Cast(battle, 8, "both", 9));
                Reject(battle, Cast(battle, 8, "both", 9, 9));
                Reject(battle, Cast(battle, 8, "both", 7, 9));
                var result = Accept(battle, Cast(battle, 8, "both", 9, 7));
                Equal((10 - harm, harm == 10 ? 0 : 1), (target.CurrentHealth, target.Statuses.Count));
                Equal(harm == 10 ? 1 : 0, result.Events.Count(e => e.Kind == BattleEventType.Skipped));
                Equal(10, battle.Board.At(7).CurrentHealth);
                Equal((8, 7), (battle.Player(0).Gold, battle.Player(0).Spirituality));
                Equal(1, battle.Board.At(8).Uses("both"));
            }
        });

        Test("C-29", "两张卡共用启封模板，本地效果和用次独立", () =>
        {
            var armor = Auto("local", AbilityTrigger.Unseal, Self, new EffectDefinition(EffectType.Armor, 4));
            var loss = Auto("local", AbilityTrigger.Unseal, Self, damage);
            Equal(armor.AbilityId, loss.AbilityId);
            var battle = new BattleRules(new[] { Unit("a", abilities: new[] { armor }), Unit("b", abilities: new[] { loss }) });
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, BattleAction.Play(0, "a", 7));
            Accept(battle, BattleAction.Play(0, "b", 8));
            var a = battle.Board.At(7);
            var b = battle.Board.At(8);
            Equal((10, 4, 1), (a.CurrentHealth, a.CurrentArmor, a.Uses("local")));
            Equal((7, 0, 1), (b.CurrentHealth, b.CurrentArmor, b.Uses("local")));
        });

        Test("C-30", "非单位事件经启封为己方最早入场目标加甲", () =>
        {
            var card = Support(new EffectDefinition(EffectType.Armor, 3));
            var battle = new BattleRules(new[] { card, Unit("guard") });
            var foe = battle.Spawn("guard", 1, 0);
            var first = battle.Spawn("guard", 0, 34);
            var second = battle.Spawn("guard", 0, 7);
            Equal(true, battle.BeginTurn(0, 1));
            var result = Accept(battle, BattleAction.Play(0, card.CardId));
            int sourceId = result.Events.Single(e => e.Kind == BattleEventType.Triggered).SourceId;
            Equal(null, battle.GetUnit(sourceId));
            Equal(card, battle.GetCard(sourceId).Card);
            Equal((0, 3, 0), (foe.CurrentArmor, first.CurrentArmor, second.CurrentArmor));
            Equal(3, Enumerable.Range(0, BoardState.Size).Count(i => battle.Board.At(i) != null));
        });

        Test("C-31", "初始布置不触发启封，打出和死亡各触发一次", () =>
        {
            var shield = new EffectDefinition(EffectType.Armor, 2);
            var unit = Unit("guard", cost: new ResourceCost(3, 2), abilities: new[]
            {
                Auto("enter", AbilityTrigger.Unseal, Self, shield),
                Auto("leave", AbilityTrigger.Echoes, FirstAlly, shield)
            });
            var battle = Ready((0, 0, unit), (8, 1, Unit("foe", attack: 12)));
            var first = battle.Board.At(0);
            Equal(0, first.Uses("enter"));
            var play = Accept(battle, BattleAction.Play(0, unit.CardId, 7));
            var arrival = battle.Board.At(7);
            Equal(1, play.Events.Count(e => e.Kind == BattleEventType.Triggered));
            Equal((true, 1, 0, 2), (arrival.IsSleeping, arrival.Uses("enter"), arrival.Turn.AttacksUsed, arrival.CurrentArmor));
            Equal((7, 8), (battle.Player(0).Gold, battle.Player(0).Spirituality));
            Equal(true, battle.BeginTurn(1, 2));
            var attack = Hit(battle, 8, 7);
            var result = Accept(battle, attack);
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Died));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Triggered));
            Reject(battle, attack);
            Equal((1, 2), (arrival.Uses("leave"), first.CurrentArmor));
        });

        Test("C-32", "同死先清两格，离场来源按入场次序触发遗响", () =>
        {
            var echo = Auto("leave", AbilityTrigger.Echoes, FirstAlly, new EffectDefinition(EffectType.Armor, 2));
            var card = Unit("duelist", attack: 10, abilities: new[] { echo });
            foreach (bool defenderFirst in new[] { true, false })
            {
                var battle = new BattleRules(new[] { card });
                int first = defenderFirst ? 1 : 0;
                var a = battle.Spawn(card.CardId, first, first);
                var b = battle.Spawn(card.CardId, 1 - first, 1 - first);
                var survivorA = battle.Spawn(card.CardId, 0, 8);
                var survivorB = battle.Spawn(card.CardId, 1, 9);
                Equal(true, battle.BeginTurn(0, 1));
                var result = Accept(battle, Hit(battle, 0, 1));
                var order = result.Events.Where(e => e.Kind == BattleEventType.Died || e.Kind == BattleEventType.Triggered);
                Equal($"Died{a.Id},Died{b.Id},Triggered{a.Id},Triggered{b.Id}",
                    string.Join(",", order.Select(e => $"{e.Kind}{e.SourceId}")));
                Equal((-1, -1), (battle.Board.Position(a), battle.Board.Position(b)));
                Equal((2, 2), (survivorA.CurrentArmor, survivorB.CurrentArmor));
            }
        });
    }

    private static void ActionIndicators()
    {
        var basic = UnitActions.Move | UnitActions.Melee;
        var all = basic | UnitActions.Ability;
        var shot = new AbilityDefinition("hit", 1, AbilityTrigger.Activate, new[] { Enemy },
            new[] { damage }, new ResourceCost(0, 1));
        var caster = new UnitDefinition("caster", 10, 2, 0, 2, 1, 1, 3, new[] { shot }, ActionType.Ranged);

        Test("行动提示-1", "移动和出手独立，普攻与能力互斥，同回合不能重复，换手刷新", () =>
        {
            var battle = Ready((0, 0, caster), (3, 1, caster));
            var actor = battle.Board.At(0);
            string before = Snapshot(battle);
            Equal((all, all), battle.ActionsAt(0));
            Equal((UnitActions.None, UnitActions.None), battle.ActionsAt(3));
            Equal(before, Snapshot(battle));
            Accept(battle, BattleAction.Move(0, actor.Id, 1, 2));
            var attacks = UnitActions.Melee | UnitActions.Ability;
            Equal((attacks, attacks), battle.ActionsAt(2));
            Reject(battle, BattleAction.Move(0, actor.Id, 1), FailureReason.NoMoves);
            Accept(battle, Hit(battle, 2, 3));
            Reject(battle, Cast(battle, 2, "hit", 3), FailureReason.NoAttacks);
            Equal((UnitActions.None, UnitActions.None), battle.ActionsAt(2));
            Equal(true, battle.BeginTurn(1, 2));
            Equal((all, all), battle.ActionsAt(3));
            Accept(battle, Cast(battle, 3, "hit", 2));
            Reject(battle, Hit(battle, 3, 2), FailureReason.NoAttacks);
            Equal((UnitActions.Move, UnitActions.Move), battle.ActionsAt(3));
            Accept(battle, BattleAction.Move(1, battle.Board.At(3).Id, 4));
            Equal(true, battle.BeginTurn(0, 3));
            Equal((all, all), battle.ActionsAt(2));
        });

        Test("行动提示-2", "同阵营单位消耗最后的灵性会熄灭其余能力，不影响移动和普攻", () =>
        {
            var battle = new BattleRules(new[] { caster }, spirituality: 1);
            battle.Spawn("caster", 0, 0);
            battle.Spawn("caster", 0, 1);
            battle.Spawn("caster", 1, 3);
            Equal(true, battle.BeginTurn(0, 1));
            Equal((all, all), battle.ActionsAt(0));
            Accept(battle, Cast(battle, 1, "hit", 3));
            Equal((all, basic), battle.ActionsAt(0));
            Equal(0, battle.Player(0).Spirituality);
        });

        Test("行动提示-3", "无法离开包围、隔位不能普攻，友军不挡射线，场外英雄按列判断", () =>
        {
            var ally = Unit("ally");
            var battle = Ready((0, 0, caster), (1, 0, ally), (7, 0, ally), (8, 0, ally), (2, 1, ally));
            Equal((all, UnitActions.Ability), battle.ActionsAt(0));
            var reserve = new BattleRules(new[] { caster });
            reserve.Spawn("caster", 0, 31);
            reserve.SpawnReserveHero(1, ally);
            Equal(true, reserve.BeginTurn(0, 1));
            Equal((all, all), reserve.ActionsAt(31));
            Accept(reserve, reserve.MeleeAt(reserve.Board.At(31), BoardState.Reserve(1, 3)));
            Equal(8, reserve.Hero(1).CurrentHealth);
        });

        Test("行动提示-4", "多目标缺少友军或射线受阻时保留暗星，自动能力不算主动", () =>
        {
            var drain = new AbilityDefinition("drain", 2, AbilityTrigger.Activate, new[] { Enemy, Ally },
                new[] { damage, new EffectDefinition(EffectType.Heal, 3, 1) });
            var magic = Ranged(new[] { drain });
            var ally = Unit("ally", abilities: new[] { Auto("echo", AbilityTrigger.Echoes, FirstAlly, heal) });
            var battle = Ready((0, 0, magic), (1, 1, ally), (2, 0, ally));
            Equal((all, basic), battle.ActionsAt(0));
            Equal(basic, battle.ActionsAt(2).remaining);
            Accept(battle, BattleAction.Move(0, battle.Board.At(2).Id, 8));
            Equal((all, all), battle.ActionsAt(0));
        });
    }

    private static void TurnsAndIsolation()
    {
        Test("C-34", "重复、跳号和同方连续回合均不刷新资源或行动", () =>
        {
            var trigger = Auto("turn", AbilityTrigger.TurnStart, Self, new EffectDefinition(EffectType.Armor, 1));
            var shot = new AbilityDefinition("hit", 1, AbilityTrigger.Activate, new[] { Enemy },
                new[] { damage }, new ResourceCost(2, 5));
            var battle = Ready((0, 0, Ranged(new[] { trigger, shot })), (1, 1, Unit("foe")));
            var actor = battle.Board.At(0);
            Accept(battle, Cast(battle, 0, "hit", 1));
            Accept(battle, BattleAction.Move(0, actor.Id, 7));
            var before = Snapshot(battle);
            Equal(false, battle.BeginTurn(0, 1));
            Equal(false, battle.BeginTurn(1, 1));
            Equal(false, battle.BeginTurn(1, 3));
            Equal(false, battle.BeginTurn(0, 2));
            Equal(before, Snapshot(battle));
            Equal(true, battle.BeginTurn(1, 2));
            Equal((1, 1, 1), (actor.Uses("turn"), actor.AttacksLeft, actor.MovesLeft));
            Equal((8, 5), (battle.Player(0).Gold, battle.Player(0).Spirituality));
            Equal(true, battle.BeginTurn(0, 3));
            Equal((2, 2, 2, 2), (actor.Uses("turn"), actor.CurrentArmor, actor.AttacksLeft, actor.MovesLeft));
            Equal((10, 7), (battle.Player(0).Gold, battle.Player(0).Spirituality));
        });

        Test("C-37", "无 Unity 程序集运行一次完整行动", () =>
        {
            Equal(false, typeof(BattleRules).Assembly.GetReferencedAssemblies().Any(a => a.Name.StartsWith("Unity")));
            var battle = Ready((0, 0, Ranged()), (24, 1, Unit("foe", armor: 1)));
            var result = Accept(battle, Cast(battle, 0, "hit", 24));
            var damageEvent = result.Events.Single(e => e.Kind == BattleEventType.Damage);
            Equal((2, 1, 8), (damageEvent.Amount, damageEvent.Armor, battle.Board.At(24).CurrentHealth));
        });

        Test("C-40", "重复预览后放弃操作，无状态变化或成功事件", () =>
        {
            var battle = Ready((0, 0, Ranged()), (24, 1, Unit("foe")));
            var action = Cast(battle, 0, "hit", 24);
            string before = Snapshot(battle);
            var last = battle.LastResult;
            for (int i = 0; i < 50; i++)
            {
                var preview = battle.Preview(action);
                Equal(true, preview.Success);
                Equal(0, preview.Events.Count);
                Equal(0, preview.ExecutionId);
            }
            Equal(last, battle.LastResult);
            Equal(before, Snapshot(battle));
            Accept(battle, BattleAction.Move(0, battle.Board.At(0).Id, 1));
            Reject(battle, action, FailureReason.NotAligned);
        });

        Test("C-42", "两局共享定义，触发与实例独立", () =>
        {
            var initial = Auto("initial", AbilityTrigger.Unseal, Self, new EffectDefinition(EffectType.Armor, 2));
            var unit = Unit("guard", abilities: new[] { initial });
            var a = Ready((0, 0, unit));
            var b = Ready((0, 0, unit));
            var play = BattleAction.Play(0, "guard", 7);
            string before = Snapshot(b);
            Accept(a, play);
            Equal(before, Snapshot(b));
            Accept(b, play);
            Equal(false, ReferenceEquals(a.Board.At(7), b.Board.At(7)));
            Equal((1, 1), (a.Board.At(7).Uses("initial"), b.Board.At(7).Uses("initial")));
            Equal((2, 2), (a.Board.At(7).CurrentArmor, b.Board.At(7).CurrentArmor));
        });

        Test("部署区域", "逐行验证双方近战仅能部署在己方前排，远程仅能部署在己方后排", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            {
                var battle = new BattleRules(new[] { Unit("guard"), Ranged() });
                Equal(true, battle.BeginTurn(owner, 1));
                for (int row = 0; row < BoardState.Rows; row++)
                {
                    var melee = BattleAction.Play(owner, "guard", BoardState.Index(row, 0));
                    var ranged = BattleAction.Play(owner, "caster", BoardState.Index(row, 6));
                    if (row == (owner == 0 ? 1 : 5))
                        Accept(battle, melee);
                    else
                        Reject(battle, melee, FailureReason.WrongRow);
                    if (row == (owner == 0 ? 0 : 6))
                        Accept(battle, ranged);
                    else
                        Reject(battle, ranged, FailureReason.WrongRow);
                }
            }
        });

        Test("部署", "前后排按控制方解释，上限与格占用分别校验", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard"), Ranged() }, capacity: 2);
            int front = Front(1);
            int rear = BoardState.Index(BoardState.DeploymentRow(1, ActionType.Ranged), 0);
            Equal(true, battle.BeginTurn(1, 1));
            Reject(battle, BattleAction.Play(1, "guard", Front(0)), FailureReason.WrongRow);
            Reject(battle, BattleAction.Play(1, "caster", front), FailureReason.WrongRow);
            Accept(battle, BattleAction.Play(1, "guard", front));
            Reject(battle, BattleAction.Play(1, "guard", front), FailureReason.Occupied);
            Accept(battle, BattleAction.Play(1, "caster", rear));
            Reject(battle, BattleAction.Play(1, "guard", front + 1), FailureReason.Capacity);
            Equal(true, battle.BeginTurn(0, 2));
            Equal(true, battle.Board.At(front).IsSleeping);
            Accept(battle, BattleAction.Play(0, "guard", Front(0)));
            Equal(true, battle.BeginTurn(1, 3));
            Equal(false, battle.Board.At(front).IsSleeping);
        });

        Test("修正", "提高上限不回血，降低上限夹紧，数值不溢出", () =>
        {
            var up = new EffectDefinition(EffectType.Modify, 0,
                modifiers: new UnitStatModifiers { MaxHealth = 2, Attack = int.MaxValue, MovementRange = int.MinValue });
            var down = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = -5 });
            var battle = Ready((0, 0, Ranged(new[] { Active("up", Ally, up), Active("down", Ally, down) })),
                (1, 0, Unit("friend")));
            var target = battle.Board.At(1);
            Accept(battle, Cast(battle, 0, "up", 1));
            Equal((10, 12, int.MaxValue, 0), (target.CurrentHealth, target.MaxHealth, target.Attack, target.MovementRange));
            Accept(battle, Cast(battle, 0, "down", 1));
            Equal((7, 7), (target.CurrentHealth, target.MaxHealth));
        });

        Test("状态", "按目标所属方回合结束计时，期满撤销修正", () =>
        {
            var battle = Ready((0, 0, Ranged()), (8, 1, Unit("foe")));
            var target = battle.Board.At(8);
            Accept(battle, Cast(battle, 0, "mark", 8));
            Equal(true, battle.BeginTurn(1, 2));
            Equal(2, target.Statuses.Single().RemainingTurns);
            Equal(true, battle.BeginTurn(0, 3));
            Equal(1, target.Statuses.Single().RemainingTurns);
            Equal(true, battle.BeginTurn(1, 4));
            Equal((1, 1), (target.Statuses.Single().RemainingTurns, target.Attack));
            Equal(true, battle.BeginTurn(0, 5));
            Equal((0, 2), (target.Statuses.Count, target.Attack));
            Equal(1, battle.LastResult.Events.Count(e => e.Kind == BattleEventType.Expired));
        });
    }

    private static void Heroes()
    {
        var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 2, 0, Array.Empty<AbilityDefinition>());

        Test("英雄身份", "序列 9，每方一个实例，战区测试布置仅限开局空格，不占部署容量", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard") }, capacity: 1);
            Throws<ArgumentException>(() => battle.SpawnHero(-1, hero, 0));
            Throws<ArgumentException>(() => battle.SpawnHero(2, hero, 0));
            Throws<ArgumentException>(() => battle.SpawnHero(0, null, 0));
            Throws<ArgumentException>(() => battle.SpawnHero(0, hero, -1));
            Throws<ArgumentException>(() => battle.SpawnHero(0, hero, BoardState.Size));
            var first = battle.SpawnHero(0, hero, 0);
            Throws<ArgumentException>(() => battle.SpawnHero(1, hero, 0));
            var second = battle.SpawnHero(1, hero, 48);
            Throws<ArgumentException>(() => battle.SpawnHero(0, hero, 1));
            Equal((first, second), (battle.Hero(0), battle.Hero(1)));
            Equal((true, true, true), (first.IsHero, second.IsHero, first.Id != second.Id));
            Equal(SequenceRank.Sequence9, first.HeroSequence);
            Equal(first, battle.GetUnit(first.Id));
            var guard = battle.Spawn("guard", 1, Front(1));
            Equal(false, guard.IsHero);
            Equal(null, guard.HeroSequence);
            Equal(true, battle.BeginTurn(0, 1));
            Reject(battle, BattleAction.Play(0, hero.CardId, Front(0)), FailureReason.UnknownCard);
            Accept(battle, BattleAction.Play(0, "guard", Front(0)));
            Reject(battle, BattleAction.Play(0, "guard", Front(0) + 1), FailureReason.Capacity);
            Equal((false, -1), (battle.IsFinished, battle.WinnerId));
            var oldGame = Ready((0, 0, Unit("guard")));
            Throws<ArgumentException>(() => oldGame.SpawnHero(1, hero, 48));
        });

        Test("英雄参战", "移动、两次普攻和反击，友方可治疗或加甲，承伤先扣甲", () =>
        {
            var shield = Support(new EffectDefinition(EffectType.Armor, 3));
            var battle = new BattleRules(new CardDefinition[] { shield, Ranged() });
            var first = battle.SpawnHero(0, hero, 0);
            var second = battle.SpawnHero(1, hero, 3);
            battle.Spawn("caster", 0, 9);
            Equal(true, battle.BeginTurn(0, 1));
            Equal((30, 2, 0, 1, 2), (first.CurrentHealth, first.Attack, first.CurrentArmor, first.MovesLeft, first.AttacksLeft));
            Accept(battle, BattleAction.Approach(0, first.Id, second.Id, 1, 2));
            Equal((0, 1, 28, 28), (first.MovesLeft, first.AttacksLeft, first.CurrentHealth, second.CurrentHealth));
            Equal(first, battle.Board.At(2));
            Accept(battle, Cast(battle, 9, "heal", 2));
            Accept(battle, BattleAction.Play(0, shield.CardId));
            Equal((30, 3), (first.CurrentHealth, first.CurrentArmor));
            Accept(battle, Hit(battle, 2, 3));
            Equal((30, 1, 26, 0), (first.CurrentHealth, first.CurrentArmor, second.CurrentHealth, first.AttacksLeft));
            Equal(false, battle.IsFinished);
        });

        Test("英雄射线", "按实际位置复核阻挡，敌方死亡即终局，禁止重放、施法、移动、出牌和换回合", () =>
        {
            var caster = Ranged(new[] { Active("hit", Enemy, new OnceDamageEffectDefinition(30)) });
            foreach (int owner in new[] { 0, 1 })
            {
                var battle = new BattleRules(new[] { caster, Unit("guard") });
                var actor = battle.Spawn("caster", owner, 0);
                battle.Spawn("guard", 1 - owner, 1);
                var winner = battle.SpawnHero(owner, hero, 7);
                var defeated = battle.SpawnHero(1 - owner, hero, 3);
                Equal(true, battle.BeginTurn(owner, 1));
                Reject(battle, Cast(battle, 0, "hit", 3), FailureReason.Blocked);
                Accept(battle, Cast(battle, 0, "hit", 1));
                Equal(false, battle.IsFinished);
                var lethal = Cast(battle, 0, "hit", 3);
                var before = Snapshot(battle);
                Equal(true, battle.Preview(lethal).Success);
                Equal(before, Snapshot(battle));
                var result = Accept(battle, lethal);
                Equal((true, owner), (battle.IsFinished, battle.WinnerId));
                Equal((true, 0), (defeated.IsDead, defeated.CurrentHealth));
                Equal(null, battle.Board.At(3));
                Equal(defeated, battle.Hero(1 - owner));
                Equal(owner, result.Events.Single(e => e.Kind == BattleEventType.MatchEnded).Amount);
                Equal(BattleEventType.MatchEnded, result.Events.Last().Kind);
                Reject(battle, lethal, FailureReason.GameOver);
                Reject(battle, BattleAction.Move(owner, actor.Id, 1), FailureReason.GameOver);
                Reject(battle, BattleAction.Melee(owner, winner.Id, defeated.Id), FailureReason.GameOver);
                Reject(battle, BattleAction.Play(owner, "guard", Front(owner) + 1), FailureReason.GameOver);
                Equal(false, battle.BeginTurn(1 - owner, 2));
                Equal((1, owner, result), (battle.TurnNumber, battle.CurrentPlayer, battle.LastResult));
            }
        });

        Test("英雄同死", "双方英雄同步互伤后同死，先清空两格再记录唯一平局", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            {
                var battle = new BattleRules(Array.Empty<CardDefinition>());
                var first = battle.SpawnHero(0, Unit("a", attack: 10), 0);
                var second = battle.SpawnHero(1, Unit("b", attack: 10), 1);
                Equal(true, battle.BeginTurn(owner, 1));
                var result = Accept(battle, Hit(battle, owner, 1 - owner));
                Equal((true, true, true, -1), (first.IsDead, second.IsDead, battle.IsFinished, battle.WinnerId));
                Equal((-1, -1), (battle.Board.Position(first), battle.Board.Position(second)));
                Equal("Melee,Damage,Counter,Damage,Died,Died,MatchEnded", string.Join(",", result.Events.Select(e => e.Kind)));
                Equal(-1, result.Events.Last().Amount);
                Equal(false, battle.BeginTurn(1 - owner, 2));
            }
        });

        Test("英雄致死中止", "连续效果并非同步互伤，首个英雄死亡后取消后续效果与排队的遗响", () =>
        {
            var echo = Auto("gift", AbilityTrigger.Echoes, FirstAlly, new EffectDefinition(EffectType.Armor, 3));
            var skill = new AbilityDefinition("chain", 1, AbilityTrigger.Activate, new[] { Enemy, Enemy, Ally },
                new[] { new OnceDamageEffectDefinition(10), new OnceDamageEffectDefinition(30, 1),
                    new OnceDamageEffectDefinition(30, 2) }, new ResourceCost(0, 1));
            var battle = new BattleRules(new[] { Ranged(new[] { skill }), Unit("ally", abilities: new[] { echo }) });
            var actor = battle.Spawn("caster", 0, 8);
            var other = battle.Spawn("ally", 1, 9);
            var first = battle.SpawnHero(0, hero, 7);
            var second = battle.SpawnHero(1, hero, 1);
            Equal(true, battle.BeginTurn(0, 1));
            var result = Accept(battle, Cast(battle, 8, "chain", 9, 1, 7));
            Equal((true, 0, true, true, 30), (battle.IsFinished, battle.WinnerId, other.IsDead, second.IsDead, first.CurrentHealth));
            Equal((0, 1, 9), (other.Uses("gift"), actor.AttacksLeft, battle.Player(0).Spirituality));
            Equal("Activated,Damage,Died,Damage,Died,MatchEnded", string.Join(",", result.Events.Select(e => e.Kind)));
        });

        Test("普通单位阵亡", "双方最后的普通单位同死时仍可继续回合、重新部署", () =>
        {
            var battle = new BattleRules(new[] { Unit("duelist", attack: 10) });
            battle.Spawn("duelist", 0, 14);
            battle.Spawn("duelist", 1, 15);
            battle.SpawnHero(0, hero, 0);
            battle.SpawnHero(1, hero, 48);
            Equal(true, battle.BeginTurn(0, 1));
            var result = Accept(battle, Hit(battle, 14, 15));
            Equal(2, result.Events.Count(e => e.Kind == BattleEventType.Died));
            Equal(false, result.Events.Any(e => e.Kind == BattleEventType.MatchEnded));
            Equal(false, battle.IsFinished);
            Equal(true, battle.BeginTurn(1, 2));
            Accept(battle, BattleAction.Play(1, "duelist", Front(1)));
        });

        Test("英雄回合触发", "己方回合开始时英雄阵亡，由对方获胜，不触发遗响或其他排队的回合能力", () =>
        {
            var loss = Auto("loss", AbilityTrigger.TurnStart, Self, new OnceDamageEffectDefinition(10));
            var shield = new EffectDefinition(EffectType.Armor, 2);
            var echo = Auto("gift", AbilityTrigger.Echoes, FirstAlly, shield);
            var extra = Auto("extra", AbilityTrigger.TurnStart, Self, shield);
            var battle = new BattleRules(new[] { Unit("guard", abilities: new[] { extra }) });
            var defeated = battle.SpawnHero(0, Unit("hero", abilities: new[] { loss, echo }), 0);
            battle.SpawnHero(1, hero, 48);
            var guard = battle.Spawn("guard", 0, Front(0));
            Equal(true, battle.BeginTurn(1, 1));
            Equal(false, battle.IsFinished);
            Equal(true, battle.BeginTurn(0, 2));
            Equal((true, true, 1), (defeated.IsDead, battle.IsFinished, battle.WinnerId));
            Equal((0, 0, 0), (guard.CurrentArmor, guard.Uses("extra"), defeated.Uses("gift")));
            Equal(BattleEventType.MatchEnded, battle.LastResult.Events.Last().Kind);
            Equal(1, battle.LastResult.Events.Single(e => e.Kind == BattleEventType.MatchEnded).Amount);
            Equal(false, battle.BeginTurn(1, 3));
        });

        Test("英雄状态到期", "生命上限增益到期导致阵亡，不启动下一回合", () =>
        {
            var bonus = new EffectDefinition(EffectType.AddStatus, 0, statusId: "bonus", duration: 1,
                modifiers: new UnitStatModifiers { MaxHealth = 10 });
            var loss = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = -10 });
            var trigger = new AbilityDefinition("both", 1, AbilityTrigger.TurnStart, new[] { Self }, new[] { bonus, loss });
            var battle = new BattleRules(Array.Empty<CardDefinition>());
            battle.SpawnHero(0, hero, 0);
            var victim = battle.SpawnHero(1, Unit("hero", abilities: new[] { trigger }), 48);
            Equal(true, battle.BeginTurn(1, 1));
            Equal((10, false), (victim.MaxHealth, battle.IsFinished));
            Equal(true, battle.BeginTurn(0, 2));
            Equal((0, true, 0), (victim.MaxHealth, battle.IsFinished, battle.WinnerId));
            Equal((1, 1), (battle.TurnNumber, battle.CurrentPlayer));
            Equal("Expired,Died,MatchEnded", string.Join(",", battle.LastResult.Events.Select(e => e.Kind)));
        });
    }

    public static int Main()
    {
        HealthAndArmor();
        MovementAndMelee();
        RunApproachTests();
        RunTauntTests();
        RunChargeTests();
        RunStealthTests();
        RunFireTests();
        RangedActions();
        Abilities();
        ActionIndicators();
        TurnsAndIsolation();
        RunTurnTests();
        Heroes();
        RunReserveTests();
        RunDeckTests();
        RunDeckDraftTests();
        RunScryTests();
        RunDreamTests();
        RunFulfillmentTests();
        RunSeerExpansionTests();
        RunTemporaryMovementTests();
        RunHarmDivinationTests();
        RunSnapshotTests();
        RunInviteTests();
        RunSoloTests();
        RunCrisisTests();
        RunClownActTests();
        RunKnifeTests();
        RunClownCardTests();
        RunMaterialTests();
        RunEventTests();
        RunSupportSpells();
        Console.WriteLine($"通过 {total - failed}/{total}，失败 {failed}");
        return failed == 0 ? 0 : 1;
    }
}
