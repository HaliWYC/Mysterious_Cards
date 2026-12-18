using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;

// 每次只返回一条已通过规则预览的指令。结算后再决策，兼容抽牌、反制、死亡和遗响。
// 只读自己的手牌与公开战场。预测、猜牌不使用洗牌种子、对手手牌或牌堆顺序。
internal sealed class SoloStrategy
{
    private readonly BattleRules battle;
    private readonly int owner;
    private BoardState Board => battle.Board;
    private PlayerState Player => battle.Player(owner);
    private BattleAction best;
    private int bestScore;

    internal SoloStrategy(BattleRules battle, int owner)
    {
        this.battle = battle;
        this.owner = owner;
    }

    internal BattleAction Next()
    {
        if (battle.IsFinished || battle.OpeningPlayer >= 0 || battle.CurrentPlayer != owner || battle.HasPendingScry)
            return null;

        best = null;
        bestScore = 0;
        if (battle.HasPendingGoldTarget)
        {
            bool replay = battle.PendingReplays > 0;
            foreach (var enemy in battle.Living(1 - owner))
                Consider(BattleAction.GoldTarget(owner, enemy.Id), Damage(enemy, battle.PendingGoldDamage, replay));
            // 追击可放弃。若对手全部隐匿而场上只有材料可选，也要能继续对局。
            if (replay && best == null)
                Consider(BattleAction.GoldTarget(owner, 0), 1);
            return best;
        }
        var hero = battle.Hero(owner);
        if (hero != null && !hero.IsSleeping)
        {
            PlanHero(hero);
            if (hero.IsOffBoard)
                Abilities(hero);
        }

        foreach (var copy in Player.Hand)
        {
            if (copy.IsSealed || copy.Card.BaseCost.Gold > Player.Gold ||
                copy.Card.BaseCost.Spirituality > Player.Spirituality)
                continue;
            if (copy.Card is UnitDefinition unit)
                Deploy(copy, unit);
            else if (copy.Card.TargetsCell)
                AimFire(copy);
            else if (copy.Card.UsesHeroCaster && hero != null)
                Spell(copy, hero.Id);
            else if (copy.Card.RequiresCaster)
            {
                for (int i = 0; i < BoardState.Size; i++)
                    if (Ready(Board.At(i)))
                        Spell(copy, Board.At(i).Id);
            }
            else
                Spell(copy, 0);
        }

        for (int i = 0; i < BoardState.Size; i++)
        {
            var unit = Board.At(i);
            if (!Ready(unit))
                continue;
            Abilities(unit);
            if (unit.AttacksLeft > 0 && unit.Attack > 0)
                Melee(unit, i);
            if (unit.HasMovementLeft && bestScore < 40)
                Move(unit, i);
        }
        return best;
    }

    private bool Ready(UnitState unit) => unit != null && unit.OwnerId == owner &&
        !unit.IsIngredient && !unit.IsSleeping && unit.HasActionsLeft;

    private void Consider(BattleAction action, int score)
    {
        if (score <= bestScore || !battle.Preview(action).Success)
            return;
        best = action;
        bestScore = score;
    }

    private void PlanHero(UnitState hero)
    {
        var step = hero.Definition.Advancement;
        if (hero.DigestionComplete && step != null)
        {
            Consider(BattleAction.SeekMaterials(owner, hero.Id), 118);
            foreach (var skill in step.Candidates)
                Consider(BattleAction.Advance(owner, hero.Id, skill.EntryId), 130);
        }

        if (hero.IsOffBoard && hero.CurrentHealth > hero.MaxHealth / 3)
        {
            // 保留首回合占卜的机会。第二回合起，优先在中列进场。
            for (int col = 0; col < BoardState.Columns; col++)
            {
                int cell = BoardState.Index(BoardState.BackRow(owner), col);
                Consider(BattleAction.Return(owner, hero.Id, cell), 52 - CenterDistance(cell));
            }
        }
        else if (!hero.IsOffBoard && hero.CurrentHealth <= hero.MaxHealth / 3)
            Consider(BattleAction.Withdraw(owner, hero.Id), 100);
    }

    private static int CenterDistance(int cell) => Math.Abs(cell % BoardState.Columns - BoardState.Columns / 2);

