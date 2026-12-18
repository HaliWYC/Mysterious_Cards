using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunStealthTests()
    {
        EffectDefinition Stealth(int turns) => new(EffectType.Stealth, 0, duration: turns);
        CardDefinition Spell(string id, AbilityTargetType slot, EffectDefinition effect) =>
            new(id, new[] { Auto(id, AbilityTrigger.Unseal, slot, effect) });
        BattleAction Target(CardDefinition spell, UnitState unit, int player = 0)
        {
            var play = BattleAction.Play(player, spell.CardId);
            play.Targets = new[] { unit.Id };
            return play;
        }
        var conceal = Spell("conceal", Ally, Stealth(1));
        var permanent = Spell("permanent", Ally, Stealth(0));
        var pawn = Unit("pawn");
        var mage = Ranged();

        Test("渗透-1", "两方近战可部署至双方前排，远程可部署至双方后排，普通单位仍受原排限制", () =>
        {
            foreach (int owner in new[] { 0, 1 })
            foreach (var type in new[] { ActionType.Melee, ActionType.Ranged })
            {
                var walker = new UnitDefinition("walker", 4, 3, 0, 1, 1, 1, 3,
                    new[] { Auto("hide", AbilityTrigger.Unseal, Self, Stealth(2)) }, type,
                    baseCost: new ResourceCost(3, 0), canInfiltrate: true);
                var ordinary = type == ActionType.Melee ? pawn : mage;
                var b = new BattleRules(new[] { walker, ordinary }, gold: 3);
                int home = type == ActionType.Melee ? Front(owner) : BoardState.Index(BoardState.BackRow(owner), 0);
                int away = BoardState.Index(6 - home / BoardState.Columns, 3);
                var enemy = b.Spawn(ordinary.CardId, 1 - owner, away - 1);
                Equal(true, b.BeginTurn(owner, 1));
                for (int row = 0; row < BoardState.Rows; row++)
                {
                    int cell = BoardState.Index(row, 3);
                    var play = BattleAction.Play(owner, walker.CardId, cell);
                    if (cell == home + 3 || cell == away)
                        Equal(true, b.Preview(play).Success);
                    else
                        Reject(b, play, FailureReason.WrongRow);
                }
                Reject(b, BattleAction.Play(owner, ordinary.CardId, away), FailureReason.WrongRow);
                Reject(b, BattleAction.Play(owner, walker.CardId, away - 1), FailureReason.Occupied);
                var result = Accept(b, BattleAction.Play(owner, walker.CardId, away));
                var actor = b.Board.At(away);
                Equal((0, owner, true, 2), (b.Player(owner).Gold, actor.OwnerId, actor.IsSleeping, actor.StealthTurns));
                Equal(actor.Id, result.Events.Single(e => e.Kind == BattleEventType.Stealth).TargetId);
                Reject(b, BattleAction.Move(owner, actor.Id, away + 1), FailureReason.Sleeping);
                Equal(true, b.BeginTurn(1 - owner, 2));
                Reject(b, BattleAction.Move(1 - owner, actor.Id, away + 1), FailureReason.WrongOwner);
                Reject(b, BattleAction.Move(1 - owner, enemy.Id, away), FailureReason.Occupied);
                Reject(b, BattleAction.Play(1 - owner, ordinary.CardId, away), FailureReason.Occupied);
                Equal(2, actor.StealthTurns);
                Equal(true, b.BeginTurn(owner, 3));
                Accept(b, BattleAction.Move(owner, actor.Id, away + 1));
                Equal((actor, 1), (b.Board.At(away + 1), actor.StealthTurns));
                Equal(true, b.BeginTurn(1 - owner, 4) && b.BeginTurn(owner, 5));
                Equal(false, actor.IsStealthed);
                Equal(actor.Id, b.LastResult.Events.Single(e => e.Kind == BattleEventType.Revealed).TargetId);
            }
        });

        Test("渗透-2", "人机在己方前排已满时可渗透，消耗己方容量，帷幕只选可受益的友军", () =>
        {
            var walker = new UnitDefinition("walker", 4, 3, 0, 1, 1, 1, 3,
                new[] { Auto("hide", AbilityTrigger.Unseal, Self, Stealth(2)) }, canInfiltrate: true);
            var b = new BattleRules(new[] { walker, conceal, pawn }, capacity: 8);
            var deck = new[] { "walker", "walker", "conceal" };
            b.PrepareDecks(deck, deck, new DeckRules(3, 0, 10, false, 1, 10, 10, false), 1);
            for (int col = 0; col < BoardState.Columns; col++)
                b.Spawn(pawn.CardId, 0, Front(0) + col);
            Equal(true, b.BeginTurn(0, 1));
            var ai = new SoloStrategy(b, 0);
            var play = ai.Next();
            Equal(("walker", Front(1) + 3), (play.CardId, play.Cell));
            Accept(b, play);
            Reject(b, BattleAction.Play(0, "walker", Front(1), b.Player(0).Hand[0].Id), FailureReason.Capacity);
            var spell = ai.Next();
            Equal("conceal", spell.CardId);
            var ally = b.GetUnit(spell.Targets.Single());
            Equal((0, false), (ally.OwnerId, ally.IsStealthed));
            Accept(b, spell);
            Equal(1, ally.StealthTurns);
        });

        Test("隐匿-1", "敌方普攻、走近普攻、单体能力及法术无法选取，隐匿单位仍阻挡敌方射线", () =>
        {
            var shot = Spell("shot", Enemy, damage);
            var b = new BattleRules(new[] { pawn, mage, permanent, shot });
            var hidden = b.Spawn(pawn.CardId, 0, 23);
            b.Spawn(pawn.CardId, 0, 24);
            var caster = b.Spawn(mage.CardId, 1, 21);
            b.Spawn(pawn.CardId, 1, 16);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(permanent, hidden));
            Equal(true, b.BeginTurn(1, 2));
            Reject(b, Hit(b, 16, 23), FailureReason.Stealthed);
            Reject(b, BattleAction.Approach(1, caster.Id, hidden.Id, 22), FailureReason.Stealthed);
            Equal(0, b.Board.FindApproachPath(21, 23).Length);
            Reject(b, Cast(b, 21, "mark", 23), FailureReason.Stealthed);
            Reject(b, Target(shot, hidden, 1), FailureReason.Stealthed);
            var through = Cast(b, 21, "hit", 24);
            Equal(23, b.Preview(through).BlockerCell);
            Reject(b, through, FailureReason.Blocked);
            Equal(FailureReason.Blocked, b.PreviewAbility(caster, caster.Card.Abilities.First(a => a.EntryId == "hit")));
        });

        Test("隐匿-2", "群伤命中隐匿单位与场外英雄，各结算一次，挨打不显形", () =>
        {
            var wave = Spell("wave", AllEnemies, damage);
            var b = new BattleRules(new[] { pawn, permanent, wave });
            var hero = b.SpawnReserveHero(0, Unit("hero"));
            var hidden = b.Spawn(pawn.CardId, 0, 23);
            var visible = b.Spawn(pawn.CardId, 0, 24);
            var friendly = b.Spawn(pawn.CardId, 1, 25);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(permanent, hidden));
            Accept(b, AtCells(Target(permanent, hero), BoardState.Reserve(0, 0)));
            Equal(true, b.BeginTurn(1, 2));
            Equal(true, wave.IsAutomaticEvent);
            var result = Accept(b, BattleAction.Play(1, wave.CardId));
            Equal(3, result.Events.Count(e => e.Kind == BattleEventType.Damage));
            Equal((7, 7, 7, 10), (hero.CurrentHealth, hidden.CurrentHealth, visible.CurrentHealth, friendly.CurrentHealth));
            Equal((-1, -1), (hero.StealthTurns, hidden.StealthTurns));
        });

        Test("隐匿-3", "友方可指定，重复施加保留更长时限，永久隐匿不被缩短", () =>
        {
            var longVeil = Spell("long", Ally, Stealth(3));
            var b = new BattleRules(new[] { pawn, mage, conceal, longVeil, permanent });
            var ally = b.Spawn(pawn.CardId, 0, 22);
            b.Spawn(mage.CardId, 0, 21);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(conceal, ally));
            Accept(b, Target(longVeil, ally));
            Accept(b, Target(conceal, ally));
            Accept(b, Cast(b, 21, "heal", 22));
            Equal(3, ally.StealthTurns);
            Accept(b, Target(permanent, ally));
            Accept(b, Target(longVeil, ally));
            Equal(true, b.BeginTurn(1, 2) && b.BeginTurn(0, 3));
            Equal((-1, true, false), (ally.StealthTurns, ally.IsHiddenFrom(1), ally.IsHiddenFrom(0)));
        });

        Test("隐匿-4", "守望在隐匿期间暂停，所属方下个回合到期即恢复", () =>
        {
            var guard = new UnitDefinition("guard", 10, 4, 3, 1, 1, 1, 3, Array.Empty<AbilityDefinition>(), keywords: UnitKeyword.Vigil);
            var b = new BattleRules(new[] { guard, pawn, conceal });
            var protector = b.Spawn(guard.CardId, 0, 24);
            b.Spawn(pawn.CardId, 0, 23);
            b.Spawn(pawn.CardId, 1, 22);
            Equal(true, b.BeginTurn(0, 1));
            Equal(24, b.Board.TauntProtector(23));
            Accept(b, Target(conceal, protector));
            Equal(-1, b.Board.TauntProtector(23));
            Equal(true, b.BeginTurn(1, 2));
            Equal(true, b.Preview(Hit(b, 22, 23)).Success);
            Equal(true, b.BeginTurn(0, 3));
            Equal(24, b.Board.TauntProtector(23));
            Equal(true, b.BeginTurn(1, 4));
            Reject(b, Hit(b, 22, 23), FailureReason.Taunted);
        });

        Test("隐匿-5", "普攻和主动能力成功发动时显形，预览及无效操作保留隐匿", () =>
        {
            var b = new BattleRules(new[] { pawn, mage, permanent });
            var source = b.Spawn(mage.CardId, 0, 21);
            b.Spawn(pawn.CardId, 1, 23);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(permanent, source));
            Reject(b, Hit(b, 21, 23), FailureReason.OutOfRange);
            var attack = b.MeleeAt(source, 23);
            Equal(true, b.Preview(attack).Success && source.IsStealthed);
            var result = Accept(b, attack);
            Equal(false, source.IsStealthed);
            Equal(source.Id, result.Events.Single(e => e.Kind == BattleEventType.Revealed).SourceId);
            Accept(b, Target(permanent, source));
            Reject(b, Cast(b, 22, "heal", 23), FailureReason.NeedAlly);
            Accept(b, Cast(b, 22, "mark", 23));
            Equal(false, source.IsStealthed);
        });

        Test("隐匿-6", "指定施法者时被反制不破隐，成功施放后显形", () =>
        {
            var spell = new CardDefinition("channel", new[] { Auto("hit", AbilityTrigger.Unseal, Enemy, damage) },
                requiresCaster: true, spellRange: 3);
            var b = new BattleRules(new[] { pawn, spell, permanent });
            var caster = b.Spawn(pawn.CardId, 0, 21);
            var enemy = b.Spawn(pawn.CardId, 1, 23);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(permanent, caster));
            b.Player(0).AddCounter(CardType.Event);
            var play = FromCaster(spell, caster, enemy);
            Equal(true, Accept(b, play).Events.Any(e => e.Kind == BattleEventType.Countered));
            Equal((true, 10), (caster.IsStealthed, enemy.CurrentHealth));
            Accept(b, play);
            Equal((false, 7), (caster.IsStealthed, enemy.CurrentHealth));
        });

        Test("隐匿-7", "共鸣和场外英雄的梦境占卜也会显形，不消耗普攻", () =>
        {
            var pulse = new AbilityDefinition("pulse", 3, AbilityTrigger.Activate, new[] { Enemy },
                new[] { damage }, chargeCost: 1);
            var scout = new UnitDefinition("scout", 6, 3, 0, 1, 1, 1, 3, new[] { pulse },
                chargeRules: new[] { new ChargeRule(ChargeTrigger.CardPlayed) });
            var dream = Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2));
            var b = new BattleRules(new[] { pawn, scout, permanent });
            var hero = b.SpawnReserveHero(0, Unit("seer", abilities: new[] { dream }));
            var actor = b.Spawn(scout.CardId, 0, 21);
            b.Spawn(pawn.CardId, 1, 23);
            Equal(true, b.BeginTurn(0, 1));
            Accept(b, Target(permanent, actor));
            Accept(b, Cast(b, 21, "pulse", 23));
            Equal((false, 1, 0), (actor.IsStealthed, actor.AttacksLeft, actor.Charges));
            Accept(b, AtCells(Target(permanent, hero), BoardState.Reserve(0, 0)));
            Accept(b, BattleAction.Dream(0, hero.Id, "dream", CardType.Unit));
            Equal((false, true, 0), (hero.IsStealthed, hero.IsDreaming, hero.Turn.AttacksUsed));
        });
    }
}
