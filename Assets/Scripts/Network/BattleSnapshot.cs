using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;

namespace Mysterious_Cards.Combat
{
    // 只允许服务端从规则生成单个席位的视图。协议只含可见数据和本地卡表的索引，
    // 两端均不序列化 BattleRules / PlayerState，也不从客户端回传视图驱动规则。
    public sealed class BattleSnapshot
    {
        public int Viewer, CurrentPlayer, OpeningPlayer, TurnNumber, ExecutionId, WinnerId;
        public bool IsFinished, HasPendingScry, HasHandChoices;
        public int PendingGoldTargets, PendingGoldDamage, PendingReplays;
        public Seat[] Players;
        public Instance[] Instances;
        public FireZone[] Fires;
        public Result LastResult;
        public Reading Scry;

        public static BattleSnapshot Capture(BattleRules battle, int viewer) => battle.SnapshotFor(viewer);

        public void Apply(BattleRules battle, int viewer)
        {
            if (viewer is not (0 or 1) || Viewer != viewer)
                throw new ArgumentException("快照席位不匹配。", nameof(viewer));
            battle.ApplySnapshot(this);
        }

        public sealed class Seat
        {
            public int Gold, MaxGold, TemporaryGold, PendingGold, Spirituality, MaxSpirituality, TurnsTaken, Fatigue;
            public int HandCount, HandLimit, DeckCount, DiscardCount, Revelation;
            public int GoldForecasts, RevealedGoldForecasts;
            public int HarmForecasts, RevealedHarmForecasts;
            public int[] Counters;
            public Usage[] DamageBonuses;
            public Copy[] Hand, Removed;
            public bool MaterialsStarted;
            public int GoatCell, RoseCell, GoatTurns, RoseTurns;
            public string AdvancingTo;
        }

        public struct Copy
        {
            public string CardId;
            public int Id, DrawnTurn;
            public bool Sealed;

            internal static Copy Show(HandCard card) => new()
            {
                CardId = card.Card.CardId, Id = card.Id, DrawnTurn = card.DrawnTurn, Sealed = card.IsSealed
            };
        }

        // 数组序号 + 1 即局内实例编号。保留已死亡、事件牌和被反制实例，供回放、日志按编号查找。
        public sealed class Instance
        {
            public string CardId;
            public int Owner, SourceHandId;
            public Usage[] Uses;
            public Body Unit;
        }

        public struct Usage
        {
            public string EntryId;
            public int Count, Cooldown;
        }

        public sealed class Body
        {
            public bool Hero, Ingredient, OffBoard, Dead, Shield, Dreaming, PredictionActive;
            public int DropOwnerId = -1;
            public int CrisisChance;
            public int Cell, ReturnCell, Health, Armor, Digestion, Failures, AdvancingTurns;
            public int Turn, Moves, TemporaryMovement, Attacks, Charges, StealthTurns;
            public int StepsMoved;
            public bool HasAttacked, MovedAfterAttack;
            public DanceStep Dance;
            public ClownAct CompletedActs;
            public UnitKeyword? Keywords;
            public bool ScryUsed, ActionsSpent, ChargeUsed, KnivesUsed;
            public string StartingAbility, Advancement;
            public CardType? Prediction;
            public UnitStatModifiers Modifiers;
            public Layer[] Statuses;
        }

        public struct Layer
        {
            public string StatusId;
            public int Source, Remaining, Duration, Amount, Slot;
            public UnitStatModifiers Modifiers;
        }

        public sealed class Reading
        {
            public int SourceId, GuessIndex, Cooldown, DigestionDelta;
            public int RejectedIndex = -1;
            public bool Revealed, Protected;
            public bool? Correct;
            public string EntryId;
            public string[] Cards;
        }

        public sealed class Result
        {
            public FailureReason Reason;
            public int BlockerCell;
            public Fact[] Events;
        }

        public struct Fact
        {
            public BattleEvent Event;
            public string[] Revealed;

            internal static Fact Public(BattleEvent fact)
            {
                // 已爆掉的牌会在双方屏幕翻开并撕裂。只发这次公开的牌面，不带原副本和抽牌顺序编号。
                var cards = fact.Overflow?.Select(c => c.Card.CardId).ToArray();
                fact.Overflow = null;
                return new Fact { Event = fact, Revealed = cards };
            }
        }
    }

