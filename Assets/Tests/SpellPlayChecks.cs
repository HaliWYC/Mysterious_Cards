#if COMBAT_CHECKS
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

public partial class CombatPlayChecks
{
    // 从另一个槽位直接移入也应重新计时，同名牌按手牌副本区分。
    private IEnumerable CheckHandTooltip(int index, string screenshot = null)
    {
        var ui = transition.UI;
        var hand = manager.Hand.ToArray();
        var copy = hand[index];
        int revision = manager.Revision;
        int execution = manager.Battle.ExecutionId;
        foreach (var step in Point(ButtonPoint(Hud.samples[index])))
            yield return step;

        var frame = new WaitForEndOfFrame();
        double start = Time.unscaledTimeAsDouble;
        bool delayed = true;
        while (Time.unscaledTimeAsDouble - start < CombatUI.TooltipDelay * 0.8f)
        {
            delayed &= ui.HandHover == index && ui.TooltipHand == null && ui.TooltipUnit == null &&
                !Hud.commands.gameObject.activeInHierarchy && !Hud.targeting.gameObject.activeInHierarchy;
            yield return frame;
        }
        Require(delayed, $"hand slot {index + 1} starts a fresh hover delay without opening either side panel");
        while (Time.unscaledTimeAsDouble - start < CombatUI.TooltipDelay + 0.05f)
            yield return frame;

        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var screen = new Rect(Vector2.zero, new Vector2(Screen.width, Screen.height) / scale)
            { center = new Vector2(720, 450) };
        var slot = HandFan.Slot(screen, index, hand.Length, false, ui.HandLift);
        var box = ui.TooltipBounds;
        Require(ui.TooltipHand == copy && ui.TooltipUnit == null && box.width > 0 && box.height > 0 &&
            box.xMin >= screen.xMin && box.xMax <= screen.xMax && box.yMin >= screen.yMin &&
            box.yMax <= slot.yMin && box.xMin <= slot.center.x && box.xMax >= slot.center.x &&
            !Hud.commands.gameObject.activeInHierarchy && !Hud.targeting.gameObject.activeInHierarchy &&
            manager.Hand.SequenceEqual(hand) && manager.Revision == revision && manager.Battle.ExecutionId == execution,
            $"delayed hand tooltip for {copy.Card.CardId} #{copy.Id} fits above slot {index + 1}/{hand.Length} and is read-only");
        if (screenshot != null)
            Screenshot(screenshot);
    }

    private void RequirePlayRecord(int count, string cardId, UnitState caster, params UnitState[] targets)
    {
        var log = manager.Journal;
        var last = log.Count == 0 ? null : log[log.Count - 1];
        Require(log.Count == count && last.Fact.Kind == BattleEventType.Played &&
            last.Fact.PlayerId == manager.Battle.CurrentPlayer && last.Turn == manager.Battle.TurnNumber &&
            last.Source.Card.CardId == cardId && last.Caster == caster && last.Targets.SequenceEqual(targets),
            $"journal entry {count} records {cardId} once with the acting side, caster and targets in slot order");
    }

    // 只在验收局创建三种施法方式。复用庇护的费用和启封模板，保留对应的中英文文案。
    private static void AddSpellFixtures(CombatSetup_SO setup, List<CardData_SO> fixtures)
    {
        var ward = setup.cards.Single(c => c.CardId == "ward");
        var armor = setup.cards.Single(c => c.CardId == "guard").CardAbilities
            .Single(a => a.EntryId == "unseal").Effects.Single();
        var damage = FixtureDamage(setup);

        CardData_SO Add(string id, AbilityTargetType target, CardEffectEntry effect)
        {
            var card = Instantiate(ward);
            fixtures.Add(card);
            JsonUtility.FromJsonOverwrite("{\"cardId\":\"" + id + "\"}", card);
            card.CardName.TableEntryReference = "test." + id;
            card.Description.TableEntryReference = "test." + id + ".desc";
            var entry = card.CardAbilities.Single();
            entry.Description.TableEntryReference = card.Description.TableEntryReference;
            ((List<AbilityTargetType>)entry.Targets)[0] = target;
            ((List<CardEffectEntry>)entry.Effects)[0] = effect;
            return card;
        }

        Add("aegis", AbilityTargetType.FirstAlly, armor);
        var channel = Add("channel", AbilityTargetType.Enemy, damage);
        JsonUtility.FromJsonOverwrite("{\"requiresCaster\":true,\"spellRange\":4}", channel);
        var pact = Add("pact", AbilityTargetType.Enemy, damage).CardAbilities.Single();
        ((List<AbilityTargetType>)pact.Targets).Add(AbilityTargetType.Ally);
        ((List<CardEffectEntry>)pact.Effects).Add(SecondTarget(armor));
        setup.cards = setup.cards.Concat(fixtures).ToArray();
    }

