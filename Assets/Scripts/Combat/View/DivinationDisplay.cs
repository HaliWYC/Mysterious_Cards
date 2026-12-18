using UnityEngine;
using Notice = Mysterious_Cards.Combat.DivinationNotices.Notice;

namespace Mysterious_Cards.Combat
{
    internal sealed partial class BoardOverlay
    {
        // 发动提醒只在空闲时借用战场中央，结算由独立的全屏层接管。
        internal void DrawDivinations(Rect screen, DivinationNotices feed, CombatText terms, int viewer, bool allowBanner)
        {
            var reading = feed.Reading(viewer);
            var gold = feed.Gold(viewer);
            var harm = feed.Harm(viewer);
            var recent = reading != null && (gold == null || reading.Age <= gold.Age) ? reading : gold;
            if (harm != null && (recent == null || harm.Age <= recent.Age))
                recent = harm;
            bool incoming = allowBanner && recent != null && recent.Age < DivinationNotices.AlertSeconds;
            var center = screen.center - Vector2.up * 139;
            // 右上角有牌堆和菜单。多种预言并存时，将额外提醒放在秒表下方。
            int slot = 0;
            Draw(reading);
            Draw(gold);
            Draw(harm);

            void Draw(Notice notice)
            {
                if (notice == null)
                    return;
                bool banner = incoming && recent == notice;
                var side = new Vector2(screen.xMax - 168, screen.center.y + (slot == 0 ? -151 : slot == 1 ? 116 : 190));
                DrawWarning(notice, terms, banner, center, side);
                if (!banner)
                    slot++;
            }
        }

        private void DrawReadingSeal(Notice notice, Vector2 seal)
        {
            if (notice.Dream)
                DrawAbilitySeal(seal, "dream", Violet);
            else
            {
                Disc(seal, 28, Ink);
                Disc(seal, 28, Fade(Brass, 0.09f));
                Disc(seal, 28, Fade(Brass, 0.72f), 1);
                // 吊坠只表示是否启示，不能把奇偶选项当作占卜图标。
                DrawOmen(notice.Revealed > 0 ? RevelationPanel.Reveal : RevelationPanel.Normal, seal, 49, 1);
            }
        }

        private void DrawWarning(Notice notice, CombatText terms, bool banner, Vector2 center, Vector2 side)
        {
            var at = banner ? center : side;
            var box = Box(at, banner ? 516 : 302, banner ? 96 : 68);
            var accent = notice.Gold ? Brass : notice.Harm ? Coral : Violet;
            Shape(box, Fade(Ink, 0.97f), 0, 7);
            Shape(box, accent, banner ? 2 : 1.5f, 7);
            if (banner)
                DrawCorners(box, 13, Brass);
            DrawReadingSeal(notice, new Vector2(box.xMin + (banner ? 57 : 39), box.center.y));
            string name = terms.Text("test." + notice.Name);
            if (banner)
                name = string.Format(terms.Text("test.readingIncoming"), name);
            string hint;
            if (notice.Dream)
                hint = terms.Text("test.dreamThreat");
            else
            {
                string status = notice.Count == 1 ? terms.RevelationStatus(notice.Revealed > 0) :
                    string.Format(terms.Text("test.forecastCount"), notice.Count, notice.Revealed);
                hint = status + "  ·  " + terms.Text(notice.Gold ? "test.goldThreat" :
                    notice.Harm ? "test.harmThreat" : "test.awaitReading");
            }
            float width = banner ? 394 : 214;
            var textAt = at + Vector2.right * (banner ? 41 : 30);
            Text(textAt - Vector2.up * (banner ? 16 : 13), width, name, accent, banner ? 26 : 19, true);
            Text(textAt + Vector2.up * (banner ? 17 : 13), width, hint, Paper, banner ? 18 : 15);
        }