    public partial class BattleRules
    {
        internal BattleSnapshot SnapshotFor(int viewer)
        {
            if (viewer is not (0 or 1))
                throw new ArgumentOutOfRangeException(nameof(viewer));
            if (IsMirror || resolving)
                throw new InvalidOperationException("仅服务端在结算完成后可生成快照。");

            var choice = ScryFor(viewer);
            return new BattleSnapshot
            {
                Viewer = viewer, CurrentPlayer = CurrentPlayer, OpeningPlayer = OpeningPlayer,
                TurnNumber = TurnNumber, ExecutionId = ExecutionId, WinnerId = WinnerId, IsFinished = IsFinished,
                HasPendingScry = HasPendingScry,
                PendingGoldTargets = PendingGoldTargets, PendingGoldDamage = PendingGoldDamage,
                PendingReplays = PendingReplays,
                // 服务器检查牌名是否能凑出干扰项，预览端不根据对手的占位牌推算。
                HasHandChoices = viewer == CurrentPlayer && OpeningPlayer < 0 && Living(viewer).Any(unit =>
                    unit.Card.Abilities.Any(a => a.Effects[0].Type == EffectType.ReadHand)) && HasHandChoices(viewer),
                Players = players.Select((player, owner) => CaptureSeat(player, owner, viewer)).ToArray(),
                Instances = instances.Select(card => CaptureInstance(card, viewer)).ToArray(),
                Fires = Fires.ToArray(),
                Scry = choice == null ? null : new BattleSnapshot.Reading
                {
                    SourceId = choice.SourceId, EntryId = choice.EntryId,
                    Revealed = choice.Revealed, RejectedIndex = choice.RejectedIndex, Protected = choice.Protected,
                    Cards = choice.Cards.Select(c => c.CardId).ToArray(), GuessIndex = choice.GuessIndex,
                    Correct = choice.Correct, Cooldown = choice.Cooldown, DigestionDelta = choice.DigestionDelta
                },
                LastResult = LastResult == null ? null : new BattleSnapshot.Result
                {
                    Reason = LastResult.Reason, BlockerCell = LastResult.BlockerCell,
                    Events = LastResult.Events.Select(BattleSnapshot.Fact.Public).ToArray()
                }
            };
        }

        private BattleSnapshot.Seat CaptureSeat(PlayerState player, int owner, int viewer)
        {
            var forecasts = PendingGoldForecasts(owner);
            var harm = PendingHarmForecasts(owner);
            return new BattleSnapshot.Seat
            {
                Gold = player.Gold, MaxGold = player.MaxGold, Spirituality = player.Spirituality,
                Revelation = player.Revelation,
                GoldForecasts = forecasts.count, RevealedGoldForecasts = forecasts.revealed,
                HarmForecasts = harm.count, RevealedHarmForecasts = harm.revealed,
                TemporaryGold = player.TemporaryGold, PendingGold = player.PendingGold,
                MaxSpirituality = player.MaxSpirituality, TurnsTaken = player.TurnsTaken, Fatigue = player.Fatigue,
                DeckCount = player.DeckCount, DiscardCount = player.DiscardCount, HandCount = player.Hand.Count,
                HandLimit = player.HandLimit,
                DamageBonuses = player.DamageBonuses.Select(b =>
                    new BattleSnapshot.Usage { EntryId = b.Key, Count = b.Value }).ToArray(),
                Counters = PredictionTypes.Select(player.CounterCount).ToArray(),
                Hand = owner != viewer ? null : player.Hand.Select(BattleSnapshot.Copy.Show).ToArray(),
                Removed = owner != viewer ? null : player.Removed.Select(BattleSnapshot.Copy.Show).ToArray(),
                MaterialsStarted = materials[owner].Started, GoatCell = materials[owner].GoatCell,
                RoseCell = materials[owner].RoseCell, GoatTurns = materials[owner].GoatTurns,
                RoseTurns = materials[owner].RoseTurns, AdvancingTo = materials[owner].Choice?.EntryId
            };
        }

