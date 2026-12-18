using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 只把已有预览结果传给地砖。索引始终对应 BoardState，换边不改变目标。
    internal sealed class TileFeedback
    {
        private enum Mark { None, Hover, Legal, Enemy, Selected, Blocked, Landing, Burning, FireArea, FireCenter }

        private static readonly int Highlight = Shader.PropertyToID("_TileHighlight");
        private static readonly int Focus = Shader.PropertyToID("_TileFocus");
        private static readonly int Blocked = Shader.PropertyToID("_TileBlocked");
        private static readonly int FirePhase = Shader.PropertyToID("_FirePhase");
        private readonly MaterialPropertyBlock properties = new();
        private readonly Renderer[] tiles;
        private readonly (Mark mark, bool focus, bool burning)[] applied;

        public TileFeedback(Renderer[] tiles)
        {
            this.tiles = tiles;
            applied = new (Mark, bool, bool)[tiles.Length];
        }

        // Alpha 控制石面染色比例。卡牌占据绝大部分格面，外沿强度由材质单独控制。
        private static Color32 Tint(Mark mark) => mark switch
        {
            Mark.Hover => new Color32(237, 231, 218, 19),
            Mark.Legal => new Color32(108, 224, 201, 40),
            Mark.Enemy => new Color32(250, 111, 96, 38),
            Mark.Landing => new Color32(255, 195, 83, 75),
            Mark.Selected => new Color32(234, 191, 120, 46),
            Mark.Blocked => new Color32(255, 72, 62, 49),
            Mark.Burning => new Color32(217, 76, 32, 6),
            Mark.FireArea => new Color32(255, 111, 42, 59),
            Mark.FireCenter => new Color32(255, 194, 76, 99),
            _ => default
        };

        public void Refresh(int currentPlayer, UnitView[] views, int selected, int hover,
            ISet<int> legal, ISet<int> chosen, int blocker, UnitState selectedUnit, int landing, BoardFire fire)
        {
            int returning = selectedUnit != null && selectedUnit.IsOffBoard ? selectedUnit.ReturnCell : -1;
            for (int i = 0; i < tiles.Length; i++)
            {
                bool focus = i == hover;
                bool burning = fire.IsBurning(i);
                Mark mark;
                if (i == fire.Center)
                    mark = Mark.FireCenter;
                else if (fire.Preview.Contains(i))
                    mark = Mark.FireArea;
                else if (i == landing)
                    mark = Mark.Landing;
                else if (i == blocker || (i == returning && views[i]))
                    mark = Mark.Blocked;
                else if (i == selected || i == returning || chosen?.Contains(i) == true)
                    mark = Mark.Selected;
                else if (legal?.Contains(i) == true)
                    mark = views[i] && views[i].State.IsAttackTargetFor(currentPlayer) ? Mark.Enemy : Mark.Legal;
                else
                    mark = focus ? Mark.Hover : burning ? Mark.Burning : Mark.None;

                Apply(i, mark, focus, burning);
            }
        }

        private void Apply(int i, Mark mark, bool focus, bool burning)
        {
            if (applied[i] == (mark, focus, burning))
                return;
            applied[i] = (mark, focus, burning);
            if (mark == Mark.None)
            {
                tiles[i].SetPropertyBlock(null);
                return;
            }

            properties.SetColor(Highlight, Tint(mark));
            properties.SetFloat(Focus, focus ? 1 : 0);
            properties.SetFloat(Blocked, mark == Mark.Blocked ? 1 : 0);
            properties.SetFloat(FirePhase, burning ? 1 + i * 2.399963f : 0);
            tiles[i].SetPropertyBlock(properties);
        }
    }
}
