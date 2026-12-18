using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 已付费的猜测与结果留在战局中。这里只保存尚未提交的抽牌顺序。
    internal sealed class ScryPanel
    {
        internal const int None = -1, Accept = -2, Secondary = -3;
        internal readonly ScryChoice Choice;
        internal readonly bool HasPathwayFrame;
        internal readonly string[] Names, Positions;
        internal readonly string Title, Hint, Detail, PrimaryLabel, SecondaryLabel, Revelation;
        internal readonly List<int> Order = new();
        internal bool Ordering => Choice.Correct == true && !Choice.ReadsHand;
        internal bool CanAccept => !Ordering || Order.Count == Choice.Cards.Count;
        internal bool CanGoBack => !Ordering || Order.Count > 0;
        internal Rect Primary => new(SecondaryLabel == null ? 610 : 735, 700, 220, 48);
        internal static readonly Rect Other = new(485, 700, 220, 48);

        internal ScryPanel(BattleRules battle, CombatText terms)
        {
            Choice = battle.ScryFor(battle.CurrentPlayer);
            var cards = Choice.Cards;
            HasPathwayFrame = cards.Any(CardManager.UsesFoolFrame);
            Revelation = terms.RevelationStatus(Choice.Revealed);
            Names = cards.Select(c => terms.Text("test." + c.CardId)).ToArray();
            string T(string key) => terms.Text("test." + key);
            if (Choice.IsDiscovery)
            {
                Title = terms.Text("keyword.Discover");
                Hint = T(Choice.Revealed ? "discoverDraw" : "discoverTop");
                Detail = T("discoverHint");
                return;
            }
            var hero = battle.GetUnit(Choice.SourceId);
            Title = T(Choice.EntryId);
            if (!Choice.Correct.HasValue)
            {
                var entry = hero.Card.Abilities.First(a => a.EntryId == Choice.EntryId);
                bool retry = Choice.RejectedIndex >= 0;
                Hint = retry ? T("retryHint") : terms.Description(hero.Card, entry, hero).text;
                Detail = retry ? T("retryDetail") :
                    T(cards.Distinct().Count() < cards.Count ? "scryCopyHint" : "scryPickHint");
                return;
            }

            string delta = Choice.DigestionDelta == 0 ? T("scryNoChange") : Choice.DigestionDelta.ToString("+0;-0");
            Detail = string.Format(T("scryResult"), Choice.Cooldown, delta, hero.Digestion, hero.DigestionLimit);
            Title = T(Choice.Correct.Value ? "scryRight" : "scryWrong");
            if (!Choice.Correct.Value)
            {
                Hint = T(Choice.Protected ? "protectedReading" : Choice.ReadsHand ? "scryMiss" :
                    Choice.Revealed ? "orderKept" : "scryShuffled");
                PrimaryLabel = T("scryContinue");
            }
            else if (Choice.ReadsHand)
            {
                Hint = T("scryHandHit");
                PrimaryLabel = T("scrySeal");
                SecondaryLabel = T("scrySkip");
            }
            else
            {
                Hint = T("scryOrder");
                PrimaryLabel = T("scryConfirm");
                SecondaryLabel = T("scryUndo");
                Positions = Enumerable.Range(0, cards.Count).Select(i =>
                    i == 0 ? T("scryFront") : string.Format(T("scryStep"), i + 1)).ToArray();
            }
        }

        internal Rect Slot(int index)
        {
            float pitch = Mathf.Min(265, 1120f / Choice.Cards.Count);
            float width = pitch * (222f / 265);
            float height = width / CardManager.PortraitAspect;
            var face = new Rect(720 + (index - (Choice.Cards.Count - 1) / 2f) * pitch - width / 2, 441 - height / 2, width, height);
            return CardManager.UsesFoolFrame(Choice.Cards[index]) ? CardManager.PathwayAround(face) : face;
        }

        internal int Hit(Vector2 point)
        {
            if (Choice.Correct.HasValue)
            {
                if (CanAccept && Primary.Contains(point))
                    return Accept;
                if (SecondaryLabel != null && CanGoBack && Other.Contains(point))
                    return Secondary;
                if (!Ordering)
                    return None;
            }
            for (int i = 0; i < Choice.Cards.Count; i++)
                if (i != Choice.RejectedIndex && !Order.Contains(i) && Slot(i).Contains(point))
                    return i;
            return None;
        }
    }

    internal sealed partial class BoardOverlay
    {
        internal void DrawScry(Rect screen, ScryPanel panel, Vector2 pointer)
        {
            Shape(screen, Fade(Ink, 0.91f));
            var choice = panel.Choice;
            var resultColor = choice.Correct == true ? Jade : choice.Correct == false ? Coral : Brass;
            int hit = panel.Hit(pointer);
            var title = new Vector2(720, 139);
            var status = title - Vector2.up * 50;
            Shape(Box(status, 192, 37), Fade(Ink, 0.98f), 0, 6);
            Shape(Box(status, 192, 37), Fade(Brass, 0.62f), 1, 6);
            DrawOmen(choice.Revealed ? RevelationPanel.Reveal : RevelationPanel.Normal,
                status - Vector2.right * 72, 32, 1);
            Text(status + Vector2.right * 16, 147, panel.Revelation, choice.Revealed ? Brass : Silver, 16, true);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var edge = Vector2.right * sign;
                Diamond(title + edge * 144, 9, resultColor, 1.5f);
                Line(title + edge * 154, title + edge * 349, Fade(Brass, 0.54f));
            }
            Text(title, 264, panel.Title, resultColor, 32, true);
            Paragraph(Box(title + Vector2.up * 51, 970, 64), panel.Hint, Paper, 20);
            for (int i = 0; i < choice.Cards.Count; i++)
            {
                var face = panel.Slot(i);
                var card = choice.Cards[i];
                int order = panel.Order.IndexOf(i);
                bool picked = choice.GuessIndex == i && !panel.Ordering;
                var accent = i == hit ? Jade : picked ? resultColor : order >= 0 ? Brass : Silver;
                float x = face.center.x;
                // 同排任一卡带顶部徽记时，整排的选项标签一起上移。
                var head = new Vector2(x, panel.HasPathwayFrame ? 243 : face.yMin - 32);
                string tag = order >= 0 ? panel.Positions[order] : ((char)('A' + i)).ToString();
                Shape(Box(head, order >= 0 ? 122 : 42, 29), Ink, 0, 5);
                Text(head, 116, tag, accent, 17, true);
                Shape(Box(face.center + Vector2.up * 6, face.width + 10, face.height + 14), Fade(Color.black, 0.5f), 0, 6);
                if (i == hit || picked || order >= 0)
                    Shape(Box(face.center, face.width + 10, face.height + 10), accent, 2, 5);
                if (DrawPathwayCard(face, card, i == hit))
                    Text(new Vector2(x, face.yMax + 17), face.width, panel.Names[i], Paper, 18, true, true);
                else
                {
                    DrawFace(card, face, accent, false);
                    DrawCosts(face, card);
                    if (card is UnitDefinition unit)
                        DrawCaption(face, panel.Names[i], Paper, unit.BaseAttack, unit.BaseArmor, unit.BaseMaxHealth, Paper);
                    else
                        Text(new Vector2(x, face.yMax - 22), face.width - 14, panel.Names[i], Paper, 20, true, true);
                }
                if (choice.RejectedIndex == i)
                {
                    Shape(face, Fade(Ink, 0.76f));
                    Line(face.center - new Vector2(18, 18), face.center + new Vector2(18, 18), Coral, 4);
                    Line(face.center - new Vector2(-18, 18), face.center + new Vector2(-18, 18), Coral, 4);
                }
                else if (choice.Correct.HasValue && !panel.Ordering && !picked)
                    Shape(face, Fade(Ink, 0.64f));
            }

            Text(new Vector2(720, panel.HasPathwayFrame ? 665 : 654), 880, panel.Detail, choice.Correct.HasValue ? Brass : Silver, 18, true);
            if (panel.PrimaryLabel != null)
                Button(panel.Primary, ScryPanel.Accept, panel.PrimaryLabel, panel.CanAccept);
            if (panel.SecondaryLabel != null)
                Button(ScryPanel.Other, ScryPanel.Secondary, panel.SecondaryLabel, panel.CanGoBack);

            void Button(Rect rect, int key, string labelText, bool active)
            {
                var accent = key == ScryPanel.Accept ? Brass : Silver;
                Shape(rect, hit == key ? Bronze : Ink, 0, 5);
                Shape(rect, active ? accent : Fade(Silver, 0.24f), 1.5f, 5);
                Text(rect.center, rect.width - 18, labelText, active ? Paper : Fade(Silver, 0.5f), 17, true);
            }
        }
    }
}