        private BattleSnapshot.Instance CaptureInstance(CardState card, int viewer)
        {
            var unit = card as UnitState;
            bool own = card.OwnerId == viewer;
            bool mask = unit?.IsHero == true && !own && (OpeningPlayer >= 0 || openingInterrupted);
            var instance = new BattleSnapshot.Instance
            {
                CardId = card.Card.CardId, Owner = card.OwnerId, SourceHandId = own ? card.SourceHandId : 0,
                Uses = mask ? null : card.Card.Abilities.Select(a => new BattleSnapshot.Usage
                {
                    EntryId = a.EntryId, Count = card.Uses(a.EntryId), Cooldown = unit?.ScryCooldown(a.EntryId) ?? 0
                }).Where(x => x.Count > 0 || x.Cooldown > 0).ToArray()
            };
            if (unit == null)
                return instance;

            var body = instance.Unit = new BattleSnapshot.Body
            {
                Hero = unit.IsHero, Ingredient = unit.IsIngredient, OffBoard = unit.IsOffBoard, Dead = unit.IsDead,
                DropOwnerId = unit.DropOwnerId,
                CrisisChance = unit.CrisisChance,
                Cell = Board.Position(unit), ReturnCell = unit.ReturnCell, Health = unit.CurrentHealth,
                Armor = unit.CurrentArmor, Shield = unit.HasShield, Digestion = unit.Digestion, Charges = unit.Charges,
                StealthTurns = unit.StealthTurns, Keywords = unit.Keywords,
                Failures = unit.ConsecutiveFailures, AdvancingTurns = unit.AdvancingTurns, Dreaming = unit.IsDreaming,
                PredictionActive = unit.HasPendingPrediction, Prediction = own ? unit.PendingPrediction : null,
                Turn = unit.Turn.TurnNumber, Moves = unit.Turn.MovesUsed, Attacks = unit.Turn.AttacksUsed,
                TemporaryMovement = unit.TemporaryMovement,
                StepsMoved = unit.Turn.StepsMoved, HasAttacked = unit.Turn.HasAttacked,
                MovedAfterAttack = unit.Turn.MovedAfterAttack, Dance = unit.Turn.Dance,
                CompletedActs = unit.CompletedActs,
                ScryUsed = unit.Turn.ScryUsed, ActionsSpent = unit.Turn.ActionsSpent, ChargeUsed = unit.Turn.ChargeUsed, KnivesUsed = unit.Turn.KnivesUsed,
                Modifiers = unit.Modifiers,
                Statuses = unit.Statuses.Select(s => new BattleSnapshot.Layer
                {
                    Source = s.SourceId, Remaining = s.RemainingTurns, Duration = s.Effect.Duration,
                    StatusId = s.Effect.StatusId, Amount = s.Effect.Amount, Slot = s.Effect.TargetIndex,
                    Modifiers = s.Effect.Modifiers
                }).ToArray()
            };
            if (unit.IsHero && !mask)
            {
                var initial = startingHeroes[unit.OwnerId];
                var entries = unit.Card.Abilities;
                bool advanced = unit.Definition.Rank != initial.Rank;
                if (entries.Count - (advanced ? 1 : 0) < initial.Abilities.Count)
                    body.StartingAbility = entries[0].EntryId;
                if (advanced)
                    body.Advancement = entries[entries.Count - 1].EntryId;
            }
            return instance;
        }

