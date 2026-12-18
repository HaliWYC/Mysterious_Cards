using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunHarmDivinationTests()
    {
        var omen = new CardDefinition("dangerOmen", new[]
        {
            new AbilityDefinition("unseal", 1, AbilityTrigger.Unseal, new[] { Ally },
                new[] { new EffectDefinition(EffectType.PredictHarm, 4) }, revelation: RevelationEffect.SecondAlly)
        }, baseCost: new(2, 0), isDivination: true);
        var dream = Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2));
        UnitDefinition Seer(bool crisis) => new("seer", 30, 2, 0, 2, 1, 1, 3,
            crisis ? new[] { dream, Auto("sense", AbilityTrigger.Passive, Self, new EffectDefinition(EffectType.CrisisSense, 100)) }
                : new[] { dream },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool), digestionInterval: 100);
        var cards = new CardDefinition[]
        {
            omen, Unit("ally", moves: 1), Unit("foe", moves: 1, abilities: new[] { Active("strike", Enemy, damage, mark) }),
            Unit("reader", abilities: new[] { Auto("reward", AbilityTrigger.Fulfillment, Self, new EffectDefinition(EffectType.Armor, 2)) }),
            Unit("protector", abilities: new[] { Auto("guard", AbilityTrigger.Passive, Self, new EffectDefinition(EffectType.ProtectDivination, 0)) }),
            new CardDefinition("spell", new[] { Auto("bolt", AbilityTrigger.Unseal, Enemy, damage) }),
            new CardDefinition("zero", new[] { Auto("zero", AbilityTrigger.Unseal, Enemy, new EffectDefinition(EffectType.Damage, 0)) }),
            new CardDefinition("all", new[] { Auto("all", AbilityTrigger.Unseal, AllEnemies, damage) })
        };
        BattleRules Start(bool alone = false, bool crisis = false, string support = null)
        {
            var b = new BattleRules(cards);
            if (alone)
                b.SpawnReserveHero(0, Seer(crisis));
            else
            {
                b.SpawnHero(0, Seer(crisis), 16);
                b.Spawn("ally", 0, 17);
            }
            if (support != null)
                b.Spawn(support, 0, 4);
            b.SpawnHero(1, Seer(false), 46);
            b.Spawn("foe", 1, 24);
            Equal(true, b.BeginTurn(0, 1));
            return b;
        }
        void Next(BattleRules b) => Equal(true, b.BeginTurn(1 - b.CurrentPlayer, b.TurnNumber + 1));
        BattleAction Spell(BattleRules b, string id, params int[] cells)
        {
            var a = BattleAction.Play(b.CurrentPlayer, id);
            a.Targets = cells.Select(i => b.Board.TargetAt(i).Id).ToArray();
            a.TargetCells = cells;
            return a;
        }

        Test("危机占卜", "第二目标先受击，免伤不破罩，反击、消化、应验各一次", () =>
        {
            var b = Start(support: "reader");
            var target = b.Board.At(17);
            target.GrantShield();
            var a = Spell(b, "dangerOmen", 16, 17);
            Reject(b, a, FailureReason.InvalidTarget);
            a.UseRevelation = true;
            Reject(b, a, FailureReason.NotEnoughRevelation);
            b.Player(0).GainRevelation(1);
            foreach (int second in new[] { 16, 24 })
            {
                var bad = Spell(b, "dangerOmen", 16, second);
                bad.UseRevelation = true;
                Reject(b, bad);
            }
            var missing = Spell(b, "dangerOmen", 16);
            missing.UseRevelation = true;
            Reject(b, missing, FailureReason.MissingTarget);
            var start = Accept(b, a);
            Equal(true, start.Events.All(e => e.TargetId == 0 && e.Cell == -1));
            Equal((8, 0), (b.Player(0).Gold, b.Player(0).Revelation));
            Next(b);
            var feed = new DivinationNotices();
            feed.Sync(b);
            Equal((1, 1), (feed.Harm(1).Count, feed.Harm(1).Revealed));
            var result = Accept(b, Hit(b, 24, 17));
            feed.Sync(b);
            feed.Record(result.Events);
            Equal(true, feed.Harm(1) == null && feed.Current.Hit && feed.Current.Name == "dangerOmen");
            Equal((1, 4, 1), (feed.ResultCount, feed.Current.Armor, feed.Current.Fact.Amount));
            Equal((10, 4, true, 2), (target.CurrentHealth, target.CurrentArmor, target.HasShield, b.Board.At(4).CurrentArmor));
            Equal((8, 1, 0), (b.Board.At(24).CurrentHealth, b.Hero(0).Digestion, b.Board.At(24).TemporaryMovement));
            Accept(b, Hit(b, 24, 17));
            Equal((false, 4, 1), (target.HasShield, target.CurrentArmor, b.Hero(0).Digestion));
        });

        Test("危机占卜", "只有场外英雄时启示照付，两个入口不能重复指定", () =>
        {
            var b = Start(alone: true);
            int first = BoardState.Reserve(0, 1);
            b.Player(0).GainRevelation(1);
            var a = Spell(b, "dangerOmen", first, first + 2);
            a.UseRevelation = true;
            Reject(b, a, FailureReason.InvalidTarget);
            a = Spell(b, "dangerOmen", first);
            a.UseRevelation = true;
            Accept(b, a);
            Equal((0, (1, 1)), (b.Player(0).Revelation, b.PendingHarmForecasts(0)));
            Next(b);
            Accept(b, Spell(b, "spell", first + 1));
            Equal((30, 4), (b.Hero(0).CurrentHealth, b.Hero(0).CurrentArmor));
        });

        Test("危机占卜", "只看下个敌方回合，预言跟随实例，零伤不消耗，命中优先于危机感知", () =>
        {
            var b = Start(crisis: true);
            Accept(b, Spell(b, "dangerOmen", 16));
            Accept(b, BattleAction.Move(0, b.Hero(0).Id, 9));
            Accept(b, Hit(b, 17, 24));
            Equal((1, 0), b.PendingHarmForecasts(0));
            Next(b);
            Accept(b, Spell(b, "zero", 17));
            Equal((1, 0), b.PendingHarmForecasts(0));
            var result = Accept(b, Spell(b, "spell", 9));
            Equal(false, result.Events.Any(e => e.Kind == BattleEventType.Evaded));
            Equal((30, 4, 0), (b.Hero(0).CurrentHealth, b.Hero(0).CurrentArmor, b.Hero(0).ScryCooldown("sense")));
            Accept(b, Spell(b, "spell", 9));
            Equal(2, b.Hero(0).ScryCooldown("sense"));
        });

        Test("危机占卜", "同次范围伤害只判断首个角色，多张牌独立结算，法术猜错给对方英雄", () =>
        {
            var b = Start();
            Accept(b, Spell(b, "dangerOmen", 17));
            Accept(b, Spell(b, "dangerOmen", 16));
            Next(b);
            var result = Accept(b, Spell(b, "all"));
            Equal(2, result.Events.Count(e => e.IsDivinationResult));
            Equal((30, 4, 7), (b.Hero(0).CurrentHealth, b.Hero(0).CurrentArmor, b.Board.At(17).CurrentHealth));
            Equal((1, 1), (b.Hero(1).TemporaryMovement, b.Hero(0).Digestion));
            Next(b);
            Equal(0, b.Hero(1).TemporaryMovement);
        });

        Test("危机占卜", "启示两人均猜错只罚一次，已移动的攻击者只能额外走一格", () =>
        {
            var b = Start(support: "reader");
            b.Player(0).GainRevelation(1);
            var a = Spell(b, "dangerOmen", 4, 16);
            a.UseRevelation = true;
            Accept(b, a);
            Next(b);
            var foe = b.Board.At(24);
            Accept(b, BattleAction.Move(1, foe.Id, 25));
            var failed = Accept(b, Hit(b, 25, 17)).Events.Single(e => e.IsDivinationResult);
            Equal((BattleEventType.HarmFailed, foe.Id, 1, true), (failed.Kind, failed.TargetId, failed.Amount, failed.UsedRevelation));
            Equal((1, 1, 0), (foe.MovesLeft, foe.MovementRange, b.Hero(0).Digestion));
            Reject(b, BattleAction.Move(1, foe.Id, 24, 23), FailureReason.OutOfRange);
            Accept(b, BattleAction.Move(1, foe.Id, 24));
            Equal(0, foe.MovesLeft);
        });

        Test("危机占卜", "能力伤害可触发，命中只防伤害，未命中给施放能力的单位", () =>
        {
            foreach (bool hit in new[] { true, false })
            {
                var b = Start();
                Accept(b, Spell(b, "dangerOmen", hit ? 17 : 16));
                Next(b);
                Accept(b, Cast(b, 24, "strike", 17));
                var ally = b.Board.At(17);
                Equal((hit ? 10 : 7, hit ? 4 : 0, 1), (ally.CurrentHealth, ally.CurrentArmor, ally.Statuses.Count));
                Equal((hit ? 0 : 1, 0), (b.Board.At(24).TemporaryMovement, b.Hero(1).TemporaryMovement));
            }
        });

        Test("危机占卜", "无人受伤在换手判负，敌方英雄到下个己方回合才获得临时移动力，解梦人可免除惩罚", () =>
        {
            foreach (bool protect in new[] { false, true })
            {
                var b = Start(support: protect ? "protector" : null);
                Accept(b, Spell(b, "dangerOmen", 16));
                Next(b);
                Equal(true, b.ExpireTurn());
                var result = b.LastResult.Events.Single(e => e.IsDivinationResult);
                Equal((BattleEventType.HarmFailed, "expired", protect ? 0 : 1), (result.Kind, result.EntryId, result.Amount));
                Equal(0, b.Hero(1).TemporaryMovement);
                Next(b);
                Equal(protect ? 0 : 1, b.Hero(1).TemporaryMovement);
                Next(b);
                Next(b);
                Equal(0, b.Hero(1).TemporaryMovement);
            }
        });

        Test("危机占卜", "梦境反制直接移除预言，不登记也不到期结算", () =>
        {
            var b = Start();
            Next(b);
            Accept(b, BattleAction.Dream(1, b.Hero(1).Id, "dream", CardType.Event));
            Next(b);
            var result = Accept(b, Spell(b, "dangerOmen", 16));
            Equal(true, result.Events.Any(e => e.Kind == BattleEventType.Countered));
            Equal((0, 0), b.PendingHarmForecasts(0));
        });
    }
}