    private static void DealSpells(CombatSetup_SO setup, params string[] order)
    {
        setup.p1Deck.entries = order.Select(id => new DeckData_SO.Entry
            { card = setup.cards.Single(c => c.CardId == id), count = 1 }).ToArray();
    }

    private IEnumerable CheckSpellFixtures(CombatSetup_SO original)
    {
        var scene = transition.Current;
        var previous = scene.setup;
        var setup = Instantiate(original);
        setup.randomFirstPlayer = false;
        setup.firstPlayer = 1;
        setup.p1Hero.entryIds = setup.p2Hero.entryIds = new[] { "pendulum" };
        setup.shuffle = false;
        var deck = ScriptableObject.CreateInstance<DeckData_SO>();
        setup.p1Deck = setup.p2Deck = deck;
        var fixtures = new List<CardData_SO>();
        var frame = new WaitForEndOfFrame();
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        try
        {
            AddSpellFixtures(setup, fixtures);
            DealSpells(setup, "aegis", "channel", "pact", "scout", "ward", "ward");
            scene.setup = setup;
            manager.StartMatch(scene);
            yield return frame;
            var game = manager.Battle;
            var p1 = game.Player(0);
            var p2 = game.Player(1);
            int source = BoardState.Index(5, 3);
            int foe = BoardState.Index(1, 3);
            int crown = BoardState.Reserve(0, 3);
            string[] opening = { "aegis", "channel", "pact", "scout" };
            Require(p1.DeckCount == 2 && p2.DeckCount == 1 &&
                new[] { p1, p2 }.All(p => p.Hand.Take(4).Select(c => c.Card.CardId).SequenceEqual(opening)),
                "both fixture hands include automatic, caster and two-target spells plus a scout");
            Require(!HandButton("channel").button.IsInteractable() && HandButton("pact").button.IsInteractable() &&
                HandButton("aegis").button.IsInteractable(), "Conduit needs a caster, other spells can use reserve heroes");
            Screenshot("SpellOpening");
            foreach (var step in CheckHandTooltip(System.Array.IndexOf(Hud.samples, HandButton("pact")), "HandTooltipSpell"))
                yield return step;
            foreach (var step in Point(CellPoint(source)))
                yield return step;
            Require(transition.UI.TooltipHand == null && FanRetracted(), "leaving the hand immediately closes its tooltip");
            Press(Hud.language);
            yield return frame;
            Require(HandMatches() && HandButton("channel").title.text.Contains("Conduit") &&
                HandButton("aegis").title.text.Contains("Starveil") && HandButton("pact").title.text.Contains("Twin Pact"),
                "three event cards have localized English hand entries");
            Screenshot("SpellOpeningEn");
            foreach (var step in CheckHandTooltip(System.Array.IndexOf(Hud.samples, HandButton("channel")), "HandTooltipSpellEn"))
                yield return step;
            Press(Hud.language);
            yield return frame;
            Require(transition.UI.TooltipHand == null, "changing language clears the previous spell tooltip");

            foreach (int cell in new[] { source, foe })
            {
                foreach (var step in DragHandTo(HandButton("scout"), cell))
                    yield return step;
                foreach (var step in Point(CellPoint(cell)))
                    yield return step;
                Require(game.Board.At(cell).IsSleeping && !HandButton("channel").button.IsInteractable(),
                    "the new scout cannot cast on its deployment turn");
                Press(Hud.endTurn);
                yield return frame;
            }

            var caster = game.Board.At(source);
            var enemy = game.Board.At(foe);
            var scoutView = scene.unitRoot.GetComponentsInChildren<UnitView>().Single(u => u.State == caster);
            Require(caster.CurrentArmor == 0 && StatsMatch(scoutView),
                "the scout starts with attack and health visible and no armor icon or number");
            Require(p2.Gold == 2 && game.TurnNumber == 3 && HandButton("channel").button.IsInteractable(),
                "both scouts are four squares apart and the active one can cast on its next turn");
            foreach (var step in DragHandTo(HandButton("channel"), source))
                yield return step;
            Require(manager.SelectingCaster && manager.Legal.SetEquals(new[] { source }),
                "Conduit highlights only the ready allied scout");
            CheckCardFrames("pick a Conduit caster", source, casting: true);
            Screenshot("SpellSource");
            foreach (var step in Point(CellPoint(source)))
                yield return step;
            foreach (var step in Point(CellPoint(foe)))
                yield return step;
            Require(manager.SpellCaster == caster && manager.View.AimValid && manager.Legal.SetEquals(new[] { foe }) &&
                p2.Gold == 2 && enemy.CurrentHealth == 6, "Conduit previews range four without spending the hand copy");
            Require(manager.Journal.Count == 2 && manager.Journal[0].Source == caster && manager.Journal[1].Source == enemy,
                "only the two deployments appear in the journal while Conduit is still targeting");
            CheckCardFrames("aim Conduit from the chosen scout", foe, casting: true);
            Screenshot("SpellCaster");
            foreach (var step in Click(CellPoint(foe)))
                yield return step;
            Require(DeploymentClosed() && caster.MovesLeft == 1 && caster.AttacksLeft == 1 && !caster.Turn.HasActed &&
                enemy.CurrentHealth == 3 && p2.Gold == 1 && p2.Spirituality == 6 && p2.DiscardCount == 1,
                "Conduit deals three damage and leaves the caster ready");
            RequirePlayRecord(3, "channel", caster, enemy);
            Screenshot("SpellHit");

            foreach (var step in DragHandTo(HandButton("pact"), crown))
                yield return step;
            Require(manager.Legal.Count == 8 && manager.Legal.Contains(foe) && manager.Legal.Contains(crown) &&
                !manager.Legal.Contains(source), "Twin Pact can start on any enemy including the hero behind a scout");
            CheckCardFrames("reserve target does not focus a battlefield unit", casting: true);
            Screenshot("SpellEnemy");
            foreach (var step in Point(CellPoint(crown)))
                yield return step;
            foreach (var step in Point(CellPoint(source)))
                yield return step;
            Require(manager.TargetCells.Single() == crown && manager.Legal.Contains(source) && !manager.Legal.Contains(foe) &&
                game.Hero(0).CurrentHealth == 30 && p2.Gold == 1 && p2.DiscardCount == 1 && caster.CurrentArmor == 0,
                "first slot keeps the enemy column, then only allies are eligible, no cost yet");
            Require(!Hud.commands.gameObject.activeInHierarchy && Hud.targeting.gameObject.activeInHierarchy &&
                transition.UI.TooltipHand == null && Hud.instruction.text.Contains(transition.UI.Text("test.ally")) &&
                !Hud.detail.text.Contains(transition.UI.Text("test.pact")),
                "Twin Pact asks for an ally without reopening the card details");
            Screenshot("SpellTargets");
            Press(Hud.language);
            yield return frame;
            Require(manager.TargetCells.Single() == crown && !Hud.commands.gameObject.activeInHierarchy &&
                Hud.instruction.text.Contains(transition.UI.Text("test.ally")) && Hud.instruction.text.Contains("2 / 2"),
                "changing language preserves the first target and the second spell instruction");
            Require(manager.Journal.Count == 3, "no partial Twin Pact record after choosing one target and switching language");
            Screenshot("SpellTargetsEn");
            Press(Hud.language);
            yield return frame;
            foreach (var step in Click(CellPoint(source)))
                yield return step;
            var effects = game.LastResult.Events.Where(e => e.Kind == BattleEventType.Damage || e.Kind == BattleEventType.Armor).ToArray();
            Require(DeploymentClosed() && effects.Length == 2 && effects[0].TargetId == game.Hero(0).Id &&
                effects[1].TargetId == caster.Id && game.Hero(0).CurrentHealth == 27 && caster.CurrentArmor == 2 &&
                p2.Gold == 0 && p2.DiscardCount == 2 && p2.Hand.Count == 3 && p2.Spirituality == 6,
                "Twin Pact deals three to the opposing hero then adds two armor to the scout with a single payment");
            Require(scoutView.State == caster && StatsMatch(scoutView),
                "gaining two armor reveals the shield and its number together on the same scout");
            RequirePlayRecord(4, "pact", null, game.Hero(0), caster);
            Screenshot("SpellPactResult");
            foreach (var step in CaptureFeedback("FXPact", (CombatCue.Damage, game.Hero(0)), (CombatCue.Armor, caster)))
                yield return step;

            Press(Hud.endTurn);
            yield return frame;
            foreach (var step in DragHandTo(HandButton("aegis"), source))
                yield return step;
            Require(manager.AutomaticEvent && manager.Legal.Count == BoardState.Size && game.Hero(0).CurrentArmor == 0,
                "Starveil accepts the whole battlefield, regardless of the unit underneath");
            Require(!Hud.commands.gameObject.activeInHierarchy && Hud.targeting.gameObject.activeInHierarchy &&
                transition.UI.TooltipHand == null && game.FirstAlly(0) == game.Hero(0),
                "Starveil keeps its automatic recipient and shows only the drop instruction");
            CheckCardFrames("automatic event has no individual targets");
            Screenshot("SpellArea");
            foreach (var step in Point(CellPoint(source)))
                yield return step;
            Require(DeploymentClosed() && game.Hero(0).CurrentArmor == 2 && enemy.CurrentArmor == 0 &&
                caster.CurrentArmor == 2 && p1.DiscardCount == 1 && p1.Gold == 1 && p1.Spirituality == 6,
                "Starveil adds two armor to the first living ally, the reserve hero, for one gold");
            RequirePlayRecord(5, "aegis", null, game.Hero(0));
            Screenshot("SpellAreaResult");

            // 由另一方的同名牌反向施放，验证先扣护甲再扣生命。
            foreach (var step in DragHandTo(HandButton("channel"), foe))
                yield return step;
            foreach (var step in Point(CellPoint(foe)))
                yield return step;
            foreach (var step in Click(CellPoint(source)))
                yield return step;
            Require(DeploymentClosed() && caster.CurrentArmor == 0 && caster.CurrentHealth == 5 &&
                p1.Gold == 0 && p1.DiscardCount == 2 && enemy.AttacksLeft == 1 && enemy.MovesLeft == 1,
                "P1 Conduit uses armor before health and also preserves all actions");
            Require(scoutView.State == caster && StatsMatch(scoutView),
                "losing all armor hides both shield and number while attack and updated health remain visible");
            RequirePlayRecord(6, "channel", enemy, caster);
            Screenshot("SpellReturnHit");
            Require(manager.View.Overlay.FeedbackNumbers(caster.Id).SequenceEqual(new[] { "-2", "-1" }),
                "shield absorption and lost health each have one numeric popup");
            foreach (var step in CaptureFeedback("FXBlock", (CombatCue.Block, caster), (CombatCue.Damage, caster)))
                yield return step;
            foreach (var step in Point(CellPoint(BoardState.Index(3, 3))))
                yield return step;
            var revision = manager.Revision;
            Require(transition.UI.JournalHover == -1, "idle journal displays icons alone");
            Screenshot("JournalIcons");
            foreach (var step in Point(JournalPoint(0)))
                yield return step;
            Require(transition.UI.JournalHover == 0 && manager.Revision == revision && manager.Journal.Count == 6,
                "hovering a played spell is read-only");
            Screenshot("JournalSpell");
            foreach (var step in Point(JournalPoint(2)))
                yield return step;
            Require(transition.UI.JournalHover == 2 && manager.Journal[3].Targets.Length == 2,
                "multiple targets remain in the hovered spell record");
            Screenshot("JournalTargets");
            foreach (var step in CheckConduitBlocker(setup))
                yield return step;
            foreach (var step in CheckSupportSpells(setup))
                yield return step;
        }
        finally
        {
            RemoveMouse();
            scene.setup = previous;
            foreach (var card in fixtures)
                Destroy(card);
            Destroy(deck);
            Destroy(setup);
        }
    }

