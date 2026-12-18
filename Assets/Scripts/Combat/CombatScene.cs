using System;
using Mysterious_Cards.Combat;
using UnityEngine;

// 场景只持有本地图的配置、对局和视图。外部管理器负责决定何时开局和切换。
[DisallowMultipleComponent]
public class CombatScene : MonoBehaviour
{
    [Header("地图与初始布置")]
    public CombatSetup_SO setup;
    public string mapKey;
    public Transform boardRoot;
    public Transform unitRoot;

    [Header("棋盘显示")]
    public Shader boardShader;
    [Tooltip("此地图的背景和战区地砖共用一张底图。")] public Texture2D boardArtwork;
    public Shader courtShader;
    [Tooltip("地图两侧的环境粒子，留空关闭。")] public Shader moteShader;
    [InspectorName("以气泡替代星火")] public bool bubbles;
    [Tooltip("地砖宽度与平均纵深。在 45° 透视下逐排补偿纵深，靠近玩家的两排略微加高。")]
    public Vector2 cellSize = new(1.15f, 2.12f);
    public Color upper = new Color32(49, 38, 43, 255);
    public Color lower = new Color32(25, 51, 57, 255);
    public Color common = new Color32(39, 45, 52, 255);

    public BattleRules Battle { get; private set; }
    public BoardView View { get; private set; }

    public void Attach(Camera camera, BattleRules battle)
    {
        if (!boardRoot || !unitRoot || boardRoot.gameObject.scene != gameObject.scene ||
            unitRoot.gameObject.scene != gameObject.scene)
            throw new InvalidOperationException($"地图 {mapKey} 的棋盘和单位根节点必须在当前战斗场景内。");

        if (battle == null)
            throw new ArgumentNullException(nameof(battle));

        Detach();
        View = new BoardView(camera, boardRoot, unitRoot, cellSize, boardShader, upper, lower, common, this);
        try
        {
            foreach (var card in setup.cards)
                if (card && card.Artwork)
                    View.SetArtwork(card.CardId, card.Artwork);
            View.SetArtwork(CombatSetup_SO.HeroCardId, setup.heroArtwork);
            foreach (var hero in new[] { setup.p1Hero, setup.p2Hero })
            {
                View.Overlay.RegisterPortrait(hero.sequence);
                if (hero.sequence)
                    View.Overlay.RegisterPortrait(hero.sequence.NextSequence);
            }
            Bind(battle);
        }
        catch
        {
            Detach();
            throw;
        }
    }

    public void Bind(BattleRules battle)
    {
        if (View == null)
            throw new InvalidOperationException($"地图 {mapKey} 尚未接入战斗视图。");

        Battle = battle ?? throw new ArgumentNullException(nameof(battle));
        RefreshBoard();
    }

    // 本地轮流操作跟随行动方，联机和人机固定在本机席位。
    internal void RefreshBoard()
    {
        View.Sync(Battle);
    }

    public void Detach()
    {
        View?.Dispose();
        View = null;
        Battle = null;
    }

    private void OnDestroy()
    {
        Detach();
    }

#if UNITY_EDITOR
    // 直接投影配置，不实例化对象，也不修改场景或共享资产。
    private void OnDrawGizmos()
    {
        if (Application.isPlaying || cellSize.x <= 0 || cellSize.y <= 0)
            return;

        var geometry = new BoardGeometry(boardRoot ? boardRoot.position : transform.position, cellSize);
        var previous = Gizmos.color;
        void DrawCell(Rect rect, Color color)
        {
            var size = geometry.Size(rect, 0.065f);
            var position = geometry.World(rect.center, 0) - Vector3.up * (size.y / 2);
            Gizmos.color = color;
            Gizmos.DrawCube(position, size);
            Gizmos.color = Color.gray;
            Gizmos.DrawWireCube(position, size);
        }

        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            int row = cell / BoardState.Columns;
            Gizmos.color = row < BoardState.HomeRows ? upper :
                row >= BoardState.Rows - BoardState.HomeRows ? lower : common;
            var size = geometry.TileSize(cell);
            var center = geometry.Center(cell) - Vector3.up * (size.y / 2);
            Gizmos.DrawCube(center, size);
            Gizmos.color = Color.gray;
            Gizmos.DrawWireCube(center, size);
        }

        for (int side = 0; side < 2; side++)
        {
            for (int col = 0; col < BoardState.Columns; col++)
                DrawCell(geometry.PlayerCell(side, col), Color.Lerp(side == 0 ? upper : lower, Color.black, 0.45f));

            var center = geometry.PlayerCell(side, BoardState.Columns / 2);
            UnityEditor.Handles.Label(geometry.World(center.center, 0), $"P{side + 1}  场外英雄  ·  7 列共用");
        }

        void DrawUnit(int cell, int ownerId, int order, string title)
        {
            if (!BoardState.Contains(cell))
                return;

            var size = geometry.CardSize(cell);
            var position = geometry.Center(cell) + Vector3.up * size.y;
            Gizmos.color = ownerId == 0 ? new Color32(237, 147, 126, 255) : new Color32(108, 224, 201, 255);
            Gizmos.DrawCube(position - Vector3.up * (size.y / 2), size);
            UnityEditor.Handles.Label(position, $"P{ownerId + 1}  #{order}  {title}");
        }

        if (setup && setup.usePlacement && setup.placement != null)
        {
            for (int i = 0; i < setup.placement.Length; i++)
            {
                var entry = setup.placement[i];
                if (!entry.card)
                    continue;

                DrawUnit(BoardState.Index(entry.row, entry.column), entry.ownerId, i + 1, entry.card.CardId);
            }
        }

        Gizmos.color = previous;
    }
#endif
}
