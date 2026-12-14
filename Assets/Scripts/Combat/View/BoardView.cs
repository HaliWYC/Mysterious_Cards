using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Mysterious_Cards.Combat
{
    public sealed class BoardView : IDisposable
    {
        private readonly Camera camera;
        private readonly BoardGeometry geometry;
        private readonly Transform root;
        private readonly Transform ground;
        private readonly Transform[] motes;
        private readonly List<Material> surfaces = new();
        private Rect viewport;
        private readonly Mesh tile;
        private readonly Renderer[] tiles = new Renderer[BoardState.Size];
        private readonly TileFeedback tileFeedback;
        private readonly Font numberFont;
        internal int LandingCell { get; private set; } = -1;
        internal Rect HeldBounds { get; private set; }
        private readonly Transform[] players = new Transform[2];
        private readonly Transform poolRoot;
        private readonly List<Material> materials = new();
        private readonly Material[] faces;
        private readonly BoardOverlay overlay = new();
        internal BoardOverlay Overlay => overlay;
        private readonly TargetArrow aim;

        private readonly Rect[] cells = new Rect[BoardState.Size];
        private readonly Rect[] slots = new Rect[2 * BoardState.Columns];
        private readonly Transform[] slotAnchors = new Transform[2 * BoardState.Columns];
        private readonly Rect[] cards = new Rect[BoardState.Size];
        private readonly UnitView[] views = new UnitView[BoardState.Size];
        private readonly Stack<UnitView> pool = new();
        private BoardState boundBoard;
        private int viewCount;
        private bool disposed;

        public BoardView(Camera camera, Transform parent, Vector2 cellSize, Shader shader = null)
            : this(camera, parent, parent, cellSize, shader, new Color32(49, 38, 43, 255),
                new Color32(25, 51, 57, 255), new Color32(39, 45, 52, 255))
        {
        }

        public BoardView(Camera camera, Transform boardRoot, Transform unitRoot, Vector2 cellSize,
            Shader shader, Color upper, Color lower, Color common, CombatScene map = null)
        {
            if (!camera)
                throw new ArgumentNullException(nameof(camera));
            if (!boardRoot || !unitRoot || boardRoot.gameObject.scene != unitRoot.gameObject.scene)
                throw new ArgumentException("棋盘和单位根节点必须在同一场景。");

            if (!shader)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader)
                throw new InvalidOperationException("棋盘缺少可用的 Shader。");

            this.camera = camera;
            geometry = new BoardGeometry(boardRoot.position, cellSize);
            try
            {
                root = Group("Board", boardRoot);
                var outline = Group("Target Arrow", root);
                aim = new TargetArrow(geometry, outline, Group("Ribbon", outline),
                    CreateMaterial(shader, new Color32(9, 15, 23, 255)), CreateMaterial(shader, Color.white));
                players[0] = Group("P1", unitRoot);
                players[1] = Group("P2", unitRoot);
                poolRoot = Group("Pool", unitRoot);
                poolRoot.gameObject.SetActive(false);

                var artwork = map ? map.boardArtwork : null;
                var courtShader = map ? map.courtShader : null;
                if (map && map.moteShader)
                {
                    var light = map.bubbles ? new Color32(139, 255, 240, 255) : new Color32(255, 200, 102, 255);
                    var glow = CreateMaterial(map.moteShader, light);
                    glow.SetFloat("_Bubbles", map.bubbles ? 1 : 0);
                    motes = new[] { Group("Left Motes", root), Group("Right Motes", root) };
                    CourtMotes.Create(motes[0], glow, map.bubbles, -1);
                    CourtMotes.Create(motes[1], glow, map.bubbles, 1);
                }

                Material Surface(Color color, bool backdrop = false)
                {
                    if (!courtShader || !courtShader.isSupported || !artwork)
                        return CreateMaterial(shader, color);
                    var material = CreateMaterial(courtShader, color);
                    material.mainTexture = artwork;
                    material.SetFloat("_Backdrop", backdrop ? 1 : 0);
                    surfaces.Add(material);
                    return material;
                }

                tile = CourtTile.Create();
                var upperMaterial = Surface(upper);
                var lowerMaterial = Surface(lower);
                var commonMaterial = Surface(common);
                faces = new[]
                {
                    CreateMaterial(shader, new Color32(77, 46, 47, 255)),
                    CreateMaterial(shader, new Color32(23, 70, 71, 255))
                };

                Color table = new Color32(16, 27, 37, 255);
                var basePlate = Block(root, "Base", BoardGeometry.Table, BoardGeometry.GroundHeight, 0.23f);
                ground = basePlate.transform;
                basePlate.sharedMaterial = Surface(table, true);
                numberFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                for (int side = 0; side < 2; side++)
                {
                    var rowRoot = Group($"P{side + 1} Slots", root);
                    for (int column = 0; column < BoardState.Columns; column++)
                    {
                        var rect = geometry.PlayerCell(side, column);
                        // 场外保留可调试的目标位置，英雄标志由覆盖层绘制。
                        var anchor = Block(rowRoot, $"Player Slot ({side}, {column})", rect, 0, 0.065f);
                        anchor.enabled = false;
                        slotAnchors[side * BoardState.Columns + column] = anchor.transform;
                    }
                }

                for (int row = 0; row < BoardState.Rows; row++)
                {
                    var rowRoot = Group($"Row {row}", root);
                    var surface = row < BoardState.HomeRows ? upperMaterial :
                        row >= BoardState.Rows - BoardState.HomeRows ? lowerMaterial : commonMaterial;
                    for (int column = 0; column < BoardState.Columns; column++)
                    {
                        var piece = Group($"Cell ({row}, {column})", rowRoot);
                        piece.gameObject.AddComponent<MeshFilter>().sharedMesh = tile;
                        var renderer = piece.gameObject.AddComponent<MeshRenderer>();
                        tiles[BoardState.Index(row, column)] = renderer;
                        renderer.sharedMaterial = surface;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        renderer.receiveShadows = false;
                    }
                }
                tileFeedback = new TileFeedback(tiles);
            }
            catch
            {
                Dispose();
                throw;
            }

            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(12, 21, 31, 255);
            ProjectBoard();
        }

        internal int ViewerId => geometry.ViewerId;

        // 规则编号也是数组下标。换边重新分配各排纵深，保留地砖、单位实例和对象池。
        private void ProjectBoard()
        {
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = geometry.Cell(i);
                cards[i] = geometry.CardBounds(i);
                var piece = tiles[i].transform;
                piece.position = geometry.Center(i);
                piece.localScale = geometry.TileSize(i);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = geometry.PlayerCell(i / BoardState.Columns, i % BoardState.Columns);
                PlaceBlock(slotAnchors[i], slots[i], 0, 0.065f);
            }

            if (motes != null)
            {
                CourtMotes.Place(motes[0], geometry, -1);
                CourtMotes.Place(motes[1], geometry, 1);
            }

            // 窗口尺寸相同时也需要重新计算底板的可见区域和材质投影。
            viewport = default;
            var scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
            Layout(scale, (new Vector2(Screen.width, Screen.height) - new Vector2(1440, 900) * scale) / 2);
        }

        private Material CreateMaterial(Shader shader, Color color)
        {
            var material = new Material(shader) { color = color };
            materials.Add(material);
            return material;
        }

        public void Layout(float scale, Vector2 offset)
        {
            if (disposed || !camera || scale <= 0)
                return;

            geometry.Layout(camera, scale, offset);
            var area = new Rect(-offset / scale, new Vector2(Screen.width, Screen.height) / scale);
            if (viewport == area)
                return;

            viewport = area;
            geometry.FitGround(ground, viewport);
            foreach (var material in surfaces)
                geometry.ConfigureSurface(material, viewport);
        }

        private static Transform Group(string name, Transform parent)
        {
            return Place(new GameObject(name), parent);
        }

        // 切图时目标场景可能还未成为活动场景。先将新对象移入对应场景，再挂到父级。
        private static Transform Place(GameObject item, Transform parent)
        {
            var scene = parent.gameObject.scene;
            if (item.scene != scene)
                SceneManager.MoveGameObjectToScene(item, scene);

            item.transform.SetParent(parent, false);
            return item.transform;
        }

        private Renderer Block(Transform parent, string name, Rect rect, float top, float depth)
        {
            var renderer = Block(parent, name);
            PlaceBlock(renderer.transform, rect, top, depth);
            return renderer;
        }

        private static Renderer Block(Transform parent, string name)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            Place(block, parent);
            var collider = block.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = block.GetComponent<Renderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void PlaceBlock(Transform block, Rect rect, float top, float depth)
        {
            block.localScale = geometry.Size(rect, depth, top);
            block.position = geometry.World(rect.center, top) - Vector3.up * (depth / 2);
        }

        public Vector2 Center(int cell) => CardBounds(cell).center;
        public Vector2 PlayerCenter(int side, int column) => geometry.PlayerCell(side, column).center;

        internal bool AimVisible => !disposed && aim.Visible;
        internal bool AimValid => AimVisible && aim.Valid;
        internal TargetArrow Aim => aim;
        internal bool ContainsCard(int cell, Vector2 point) => geometry.ContainsCard(cell, point);
        internal Rect CardBounds(int cell) =>
            BoardState.IsReserve(cell) ? slots[cell - BoardState.Size] : cards[cell];

        internal void ShowAim(int source, Vector2 point, int hover, bool valid, bool friendly)
        {
            if (disposed || !BoardState.Contains(source) || source == hover)
            {
                HideAim();
                return;
            }

            // 命中范围仍是整格。只吸附到实际单位，空格预览继续跟随指针。
            Rect? target = BoundAt(hover) != null ? CardBounds(hover) : null;
            aim.Show(cards[source], target, point, valid, friendly);
        }

        internal void HideAim() => aim?.Hide();

        public int HitTest(Vector2 point, bool includeGaps = false, int withdrawalOwner = -1)
        {
            int cell = geometry.HitTest(point, includeGaps);
            if (cell >= 0)
                return cell;

            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Contains(point) && (BoundAt(BoardState.Size + i) != null ||
                    i / BoardState.Columns == withdrawalOwner))
                    return BoardState.Size + i;

            return -1;
        }

        public UnitState BoundAt(int cell)
        {
            if (BoardState.IsReserve(cell))
                return boundBoard?.TargetAt(cell);
            return BoardState.Contains(cell) && views[cell] ? views[cell].State : null;
        }

        public int ViewIdAt(int cell) => BoardState.Contains(cell) && views[cell] ? views[cell].Id : 0;

        private UnitView Acquire()
        {
            while (pool.Count > 0)
            {
                var view = pool.Pop();
                if (view)
                    return view;
            }

            var renderer = Block(poolRoot, "Card");
            var created = renderer.gameObject.AddComponent<UnitView>();
            created.Initialize(++viewCount, renderer, new BoardCard(renderer.transform, camera, overlay, numberFont));
            return created;
        }

        private void Release(int cell)
        {
            if (!views[cell])
                return;

            views[cell].Unbind(poolRoot);
            pool.Push(views[cell]);
            views[cell] = null;
        }

        public void Rebind(BoardState board)
        {
            ClearFeedback();
            for (int i = views.Length - 1; i >= 0; i--)
                Release(i);

            Sync(board);
        }

        public void Sync(BoardState board) => Sync(board, ViewerId);

        internal void Sync(BoardState board, int viewerId)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(BoardView));

            HideAim();
            HideDeployment();
            bool changed = viewerId != ViewerId;
            if (changed)
            {
                geometry.SetViewer(viewerId);
                ProjectBoard();
            }

            if (boundBoard != board)
            {
                ClearFeedback();
                boundBoard = board;
            }

            // 重开测试时实体编号可能相同，必须按本局真实实例比较。
            for (int i = 0; i < views.Length; i++)
                if (BoundAt(i) != board.At(i))
                    Release(i);

            for (int i = 0; i < views.Length; i++)
            {
                var unit = board.At(i);
                if (unit == null)
                    continue;
                if (!views[i])
                {
                    var view = Acquire();
                    view.Bind(unit, i, players[unit.OwnerId], faces[unit.OwnerId]);
                    views[i] = view;
                    geometry.PlaceCard(view.transform, i);
                }
                else if (changed)
                    geometry.PlaceCard(views[i].transform, i);
                RefreshFace(i);
            }
        }

        private void RefreshFace(int cell)
        {
            var view = views[cell];
            var rect = cards[cell];
            view.Surface.Refresh(view.State, overlay.Artwork(view.State.Definition.CardId), rect.width / rect.height);
        }

        public static Color HealthColor(UnitState unit)
        {
            if (unit.CurrentHealth < unit.MaxHealth)
                return new Color32(255, 110, 106, 255);
            if (unit.MaxHealth > unit.Definition.BaseMaxHealth)
                return new Color32(121, 245, 154, 255);
            if (unit.MaxHealth < unit.Definition.BaseMaxHealth)
                return new Color32(255, 165, 74, 255);

            return Color.white;
        }

        internal void SetArtwork(string id, Sprite sprite)
        {
            overlay.SetArtwork(id, sprite);
            for (int i = 0; i < views.Length; i++)
                if (views[i] && views[i].State.Definition.CardId == id)
                    RefreshFace(i);
        }

        internal void HideDeployment()
        {
            LandingCell = -1;
            HeldBounds = default;
        }

        // 只有鼠标所在的合法空格显示落点。按住时不创建场上单位，浮牌不参与命中。
        internal void Prepare(int currentPlayer, int selected, int hover, ISet<int> legal, ISet<int> chosen,
            int blocker, UnitState selectedUnit, HandCard held, bool enteringHero = false)
        {
            if (disposed)
                return;

            LandingCell = (enteringHero || held?.Card is UnitDefinition) && BoardState.Contains(hover) &&
                !views[hover] && legal?.Contains(hover) == true ? hover : -1;
            tileFeedback.Refresh(currentPlayer, views, selected, hover, legal, chosen, blocker, selectedUnit, LandingCell);
        }

        // 调试菜单收起整个单位组，保留对象池和局内绑定。
        internal void SetUnitsVisible(bool visible)
        {
            if (disposed)
                return;

            if (!visible)
                Prepare(-1, -1, -1, null, null, -1, null, null);
            foreach (var group in players)
                if (group)
                    group.gameObject.SetActive(visible);
        }

        // 浮牌跟随手势，地面单独标出松手后的位置。手选魔法仍在命中时让出目标。
        internal void DrawDeployment(HandCard copy, Vector2 point, int hover, bool legal)
        {
            if (disposed || copy == null)
                return;

            var card = copy.Card;
            if (card is UnitDefinition)
            {
                legal = LandingCell >= 0 && LandingCell == hover;
                if (legal)
                    overlay.DrawLanding(geometry, LandingCell);
            }
            if (card.IsAutomaticEvent)
                overlay.DrawEventArea(geometry, legal);

            Rect? slot = !card.IsAutomaticEvent && BoardState.IsReserve(hover) ? CardBounds(hover) : null;
            HeldBounds = legal && card is not UnitDefinition && !card.IsAutomaticEvent ? default :
                FloatingCard(point, BoundAt(hover) != null ? CardBounds(hover) : null);
            overlay.DrawDeployment(HeldBounds, card, slot, legal);
        }

        internal void DrawHeroEntry(UnitState hero, Vector2 point, int hover)
        {
            if (LandingCell >= 0)
                overlay.DrawLanding(geometry, LandingCell);
            HeldBounds = FloatingCard(point, BoundAt(hover) != null ? CardBounds(hover) : null);
            overlay.DrawHeldHero(HeldBounds, hero, LandingCell >= 0);
        }

        private Rect FloatingCard(Vector2 point, Rect? occupied)
        {
            var size = cards[BoardState.Size / 2].size;
            float x = point.x + 16;
            // 给指针与被指向的单位让出空间。贴近窗口右侧时改在指针左侧显示。
            if (occupied.HasValue)
                x = Mathf.Max(x, occupied.Value.xMax + 8);
            if (x + size.x > viewport.xMax - 8)
                x = point.x - size.x - 16;
            return new Rect(Mathf.Clamp(x, viewport.xMin + 8, viewport.xMax - size.x - 8),
                Mathf.Clamp(point.y - size.y * 0.5f, viewport.yMin + 8, viewport.yMax - size.y - 8), size.x, size.y);
        }

        internal void DrawInspection(Rect rect, UnitState unit, Func<string, string> text)
        {
            if (!disposed && unit != null)
                overlay.DrawInspection(rect, unit, text);
        }

        public void ShowResult(ActionResult result) => overlay.ShowResult(result);
        public void ClearFeedback() => overlay.ShowResult(null);

        internal void DrawOutcome(int winnerId, string title, string reason, string turn)
        {
            if (!disposed)
                overlay.DrawOutcome(BoardGeometry.Table, winnerId, title, reason, turn);
        }

        public void Draw(Font font, Func<string, string> text, int currentPlayer, int selectedCell, int hoverCell,
            ISet<int> legal, IList<int> path, ISet<int> chosen, int blockerCell, IReadOnlyList<int> targetCells = null,
            UnitState selectedUnit = null)
        {
            if (disposed || Event.current.type != EventType.Repaint)
                return;

            overlay.Draw(font, text, currentPlayer, geometry, cells, slots, cards, views,
                selectedCell, hoverCell, legal, path, chosen, blockerCell, targetCells, aim, boundBoard, selectedUnit);
        }

        private static void DestroyGroup(Transform group)
        {
            if (!group || !group.gameObject.scene.isLoaded)
                return;

            group.gameObject.SetActive(false);
            Object.Destroy(group.gameObject);
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            ClearFeedback();
            overlay.Dispose();
            boundBoard = null;
            foreach (var view in views)
                if (view)
                    view.ClearState();

            Array.Clear(views, 0, views.Length);
            pool.Clear();

            // 只释放本视图生成的对象。共享相机可能已接入下一张地图。
            DestroyGroup(root);
            if (tile)
                Object.Destroy(tile);
            foreach (var player in players)
                DestroyGroup(player);
            DestroyGroup(poolRoot);

            foreach (var material in materials)
                Object.Destroy(material);

            materials.Clear();
            surfaces.Clear();
        }
    }
}
