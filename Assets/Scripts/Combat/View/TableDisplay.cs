using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 所有位置相对实际窗口，角落信息随行动方切换，文字和头像始终朝上。
    internal sealed partial class BoardOverlay
    {
        internal void DrawTable(Rect screen, BattleRules battle, CombatHud hud, Vector2 pointer, bool menu,
            bool english, Font font)
        {
            label.font = font;
            var toggle = screen.min + new Vector2(screen.width - 52, 164);
            Disc(toggle, 22, Ink);
            Disc(toggle, 22, Fade(Brass, 0.82f), 1.5f);
            var axis = Vector2.right * 9;
            if (menu)
            {
                var vertical = Vector2.up * 9;
                Line(toggle - axis - vertical, toggle + axis + vertical, Paper, 2);
                Line(toggle + axis - vertical, toggle - axis + vertical, Paper, 2);
                return;
            }

            for (int i = -1; i <= 1; i++)
                Line(toggle - axis + Vector2.up * (i * 6), toggle + axis + Vector2.up * (i * 6), Paper, 2);

            for (int id = 0; id < 2; id++)
            {
                bool lower = id == battle.CurrentPlayer;
                float y = lower ? screen.yMax - 66 : screen.yMin + 66;
                DrawPlayer(new Vector2(screen.xMin + 57, y), id, battle, hud.players[id]);
                if (lower && !battle.IsFinished && battle.Hero(id).IsOffBoard && HeroPortrait(screen).Contains(pointer))
                    Shape(HeroPortrait(screen), Brass, 2, 4);
                DrawDeck(new Vector2(screen.xMax - 61, y), hud.cardBack, battle.Player(id), lower);
            }

            if (!battle.IsFinished)
                DrawTurn(new Vector2(screen.xMax - 88, screen.center.y), pointer, hud, english);
        }

        private static void Disc(Vector2 center, float radius, Color color, float border = 0)
        {
            Shape(Box(center, radius * 2, radius * 2), color, border, radius);
        }

        internal static Rect HeroPortrait(Rect screen) =>
            Box(new Vector2(screen.xMin + 57, screen.yMax - 66), 78, 99);

        private void DrawPlayer(Vector2 center, int id, BattleRules battle, PlayerHud panel)
        {
            var hero = battle.Hero(id);
            var team = id == 0 ? Coral : Jade;
            var side = center + Vector2.right * 117;
            Shape(Box(side, 165, 93), Fade(Ink, 0.78f), 0, 5);
            Shape(Box(center, 78, 99), Ink, 0, 4);
            Shape(Box(center, 78, 99), Bronze, 2, 4);
            DrawPortrait(Box(center, 68, 89), hero.Card, Brass);
            var tag = center + Vector2.up * 42;
            Diamond(tag, 25, Ink);
            Diamond(tag, 25, team, 1.5f);
            Text(tag, 27, "P" + (id + 1), team, 13, true);
            var line = side - Vector2.up * 11;
            Shape(Box(line, 136, 4), Ink);
            float hp = hero.MaxHealth > 0 ? Mathf.Clamp01((float)hero.CurrentHealth / hero.MaxHealth) : 0;
            Shape(new Rect(line.x - 68, line.y - 2, 136 * hp, 4), team);
            Text(side + new Vector2(-35, -29), 78, panel.heroHealth.text, panel.heroHealth.color, 18, true, true);
            Text(side + new Vector2(43, -29), 63, panel.heroArmor.text, Armor, 14, true, true);
            Text(side + Vector2.up * 6, 142, panel.gold.text, Brass, 17, true, true);
            Text(side + Vector2.up * 30, 142, panel.spirit.text, Jade, 17, true, true);
        }

        private void DrawDeck(Vector2 center, Texture2D back, PlayerState player, bool lower)
        {
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, lower ? 7 : -7), Vector3.one);
            for (int i = Mathf.CeilToInt(player.DeckCount / 6f); i > 0; i--)
            {
                var layer = Box(new Vector2(i * 0.7f, 2 * i), 66, 93);
                Shape(layer, Ink);
                Shape(layer, Bronze, 1);
            }
            var face = Box(Vector2.zero, 66, 93);
            Shape(face, Ink);
            if (player.DeckCount > 0 && back)
                Graphics.DrawTexture(face, back, new Rect(0, 0, 1, 1), 0, 0, 0, 0, GUI.color,
                    UnityEngine.UI.Graphic.defaultGraphicMaterial);
            else
            {
                Shape(Box(Vector2.zero, 58, 85), Fade(Bronze, 0.48f), 1);
                Diamond(Vector2.zero, 23, Bronze, 1.5f);
                Diamond(Vector2.zero, 9, Bronze, 1.5f);
            }
            Shape(face, Bronze, 1);
            GUI.matrix = matrix;
            var count = center + Vector2.up * (lower ? -43 : 43);
            Diamond(count, 27, Ink);
            Diamond(count, 27, Brass, 1.5f);
            Text(count, 26, player.DeckCount.ToString(), player.DeckCount == 0 ? Coral : Paper, 16, true);
            var hand = center - Vector2.right * 90;
            Shape(Box(hand, 78, 31), Fade(Ink, 0.8f), 0, 4);
            Text(hand, 74, player.Hand.Count + " / " + player.HandLimit,
                player.Hand.Count == player.HandLimit ? Coral : Paper, 17, true, true);
        }

        private void DrawTurn(Vector2 center, Vector2 pointer, CombatHud hud, bool english)
        {
            bool focus = Box(center, 108, 108).Contains(pointer);
            Disc(center, 57, Fade(Color.black, 0.65f));
            Disc(center, 54, Ink);
            Disc(center, 54, Bronze, 2);
            Disc(center, 49, Fade(Brass, 0.6f), 1);
            Disc(center, 43, Color.Lerp(Ink, Jade, focus ? 0.35f : 0.13f));
            Disc(center, 43, focus ? Paper : Jade, 1.5f);
            for (int i = 0; i < 32; i++)
            {
                var offset = (Vector2)(Quaternion.Euler(0, 0, i * 11.25f) * Vector2.up);
                if (i % 8 == 0)
                    Diamond(center + offset * 51, 7, Brass);
                else
                    Line(center + offset * 46, center + offset * (i % 4 == 0 ? 52 : 49), Bronze);
            }
            string title = hud.endTurn.title.text;
            int split = english ? title.IndexOf(' ') : 2;
            if (split > 0 && split < title.Length)
            {
                Text(center - Vector2.up * 13, 68, title.Substring(0, split), Paper, 21, true, true);
                Text(center + Vector2.up * 13, 68, title.Substring(split).Trim(), Paper, 21, true, true);
            }
            else
                Text(center, 76, title, Paper, 20, true, true);

            var turn = center - Vector2.up * 79;
            Shape(Box(turn, 136, 28), Fade(Ink, 0.85f), 0, 5);
            Text(turn, 126, hud.turn.text, Brass, 15, true, true);
        }
    }
}