    private void Deploy(HandCard copy, UnitDefinition unit)
    {
        int home = BoardState.DeploymentRow(owner, unit.ActionType);
        foreach (int cell in BoardState.DeploymentCells(owner, unit))
        {
            if (Board.At(cell) == null)
            {
                int bonus = (cell / BoardState.Columns == home ? 0 : 3) - FireRisk(cell);
                Consider(BattleAction.Play(owner, unit.CardId, cell, copy.Id), 70 + unit.BaseAttack - CenterDistance(cell) + bonus);
            }
        }
    }

    private int FireRisk(int cell) => battle.FireAt(cell, owner) == null ? 0 : 30;

    // 选的是格子，隐匿敌军也计入收益。已有同等或更强的火焰不会再造成一份伤害。
    private void AimFire(HandCard copy)
    {
        var fire = copy.Card.FireEffect;
        for (int center = 0; center < BoardState.Size; center++)
        {
            int score = 0;
            foreach (int cell in BoardState.Area(center, fire.Radius))
            {
                var unit = Board.At(cell);
                if (unit == null || unit.IsPrivateIngredient && unit.OwnerId != owner)
                    continue;
                int next = unit.IsNeutralCreature ? 1 - owner : unit.OwnerId;
                if (battle.FireFor(unit, next)?.Damage >= fire.Amount)
                    continue;
                int value = Damage(unit, fire.Amount);
                if (unit.IsNeutralCreature)
                {
                    // 预测双方都不补刀时的掉落归属。第一跳在对方回合，偶数跳才归自己。
                    long ticks = ((long)unit.CurrentHealth + unit.CurrentArmor - 1) / fire.Amount + 1;
                    if (ticks <= 2L * fire.Duration)
                        score += ticks % 2 == 0 ? value : -value;
                }
                else
                    score += unit.OwnerId == owner && !unit.IsIngredient ? -value : value;
            }
            if (score > bestScore)
                Consider(BattleAction.Play(owner, copy.Card.CardId, center, copy.Id), score);
        }
    }

    private void Spell(HandCard copy, int caster)
    {
        var action = BattleAction.Play(owner, copy.Card.CardId, handId: copy.Id);
        action.SourceId = caster;
        var entry = copy.Card.Abilities.FirstOrDefault(a => a.Trigger == AbilityTrigger.Unseal);
        if (entry != null)
        {
            action.UseRevelation = Player.Revelation > 0 && entry.Revelation != RevelationEffect.None;
            switch (entry.Effects[0].Type)
            {
                case EffectType.PredictHarm:
                    // 依据公开站位优先预判接敌的角色。场外英雄只占一个候选。
                    var allies = battle.Living(owner).OrderBy(u => u.IsStealthed)
                        .ThenBy(u => battle.Living(1 - owner).Where(e => !e.IsOffBoard)
                            .Select(e => BoardState.Distance(Board.Position(e), CellOf(u)))
                            .DefaultIfEmpty(BoardState.Size).Min())
                        .ThenBy(u => u.CurrentHealth).Take(2).ToArray();
                    action.UseRevelation &= allies.Length > 1;
                    var predicted = allies.Take(action.UseRevelation ? 2 : 1).ToArray();
                    action.Targets = predicted.Select(u => u.Id).ToArray();
                    action.TargetCells = predicted.Select(CellOf).ToArray();
                    Consider(action, 52);
                    return;
                case EffectType.PredictGold:
                    // 预测对手会花光金镑，不读取其手牌或未来指令。
                    action.Parity = 0;
                    Consider(action, 58);
                    return;
                case EffectType.Discover:
                    Consider(action, 45);
                    return;
                case EffectType.GainRevelation:
                    if (Player.Revelation < Player.MaxRevelation)
                        Consider(action, 44);
                    return;
            }
        }
        Target(action, copy.Card.Abilities);

        int CellOf(UnitState ally) => ally.IsOffBoard ? BoardState.Reserve(owner, BoardState.Columns / 2) : Board.Position(ally);
    }

    // 仅使用展示的候选。单人模式与无界面回归采用同一套偏好。
    internal static int DiscoverIndex(ScryChoice choice) => Enumerable.Range(0, choice.Cards.Count)
        .OrderBy(i => choice.Cards[i].BaseCost.Gold).First();

