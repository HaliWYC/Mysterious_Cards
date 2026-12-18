using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 选择留在界面，确认前不扣费、不改变英雄。各选项按序列资产顺序展示。
    internal sealed class AdvancementPanel
    {
        internal const int None = -1, Cancel = -2, Confirm = -3;
        internal static readonly Rect Accept = new(822, 596, 274, 54);
        internal static readonly Rect Back = new(600, 596, 206, 54);
        internal static Rect Slot(int index) => new(600, 240 + index * 101, 496, 96);
        internal static Rect IngredientSlot(int index) => new(600, 243 + index * 153, 496, 138);
        internal readonly string Title, Hint, Name, Rank, Info, Cost, Dismiss;
        internal readonly AdvancementDefinition Step;
        internal readonly bool Affordable, ShowRecipe, Seeking;
        internal readonly (string art, string name, string status, bool done)[] Ingredients;
        internal bool CanConfirm => Affordable && (ShowRecipe || Selected >= 0);

        internal static string Badge(BattleRules battle, CombatText terms)
        {
            var hero = battle.Hero(battle.CurrentPlayer);
            var step = hero.Definition.Advancement;
            if (hero.IsDreaming || !hero.DigestionComplete || step == null || hero.AdvancingTurns > 0)
                return null;
            if (step.Recipe == null)
                return terms.Text("test.advance") + "  ·  " + terms.Cost(step.Cost);
            var state = battle.Materials(hero.OwnerId);
            if (!state.Started)
                return string.Format(terms.Text("test.seekPrice"), step.Cost.Gold);
            return state.Complete ? terms.Text("test.advance") :
                string.Format(terms.Text("test.collectedCount"), state.HasRose || state.HasCrystal ? 1 : 0);
        }

        internal readonly (string title, string type, string text)[] Options;
        internal int Selected = None;
        internal int Press = None;

        internal AdvancementPanel(BattleRules battle, CombatText terms)
        {
            int owner = battle.CurrentPlayer;
            var hero = battle.Hero(owner);
            var player = battle.Player(owner);
            Step = hero.Definition.Advancement;
            var state = battle.Materials(owner);
            var recipe = Step.Recipe;
            ShowRecipe = recipe != null && !state.Complete;
            Seeking = ShowRecipe && state.Started;
            Name = terms.HeroName(owner, Step.Rank);
            Rank = terms.Text("pathway." + Step.Pathway) + "    ·    " +
                string.Format(terms.Text("test.sequence"), (int)Step.Rank);
            Dismiss = terms.Text(Seeking ? "test.backToBattle" : "test.cancel") + "    Esc";
            if (ShowRecipe)
            {
                Title = string.Format(terms.Text("test.potionFormula"), Name);
                string Status(bool done, string countKey) => terms.Text(countKey) +
                    (done ? "  ·  " + terms.Text("test.acquired") : "");
                Ingredients = new[]
                {
                    (AdvancementRecipe.GoatCardId, terms.Text("test.hornCrystal"),
                        Status(state.HasCrystal, "test.needCrystal"), state.HasCrystal),
                    (AdvancementRecipe.RoseCardId, terms.Text("test.humanFaceRose"),
                        Status(state.HasRose, "test.needFlower"), state.HasRose)
                };
                Options = System.Array.Empty<(string, string, string)>();
                var reason = battle.Preview(BattleAction.SeekMaterials(owner, hero.Id)).Reason;
                Affordable = reason == FailureReason.None;
                Cost = Seeking ? Badge(battle, terms) :
                    Affordable ? string.Format(terms.Text("test.seekConfirm"), Step.Cost.Gold) :
                    reason == FailureReason.Gold ? string.Format(terms.Text("test.advanceShort"), player.Gold, Step.Cost.Gold) :
                    terms.Text("fail." + reason);
                return;
            }

            Title = terms.Text("test.advanceTitle");
            Hint = recipe == null ? terms.Text("test.advanceChoose") :
                string.Format(terms.Text("test.promotionHint"), recipe.Duration);
            Info = string.Format(terms.Text("test.advanceInfo"), player.MaxSpirituality,
                (long)player.MaxSpirituality + Step.SpiritBonus, Step.DigestionLimit);
            Affordable = recipe != null || player.Gold >= Step.Cost.Gold;
            Cost = recipe != null ? terms.Text("test.beginPromotion") :
                Affordable ? string.Format(terms.Text("test.advanceCost"), Step.Cost.Gold) :
                string.Format(terms.Text("test.advanceShort"), player.Gold, Step.Cost.Gold);
            Options = Step.Candidates.Select(entry =>
            {
                string type = terms.Text(CombatText.TriggerKeyword(entry.Trigger)) + " · " + (entry.Trigger switch
                {
                    AbilityTrigger.Passive => string.Format(terms.Text("archive.evasionCooldown"), entry.Effects[0].SuccessCooldown),
                    AbilityTrigger.Advance => terms.Text("test.advancePassive"),
                    _ => string.Format(terms.Text("test.advanceActive"), terms.Cost(entry.Cost))
                });
                string body = terms.Description(hero.Card, entry, hero).text;
                if (entry.Range > 0)
                    body = terms.Text("test.range") + " " + entry.Range + "    ·    " + body;
                return (terms.AbilityName(entry), type, body);
            }).ToArray();
        }

        internal int Hit(Vector2 point)
        {
            if (Back.Contains(point))
                return Cancel;
            if (CanConfirm && Accept.Contains(point))
                return Confirm;
            for (int i = 0; i < Options.Length; i++)
                if (Slot(i).Contains(point))
                    return i;
            return None;
        }
    }

    internal sealed partial class BoardOverlay
    {
        private void DrawIngredients(AdvancementPanel panel)
        {
            for (int i = 0; i < panel.Ingredients.Length; i++)
            {
                var item = panel.Ingredients[i];
                var area = AdvancementPanel.IngredientSlot(i);
                var center = area.center;
                var accent = item.done ? Jade : Brass;
                Shape(area, item.done ? new Color32(22, 53, 56, 255) : new Color32(22, 35, 48, 255), 0, 7);
                Shape(area, item.done ? Jade : Bronze, 1, 7);
                var sprite = Artwork(item.art);
                var icon = center - Vector2.right * 188;
                if (sprite)
                {
                    var bounds = i == 0 ? PortraitBox(icon, 117) : Box(icon, 87, 87);
                    DrawArtwork(bounds, sprite, false);
                    if (i == 0)
                        Shape(bounds, accent, 1);
                }
                var column = center + Vector2.right * 48;
                Text(column - Vector2.up * 19, 372, item.name, Paper, 22, true);
                Diamond(column + new Vector2(-90, 21), 6, accent, item.done ? 0 : 1);
                Diamond(column + new Vector2(90, 21), 6, accent, item.done ? 0 : 1);
                Text(column + Vector2.up * 21, 164, item.status, accent, 17, true);
            }
        }

        internal void DrawAdvancement(Rect screen, AdvancementPanel panel, Vector2 pointer)
        {
            int hover = panel.Hit(pointer);
            Shape(screen, Fade(new Color32(4, 9, 17, 255), 0.87f));
            var frame = new Rect(290, 130, 860, 594);
            Shape(Box(frame.center + Vector2.up * 9, 872, 607), Fade(Color.black, 0.54f), 0, 16);
            Shape(frame, Ink, 0, 10);
            Shape(frame, Bronze, 2, 10);
            var title = new Vector2(720, panel.ShowRecipe ? 188 : 181);
            Text(title, 364, panel.Title, Brass, 34, true);
            for (int side = -1; side <= 1; side += 2)
            {
                var d = Vector2.right * side;
                Diamond(title + d * 204, 9, Brass, 1);
                Line(title + d * 217, title + d * 376, Fade(Brass, 0.58f));
            }
            if (!panel.ShowRecipe)
                Text(new Vector2(720, 216), 680, panel.Hint, Paper, 17);
            var art = PortraitBox(new Vector2(461, 418.5f), 351);
            if (sequenceArt.TryGetValue((panel.Step.Pathway, panel.Step.Rank), out var sprite))
                DrawArtwork(art, sprite, false);
            Shape(art, Brass, 2);
            DrawCorners(art, 22, Brass);
            Text(new Vector2(461, 619), 228, panel.Name, Brass, 26, true);
            Text(new Vector2(461, 649), 228, panel.Rank, Silver, 16, true);

            if (panel.ShowRecipe)
                DrawIngredients(panel);
            for (int i = 0; i < panel.Options.Length; i++)
            {
                var area = AdvancementPanel.Slot(i);
                var center = area.center;
                bool chosen = i == panel.Selected;
                var edge = chosen ? Jade : hover == i ? Paper : Bronze;
                Shape(area, chosen ? new Color32(22, 53, 56, 255) : new Color32(22, 35, 48, 255), 0, 7);
                Shape(area, edge, chosen ? 2 : 1, 7);
                var option = panel.Options[i];
                var seal = center - Vector2.right * 193;
                DrawAbilitySeal(seal, panel.Step.Candidates[i].EntryId, chosen ? Jade : Brass);
                var mark = center + new Vector2(221, -28);
                Diamond(mark, 15, edge, 1.5f);
                if (chosen)
                    Diamond(mark, 8, edge);
                var right = center + Vector2.right * 33;
                Text(right - Vector2.up * 31, 310, option.title, chosen ? Jade : Paper, 21, true);
                Text(right - Vector2.up * 8, 371, option.type, Brass, 15, true);
                Paragraph(Box(right + Vector2.up * 22, 388, 42), option.text, Paper, 15);
            }
            if (!panel.ShowRecipe)
                Text(new Vector2(848, 562), 500, panel.Info, Silver, 16, true);
            bool canConfirm = panel.CanConfirm;
            var ok = AdvancementPanel.Accept;
            var back = AdvancementPanel.Back;
            Shape(back, hover == AdvancementPanel.Cancel ? Bronze : Ink, 0, 5);
            Shape(back, Silver, 1, 5);
            Text(back.center, 178, panel.Dismiss, Paper, 17, true);
            Shape(ok, canConfirm ? hover == AdvancementPanel.Confirm ? Paper : Brass : Fade(Silver, 0.12f), 0, 5);
            Shape(ok, canConfirm ? Brass : Bronze, 1, 5);
            Text(ok.center, 253, panel.Cost, canConfirm ? Ink : panel.Seeking ? Jade :
                panel.Affordable ? Silver : Coral, 18, true);
        }
    }
}
