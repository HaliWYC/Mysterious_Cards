using Mysterious_Cards.Ability;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 奇偶和是否启示都留在本地，直到确认才提交同一条出牌指令。
    internal sealed class RevelationPanel
    {
        internal const int None = -1, Even = 0, Odd = 1, Normal = 2, Reveal = 3, Cancel = 4;
        internal readonly BattleAction Action;
        internal readonly RevelationEffect Effect;
        internal readonly int Points, MaxPoints;
        internal readonly bool Predicting;
        internal int Press = None;
        internal bool CanReveal => Effect != RevelationEffect.None && Points > 0;
        internal bool Ready => !Predicting || Action.Parity >= 0;

        internal RevelationPanel(BattleAction action, AbilityDefinition entry, PlayerState player)
        {
            Action = action;
            Effect = entry.Revelation;
            Points = player.Revelation;
            MaxPoints = player.MaxRevelation;
            Predicting = entry.Effects[0].Type == EffectType.PredictGold;
        }

        internal Rect Button(int id) => id switch
        {
            Odd => new Rect(478, 337, 232, 99),
            Even => new Rect(730, 337, 232, 99),
            Reveal => new Rect(730, 510, 232, 82),
            Normal => new Rect(CanReveal ? 478 : 604, 510, 232, 82),
            _ => new Rect(638, 603, 164, 38)
        };

        internal bool Enabled(int id) => id switch
        {
            Odd or Even => Predicting,
            Normal => Ready,
            Reveal => Ready && CanReveal,
            _ => true
        };

        internal int Hit(Vector2 point)
        {
            for (int i = 0; i <= Cancel; i++)
                if (Enabled(i) && Button(i).Contains(point))
                    return i;
            return None;
        }
    }

    internal sealed partial class BoardOverlay
    {
        internal Texture2D RevelationSymbols { get; set; }

        private void DrawOmen(int option, Vector2 center, float size, float opacity)
        {
            if (!RevelationSymbols)
                return;
            // 上排金镑，下排吊坠。按钮编号还用于预测值（偶数为 0），与图集顺序无关。
            float x = option is RevelationPanel.Even or RevelationPanel.Reveal ? 0.5f : 0;
            float y = option is RevelationPanel.Even or RevelationPanel.Odd ? 0.5f : 0;
            var uv = new Rect(x + 0.006f, y + 0.006f, 0.488f, 0.488f);
            Graphics.DrawTexture(Box(center, size, size), RevelationSymbols, uv, 0, 0, 0, 0,
                Fade(Color.white, opacity), UnityEngine.UI.Graphic.defaultGraphicMaterial);
        }

        private void Crystals(Vector2 center, int points, int max, float step = 24)
        {
            for (int i = 0; i < max; i++)
            {
                var at = center + Vector2.right * ((i - (max - 1) * 0.5f) * step);
                bool lit = i < points;
                DrawOmen(lit ? RevelationPanel.Reveal : RevelationPanel.Normal, at, step, lit ? 1 : 0.62f);
            }
        }

        internal void DrawRevelation(Rect screen, RevelationPanel offer, CombatText terms, Vector2 pointer)
        {
            string T(string key) => terms.Text("test." + key);
            Shape(screen, Fade(Ink, 0.76f));
            var frame = offer.Predicting ? new Rect(435, 193, 570, 467) : new Rect(435, 254, 570, 406);
            Shape(frame, Fade(Ink, 0.99f), 0, 9);
            Shape(frame, Bronze, 2, 9);
            DrawCorners(frame, 19, Brass);
            var title = new Vector2(720, frame.y + 42);
            Text(title, 350, T(offer.Action.CardId ?? offer.Action.EntryId), Paper, 29, true);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var edge = Vector2.right * sign;
                Diamond(title + edge * 176, 8, Brass, 1);
                Line(title + edge * 185, title + edge * 215, Bronze);
            }

            int hover = offer.Hit(pointer);
            if (offer.Predicting)
            {
                Paragraph(new Rect(476, 263, 488, 65), T("goldPrompt"), Silver, 18);
                Button(RevelationPanel.Odd, "goldOdd");
                Button(RevelationPanel.Even, "goldEven");
            }
            else
            {
                Text(new Vector2(720, 348), 430, T("revealPrompt"), Silver, 19);
                Crystals(new Vector2(720, 405), offer.Points, offer.MaxPoints, 58);
            }

            Paragraph(new Rect(478, 443, 484, 60), T(offer.CanReveal ? "reveal" + offer.Effect : "noRevelation"), Brass, 17);
            Button(RevelationPanel.Normal, "revealNormal");
            if (offer.CanReveal)
                Button(RevelationPanel.Reveal, "revealSpend");
            Text(offer.Button(RevelationPanel.Cancel).center, 166, T("cancel") + "    Esc",
                hover == RevelationPanel.Cancel ? Paper : Silver, 15);

            void Button(int id, string key)
            {
                var rect = offer.Button(id);
                var accent = id == RevelationPanel.Reveal ? Brass : Jade;
                bool parity = id is RevelationPanel.Odd or RevelationPanel.Even;
                bool selected = parity && id == offer.Action.Parity;
                bool active = offer.Enabled(id);
                Shape(rect, Fade(accent, selected ? 0.28f : hover == id ? 0.20f : 0.05f), 0, 5);
                Shape(rect, selected || hover == id ? accent : active ? Bronze : Fade(Silver, 0.28f), selected ? 2 : 1, 5);
                DrawOmen(id, new Vector2(rect.x + (parity ? 55 : 43), rect.center.y),
                    (parity ? 88 : 65) + (hover == id ? 4 : 0), active ? 1 : 0.46f);
                var caption = rect.center + new Vector2(parity ? 43 : 31, parity ? -13 : 0);
                Text(caption, parity ? 126 : 150, T(key), !active ? Fade(Silver, 0.54f) :
                    selected || id == RevelationPanel.Reveal ? accent : Paper, parity ? 23 : 19, true);
                if (parity)
                    Text(caption + Vector2.up * 31, 125, id == RevelationPanel.Odd ? "1 · 3 · 5 …" : "0 · 2 · 4 …",
                        selected ? Paper : Silver, 16);
            }
        }

        internal void DrawGoldTarget(Rect screen, BattleRules battle, CombatText terms)
        {
            var at = new Vector2(screen.xMin + 236, screen.center.y - 90);
            var rect = Box(at, 282, 136);
            Shape(rect, Fade(Ink, 0.96f), 0, 7);
            Shape(rect, Brass, 1.5f, 7);
            DrawCorners(rect, 11, Brass);
            bool replay = battle.PendingReplays > 0;
            string title = replay ? terms.Text("test.finale") + "  ×" + battle.PendingReplays :
                terms.Text("test.goldDivination");
            if (battle.PendingGoldTargets > 1)
                title += "  ×" + battle.PendingGoldTargets;
            Text(at - Vector2.up * 39, 250, title, Brass, 21, true);
            Paragraph(Box(at + Vector2.up * 3, 260, 48),
                string.Format(terms.Text(replay ? "test.replayPick" : "test.goldPick"), battle.PendingGoldDamage), Paper, 17);
            Text(at + Vector2.up * 41, 254, terms.Text(replay ? "test.replaySkip" : "test.goldPickTimeout"), Silver, 14);
        }
    }
}