    private void Abilities(UnitState unit)
    {
        foreach (var skill in unit.Card.Abilities)
        {
            if (skill.Trigger != AbilityTrigger.Activate)
                continue;
            var action = BattleAction.Activate(owner, unit.Id, skill.EntryId);
            if (skill.IsScry)
            {
                action.UseRevelation = Player.Revelation > 0 && skill.Revelation != RevelationEffect.None;
                if (skill.IsDream)
                    action.Prediction = Player.TurnsTaken % 2 == 1 ? CardType.Unit : CardType.Event;
                Consider(action, 56);
            }
            else if (skill.ConjuresKnives)
            {
                if (unit.CanConjure && battle.Living(1 - owner).Any(enemy => !enemy.IsStealthed &&
                    Board.CheckRay(unit, enemy, out _, spellRange: unit.RangeFor(skill)) == FailureReason.None))
                    Consider(action, 81);
            }
            else if (unit.HasUsesLeft(skill))
                Target(action, new[] { skill });
        }
    }

    // 手选槽允许重复选取，按顺序为每个槽挑收益最高的合法目标。场外英雄必须一列一列验证射线。
    private void Target(BattleAction action, IReadOnlyList<AbilityDefinition> skills)
    {
        int total = 0;
        foreach (var skill in skills)
        for (int slot = 0; slot < skill.Targets.Count; slot++)
        {
            var type = skill.Targets[slot];
            if (type == AbilityTargetType.AllEnemies)
            {
                total += battle.Living(1 - owner).Sum(enemy => Value(skill, slot, enemy));
                continue;
            }
            if (!AbilityDefinition.IsManualTarget(type))
            {
                var automatic = type switch
                {
                    AbilityTargetType.FirstAlly => battle.FirstAlly(owner),
                    AbilityTargetType.Hero => battle.Hero(owner),
                    _ => battle.GetUnit(action.SourceId)
                };
                total += Value(skill, slot, automatic);
                continue;
            }

            int index = action.Targets?.Length ?? 0;
            Array.Resize(ref action.Targets, index + 1);
            Array.Resize(ref action.TargetCells, index + 1);
            int picked = -1, value = -1;
            for (int cell = 0; cell < BoardState.TargetCount; cell++)
            {
                var target = Board.TargetAt(cell);
                if (target == null || !BattleRules.MatchesSlot(target, owner, skill, slot))
                    continue;
                int score = Value(skill, slot, target, action.CardId == null ? 0 : Player.DamageBonus(action.CardId));
                if (score <= value)
                    continue;
                action.Targets[index] = target.Id;
                action.TargetCells[index] = cell;
                var result = battle.Preview(action);
                if (!result.Success && result.Reason != FailureReason.MissingTarget)
                    continue;
                picked = cell;
                value = score;
            }
            if (picked < 0)
                return;
            action.Targets[index] = Board.TargetAt(picked).Id;
            action.TargetCells[index] = picked;
            total += value;
        }
        if (total > 0)
            Consider(action, total + (action.Kind == ActionKind.Activate ? 12 : 0));
    }

    private int Value(AbilityDefinition skill, int slot, UnitState target, int damageBonus = 0)
    {
        int score = 0;
        foreach (var effect in skill.Effects)
        {
            if (effect.TargetIndex != slot)
                continue;
            if (effect.Type == EffectType.Draw)
            {
                if (Player.DeckCount >= effect.Amount && Player.Hand.Count - 1 + effect.Amount <= Player.HandLimit)
                    score += 58;
                continue;
            }
            if (target == null)
                continue;
            score += effect.Type switch
            {
                EffectType.Damage => Damage(target, (int)Math.Min(int.MaxValue, (long)effect.Amount + damageBonus),
                    skill.Effects.Any(e => e.Type is EffectType.PreciseReturn or EffectType.PreciseDraw or EffectType.ReplayOnPrecision)),
                EffectType.Heal => 19 * Math.Min(effect.Amount, target.MaxHealth - target.CurrentHealth),
                EffectType.Shield => target.HasShield ? 0 : target.IsHero ? 61 : 51,
                EffectType.EnsureCrisis => 56,
                EffectType.TemporaryMovement => !target.IsSleeping && !target.IsOffBoard && !target.Turn.ActionsSpent &&
                    target.AttacksLeft > 0 && target.TemporaryMovement == 0 ? 34 : 0,
                EffectType.Stealth or EffectType.RetreatStealth => target.IsStealthed || target.TauntActive ? 0 :
                    target.CurrentHealth <= 3 ? 68 : target.IsHero ? 46 : 36,
                EffectType.GrantKeyword => target.OwnerId == owner && !target.IsOffBoard &&
                    !target.IsStealthed && !target.HasKeyword(effect.Keyword) ? 44 : 0,
                EffectType.RemoveKeyword => target.OwnerId != owner && target.HasKeyword(effect.Keyword) ? 48 : 0,
                EffectType.Armor => target.IsHero ? 48 : 41,
                EffectType.Cleanse => target.Statuses.Count > 0 ? 52 : 0,
                EffectType.AddStatus => target.Attack > 0 ? 32 : 0,
                _ => 0
            };
        }
        return score;
    }

