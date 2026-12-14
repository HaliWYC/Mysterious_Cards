using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        private const int TriggerLimit = 512;
        private readonly List<BattleEvent> events = new();
        private readonly Queue<(CardState source, AbilityDefinition ability, UnitState[] targets)> pending = new();

        private ActionResult Finish(FailureReason reason)
        {
            LastResult = new ActionResult(reason, executionId: ExecutionId, events: Array.AsReadOnly(events.ToArray()));
            return LastResult;
        }

        private void Log(BattleEventType kind, CardState source = null, UnitState target = null,
            int amount = 0, int armor = 0, int cell = -1, string entry = null,
            int gold = 0, int spirituality = 0, int fatigue = 0)
        {
            events.Add(new BattleEvent
            {
                Kind = kind,
                PlayerId = source?.OwnerId ?? CurrentPlayer,
                Gold = gold,
                Spirituality = spirituality,
                Fatigue = fatigue,
                SourceId = source?.Id ?? 0,
                TargetId = target?.Id ?? 0,
                Amount = amount,
                Armor = armor,
                Cell = cell,
                EntryId = entry
            });
        }

        private void BeginPlayerTurn(PlayerState player)
        {
            int gold = player.Gold;
            int spirit = player.Spirituality;
            player.BeginTurn();
            if (!HasDecks)
                return;

            Log(BattleEventType.Resources, gold: player.Gold - gold, spirituality: player.Spirituality - spirit);
            if (TurnNumber == 1 && !deckRules.FirstPlayerDraws)
                return;

            var (drawn, full) = player.Draw(deckRules.DrawsPerTurn, TurnNumber);
            if (drawn > 0)
                Log(BattleEventType.Drawn, amount: drawn);
            if (full > 0)
                Log(BattleEventType.HandFull, amount: full);

            int missing = deckRules.DrawsPerTurn - drawn - full;
            if (missing == 0)
                return;

            var hero = Hero(CurrentPlayer);
            if (hero == null)
            {
                // 只有不带英雄的独立规则用例没有疲劳伤害目标。
                Log(BattleEventType.DeckEmpty, amount: missing);
                return;
            }

            // 每次空抽单独扣生命，英雄阵亡立即停止，包括后续空抽与回合触发。
            for (int i = 0; i < missing && !IsFinished; i++)
            {
                player.AddFatigue();
                int before = hero.CurrentHealth;
                hero.LoseHealth(player.Fatigue);
                Log(BattleEventType.Fatigue, target: hero, amount: before - hero.CurrentHealth, fatigue: player.Fatigue);
                CheckDeaths();
            }
        }

        private void Play(BattleAction action, UnitState[][] eventTargets)
        {
            int cell = action.Cell;
            var player = Player(CurrentPlayer);
            var card = definitions[action.CardId];
            var origin = HasDecks ? player.FindCard(action.HandId) : null;
            if (HasDecks)
                player.Play(origin);
            else
                player.Pay(card.BaseCost);

            CardState source;
            if (card is UnitDefinition unit)
                source = Enter(unit, CurrentPlayer, cell, origin);
            else
            {
                source = new CardState(instances.Count + 1, CurrentPlayer, card, origin);
                instances.Add(source);
            }

            Log(BattleEventType.Played, source, cell: cell);
            if (source is UnitState)
            {
                Log(BattleEventType.Entered, source, cell: cell);
                Collect(source, AbilityTrigger.Unseal);
                return;
            }

            // 保持各条目的本地目标索引，前段效果令已选目标失效时由结算队列跳过。
            for (int i = 0; i < card.Abilities.Count; i++)
                pending.Enqueue((source, card.Abilities[i], eventTargets[i]));
        }

        private void Exchange(UnitState attacker, UnitState defender)
        {
            int attack = attacker.Attack;
            int counter = defender.Attack;
            Log(BattleEventType.Melee, attacker, defender);
            Damage(attacker, defender, attack);
            if (!defender.IsOffBoard)
            {
                Log(BattleEventType.Counter, defender, attacker);
                Damage(defender, attacker, counter);
            }
            CheckDeaths();
        }

        private void Damage(CardState source, UnitState target, int amount)
        {
            int armor = target.CurrentArmor;
            int health = target.CurrentHealth;
            target.Damage(amount);
            Log(BattleEventType.Damage, source, target, health - target.CurrentHealth, armor - target.CurrentArmor);
        }

        // 同步互伤先清空整批死亡单位。英雄阵亡立即终局，普通死亡按入场顺序收集遗响。
        private void CheckDeaths()
        {
            var dying = instances.OfType<UnitState>().Where(u => !u.IsDead && u.IsDying).ToList();
            if (dying.Count == 0)
                return;

            foreach (var unit in dying)
            {
                int cell = Board.Position(unit);
                if (unit.IsOffBoard)
                {
                    // 原格可能已有新住户。场外死亡只移除整行的受击入口。
                    Board.SetReserve(unit.OwnerId, null);
                    unit.IsOffBoard = false;
                    unit.ReturnCell = -1;
                }
                else
                    Board.Set(cell, null);
                unit.IsDead = true;
                Player(unit.OwnerId).Discard(unit.Origin);
                Log(BattleEventType.Died, unit, cell: cell);
            }

            bool firstDead = heroes[0]?.IsDead == true;
            bool secondDead = heroes[1]?.IsDead == true;
            if (firstDead || secondDead)
            {
                IsFinished = true;
                WinnerId = firstDead && secondDead ? -1 : firstDead ? 1 : 0;
                pending.Clear();
                Log(BattleEventType.MatchEnded, amount: WinnerId);
                return;
            }

            foreach (var unit in dying)
                Collect(unit, AbilityTrigger.Echoes);
        }

        private void Collect(CardState source, AbilityTrigger trigger)
        {
            foreach (var ability in source.Card.Abilities)
            {
                if (ability.Trigger != trigger)
                    continue;

                ResolveTargets(source, ability, Array.Empty<int>(), out var targets, out _);
                pending.Enqueue((source, ability, targets));
            }
        }

        // 同源按条目顺序，后生触发追加至队尾。结果交给视图读取，不同步广播战斗指令。
        private bool ResolveQueue()
        {
            int remaining = TriggerLimit;
            while (pending.Count > 0)
            {
                if (remaining-- <= 0)
                    return false;

                var (source, ability, targets) = pending.Dequeue();
                if (source is UnitState unit && unit.IsDead && ability.Trigger != AbilityTrigger.Echoes)
                {
                    Log(BattleEventType.Skipped, source, entry: ability.EntryId);
                    continue;
                }

                source.RecordUse(ability.EntryId);
                var kind = ability.Trigger == AbilityTrigger.Activate ? BattleEventType.Activated : BattleEventType.Triggered;
                Log(kind, source, entry: ability.EntryId);
                foreach (var effect in ability.Effects)
                {
                    var target = targets[effect.TargetIndex];
                    if (target == null || target.IsDead)
                    {
                        Log(BattleEventType.Skipped, source, target, entry: ability.EntryId);
                        continue;
                    }

                    int before;
                    switch (effect.Type)
                    {
                        case EffectType.Damage:
                            Damage(source, target, effect.Amount);
                            break;
                        case EffectType.Heal:
                            before = target.CurrentHealth;
                            target.Heal(effect.Amount);
                            Log(BattleEventType.Heal, source, target, target.CurrentHealth - before);
                            break;
                        case EffectType.Armor:
                        case EffectType.RemoveArmor:
                            before = target.CurrentArmor;
                            target.ChangeArmor(effect.Type == EffectType.Armor ? effect.Amount : -effect.Amount);
                            Log(BattleEventType.Armor, source, target, target.CurrentArmor - before);
                            break;
                        case EffectType.Modify:
                        case EffectType.AddStatus:
                            target.AddModifier(source.Id, effect);
                            Log(effect.Type == EffectType.Modify ? BattleEventType.Modified : BattleEventType.Added,
                                source, target, effect.Duration, entry: effect.StatusId);
                            break;
                        case EffectType.Cleanse:
                            Log(BattleEventType.Cleansed, source, target, target.RemoveStatuses(false));
                            break;
                        default:
                            throw new NotSupportedException($"未注册的效果 {effect.Type}");
                    }
                    CheckDeaths();
                    if (IsFinished)
                        return true;
                }
            }
            return true;
        }
    }
}
