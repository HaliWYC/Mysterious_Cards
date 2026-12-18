using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using static AbilityTargetType;

internal static partial class CombatTests
{
    private static void RunSoloTests()
    {
        var dream = Active("dream", Owner, new EffectDefinition(EffectType.Dream, 2));
        var pendulum = Active("pendulum", Owner, new EffectDefinition(EffectType.Scry, 3));
        var step = new AdvancementDefinition(PathwayType.Fool, SequenceRank.Sequence8,
            new[] { Active("knife", Enemy, damage) }, recipe: new AdvancementRecipe());
        var hero = new UnitDefinition("hero", 30, 2, 0, 2, 1, 1, 3, new[] { dream, pendulum },
            cardAffiliation: new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool),
            digestionLimit: 2, digestionInterval: 1, advancement: step);
        var fool = new CardAffiliation(CardAffiliationType.Pathway, PathwayType.Fool);
        CardDefinition SeerSpell(string id, ResourceCost price, EffectType effect, int amount,
            RevelationEffect revelation = RevelationEffect.None) =>
            new(id, new[] { new AbilityDefinition("unseal", 1, AbilityTrigger.Unseal, new[] { Owner },
                new[] { new EffectDefinition(effect, amount) }, revelation: revelation) },
                baseCost: price, cardAffiliation: fool);
        var cards = new CardDefinition[]
        {
            new UnitDefinition("guard", 10, 4, 3, 1, 1, 1, 3, Array.Empty<AbilityDefinition>(), baseCost: new ResourceCost(2, 0), keywords: UnitKeyword.Vigil),
            new UnitDefinition("scout", 6, 3, 0, 1, 1, 1, 3, Array.Empty<AbilityDefinition>(), baseCost: new ResourceCost(1, 0)),
            new UnitDefinition("adept", 10, 2, 0, 1, 1, 1, 3, new[] { Active("heal", Ally, heal),
                Active("cleanse", Ally, cleanse), Active("mark", Enemy, mark) }, ActionType.Ranged, new ResourceCost(2, 0)),
            new("ward", new[] { Auto("ward", AbilityTrigger.Unseal, Ally, new(EffectType.Armor, 3)) }, baseCost: new(1, 0)),
            new("mend", new[] { Auto("heal", AbilityTrigger.Unseal, Ally, heal) }, baseCost: new(1, 0)),
            new("insight", new[] { Auto("draw", AbilityTrigger.Unseal, Owner, new(EffectType.Draw, 2)) }, baseCost: new(3, 0)),
            new("veil", new[] { Auto("shell", AbilityTrigger.Unseal, Ally, new(EffectType.Shield, 1)) }, baseCost: new(1, 0)),
            new UnitDefinition("mistwalker", 3, 5, 0, 1, 1, 1, 3, new[]
                { Auto("hide", AbilityTrigger.Unseal, Self, new(EffectType.Stealth, 0, duration: 2)) },
                baseCost: new(3, 0), canInfiltrate: true),
            new("conceal", new[] { Auto("hide", AbilityTrigger.Unseal, Ally, new(EffectType.Stealth, 0, duration: 1)) },
                baseCost: new(1, 0)),
            new("fireball", new[] { Auto("flame", AbilityTrigger.Unseal, Cell,
                new(EffectType.Fire, 2, duration: 2, radius: 1)) }, baseCost: new(2, 0))
        }.Concat(FulfillmentUnits()).Concat(new CardDefinition[]
        {
            SeerSpell("dowsing", new(1, 1), EffectType.Discover, 3, RevelationEffect.Draw),
            new UnitDefinition("dreamInterpreter", 5, 2, 0, 1, 1, 1, 3,
                new[] { Auto("protectDivination", AbilityTrigger.Passive, Self, new(EffectType.ProtectDivination, 0)) },
                ActionType.Ranged, new(3, 0), cardAffiliation: fool, creatureTypes: new[] { CreatureType.Human }),
            SeerSpell("goldDivination", new(0, 1), EffectType.PredictGold, 1, RevelationEffect.DivineGold),
            SeerSpell("citrinePendant", new(2, 0), EffectType.GainRevelation, 1),
            new CardDefinition("dangerOmen", new[] { new AbilityDefinition("unseal", 1, AbilityTrigger.Unseal,
                new[] { Ally }, new[] { new EffectDefinition(EffectType.PredictHarm, 4) },
                revelation: RevelationEffect.SecondAlly) }, baseCost: new(2, 0), cardAffiliation: fool, isDivination: true)
        }).ToArray();
        var deck = cards.SelectMany(card => Enumerable.Repeat(card.CardId, 2)).ToArray();
        // 教学使用实际牌序。另给部分模拟对局加入测试用魔法，覆盖多目标和指定施法者的策略。
        var extraSpells = new CardDefinition[]
        {
            new("pact", new[] { new AbilityDefinition("pact", 1, AbilityTrigger.Unseal, new[] { Enemy, Ally },
                new[] { damage, new EffectDefinition(EffectType.Armor, 2, 1) }) }, baseCost: new(1, 0)),
            new("channel", new[] { Auto("hit", AbilityTrigger.Unseal, Enemy, damage) },
                baseCost: new(1, 0), requiresCaster: true, spellRange: 4)
        };

