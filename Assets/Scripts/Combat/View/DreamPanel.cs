using System.Linq;
using Mysterious_Cards.Ability;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 这里仅收集预测意向。提交后再由规则统一验证、扣费和休眠。
    internal sealed class DreamPanel
    {
        internal readonly AbilityDefinition Entry;
        internal readonly string Title, Subtitle, Hint, Cancel;
        internal readonly string[] Labels;
        internal int Press = -1;
        internal static readonly Rect Back = new(632, 702, 176, 44);

        internal DreamPanel(AbilityDefinition entry, CombatText terms)
        {
            Entry = entry;
            Title = terms.Text("test.predictTitle");
            Subtitle = string.Format(terms.Text("test.predictSubtitle"), terms.Cost(entry.Cost));
            Hint = terms.ScryRates(entry);
            Cancel = terms.Text("test.cancel") + "    Esc";
            Labels = BattleRules.PredictionTypes.Select(t => terms.Text("test.predict" + t)).ToArray();
        }

        internal Rect Option(int index) => new(720 + (index - (Labels.Length - 1) / 2f) * 370 - 135, 291, 270, 350);
        internal int Hit(Vector2 point)
        {
            if (Back.Contains(point))
                return -2;
            for (int i = 0; i < Labels.Length; i++)
                if (Option(i).Contains(point))
                    return i;
            return -1;
        }
    }

    internal sealed partial class BoardOverlay
    {
        internal void DrawDream(Rect screen, DreamPanel panel, Vector2 pointer)
        {
            Shape(screen, Fade(new Color32(4, 8, 16, 255), 0.88f));
            var title = new Vector2(720, 182);
            Text(title, 610, panel.Title, Paper, 35, true);
            Text(title + Vector2.up * 52, 700, panel.Subtitle, Brass, 19, true);
            int hit = panel.Hit(pointer);
            for (int i = 0; i < panel.Labels.Length; i++)
            {
                var area = panel.Option(i);
                bool unit = BattleRules.PredictionTypes[i] == CardType.Unit;
                var accent = unit ? Brass : Violet;
                var edge = i == hit ? Paper : accent;
                if (i == hit)
                    Shape(Box(area.center, 282, 362), Fade(accent, 0.5f), 5, 9);
                Shape(area, Ink, 0, 6);
                Shape(area, edge, 2, 6);
                var picture = new Rect(area.x + 10, area.y + 10, 250, 248);
                var sprite = Artwork(unit ? "guard" : "ward");
                if (sprite)
                    DrawArtwork(picture, sprite, false, unit);
                Shape(picture, Fade(Ink, i == hit ? 0 : 0.16f));
                DrawCorners(picture, 19, edge);
                Line(new Vector2(area.x + 10, picture.yMax), new Vector2(area.xMax - 10, picture.yMax), edge);
                Diamond(new Vector2(area.center.x, picture.yMax), 13, edge);
                Text(area.center + Vector2.up * 128, 232, panel.Labels[i], edge, 27, true);
            }
            Text(new Vector2(720, 672), 612, panel.Hint, Silver, 16);
            Shape(DreamPanel.Back, hit == -2 ? Bronze : Ink, 0, 6);
            Shape(DreamPanel.Back, Brass, 1, 6);
            Text(DreamPanel.Back.center, 166, panel.Cancel, Paper, 17, true);
        }
    }
}
