using System;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunKnifeTests()
    {
        var skill = new AbilityDefinition("cardThrow", 3, AbilityTrigger.Activate, new[] { Self },
            new[] { new EffectDefinition(EffectType.ConjureKnives, 0) }, new ResourceCost(0, 1), 4);
        var clown = Unit("hero", abilities: new[] { skill });
        CardDefinition Token(string id, int amount) => new(id, new[]
        {
            Auto("unseal", AbilityTrigger.Unseal, Enemy, new OnceDamageEffectDefinition(amount))
        }, requiresCaster: true, spellRange: 4, isToken: true, isKnife: true, evanescent: true, sequence: 8);
        CardDefinition Exact(string id, EffectType reward) => new(id, new[]
        {
            new AbilityDefinition("unseal",1, AbilityTrigger.Unseal, new[] { Enemy },
                new EffectDefinition[] { new OnceDamageEffectDefinition(1), new EffectDefinition(reward, 1) })
        }, isKnife: true);
        var cards = new CardDefinition[] { Token("lightKnife",1), Token("heavyKnife",2),
            Exact("encore",EffectType.PreciseReturn), Exact("sharp",EffectType.PreciseDraw),
            Unit("foe"), new UnitDefinition("one",1,0,0,1,1,1,1,Array.Empty<AbilityDefinition>()),
            new UnitDefinition("two",2,0,0,1,1,1,1,Array.Empty<AbilityDefinition>()) };
        BattleRules Game(int limit = 10)
        {
            var b = new BattleRules(cards);
            b.SpawnHero(0,clown,0);
            b.Spawn("foe",1,3);
            b.Spawn("one",1,8);
            b.Spawn("two",1,14);
            b.Spawn("foe",0,21);
            string[] deck = { "encore", "sharp", "foe" };
            b.PrepareDecks(deck,deck,new DeckRules(2,0,limit,false,0,10,10,false),34);
            Equal(true,b.BeginTurn(0,1));
            return b;
        }
        BattleAction Throw(BattleRules b, string name, int cell, int caster = 0)
        {
            var hand = b.Player(0).Hand.First(c => c.Card.CardId == name);
            var a = BattleAction.Play(0,name,handId:hand.Id);
            a.SourceId = caster;
            a.Targets = new[] { b.Board.At(cell).Id };
            return a;
        }
        var conjure = BattleAction.Activate(0,1,"cardThrow");
        Test("飞刀", "独立行动、发射位置、视图与消逝", () =>
        {
            var b=Game();
            var p=b.Player(0);
            var mirror=new BattleRules(cards);
            mirror.SpawnHero(0,clown,0);
            BattleSnapshot.Capture(b,0).Apply(mirror,0);
            Equal(10,mirror.Player(0).HandLimit);
            Equal(true,mirror.Preview(conjure).Success);
            Accept(b,conjure);
            Equal((9,2,4,1),(p.Spirituality,b.Hero(0).AttacksLeft,p.Hand.Count,p.DeckCount));
            Equal("lightKnife",p.Hand[2].Card.CardId);
            Equal("heavyKnife",p.Hand[3].Card.CardId);
            Equal(4,p.Hand.Select(c=>c.Id).Distinct().Count());
            Reject(b,conjure,FailureReason.AlreadyActed);
            BattleSnapshot.Capture(b,0).Apply(mirror,0);
            Equal(false,mirror.Preview(conjure).Success);
            Reject(b,Throw(b,"heavyKnife",3,5),FailureReason.NoCaster);
            Accept(b,Throw(b,"heavyKnife",3,1));
            Equal(8,b.Board.At(3).CurrentHealth);
            Equal(true,b.ExpireTurn());
            Equal(2,p.Hand.Count);
            Equal("lightKnife",p.Removed.Single().Card.CardId);
            BattleSnapshot.Capture(b,0).Apply(mirror,0);
            var vanished = mirror.LastResult.Events.Single(e => e.Kind == BattleEventType.Vanished);
            Equal((0,"lightKnife"),(vanished.PlayerId, vanished.Overflow.Single().Card.CardId));
            Equal(true,b.BeginTurn(0,3));
            Accept(b,conjure);
            Equal(true,b.BeginTurn(1,4));
            Equal(3,p.Removed.Count);
        });
        Test("飞刀上限","手牌剩一空位保留轻刀，满手禁止发动",() =>
        {
            var b=Game(3);
            Accept(b,conjure);
            Equal("heavyKnife",b.Player(0).Removed.Single().Card.CardId);
            Reject(Game(2),conjure,FailureReason.FullHand);
        });
        Test("永不谢幕","精准回收原副本，继承同名成长且不影响对手",() =>
        {
            var b=Game();
            var p=b.Player(0);
            var id=p.Hand[0].Id;
            Accept(b,Throw(b,"encore",8));
            Equal(id,p.Hand.Last().Id);
            Accept(b,Throw(b,"encore",14));
            Equal((2,0,0),(p.DamageBonus("encore"),p.DiscardCount,b.Player(1).DamageBonus("encore")));
            var mirror=Game();
            BattleSnapshot.Capture(b,0).Apply(mirror,0);
            Equal(2,mirror.Player(0).DamageBonus("encore"));
            Accept(b,Throw(b,"encore",3));
            Equal((7,1,1,2),(b.Board.At(3).CurrentHealth,p.Hand.Count,p.DiscardCount,p.DamageBonus("encore")));
        });
        Test("磨利纸牌","仅精准击杀时抽牌",() =>
        {
            var b=Game();
            Accept(b,Throw(b,"sharp",8));
            Equal("foe",b.Player(0).Hand.Last().Card.CardId);
            b=Game();
            Accept(b,Throw(b,"sharp",14));
            Equal(1,b.Player(0).Hand.Count);
        });
    }
}
