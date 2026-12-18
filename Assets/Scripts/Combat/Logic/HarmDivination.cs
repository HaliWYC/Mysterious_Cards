using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;

namespace Mysterious_Cards.Combat
{
    public partial class BattleRules
    {
        // 每次打出只登记一次。按角色实例而非位置判断，移动、进退场不会改变预言。
        private readonly List<(CardState source, UnitState[] allies, int armor, bool revealed)>[] harmForecasts =
            { new(), new() };
        private readonly int[] nextHeroMovement = new int[2];
        private readonly (int count, int revealed)[] mirrorHarmForecasts = new (int, int)[2];

        public (int count, int revealed) PendingHarmForecasts(int owner)
        {
            if (IsMirror)
                return mirrorHarmForecasts[owner];
            var readings = harmForecasts[owner];
            return (readings.Count, readings.Count(r => r.revealed));
        }

        internal bool PrivateForecast(BattleAction action) =>
            action?.Kind == ActionKind.Play && definitions[action.CardId].Abilities.FirstOrDefault()?.Effects[0].Type == EffectType.PredictHarm;

        private void ClearHarmForecasts()
        {
            foreach (var group in harmForecasts)
                group.Clear();
            Array.Clear(nextHeroMovement, 0, nextHeroMovement.Length);
        }

        // 接受正数伤害，或在对手回合末以空目标结清。对同一击的多张预言独立判断。
        private bool ResolveHarmForecasts(CardState source, UnitState target)
        {
            int owner = 1 - CurrentPlayer;
            if (target != null && (target.OwnerId != owner || target.IsIngredient || target.IsDying))
                return false;
            var readings = harmForecasts[owner];
            if (readings.Count == 0)
                return false;

            var reader = Hero(owner);
            bool prevented = false;
            foreach (var (spell, allies, armor, revealed) in readings)
            {
                if (target != null && Array.IndexOf(allies, target) >= 0)
                {
                    prevented = true;
                    int before = reader.Digestion, originalArmor = target.CurrentArmor;
                    reader.GainSeerDigestion(1);
                    target.ChangeArmor(armor);
                    int gain = target.CurrentArmor - originalArmor;
                    Log(BattleEventType.HarmCorrect, spell, target, reader.Digestion - before, gain, usedRevelation: revealed);
                    Log(BattleEventType.Armor, spell, target, gain);
                    CollectFulfillment(owner);
                    continue;
                }

                var recipient = source is UnitState attacker && attacker.OwnerId == CurrentPlayer &&
                    !attacker.IsIngredient && !attacker.IsDead && !attacker.IsDying ? attacker : Hero(CurrentPlayer);
                int movement = 0;
                if (!ProtectFailure(reader, spell))
                {
                    if (target == null)
                    {
                        nextHeroMovement[CurrentPlayer]++;
                        movement = 1;
                    }
                    else
                        movement = recipient.GrantTemporaryMovement(1);
                }
                Log(BattleEventType.HarmFailed, spell, recipient, movement,
                    entry: target == null ? "expired" : null, usedRevelation: revealed);
            }
            readings.Clear();
            return prevented;
        }
    }
}