        internal void ApplySnapshot(BattleSnapshot state)
        {
            if (IsMirror && mirrorViewer != state.Viewer)
                throw new InvalidOperationException("同一联机镜像不能切换席位。");

            mirrorViewer = state.Viewer;
            CurrentPlayer = state.CurrentPlayer;
            OpeningPlayer = state.OpeningPlayer;
            TurnNumber = state.TurnNumber;
            ExecutionId = state.ExecutionId;
            WinnerId = state.WinnerId;
            IsFinished = state.IsFinished;
            mirrorScryPending = state.HasPendingScry;
            mirrorGoldTargets = state.PendingGoldTargets;
            mirrorGoldDamage = state.PendingGoldDamage;
            mirrorReplays = state.PendingReplays;
            mirrorHandChoices = state.HasHandChoices;
            DeckSeed = 0;
            scryRandom = null;
            pendingScry = null;
            pending.Clear();
            events.Clear();
            instances.Clear();
            for (int cell = 0; cell < BoardState.Size; cell++)
                Board.Set(cell, null);

            for (int owner = 0; owner < players.Length; owner++)
            {
                Board.SetReserve(owner, null);
                heroes[owner] = null;
                var seat = state.Players[owner];
                mirrorForecasts[owner] = (seat.GoldForecasts, seat.RevealedGoldForecasts);
                mirrorHarmForecasts[owner] = (seat.HarmForecasts, seat.RevealedHarmForecasts);
                players[owner].Restore(seat, owner, definitions);
                var material = materials[owner];
                material.Started = seat.MaterialsStarted;
                material.GoatCell = seat.GoatCell;
                material.RoseCell = seat.RoseCell;
                material.GoatTurns = seat.GoatTurns;
                material.RoseTurns = seat.RoseTurns;
                material.Choice = seat.AdvancingTo == null ? null : startingHeroes[owner].Advancement.Candidates
                    .Single(a => a.EntryId == seat.AdvancingTo);
            }

            foreach (var instance in state.Instances)
                RestoreInstance(instance);
            RestoreFires(state.Fires ?? Array.Empty<FireZone>());

            mirrorScry = null;
            if (state.Scry is { } reading)
            {
                var entry = GetCard(reading.SourceId).Card.Abilities.Single(a => a.EntryId == reading.EntryId);
                mirrorScry = new ScryChoice(reading.SourceId, entry,
                    reading.Cards.Select(id => new HandCard(0, CurrentPlayer, definitions[id], -1)).ToArray())
                {
                    GuessIndex = reading.GuessIndex, Correct = reading.Correct,
                    Revealed = reading.Revealed, RejectedIndex = reading.RejectedIndex, Protected = reading.Protected,
                    Cooldown = reading.Cooldown, DigestionDelta = reading.DigestionDelta
                };
            }
            if (state.LastResult != null)
            {
                foreach (var fact in state.LastResult.Events)
                {
                    var item = fact.Event;
                    if (fact.Revealed != null)
                        item.Overflow = fact.Revealed.Select(id => new HandCard(0, item.PlayerId, definitions[id], TurnNumber)).ToArray();
                    events.Add(item);
                }
            }
            LastResult = state.LastResult == null ? null : new ActionResult(state.LastResult.Reason,
                state.LastResult.BlockerCell, ExecutionId, Array.AsReadOnly(events.ToArray()));
        }

        private void RestoreInstance(BattleSnapshot.Instance entry)
        {
            int owner = entry.Owner;
            int id = instances.Count + 1;
            var body = entry.Unit;
            bool neutral = owner == UnitState.NeutralOwnerId && body is { Ingredient: true, Hero: false, OffBoard: false };
            if (!neutral && owner is not (0 or 1))
                throw new ArgumentException("无效的单位归属。", nameof(entry));
            var initial = neutral ? null : startingHeroes[owner];
            CardDefinition definition = body?.Hero == true ? initial :
                body?.Ingredient == true && !neutral ? initial.Advancement.Recipe.Goat : definitions[entry.CardId];
            var origin = entry.SourceHandId == 0 ? null : new HandCard(entry.SourceHandId, owner, definition, -1);
            CardState instance;
            if (body == null)
                instance = new CardState(id, owner, definition, origin);
            else
            {
                var unit = new UnitState(id, owner, (UnitDefinition)definition, body.Hero, origin, body.Ingredient);
                if (body.Hero)
                {
                    heroes[owner] = unit;
                    if (body.StartingAbility != null)
                        unit.ChooseStartingAbility(initial.Abilities.Single(a => a.EntryId == body.StartingAbility));
                    if (body.Advancement != null)
                        unit.Advance(initial.Advancement.Candidates.Single(a => a.EntryId == body.Advancement));
                }
                unit.Restore(body, neutral ? 0 : Player(owner).TurnsTaken);
                if (body.OffBoard)
                    Board.SetReserve(owner, unit);
                else if (body.Cell >= 0)
                    Board.Set(body.Cell, unit);
                instance = unit;
            }
            if (entry.Uses != null)
                foreach (var use in entry.Uses)
                {
                    instance.RestoreUses(use.EntryId, use.Count);
                    if (use.Cooldown > 0 && instance is UnitState actor)
                        actor.StartCooldown(use.EntryId, use.Cooldown);
                }
            instances.Add(instance);
        }
    }