    // 保留验收手牌，单独布置两条射线。
    private IEnumerable CheckConduitBlocker(CombatSetup_SO setup)
    {
        var scout = setup.cards.Single(c => c.CardId == "scout");
        CombatSetup_SO.Placement Place(int row, int column, int ownerId) =>
            new() { row = row, column = column, ownerId = ownerId, card = scout };
        setup.usePlacement = true;
        setup.placement = new[] { Place(5, 3, 1), Place(3, 3, 0), Place(1, 3, 0), Place(5, 4, 1), Place(5, 6, 0) };
        manager.StartMatch(transition.Current);
        yield return new WaitForEndOfFrame();

        int source = BoardState.Index(5, 3);
        int blocked = BoardState.Index(1, 3);
        int front = BoardState.Index(3, 3);
        int side = BoardState.Index(5, 6);
        foreach (var step in DragHandTo(HandButton("channel"), source))
            yield return step;
        foreach (var step in Point(CellPoint(source)))
            yield return step;
        foreach (var step in Point(CellPoint(blocked)))
            yield return step;
        Require(manager.View.AimVisible && !manager.View.AimValid && manager.Legal.Contains(front) &&
            manager.Legal.Contains(side) && manager.Preview(blocked, out _, out int blocker) == FailureReason.Blocked &&
            blocker == front, "Conduit can hit the first enemy but cannot pass through it");
        CheckCardFrames("front blocker remains eligible while the enemy behind it is dimmed", casting: true);
        Screenshot("SpellBlocked");
        foreach (var step in Click(CellPoint(blocked)))
            yield return step;
        Require(manager.Hand.Count == 5 && manager.Battle.Player(1).Gold == 1 && manager.Battle.ExecutionId == 0,
            "illegal Conduit target keeps the same caster, hand and gold");
        Require(manager.Journal.Count == 0, "a new match clears the journal and a blocked cast adds no record");
        foreach (var step in Click(CellPoint(side), "SpellThroughAlly"))
            yield return step;
        Require(DeploymentClosed() && manager.Battle.Board.At(side).CurrentHealth == 3 && manager.Hand.Count == 4 &&
            manager.Battle.Player(1).Gold == 0, "Conduit can pass through an ally and charges once");
    }

