using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        private const int TriggerLimit = 512;
        private readonly List<BattleEvent> events = new();
        // 只有主动执行的条目携带本次选择，后续被动触发不能继承启示、奇偶或落点。
        private readonly Queue<(CardState source, AbilityDefinition ability, UnitState[] targets, BattleAction action)> pending = new();
        private readonly Random[] crisisRandom = new Random[2];
        private bool openingInterrupted;

        // 投降或掉线都可以结束对局，包括正在选起始能力、等待猜牌的时刻。
        public void Concede(int owner)
        {
            if (owner is not (0 or 1))
                throw new ArgumentOutOfRangeException(nameof(owner));
            if (IsMirror || IsFinished || resolving)
                return;

            openingInterrupted = OpeningPlayer >= 0;
            OpeningPlayer = -1;
            pendingScry = null;
            pending.Clear();
            goldTargets.Clear();
            goldForecasts.Clear();
            ClearHarmForecasts();
            events.Clear();
            ExecutionId++;
            IsFinished = true;
            WinnerId = 1 - owner;
            Log(BattleEventType.MatchEnded, amount: WinnerId);
            Finish(FailureReason.None);
        }

        private ActionResult Finish(FailureReason reason)
        {
            LastResult = new ActionResult(reason, executionId: ExecutionId, events: Array.AsReadOnly(events.ToArray()));
            return LastResult;
        }

        private void Log(BattleEventType kind, CardState source = null, UnitState target = null,
            int amount = 0, int armor = 0, int cell = -1, string entry = null,
            int gold = 0, int spirituality = 0, int fatigue = 0, UnitStatModifiers modifiers = default,
            IReadOnlyList<HandCard> overflow = null, bool usedRevelation = false, bool preciseKill = false)
        {
            events.Add(new BattleEvent
            {
                Kind = kind,
                PreciseKill = preciseKill,
                UsedRevelation = usedRevelation,
                PlayerId = source is UnitState { IsNeutralCreature: true } creature
                    ? creature.DropOwnerId : source?.OwnerId ?? CurrentPlayer,
                Gold = gold,
                Spirituality = spirituality,
                Fatigue = fatigue,
                SourceId = source?.Id ?? 0,
                TargetId = target?.Id ?? 0,
                Amount = amount,
                Armor = armor,
                Modifiers = modifiers,
                Overflow = overflow,
                Cell = cell,
                EntryId = entry
            });
        }

        private void BeginPlayerTurn(PlayerState player, int endingGold)
        {
            int gold = player.Gold;
            int spirit = player.Spirituality;
            player.BeginTurn();
            // 先推进冷却，保证回合抽牌时可规避疲劳，新触发的冷却不在本回合再减一次。
            if (Hero(CurrentPlayer) is { } hero)
            {
                hero.CrisisChance = 0;
                hero.AdvanceCooldownClock(player.TurnsTaken);
            }
            ResolveGoldForecasts(endingGold);
            if (!HasDecks || IsFinished)
                return;

            Log(BattleEventType.Resources, gold: player.Gold - gold, spirituality: player.Spirituality - spirit);
            if (TurnNumber == 1 && !deckRules.FirstPlayerDraws)
                return;

            DrawCards(deckRules.DrawsPerTurn);
        }

        // 回合抽牌和效果抽牌共用满手弃置与疲劳规则。遗响也可能为非当前玩家抽牌。
        private void DrawCards(int count, CardState source = null)
        {
            int owner = source?.OwnerId ?? CurrentPlayer;
            var player = Player(owner);
            var (drawn, overflow) = player.Draw(count, TurnNumber);
            if (drawn > 0)
                Log(BattleEventType.Drawn, source, amount: drawn);
            if (overflow.Length > 0)
                Log(BattleEventType.HandFull, source, amount: overflow.Length, overflow: Array.AsReadOnly(overflow));

            int missing = count - drawn - overflow.Length;
            if (missing == 0)
                return;

            var hero = Hero(owner);
            if (hero == null)
            {
                // 只有不带英雄的独立规则用例没有疲劳伤害目标。
                Log(BattleEventType.DeckEmpty, source, amount: missing);
                return;
            }

            // 每次空抽单独扣生命，英雄阵亡立即停止，包括后续空抽与回合触发。
            for (int i = 0; i < missing && !IsFinished; i++)
            {
                player.AddFatigue();
                if (ResolveHarmForecasts(null, hero) || TryEvade(hero, source, player.Fatigue))
                    continue;
                int before = hero.CurrentHealth;
                hero.LoseHealth(player.Fatigue);
                Log(BattleEventType.Fatigue, source, hero, before - hero.CurrentHealth, fatigue: player.Fatigue);
                CheckDeaths();
            }
        }

        private void Play(BattleAction action, UnitState[][] eventTargets)
        {
            int cell = action.Cell;
            var player = Player(CurrentPlayer);
            var card = definitions[action.CardId];
            var origin = HasDecks ? player.FindCard(action.HandId) : null;
            bool countered = CounterPlay(card.CardType);
            if (HasDecks)
                player.Play(origin, countered);
            else
                player.Pay(card.BaseCost);

            // 已付费打出即触发，包括被反制的牌。先结算已有单位，部署本身不给新单位加点。
            foreach (var ally in Living(CurrentPlayer))
                GrantCharges(ally, ChargeTrigger.CardPlayed);

            CardState source;
            if (!countered && card is UnitDefinition unit)
                source = Enter(unit, CurrentPlayer, cell, origin);
            else
            {
                source = new CardState(instances.Count + 1, CurrentPlayer, card, origin);
                instances.Add(source);
            }

            Log(BattleEventType.Played, source, cell: cell, usedRevelation: action.UseRevelation);
            if (countered)
            {
                // 只保留事件来源及副本编号，不进场、不触发启封或死亡、也不进弃牌堆。
                Log(BattleEventType.Countered, source, cell: cell);
                return;
            }
            if (source is UnitState deployed)
            {
                Log(BattleEventType.Entered, source, cell: cell);
                GrantCharges(deployed, ChargeTrigger.Deployed);
                Collect(source, AbilityTrigger.Unseal);
                return;
            }

            // 被反制的法术在上方返回。友方仅作为受益目标时保留隐匿。
            if (card.RequiresCaster)
                Reveal(GetUnit(action.SourceId));

            // 保持各条目的本地目标索引，前段效果令已选目标失效时由结算队列跳过。
            for (int i = 0; i < card.Abilities.Count; i++)
                pending.Enqueue((source, card.Abilities[i], eventTargets[i], action));
        }

        private void Reveal(UnitState unit)
        {
            if (!unit.IsStealthed)
                return;
            unit.Reveal();
            Log(BattleEventType.Revealed, unit, unit);
        }

        private void Exchange(UnitState attacker, UnitState defender)
        {
            if (attacker.Turn.Dance == DanceStep.Entered && !defender.IsIngredient && !defender.IsOffBoard)
                attacker.Turn.Dance = DanceStep.Attacked;
            int attack = attacker.Attack;
            int counter = defender.Attack;
            Log(BattleEventType.Melee, attacker, defender);
            MeleeDamage(attacker, defender, attack);
            if (!defender.IsOffBoard && !defender.IsIngredient && defender.AdvancingTurns == 0 && !defender.IsDreaming)
            {
                Log(BattleEventType.Counter, defender, attacker);
                MeleeDamage(defender, attacker, counter);
            }
            CheckDeaths();
        }

        private void MeleeDamage(UnitState source, UnitState target, int amount)
        {
            if (amount > 0 && (ResolveHarmForecasts(source, target) || TryEvade(target, source)))
            {
                NotifyBlockedHit(source, target, attack: true);
                return;
            }
            Damage(source, target, amount, attack: true);
        }

        private static AbilityDefinition CrisisAbility(UnitState hero) =>
            hero.Card.Abilities.FirstOrDefault(a => a.Trigger == AbilityTrigger.Passive &&
                a.Effects[0].Type == EffectType.CrisisSense);

        // 只在实际结算中取随机数。双方使用独立的随机流，避免改变洗牌、占卜或寻材结果。
        private bool TryEvade(UnitState hero, CardState source, int fatigue = 0)
        {
            if (!hero.IsHero)
                return false;
            foreach (var ability in hero.Card.Abilities)
            {
                if (ability.Trigger != AbilityTrigger.Passive || ability.Effects[0].Type != EffectType.CrisisSense ||
                    hero.ScryCooldown(ability.EntryId) > 0)
                    continue;

                var effect = ability.Effects[0];
                int owner = hero.OwnerId;
                var random = crisisRandom[owner] ??= new Random(DeckSeed ^ (owner == 0 ? 0x21c5b168 : 0x61ba74f9));
                int chance = Math.Max(effect.Amount, hero.CrisisChance);
                hero.CrisisChance = 0;
                if (random.Next(100) >= chance)
                    return false;

                hero.RecordUse(ability.EntryId);
                hero.StartCooldown(ability.EntryId, effect.SuccessCooldown);
                Log(BattleEventType.Evaded, hero, source as UnitState, entry: ability.EntryId, fatigue: fatigue);
                return true;
            }
            return false;
        }

        private struct IncomingHit
        {
            public bool HasDamage;
            public bool? Evaded;
        }

        private static bool IsDebuff(UnitState target, EffectDefinition effect)
        {
            // 移除不存在的关键词不触发危机感知。被隐匿暂停的守望仍算持有。
            if (effect.Type == EffectType.RemoveKeyword)
                return target.HasKeyword(effect.Keyword);
            if (effect.Type == EffectType.RemoveArmor)
                return target.CurrentArmor > 0 && effect.Amount > 0;
            if (effect.Type is not (EffectType.AddStatus or EffectType.Modify))
                return false;
            var m = effect.Modifiers;
            return m.MaxHealth < 0 || m.Attack < 0 || m.MovementRange < 0 || m.AbilityRange < 0 ||
                m.MovesPerTurn < 0 || m.AttacksPerTurn < 0;
        }

        // 先判定规避，再由护罩和护甲处理伤害。同次伤害与附带减益共用结果，失败也不重掷。
        private bool EvadesEffect(UnitState target, CardState source, EffectDefinition effect, ref IncomingHit[] hits)
        {
            bool damage = effect.Type == EffectType.Damage && effect.Amount > 0;
            if (!target.IsHero || !damage && !IsDebuff(target, effect))
                return false;

            hits ??= new IncomingHit[heroes.Length];
            ref var hit = ref hits[target.OwnerId];
            if (damage)
            {
                // 下一段直接伤害另算一击。
                if (hit.HasDamage)
                    hit = default;
                hit.HasDamage = true;
            }
            return hit.Evaded ??= TryEvade(target, source);
        }

        private bool Damage(CardState source, UnitState target, int amount, int? dropOwner = null, bool attack = false)
        {
            bool shielded = target.HasShield;
            int armor = target.CurrentArmor;
            int health = target.CurrentHealth;
            target.Damage(amount);
            if (target.IsNeutralCreature && target.IsDying)
                target.DropOwnerId = dropOwner ?? source.OwnerId;
            if (target.IsPrivateIngredient && health > target.CurrentHealth)
                Materials(target.OwnerId).GoatTurns = Hero(target.OwnerId).Definition.Advancement.Recipe.RefreshTurns;
            // 只认正常敌方角色和本次实际穿透的伤害，过量、护罩、自伤及晋升材料都不计。
            bool precise = !shielded && health > 0 && amount == (long)armor + health &&
                EnemyHit(source, target);
            if (shielded && !target.HasShield)
                Log(BattleEventType.ShieldBroken, source, target, amount);
            else
                Log(BattleEventType.Damage, source, target, health - target.CurrentHealth, armor - target.CurrentArmor,
                    preciseKill: precise);
            if (precise)
            {
                RewardAct(source.OwnerId, ClownAct.Precision, source as UnitState);
                foreach (var ally in Living(source.OwnerId))
                    GrantCharges(ally, ChargeTrigger.PreciseKill);
            }
            else if (amount > 0 && health > 0 && target.CurrentHealth == health)
                NotifyBlockedHit(source, target, attack);
            return precise;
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
                if (unit.Origin != null)
                    Player(unit.OwnerId).Discard(unit.Origin);
                Log(BattleEventType.Died, unit, cell: cell);
                if (unit.IsPrivateIngredient)
                    TakeCrystal(unit, cell);
            }

            bool firstDead = heroes[0]?.IsDead == true;
            bool secondDead = heroes[1]?.IsDead == true;
            if (firstDead || secondDead)
            {
                IsFinished = true;
                WinnerId = firstDead && secondDead ? -1 : firstDead ? 1 : 0;
                pending.Clear();
                goldTargets.Clear();
                goldForecasts.Clear();
                ClearHarmForecasts();
                Log(BattleEventType.MatchEnded, amount: WinnerId);
                return;
            }

            foreach (var unit in dying)
                Collect(unit, AbilityTrigger.Echoes);
        }

        private void OnBlockedHit(UnitState hero)
        {
            foreach (var ally in Living(hero.OwnerId))
                if (!ally.IsOffBoard && !ally.IsDying)
                    Collect(ally, AbilityTrigger.HeroProtected);
        }

        // 走近普攻也须在互伤取值前加攻。按本回合实际走过的步数封顶，禁止分段移动重置上限。
        private void OnActiveMove(UnitState unit, int steps)
        {
            foreach (var ability in unit.Card.Abilities)
            {
                if (ability.Trigger != AbilityTrigger.ActiveMove)
                    continue;
                var effect = ability.Effects[0];
                int eligible = Math.Min(steps, effect.Duration - (unit.Turn.StepsMoved - steps));
                if (eligible <= 0)
                    continue;
                var bonus = new UnitStatModifiers { Attack = (int)Math.Min(int.MaxValue, (long)eligible * effect.Amount) };
                var buff = new EffectDefinition(EffectType.AddStatus, 0, modifiers: bonus, duration: 1, statusId: "stepAttack");
                unit.RecordUse(ability.EntryId);
                unit.AddModifier(unit.Id, buff);
                Log(BattleEventType.Added, unit, unit, buff.Duration, entry: buff.StatusId, modifiers: bonus);
            }
        }

        private void Collect(CardState source, AbilityTrigger trigger)
        {
            foreach (var ability in source.Card.Abilities)
            {
                if (ability.Trigger != trigger)
                    continue;

                ResolveTargets(source, ability, Array.Empty<int>(), out var targets, out _);
                pending.Enqueue((source, ability, targets, null));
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

                var (source, ability, targets, action) = pending.Dequeue();
                if (source is UnitState unit && unit.IsDead && ability.Trigger != AbilityTrigger.Echoes)
                {
                    Log(BattleEventType.Skipped, source, entry: ability.EntryId);
                    continue;
                }

                source.RecordUse(ability.EntryId);
                var kind = ability.Trigger == AbilityTrigger.Activate ? BattleEventType.Activated : BattleEventType.Triggered;
                Log(kind, source, entry: ability.EntryId, usedRevelation: action?.UseRevelation == true);
                IncomingHit[] hits = null;
                bool precise = false;
                foreach (var effect in ability.Effects)
                {
                    // 精准奖励是同一条目中上一段伤害的结果，此时被击杀者已经离场。
                    if (effect.Type is EffectType.ReplayOnPrecision or EffectType.PreciseDraw or EffectType.PreciseReturn)
                    {
                        if (precise)
                        {
                            if (effect.Type == EffectType.ReplayOnPrecision)
                                goldTargets.Enqueue((source, ability.Effects[0].Amount, effect.Amount));
                            else
                                ResolvePreciseReward(source, effect);
                        }
                        if (IsFinished)
                            return true;
                        continue;
                    }
                    if (effect.Type == EffectType.Fire)
                    {
                        int cell = action.Cell;
                        fires.Add(new FireZone(cell, effect.Radius, source.OwnerId, effect.Amount,
                            effect.Duration, effect.Duration, source.Id));
                        Log(BattleEventType.Fire, source, amount: effect.Duration, cell: cell);
                        continue;
                    }
                    if (effect.IsScry || effect.Type == EffectType.Discover)
                    {
                        BeginScry(source, ability, action.UseRevelation);
                        continue;
                    }
                    if (effect.Type == EffectType.PredictHarm)
                    {
                        harmForecasts[source.OwnerId].Add((source, targets, effect.Amount, action.UseRevelation));
                        Log(BattleEventType.HarmStarted, source, usedRevelation: action.UseRevelation);
                        continue;
                    }
                    if (effect.Type == EffectType.PredictGold)
                    {
                        goldForecasts.Enqueue((source, action.Parity, action.UseRevelation, effect.Amount));
                        Log(BattleEventType.GoldStarted, source, usedRevelation: action.UseRevelation);
                        continue;
                    }
                    if (effect.Type == EffectType.GainRevelation)
                    {
                        int gain = Player(source.OwnerId).GainRevelation(effect.Amount);
                        Log(BattleEventType.RevelationGained, source, amount: gain);
                        continue;
                    }
                    if (effect.Type == EffectType.TemporaryGold)
                    {
                        int gain = Player(source.OwnerId).GrantTemporaryGold(effect.Amount, source.OwnerId != CurrentPlayer);
                        Log(BattleEventType.TemporaryGold, source, gold: gain);
                        continue;
                    }
                    if (effect.Type == EffectType.Draw)
                    {
                        if (HasDecks)
                            DrawCards(effect.Amount, source);
                        else
                            Log(BattleEventType.Skipped, source, entry: ability.EntryId);
                        if (IsFinished)
                            return true;
                        continue;
                    }

                    // 范围效果按角色实例结算，场外英雄只算一次。隐匿只在手选校验中生效。
                    if (ability.Targets[effect.TargetIndex] == AbilityTargetType.AllEnemies)
                    {
                        foreach (var enemy in Living(1 - source.OwnerId))
                            ApplyUnitEffect(source, enemy, effect, ref hits);
                        CheckDeaths();
                        if (IsFinished)
                            return true;
                        continue;
                    }

                    var target = targets[effect.TargetIndex];
                    if (target == null || target.IsDead)
                    {
                        Log(BattleEventType.Skipped, source, target, entry: ability.EntryId);
                        continue;
                    }

                    precise = ApplyUnitEffect(source, target, effect, ref hits);
                    CheckDeaths();
                    if (IsFinished)
                        return true;
                }
            }
            if (goldTargets.Count > 0 && DefaultGoldTarget() == null)
                goldTargets.Clear();
            return true;
        }

        private bool ApplyUnitEffect(CardState source, UnitState target, EffectDefinition effect, ref IncomingHit[] hits)
        {
            // 材料仅有生命。混合技能仍处理伤害和其它目标，不给猎物附加状态。
            if (target.IsIngredient && effect.Type != EffectType.Damage)
                return false;
            bool incomingDamage = effect.Type == EffectType.Damage && effect.Amount > 0;
            if (incomingDamage && ResolveHarmForecasts(source, target) || EvadesEffect(target, source, effect, ref hits))
            {
                if (incomingDamage)
                    NotifyBlockedHit(source, target);
                return false;
            }
            int before;
            switch (effect.Type)
            {
                case EffectType.Damage:
                    return Damage(source, target, AdjustedDamage(source, effect.Amount));
                case EffectType.ConjureKnives:
                    ConjureKnives(source);
                    break;
                case EffectType.TemporaryMovement:
                    int gained = target.GrantTemporaryMovement(effect.Amount);
                    Log(BattleEventType.Modified, source, target,
                        modifiers: new UnitStatModifiers { MovementRange = gained });
                    break;
                case EffectType.ReduceCrisisCooldown:
                    if (CrisisAbility(target) is { } crisis)
                    {
                        int remaining = target.ScryCooldown(crisis.EntryId);
                        if (remaining > 0)
                            target.StartCooldown(crisis.EntryId, Math.Max(0, remaining - effect.Amount));
                    }
                    break;
                case EffectType.EnsureCrisis:
                    target.CrisisChance = effect.Amount;
                    break;
                case EffectType.Heal:
                    before = target.CurrentHealth;
                    target.Heal(effect.Amount);
                    Log(BattleEventType.Heal, source, target, target.CurrentHealth - before);
                    break;
                case EffectType.Shield:
                    Log(BattleEventType.Shield, source, target, target.GrantShield() ? 1 : 0);
                    break;
                case EffectType.RetreatStealth:
                case EffectType.Stealth:
                    target.GrantStealth(effect.Duration);
                    Log(BattleEventType.Stealth, source, target, target.StealthTurns);
                    break;
                case EffectType.GrantKeyword:
                    if (target.GrantKeyword(effect.Keyword))
                        Log(BattleEventType.KeywordGranted, source, target, entry: effect.Keyword.ToString());
                    break;
                case EffectType.RemoveKeyword:
                    if (target.RemoveKeyword(effect.Keyword))
                        Log(BattleEventType.KeywordRemoved, source, target, entry: effect.Keyword.ToString());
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
                        source, target, effect.Duration, entry: effect.StatusId, modifiers: effect.Modifiers);
                    break;
                case EffectType.Cleanse:
                    Log(BattleEventType.Cleansed, source, target, target.RemoveStatuses(false));
                    break;
                default:
                    throw new NotSupportedException($"未注册的效果 {effect.Type}");
            }
            return false;
        }
    }
}