    public partial class PlayerState
    {
        private static readonly CardDefinition FaceDown = new("__hidden", Array.Empty<AbilityDefinition>());

        internal void Restore(BattleSnapshot.Seat seat, int owner, Dictionary<string, CardDefinition> definitions)
        {
            damageBonuses.Clear();
            if (seat.DamageBonuses != null)
                foreach (var bonus in seat.DamageBonuses)
                    damageBonuses[bonus.EntryId] = bonus.Count;
            Gold = seat.Gold;
            Revelation = seat.Revelation;
            MaxGold = seat.MaxGold;
            TemporaryGold = seat.TemporaryGold;
            PendingGold = seat.PendingGold;
            Spirituality = seat.Spirituality;
            MaxSpirituality = seat.MaxSpirituality;
            TurnsTaken = seat.TurnsTaken;
            Fatigue = seat.Fatigue;
            mirrorHandLimit = seat.HandLimit;
            mirrorDeckCount = seat.DeckCount;
            mirrorDiscardCount = seat.DiscardCount;
            deck = null;
            discard.Clear();
            removed.Clear();
            counters.Clear();
            for (int index = 0; index < BattleRules.PredictionTypes.Count; index++)
                counters[BattleRules.PredictionTypes[index]] = seat.Counters[index];

            HandCard Show(BattleSnapshot.Copy copy) =>
                new(copy.Id, owner, definitions[copy.CardId], copy.DrawnTurn) { IsSealed = copy.Sealed };
            hand.Clear();
            if (seat.Hand != null)
            {
                hand.AddRange(seat.Hand.Select(Show));
                removed.AddRange(seat.Removed.Select(Show));
            }
            else
                for (int index = 0; index < seat.HandCount; index++)
                    hand.Add(new HandCard(0, owner, FaceDown, -1));
        }
    }
}

namespace Mysterious_Cards.Cards
{
    public partial class UnitState
    {
        // 镜像只用于读取与合法性预览。修正值取已结算总和，临时状态另存展示数据，避免重复叠加。
        internal void Restore(BattleSnapshot.Body body, int turnsTaken)
        {
            CurrentHealth = body.Health;
            CurrentArmor = body.Armor;
            HasShield = body.Shield;
            CrisisChance = body.CrisisChance;
            Digestion = body.Digestion;
            RestoreCharges(body.Charges);
            RestoreStealth(body.StealthTurns);
            // 旧快照缺少字段时沿用初始值。None 则是明确移除了天生关键词。
            Keywords = body.Keywords ?? Keywords;
            ConsecutiveFailures = body.Failures;
            AdvancingTurns = body.AdvancingTurns;
            IsOffBoard = body.OffBoard;
            ReturnCell = body.ReturnCell;
            IsDead = body.Dead;
            DropOwnerId = body.DropOwnerId;
            PendingPrediction = body.Prediction;
            hiddenPrediction = body.PredictionActive && !body.Prediction.HasValue;
            sleepingDream = body.Dreaming ? Card.Abilities.First(a => a.IsDream) : null;
            AdvanceCooldownClock(turnsTaken);
            Turn.KnivesUsed = body.KnivesUsed;
            Turn.Restore(body.Turn, body.Moves, body.Attacks, body.ScryUsed, body.ActionsSpent, body.ChargeUsed,
                body.StepsMoved, body.HasAttacked, body.MovedAfterAttack, body.Dance);
            CompletedActs = body.CompletedActs;
            TemporaryMovement = Math.Max(0, body.TemporaryMovement);
            Modifiers = body.Modifiers;
            foreach (var layer in body.Statuses)
                statuses.Add(new UnitStatus(layer.Source, new EffectDefinition(EffectType.AddStatus, layer.Amount,
                    layer.Slot, layer.Modifiers, layer.Duration, layer.StatusId), layer.Remaining));
        }
    }
}