    private static int Damage(UnitState target, int amount, bool preferPrecise = false)
    {
        if (target.HasShield)
            return 78;
        long total = (long)target.CurrentHealth + target.CurrentArmor;
        if (total <= amount)
            return target.IsHero ? 10000 : preferPrecise && !target.IsIngredient && total == amount ? 175 : 145;
        return 80 + amount + (target.IsHero || target.IsIngredient ? 16 : target.Attack);
    }

    private void Melee(UnitState unit, int from)
    {
        int reach = unit.HasMovementLeft ? unit.MovementRange + 1 : 1;
        for (int cell = 0; cell < BoardState.TargetCount; cell++)
        {
            var enemy = Board.TargetAt(cell);
            if (enemy == null || !enemy.IsAttackTargetFor(owner) || BoardState.Distance(from, cell) > reach)
                continue;
            int score = Damage(enemy, unit.Attack);
            if (!unit.HasShield && !enemy.IsOffBoard && enemy.Attack >= unit.CurrentHealth + unit.CurrentArmor)
                score -= unit.IsHero ? 20000 : 65;
            if (score > bestScore)
                Consider(battle.MeleeAt(unit, cell), score);
        }
    }

    private void Move(UnitState unit, int from)
    {
        if (battle.FireAt(from, owner) != null)
            foreach (int cell in BoardState.Area(from, 1))
                if (Board.At(cell) == null && battle.FireAt(cell, owner) == null)
                    Follow(unit, new[] { cell }, 37 - CenterDistance(cell));

        if (unit.IsHero && unit.CurrentHealth <= unit.MaxHealth / 3)
        {
            // 血量不足时回到后排。若本回合已经行动，下回合再尝试退场。
            int back = BoardState.BackRow(owner);
            if (from / BoardState.Columns != back)
                for (int col = 0; col < BoardState.Columns; col++)
                {
                    int cell = BoardState.Index(back, col);
                    Follow(unit, Board.FindPath(from, cell), 39 - Math.Abs(col - from % BoardState.Columns));
                }
            return;
        }

        int rose = battle.Materials(owner).RoseCell;
        if (rose >= 0)
            Follow(unit, Board.FindPath(from, rose), 38);

        // 被保护者不能作为普攻接敌点。按格判断场外英雄，保留其他未受保护的入口。
        UnitState PursuitTarget(int cell)
        {
            var target = Board.TargetAt(cell);
            return target?.IsAttackTargetFor(owner) == true && Board.TauntProtector(cell) < 0 ? target : null;
        }

        // 已经贴近可攻击的敌人时不再绕行。
        for (int cell = 0; cell < BoardState.TargetCount; cell++)
            if (BoardState.Distance(from, cell) == 1 && PursuitTarget(cell) != null)
                return;

        // 选一条通往最近敌人的合法接敌路径，截取本回合能走的路段。
        for (int cell = 0; cell < BoardState.TargetCount; cell++)
        {
            var target = PursuitTarget(cell);
            if (target == null)
                continue;
            int score = (target.IsIngredient ? 34 : 21) - BoardState.Distance(from, cell);
            if (score > bestScore)
                Follow(unit, Board.FindApproachPath(from, cell), score);
        }
    }

    private void Follow(UnitState unit, int[] path, int score)
    {
        int steps = Math.Min(path.Length, unit.MovementRange);
        if (steps > 0)
            Consider(BattleAction.Move(owner, unit.Id, path.Take(steps).ToArray()), score - FireRisk(path[steps - 1]));
    }
}
