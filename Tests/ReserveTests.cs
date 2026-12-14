using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static BattleAction AtCells(BattleAction action, params int[] cells)
    {
        action.TargetCells = cells;
        return action;
    }

    private static void CheckReserve(BattleRules battle, int side, UnitState expected)
    {
        for (int column = 0; column < BoardState.Columns; column++)
        {
            int cell = BoardState.Reserve(side, column);
            Equal(null, battle.Board.At(cell));
            Equal(expected, battle.Board.TargetAt(cell));
        }
    }

    private static void WithdrawAndPass(BattleRules battle, UnitState hero)
    {
        Equal(true, battle.BeginTurn(hero.OwnerId, 1));
        Accept(battle, BattleAction.Withdraw(hero.OwnerId, hero.Id));
        Equal(true, battle.BeginTurn(1 - hero.OwnerId, 2));
    }

    private static void RunReserveTests()
    {
        Test("场外开局", "七列共享一个英雄，双方独立，不占部署容量，不能在场内外重复登记", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard") }, capacity: 1);
            var card = Unit("hero");
            Throws<ArgumentException>(() => battle.SpawnReserveHero(2, card));
            Throws<ArgumentException>(() => battle.SpawnReserveHero(0, null));
            var first = battle.SpawnReserveHero(0, card);
            var second = battle.SpawnReserveHero(1, card);
            Throws<ArgumentException>(() => battle.SpawnReserveHero(0, card));
            Throws<ArgumentException>(() => battle.SpawnHero(1, card, 48));
            Equal((first, second, true), (battle.Hero(0), battle.Hero(1), first.Id != second.Id));
            CheckReserve(battle, 0, first);
            CheckReserve(battle, 1, second);
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, BattleAction.Play(0, "guard", Front(0)));
            Reject(battle, BattleAction.Play(0, "guard", Front(0) + 1), FailureReason.Capacity);
            Accept(battle, BattleAction.Return(0, first.Id, 1));
            CheckReserve(battle, 0, null);
            CheckReserve(battle, 1, second);
        });

        Test("首次进场", "上下双方仅能选择己方后排任一空格，进场立即耗尽本回合所有行动", () =>
        {
            for (int side = 0; side < 2; side++)
            for (int column = 0; column < BoardState.Columns; column++)
            {
                int row = side == 0 ? 0 : 6;
                int cell = BoardState.Index(row, column);
                int occupied = BoardState.Index(row, (column + 1) % BoardState.Columns);
                var battle = new BattleRules(new[] { Unit("guard") });
                var hero = battle.SpawnReserveHero(side, Ranged());
                var guard = battle.Spawn("guard", 1 - side, occupied);
                Equal(true, battle.BeginTurn(side, 1));
                Equal((true, -1, -1), (hero.IsOffBoard, hero.ReturnCell, battle.Board.Position(hero)));
                BattleAction Enter(int to) => BattleAction.Return(side, hero.Id, to);
                Reject(battle, Enter(-1), FailureReason.MissingTarget);
                Reject(battle, Enter(BoardState.Reserve(side, column)), FailureReason.OutOfBounds);
                Reject(battle, Enter(occupied), FailureReason.Occupied);
                Reject(battle, Enter(Front(side)), FailureReason.WrongRow);
                Reject(battle, Enter(BoardState.Index(6 - row, column)), FailureReason.WrongRow);
                var result = Accept(battle, Enter(cell));
                Equal(cell, result.Events.Single(e => e.Kind == BattleEventType.Returned).Cell);
                Equal((hero, guard), (battle.Board.At(cell), battle.Board.At(occupied)));
                Equal((true, 0, 0), (hero.Turn.ActionsSpent, hero.MovesLeft, hero.AttacksLeft));
                Reject(battle, BattleAction.Move(side, hero.Id, Front(side) + column), FailureReason.NoMoves);
                Reject(battle, BattleAction.Melee(side, hero.Id, guard.Id), FailureReason.NoAttacks);
                Reject(battle, BattleAction.Activate(side, hero.Id, "hit", guard.Id), FailureReason.NoAttacks);
                Reject(battle, BattleAction.Withdraw(side, hero.Id), FailureReason.AlreadyActed);
                Equal(true, battle.BeginTurn(1 - side, 2));
                Equal(true, battle.BeginTurn(side, 3));
                Equal((false, 2, 2), (hero.Turn.ActionsSpent, hero.MovesLeft, hero.AttacksLeft));
            }
        });

        Test("退场条件", "只准从己方后排撤出，移动或普攻后即使有剩余次数也不能撤出", () =>
        {
            foreach (int side in new[] { 0, 1 })
            {
                int home = side == 0 ? 0 : 42;
                var battle = new BattleRules(new[] { Unit("guard") });
                var hero = battle.SpawnHero(side, Unit("hero"), Front(side));
                battle.Spawn("guard", 1 - side, home + 2);
                Equal(true, battle.BeginTurn(side, 1));
                var withdraw = BattleAction.Withdraw(side, hero.Id);
                Reject(battle, withdraw, FailureReason.WrongRow);
                Accept(battle, BattleAction.Move(side, hero.Id, home + 1));
                Reject(battle, withdraw, FailureReason.AlreadyActed);
                Equal(true, battle.BeginTurn(1 - side, 2));
                Equal(true, battle.BeginTurn(side, 3));
                Accept(battle, Hit(battle, home + 1, home + 2));
                Reject(battle, withdraw, FailureReason.AlreadyActed);
                Equal(true, battle.BeginTurn(1 - side, 4));
                Equal(true, battle.BeginTurn(side, 5));
                Accept(battle, withdraw);
                Equal(home + 1, hero.ReturnCell);
                Equal(true, battle.BeginTurn(1 - side, 6));
                Equal(true, battle.BeginTurn(side, 7));
                Reject(battle, BattleAction.Return(side, hero.Id, home), FailureReason.InvalidTarget);
                Accept(battle, BattleAction.Return(side, hero.Id, home + 1));
                Equal((hero, 8), (battle.Board.At(home + 1), hero.CurrentHealth));
            }
        });

        Test("进退场行动", "进退场后再提高次数上限也不能刷新当回合的行动", () =>
        {
            var boost = Support(new EffectDefinition(EffectType.Modify, 0,
                modifiers: new UnitStatModifiers { MovesPerTurn = 1, AttacksPerTurn = 1 }));
            var battle = new BattleRules(new[] { boost });
            var hero = battle.SpawnReserveHero(0, Unit("hero", moves: 1));
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, BattleAction.Return(0, hero.Id, 0));
            Accept(battle, BattleAction.Play(0, boost.CardId));
            Equal((2, 3, 0, 0), (hero.MaxMovesPerTurn, hero.MaxAttacksPerTurn, hero.MovesLeft, hero.AttacksLeft));
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            Equal((2, 3), (hero.MovesLeft, hero.AttacksLeft));
            Accept(battle, BattleAction.Withdraw(0, hero.Id));
            Accept(battle, BattleAction.Play(0, boost.CardId));
            Equal((3, 4, 0, 0), (hero.MaxMovesPerTurn, hero.MaxAttacksPerTurn, hero.MovesLeft, hero.AttacksLeft));
            Reject(battle, BattleAction.Return(0, hero.Id), FailureReason.AlreadyActed);
        });

        Test("场外坐标", "两方各七个独立入口，不能行走、寻路或部署到场外", () =>
        {
            var battle = Ready((3, 0, Unit("guard")));
            var actor = battle.Board.At(3);
            Equal((49, 63), (BoardState.Size, BoardState.TargetCount));
            Equal(-1, BoardState.Reserve(0, -1));
            Equal(-1, BoardState.Reserve(1, BoardState.Columns));
            Equal(-1, BoardState.Reserve(2, 0));
            foreach (int invalid in new[] { -1, BoardState.TargetCount })
            {
                Equal(false, BoardState.IsTarget(invalid));
                Equal(null, battle.Board.TargetAt(invalid));
            }
            for (int side = 0; side < 2; side++)
            for (int column = 0; column < BoardState.Columns; column++)
            {
                int cell = BoardState.Reserve(side, column);
                int back = BoardState.Index(side == 0 ? 0 : 6, column);
                Equal((true, true, false, side), (BoardState.IsTarget(cell), BoardState.IsReserve(cell),
                    BoardState.Contains(cell), BoardState.ReserveOwner(cell)));
                Equal((1, 1), (BoardState.Distance(cell, back), BoardState.Distance(back, cell)));
                Equal(0, battle.Board.FindPath(3, cell).Length);
                Equal(0, battle.Board.FindApproachPath(3, cell).Length);
                Reject(battle, BattleAction.Move(0, actor.Id, cell), FailureReason.OutOfBounds);
                Reject(battle, BattleAction.Play(0, "guard", cell), FailureReason.OutOfBounds);
            }
        });

        Test("场外直射", "上下七列逐列检查射程边界、穿过友军和首个敌军阻挡", () =>
        {
            for (int side = 0; side < 2; side++)
            for (int column = 0; column < BoardState.Columns; column++)
            foreach (bool blocked in new[] { false, true })
            {
                int owner = 1 - side;
                int Cell(int depth) => BoardState.Index(side == 0 ? depth : 6 - depth, column);
                var battle = new BattleRules(new[] { Ranged(), Unit("guard") });
                var hero = battle.SpawnReserveHero(side, Unit("hero"));
                var caster = battle.Spawn("caster", owner, Cell(2));
                battle.Spawn("guard", blocked ? side : owner, Cell(1));
                battle.Spawn("guard", blocked ? side : owner, Cell(0));
                Equal(true, battle.BeginTurn(owner, 1));
                int cell = BoardState.Reserve(side, column);
                Equal(3, BoardState.Distance(Cell(2), cell));
                var shot = AtCells(BattleAction.Activate(owner, caster.Id, "hit", hero.Id), cell);
                if (blocked)
                {
                    Equal(Cell(1), battle.Preview(shot).BlockerCell);
                    Reject(battle, shot, FailureReason.Blocked);
                    Equal(10, hero.CurrentHealth);
                }
                else
                {
                    Accept(battle, shot);
                    Equal(7, hero.CurrentHealth);
                }
            }
        });

        Test("场外斜射", "只验证所选入口，不借用另一列的通路，距离含场外一步", () =>
        {
            foreach (int side in new[] { 0, 1 })
            {
                int owner = 1 - side;
                int Cell(int depth, int column) => BoardState.Index(side == 0 ? depth : 6 - depth, column);
                var battle = new BattleRules(new[] { Ranged(), Unit("guard") });
                var hero = battle.SpawnReserveHero(side, Unit("hero"));
                var caster = battle.Spawn("caster", owner, Cell(2, 3));
                var far = battle.Spawn("caster", owner, Cell(3, 2));
                battle.Spawn("guard", side, Cell(0, 1));
                Equal(true, battle.BeginTurn(owner, 1));
                var shot = BattleAction.Activate(owner, caster.Id, "hit", hero.Id);
                Reject(battle, shot, FailureReason.InvalidTarget);
                Reject(battle, AtCells(shot, BoardState.Reserve(owner, 3)), FailureReason.InvalidTarget);
                Reject(battle, AtCells(shot, 24), FailureReason.InvalidTarget);
                Reject(battle, AtCells(shot, BoardState.TargetCount), FailureReason.InvalidTarget);
                Reject(battle, AtCells(shot, BoardState.Reserve(side, 2)), FailureReason.NotAligned);
                Reject(battle, AtCells(shot, BoardState.Reserve(side, 0)), FailureReason.Blocked);
                Equal(Cell(0, 1), battle.Preview(shot).BlockerCell);
                Reject(battle, AtCells(BattleAction.Activate(owner, far.Id, "hit", hero.Id),
                    BoardState.Reserve(side, 2)), FailureReason.OutOfRange);
                Accept(battle, AtCells(shot, BoardState.Reserve(side, 6)));
                Accept(battle, AtCells(shot, BoardState.Reserve(side, 3)));
                Equal((4, 0), (hero.CurrentHealth, caster.AttacksLeft));
                CheckReserve(battle, side, hero);
            }
        });

        Test("场外近战", "敌方后排可正向、斜向近战，走近止于后排，英雄整行不反击", () =>
        {
            foreach (int side in new[] { 0, 1 })
            {
                int owner = 1 - side;
                int Cell(int depth) => BoardState.Index(side == 0 ? depth : 6 - depth, 3);
                var battle = new BattleRules(new[] { Unit("guard", moves: 1) });
                var hero = battle.SpawnReserveHero(side, Unit("hero"));
                var guard = battle.Spawn("guard", owner, Cell(2));
                Equal(true, battle.BeginTurn(owner, 1));
                int cell = BoardState.Reserve(side, 3);
                var hit = BattleAction.Melee(owner, guard.Id, hero.Id);
                Reject(battle, hit, FailureReason.InvalidTarget);
                Reject(battle, AtCells(hit, cell), FailureReason.OutOfRange);
                var path = battle.Board.FindApproachPath(Cell(2), cell);
                Equal(true, path.SequenceEqual(new[] { Cell(1), Cell(0) }));
                var approach = BattleAction.Approach(owner, guard.Id, hero.Id, path);
                Reject(battle, AtCells(approach, BoardState.Reserve(side, 1)), FailureReason.OutOfRange);
                var result = Accept(battle, AtCells(approach, cell));
                Equal("Moved,Melee,Damage", string.Join(",", result.Events.Select(e => e.Kind)));
                Equal((guard, 0, 1, 8), (battle.Board.At(Cell(0)), guard.MovesLeft, guard.AttacksLeft, hero.CurrentHealth));
                Reject(battle, AtCells(hit, BoardState.Reserve(side, 1)), FailureReason.OutOfRange);
                result = Accept(battle, AtCells(hit, BoardState.Reserve(side, 4)));
                Equal("Melee,Damage", string.Join(",", result.Events.Select(e => e.Kind)));
                Equal((10, 0, 6), (guard.CurrentHealth, guard.AttacksLeft, hero.CurrentHealth));
            }
        });

        Test("场外支援", "治疗和净化均受所选列遮挡，首次进场也沿用场外生命与状态", () =>
        {
            var battle = new BattleRules(new[] { Ranged(), Unit("guard") });
            var hero = battle.SpawnReserveHero(0, Unit("hero"));
            var enemy = battle.Spawn("caster", 1, 8);
            var ally = battle.Spawn("caster", 0, 17);
            battle.Spawn("guard", 1, 3);
            Equal(true, battle.BeginTurn(1, 1));
            int left = BoardState.Reserve(0, 1);
            Accept(battle, AtCells(BattleAction.Activate(1, enemy.Id, "hit", hero.Id), left));
            Accept(battle, AtCells(BattleAction.Activate(1, enemy.Id, "mark", hero.Id), left));
            Equal((7, 1), (hero.CurrentHealth, hero.Attack));
            Equal(true, battle.BeginTurn(0, 2));
            foreach (string entry in new[] { "heal", "clean" })
            {
                var action = BattleAction.Activate(0, ally.Id, entry, hero.Id);
                Reject(battle, AtCells(action, BoardState.Reserve(0, 3)), FailureReason.Blocked);
                Accept(battle, AtCells(action, BoardState.Reserve(0, 6)));
            }
            Equal((10, 2, 0), (hero.CurrentHealth, hero.Attack, hero.Statuses.Count));
            Equal(true, battle.BeginTurn(1, 3));
            Accept(battle, AtCells(BattleAction.Activate(1, enemy.Id, "hit", hero.Id), left));
            Accept(battle, AtCells(BattleAction.Activate(1, enemy.Id, "mark", hero.Id), left));
            Equal(true, battle.BeginTurn(0, 4));
            Accept(battle, BattleAction.Return(0, hero.Id, 6));
            Equal((hero, 7, 1, 1), (battle.Board.At(6), hero.CurrentHealth, hero.Attack, hero.Statuses.Count));
        });

        Test("场外自动选取", "主动能力自动选中首位友军时仍须存在合法射线，整行只结算一次", () =>
        {
            var grant = Active("grant", FirstAlly, new EffectDefinition(EffectType.Armor, 2));
            foreach (bool blocked in new[] { false, true })
            {
                var battle = new BattleRules(new[] { Ranged(new[] { grant }), Unit("guard") });
                var hero = battle.SpawnReserveHero(0, Unit("hero"));
                var caster = battle.Spawn("caster", 0, 17);
                // (2, 3) 射向场外第 0、3、6 列分别经过后排第 1、3、5 列。
                battle.Spawn("guard", 1, 3);
                battle.Spawn("guard", 1, 1);
                if (blocked)
                    battle.Spawn("guard", 1, 5);
                Equal(true, battle.BeginTurn(0, 1));
                var action = BattleAction.Activate(0, caster.Id, "grant");
                if (blocked)
                    Reject(battle, action, FailureReason.Blocked);
                else
                    Accept(battle, action);
                Equal((blocked ? 0 : 2, 0), (hero.CurrentArmor, caster.CurrentArmor));
            }
        });

        Test("场外双目标", "两个英雄分属两行，按手选顺序复核每一列，完整合法才扣费", () =>
        {
            var drain = new AbilityDefinition("drain", 1, AbilityTrigger.Activate, new[] { Enemy, Ally },
                new[] { damage, new EffectDefinition(EffectType.Heal, 2, 1) }, new ResourceCost(0, 1));
            var battle = new BattleRules(new[] { Ranged(new[] { drain, Active("pay", Ally, damage) }, range: 4) });
            var enemy = battle.SpawnReserveHero(0, Unit("enemy"));
            var ally = battle.SpawnReserveHero(1, Unit("ally"));
            var caster = battle.Spawn("caster", 1, 24);
            Equal(true, battle.BeginTurn(1, 1));
            int top = BoardState.Reserve(0, 3);
            int bottom = BoardState.Reserve(1, 3);
            Accept(battle, AtCells(BattleAction.Activate(1, caster.Id, "pay", ally.Id), bottom));
            Reject(battle, AtCells(BattleAction.Activate(1, caster.Id, "drain", enemy.Id), top),
                FailureReason.MissingTarget);
            var action = BattleAction.Activate(1, caster.Id, "drain", enemy.Id, ally.Id);
            Reject(battle, AtCells(action, top), FailureReason.InvalidTarget);
            Reject(battle, AtCells(action, bottom, top), FailureReason.InvalidTarget);
            Reject(battle, AtCells(action, top, BoardState.Reserve(1, 2)), FailureReason.NotAligned);
            int before = battle.Player(1).Spirituality;
            var result = Accept(battle, AtCells(action, top, bottom));
            Equal("Activated,Damage,Heal", string.Join(",", result.Events.Select(e => e.Kind)));
            Equal((7, 9, 0, before - 1), (enemy.CurrentHealth, ally.CurrentHealth, caster.AttacksLeft,
                battle.Player(1).Spirituality));
            CheckReserve(battle, 0, enemy);
            CheckReserve(battle, 1, ally);
        });

        Test("场外阵亡", "走近占据原格并击杀场外英雄，仅清理其七个入口，输出唯一终局", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard", attack: 10) });
            var hero = battle.SpawnHero(0, Unit("hero"), 3);
            var winner = battle.SpawnHero(1, Unit("winner"), 48);
            var guard = battle.Spawn("guard", 1, 17);
            WithdrawAndPass(battle, hero);
            var hit = AtCells(BattleAction.Approach(1, guard.Id, hero.Id, 10, 3), BoardState.Reserve(0, 3));
            var result = Accept(battle, hit);
            Equal("Moved,Melee,Damage,Died,MatchEnded", string.Join(",", result.Events.Select(e => e.Kind)));
            Equal((true, 1, true, 0), (battle.IsFinished, battle.WinnerId, hero.IsDead, hero.CurrentHealth));
            Equal((guard, winner, hero), (battle.Board.At(3), battle.Board.At(48), battle.Hero(0)));
            CheckReserve(battle, 0, null);
            Reject(battle, hit, FailureReason.GameOver);
            Reject(battle, BattleAction.Return(0, hero.Id), FailureReason.GameOver);
            Equal(false, battle.BeginTurn(0, 3));
        });

        Test("英雄返场", "始终是同一实例，保留伤害、护甲、状态、永久修正和用次，返场不触发启封", () =>
        {
            var armor = new EffectDefinition(EffectType.Armor, 2);
            var bonus = new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = 2 });
            var curse = new EffectDefinition(EffectType.AddStatus, 0, statusId: "curse", duration: 3,
                modifiers: new UnitStatModifiers { Attack = -1 });
            var power = Active("power", Self, damage, armor, curse, bonus);
            var unseal = Auto("gift", AbilityTrigger.Unseal, Self, armor);
            var battle = new BattleRules(new[] { Unit("guard") });
            var hero = battle.SpawnHero(0, Unit("hero", abilities: new[] { power, unseal }, moves: 1), 2);
            var guard = battle.Spawn("guard", 1, 5);
            Equal(true, battle.BeginTurn(0, 1));
            Accept(battle, BattleAction.Activate(0, hero.Id, "power"));
            var status = hero.Statuses.Single();
            var withdraw = BattleAction.Withdraw(0, hero.Id);
            var enter = BattleAction.Return(0, hero.Id);
            CheckReserve(battle, 0, null);
            Reject(battle, enter, FailureReason.InvalidTarget);
            Reject(battle, withdraw, FailureReason.AlreadyActed);
            Equal(true, battle.BeginTurn(1, 2));
            Equal(true, battle.BeginTurn(0, 3));
            var before = Snapshot(battle);
            Equal(true, battle.Preview(withdraw).Success);
            Equal(before, Snapshot(battle));
            var exit = Accept(battle, withdraw).Events.Single();
            Equal((BattleEventType.Withdrawn, hero.Id, 2), (exit.Kind, exit.SourceId, exit.Cell));
            Equal((true, 2, -1), (hero.IsOffBoard, hero.ReturnCell, battle.Board.Position(hero)));
            Equal((true, 0, 0), (hero.Turn.ActionsSpent, hero.MovesLeft, hero.AttacksLeft));
            Equal((false, false), (hero.HasMovementLeft, hero.HasActionsLeft));
            Equal(null, battle.Board.At(2));
            CheckReserve(battle, 0, hero);
            Reject(battle, withdraw, FailureReason.InvalidTarget);
            Reject(battle, enter, FailureReason.AlreadyActed);
            Reject(battle, BattleAction.Move(0, hero.Id, 3), FailureReason.OffBoard);
            Reject(battle, BattleAction.Melee(0, hero.Id, guard.Id), FailureReason.OffBoard);
            Reject(battle, BattleAction.Activate(0, hero.Id, "power"), FailureReason.OffBoard);
            Equal(true, battle.BeginTurn(1, 4));
            Reject(battle, enter, FailureReason.WrongTurn);
            Reject(battle, BattleAction.Return(1, hero.Id), FailureReason.WrongOwner);
            Reject(battle, BattleAction.Withdraw(1, guard.Id), FailureReason.InvalidTarget);
            Reject(battle, BattleAction.Return(1, guard.Id), FailureReason.InvalidTarget);
            Equal(true, battle.BeginTurn(0, 5));
            Equal((false, 1), (hero.Turn.ActionsSpent, status.RemainingTurns));
            var changed = BattleAction.Return(0, hero.Id);
            changed.Cell = 3;
            Reject(battle, changed, FailureReason.InvalidTarget);
            changed.Cell = -1;
            changed.Path = new[] { 3 };
            Reject(battle, changed, FailureReason.InvalidTarget);
            before = Snapshot(battle);
            Equal(true, battle.Preview(enter).Success);
            Equal(before, Snapshot(battle));
            var entry = Accept(battle, enter).Events.Single();
            Equal((BattleEventType.Returned, hero.Id, 2), (entry.Kind, entry.SourceId, entry.Cell));
            Equal((hero, hero, hero), (battle.Board.At(2), battle.Hero(0), battle.GetUnit(hero.Id)));
            Equal((false, -1, 2), (hero.IsOffBoard, hero.ReturnCell, battle.Board.Position(hero)));
            Equal((7, 12, 2, 1), (hero.CurrentHealth, hero.MaxHealth, hero.CurrentArmor, hero.Attack));
            Equal((status, 1, 0), (hero.Statuses.Single(), hero.Uses("power"), hero.Uses("gift")));
            CheckReserve(battle, 0, null);
            Reject(battle, enter, FailureReason.InvalidTarget);
            Equal(true, battle.BeginTurn(1, 6));
            Equal((0, 2), (hero.Statuses.Count, hero.Attack));
        });

        Test("返场被占", "无论敌友占用都不顶替、不改列，原格腾空才能返场", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            {
                var battle = new BattleRules(new[] { Unit("guard") });
                var hero = battle.SpawnHero(0, Unit("hero", moves: 1), 3);
                var guard = battle.Spawn("guard", owner, 5);
                Equal(true, battle.BeginTurn(0, 1));
                Accept(battle, BattleAction.Withdraw(0, hero.Id));
                if (owner == 1)
                    Equal(true, battle.BeginTurn(1, 2));
                Accept(battle, BattleAction.Move(owner, guard.Id, 4, 3));
                if (owner == 0)
                    Equal(true, battle.BeginTurn(1, 2));
                Equal(true, battle.BeginTurn(0, 3));
                var enter = BattleAction.Return(0, hero.Id);
                Reject(battle, enter, FailureReason.Occupied);
                Equal((3, guard), (hero.ReturnCell, battle.Board.At(3)));
                CheckReserve(battle, 0, hero);
                if (owner == 1)
                    Equal(true, battle.BeginTurn(1, 4));
                Accept(battle, BattleAction.Move(owner, guard.Id, 4));
                if (owner == 1)
                    Equal(true, battle.BeginTurn(0, 5));
                Accept(battle, enter);
                Equal((hero, guard), (battle.Board.At(3), battle.Board.At(4)));
                CheckReserve(battle, 0, null);
            }
        });

        Test("返场后受击", "场外受伤带回战区，旧入口失效，按实际格重新判断互伤", () =>
        {
            var battle = new BattleRules(new[] { Unit("guard") });
            var hero = battle.SpawnHero(0, Unit("hero", moves: 1), 3);
            var guard = battle.Spawn("guard", 1, 6);
            WithdrawAndPass(battle, hero);
            Accept(battle, BattleAction.Move(1, guard.Id, 5, 4));
            var attack = AtCells(BattleAction.Melee(1, guard.Id, hero.Id), BoardState.Reserve(0, 4));
            Accept(battle, attack);
            Equal((8, 10), (hero.CurrentHealth, guard.CurrentHealth));
            Equal(true, battle.BeginTurn(0, 3));
            Accept(battle, BattleAction.Return(0, hero.Id));
            Equal(8, hero.CurrentHealth);
            Equal(true, battle.BeginTurn(1, 4));
            Reject(battle, attack, FailureReason.InvalidTarget);
            var result = Accept(battle, AtCells(attack, 3));
            Equal(1, result.Events.Count(e => e.Kind == BattleEventType.Counter));
            Equal((6, 8), (hero.CurrentHealth, guard.CurrentHealth));
        });
    }
}
