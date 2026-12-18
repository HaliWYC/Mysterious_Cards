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
        private static readonly int CourtClock = Shader.PropertyToID("_CourtClock");
        private double courtOffset;
        private Rect viewport;
        private readonly Mesh tile;
        private readonly Renderer[] tiles = new Renderer[BoardState.Size];
        private readonly TileFeedback tileFeedback;
        private readonly Font numberFont;
        internal int LandingCell { get; private set; } = -1;
        internal int FireCenter => overlay.Fire.Center;
        internal IReadOnlyCollection<int> FirePreview => overlay.Fire.Preview;
        internal Rect HeldBounds { get; private set; }
        private const int NeutralGroup = 2;
        private readonly Transform[] unitGroups = new Transform[NeutralGroup + 1];
        private readonly Transform poolRoot;
        private readonly List<Material> materials = new();
        private readonly Material[] faces;
        private readonly Material upperSurface;
        private readonly Material lowerSurface;
        private readonly Material commonSurface;
        private readonly BoardOverlay overlay = new();
        internal BoardOverlay Overlay => overlay;
        private readonly TargetArrow aim;
        private Transform attackShadow;

        private readonly Rect[] cells = new Rect[BoardState.Size];
        private readonly Rect[] slots = new Rect[2 * BoardState.Columns];
        private readonly Transform[] slotAnchors = new Transform[2 * BoardState.Columns];
        private readonly Rect[] cards = new Rect[BoardState.Size];
        private readonly UnitView[] views = new UnitView[BoardState.Size];
        private readonly Stack<UnitView> pool = new();
        private BoardState boundBoard;
        private BattleRules boundBattle;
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
            overlay.ShieldMaterial = map && map.setup ? map.setup.shieldMaterial : null;
            overlay.Symbols = map && map.setup ? map.setup.combatSymbols : null;
            overlay.ResourceSymbols = map && map.setup ? map.setup.resourceSymbols : null;
            overlay.RevelationSymbols = map && map.setup ? map.setup.revelationSymbols : null;
            geometry = new BoardGeometry(boardRoot.position, cellSize);
            try
            {
                if (map && map.setup && map.setup.cardTearShader)
                    overlay.TearMaterial = CreateMaterial(map.setup.cardTearShader, new Color32(234, 191, 120, 255));
                if (map && map.setup && map.setup.cardFireShader)
                    overlay.CardFireMaterial = CreateMaterial(map.setup.cardFireShader, Color.white);
                root = Group("Board", boardRoot);
                var outline = Group("Target Arrow", root);
                aim = new TargetArrow(geometry, outline, Group("Ribbon", outline),
                    CreateMaterial(shader, new Color32(9, 15, 23, 255)), CreateMaterial(shader, Color.white));
                unitGroups[0] = Group("P1", unitRoot);
                unitGroups[1] = Group("P2", unitRoot);
                unitGroups[NeutralGroup] = Group("Neutral", unitRoot);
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
                upperSurface = Surface(upper);
                lowerSurface = Surface(lower);
                commonSurface = Surface(common);
                faces = new[]
                {
                    CreateMaterial(shader, Color.white),
                    CreateMaterial(shader, Color.white),
                    CreateMaterial(shader, new Color32(53, 61, 70, 255))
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
                    for (int column = 0; column < BoardState.Columns; column++)
                    {
                        var piece = Group($"Cell ({row}, {column})", rowRoot);
                        piece.gameObject.AddComponent<MeshFilter>().sharedMesh = tile;
                        var renderer = piece.gameObject.AddComponent<MeshRenderer>();
                        tiles[BoardState.Index(row, column)] = renderer;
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

        internal bool PresentationPaused => overlay.PresentationPaused;

        internal void SetPresentationPaused(bool paused)
        {
            if (disposed || paused == PresentationPaused)
                return;
            overlay.SetPresentationPaused(paused);

            // _Time.y 使用有缩放的时间。暂停时存下当前相位，恢复时换算成偏移量。
            // 仅更新本棋盘持有的材质，避免改变其他界面或暂停联机处理。
            courtOffset += paused ? Time.timeAsDouble : -Time.timeAsDouble;
            var clock = new Vector4(paused ? 1 : 0, (float)courtOffset, 0, 0);
            foreach (var surface in surfaces)
                surface.SetVector(CourtClock, clock);
            if (overlay.CardFireMaterial)
                overlay.CardFireMaterial.SetVector(CourtClock, clock);

            if (motes != null)
                foreach (var group in motes)
                {
                    var particles = group.GetComponent<ParticleSystem>();
                    if (paused)
                        particles.Pause(false);
                    else if (particles.isPaused)
                        particles.Play(false);
                }
        }

        // 规则编号也是数组下标。换边更新阵营底色和屏幕位置，保留地砖、单位实例和对象池。
        private void ProjectBoard()
        {
            overlay.ViewerId = ViewerId;
            for (int i = 0; i < cells.Length; i++)
            {
                int row = i / BoardState.Columns;
                int screenRow = ViewerId == 1 ? row : BoardState.Rows - 1 - row;
                tiles[i].sharedMaterial = screenRow < BoardState.HomeRows ? upperSurface :
                    screenRow >= BoardState.Rows - BoardState.HomeRows ? lowerSurface : commonSurface;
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

            // 原有实体可以跨回合复用，换边只改阵营底色。
            for (int side = 0; side < NeutralGroup; side++)
                faces[side].color = side == ViewerId ? new Color32(23, 70, 71, 255) : new Color32(77, 46, 47, 255);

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
        internal bool ContainsRoseIcon(int cell, Vector2 point) =>
            BoardOverlay.RoseIcon(geometry, cell, cells[cell], true).Contains(point);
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

        internal void Sync(BattleRules battle)
        {
            boundBattle = battle;
            Sync(battle.Board, battle.ViewerId);
        }

        private void Sync(BoardState board, int viewerId)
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
                if (boundBattle?.Board != board)
                    boundBattle = null;
            }
            overlay.Fire.Sync(boundBattle);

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
                    int group = unit.IsNeutralCreature ? NeutralGroup : unit.OwnerId;
                    view.Bind(unit, i, unitGroups[group], faces[group]);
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
            view.Surface.Refresh(view.State, overlay.Portrait(view.State.Definition), rect.width / rect.height,
                view.State.OwnerId == ViewerId, boundBattle?.ActionsAt(cell) ?? default, overlay.Fire.IsBurning(cell));
        }

        // 伤害会回收阵亡者，走近和联机快照也会重新绑定牌片。每帧按实例编号确认对象。
        internal void PoseAttack(AttackMotion motion, bool settled)
        {
            if (disposed)
                return;
            int cell = settled ? motion.Home : motion.Origin;
            var source = BoundAt(cell)?.Id == motion.Action.SourceId ? views[cell] : null;
            var target = BoardState.Contains(motion.Target) &&
                BoundAt(motion.Target)?.Id == motion.Action.Targets[0] ? views[motion.Target] : null;
            if (!attackShadow)
            {
                // 轻薄的投影贴在桌面上，随抬高稍微错开，与牌面一起遵循棋盘透视。
                var plane = new GameObject("Attack Shadow", typeof(RectTransform), typeof(Canvas));
                attackShadow = Place(plane, root);
                var canvas = plane.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                attackShadow.rotation = Quaternion.Euler(90, 0, 0);
                for (int i = 0; i < 4; i++)
                {
                    var layer = new GameObject("Shade", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    var rect = (RectTransform)Place(layer, attackShadow);
                    rect.sizeDelta = Vector2.one * (0.95f + 0.045f * i);
                    var image = layer.GetComponent<UnityEngine.UI.Image>();
                    image.raycastTarget = false;
                    image.color = new Color32(7, 11, 18, 42);
                }
            }
            source?.Surface.SetBurning(false);
            motion.Pose(geometry, source ? source.transform : null, target ? target.transform : null,
                attackShadow, settled && overlay.HasCue(CombatCue.Evade, motion.Action.Targets[0]));
            overlay.Attack = settled ? motion : null;
        }

        internal void EndAttack(AttackMotion motion)
        {
            if (disposed)
                return;
            if (attackShadow)
                attackShadow.gameObject.SetActive(false);
            overlay.Attack = null;
            Restore(motion.Origin);
            if (motion.Home != motion.Origin)
                Restore(motion.Home);
            if (BoardState.Contains(motion.Target))
                Restore(motion.Target);

            void Restore(int cell)
            {
                if (!views[cell])
                    return;
                geometry.PlaceCard(views[cell].transform, cell);
                views[cell].Surface.SetBurning(overlay.Fire.IsBurning(cell));
            }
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
            overlay.Fire.Aim(-1);
        }

        // 只有鼠标所在的合法空格显示落点。按住时不创建场上单位，浮牌不参与命中。
        internal void Prepare(int currentPlayer, int selected, int hover, ISet<int> legal, ISet<int> chosen,
            int blocker, UnitState selectedUnit, HandCard held, bool enteringHero = false,
            bool targeting = false, bool selectingCaster = false, int watchHover = -1)
        {
            if (disposed)
                return;

            LandingCell = (enteringHero || held?.Card is UnitDefinition) && BoardState.Contains(hover) &&
                !views[hover] && legal?.Contains(hover) == true ? hover : -1;
            var fire = held?.Card.FireEffect;
            int center = fire != null && BoardState.Contains(hover) && legal?.Contains(hover) == true ? hover : -1;
            overlay.Fire.Aim(center, fire?.Radius ?? 0);
            // 指定的是地格。面积内的角色不显示单体目标标志，隐匿也不改变范围。
            if (fire != null)
            {
                legal = null;
                hover = center;
                targeting = false;
            }
            overlay.UpdateFeedback(views);
            overlay.Targeting = targeting;
            overlay.WatchHover = watchHover;
            overlay.SelectingCaster = selectingCaster;
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i];
                if (!view)
                    continue;

                // 同一名敌人能挡住后方单位，也能成为合法目标。已选槽还可能再次选中同一人。
                bool eligible = legal?.Contains(i) == true;
                bool dimmed = targeting && !eligible && i != selected && chosen?.Contains(i) != true;
                view.Surface.Preview(eligible, eligible && i == hover, dimmed, targeting, overlay.WatchLinked(boundBoard, i));
            }
            // 不让不可选的牌或空格因普通悬停而得到白色地砖描边。
            int focus = targeting && legal?.Contains(hover) != true ? -1 : hover;
            tileFeedback.Refresh(currentPlayer, views, selected, focus, legal, chosen, blocker, selectedUnit, LandingCell, overlay.Fire);
        }

        // 调试菜单收起整个单位组，保留对象池和局内绑定。
        internal void SetUnitsVisible(bool visible)
        {
            if (disposed)
                return;

            if (!visible)
                Prepare(-1, -1, -1, null, null, -1, null, null);
            foreach (var group in unitGroups)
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

            HeldBounds = legal && card is not UnitDefinition && !card.IsAutomaticEvent ? default :
                FloatingCard(point, BoundAt(hover) != null ? CardBounds(hover) : null, CardManager.UsesFoolFrame(card));
            overlay.DrawDeployment(HeldBounds, card, legal);
        }

        internal void DrawHeroEntry(UnitState hero, Vector2 point, int hover)
        {
            if (LandingCell >= 0)
                overlay.DrawLanding(geometry, LandingCell);
            HeldBounds = FloatingCard(point, BoundAt(hover) != null ? CardBounds(hover) : null);
            overlay.DrawHeldHero(HeldBounds, hero, LandingCell >= 0);
        }

        private Rect FloatingCard(Vector2 point, Rect? occupied, bool pathway = false)
        {
            var basic = cards[BoardState.Size / 2];
            var size = pathway ? CardManager.PathwayAround(basic).size : basic.size;
            float x = point.x + 16;
            // 给指针与被指向的单位让出空间。贴近窗口右侧时改在指针左侧显示。
            if (occupied.HasValue)
                x = Mathf.Max(x, occupied.Value.xMax + 8);
            if (x + size.x > viewport.xMax - 8)
                x = point.x - size.x - 16;
            return new Rect(Mathf.Clamp(x, viewport.xMin + 8, viewport.xMax - size.x - 8),
                Mathf.Clamp(point.y - size.y * 0.5f, viewport.yMin + 8, viewport.yMax - size.y - 8), size.x, size.y);
        }

        internal void DrawInspection(Rect rect, UnitState unit, CombatText terms)
        {
            if (!disposed && unit != null)
                overlay.DrawInspection(rect, unit, terms);
        }

        public void ShowResult(ActionResult result, BattleAction action = null) =>
            overlay.ShowResult(result, boundBoard, action, views);
        public void ClearFeedback()
        {
            overlay.ClearFeedback(views);
            overlay.FinishDraw();
        }

        internal void DrawOutcome(int winnerId, string title, string reason, string turn)
        {
            if (!disposed)
                overlay.DrawOutcome(BoardGeometry.Table, winnerId, title, reason, turn);
        }

        public void Draw(Font font, Func<string, string> text, int currentPlayer, int selectedCell, int hoverCell,
            ISet<int> legal, IList<int> path, ISet<int> chosen, IReadOnlyList<int> targetCells = null,
            UnitState selectedUnit = null)
        {
            if (disposed || Event.current.type != EventType.Repaint)
                return;

            overlay.Draw(font, text, currentPlayer, geometry, cells, slots, cards, views,
                selectedCell, hoverCell, legal, path, chosen, targetCells, aim, boundBoard, selectedUnit, boundBattle);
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
            boundBattle = null;
            foreach (var view in views)
                if (view)
                    view.ClearState();

            Array.Clear(views, 0, views.Length);
            pool.Clear();

            // 只释放本视图生成的对象。共享相机可能已接入下一张地图。
            DestroyGroup(root);
            if (tile)
                Object.Destroy(tile);
            foreach (var group in unitGroups)
                DestroyGroup(group);
            DestroyGroup(poolRoot);

            foreach (var material in materials)
                Object.Destroy(material);

            materials.Clear();
            surfaces.Clear();
        }
    }
}