        // 整批只拉下一次幕布。最后一张在等待联机确认时保留，避免战场闪回。
        internal void DrawDivinationResult(Rect screen, DivinationNotices feed, CombatText terms, BattleRules battle)
        {
            var notice = feed.Current;
            if (notice == null)
                return;
            float rise = Mathf.SmoothStep(0, 1, notice.Age / 0.26f);
            float progress = Mathf.Clamp01(notice.Age / DivinationNotices.ResultSeconds);
            var accent = notice.Hit ? Jade : Coral;
            Shape(screen, Fade(Ink, feed.ResultIndex == 0 ? 0.54f + 0.24f * rise : 0.78f));
            DrawReadingCard(screen.center - Vector2.up * 113, notice, accent, rise);

            var at = screen.center + Vector2.up * 82;
            var box = Box(at, 580, 198);
            Shape(box, Ink, 0, 7);
            Shape(box, Bronze, 1.5f, 7);
            DrawCorners(box, 17, Brass);
            DrawReadingSeal(notice, new Vector2(at.x, box.yMin));
            for (int side = -1; side <= 1; side += 2)
            {
                var d = Vector2.right * side;
                var edge = at + d * (box.width / 2);
                var end = edge + d * (28 + 55 * rise);
                Line(edge, end, Brass, 1.5f);
                Diamond(edge, 21, Ink);
                Diamond(edge, 21, Brass, 1.5f);
                Diamond(edge, 11, accent);
                Diamond(end, 6, Brass);
            }

            var fact = notice.Fact;
            string header = terms.OwnerName(fact.PlayerId) + "  ·  " + terms.Text("test." + notice.Name);
            if (!notice.Dream)
                header += "  ·  " + terms.RevelationStatus(fact.UsedRevelation);
            Text(at - Vector2.up * 44, 528, header, Brass, 22, true);
            Text(at + Vector2.up * 3, 528, terms.Text(notice.Hit ? "test.readingSuccess" : "test.readingFailure"),
                accent, 42, true, true);
            Paragraph(Box(at + Vector2.up * 54, 528, 52), ResultDetail(notice, terms, battle), Paper, 21);

            var start = new Vector2(box.xMin + 21, box.yMax - 1);
            var cursor = start + Vector2.right * ((box.width - 42) * progress);
            if (progress > 0)
                Line(start, cursor, accent, 3);
            Diamond(cursor, 7, accent);
            string status = feed.Waiting ? terms.Text("test.readingWait") :
                feed.ResultCount > 1 ? $"{feed.ResultIndex + 1} / {feed.ResultCount}" : null;
            if (status != null)
                Text(at + Vector2.up * 129, 520, status, Paper, 18, true, true);
        }

        // 只用占卜能力的固定配图，不展示猜测内容或任何候选牌。
        private void DrawReadingCard(Vector2 at, Notice notice, Color accent, float rise)
        {
            var art = Artwork(notice.Name switch
            {
                "readHand" => "insight",
                "pendulum" => "veil",
                _ => notice.Name
            });
            if (!art)
                art = Artwork(CombatSetup_SO.HeroCardId);

            float radius = 105 + 37 * rise;
            Disc(at, radius, Fade(accent, 0.09f));
            Disc(at, radius, Fade(Brass, 0.65f), 1.5f);
            Disc(at, radius - 10, Fade(Brass, 0.35f), 1);
            for (int i = 0; i < 12; i++)
            {
                float angle = (i + rise) * Mathf.PI / 6;
                var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Line(at + d * (radius - 15), at + d * radius, Brass, 1.5f);
                Diamond(at + d * radius, 6, accent);
            }
            var face = PortraitBox(at + Vector2.up * (34 * (1 - rise)), 214);
            var frame = Box(face.center, face.width + 12, face.height + 12);
            Shape(frame, Ink);
            Shape(frame, Brass, 2);
            if (art)
                DrawArtwork(face, art, false);
            else
                DrawAbilitySeal(face.center, notice.Name, accent);
            DrawCorners(face, 13, Brass);
        }

        private static string ResultDetail(Notice notice, CombatText terms, BattleRules battle)
        {
            string T(string key) => terms.Text("test." + key);
            var fact = notice.Fact;
            string effect;
            if (notice.Protected)
                effect = T("failureProtected");
            else if (notice.Harm)
                effect = terms.HarmOutcome(fact, battle);
            else if (notice.Dream)
                effect = string.Format(T(notice.Hit ? "dreamCounter" : "dreamPenalty"),
                    T("predict" + fact.EntryId), terms.OwnerName(notice.Hit ? 1 - fact.PlayerId : fact.PlayerId));
            else if (notice.Gold)
            {
                effect = notice.Armor > 0 ? string.Format(T("goldHit"), notice.Armor) : "";
                if (!notice.Hit)
                    effect = T(fact.Gold < 0 ? "goldLoss" : "goldKept");
                else if (fact.UsedRevelation)
                    effect += (effect.Length > 0 ? " · " : "") + T("goldHitDraw");
            }
            else if (notice.Hit)
                effect = "";
            else if (notice.Name == "pendulum")
                effect = T(fact.UsedRevelation ? "deckUnchanged" : "deckShuffled");
            else if (notice.Name == "readHand")
                effect = T("noSeal");
            else
                effect = "";

            // 危机占卜失败的 Amount 是临时移动力，不是消化进度。
            if (fact.Amount != 0 && fact.Kind != BattleEventType.HarmFailed)
                return (effect.Length > 0 ? effect + " · " : "") + T("digestionProgress") + " " + fact.Amount.ToString("+0;-0");
            return effect.Length > 0 ? effect : T("digestionUnchanged");
        }
    }
}