        BattleRules Game(int seed, bool teaching = false, bool extra = false)
        {
            var b = new BattleRules(extra ? cards.Concat(extraSpells).ToArray() : cards, gold: 1, spirituality: 6);
            b.SpawnReserveHero(0, hero);
            b.SpawnReserveHero(1, hero);
            var ids = extra ? deck.Concat(new[] { "pact", "channel", "pact", "channel" }).ToArray() : deck;
            b.PrepareDecks(ids, ids, new DeckRules(4, 1, 10, true, 1, 10, 6, true, false), seed);
            Equal(true, b.BeginTurn(1, 1));
            b.OfferStartingAbilities();
            Equal(true, b.ChooseOpening(0, "dream"));
            Equal(true, b.ChooseOpening(1, teaching ? "pendulum" : "dream"));
            return b;
        }

        Test("固定牌序", "双方 36 张牌组均可复现手册中的六组测试起手", () =>
        {
            Equal(36, deck.Length);
            void Opening(int seed, params string[] expected)
            {
                var b = Game(seed);
                for (int owner = 0; owner < 2; owner++)
                    Equal(true, expected.ToHashSet().SetEquals(
                        b.Player(owner).Hand.Take(4).Select(copy => copy.Card.CardId)));
            }
            Opening(11397927, "scout", "fateReader", "clubReceptionist", "mysticEnthusiast");
            Opening(10512833, "scout", "mistwalker", "conceal", "fireball");
            Opening(20395294, "scout", "mistwalker", "conceal", "adept");
            Opening(14468934, "scout", "mend", "insight", "veil");
            Opening(24941322, "dowsing", "dreamInterpreter", "goldDivination", "citrinePendant");
            Opening(9388190, "dangerOmen", "citrinePendant", "scout", "adept");
        });

        Test("教学对局", "固定种子起手、同列陪练、移动、接敌、普攻及完成反馈", () =>
        {
            var battle = Game(SoloTutorial.DeckSeed, true);
            var guide = new SoloTutorial();
            void Observe(SoloTutorial.Goal goal)
            {
                guide.Observe(battle);
                Equal(goal, guide.Current);
            }
            void Opponent(ActionKind kind)
            {
                Equal(true, battle.BeginTurn(0, battle.TurnNumber + 1));
                guide.Observe(battle);
                var action = guide.Spar(battle);
                Equal(kind, action.Kind);
                Accept(battle, action);
                Equal(null, guide.Spar(battle));
                Equal(true, battle.BeginTurn(1, battle.TurnNumber + 1));
            }
            Observe(SoloTutorial.Goal.Deploy);
            Equal(true, guide.Deployable);
            var scout = battle.Player(1).Hand.First(copy => copy.Card.CardId == "scout");
            int start = Front(1) + 3;
            int middle = start - BoardState.Columns;
            Accept(battle, BattleAction.Play(1, "scout", start, scout.Id));
            Observe(SoloTutorial.Goal.Pass);
            Opponent(ActionKind.Play);
            Observe(SoloTutorial.Goal.Move);
            Accept(battle, BattleAction.Move(1, battle.Board.At(start).Id, battle.Board.FindPath(start, middle)));
            Observe(SoloTutorial.Goal.Approach);
            Opponent(ActionKind.Move);
            Observe(SoloTutorial.Goal.Strike);
            Accept(battle, battle.MeleeAt(battle.Board.At(middle), middle - 2 * BoardState.Columns));
            Observe(SoloTutorial.Goal.Finished);
        });

