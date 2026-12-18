using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    // 配方为只读数据。两位英雄可以引用同一份配方，场上材料、刷新计时和选择各自独立。
    public sealed class AdvancementRecipe
    {
        public const string GoatCardId = "hornacisGoat";
        public const string RoseCardId = "humanFaceRose";
        public int GoatHealth => Goat.BaseMaxHealth;
        public int RefreshTurns { get; }
        public int Duration { get; }
        internal UnitDefinition Goat { get; }

        public AdvancementRecipe(int goatHealth = 5, int refreshTurns = 5, int duration = 2)
        {
            if (refreshTurns <= 0 || duration <= 0)
                throw new ArgumentException("材料刷新间隔和晋升时长须为正数。");

            Goat = new UnitDefinition(GoatCardId, goatHealth, 0, 0, 0, 0, 0, 0, Array.Empty<AbilityDefinition>());
            RefreshTurns = refreshTurns;
            Duration = duration;
        }
    }

    public sealed class AdvancementState
    {
        public bool Started { get; internal set; }
        public int GoatCell { get; internal set; } = -1;
        public int RoseCell { get; internal set; } = -1;
        public int GoatTurns { get; internal set; }
        public int RoseTurns { get; internal set; }
        public bool HasCrystal => Started && GoatCell < 0;
        public bool HasRose => Started && RoseCell < 0;
        public bool Complete => HasCrystal && HasRose;
        internal AbilityDefinition Choice { get; set; }
    }

    public partial class BattleRules
    {
        private readonly AdvancementState[] materials = { new(), new() };
        private readonly Random[] materialRandom = new Random[2];

        public AdvancementState Materials(int owner) => materials[owner];

        // 花朵独立于 Board.At，允许跨越、站人及透射。它只占用材料的刷新位置。
        public int RoseOwnerAt(int cell)
        {
            if (!BoardState.Contains(cell))
                return -1;
            for (int owner = 0; owner < materials.Length; owner++)
                if (materials[owner].RoseCell == cell)
                    return owner;
            return -1;
        }

        private IEnumerable<int> FreeMaterialCells()
        {
            const int first = BoardState.HomeRows * BoardState.Columns;
            for (int cell = first; cell < BoardState.Size - first; cell++)
                if (Board.At(cell) == null && RoseOwnerAt(cell) < 0)
                    yield return cell;
        }

        // 预览不推进随机流。每方独立播种，不干扰洗牌或占卜。
        private int PickMaterialCell(int owner)
        {
            var cells = FreeMaterialCells().ToArray();
            if (cells.Length == 0)
                return -1;
            materialRandom[owner] ??= new Random(DeckSeed ^ (owner == 0 ? 0x18c42fc1 : 0x7ccba145));
            return cells[materialRandom[owner].Next(cells.Length)];
        }

        private FailureReason CheckAdvancement(BattleAction action, UnitState hero,
            out AbilityDefinition choice, out UnitState[] targets, out int blocker)
        {
            choice = null;
            targets = null;
            blocker = -1;
            var step = hero.Definition.Advancement;
            if (hero != Hero(CurrentPlayer) || step == null || action.Cell != -1 || action.HandId != 0 ||
                action.CardId != null || action.Path is { Length: > 0 } || action.Targets is { Length: > 0 })
                return FailureReason.InvalidTarget;
            if (!hero.DigestionComplete)
                return FailureReason.NotDigested;
            var state = Materials(CurrentPlayer);
            if (action.Kind == ActionKind.SeekMaterials)
            {
                if (step.Recipe == null || action.EntryId != null)
                    return FailureReason.InvalidTarget;
                if (state.Started)
                    return FailureReason.MaterialsStarted;
                if (FreeMaterialCells().Take(2).Count() < 2)
                    return FailureReason.NoMaterialSpace;
                return Player(CurrentPlayer).Check(step.Cost);
            }

            if (step.Recipe != null && !state.Complete)
                return FailureReason.MissingMaterials;
            choice = step.Candidates.FirstOrDefault(a => a.EntryId == action.EntryId);
            if (choice == null)
                return FailureReason.UnknownAbility;
            var payment = step.Recipe == null ? Player(CurrentPlayer).Check(step.Cost) : FailureReason.None;
            if (payment != FailureReason.None || choice.Trigger != AbilityTrigger.Advance)
                return payment;
            return ResolveTargets(hero, choice, Array.Empty<int>(), out targets, out blocker);
        }

        private void SeekMaterials(UnitState hero)
        {
            int owner = hero.OwnerId;
            var step = hero.Definition.Advancement;
            var state = Materials(owner);
            Player(owner).Pay(step.Cost);
            state.Started = true;
            state.GoatTurns = state.RoseTurns = step.Recipe.RefreshTurns;
            state.GoatCell = PickMaterialCell(owner);
            var goat = SpawnGoat(owner, state.GoatCell, step.Recipe);
            state.RoseCell = PickMaterialCell(owner);
            Log(BattleEventType.MaterialsSought, hero, goat, gold: step.Cost.Gold, cell: state.RoseCell);
        }

        private UnitState SpawnGoat(int owner, int cell, AdvancementRecipe recipe) =>
            Enter(recipe.Goat, owner, cell, isIngredient: true);

        private void PickRose(UnitState unit, int[] path)
        {
            var state = Materials(unit.OwnerId);
            int cell = state.RoseCell;
            if (cell < 0 || Array.IndexOf(path, cell) < 0)
                return;
            state.RoseCell = -1;
            state.RoseTurns = 0;
            Log(BattleEventType.RoseCollected, unit, cell: cell);
        }

        private void TakeCrystal(UnitState goat, int cell)
        {
            var state = Materials(goat.OwnerId);
            state.GoatCell = -1;
            state.GoatTurns = 0;
            Log(BattleEventType.CrystalCollected, goat, cell: cell);
        }

        // 只在成功进入所属方新回合时推进一次。没有可换的新格时保留原物，下回合再试。
        private void TickAdvancement(UnitState hero, bool goatBurned)
        {
            int owner = hero.OwnerId;
            var state = Materials(owner);
            if (!state.Started)
                return;
            if (hero.AdvancingTurns > 0)
            {
                if (--hero.AdvancingTurns == 0)
                {
                    var choice = state.Choice;
                    state.Choice = null;
                    CompleteAdvancement(hero, choice);
                }
                return;
            }
            if (state.Complete)
                return;

            var recipe = hero.Definition.Advancement.Recipe;
            // 本次回合开始刚受到火焰伤害时，保留重置后的完整刷新周期。
            if (!goatBurned && state.GoatCell >= 0 && --state.GoatTurns == 0)
            {
                int cell = PickMaterialCell(owner);
                if (cell < 0)
                    state.GoatTurns = 1;
                else
                {
                    // 刷新不算击杀，旧实例失效，不发结晶也不触发遗响。
                    Board.At(state.GoatCell).IsDead = true;
                    Board.Set(state.GoatCell, null);
                    state.GoatCell = cell;
                    state.GoatTurns = recipe.RefreshTurns;
                    Log(BattleEventType.GoatRefreshed, hero, SpawnGoat(owner, cell, recipe), cell: cell);
                }
            }
            if (state.RoseCell >= 0 && --state.RoseTurns == 0)
            {
                int cell = PickMaterialCell(owner);
                if (cell < 0)
                    state.RoseTurns = 1;
                else
                {
                    state.RoseCell = cell;
                    state.RoseTurns = recipe.RefreshTurns;
                    Log(BattleEventType.RoseRefreshed, hero, cell: cell);
                }
            }
        }

        private void StartAdvancement(UnitState hero, AbilityDefinition choice)
        {
            var step = hero.Definition.Advancement;
            if (step.Recipe == null)
            {
                Player(hero.OwnerId).Pay(step.Cost);
                CompleteAdvancement(hero, choice);
                return;
            }

            Materials(hero.OwnerId).Choice = choice;
            hero.AdvancingTurns = step.Recipe.Duration;
            Log(BattleEventType.AdvancementStarted, hero, amount: hero.AdvancingTurns, entry: choice.EntryId);
        }

        private void CompleteAdvancement(UnitState hero, AbilityDefinition choice)
        {
            var step = hero.Definition.Advancement;
            hero.Advance(choice);
            var player = Player(hero.OwnerId);
            player.ResetFatigue();
            if (step.Rank == SequenceRank.Sequence8 && HasDecks)
            {
                player.AddPromotionCards(hero.OwnerId, clownDecks[hero.OwnerId], scryRandom[hero.OwnerId]);
                clownDecks[hero.OwnerId] = null;
            }
            player.IncreaseSpiritualityLimit(step.SpiritBonus);
            Log(BattleEventType.Advanced, hero, amount: (int)step.Rank, entry: choice.EntryId,
                gold: step.Recipe == null ? step.Cost.Gold : 0, spirituality: step.SpiritBonus);
            if (choice.Trigger == AbilityTrigger.Advance)
                CollectAdvancementPassive(hero, choice);
        }

        private void CollectAdvancementPassive(UnitState hero, AbilityDefinition choice)
        {
            ResolveTargets(hero, choice, Array.Empty<int>(), out var targets, out _);
            pending.Enqueue((hero, choice, targets, null));
        }

        // EnemyCharacter 只选单位与英雄。仅 Enemy 的伤害槽可额外选取有击杀权的材料生物。
        internal static bool MatchesSlot(UnitState unit, int owner, AbilityDefinition ability, int slot)
        {
            if (!unit.Turn.MovedAfterAttack &&
                ability.Effects.Any(effect => effect.TargetIndex == slot && effect.Type == EffectType.RetreatStealth))
                return false;
            var type = ability.Targets[slot];
            if (unit.IsIngredient)
                return type == AbilityTargetType.Enemy && unit.IsAttackTargetFor(owner) &&
                    ability.Effects.Any(e => e.TargetIndex == slot && e.Type == EffectType.Damage && e.Amount > 0);
            return type switch
            {
                AbilityTargetType.Ally => unit.OwnerId == owner,
                AbilityTargetType.Enemy or AbilityTargetType.EnemyCharacter => unit.IsAttackTargetFor(owner),
                _ => false
            };
        }
    }
}