    // 从空场开局。两位斥候隔四格，让同一施法者连续两次命中同一目标。
    private IEnumerable CheckSupportSpells(CombatSetup_SO setup)
    {
        setup.usePlacement = false;
        DealSpells(setup, "scout", "veil", "veil", "channel", "channel", "insight", "mend", "ward", "ward", "ward");
        manager.StartMatch(transition.Current);
        var frame = new WaitForEndOfFrame();
        yield return frame;
        var game = manager.Battle;
        var p2 = game.Player(1);
        int ally = BoardState.Index(5, 3);
        int foe = BoardState.Index(1, 3);
        int crown = BoardState.Reserve(1, 3);
        foreach (int cell in new[] { ally, foe })
        {
            foreach (var step in DragHandTo(HandButton("scout"), cell))
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            Press(Hud.endTurn);
            yield return frame;
        }

        var scout = game.Board.At(ally);
        var caster = game.Board.At(foe);
        var hero = game.Hero(1);
        foreach (var step in CheckHandTooltip(System.Array.IndexOf(Hud.samples, HandButton("veil")), "MistVeilHand"))
            yield return step;
        foreach (int cell in new[] { ally, crown })
        {
            foreach (var step in DragHandTo(HandButton("veil"), cell))
                yield return step;
            Require(manager.Legal.Contains(ally) && manager.Legal.Contains(crown) && !manager.Legal.Contains(foe),
                "Mist Shield accepts allied units and the reserve hero, never the opposing scout");
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            Require(DeploymentClosed() && game.Board.TargetAt(cell).HasShield, "Mist Shield resolves on release");
            RequirePlayRecord(cell == ally ? 3 : 4, "veil", null, game.Board.TargetAt(cell));
        }
        manager.View.ClearFeedback();
        yield return frame;
        var view = transition.Current.unitRoot.GetComponentsInChildren<UnitView>().Single(u => u.State == scout);
        var shield = view.GetComponentsInChildren<UnityEngine.UI.RawImage>().Single(i => i.name == "Shield");
        Require(p2.Gold == 0 && scout.HasShield && hero.HasShield && shield.isActiveAndEnabled &&
            shield.material == setup.shieldMaterial && shield.color.a > 0 && !shield.raycastTarget && StatsMatch(view),
            "both one-gold shields persist after feedback, with a visible non-interactive overlay and no armor icon");
        var team = view.transform.Find("Card Surface/Team").GetComponent<RectTransform>();
        var outer = shield.rectTransform.rect;
        Require(shield.rectTransform.localPosition == team.localPosition &&
            outer.width - team.rect.width == 6 && outer.height - team.rect.height == 6 &&
            shield.uvRect.xMin < 0 && shield.uvRect.xMax > 1 && shield.uvRect.yMin < 0 && shield.uvRect.yMax > 1,
            "the rectangular barrier extends three local units past each edge of the team frame");
        Screenshot("MistShield");
        foreach (var step in CheckTooltip(ally, "MistShieldTooltip"))
            yield return step;

        Press(Hud.endTurn);
        yield return frame;
        for (int hit = 1; hit <= 2; hit++)
        {
            foreach (var step in DragHandTo(HandButton("channel"), foe))
                yield return step;
            foreach (var step in Point(CellPoint(foe)))
                yield return step;
            foreach (var step in Click(CellPoint(ally)))
                yield return step;
            var kind = hit == 1 ? BattleEventType.ShieldBroken : BattleEventType.Damage;
            Require(DeploymentClosed() && hero.HasShield && !scout.HasShield && !shield.isActiveAndEnabled &&
                scout.CurrentHealth == (hit == 1 ? 6 : 3) && game.LastResult.Events.Any(e =>
                    e.Kind == kind && e.TargetId == scout.Id && e.Amount == 3),
                $"Conduit hit {hit} resolves as {kind} on the scout alone");
            RequirePlayRecord(4 + hit, "channel", caster, scout);
        }

        Press(Hud.endTurn);
        yield return frame;
        int hand = p2.Hand.Count;
        int deck = p2.DeckCount;
        foreach (var step in DragHandTo(HandButton("insight"), foe))
            yield return step;
        Require(manager.AutomaticEvent && manager.Legal.Count == BoardState.Size && !manager.View.AimVisible &&
            Hud.detail.text == transition.UI.Text("effect.Draw") + " 2",
            "Insight previews drawing two cards over the whole battlefield without naming a recipient");
        Screenshot("InsightArea");
        foreach (var step in Point(CellPoint(foe)))
            yield return step;
        Require(DeploymentClosed() && p2.Gold == 0 && p2.Hand.Count == hand + 1 && p2.DeckCount == deck - 2 &&
            game.LastResult.Events.Any(e => e.Kind == BattleEventType.Drawn && e.Amount == 2) && HandMatches(),
            "Insight spends three gold and one hand slot, then draws two on drop over an enemy");
        RequirePlayRecord(7, "insight", null);
        foreach (var step in CheckDraw(2, 0, "DrawInsight"))
            yield return step;
        Require(p2.Hand.Skip(hand - 1).All(card => card.DrawnTurn == game.TurnNumber),
            "the two cards from Insight occupy the two rightmost slots");

        Press(Hud.endTurn);
        yield return frame;
        Press(Hud.endTurn);
        yield return frame;
        foreach (var step in DragHandTo(HandButton("mend"), ally))
            yield return step;
        Require(manager.Legal.Contains(ally) && !manager.Legal.Contains(foe),
            "Mend highlights the wounded friendly scout and excludes its opponent");
        foreach (var step in Point(CellPoint(ally)))
            yield return step;
        Require(DeploymentClosed() && game.TurnNumber == 7 && p2.Gold == 3 && scout.CurrentHealth == 6 &&
            game.LastResult.Events.Any(e => e.Kind == BattleEventType.Heal && e.TargetId == scout.Id && e.Amount == 3),
            "Mend costs one gold and restores three missing health");
        RequirePlayRecord(8, "mend", null, scout);
        foreach (var step in CaptureFeedback("MendHeal", (CombatCue.Heal, scout)))
            yield return step;
    }