        Test("教学补救", "跳过首回合后陪练等待，英雄替代斥候也能完成引导", () =>
        {
            var battle = Game(SoloTutorial.DeckSeed, true);
            var guide = new SoloTutorial();
            Equal(true, battle.BeginTurn(0, 2));
            guide.Observe(battle);
            Equal(null, guide.Spar(battle));
            Equal(true, battle.BeginTurn(1, 3));
            guide.Observe(battle);
            Equal(SoloTutorial.Goal.Deploy, guide.Current);
            int start = BoardState.Index(6, 0);
            var student = battle.Hero(1);
            Accept(battle, BattleAction.Return(1, student.Id, start));
            for (int turn = 4; turn <= 6; turn += 2)
            {
                Equal(true, battle.BeginTurn(0, turn));
                guide.Observe(battle);
                Accept(battle, guide.Spar(battle));
                Equal(true, battle.BeginTurn(1, turn + 1));
                guide.Observe(battle);
                if (turn == 4)
                    Accept(battle, BattleAction.Move(1, student.Id, BoardState.Index(5, 0), BoardState.Index(4, 0)));
            }
            Equal(SoloTutorial.Goal.Strike, guide.Current);
            Accept(battle, battle.MeleeAt(student, BoardState.Index(2, 0)));
            guide.Observe(battle);
            Equal(true, guide.Complete);
        });

        Test("人机守望", "紧贴守卫前方的敌人时直接普攻该目标", () =>
        {
            var battle = new BattleRules(cards);
            battle.Spawn("scout", 1, BoardState.Index(5, 3));
            var adept = battle.Spawn("adept", 0, BoardState.Index(4, 4));
            battle.Spawn("guard", 0, BoardState.Index(3, 5));
            var ai = new SoloStrategy(battle, 1);
            Equal(true, battle.BeginTurn(1, 1));
            var strike = ai.Next();
            Equal(ActionKind.Melee, strike?.Kind);
            Equal(adept.Id, strike.Targets.Single());
            Accept(battle, strike);
        });

        Test("人机守望", "紧贴被保护的角色时绕行接近守卫，下一回合走近普攻", () =>
        {
            var battle = new BattleRules(cards);
            var scout = battle.Spawn("scout", 1, BoardState.Index(3, 3));
            var adept = battle.Spawn("adept", 0, BoardState.Index(4, 4));
            var guard = battle.Spawn("guard", 0, BoardState.Index(5, 5));
            var ai = new SoloStrategy(battle, 1);
            Equal(true, battle.BeginTurn(1, 1));
            Equal(FailureReason.Taunted, battle.Preview(BattleAction.Melee(1, scout.Id, adept.Id)).Reason);
            var move = ai.Next();
            Equal(ActionKind.Move, move?.Kind);
            Accept(battle, move);
            Equal(null, ai.Next());
            Equal(true, battle.BeginTurn(0, 2));
            Equal(true, battle.BeginTurn(1, 3));
            var strike = ai.Next();
            Equal(ActionKind.Melee, strike?.Kind);
            Equal(guard.Id, strike.Targets.Single());
            Accept(battle, strike);
        });

        Test("人机对局", "多种洗牌下双方电脑只提交合法动作，包含主动技能、多选、施法、晋升，最终能结束", () =>
        {
            var kinds = new HashSet<ActionKind>();
            var spells = new HashSet<string>();
            bool cast = false;
            for (int seed = 0; seed < 12; seed++)
            {
                var battle = Game(seed, extra: seed % 2 != 0);
                var ai = new[] { new SoloStrategy(battle, 0), new SoloStrategy(battle, 1) };
                for (int t = 0; t < 80 && !battle.IsFinished; t++)
                {
                    Equal(null, ai[1 - battle.CurrentPlayer].Next());
                    for (int i = 0; ; i++)
                    {
                        var action = ai[battle.CurrentPlayer].Next();
                        if (action == null)
                            break;
                        Equal(true, i < 48);
                        Equal(true, battle.Preview(action).Success);
                        Equal(true, battle.Execute(action).Success);
                        if (battle.ScryFor(battle.CurrentPlayer) is { IsDiscovery: true } discovery)
                            Equal(true, battle.GuessScry(battle.CurrentPlayer, SoloStrategy.DiscoverIndex(discovery)));
                        kinds.Add(action.Kind);
                        if (action.Kind == ActionKind.Play)
                            spells.Add(action.CardId);
                        cast |= action.Kind == ActionKind.Activate && action.EntryId != "dream";
                    }
                    if (!battle.IsFinished)
                        Equal(true, battle.BeginTurn(1 - battle.CurrentPlayer, battle.TurnNumber + 1));
                }
                Equal(true, battle.IsFinished);
            }
            foreach (var kind in new[] { ActionKind.Play, ActionKind.Melee, ActionKind.Move,
                ActionKind.Activate, ActionKind.Return, ActionKind.SeekMaterials, ActionKind.Advance })
                Equal(true, kinds.Contains(kind));
            Equal(true, cast);
            Equal(true, spells.Contains("pact") && spells.Contains("channel"));
            Equal(true, spells.Contains("mistwalker") && spells.Contains("conceal"));
            Equal(true, spells.Contains("fireball"));
        });
    }
}
