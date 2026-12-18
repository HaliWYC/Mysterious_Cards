using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        private static bool EnemyHit(CardState source, UnitState target) =>
            !target.IsIngredient && source != null && source.OwnerId != target.OwnerId &&
            source is not UnitState { IsIngredient: true };

        private void RewardAct(int owner, ClownAct act, UnitState actor)
        {
            var hero = Hero(owner);
            if (hero == null || hero.IsDead)
                return;
            int gain = hero.CompleteAct(act);
            if (gain > 0)
                Log(BattleEventType.ClownAct, hero, actor, gain, entry: act.ToString());
        }

        // 有惊无险只认普攻与反击。替身演员也能从法术、能力和地形被完全挡下中受益。
        private void NotifyBlockedHit(CardState source, UnitState target, bool attack = false)
        {
            if (!EnemyHit(source, target))
                return;
            if (attack)
                RewardAct(target.OwnerId, ClownAct.Safe, target);
            if (target.IsHero)
                OnBlockedHit(target);
        }

        // 仅在提交移动后记录同一角色的两个落点。中途路过、切换进退场和场外入口都不算。
        private void CheckDanceMove(UnitState actor, int from, int to)
        {
            int owner = actor.OwnerId;
            if (Hero(owner)?.IsClown != true)
                return;

            int Neighbors(int center)
            {
                int count = 0;
                foreach (int cell in BoardState.Area(center, 1))
                    if (Board.At(cell) is { IsIngredient: false } enemy && enemy.OwnerId != owner)
                        count++;
                return count;
            }

            int nearby = Neighbors(to);
            if (actor.Turn.Dance == DanceStep.Attacked && nearby == 0)
            {
                actor.Turn.Dance = DanceStep.None;
                RewardAct(owner, ClownAct.Dance, actor);
            }
            else if (nearby >= 2 && Neighbors(from) == 0)
                actor.Turn.Dance = DanceStep.Entered;
            else if (actor.Turn.Dance == DanceStep.Entered)
                actor.Turn.Dance = DanceStep.None;
        }
    }
}