    // 额外覆盖首位友军为普通单位、两个友军槽、自动目标和友方射线的边界情况。
    private IEnumerable CheckSpellDrags(CombatSetup_SO setup, CombatSetup_SO originalSetup)
    {
        foreach (var step in CheckSpellFixtures(originalSetup))
            yield return step;

        var frame = new WaitForEndOfFrame();
        var cards = setup.cards;
        var placements = setup.placement;
        var original = cards.Single(c => c.CardId == "ward");
        var spell = Instantiate(original);
        var extra = Instantiate(original);
        var scout = cards.Single(c => c.CardId == "scout");
        var entry = spell.CardAbilities.Single();
        int source = BoardState.Index(5, 1);
        int enemy = BoardState.Index(3, 1);
        int blocked = BoardState.Index(1, 1);
        int behind = BoardState.Index(5, 5);
        int distant = BoardState.Index(5, 6);
        int crown = BoardState.Reserve(1, 1);

        CombatSetup_SO.Placement Place(int row, int column, int ownerId = 1) =>
            new() { row = row, column = column, ownerId = ownerId, card = scout };

        setup.usePlacement = true;
        setup.placement = new[] { Place(5, 1), Place(3, 1, 0), Place(1, 1), Place(5, 3), Place(5, 5), Place(5, 6) };
        setup.cards = cards.Select(c => c == original ? spell : c).ToArray();
        setup.p1Deck.entries = new[] { new DeckData_SO.Entry { card = spell, count = 1 } };
        setup.openingHand = 1;
        setup.drawsPerTurn = 0;
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        try
        {
            // 自动目标按原有顺序取首位友军，松在敌人身上也不会把对方当作目标。
            JsonUtility.FromJsonOverwrite("{\"targets\":[3]}", entry);
            manager.StartMatch(transition.Current);
            yield return frame;
            var game = manager.Battle;
            foreach (var step in DragHandTo(Hud.samples[0], crown))
                yield return step;
            Require(manager.AutomaticEvent && manager.Legal.SetEquals(Enumerable.Range(0, BoardState.Size)),
                "automatic event accepts all 49 battlefield tiles and neither reserve row");
            foreach (var step in Point(CellPoint(crown)))
                yield return step;
            Require(DeploymentClosed() && game.ExecutionId == 0 && manager.Hand.Count == 1,
                "automatic event released outside battlefield returns to hand");
            Require(manager.Journal.Count == 0, "a canceled automatic spell leaves the journal empty");
            foreach (var step in DragHandTo(Hud.samples[0], enemy))
                yield return step;
            var map = transition.Current;
            var geometry = new BoardGeometry(map.boardRoot.position, map.cellSize, game.CurrentPlayer);
            var gap = geometry.GridPoint(enemy / BoardState.Columns + 0.5f, enemy % BoardState.Columns + 1);
            Require(manager.View.HitTest(gap) < 0 && BoardState.Contains(manager.View.HitTest(gap, true)),
                "only area spells include the gap between battlefield cells");
            Require(!Hud.commands.gameObject.activeInHierarchy && transition.UI.TooltipHand == null &&
                !Hud.move.gameObject.activeSelf && !Hud.heroSwitch.gameObject.activeSelf,
                "drag preview hides hand details and unrelated unit actions");
            foreach (var step in Point(CellPoint(enemy)))
                yield return step;
            Require(DeploymentClosed() && game.ExecutionId == 1 && game.Board.At(source).CurrentArmor == 3 &&
                game.Board.At(enemy).CurrentArmor == 0 && game.Player(1).Gold == 0 && manager.Hand.Count == 0,
                "automatic event resolves once on drop and keeps its own automatic target");
            RequirePlayRecord(1, "ward", null, game.Board.At(source));

            manager.StartMatch(transition.Current);
            yield return frame;
            foreach (var step in DragHandTo(Hud.samples[0], source))
                yield return step;
            foreach (var step in Point(ScreenPoint(gap)))
                yield return step;
            Require(DeploymentClosed() && manager.Battle.ExecutionId == 1 && manager.Hand.Count == 0,
                "releasing over a battlefield grid line still casts an automatic event once");

            // 双友军选择，首槽拖放，第二槽单击。在重新绑定和取消前均未支付。
            var second = extra.CardAbilities.Single().Effects.Single();
            JsonUtility.FromJsonOverwrite("{\"targetIndex\":1}", second);
            var effects = (List<CardEffectEntry>)entry.Effects;
            effects.Add(second);
            JsonUtility.FromJsonOverwrite("{\"targets\":[1,1]}", entry);
            manager.StartMatch(transition.Current);
            yield return frame;
            game = manager.Battle;
            var held = manager.Hand.Single();
            bool Unpaid() => game.ExecutionId == 0 && game.Player(1).Gold == 1 && manager.Hand.Single() == held &&
                game.Hero(1).CurrentArmor == 0 && game.Board.At(blocked).CurrentArmor == 0;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var step in DragHandTo(Hud.samples[0], blocked))
                    yield return step;
                Require(manager.Legal.Contains(blocked) && manager.Legal.Contains(crown) && !manager.Legal.Contains(enemy),
                    "a caster-free spell can reach friendly units across enemy blockers and on the reserve row");
                if (pass == 0)
                {
                    CheckCardFrames("caster-free ally targeting across identical scouts", blocked, casting: true);
                    Screenshot("TargetAllies");
                }
                foreach (var step in Point(CellPoint(blocked)))
                    yield return step;
                Require(!transition.UI.IsDragging && manager.ChoiceCount == 1 && manager.TargetCells.Single() == blocked &&
                    manager.PickingSpellTarget && !Hud.confirm.gameObject.activeSelf && Unpaid(),
                    "release selects only the first spell target and does not submit");
                if (pass == 0)
                {
                    foreach (var step in Point(CellPoint(blocked)))
                        yield return step;
                    Require(manager.Legal.Contains(blocked) && manager.Chosen.Contains(blocked) && Unpaid(),
                        "the first ally remains a legal second target without paying or confirming");
                    CheckCardFrames("same ally under both targeting numbers", blocked, casting: true);
                    Screenshot("TargetRepeated");
                    foreach (var step in Click(CellPoint(enemy)))
                        yield return step;
                    Require(manager.ChoiceCount == 1 && Unpaid(), "invalid second spell target preserves the first choice");
                    foreach (var step in Click(ButtonPoint(Hud.cancel)))
                        yield return step;
                    Require(DeploymentClosed() && manager.ChoiceCount == 0 && Unpaid(), "cancel after first spell target is free");
                    CheckCardFrames("cancelled multi-target spell");
                    Require(manager.Journal.Count == 0, "an invalid second target and cancellation create no journal entry");
                }
            }
            Require(transition.ReloadUI(), "reload UI between spell targets");
            foreach (var step in WaitForScenes())
                yield return step;
            foreach (var step in Point(CellPoint(crown)))
                yield return step;
            Require(manager.PlayingCopy == held && manager.TargetCells.Single() == blocked && Unpaid(),
                "first spell target and exact hand copy survive UI rebinding");
            CheckCardFrames("a repeatable first ally remains eligible after UI reload", casting: true);
            Require(manager.Journal.Count == 0, "UI reload cannot publish a partially targeted spell");
            foreach (var step in Click(CellPoint(crown)))
                yield return step;
            Require(DeploymentClosed() && manager.Hand.Count == 0 && game.Hero(1).CurrentArmor == 3 &&
                game.Board.At(blocked).CurrentArmor == 3 && game.ExecutionId == 1 && game.Player(1).Gold == 0,
                "clicking the last spell slot pays once and applies both effects");
            RequirePlayRecord(1, "ward", null, game.Board.At(blocked), game.Hero(1));

