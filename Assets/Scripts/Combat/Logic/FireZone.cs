using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    // 一次施放对应一片火，按两方各自的回合计时。火焰没有单位身份，不占格或阻挡射线。
    public sealed class FireZone
    {
        public int Center { get; }
        public int Radius { get; }
        public int OwnerId { get; }
        public int Damage { get; }
        public int TurnsP1 { get; }
        public int TurnsP2 { get; }
        public int SourceId { get; }

        public FireZone(int center, int radius, int ownerId, int damage, int turnsP1, int turnsP2, int sourceId)
        {
            if (!BoardState.Contains(center) || radius < 0 || ownerId is not (0 or 1) || damage <= 0 ||
                turnsP1 < 0 || turnsP2 < 0 || turnsP1 == 0 && turnsP2 == 0 || sourceId <= 0)
                throw new ArgumentException("火焰的区域、归属、伤害、回合或来源无效。");
            Center = center;
            Radius = radius;
            OwnerId = ownerId;
            Damage = damage;
            TurnsP1 = turnsP1;
            TurnsP2 = turnsP2;
            SourceId = sourceId;
        }

        public bool Contains(int cell) => BoardState.Contains(cell) && BoardState.Distance(Center, cell) <= Radius;
        public int RemainingFor(int playerId) => playerId switch
        {
            0 => TurnsP1,
            1 => TurnsP2,
            _ => throw new ArgumentOutOfRangeException(nameof(playerId))
        };

        internal FireZone AfterStart(int playerId)
        {
            if (RemainingFor(playerId) == 0)
                return this;
            int p1 = TurnsP1 - (playerId == 0 ? 1 : 0);
            int p2 = TurnsP2 - (playerId == 1 ? 1 : 0);
            return p1 == 0 && p2 == 0 ? null : new FireZone(Center, Radius, OwnerId, Damage, p1, p2, SourceId);
        }
    }

    public partial class BattleRules
    {
        private readonly List<FireZone> fires = new();
        public IEnumerable<FireZone> Fires => fires;

        internal void RestoreFires(IEnumerable<FireZone> zones)
        {
            fires.Clear();
            fires.AddRange(zones);
        }

        // 场地是否有火与当前玩家还会受几次伤是两个问题。前者也可用于火焰跳跃选点。
        public bool IsBurning(int cell)
        {
            foreach (var fire in fires)
                if (fire.Contains(cell))
                    return true;
            return false;
        }

        public FireZone FireAt(int cell, int playerId) => StrongestFire(cell, playerId, false);

        // 同一格的地形对不同单位并不总是生效。无主生物在两个席位的回合都结算。
        public FireZone FireFor(UnitState unit, int playerId) =>
            FireFor(unit, Board.Position(unit), playerId);

        private FireZone FireFor(UnitState unit, int cell, int playerId) =>
            unit != null && (unit.IsNeutralCreature || unit.OwnerId == playerId)
                ? StrongestFire(cell, playerId, unit.IsPrivateIngredient) : null;

        private FireZone StrongestFire(int cell, int playerId, bool privateMaterial)
        {
            FireZone strongest = null;
            foreach (var fire in fires)
            {
                if (!fire.Contains(cell) || fire.RemainingFor(playerId) == 0 ||
                    privateMaterial && fire.OwnerId != playerId)
                    continue;
                if (strongest == null || fire.Damage > strongest.Damage ||
                    fire.Damage == strongest.Damage && fire.RemainingFor(playerId) > strongest.RemainingFor(playerId))
                    strongest = fire;
            }
            return strongest;
        }

        private bool BurnAtTurnStart(int playerId)
        {
            if (fires.Count == 0)
                return false;

            // 先逐格合并伤害，再判定护罩、危机感知和整批死亡。空格和被覆盖的弱火照常计时。
            bool goatBurned = false;
            for (int cell = 0; cell < BoardState.Size; cell++)
            {
                var unit = Board.At(cell);
                var fire = FireFor(unit, cell, playerId);
                if (fire == null)
                    continue;
                var source = GetCard(fire.SourceId);
                if (ResolveHarmForecasts(source, unit) || TryEvade(unit, source))
                {
                    NotifyBlockedHit(source, unit);
                    continue;
                }
                int health = unit.CurrentHealth;
                // 仍保留原施法牌作为伤害来源，火焰致死的掉落归本回合玩家。
                Damage(source, unit, fire.Damage, dropOwner: playerId);
                goatBurned |= unit.IsPrivateIngredient && unit.CurrentHealth < health;
            }
            for (int i = fires.Count - 1; i >= 0; i--)
            {
                var next = fires[i].AfterStart(playerId);
                if (next == null)
                    fires.RemoveAt(i);
                else
                    fires[i] = next;
            }
            CheckDeaths();
            return goatBurned;
        }
    }
}
