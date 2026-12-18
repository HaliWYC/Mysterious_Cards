using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 所有位置相对实际窗口，角落信息随行动方切换，文字和头像始终朝上。
    internal sealed partial class BoardOverlay
    {
        internal void DrawTable(Rect screen, BattleRules battle, CombatHud hud, Vector2 pointer, bool menu,
            Font font)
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

            UpdateDraw();
            for (int id = 0; id < 2; id++)
            {
                bool lower = id == battle.ViewerId;
                var pile = DeckCenter(screen, lower);
                DrawPlayer(new Vector2(screen.xMin + 57, pile.y), id, battle, hud.players[id], pointer);
                if (lower && !battle.IsFinished && battle.Hero(id).IsOffBoard && HeroPortrait(screen).Contains(pointer))
                    Shape(HeroPortrait(screen), Brass, 2, 4);
                DrawDeck(pile, hud.cardBack, battle.Player(id), lower);
            }

            if (!battle.IsFinished && AdvanceLabel != null && !battle.HasPendingScry)
            {
                var badge = AdvancementBadge(screen);
                bool hover = OverPotion(screen, pointer);
                Shape(badge, hover ? Paper : Brass, 0, 5);
                Text(badge.center, 116, AdvanceLabel, Ink, 15, true);
            }
        }

        private static void Disc(Vector2 center, float radius, Color color, float border = 0)
        {
            Shape(Box(center, radius * 2, radius * 2), color, border, radius);
        }

        internal static Rect HeroPortrait(Rect screen, bool lower = true) =>
            Box(new Vector2(screen.xMin + 57, DeckCenter(screen, lower).y), 78, 99);

        internal bool ScryReady { get; set; }
        internal string AdvanceLabel { get; set; }
        internal static Rect AdvancementBadge(Rect screen) =>
            Box(new Vector2(screen.xMin + 125, screen.yMax - 138), 124, 28);

        internal static bool OverPotion(Rect screen, Vector2 point) =>
            Box(new Vector2(screen.xMin + 125, screen.yMax - 53), 50, 62).Contains(point) ||
            AdvancementBadge(screen).Contains(point);

        private void DrawPlayer(Vector2 center, int id, BattleRules battle, PlayerHud panel, Vector2 pointer)
        {
            var hero = battle.Hero(id);
            var team = TeamColor(id);
            var side = center + Vector2.right * 120;
            var panelBox = Box(side, 170, 99);
            Shape(panelBox, Fade(Ink, 0.92f), 0, 6);
            Shape(panelBox, Fade(Brass, 0.38f), 1, 6);
            Shape(Box(center, 78, 99), Ink, 0, 4);
            Shape(Box(center, 78, 99), team, 3, 4);
            var face = Box(center, 68, 89);
            DrawPortrait(face, hero.Card, Brass);
            DrawPortraitEffects(face, hero, avatar: true);
            if (hero.AdvancingTurns > 0)
            {
                Shape(face, Fade(Ink, 0.50f));
                DrawAdvancingClock(face.center, hero.AdvancingTurns);
            }
            else if (hero.IsDreaming)
            {
                Shape(face, Fade(Ink, 0.45f));
                DrawAbilitySeal(face.center, "dream", Violet);
            }
            bool own = battle.ViewerId == id;
            if (own && !battle.IsFinished && hero.HasScryLeft)
            {
                var gem = face.center + new Vector2(26, -36);
                Disc(gem, 10, Ink);
                Diamond(gem, 10, ScryReady ? Violet : Silver, ScryReady ? 0 : 1.5f);
                if (ScryReady)
                    Diamond(gem, 4, Paper);
            }
            DrawSideTag(center + Vector2.up * 46, panel.playerName.text, team, team, 1.5f);
            var line = side - Vector2.up * 19;
            Shape(Box(line, 148, 4), Ink);
            float hp = hero.MaxHealth > 0 ? Mathf.Clamp01((float)hero.CurrentHealth / hero.MaxHealth) : 0;
            Shape(new Rect(line.x - 74, line.y - 2, 148 * hp, 4), team);
            bool armored = hero.CurrentArmor > 0;
            Text(side + new Vector2(-47, -34), 55, panel.heroLabel.text, Brass, 15, true);
            Text(side + new Vector2(armored ? 14 : 36, -34), 68, panel.heroHealth.text, panel.heroHealth.color, 17, true);
            if (armored)
                DrawStat(CombatSymbol.Armor, side + new Vector2(63, -34), 25, hero.CurrentArmor, Paper);

            var row = side + Vector2.up * 5;
            bool digesting = hero.DigestionLimit > 0;
            if (digesting)
            {
                var bottle = row - Vector2.right * 52;
                if (own && AdvanceLabel != null)
                    Shape(Box(bottle + Vector2.up * 8, 50, 63), Brass, 1.5f, 8);
                DrawResource(bottle, ResourceIcon.Potion, panel.Digestion, Violet, own, pointer);
            }
            DrawResource(row - Vector2.right * (digesting ? 0 : 37), ResourceIcon.Coins, panel.Gold, Brass, own, pointer,
                panel.GoldBonus);
            DrawResource(row + Vector2.right * (digesting ? 52 : 37), ResourceIcon.Mind, panel.Spirit, Jade, own, pointer);
            if (digesting)
            {
                var player = battle.Player(id);
                var centerPoint = row + new Vector2(132, 12);
                Shape(Box(centerPoint, 83, 63), Fade(Ink, 0.94f), 0, 6);
                Shape(Box(centerPoint, 83, 63), Fade(Brass, 0.45f), 1, 6);
                Crystals(centerPoint - Vector2.up * 11, player.Revelation, player.MaxRevelation);
                Text(centerPoint + Vector2.up * 13, 73, RevelationLabel + " " +
                    player.Revelation + "/" + player.MaxRevelation, Brass, 14, true);
            }
        }

        internal string RevelationLabel { get; set; }

        private static readonly Vector2 DeckSize = PortraitSize(93);
        private static Vector2 DeckCenter(Rect screen, bool lower) =>
            new(screen.xMax - 61, lower ? screen.yMax - 66 : screen.yMin + 66);
        private static float DeckAngle(bool lower) => lower ? 7 : -7;

        private void DrawDeck(Vector2 center, Texture2D back, PlayerState player, bool lower)
        {
            // 仅同步画面上的计数。牌离堆时减一，抵达扇面时加一。
            int deckCount = player.DeckCount + PendingOverflow(lower);
            int handCount = player.Hand.Count;
            int draws = lower ? OwnDraws : OtherDraws;
            for (int i = 0; i < draws; i++)
            {
                float progress = DrawProgress(i);
                if (progress <= 0)
                    deckCount++;
                if (progress < 1)
                    handCount--;
            }

            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, DeckAngle(lower)), Vector3.one);
            for (int i = Mathf.CeilToInt(deckCount / 6f); i > 0; i--)
            {
                var layer = Box(new Vector2(i * 0.7f, 2 * i), DeckSize.x, DeckSize.y);
                Shape(layer, Ink);
                Shape(layer, Bronze, 1);
            }
            var face = Box(Vector2.zero, DeckSize.x, DeckSize.y);
            Shape(face, Ink);
            if (deckCount > 0 && back)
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
            Text(count, 26, deckCount.ToString(), deckCount == 0 ? Coral : Paper, 16, true);
            var hand = center - Vector2.right * 90;
            Shape(Box(hand, 78, 31), Fade(Ink, 0.8f), 0, 4);
            Text(hand, 74, handCount + " / " + player.HandLimit,
                handCount == player.HandLimit ? Coral : Paper, 17, true, true);
        }

        private static Vector2 WatchCenter(Rect screen) => new(screen.xMax - 88, screen.center.y);
        // 下沿铭牌与表盘共用一个结束回合按钮。
        internal static Rect TurnButton(Rect screen) => Box(WatchCenter(screen) + Vector2.up * 7, 108, 124);

        // 表心和秒针轴分别在各自原图的 55.5% 和 83.9% 高度。
        internal void DrawTurn(Rect screen, Vector2 pointer, CombatHud hud, TurnDisplay time,
            bool local, bool choosing)
        {
            var center = WatchCenter(screen);
            bool enabled = !choosing && local && hud.endTurn.button.interactable;
            bool focus = enabled && TurnButton(screen).Contains(pointer);
            float scale = focus ? 1.045f : 1f;
            float size = 141 * scale;
            var face = new Rect(center.x - size * 0.5f, center.y - size * 0.555f, size, size);
            Disc(center + Vector2.up * 4, 58, Fade(Color.black, 0.54f));
            var dial = hud.TurnDial;
            Color accent = local ? Jade : Coral;
            Color trim = time.Urgent ? Danger : Brass;
            if (dial && hud.turnWatch)
            {
                dial.SetFloat("_Sweep", time.Progress);
                dial.SetFloat("_GearTurns", time.GearTurns);
                dial.SetFloat("_Unwind", time.Unwind);
                dial.SetFloat("_Urgency", time.Urgency);
                dial.SetColor("_Arc", time.Urgent ? Danger : accent);
                Graphics.DrawTexture(face, hud.turnWatch, new Rect(0, 0, 1, 1), 0, 0, 0, 0, Color.white, dial);
            }
            else
            {
                Disc(center, 52, Color.Lerp(Ink, new Color32(110, 17, 24, 255), time.Urgency));
                Disc(center, 52, trim, 2);
            }

            if (!choosing)
            {
                var plaque = Box(center + Vector2.up * 56, 102, 26);
                Shape(plaque, Fade(Ink, 0.96f), 0, 5);
                Shape(plaque, focus ? Paper : trim, 1.5f, 5);
                Text(plaque.center, 94, hud.endTurn.title.text, Fade(Paper, focus ? 1 : 0.80f), 15, true);
            }

            if (time.Timed && hud.turnNeedle)
            {
                var matrix = GUI.matrix;
                var color = GUI.color;
                GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, 360 * time.Progress),
                    Vector3.one * scale);
                // 屏幕坐标的 Y 轴向下，正角度即顺时针。警示时用亮珊瑚色区分秒针与深红的机芯。
                if (time.Urgent)
                    GUI.color = new Color(1, 0.50f, 0.47f, 1);
                GUI.DrawTexture(new Rect(-39, -44.47f, 78, 53), hud.turnNeedle);
                GUI.color = color;
                GUI.matrix = matrix;
                Disc(center, 4.4f, Ink);
                Disc(center, 3.1f, trim);
            }
            var turn = center - Vector2.up * 94;
            Shape(Box(turn, 136, 28), Fade(Ink, 0.88f), 0, 5);
            Text(turn, 126, hud.turn.text, accent, 15, true, true);
        }

        internal void DrawFirstPlayer(Rect screen, BattleRules match, CombatText terms)
        {
            string caption = terms.Text(!match.FixedViewer.HasValue ? "test.pickOrder" :
                match.LocalTurn ? "test.ownFirst" : "test.enemyFirst");
            // 开局选牌时固定在标题上方，未轮到选择的玩家也能看到顺序。
            var center = new Vector2(screen.center.x, screen.yMin + 27);
            Shape(Box(center, 326, 40), Fade(Ink, 0.95f), 0, 6);
            Shape(Box(center, 326, 40), Fade(Brass, 0.72f), 1, 6);
            Diamond(center - Vector2.right * 144, 9, Brass);
            Diamond(center + Vector2.right * 144, 9, Brass);
            Text(center, 262, caption, match.LocalTurn ? Jade : Coral, 22, true, true);
        }

        internal void DrawTurnBanner(Rect screen, BattleRules match, TurnDisplay time, CombatText terms)
        {
            float age = (float)time.BannerAge;
            const float duration = 1.65f;
            if (age >= duration)
                return;
            float alpha = Mathf.SmoothStep(0, 1, Mathf.Min(age / 0.16f, (duration - age) / 0.34f));
            var center = screen.center + Vector2.up * (1 - alpha) * (age < 0.2f ? 10 : -10);
            string title = terms.Text(match.LocalTurn ? "test.ownTurn" : "test.enemyTurn");
            string sub = terms.Text("test.turn") + " " + match.TurnNumber;
            // 同屏两位玩家都从己方视角操作，还需要知道轮到先手还是后手。
            if (!match.FixedViewer.HasValue)
                sub += "  ·  " + terms.Text(match.TurnNumber % 2 == 1 ? "test.firstSeat" : "test.secondSeat");
            else if (match.TurnNumber == 1)
                sub = terms.Text(match.LocalTurn ? "test.ownFirst" : "test.enemyFirst");
            var accent = match.LocalTurn ? Jade : Coral;
            var saved = GUI.color;
            GUI.color = Fade(saved, alpha);
            float reach = 198 + 25 * alpha;
            Shape(Box(center, reach * 2, 94), Fade(Ink, 0.93f), 0, 8);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 d = Vector2.right * side;
                var edge = center + d * reach;
                Line(center + Vector2.up * (side * 45) - Vector2.right * (reach - 12),
                    center + Vector2.up * (side * 45) + Vector2.right * (reach - 12), Brass, 1.5f);
                Line(edge + d * 12, edge + d * 68, Fade(Brass, 0.84f), 2);
                Diamond(edge, 22, Ink);
                Diamond(edge, 22, Brass, 2);
                Diamond(edge, 11, accent);
                Diamond(edge + d * 73, 6, Brass);
                Line(center + Vector2.up * 23 + d * 72, center + Vector2.up * 23 + d * 132, Fade(Brass, 0.55f));
            }
            Text(center - Vector2.up * 12, 386, title, accent, 36, true, true);
            Text(center + Vector2.up * 22, 139, sub, Brass, 18, true);
            GUI.color = saved;
        }
    }
}