            // 施法者的原生射程为 3。法术射程 4，跨过友军可命中第 4 格，第 5 格不可达。
            effects.RemoveAt(1);
            JsonUtility.FromJsonOverwrite("{\"targets\":[1]}", entry);
            JsonUtility.FromJsonOverwrite("{\"requiresCaster\":true,\"spellRange\":4}", spell);
            manager.StartMatch(transition.Current);
            yield return frame;
            game = manager.Battle;
            var caster = game.Board.At(source);
            foreach (var step in DragHandTo(Hud.samples[0], source))
                yield return step;
            Require(manager.SelectingCaster && manager.Legal.Contains(source) && !manager.Legal.Contains(crown) &&
                !manager.Legal.Contains(enemy), "only eligible allied casters in the battlefield can anchor a spell");
            foreach (var step in Point(CellPoint(source)))
                yield return step;
            Require(manager.SpellCaster == caster && manager.ChoiceCount == 0 && manager.Legal.Contains(behind) &&
                manager.Legal.Contains(crown) && !manager.Legal.Contains(distant) && !manager.Legal.Contains(blocked) &&
                game.ExecutionId == 0 && manager.Hand.Count == 1, "caster is not a target slot and uses the card range");
            foreach (var step in Point(CellPoint(blocked)))
                yield return step;
            Require(manager.View.AimVisible && !manager.View.AimValid &&
                manager.Preview(blocked, out _, out int blocker) == FailureReason.Blocked && blocker == enemy,
                "spell ray reports the exact enemy blocker");
            foreach (var step in Click(CellPoint(blocked)))
                yield return step;
            Require(game.ExecutionId == 0 && manager.SpellCaster == caster && game.Player(1).Gold == 1,
                "illegal ray cannot consume the card, its cost or its caster");
            foreach (var step in Point(CellPoint(behind)))
                yield return step;
            Require(manager.View.AimValid && caster.AbilityRange == 3 && manager.Playing.SpellRange == 4,
                "spell can travel four tiles through an ally despite the caster's three-tile ability range");
            foreach (var step in Click(CellPoint(behind)))
                yield return step;
            Require(DeploymentClosed() && manager.SpellCaster == null && game.ExecutionId == 1 &&
                game.Board.At(behind).CurrentArmor == 3 && game.Player(1).Gold == 0 && manager.Hand.Count == 0 &&
                caster.MovesLeft == 1 && caster.AttacksLeft == 1 && !caster.Turn.HasActed,
                "caster-based spell spends only the card cost, leaving all caster actions intact");
            RequirePlayRecord(1, "ward", caster, game.Board.At(behind));
        }
        finally
        {
            RemoveMouse();
            setup.cards = cards;
            setup.placement = placements;
            Destroy(spell);
            Destroy(extra);
        }
    }
}
#endif
