#if COMBAT_CHECKS
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// 只在专用验收构建且显式指定输出目录时运行，不影响普通 Play。
[DefaultExecutionOrder(-100)]
public partial class CombatPlayChecks : MonoBehaviour
{
    private TransitionManager transition;
    private CombatManager manager;
    private CombatHud Hud => transition.UI.hud;
    private string directory;
    private Mouse testMouse;
    private MouseState testState;

    // 仅控制 Player 内部的虚拟鼠标，避免系统鼠标移动打断同一帧的自动检查。
    private void IgnoreOtherPointers(InputEventPtr input, InputDevice device)
    {
        if (testMouse != null && device is Pointer && device != testMouse &&
            (input.IsA<StateEvent>() || input.IsA<DeltaStateEvent>()))
            input.handled = true;
    }

    private void OnDestroy() => InputSystem.onEvent -= IgnoreOtherPointers;

    private void QueueMouse()
    {
        InputSystem.QueueStateEvent(testMouse, testState);
    }

    private void Update()
    {
        if (testMouse == null)
            return;

        testMouse.MakeCurrent();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Begin()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-combatCheckOutput");
        if (index < 0 || index + 1 >= args.Length)
            return;

        var probe = new GameObject("Combat play checks").AddComponent<CombatPlayChecks>();
        DontDestroyOnLoad(probe.gameObject);
        probe.directory = args[index + 1];
        Directory.CreateDirectory(probe.directory);
        Application.runInBackground = true;
        InputSystem.onEvent += probe.IgnoreOtherPointers;
        // 命令行启动的测试窗口可能在后台，只允许专用验收进程保留虚拟设备。
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
    }

    private IEnumerator Start()
    {
        var run = Run();
        int exitCode = 0;
        while (true)
        {
            try
            {
                if (!run.MoveNext())
                    break;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                exitCode = 1;
                break;
            }

            yield return run.Current;
        }

        // 中断可能发生在拖拽或重建视图的同一帧。仅在验收失败时停止提交新画面。
        if (exitCode != 0 && transition)
        {
            if (transition.UI)
                transition.UI.gameObject.SetActive(false);
            if (transition.Current)
                transition.Current.Detach();
            if (Camera.main)
                Camera.main.enabled = false;
        }
        if (testMouse != null)
            RemoveMouse();
        yield return null;
        yield return new WaitForEndOfFrame();
        if (exitCode == 0)
            Debug.Log("CombatPlayChecks PASS");
        Application.Quit(exitCode);
    }

    private static void Require(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
        Debug.Log("PASS " + message);
    }

    private void Screenshot(string name)
    {
        var screen = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, name + ".png"), screen.EncodeToPNG());
            Debug.Log($"{name} {screen.width}x{screen.height}");
        }
        finally
        {
            Destroy(screen);
        }
    }

    // 外层 Run 枚举这些步骤，异步等待超时也进入统一的失败退出分支。
    private static IEnumerable WaitForScenes()
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 30;
        while (true)
        {
            var flow = TransitionManager.Instance;
            if (flow && !flow.IsBusy && flow.Current && flow.UI && flow.Combat && flow.Combat.View != null)
                break;

            if (Time.realtimeSinceStartupAsDouble >= deadline)
                throw new TimeoutException("等待 Persistent、UI 与 Combat 就绪超时。");

            yield return null;
        }

        yield return null;
        yield return new WaitForEndOfFrame();
    }

    private void Press(HudButton control)
    {
        var ui = transition.UI;
        bool menu = control == Hud.language || control == Hud.switchMap || control == Hud.reloadUI ||
            control == Hud.skip || control == Hud.rebind || control == Hud.reset && !ui.ShowingResult;
        if (menu)
            ui.SetMenuOpen(true);
        if (!control || !control.button || !control.button.isActiveAndEnabled)
            throw new InvalidOperationException($"控件未启用 {control}");

        if (control.button.IsInteractable())
            control.button.onClick.Invoke();
        if (menu && ui && ui.MenuOpen && !transition.IsBusy)
            ui.SetMenuOpen(false);
    }

    private IEnumerable ClickMenuItem(HudButton control)
    {
        bool sceneChange = control == Hud.switchMap || control == Hud.reloadUI;
        Require(!transition.UI.MenuOpen && !control.button.isActiveAndEnabled,
            $"closed menu hides {control.name}");
        foreach (var step in Click(ButtonPoint(Hud.menu)))
            yield return step;
        Require(transition.UI.MenuOpen && control.button.isActiveAndEnabled && control.button.IsInteractable(),
            $"opened menu exposes {control.name}");
        Require(Hud.logs.All(label => label.gameObject.activeInHierarchy) && !Hud.commands.gameObject.activeInHierarchy &&
            !Hud.endTurn.button.isActiveAndEnabled, "menu shows logs and blocks battlefield controls");
        if (!sceneChange && !transition.English && !manager.Battle.IsFinished)
            Screenshot("BattleMenu");
        foreach (var step in Click(ButtonPoint(control)))
            yield return step;
        if (sceneChange)
            foreach (var step in WaitForScenes())
                yield return step;
        if (transition.UI.MenuOpen)
            foreach (var step in Click(ButtonPoint(Hud.menu)))
                yield return step;
        Require(!transition.UI.MenuOpen, "closing the menu returns to the battlefield");
    }

    private HudButton HandButton(string cardId)
    {
        for (int i = 0; i < manager.Hand.Count; i++)
            if (manager.Hand[i].Card.CardId == cardId)
                return Hud.samples[i];

        throw new InvalidOperationException($"当前手牌没有 {cardId}");
    }

    private IEnumerable RightClick(Vector2 point)
    {
        foreach (var step in Point(point, false, true))
            yield return step;
        foreach (var step in Point(point))
            yield return step;
    }

    private IEnumerable OpenSkills(Vector2 point)
    {
        if (manager.InspectingUnit || manager.Mode.HasValue)
        {
            int execution = manager.Battle.ExecutionId;
            foreach (var step in RightClick(point))
                yield return step;
            Require(!manager.InspectingUnit && manager.Mode == null && transition.UI.Carousel == null &&
                manager.Battle.ExecutionId == execution, "first right click cancels the current order without opening skills");
        }
        foreach (var step in RightClick(point))
            yield return step;
    }

    // 右键开启后左键选择能力。翻看期间不改变手牌、资源、日志和行动。
    private IEnumerable ClickSkill(int source, string entryId, bool blocked = false)
    {
        var game = manager.Battle;
        var unit = game.Board.At(source);
        int before = game.ExecutionId;
        int logs = manager.Journal.Count;
        int spirit = game.Player(game.CurrentPlayer).Spirituality;
        int attacks = unit.AttacksLeft;
        var hand = manager.Hand.ToArray();
        Require(unit.OwnerId == game.CurrentPlayer && (manager.Mode == null || manager.Mode == ActionKind.Move),
            $"no unfinished target choice before opening {entryId} at {source}");
        foreach (var step in OpenSkills(CellPoint(source)))
            yield return step;
        var picker = transition.UI.Carousel;
        var active = unit.Card.Abilities.Where(a => a.Trigger == AbilityTrigger.Activate).ToArray();
        int index = Array.FindIndex(active, a => a.EntryId == entryId);
        Require(manager.Selected == unit && picker != null && picker.Count == active.Length &&
            picker.Visible == Mathf.Min(3, active.Length) && index >= 0 && picker.Entry(index) == active[index] &&
            !Hud.commands.gameObject.activeInHierarchy && !transition.UI.IsDragging &&
            game.ExecutionId == before && manager.Journal.Count == logs,
            $"right click shows only the active skills of #{unit.Id} and hides the old inspector");
        if (picker.Count == 5 && source == Caster && entryId == "link" && !transition.English)
            Screenshot("AbilityChoice");
        for (int i = 0; i < picker.Count && picker.Center(index).x < 0; i++)
        {
            foreach (var step in Click(ScreenPoint(picker.Center(AbilityCarousel.Previous))))
                yield return step;
            yield return new WaitForSecondsRealtime(0.24f);
            yield return new WaitForEndOfFrame();
        }
        Require(picker.Hit(picker.Center(index)) == index && (picker.Reason(index) != FailureReason.None) == blocked &&
            manager.Journal.Count == logs && game.ExecutionId == before && unit.AttacksLeft == attacks &&
            game.Player(game.CurrentPlayer).Spirituality == spirit && hand.SequenceEqual(manager.Hand),
            $"rotating to {entryId} preserves actions, hand and resources, reason {picker.Reason(index)}");
        if (entryId == "link" && source == Caster && !transition.English)
            Screenshot("AbilityRotated");
        foreach (var step in Click(ScreenPoint(picker.Center(index))))
            yield return step;
        if (blocked)
        {
            Require(transition.UI.Carousel == picker && game.ExecutionId == before && manager.Journal.Count == logs &&
                unit.AttacksLeft == attacks && game.Player(game.CurrentPlayer).Spirituality == spirit,
                $"unavailable {entryId} stays visible without spending");
            Screenshot("AbilityBlocked");
            foreach (var step in Click(ScreenPoint(picker.Center(AbilityCarousel.Close))))
                yield return step;
        }
        Require(transition.UI.Carousel == null && manager.Hand.SequenceEqual(hand),
            "leaving the ability chooser cannot play a card");
    }

    private static T[] Instances<T>() where T : Component => FindObjectsByType<T>(FindObjectsInactive.Include);

    private static T Only<T>() where T : Component
    {
        var items = Instances<T>();
        if (items.Length != 1)
            throw new InvalidOperationException($"场景中应只存在一个 {typeof(T).Name}，实际有 {items.Length} 个。");

        return items[0];
    }

    private void CheckScenes()
    {
        var map = transition.Current;
        var scene = map.gameObject.scene;
        Require(TransitionManager.Instance == transition && transition.Combat == manager &&
            Only<TransitionManager>() == transition && Only<CombatManager>() == manager &&
            transition.gameObject.scene.path == GameScenes.Persistent && manager.gameObject.scene.path == GameScenes.Persistent,
            "single Persistent and managers");
        Require(Only<Camera>().isActiveAndEnabled &&
            Only<EventSystem>() == EventSystem.current && EventSystem.current.isActiveAndEnabled &&
            Only<CombatUI>() == transition.UI && transition.UI.gameObject.scene.path == GameScenes.UI,
            "single camera, event system and UI");
        Require(Only<CombatScene>() == map && map.View == manager.View &&
            GameScenes.Loaded(GameScenes.Combat) != GameScenes.Loaded(GameScenes.CombatTest) &&
            SceneManager.GetActiveScene() == scene, "one current combat map");
        Require(Hud.mapName.text == transition.UI.Text(map.mapKey) && Hud.players.Length == 2 &&
            Enumerable.Range(0, 2).All(PlayerPanelMatches), "current map, both resource pools, hands and deck counts");
        var cells = map.boardRoot.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Cell (")).ToArray();
        Require(cells.Length == BoardState.Size && cells.All(c => c.gameObject.scene == scene) &&
            cells.GroupBy(c => c.transform.parent).Count(row => row.Count() == BoardState.Columns) == BoardState.Rows,
            "49 cells grouped in seven rows in combat scene");
        var slots = map.boardRoot.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Player Slot (")).ToArray();
        var board = manager.Battle.Board;
        Require(slots.Length == 2 * BoardState.Columns &&
            slots.GroupBy(slot => slot.transform.parent).Count(row => row.Count() == BoardState.Columns) == 2 &&
            Enumerable.Range(BoardState.Size, slots.Length).All(cell =>
            {
                var point = map.View.PlayerCenter(BoardState.ReserveOwner(cell), cell % BoardState.Columns);
                var hero = board.TargetAt(cell);
                return map.View.Center(cell) == point && map.View.BoundAt(cell) == hero &&
                    map.View.HitTest(point) == (hero == null ? -1 : cell);
            }), "both player rows stay outside the grid and only occupied rows accept targeting");
        CheckLayout(map, cells, slots);
        var motes = map.boardRoot.GetComponentsInChildren<ParticleSystem>();
        var camera = Only<Camera>();
        Require(motes.Length == 2 && motes.All(m =>
            camera.WorldToScreenPoint(m.transform.position + m.transform.forward).y >
            camera.WorldToScreenPoint(m.transform.position).y),
            $"P{manager.Battle.CurrentPlayer + 1} sees both particle systems rise on screen");
        Require(motes.Length == 2 && motes.All(system => system.gameObject.scene == scene &&
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader == map.moteShader) &&
            cells.All(tile => tile.sharedMaterial.mainTexture == map.boardArtwork &&
                tile.sharedMaterial.shader == map.courtShader),
            "active map owns both particle systems and supplies artwork to every tile");

        var units = Instances<UnitView>();
        Require(units.All(v => v.gameObject.scene == scene && v.transform.IsChildOf(map.unitRoot)) &&
            units.Count(v => v.State != null) == Enumerable.Range(0, BoardState.Size).Count(i => board.At(i) != null) &&
            units.All(v => v.State == null
                ? v.Cell == -1 && !v.gameObject.activeInHierarchy
                : v.gameObject.activeInHierarchy && v.State == board.At(v.Cell) && manager.View.ViewIdAt(v.Cell) == v.Id) &&
            Enumerable.Range(0, BoardState.Size).All(i => manager.View.BoundAt(i) == board.At(i) &&
                manager.View.HitTest(manager.View.Center(i)) == i), "map owns live unit views and inactive pool");
    }

    private bool PlayerPanelMatches(int id)
    {
        var player = manager.Battle.Player(id);
        var panel = Hud.players[id];
        return panel.gold.text.Replace(" ", "").EndsWith($"{player.Gold}/{player.MaxGold}") &&
            panel.spirit.text.Replace(" ", "").EndsWith($"{player.Spirituality}/{player.MaxSpirituality}") &&
            panel.handLabel.text.EndsWith(player.Hand.Count.ToString()) &&
            panel.deckLabel.text.EndsWith(player.DeckCount.ToString());
    }

    private void CheckLayout(CombatScene map, Renderer[] tiles, Renderer[] slots)
    {
        int viewer = manager.Battle.CurrentPlayer;
        Require(map.View.ViewerId == viewer, $"P{viewer + 1} owns the current camera");
        var geometry = new BoardGeometry(map.boardRoot.position, map.cellSize, viewer);
        var table = BoardGeometry.Table;
        var centers = Enumerable.Range(0, BoardState.TargetCount).Select(map.View.Center).ToArray();
        var rows = Enumerable.Range(0, 2 * BoardState.Columns)
            .Select(i => geometry.PlayerCell(i / BoardState.Columns, i % BoardState.Columns)).ToArray();
        Require(centers.All(p => table.Contains(p)) && rows.Select((rect, i) =>
                table.Contains(rect.min) && table.Contains(rect.max) &&
                !rows.Take(i).Any(previous => rect.Overlaps(previous)) &&
                !BoardState.Contains(geometry.HitTest(rect.center, true))).All(ok => ok),
            "all 49 cells and both player rows fit without overlapping the reserve slots");
        CheckPerspective(map, geometry, tiles, slots, viewer);

        // 全屏战场中的扇形手牌允许露出屏幕边缘。悬浮操作必须避开所有战区和场外目标。
        Require(!Hud.switchMap.gameObject.activeInHierarchy && !Hud.reloadUI.gameObject.activeInHierarchy &&
            !Hud.logs.Any(label => label.gameObject.activeInHierarchy) &&
            Hud.GetComponentsInChildren<HudButton>().All(button =>
            {
                // 手牌按钮只覆盖露出屏幕的部分，完整卡图的中心允许在屏幕外。
                var point = ButtonPoint(button);
                return point.x >= 0 && point.x <= Screen.width && point.y >= 0 && point.y <= Screen.height &&
                    centers.All(center => !RectTransformUtility.RectangleContainsScreenPoint(
                        (RectTransform)button.transform, ScreenPoint(center)));
            }), "no debug strip and no interactive controls covering any of the 63 target centers");
    }

    private static void CheckPerspective(CombatScene map, BoardGeometry geometry, Renderer[] tiles,
        Renderer[] slots, int viewer)
    {
        var camera = Only<Camera>();
        var view = map.View;
        int sign = viewer == 1 ? 1 : -1;
        int home = viewer * (BoardState.Rows - 1);
        int away = BoardState.Rows - 1 - home;
        // 通过牌面的两条中线测量投影。悬浮提示的矩形不参与落点、轮廓或尺寸验收。
        Vector2 Extent(int row)
        {
            int cell = BoardState.Index(row, 3);
            return new Vector2(
                Mathf.Abs(geometry.CardPoint(cell, 1, 0.5f).x - geometry.CardPoint(cell, 0, 0.5f).x),
                Mathf.Abs(geometry.CardPoint(cell, 0.5f, 1).y - geometry.CardPoint(cell, 0.5f, 0).y));
        }
        var far = Extent(away);
        var middle = Extent(3);
        var near = Extent(home);
        Require(!camera.orthographic &&
            Vector3.Angle(camera.transform.forward, new Vector3(0, -1, sign)) < 0.1f &&
            Vector3.Angle(camera.transform.right, Vector3.right * sign) < 0.1f &&
            (camera.transform.position.z - map.boardRoot.position.z) * sign < 0 &&
            view.Center(BoardState.Index(away, 3)).y < view.Center(Ally).y &&
            view.Center(Ally).y < view.Center(BoardState.Index(home, 3)).y &&
            far.x < middle.x && middle.x < near.x && far.y < middle.y && middle.y < near.y &&
            far.x >= 64 && far.y >= 83 && middle.x >= 73 && middle.y >= 96 &&
            near.x >= 84 && near.y >= 111,
            $"P{viewer + 1} 45 degree perspective on {map.name}, far {far}, middle {middle}, near {near}");

        // 直接用相机的四角射线检查世界空间地面，宽屏区域也必须有底图。
        var ground = map.boardRoot.GetComponentsInChildren<Renderer>().Single(r => r.name == "Base");
        var bounds = ground.bounds;
        var surface = new Plane(Vector3.up, bounds.max);
        bounds.Expand(0.01f);
        Require(ground.enabled && ground.sharedMaterial.mainTexture == map.boardArtwork &&
            new[] { Vector3.zero, Vector3.up, Vector3.right, Vector3.up + Vector3.right }.All(corner =>
            {
                var ray = camera.ViewportPointToRay(corner);
                return surface.Raycast(ray, out float distance) && bounds.Contains(ray.GetPoint(distance));
            }), "textured ground covers all four viewport corners");
        CheckCourtModel(map, camera, tiles, sign);

        // 实际相机投影应与 Canvas 共用同一套坐标。格底和抬高后的牌面必须命中同一位置。
        bool ProjectsTo(Vector3 world, Vector2 point, float tolerance)
        {
            var actual = camera.WorldToScreenPoint(world);
            return actual.z > camera.nearClipPlane && actual.z < camera.farClipPlane &&
                Vector2.Distance(actual, ScreenPoint(point)) < tolerance;
        }
        Require(Enumerable.Range(0, BoardState.TargetCount).All(i =>
        {
            var point = view.Center(i);
            return ProjectsTo(geometry.World(point, 0), point, 1) && ProjectsTo(geometry.World(point, 0.012f), point, 1) &&
                (BoardState.Contains(i) ? view.HitTest(point, true) == i : !BoardState.Contains(view.HitTest(point, true)));
        }), "49 tile centers and 14 reserve targets project to their HUD positions at both heights");

        var byName = tiles.ToDictionary(tile => tile.name);
        Require(Enumerable.Range(0, BoardState.Size).All(i =>
        {
            int row = i / BoardState.Columns, column = i % BoardState.Columns;
            return byName.TryGetValue($"Cell ({row}, {column})", out var tile) &&
                Vector3.Distance(tile.transform.position, geometry.GridWorld(row + 0.5f, column + 0.5f)) < 0.001f &&
                Vector3.Distance(tile.bounds.size, geometry.TileSize(i)) < 0.001f &&
                (column == 0 || (view.Center(i).x - view.Center(i - 1).x) * sign > 0) &&
                (row == 0 || (view.Center(i).y - view.Center(i - BoardState.Columns).y) * sign > 0) &&
                ProjectsTo(tile.transform.position, geometry.GridPoint(row + 0.5f, column + 0.5f), 1);
        }), "all 49 physical tiles use the current row depth and project to the correct row and column");
        CheckPhysicalCards(map, geometry, camera);

        // 牌底和场外槽位有厚度，瞄准点位于顶面。相机转向后不能沿用上一次的顶面位置。
        Vector3 Top(Transform item) => item.TransformPoint(Vector3.up * 0.5f);
        var slotNames = slots.ToDictionary(slot => slot.name);
        Require(Enumerable.Range(BoardState.Size, 2 * BoardState.Columns).All(i =>
        {
            int owner = BoardState.ReserveOwner(i), column = i % BoardState.Columns;
            var point = view.Center(i);
            return slotNames.TryGetValue($"Player Slot ({owner}, {column})", out var slot) &&
                Vector2.Distance(geometry.PlayerCell(owner, column).center, point) < 0.01f &&
                ProjectsTo(Top(slot.transform), point, 1) &&
                (owner == viewer ? point.y > geometry.GridPoint(viewer * BoardState.Rows, 3.5f).y :
                    point.y < geometry.GridPoint((1 - viewer) * BoardState.Rows, 3.5f).y) &&
                (column == 0 || (point.x - view.Center(i - 1).x) * sign > 0);
        }), "all 14 reserve slots follow the camera with the acting hero below its own back rank");

        // 投影后的边界向远端收拢，不能按屏幕包围盒均分。战区内的缝仅对无目标魔法开放。
        bool AreaOnly(Vector2 gap) => view.HitTest(gap) == -1 && BoardState.Contains(view.HitTest(gap, true));
        Require(Enumerable.Range(0, BoardState.Size).All(i =>
        {
            int row = i / BoardState.Columns, column = i % BoardState.Columns;
            return (column == 0 || AreaOnly(geometry.GridPoint(row + 0.5f, column))) &&
                (row == 0 || AreaOnly(geometry.GridPoint(row, column + 0.5f)));
        }), "automatic spells alone cover all 84 internal edges on the projected battlefield");
        Require(Enumerable.Range(0, BoardState.Rows).All(row =>
        {
            var left = geometry.GridPoint(row + 0.5f, 0) - Vector2.right * (4 * sign);
            var right = geometry.GridPoint(row + 0.5f, BoardState.Columns) + Vector2.right * (4 * sign);
            return view.HitTest(left, true) == -1 && view.HitTest(right, true) == -1;
        }), "automatic spells reject the margins beyond both sloped sides");
    }

    // 局部左下、左上、右上、右下，与 RectTransform.GetWorldCorners 顺序一致。
    private static readonly Vector2[] FaceCorners = { Vector2.up, Vector2.zero, Vector2.right, Vector2.one };

    private static Vector3 CardWorld(BoardGeometry geometry, int cell, Vector2 uv)
    {
        var center = geometry.GridWorld(cell / BoardState.Columns + 0.5f, cell % BoardState.Columns + 0.5f);
        var size = geometry.CardSize(cell);
        return center + new Vector3((uv.x - 0.5f) * size.x, size.y, (0.5f - uv.y) * size.z);
    }

    private static bool CanvasFitsCard(Canvas canvas, BoardGeometry geometry, int cell)
    {
        if (!canvas || !canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.WorldSpace ||
            canvas.worldCamera != Camera.main || canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>() ||
            canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>().Any(g => g.raycastTarget))
            return false;

        var corners = new Vector3[4];
        ((RectTransform)canvas.transform).GetWorldCorners(corners);
        for (int i = 0; i < corners.Length; i++)
        {
            var uv = geometry.ViewerId == 1 ? FaceCorners[i] : Vector2.one - FaceCorners[i];
            if (Vector3.Distance(corners[i], CardWorld(geometry, cell, uv)) > 0.001f)
                return false;
        }
        return true;
    }

    private static void CheckPhysicalCards(CombatScene map, BoardGeometry geometry, Camera camera)
    {
        var probes = FaceCorners.Append(Vector2.one * 0.5f).ToArray();
        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            var tile = geometry.TileSize(cell);
            var size = new Vector3(tile.x * (0.938f / 0.98f), 0.012f, tile.z * (0.946f / 0.98f));
            if (Vector3.Distance(geometry.CardSize(cell), size) > 0.001f)
                throw new InvalidOperationException($"格 {cell} 牌面与当前行地砖尺寸不符");
            foreach (var uv in probes)
            {
                var point = geometry.CardPoint(cell, uv.x, uv.y);
                Vector2 projected = camera.WorldToScreenPoint(CardWorld(geometry, cell, uv));
                if (Vector2.Distance(projected, ScreenPoint(point)) > 0.5f || map.View.HitTest(point) != cell ||
                    (uv.x == 0.5f && Vector2.Distance(point, map.View.Center(cell)) > 0.01f))
                    throw new InvalidOperationException($"格 {cell} 牌面 {uv} 的投影、格内命中或牌心不符");
            }

            // 比较牌面纵轴与对应地砖纵轴。边列必须出现可见斜率，近边必须比远边宽。
            int row = cell / BoardState.Columns, column = cell % BoardState.Columns;
            var tileAxis = geometry.GridPoint(row + 1, column + 0.5f) - geometry.GridPoint(row, column + 0.5f);
            var axis = geometry.CardPoint(cell, 0.5f, 1) - geometry.CardPoint(cell, 0.5f, 0);
            float Width(float v) => Vector2.Distance(geometry.CardPoint(cell, 0, v), geometry.CardPoint(cell, 1, v));
            if (Vector2.Dot(axis.normalized, tileAxis.normalized) < 0.9999f ||
                Mathf.Abs(Width(0.5f) / Mathf.Abs(axis.y) - 0.77f) > 0.02f ||
                ((column == 0 || column == BoardState.Columns - 1) && Mathf.Abs(axis.x) < 6) ||
                Width(geometry.ViewerId) <= Width(1 - geometry.ViewerId))
                throw new InvalidOperationException($"格 {cell} 牌面未沿地砖方向透视，牌面 {axis}，地砖 {tileAxis}");
        }
        Debug.Log("PASS all 49 projected card centers and 196 corners align with the tiles, including both slanted wings");

        int sign = geometry.ViewerId == 1 ? 1 : -1;
        foreach (var unit in map.unitRoot.GetComponentsInChildren<UnitView>())
        {
            var root = unit.transform;
            var size = geometry.CardSize(unit.Cell);
            var center = CardWorld(geometry, unit.Cell, Vector2.one * 0.5f);
            if (Vector3.Distance(root.lossyScale, size) > 0.001f ||
                Vector3.Distance(root.position + Vector3.up * (size.y / 2), center) > 0.001f ||
                Vector3.Dot(root.forward, Vector3.forward * sign) < 0.9999f ||
                !CanvasFitsCard(unit.GetComponentInChildren<Canvas>(), geometry, unit.Cell))
                throw new InvalidOperationException($"格 {unit.Cell} 世界空间牌面未与棋盘同向平铺，或换边后尺寸、位置不正确");

            var labels = unit.GetComponentsInChildren<UnityEngine.UI.Text>().Where(t => t.enabled).ToArray();
            bool HasNumber(string name, int value) => labels.Any(t => t.name == name && t.text == value.ToString());
            if (labels.Length != 3 || !HasNumber("Attack", unit.State.Attack) || !HasNumber("Health", unit.State.CurrentHealth) ||
                !HasNumber("Armor", unit.State.CurrentArmor))
                throw new InvalidOperationException($"格 {unit.Cell} 卡面应仅显示本单位攻击、生命、护甲三个数字");
        }
        Debug.Log("PASS each live card and its world-space canvas align with the camera and display only attack, health and armor");
    }

    // 只读取场景中网格的实际世界包围盒和相机，不借助布局函数推导近远宽度。
    private static void CheckCourtModel(CombatScene map, Camera camera, Renderer[] tiles, int sign)
    {
        var field = tiles[0].bounds;
        foreach (var tile in tiles)
            field.Encapsulate(tile.bounds);
        Require(tiles.All(tile => tile is MeshRenderer && tile.enabled &&
            Mathf.Abs(tile.bounds.size.y - 0.067f) < 0.001f &&
            Mathf.Abs(tile.bounds.max.y - map.boardRoot.position.y) < 0.001f),
            "all 49 tile meshes have a 0.067-unit wall below their playable surface");

        Require(!map.boardRoot.GetComponentsInChildren<MeshRenderer>(true).Any(r => r.name == "Court Frame"),
            "no raised table frame remains around the projected battlefield");

        float EdgeWidth(float z)
        {
            var a = camera.WorldToScreenPoint(new Vector3(field.min.x, field.max.y, z));
            var b = camera.WorldToScreenPoint(new Vector3(field.max.x, field.max.y, z));
            return Mathf.Abs(b.x - a.x);
        }
        float near = EdgeWidth(sign > 0 ? field.min.z : field.max.z);
        float far = EdgeWidth(sign > 0 ? field.max.z : field.min.z);
        Require(Mathf.Abs(near / far - 1.38f) < 0.02f,
            $"P{map.View.ViewerId + 1} projected mesh widths on {map.name}, near {near:F1}px, far {far:F1}px, ratio {near / far:F3}");
    }

    // 双方各自推进一回合后，再验证射线、穿角、近战同死和场景切换。
    private static readonly int Caster = BoardState.Index(4, 3);
    private static readonly int EnemyCaster = BoardState.Index(1, 3);
    private static readonly int Ally = BoardState.Index(3, 3);
    private static readonly int Foe = BoardState.Index(2, 3);
    private static readonly int Opponent = BoardState.Index(3, 4);
    private static readonly int Corner = BoardState.Index(2, 4);
    private static readonly int Deployment = BoardState.Index(5, 1);
    private const int OpeningMoves = 5;

    private void AdvanceToContact()
    {
        var game = manager.Battle;
        void Move(int row, int column, int target)
        {
            int from = BoardState.Index(row, column);
            var unit = game.Board.At(from);
            manager.SelectCell(from);
            manager.DropOnCell(target);
            if (unit == null || game.Board.At(target) != unit || unit.MovesLeft != 0)
                throw new InvalidOperationException($"推进失败 {from} -> {target}");
        }

        Move(5, 3, Ally);
        Require(game.Preview(BattleAction.Move(1, game.Board.At(Ally).Id, Caster)).Reason == FailureReason.NoMoves &&
            BoardState.Distance(Ally, EnemyCaster) == 2, "first advance cannot reach melee or move twice");
        Move(6, 3, Caster);
        manager.NextTurn();
        Move(1, 3, Foe);
        Move(1, 4, Opponent);
        Move(0, 3, EnemyCaster);
        manager.NextTurn();
        manager.View.ClearFeedback();
    }

    private IEnumerable CheckTransitions()
    {
        var game = manager.Battle;
        var player = game.Player(game.CurrentPlayer);
        var hand = player.Hand.ToArray();
        var guard = hand.Single(c => c.Card.CardId == "guard");
        int deckCount = player.DeckCount;
        var adept = game.Board.At(Caster);
        var foe = game.Board.At(Foe);
        var status = foe.Statuses.Single();
        int remaining = status.RemainingTurns;
        var history = manager.History.ToArray();
        var frame = new WaitForEndOfFrame();
        Press(Hud.language);
        yield return frame;
        // 收起技能结算后剩余的移动提示，切图和重载应保留原选中单位与整副手牌。
        Press(Hud.cancel);
        yield return frame;

        void CheckState()
        {
            Require(manager.Battle == game && transition.Current.Battle == game && game.ExecutionId == OpeningMoves + 2 &&
                game.CurrentPlayer == 1 && game.TurnNumber == 3 && game.Board.At(Caster) == adept &&
                manager.View.BoundAt(Foe) == foe && foe.CurrentHealth == 3 && foe.Statuses.Single() == status &&
                status.RemainingTurns == remaining && foe.Attack == 2 && adept.AttacksLeft == 0 &&
                adept.MovesLeft == 1 && game.Player(1).Spirituality == 4 && game.Player(1).Gold == 8 &&
                manager.History.SequenceEqual(history) && manager.Journal.Count == 2 && manager.Journal[1].Fact.EntryId == "mark", "same battle, status, independent action counts, costs and history");
            Require(transition.English && transition.UI.Text("test.adept") == "Adept" &&
                manager.Selected == adept && DeploymentClosed() && manager.Chosen.Count == 0 &&
                game.Board.At(Deployment) == null && player.Hand.SequenceEqual(hand) && player.DeckCount == deckCount,
                "language, selected unit, hand instances and deck retained without a pending action");
        }

        CheckState();
        for (int pass = 0; pass < 2; pass++)
        {
            var previous = transition.Current;
            var scene = previous.gameObject.scene;
            string mapKey = previous.mapKey;
            var view = previous.View;
            var ui = transition.UI;
            if (pass == 0)
                Press(Hud.switchMap);
            else
            {
                Require(SceneManager.SetActiveScene(ui.gameObject.scene), "set UI active before switching maps");
                Require(transition.SwitchMap(), "switch from UI as active scene");
            }

            Require(transition.IsBusy && !transition.SwitchMap() && !transition.ReloadUI(),
                "reject competing requests during map switch");
            foreach (var step in WaitForScenes())
                yield return step;

            Require(!previous && !scene.isLoaded && transition.UI == ui && transition.Current.mapKey != mapKey &&
                transition.Current.View != view && view.BoundAt(Caster) == null, "old combat unloaded and view detached");
            CheckScenes();
            CheckState();
            Screenshot(transition.Current.gameObject.scene.name + "Map");
        }

        var oldUI = transition.UI;
        var oldScene = oldUI.gameObject.scene;
        var map = transition.Current;
        var board = manager.View;
        Press(Hud.reloadUI);
        Require(transition.IsBusy && !transition.ReloadUI() && !transition.SwitchMap(),
            "reject competing requests during UI reload");
        foreach (var step in WaitForScenes())
            yield return step;

        Require(!oldUI && !oldScene.isLoaded && transition.Current == map && manager.View == board,
            "old UI unloaded, current map unchanged");
        CheckScenes();
        CheckState();
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in DragHandTo(HandButton("guard"), Deployment))
            yield return step;
        Require(Deploying(guard, 5) && player.Gold == 8 && player.Hand.SequenceEqual(hand),
            "fresh unit drag after UI reload previews the exact copy without spending");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        RemoveMouse();
        Require(DeploymentClosed() && game.ExecutionId == OpeningMoves + 3 && game.Board.At(Deployment)?.SourceHandId == guard.Id &&
            game.Board.At(Deployment).Card == guard.Card && player.Hand.SequenceEqual(hand.Where(c => c.Id != guard.Id)) &&
            game.Player(1).Gold == 6 && game.Player(1).Spirituality == 4,
            "fresh drop after UI reload spends only the guard once");
        Press(Hud.language);
        yield return frame;
        Require(!transition.English && transition.UI.Text("test.adept") == "秘术师", "new UI receives one language click");
    }

    private bool HandMatches()
    {
        var battle = manager.Battle;
        var hand = battle.Player(battle.CurrentPlayer).Hand;
        if (Hud.samples.Length != 10 || hand.Count > Hud.samples.Length || !manager.Hand.SequenceEqual(hand) ||
            transition.UI.OpponentHandCount != battle.Player(1 - battle.CurrentPlayer).Hand.Count)
            return false;

        for (int i = 0; i < Hud.samples.Length; i++)
        {
            var slot = Hud.samples[i];
            bool visible = i < hand.Count;
            if (slot.gameObject.activeInHierarchy != visible || (visible &&
                !slot.title.text.Contains(transition.UI.Text("test." + hand[i].Card.CardId))))
                return false;
        }
        return true;
    }

    // 收起与升起时都只检查手牌的可见命中区，不以屏幕外的完整卡图为按压位置。
    private void CheckFan(bool expanded = false)
    {
        float lift = expanded ? HandFan.Rise : 0;
        var cards = Hud.samples.Take(manager.Hand.Count).ToArray();
        var points = cards.Select(ButtonPoint).ToArray();
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var screen = new Rect(Vector2.zero, new Vector2(Screen.width, Screen.height) / scale)
        {
            center = new Vector2(720, 450)
        };
        var pointer = new PointerEventData(EventSystem.current);
        var hits = new List<RaycastResult>();
        bool OwnCenter(int index)
        {
            var slot = HandFan.Slot(screen, index, cards.Length, false, lift);
            float angle = HandFan.Angle(index, cards.Length, false);
            pointer.position = points[index];
            EventSystem.current.RaycastAll(pointer, hits);
            return Vector2.Distance(ScreenPoint(slot.center), pointer.position) < 1 &&
                Mathf.Abs(Mathf.DeltaAngle(-angle, Tilt(cards[index]))) < 0.1f &&
                HandFan.Hit(screen, slot.center, cards.Length, lift) == index &&
                (expanded ? slot.yMin < HandFan.Slot(screen, index, cards.Length, false).yMin :
                    slot.yMin > BoardGeometry.Table.yMax) &&
                points[index].y > 0 && points[index].y < Screen.height * 0.15f &&
                hits.Count > 0 && hits[0].gameObject.GetComponentInParent<HudButton>() == cards[index];
        }
        float Tilt(HudButton slot) => Mathf.DeltaAngle(0, slot.transform.eulerAngles.z);
        Require(HandMatches() && Mathf.Approximately(transition.UI.HandLift, lift) && cards.Length >= 4 &&
            Enumerable.Range(0, cards.Length).All(i => OwnCenter(i) && (i == 0 || points[i].x > points[i - 1].x)) &&
            Tilt(cards.First()) * Tilt(cards.Last()) < 0 &&
            points[cards.Length / 2].y > Mathf.Max(points.First().y, points.Last().y),
            $"all {cards.Length} visible hand slots match their rotated hit areas at lift {lift}");
        int backs = transition.UI.OpponentHandCount;
        Require(backs > 0 && Enumerable.Range(0, backs).All(i =>
        {
            var slot = HandFan.Slot(screen, i, backs, true);
            return slot.yMax > screen.yMin && slot.yMax < BoardGeometry.Table.yMin &&
                HandFan.Hit(screen, new Vector2(slot.center.x, slot.yMax - 10), cards.Length, lift) == -1;
        }), $"the {backs} opposing card backs stay along the top edge without any playable targets");
        if (cards.Length == 10)
            CheckCostBadges();
    }

    // 在实际旋转后的牌角读回数字颜色，避免只验证规则有费用，却被相邻牌或窗口裁掉。
    private void CheckCostBadges()
    {
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var screen = new Rect(Vector2.zero, new Vector2(Screen.width, Screen.height) / scale)
        {
            center = new Vector2(720, 450)
        };
        int count = manager.Hand.Count;
        float lift = transition.UI.HandLift;
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        void CheckDigit(Vector2 anchor, bool spirit)
        {
            // 只采样角标内部，排除同色边线。用可见字形外接框检查居中，允许小窗口的像素取整。
            var center = ScreenPoint(anchor);
            var point = Vector2Int.RoundToInt(center);
            int radius = Mathf.CeilToInt(9 * scale);
            int pixels = 0;
            var min = Vector2.one * radius;
            var max = -min;
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                var offset = new Vector2(point.x + x + 0.5f, point.y + y + 0.5f) - center;
                float distance = spirit ? offset.magnitude : Mathf.Abs(offset.x) + Mathf.Abs(offset.y);
                if (distance > 9 * scale)
                    continue;

                var c = image.GetPixel(point.x + x, point.y + y);
                if (spirit ? c.g > 0.5f && c.g > c.r + 0.14f && c.b > c.r :
                    c.r > 0.5f && c.r > c.b + 0.18f && c.g > c.b)
                {
                    min = Vector2.Min(min, offset);
                    max = Vector2.Max(max, offset);
                    pixels++;
                }
            }
            var shift = (min + max) / 2;
            if (pixels < 4 || Mathf.Max(Mathf.Abs(shift.x), Mathf.Abs(shift.y)) > Mathf.Max(1.5f, scale))
                throw new InvalidOperationException($"{(spirit ? "灵性" : "金镑")}费用显示异常，位置 {point}，有效像素 {pixels}，偏移 {shift}");
        }

        try
        {
            for (int i = 0; i < count; i++)
            {
                var slot = HandFan.Slot(screen, i, count, false, lift);
                for (int side = 0; side < 2; side++)
                {
                    bool spirit = side == 1;
                    var anchor = HandFan.CostCenter(screen, i, count, lift, spirit);
                    if ((anchor.x > slot.center.x) != spirit || anchor.y >= slot.center.y ||
                        HandFan.Hit(screen, anchor, count, lift) != i)
                        throw new InvalidOperationException($"第 {i + 1}/{count} 张手牌的费用位置或命中错误，位置 {anchor}");
                    CheckDigit(anchor, spirit);
                }
            }
            if (transition.UI.IsDragging)
            {
                var held = manager.View.HeldBounds;
                if (held.width <= 0 || held.height <= 0)
                    throw new InvalidOperationException("拖拽时没有跟手的浮牌");
                CheckDigit(HandFan.CostCenter(held, false), false);
                CheckDigit(HandFan.CostCenter(held, true), true);
            }
            Debug.Log($"PASS all {count} hand cards show centered gold and spirit digits at their upper corners, lift {lift}, dragging {transition.UI.IsDragging}");
        }
        finally
        {
            Destroy(image);
        }
    }

    // 在同一局中模拟不同窗口的像素取整。实际窗口另由 GraphicRaycaster 和鼠标验收。
    private static void CheckViewportHits(CombatScene map)
    {
        foreach (var size in new[] { new Vector2(640, 360), new Vector2(800, 600),
            new Vector2(1440, 900), new Vector2(1920, 1080), new Vector2(2520, 1080) })
        {
            float scale = Mathf.Min(size.x / 1440f, size.y / 900f);
            var screen = new Rect(Vector2.zero, size / scale) { center = new Vector2(720, 450) };
            Vector2 Pixel(Vector2 p) => screen.min + (Vector2)Vector2Int.RoundToInt((p - screen.min) * scale) / scale;
            foreach (int side in new[] { 0, 1 })
            {
                var geometry = new BoardGeometry(map.boardRoot.position, map.cellSize, side);
                Require(Enumerable.Range(0, BoardState.TargetCount).All(i =>
                {
                    bool Visible(Vector2 point) => screen.Contains(point) && HandFan.Hit(screen, point, 10) == -1;
                    if (BoardState.IsReserve(i))
                    {
                        var slot = geometry.PlayerCell(BoardState.ReserveOwner(i), i % BoardState.Columns);
                        var center = Pixel(slot.center);
                        return Visible(center) && slot.Contains(center);
                    }

                    foreach (var corner in FaceCorners.Append(Vector2.one * 0.5f))
                    {
                        var uv = Vector2.Lerp(corner, Vector2.one * 0.5f, 0.06f);
                        var point = Pixel(geometry.CardPoint(i, uv.x, uv.y));
                        if (!Visible(point) || geometry.HitTest(point, false) != i || !geometry.ContainsCard(i, point))
                            return false;
                    }
                    return !geometry.ContainsCard(i, geometry.CardPoint(i, -0.02f, 0.5f)) &&
                        !geometry.ContainsCard(i, geometry.CardPoint(i, 0.5f, 1.02f));
                }), $"{map.name} {size} P{side + 1} all 63 projected targets survive rounding and tooltips exclude card margins");
            }
            for (int count = 1; count <= 10; count++)
                foreach (float lift in new[] { 0f, HandFan.Rise * 0.5f, HandFan.Rise })
                    for (int i = 0; i < count; i++)
                    {
                        var rest = Pixel(HandFan.Slot(screen, i, count, false).center);
                        var lifted = Pixel(HandFan.Slot(screen, i, count, false, lift).center);
                        if (HandFan.Hit(screen, rest, count, lift) != i || HandFan.Hit(screen, lifted, count, lift) != i)
                            throw new InvalidOperationException($"窗口 {size} 升起 {lift} 时第 {i + 1}/{count} 张牌命中漂移");
                        for (int side = 0; side < 2; side++)
                        {
                            var cost = Pixel(HandFan.CostCenter(screen, i, count, lift, side == 1));
                            if (HandFan.Hit(screen, cost, count, lift) != i)
                                throw new InvalidOperationException($"窗口 {size} 升起 {lift} 时第 {i + 1}/{count} 张牌的费用角标越界");
                        }
                    }
        }
        Debug.Log("PASS folded and lifted hand centers and both cost badges hit their cards from small to ultrawide windows");
    }

    // 指针停留在原位置。牌面升起不能把悬停对象换成相邻副本，也不能产生一次按压。
    private IEnumerable CheckFanMotion(int index, string screenshot, bool leave = true)
    {
        var ui = transition.UI;
        // 先让新回合或新场景的布局在中性位置稳定一帧，再从收起状态进入手牌。
        var outside = ScreenPoint(new Vector2(350, 450));
        foreach (var step in Point(outside))
            yield return step;
        Require(testMouse != null && Pointer.current == testMouse &&
            Vector2.Distance(testMouse.position.ReadValue(), outside) < 1 &&
            ui.HandHover < 0 && ui.HandLift == 0 && HandMatches(),
            "the input system reports the test mouse off the folded hand after refreshing the active player's slots");
        var hand = manager.Hand.ToArray();
        var original = hand.Select((_, i) => ButtonPoint(Hud.samples[i])).ToArray();
        int execution = manager.Battle.ExecutionId;
        float previous = 0;
        double deadline = Time.realtimeSinceStartupAsDouble + 2;
        do
        {
            foreach (var step in Point(original[index]))
                yield return step;
            if (Pointer.current != testMouse || Vector2.Distance(testMouse.position.ReadValue(), original[index]) >= 1)
                throw new InvalidOperationException($"第 {index + 1} 张手牌指针位置不符，预期 {original[index]}，实际 {Pointer.current?.position.ReadValue()}");
            if (ui.HandHover != index || ui.HandLift < previous || ui.HandLift > HandFan.Rise ||
                ui.IsDragging || manager.Playing != null || manager.Battle.ExecutionId != execution)
                throw new InvalidOperationException($"悬停第 {index + 1} 张牌时命中或高度异常，索引 {ui.HandHover}，抬升 {ui.HandLift}");
            previous = ui.HandLift;
        }
        while (!Mathf.Approximately(previous, HandFan.Rise) && Time.realtimeSinceStartupAsDouble < deadline);

        CheckFan(true);
        Require(original.Select((p, i) => ButtonPoint(Hud.samples[i]).y > p.y).All(ok => ok) &&
            manager.Hand.SequenceEqual(hand) && Hud.instruction.text.StartsWith(transition.UI.Text("test." + hand[index].Card.CardId)),
            $"P{manager.Battle.CurrentPlayer + 1} raises the whole fan but inspects exactly slot {index + 1}");
        Screenshot(screenshot);
        if (!leave)
            yield break;
        foreach (var step in Point(outside))
            yield return step;
        Require(ui.HandHover < 0 && Mathf.Approximately(ui.HandLift, 0) && manager.Hand.SequenceEqual(hand) &&
            original.Select((p, i) => Vector2.Distance(ButtonPoint(Hud.samples[i]), p) < 0.5f).All(ok => ok),
            "leaving the fan restores every visible slot without drifting or reordering the hand");
    }

    // 十张手牌逐张用虚拟鼠标按住、拖离、取消。覆盖同名牌、相邻遮挡和无施法者时的禁用牌。
    private IEnumerable CheckFullHand(HandCard[] copies)
    {
        var battle = manager.Battle;
        int gold = battle.Player(battle.CurrentPlayer).Gold;
        int execution = battle.ExecutionId;
        var point = CellPoint(Ally);
        // 中间两张重叠处属于右侧后绘制的牌。射线与绘制层的逆变换应命中同一副本。
        var overlap = (ButtonPoint(Hud.samples[4]) + ButtonPoint(Hud.samples[5])) * 0.5f;
        var ray = new PointerEventData(EventSystem.current) { position = overlap };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(ray, hits);
        foreach (var step in Point(overlap))
            yield return step;
        Require(hits.Count >= 2 && hits[0].gameObject.GetComponentInParent<HudButton>() == Hud.samples[5] &&
            hits[1].gameObject.GetComponentInParent<HudButton>() == Hud.samples[4] &&
            Hud.instruction.text.StartsWith(transition.UI.Text("test." + copies[5].Card.CardId)),
            "overlapping card edges resolve to the frontmost hand slot");
        for (int i = 0; i < copies.Length; i++)
        {
            var copy = copies[i];
            bool playable = manager.PreviewHand(copy) == FailureReason.None;
            foreach (var step in DragHandTo(Hud.samples[i], Ally))
                yield return step;
            Require(transition.UI.IsDragging == playable && manager.PlayingCopy == (playable ? copy : null),
                $"full hand slot {i + 1} starts only its own eligible copy");
            foreach (var step in Point(point, true, true))
                yield return step;
            foreach (var step in Point(point))
                yield return step;
            Require(DeploymentClosed() && HandMatches() && manager.Hand.SequenceEqual(copies) &&
                battle.ExecutionId == execution && battle.Player(battle.CurrentPlayer).Gold == gold,
                $"canceling slot {i + 1} preserves the complete fan, gold and battle");
        }
    }

    // 正常开局不改配置。双方只结束回合，逐个核对抽牌、金镑、满手弃置以及场外英雄疲劳。
    private IEnumerable CheckOpeningDeck()
    {
        const int deckSize = 26;
        const int afterOpening = deckSize - 4;
        const int firstFatigue = 2 * afterOpening + 1;
        const int finalTurn = firstFatigue + 2 * 7;
        var game = manager.Battle;
        var p1 = game.Player(0);
        var p2 = game.Player(1);
        var frame = new WaitForEndOfFrame();
        Require(game.HasDecks && game.TurnNumber == 1 && game.CurrentPlayer == 1 &&
            Enumerable.Range(0, BoardState.Size).All(cell => game.Board.At(cell) == null) &&
            game.Hero(0).IsOffBoard && game.Hero(1).IsOffBoard, "real deck match starts with just two reserve heroes");
        Require(p1.Hand.Count == 4 && p1.DeckCount == afterOpening && p1.Hand.All(c => c.OwnerId == 0 && c.DrawnTurn == 0) &&
            p2.Hand.Count == 5 && p2.DeckCount == afterOpening - 1 && p2.Hand.All(c => c.OwnerId == 1) &&
            p2.Hand.Count(c => c.DrawnTurn == 0) == 4 && p2.Hand.Last().DrawnTurn == 1 &&
            p2.Gold == 1 && p2.MaxGold == 1 && p2.Spirituality == 6 && p2.MaxSpirituality == 6 &&
            HandMatches(), "both players receive four cards and the first player draws one more");
        CheckFan();
        var opening = p2.Hand.ToArray();
        var artwork = transition.Current.boardArtwork;
        Require(!Hud.commands.gameObject.activeInHierarchy && !Hud.targeting.gameObject.activeInHierarchy &&
            !Hud.reset.gameObject.activeInHierarchy, "automatic handover does not open an inspector or debug controls");
        Screenshot("TableDusk");
        for (int pass = 0; pass < 2; pass++)
        {
            Require(transition.SwitchMap(), "switch the illustrated board before the first move");
            foreach (var step in WaitForScenes())
                yield return step;

            var current = transition.Current;
            Require(current.boardArtwork && (current.boardArtwork == artwork) == (pass == 1) &&
                manager.Battle == game && game.TurnNumber == 1 && game.ExecutionId == 0 &&
                game.Hero(0).IsOffBoard && game.Hero(1).IsOffBoard && manager.Hand.SequenceEqual(opening) &&
                Enumerable.Range(0, BoardState.Size).All(i => game.Board.At(i) == null),
                "map artwork switches without drawing cards, replacing heroes or populating the empty battlefield");
            CheckScenes();
            CheckViewportHits(current);
            Screenshot(pass == 0 ? "TableMist" : "DeckOpening");
        }

        var full = Array.Empty<HandCard>();
        for (int turn = 2; turn <= finalTurn; turn++)
        {
            Press(Hud.endTurn);
            yield return frame;
            int owner = turn % 2;
            int ownTurn = (turn + 1) / 2;
            var player = game.Player(owner);
            int fatigue = Math.Max(0, ownTurn - afterOpening);
            int health = Math.Max(0, 30 - fatigue * (fatigue + 1) / 2);
            Require(manager.Battle == game && game.TurnNumber == turn && game.CurrentPlayer == owner &&
                player.Hand.Count == Math.Min(4 + ownTurn, 10) && player.DeckCount == Math.Max(afterOpening - ownTurn, 0) &&
                player.DiscardCount == Math.Min(deckSize - 10, Math.Max(0, ownTurn - 6)) && player.Fatigue == fatigue &&
                game.Hero(owner).CurrentHealth == health && HealthMatches(owner, health) &&
                player.Gold == Math.Min(10, ownTurn) && player.MaxGold == player.Gold && player.Spirituality == 6 &&
                PlayerPanelMatches(0) && PlayerPanelMatches(1) && (turn == finalTurn || HandMatches()),
                $"turn {turn} P{owner + 1} draws once, hand {player.Hand.Count}, deck {player.DeckCount}, " +
                $"discard {player.DiscardCount}, gold {player.Gold}, fatigue {fatigue}, health {health}");

            if (turn == 2)
            {
                Require(p2.Hand.SequenceEqual(opening) && p1.Hand.All(c => c.OwnerId == 0) &&
                    p1.Hand.Last().DrawnTurn == 2 && !manager.Hand.Intersect(opening).Any(),
                    "turn switch exposes only the new active hand without redrawing for the opponent");
                CheckFan();
                Screenshot("DeckTurn");
            }
            if (turn == 11)
            {
                full = p2.Hand.ToArray();
                CheckFan();
                Screenshot("DeckFull");
                foreach (var step in CheckFanMotion(4, "DeckFullExpanded"))
                    yield return step;
                foreach (var step in CheckFullHand(full))
                    yield return step;
            }
            if (turn == 13)
            {
                Require(p2.Hand.SequenceEqual(full) && game.LastResult.Events.Any(f => f.Kind == BattleEventType.HandFull),
                    "overflow discards the newly drawn card and keeps all ten held copies");
                Screenshot("DeckOverflow");
            }
            if (turn == firstFatigue)
            {
                Require(game.Hero(0).CurrentHealth == 30 && p1.Fatigue == 0 &&
                    game.LastResult.Events.Any(f => f.Kind == BattleEventType.Fatigue),
                    "only the first empty draw damages the active reserve hero");
                Require(Hud.detail.text.Contains(transition.UI.Text("test.nextFatigue")) && Hud.detail.text.EndsWith("2"),
                    "empty deck shows the next fatigue cost even with a full hand");
                Screenshot("DeckFatigue");
            }
        }

        Require(game.IsFinished && game.WinnerId == 0 && p1.Fatigue == 7 && game.Hero(0).CurrentHealth == 2 &&
            p2.Fatigue == 8 && game.Hero(1).IsDead && transition.UI.ShowingResult && !Hud.endTurn.button.IsInteractable() &&
            game.LastResult.Events.Count(f => f.Kind == BattleEventType.MatchEnded) == 1,
            "the eighth failed draw ends the game once and leaves the other hero alive");
        Screenshot("DeckFatigueResult");
        var result = game.LastResult;
        manager.NextTurn();
        Require(game.LastResult == result && game.TurnNumber == finalTurn && p2.Fatigue == 8, "no draw after fatigue defeat");
        Press(Hud.reset);
        yield return frame;
        var fresh = manager.Battle;
        Require(fresh != game && !fresh.IsFinished && fresh.Player(1).Hand.Count == 5 &&
            fresh.Player(1).DeckCount == afterOpening - 1 && fresh.Player(0).Hand.Count == 4 && fresh.Player(1).Gold == 1 &&
            Enumerable.Range(0, 2).All(id => fresh.Player(id).Fatigue == 0 && fresh.Player(id).DiscardCount == 0 &&
                fresh.Hero(id).CurrentHealth == 30) && HandMatches(), "restart deals fresh hands and clears fatigue and overflow");

        // 第二个己方回合已有两金镑。若六张全为魔法，必含庇护或星幕。
        for (int i = 0; i < 2; i++)
        {
            Press(Hud.endTurn);
            yield return frame;
        }
        // 最多连续抽到十一张魔法。每次先用一张再自然补抽，保留原牌序和六张手牌。
        int spellsUsed = 0;
        while (manager.Hand.All(c => c.Card is not UnitDefinition) && spellsUsed < 6)
        {
            string spell = manager.Hand
                .First(c => c.Card.CardId == "ward" || c.Card.CardId == "aegis").Card.CardId;
            int cell = spell == "ward" ? BoardState.Reserve(1, 3) : BoardState.Index(3, 3);
            foreach (var step in DragHandTo(HandButton(spell), cell))
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            spellsUsed++;
            for (int i = 0; i < 2; i++)
            {
                Press(Hud.endTurn);
                yield return frame;
            }
        }
        int gold = 2 + spellsUsed;
        int deckCount = afterOpening - gold;
        var held = manager.Hand.ToArray();
        int index = Array.FindIndex(held, card => card.Card is UnitDefinition);
        Require(index >= 0 && held.Length == 6 && fresh.Player(1).DiscardCount == spellsUsed &&
            fresh.Player(1).DeckCount == deckCount, "shuffled deck reaches a playable unit without replacing any draws");
        var copy = held[index];
        int row = BoardState.DeploymentRow(1, ((UnitDefinition)copy.Card).ActionType);
        int target = BoardState.Index(row, 2);
        foreach (var step in DragHandTo(Hud.samples[index], target))
            yield return step;
        Require(Deploying(copy, row) && manager.Hand.SequenceEqual(held) && held.Length == 6 &&
            fresh.Board.At(target) == null && fresh.Player(1).Gold == gold && fresh.ExecutionId == spellsUsed,
            "dragging a shuffled unit previews only its deployment row without payment");
        foreach (var step in Point(CellPoint(target)))
            yield return step;
        RemoveMouse();
        var remaining = held.Where(card => card != copy).ToArray();
        Require(DeploymentClosed() && fresh.Board.At(target)?.SourceHandId == copy.Id && fresh.ExecutionId == spellsUsed + 1 &&
            manager.Hand.SequenceEqual(remaining) && fresh.Player(1).Gold == gold - copy.Card.BaseCost.Gold &&
            fresh.Player(1).DeckCount == deckCount && HandMatches(), "real deck drop removes just that copy and pays its price");
        for (int i = 0; i < 2; i++)
        {
            Press(Hud.endTurn);
            yield return frame;
        }
        Require(manager.Hand.Count == 6 && manager.Hand.Take(5).SequenceEqual(remaining) &&
            manager.Hand.Last().DrawnTurn == 5 + spellsUsed * 2 && fresh.Player(1).DeckCount == deckCount - 1 &&
            fresh.Player(1).Gold == gold + 1, "a later turn appends a fresh card after the five remaining copies and refills gold");
    }

    // 仅给验收局的秘术师副本设置一次性灵性费用，保留原资产及其主动技能费用。
    private IEnumerable CheckDualCosts(CombatSetup_SO setup)
    {
        var cards = setup.cards;
        var original = cards.Single(c => c.CardId == "adept");
        var clone = Instantiate(original);
        var entries = setup.p1Deck.entries;
        int gold = setup.gold;
        try
        {
            JsonUtility.FromJsonOverwrite("{\"baseCost\":{\"gold\":2,\"spirituality\":3}}", clone);
            setup.gold = 2;
            setup.cards = cards.Select(c => c == original ? clone : c).ToArray();
            setup.p1Deck.entries = entries.Select(e => e.card == original ?
                new DeckData_SO.Entry { card = clone, count = e.count } : e).ToArray();
            manager.StartMatch(transition.Current);
            foreach (var step in Point(ScreenPoint(new Vector2(350, 450))))
                yield return step;
            var game = manager.Battle;
            var owner = game.Player(1);
            var copy = manager.Hand.Single(c => c.Card.CardId == clone.CardId);
            int cell = BoardState.Index(6, 2);
            bool Intact() => owner.Gold == 2 && owner.Spirituality == 3 && owner.Hand.Contains(copy) &&
                game.ExecutionId == 0 && game.Board.At(cell) == null;
            Require(Intact() && copy.Card.BaseCost.Gold == 2 && copy.Card.BaseCost.Spirituality == 3 &&
                original.BaseCost.Spirituality == 0 && HandButton("adept").button.IsInteractable(),
                "only the cloned adept costs both two gold and three spirit on deployment");
            CheckCostBadges();
            Screenshot("DualCostHand");
            foreach (var step in DragHandTo(HandButton("adept"), cell))
                yield return step;
            Require(Intact() && Deploying(copy, 6) && manager.View.LandingCell == cell,
                "previewing a dual-cost unit reserves neither resource");
            CheckCostBadges();
            Screenshot("DualCostDrag");
            foreach (var step in Point(CellPoint(cell), true, true))
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            Require(Intact() && DeploymentClosed(), "canceling clears both previews without spending gold or spirit");
            foreach (var step in DragHandTo(HandButton("adept"), cell))
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            var unit = transition.Current.unitRoot.GetComponentsInChildren<UnitView>().Single(u => u.Cell == cell);
            var labels = unit.GetComponentsInChildren<UnityEngine.UI.Text>().Where(t => t.enabled).ToArray();
            Require(DeploymentClosed() && game.ExecutionId == 1 && !owner.Hand.Contains(copy) &&
                unit.State.SourceHandId == copy.Id && owner.Gold == 0 && owner.Spirituality == 0 &&
                labels.Length == 3 && labels.Select(t => t.name).ToHashSet().SetEquals(new[] { "Attack", "Armor", "Health" }),
                "release pays both costs once and the deployed unit shows only attack, armor and health");
            Screenshot("DualCostOnBoard");
        }
        finally
        {
            setup.cards = cards;
            setup.p1Deck.entries = entries;
            setup.gold = gold;
            Destroy(clone);
        }
    }

    // 用固定的六张牌定位扇形两端与同名牌。五张起手加首次抽牌后牌库已空，方便复查疲劳和护甲。
    private IEnumerable CheckHandActions(CombatSetup_SO setup)
    {
        var frame = new WaitForEndOfFrame();
        setup.usePlacement = false;
        setup.firstPlayerDraws = true;
        setup.openingHand = 5;
        setup.drawsPerTurn = 1;
        setup.spirituality = 1;
        setup.p1Deck.entries = new[] { "guard", "adept", "scout", "ward", "ward", "scout" }
            .Select(id => new DeckData_SO.Entry { card = setup.cards.Single(c => c.CardId == id), count = 1 }).ToArray();
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in CheckDualCosts(setup))
            yield return step;
        manager.StartMatch(transition.Current);
        yield return frame;
        var game = manager.Battle;
        var player = game.Player(1);
        var hand = player.Hand.ToArray();
        var scout = hand[5];
        Require(HandMatches() && hand[2].Card == scout.Card && scout.Id != hand[2].Id &&
            player.Spirituality == 3 && player.Gold == 1 && player.DeckCount == 0 &&
            !HandButton("guard").button.IsInteractable() && HandButton("scout").button.IsInteractable(),
            "one gold disables the guard, while two identical scouts have different hand IDs");
        var guardPoint = ButtonPoint(HandButton("guard"));
        foreach (var step in Click(guardPoint))
            yield return step;
        Require(Hud.detail.text == transition.UI.Text("fail.Gold"), "hover explains the missing gold for a disabled card");
        Require(manager.Playing == null && !Hud.confirm.gameObject.activeSelf && player.Hand.SequenceEqual(hand),
            "an unaffordable hand card cannot start deployment");
        foreach (var step in DragHandTo(HandButton("guard"), Deployment))
            yield return step;
        Require(!transition.UI.IsDragging && manager.Playing == null && manager.Legal.Count == 0,
            "dragging an unaffordable unit produces no deployment preview");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        Require(DeploymentClosed() && game.ExecutionId == 0 && game.Board.At(Deployment) == null &&
            player.Gold == 1 && player.Hand.SequenceEqual(hand), "dropping an unaffordable card cannot spend or deploy");
        CheckFan();
        var secondScout = ButtonPoint(Hud.samples[5]);
        foreach (var step in Point(secondScout))
            yield return step;
        foreach (var step in Point(secondScout, true))
            yield return step;
        foreach (var step in Point(secondScout, true, scroll: 120))
            yield return step;
        Require(HandMatches() && Hud.samples[2].button.IsInteractable() && Hud.samples[5].button.IsInteractable(),
            "scrolling over a pressed card preserves both matching copies in the fan");
        foreach (var step in Point(secondScout))
            yield return step;
        Require(DeploymentClosed() && HandMatches() && player.Hand.SequenceEqual(hand),
            "releasing on the source slot leaves both copies in hand");
        bool Intact() => manager.Battle == game && game.ExecutionId == 0 && game.Board.At(Deployment) == null &&
            player.Hand.SequenceEqual(hand) && player.Gold == 1 && player.Spirituality == 3 &&
            player.DeckCount == 0 && player.Fatigue == 0 && HandMatches();

        int wrongRow = BoardState.Index(4, 2);
        foreach (var step in DragHandTo(Hud.samples[5], wrongRow))
            yield return step;
        Require(Deploying(scout, 5) && Intact() && manager.View.LandingCell == -1 && manager.View.HeldBounds.width > 0 &&
            manager.Preview(wrongRow, out _, out _) == FailureReason.WrongRow,
            "a wrong row floats the scout without a landing mark and preserves all seven front-rank highlights");
        Screenshot("DeployInvalid");
        foreach (var step in Point(CellPoint(wrongRow)))
            yield return step;
        Require(DeploymentClosed() && Intact() && game.Board.At(wrongRow) == null,
            "wrong-row release returns the card and clears all highlights");
        foreach (var step in DragHandTo(Hud.samples[5], Deployment))
            yield return step;
        Require(Deploying(scout, 5) && Intact(), "an eligible square previews the exact sixth-slot scout");
        foreach (var step in Point(ButtonPoint(Hud.samples[5]), true))
            yield return step;
        foreach (var step in Point(ButtonPoint(Hud.samples[5])))
            yield return step;
        Require(DeploymentClosed() && Intact(), "returning a drag to the hand neither clicks the slot nor deploys");

        foreach (var step in DragHandTo(Hud.samples[5], Deployment))
            yield return step;
        foreach (var step in Point(CellPoint(Deployment), true, true))
            yield return step;
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        Require(DeploymentClosed() && Intact(), "right-click cancels a legal drop before the left button is released");
        foreach (var step in Click(ButtonPoint(Hud.samples[2])))
            yield return step;
        Require(DeploymentClosed() && Intact(), "clicking the matching sibling cannot deploy either copy");

        // 按住跨越异步加载，松手时位置仍然合法。新的视图不能复用上一次的按压。
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var step in DragHandTo(Hud.samples[5], Deployment))
                yield return step;
            Require(Deploying(scout, 5) && Intact(), "a fresh drag after cancellation preserves card identity");
            if (pass == 0)
                Require(transition.SwitchMap(), "switch map during a legal unit drag");
            else
                Require(transition.ReloadUI(), "reload UI during a legal unit drag");
            foreach (var step in WaitForScenes())
                yield return step;
            foreach (var step in Point(CellPoint(Deployment)))
                yield return step;
            Require(DeploymentClosed() && Intact(), "release after scene replacement cannot commit or redraw");
        }
        foreach (var step in CheckFanMotion(5, "HandFan", false))
            yield return step;
        // 仍在牌内，只横移 12 个逻辑像素越过拖拽阈值。无需等到鼠标进入棋盘才收起。
        var raised = ButtonPoint(Hud.samples[5]);
        foreach (var step in Point(raised, true))
            yield return step;
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        foreach (var step in Point(raised + Vector2.left * (12 * scale), true))
            yield return step;
        Require(Deploying(scout, 5) && Intact() && FanRetracted(),
            "the fully lifted fan retracts and clears hover on the first drag frame while still over the hand");
        foreach (var step in Point(CellPoint(BoardState.Index(5, 2)), true))
            yield return step;
        Require(Deploying(scout, 5) && Intact() && FanRetracted() && manager.View.LandingCell == BoardState.Index(5, 2),
            "the fan stays retracted as the sixth-slot scout reaches the board");
        Screenshot("HandSelection");
        foreach (var step in Point(CellPoint(Deployment), true))
            yield return step;
        Require(Deploying(scout, 5) && Intact() && manager.View.LandingCell == Deployment,
            "moving across legal cells moves the landing mark without committing");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        var unit = game.Board.At(Deployment);
        Require(DeploymentClosed() && unit?.SourceHandId == scout.Id && unit.Card == scout.Card && unit.IsSleeping &&
            game.Board.At(BoardState.Index(5, 2)) == null &&
            game.ExecutionId == 1 && player.Gold == 0 && player.Spirituality == 3 && player.Hand.SequenceEqual(hand.Take(5)) &&
            HandMatches() && PlayerPanelMatches(1) && Hud.samples.All(s => !s.button.IsInteractable()) &&
            FanRetracted(),
            "release spends only the dragged copy at the final cell and reflows five remaining cards");
        CheckFan();
        var replay = BattleAction.Play(1, scout.Card.CardId, BoardState.Index(5, 2), scout.Id);
        Require(game.Execute(replay).Reason == FailureReason.NotInHand && game.ExecutionId == 1 &&
            game.Board.At(BoardState.Index(5, 2)) == null && player.Hand.Contains(hand[2]),
            "replaying a spent hand ID cannot consume its matching sibling");
        Screenshot("HandConfirmed");

        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(game.CurrentPlayer == 0 && HandMatches() && player.Gold == 0 && player.Spirituality == 3 &&
            game.Player(0).Hand.Count == 6 && game.Player(0).Gold == 1 && game.Player(0).Spirituality == 3,
            "the other player draws and recovers independently");
        var hero = game.Hero(0);
        var ward = game.Player(0).Hand.First(c => c.Card.CardId == "ward");
        foreach (var step in Click(ButtonPoint(HandButton("ward"))))
            yield return step;
        Require(DeploymentClosed() && hero.CurrentArmor == 0 && game.Player(0).Hand.Contains(ward),
            "clicking an event leaves the hand and shield untouched");
        var wardHand = game.Player(0).Hand.ToArray();
        foreach (int invalid in new[] { Ally, Deployment, BoardState.Reserve(1, 2) })
        {
            foreach (var step in DragHandTo(HandButton("ward"), invalid))
                yield return step;
            Require(AimingWard(ward) && !manager.Legal.Contains(invalid) && hero.CurrentArmor == 0 &&
                game.Player(0).Hand.SequenceEqual(wardHand), $"ward excludes empty or enemy cell {invalid} from its highlights");
            foreach (var step in Point(CellPoint(invalid)))
                yield return step;
            Require(DeploymentClosed() && game.ExecutionId == 1 && game.Player(0).Gold == 1 && hero.CurrentArmor == 0 &&
                game.Player(0).Hand.SequenceEqual(wardHand) && game.Player(0).DiscardCount == 0 &&
                unit.CurrentArmor == 0 && game.Hero(1).CurrentArmor == 0, $"invalid ward drop at {invalid} has no effect or cost");
        }
        int crown = BoardState.Reserve(0, 3);
        foreach (var step in DragHandTo(HandButton("ward"), crown))
            yield return step;
        Require(AimingWard(ward) && manager.Legal.Count == BoardState.Columns && manager.Legal.Contains(crown) &&
            hero.CurrentArmor == 0 && game.Player(0).Gold == 1 && game.Player(0).Hand.SequenceEqual(wardHand),
            "all seven friendly crowns preview the same reserve hero while the ward is held");
        Screenshot("DeployEventHero");
        foreach (var step in Point(CellPoint(crown)))
            yield return step;
        Require(DeploymentClosed() && hero.IsOffBoard && hero.CurrentArmor == 3 && unit.CurrentArmor == 0 &&
            game.Player(0).Hand.SequenceEqual(wardHand.Where(c => c != ward)) && game.Player(0).DiscardCount == 1 &&
            game.Player(0).Gold == 0 && game.ExecutionId == 2 && WardAppliedOnce(game, ward, hero),
            "release on one crown spends the exact ward and shields the reserve hero once");
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(game.CurrentPlayer == 1 && player.Gold == 2 && player.MaxGold == 2 && player.Spirituality == 5 &&
            player.Hand.SequenceEqual(hand.Take(5)) && HandButton("guard").button.IsInteractable() &&
            PlayerPanelMatches(1) && player.Fatigue == 1 && !unit.IsSleeping, "new turn refills grown gold and adds two spirit");
        Screenshot("HandRecovery");
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(game.CurrentPlayer == 0 && hero.CurrentArmor == 3 && hero.CurrentHealth == 29 &&
            HealthMatches(0, 29) && Hud.players[0].heroArmor.text.EndsWith("3") &&
            game.LastResult.Events.Single(e => e.Kind == BattleEventType.Fatigue).Armor == 0,
            "fatigue bypasses all three points of reserve hero armor");
        Screenshot("DeckArmor");

        var adept = game.Player(0).Hand.Single(c => c.Card.CardId == "adept");
        int back = BoardState.Index(0, 3);
        foreach (var step in DragHandTo(HandButton("adept"), back))
            yield return step;
        Require(Deploying(adept, 0) && game.Player(0).Gold == 2 && game.Board.At(back) == null,
            "P1 ranged deployment highlights only its own back row, now at the bottom");
        Screenshot("DeployRanged");
        foreach (var step in Point(CellPoint(back)))
            yield return step;
        Require(DeploymentClosed() && game.Board.At(back)?.SourceHandId == adept.Id && game.Board.At(back).IsSleeping &&
            game.Player(0).Gold == 0 && game.Player(0).Spirituality == 5 && game.Player(0).Hand.Count == 4 &&
            game.ExecutionId == 3, "ranged drop on the other side uses two gold, no spirit, and one card");

        // 用两张庇护复查空手牌、复用同一槽位以及最后一张打出后的空库提示。
        setup.openingHand = 0;
        setup.p1Deck.entries = new[] { new DeckData_SO.Entry { card = setup.cards.Single(c => c.CardId == "ward"), count = 2 } };
        manager.StartMatch(transition.Current);
        yield return frame;
        for (int i = 0; i < 2; i++)
        {
            if (i == 1)
            {
                Press(Hud.endTurn);
                yield return frame;
                Press(Hud.endTurn);
                yield return frame;
            }
            Require(manager.Hand.Count == 1 && !Hud.handEmpty.gameObject.activeInHierarchy &&
                HandMatches(), "one draw restores only the first hand slot");
            int heroCell = BoardState.Reserve(1, i == 0 ? 0 : BoardState.Columns - 1);
            foreach (var step in DragHandTo(Hud.samples[0], heroCell))
                yield return step;
            foreach (var step in Point(CellPoint(heroCell)))
                yield return step;
            Require(manager.Hand.Count == 0 && Hud.handEmpty.gameObject.activeInHierarchy && HandMatches() &&
                Hud.handEmpty.text == transition.UI.Text(i == 0 ? "test.emptyHand" : "test.noCards") &&
                Hud.instruction.text == transition.UI.Text("test.dragHero") && manager.Battle.Hero(1).CurrentArmor == (i + 1) * 3,
                "empty hand shows the correct pile message and offers hero entry without suggesting a card");
            Screenshot(i == 0 ? "HandEmpty" : "DeckEmpty");
        }
        RemoveMouse();
        Require(transition.SwitchMap(), "restore the opening map for the board fixtures");
        foreach (var step in WaitForScenes())
            yield return step;
    }

    private IEnumerator Run()
    {
        foreach (var step in WaitForScenes())
            yield return step;

        transition = TransitionManager.Instance;
        manager = transition.Combat;
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in Point(ScreenPoint(new Vector2(350, 450))))
            yield return step;
        CheckScenes();
        foreach (var step in CheckOpeningDeck())
            yield return step;

        // 旧战斗用例需要固定站位和手牌。只在验收进程中克隆配置，地图仍共用同一引用。
        var original = transition.Current.setup;
        var setup = Instantiate(original);
        var deck = ScriptableObject.CreateInstance<DeckData_SO>();
        setup.p1Deck = setup.p2Deck = deck;
        setup.shuffle = false;
        setup.firstPlayer = 1;
        setup.firstPlayerDraws = false;
        setup.handLimit = 10;
        void UseTestSetup(Scene scene, LoadSceneMode mode)
        {
            var map = GameScenes.Find<CombatScene>(scene);
            if (map && map.setup == original)
                map.setup = setup;
        }

        SceneManager.sceneLoaded += UseTestSetup;
        try
        {
            transition.Current.setup = setup;
            foreach (var step in CheckHandActions(setup))
                yield return step;
            foreach (var step in CheckSpellDrags(setup, original))
                yield return step;

            // 战斗布阵仍只使用原四种手牌，保留原有单卡、跨图和近战样例的固定顺序。
            var openingCards = new[] { "guard", "scout", "adept", "ward" }
                .Select(id => setup.cards.Single(c => c.CardId == id)).ToArray();
            setup.usePlacement = true;
            setup.gold = setup.goldCap = 8;
            setup.goldGrowth = 0;
            setup.spirituality = setup.spiritCap = 6;
            setup.recovery = 2;
            setup.openingHand = 4;
            setup.drawsPerTurn = 0;
            deck.entries = openingCards.Select(card => new DeckData_SO.Entry { card = card, count = 1 }).ToArray();
            foreach (var step in CheckCornerCards(setup))
                yield return step;
            manager.StartMatch(transition.Current);
            yield return new WaitForEndOfFrame();
            Require(manager.Battle.HasDecks && manager.Hand.Count == 4 && manager.Battle.Player(1).DeckCount == 0,
                "combat fixture uses finite hands with one copy of each card");
            foreach (var step in CheckCombat())
                yield return step;
        }
        finally
        {
            SceneManager.sceneLoaded -= UseTestSetup;
            transition.Current.setup = original;
            manager.StartMatch(transition.Current);
            Destroy(deck);
            Destroy(setup);
        }

        yield return new WaitForEndOfFrame();
        Require(manager.Battle.HasDecks && manager.Battle.TurnNumber == 1 && manager.Battle.ExecutionId == 0 &&
            manager.Battle.CurrentPlayer == original.firstPlayer, "original deck setup restored after combat fixtures");
        CheckScenes();
    }

    // 仅修改验收进程内克隆的布阵。第四角通过手牌实际部署，随后换边检查同一批牌。
    private IEnumerable CheckCornerCards(CombatSetup_SO setup)
    {
        var original = setup.placement;
        var adept = setup.cards.Single(card => card.CardId == "adept");
        CombatSetup_SO.Placement CornerUnit(int row, int column) =>
            new() { row = row, column = column, ownerId = row == 0 ? 0 : 1, card = adept };
        var map = transition.Current;
        var geometry = new BoardGeometry(map.boardRoot.position, map.cellSize, setup.firstPlayer);
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        try
        {
            setup.placement = original.Concat(new[] { CornerUnit(0, 0), CornerUnit(0, 6), CornerUnit(6, 0) }).ToArray();
            manager.StartMatch(map);
            yield return new WaitForEndOfFrame();
            var tiles = map.boardRoot.GetComponentsInChildren<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            Color Highlight(int row, int column)
            {
                tiles.Single(t => t.name == $"Cell ({row}, {column})").GetPropertyBlock(block);
                return block.GetColor("_TileHighlight");
            }
            var game = manager.Battle;
            var copy = manager.Hand.Single(c => c.Card.CardId == "adept");
            int last = BoardState.Index(6, 6);
            foreach (var step in DragHandTo(HandButton("adept"), last))
                yield return step;
            var held = manager.View.HeldBounds;
            var landing = Highlight(6, 6);
            var other = Highlight(6, 1);
            Require(held.width > 0 && held.height > 0 && manager.View.LandingCell == last &&
                !held.Contains(manager.View.Center(last)) && landing.a > 0 && landing.r > landing.g && landing.g > landing.b &&
                other.a > 0 && other.g > other.r && Highlight(3, 3).a == 0,
                "a floating card leaves the center of the gold landing tile clear, other legal tiles stay teal");
            var drop = ScreenPoint(geometry.CardPoint(last, 0.94f, 0.92f));
            foreach (var step in Point(drop, true))
                yield return step;
            var offset = manager.View.HeldBounds.center - held.center;
            Require(Deploying(copy, 6) && game.ExecutionId == 0 && game.Board.At(last) == null &&
                manager.View.LandingCell == last && offset.x > 10 && offset.y > 10 &&
                manager.View.HeldBounds.size == held.size && Highlight(6, 6) == landing &&
                !Instances<Canvas>().Any(c => c.isActiveAndEnabled && c.renderMode == RenderMode.WorldSpace &&
                    c.gameObject.scene == map.gameObject.scene && !c.GetComponentInParent<UnitView>()),
                "the same tile keeps its mark as the pointer moves diagonally and the floating card follows without snapping");
            Screenshot("PerspectiveDeploy");
            foreach (var step in Point(drop))
                yield return step;
            Require(DeploymentClosed() && game.ExecutionId == 1 && game.Board.At(last)?.SourceHandId == copy.Id &&
                Highlight(6, 1).a == 0,
                "dropping near the outer corner replaces the float with a single bound card and clears other highlights");

            var cornerCells = new[] { BoardState.Index(0, 0), BoardState.Index(0, 6), BoardState.Index(6, 0), last };
            var corners = cornerCells.Select(game.Board.At).ToArray();
            for (int side = 1; side >= 0; side--)
            {
                if (side == 0)
                    foreach (var step in Click(ButtonPoint(Hud.endTurn)))
                        yield return step;
                foreach (var step in Point(ScreenPoint(new Vector2(350, 450))))
                    yield return step;
                manager.View.ClearFeedback();
                yield return new WaitForEndOfFrame();
                Require(game.CurrentPlayer == side && corners.All(unit => unit != null) &&
                    corners.SequenceEqual(cornerCells.Select(game.Board.At)),
                    $"P{side + 1} sees all four corner units without replacing them");
                CheckScenes();
                Screenshot(side == 1 ? "PerspectiveCardsP2" : "PerspectiveCardsP1");
            }

            int source = BoardState.Index(0, 3), target = BoardState.Index(0, 6);
            foreach (var step in ClickSkill(source, "heal"))
                yield return step;
            foreach (var step in Point(CellPoint(target)))
                yield return step;
            foreach (var step in CheckSnap(source, target, false))
                yield return step;
            Screenshot("PerspectiveAimEdge");
            foreach (var step in Click(ButtonPoint(Hud.cancel)))
                yield return step;
            Require(game.ExecutionId == 1 && game.Player(0).Spirituality == 6,
                "canceling a corner aim keeps the active player's actions and spirituality");
        }
        finally
        {
            setup.placement = original;
            RemoveMouse();
        }
    }

    private IEnumerable CheckCombat()
    {
        var frame = new WaitForEndOfFrame();
        foreach (var step in CheckDirectActions())
            yield return step;

        var game = manager.Battle;
        var board = manager.View;
        var adept = game.Board.At(45);
        var foe = game.Board.At(10);
        void Pick(int cell) => manager.SelectCell(cell);

        Require(adept.Card.CardId == "adept" && game.ExecutionId == 0 && game.TurnNumber == 1 &&
            adept.CurrentArmor == 0 && board.BoundAt(45) == adept, "C-33 initial bind");
        Require(Enumerable.Range(0, BoardState.Size).All(i => board.HitTest(board.Center(i)) == i) &&
            board.HitTest(new Vector2(1300, 610)) == -1, "C-41 all cell centers and UI boundary");
        Screenshot("CombatTest");
        foreach (var step in CheckArtwork())
            yield return step;

        Require(Enumerable.Range(14, 21).All(cell => game.Board.At(cell) == null) &&
            Enumerable.Range(0, BoardState.Size).Select(game.Board.At).Where(unit => unit != null)
                .All(unit => unit.MaxMovesPerTurn == 1 && unit.MovementRange == 2),
            "three clear middle rows, one move of two squares per unit");
        Require(game.Preview(BattleAction.Activate(1, adept.Id, "shot", foe.Id)).Reason == FailureReason.OutOfRange,
            "opening caster cannot hit opposing front row");
        Pick(38);
        yield return frame;
        Require(manager.Legal.Contains(Ally) && !manager.Legal.Contains(Foe), "two steps in reach, three steps excluded");
        Screenshot("CombatAdvance");
        Press(Hud.cancel);
        yield return frame;
        AdvanceToContact();
        yield return frame;
        Require(game.Board.At(Caster) == adept && game.Board.At(Foe) == foe && game.TurnNumber == 3 &&
            game.ExecutionId == OpeningMoves && adept.MovesLeft == 1, "movement and turn refresh lead to contact");
        Press(Hud.skip);
        yield return frame;

        // 用同一只虚拟鼠标点击 HUD、指向棋盘并完成选取。
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        int diagonalAlly = BoardState.Index(5, 2);
        foreach (var step in ClickSkill(Caster, "link"))
            yield return step;
        foreach (var step in Click(CellPoint(Opponent)))
            yield return step;
        foreach (var step in Point(CellPoint(diagonalAlly)))
            yield return step;
        CheckArrow(Caster, diagonalAlly);
        Require(!transition.English && manager.TargetCells.SequenceEqual(new[] { Opponent }) &&
            game.ExecutionId == OpeningMoves, "diagonal second target previews from the caster and preserves the first target");
        Screenshot("CombatTargetsZh");
        // 菜单打开时即使点击合法的第二目标也不应提交指令。
        foreach (var step in Click(ButtonPoint(Hud.menu)))
            yield return step;
        // 竖版棋盘上的斜向目标在重载按钮背后。另选菜单日志下的合法格，单独验证输入遮挡。
        Require(manager.Legal.Contains(Ally) && !Hud.debugPanel.GetComponentsInChildren<HudButton>()
            .Any(control => RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)control.transform, CellPoint(Ally))), "menu shield probe avoids all debug buttons");
        foreach (var step in Click(CellPoint(Ally)))
            yield return step;
        Require(transition.UI.MenuOpen && !board.AimVisible && manager.TargetCells.SequenceEqual(new[] { Opponent }) &&
            game.ExecutionId == OpeningMoves, "the menu shields the pending target and hides its arrow");
        foreach (var step in Click(ButtonPoint(Hud.menu)))
            yield return step;
        Require(!transition.UI.MenuOpen && manager.TargetCells.SequenceEqual(new[] { Opponent }) &&
            !Hud.commands.gameObject.activeInHierarchy && Hud.targeting.gameObject.activeInHierarchy, "return from menu to unfinished skill");
        foreach (var step in Click(ButtonPoint(Hud.cancel)))
            yield return step;
        foreach (var step in ClickMenuItem(Hud.language))
            yield return step;
        Require(transition.English && transition.UI.Text("test.adept") == "Adept" && game.ExecutionId == OpeningMoves,
            "C-43 Input System UI press");
        foreach (var step in CheckTooltip(EnemyCaster, "TooltipEn"))
            yield return step;
        foreach (var step in ClickSkill(Caster, "shot"))
            yield return step;
        foreach (var step in Point(CellPoint(EnemyCaster)))
            yield return step;
        Require(board.AimVisible && !board.AimValid && !Hud.confirm.gameObject.activeSelf &&
            game.ExecutionId == OpeningMoves, "blocked skill preview cannot spend or confirm");
        foreach (var step in Click(CellPoint(EnemyCaster)))
            yield return step;
        Require(game.ExecutionId == OpeningMoves && adept.AttacksLeft == 2 &&
            manager.History.Last().error == FailureReason.Blocked, "C-23 blocked ray cannot commit");
        Press(Hud.cancel);
        yield return frame;
        foreach (var step in ClickSkill(Caster, "link"))
            yield return step;
        foreach (var step in Click(CellPoint(Foe)))
            yield return step;
        Require(!Hud.confirm.gameObject.activeSelf && manager.ChoiceCount == 1 && manager.Chosen.Contains(Foe) &&
            manager.TargetCells.SequenceEqual(new[] { Foe }) &&
            game.ExecutionId == OpeningMoves && foe.CurrentHealth == 6 && game.Player(1).Spirituality == 6,
            "C-28 incomplete targets");
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(board.AimVisible && board.AimValid && !Hud.confirm.gameObject.activeSelf &&
            manager.ChoiceCount == 1 && game.ExecutionId == OpeningMoves, "second arrow previews without spending");
        foreach (var step in CheckSnap(Caster, Ally, false))
            yield return step;
        var detail = Hud.detail.text;
        int first = detail.IndexOf("[1]", StringComparison.Ordinal);
        int second = detail.IndexOf("[2]", StringComparison.Ordinal);
        int enemyId = detail.IndexOf("#" + foe.Id, StringComparison.Ordinal);
        int allyId = detail.IndexOf("#" + game.Board.At(Ally).Id, StringComparison.Ordinal);
        Require(first >= 0 && first < enemyId && enemyId < second && second < allyId &&
            manager.TargetCells.SequenceEqual(new[] { Foe }),
            "slot 1 retains the chosen enemy and slot 2 only previews the ally");
        Screenshot("CombatTargets");
        // 已选的敌军留在本局，切图后按另一套格子尺寸重建箭头。
        for (int i = 0; i < 2; i++)
        {
            var old = board;
            Require(transition.SwitchMap(), "switch map while choosing second skill target");
            foreach (var step in WaitForScenes())
                yield return step;
            board = manager.View;
            foreach (var step in Point(CellPoint(Ally)))
                yield return step;
            Require(board != old && !old.AimVisible && board.AimVisible && board.AimValid &&
                manager.Battle == game && manager.ChoiceCount == 1 && manager.Chosen.Contains(Foe) &&
                manager.TargetCells.SequenceEqual(new[] { Foe }) &&
                game.ExecutionId == OpeningMoves && game.Player(1).Spirituality == 6,
                "map change retains first target, rebuilds the arrow, and spends nothing");
            CheckArrow(Caster, Ally);
            if (i == 0)
                Screenshot("CombatTargetsMap");
        }
        foreach (var step in RightClick(CellPoint(Caster)))
            yield return step;
        Require(!board.AimVisible && manager.ChoiceCount == 0 && manager.Chosen.Count == 0 && manager.TargetCells.Count == 0 &&
            !manager.InspectingUnit && transition.UI.Carousel == null && manager.Mode == null &&
            game.ExecutionId == OpeningMoves && adept.AttacksLeft == 2 && game.Player(1).Spirituality == 6,
            "C-40 right click cancels after the first target without reopening skills");
        foreach (var step in ClickSkill(Caster, "link"))
            yield return step;
        foreach (var step in Click(CellPoint(Foe)))
            yield return step;
        foreach (var step in Click(CellPoint(Ally)))
            yield return step;
        Require(!Hud.confirm.gameObject.activeSelf && game.ExecutionId == OpeningMoves + 1 && game.Player(1).Spirituality == 5,
            "second target submits immediately without confirmation");
        yield return frame;
        Require(!board.AimVisible && !Hud.confirm.gameObject.activeSelf && manager.TargetCells.Count == 0 &&
            game.ExecutionId == OpeningMoves + 1 && foe.CurrentHealth == 3 && adept.AttacksLeft == 1 &&
            adept.MovesLeft == 1 && game.Player(1).Spirituality == 5,
            "C-43 final target commits once and consumes both slots");
        int retreat = BoardState.Index(4, 2);
        Require(manager.Journal.Count == 1 && manager.Journal[0].Fact.Kind == BattleEventType.Activated &&
            manager.Journal[0].Fact.EntryId == "link" && manager.Journal[0].Source == adept &&
            manager.Journal[0].Targets.SequenceEqual(new[] { foe, game.Board.At(Ally) }),
            "five moves, preview, rejection and cancellation are absent, both targets use one activation record");
        Require(manager.Mode == ActionKind.Move && manager.Legal.Contains(retreat) &&
            manager.Preview(retreat, out var path, out _) == FailureReason.None &&
            path.SequenceEqual(new[] { retreat }) && game.ExecutionId == OpeningMoves + 1,
            "C-16 a two-target cast returns directly to movement preview");
        Press(Hud.skip);
        foreach (var step in ClickSkill(Caster, "mark"))
            yield return step;
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        Require(board.AimVisible && board.AimValid && !Hud.confirm.gameObject.activeSelf &&
            foe.Statuses.Count == 0 && game.ExecutionId == OpeningMoves + 1, "single-target ability previews without spending");
        foreach (var step in CheckSnap(Caster, Foe, false))
            yield return step;
        Screenshot("SkillAim");
        foreach (var step in Click(CellPoint(Foe)))
            yield return step;
        Require(!board.AimVisible && !Hud.confirm.gameObject.activeSelf && foe.Statuses.Count == 1 && foe.Attack == 2 &&
            game.ExecutionId == OpeningMoves + 2 && game.Player(1).Spirituality == 4 && adept.AttacksLeft == 0,
            "single-target skill applies immediately and pays once");
        Press(Hud.language);
        yield return frame;
        Press(Hud.skip);
        Press(Hud.rebind);
        yield return frame;
        var root = transition.UI.transform.root.gameObject;
        root.SetActive(false);
        yield return null;
        root.SetActive(true);
        yield return null;
        yield return frame;
        Require(!transition.English && transition.UI.Text("test.adept") == "秘术师" && manager.Battle == game &&
            game.ExecutionId == OpeningMoves + 2 && adept.AttacksLeft == 0 && adept.MovesLeft == 1 &&
            board.BoundAt(Foe) == foe && foe.Statuses.Count == 1 && foe.CurrentHealth == 3 && foe.CurrentArmor == 0,
            "C-33/35/39 disable, rebind, language and skip");
        Require(!Hud.commands.gameObject.activeInHierarchy && adept.MovesLeft == 1 &&
            manager.PreviewAbility(adept.Card.Abilities.Single(a => a.EntryId == "shot")) == FailureReason.NoAttacks,
            "no repeated details or further casts after spending both attacks");
        foreach (var step in Point(CellPoint(retreat)))
            yield return step;
        foreach (var step in CheckTooltip(Foe, "TooltipStatus"))
            yield return step;
        RemoveMouse();
        foreach (var step in CheckTransitions())
            yield return step;

        board = manager.View;
        // 换图、重载并拖放另一张卡后，已花完攻击的秘术师仍可用保留下来的移动次数。
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in DragTo(Caster, retreat))
            yield return step;
        Require(manager.Legal.Contains(retreat) && !manager.Legal.Contains(Opponent) &&
            game.Board.At(Caster) == adept && adept.AttacksLeft == 0 && adept.MovesLeft == 1,
            "an adept with no attacks can still move but cannot attack an adjacent enemy");
        foreach (var step in Point(CellPoint(retreat)))
            yield return step;
        Require(game.ExecutionId == OpeningMoves + 4 && board.BoundAt(retreat) == adept &&
            adept.AttacksLeft == 0 && adept.MovesLeft == 0 && game.Player(1).Spirituality == 4,
            "post-reload drag spends only the remaining movement");
        Press(Hud.endTurn);
        yield return frame;
        foreach (var step in ClickSkill(EnemyCaster, "cleanse"))
            yield return step;
        foreach (var step in Click(CellPoint(Foe)))
            yield return step;
        RemoveMouse();
        Require(!Hud.confirm.gameObject.activeSelf && foe.Statuses.Count == 0 && foe.Attack == 3 &&
            game.Board.At(EnemyCaster).AttacksLeft == 1, "cleanse and turn");

        Press(Hud.reset);
        yield return frame;
        game = manager.Battle;
        Require(board.BoundAt(10) != foe && board.BoundAt(10).CurrentHealth == 6 &&
            board.BoundAt(Foe) == null, "new match bindings");
        AdvanceToContact();
        yield return frame;
        Pick(Ally);
        yield return frame;
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in DragTo(Ally, Opponent))
            yield return step;
        foreach (var step in CheckSnap(Ally, Opponent, true))
            yield return step;
        Require(!board.Aim.Compact, "adjacent portrait cards leave room for a full arrow");
        Screenshot("AdjacentAttack");
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(!board.AimVisible && game.ExecutionId == OpeningMoves && game.Board.At(Ally).AttacksLeft == 2,
            "return to source cancels adjacent attack without spending");
        foreach (var step in DragTo(Ally, Corner))
            yield return step;
        Screenshot("CombatMove");
        foreach (var step in Point(CellPoint(Corner)))
            yield return step;
        RemoveMouse();
        Require(game.Board.At(Ally) == null && game.Board.At(Corner).Turn.MovesUsed == 1, "C-08 corner move");

        Press(Hud.reset);
        yield return frame;
        game = manager.Battle;
        AdvanceToContact();
        yield return frame;
        int oldView = board.ViewIdAt(Opponent);
        var previous = board.BoundAt(Opponent);
        Pick(Ally);
        yield return frame;
        for (int i = 0; i < 2; i++)
        {
            manager.DropOnCell(Opponent);
            yield return frame;
            Require(!Hud.confirm.gameObject.activeSelf && !Hud.melee.gameObject.activeSelf && game.ExecutionId == OpeningMoves + i + 1,
                "adjacent basic attack resolved directly, passive traits do not open a menu");
        }

        Screenshot("CombatEchoes");
        Require(game.Board.At(Opponent) == null && game.Board.At(Ally) == null &&
            game.Board.At(Caster).CurrentArmor == 2 && game.Board.At(EnemyCaster).CurrentArmor == 2, "C-12/32 two deaths and echoes");
        CheckScenes();
        var beforeGuard = manager.Hand.ToArray();
        var guardCopy = manager.Hand.Single(c => c.Card.CardId == "guard");
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in DragHandTo(HandButton("guard"), Deployment))
            yield return step;
        Require(Deploying(guardCopy, 5) && FanRetracted() && manager.Hand.SequenceEqual(beforeGuard) &&
            game.ExecutionId == OpeningMoves + 2 && game.Board.At(Deployment) == null && game.Player(1).Gold == 8,
            "guard drag has no confirmation and does not apply unseal before release");
        Screenshot("DeployPreview");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        var guard = game.Board.At(Deployment);
        var afterGuard = beforeGuard.Where(copy => copy != guardCopy).ToArray();
        Require(DeploymentClosed() && FanRetracted() && HandMatches() && manager.Hand.SequenceEqual(afterGuard) &&
            game.ExecutionId == OpeningMoves + 3 && guard?.SourceHandId == guardCopy.Id && game.Player(1).Gold == 6 &&
            previous.IsDead && board.ViewIdAt(Deployment) == oldView && board.BoundAt(Deployment) == guard &&
            guard.MaxMovesPerTurn == 1 && guard.MovementRange == 2 &&
            guard.CurrentArmor == 5 && guard.IsSleeping && guard.Uses("unseal") == 1,
            "C-36 one drop reuses the view, pays once and applies unseal once");
        Screenshot("DeployReleased");
        foreach (var step in Point(CellPoint(BoardState.Index(4, 1))))
            yield return step;
        foreach (var step in CheckTooltip(Deployment, "TooltipSleeping"))
            yield return step;
        var wardCopy = manager.Hand.Single(c => c.Card.CardId == "ward");
        var firstAlly = game.Board.At(Caster);
        foreach (var step in DragHandTo(HandButton("ward"), Caster))
            yield return step;
        yield return new WaitForSecondsRealtime(CombatUI.TooltipDelay + 0.05f);
        yield return frame;
        Require(transition.UI.IsDragging && transition.UI.TooltipUnit == null,
            "holding a hand card over a valid spell recipient suppresses its tooltip throughout the drag");
        Require(AimingWard(wardCopy) && FanRetracted() && manager.Hand.SequenceEqual(afterGuard) &&
            game.ExecutionId == OpeningMoves + 3 && game.Player(1).Gold == 6 &&
            manager.Legal.Contains(Caster) && firstAlly.CurrentArmor == 2,
            "the next drag uses the reflowed ward slot, previewing every ally without committing it");
        foreach (var step in Point(CellPoint(Deployment), true))
            yield return step;
        Require(AimingWard(wardCopy) && manager.Legal.Contains(Deployment) && guard.CurrentArmor == 5 &&
            firstAlly.CurrentArmor == 2 && game.Player(1).Gold == 6 && game.ExecutionId == OpeningMoves + 3,
            "moving the ward over the newly deployed guard does not shield either unit before release");
        Screenshot("DeployEvent");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        RemoveMouse();
        Require(DeploymentClosed() && FanRetracted() && HandMatches() &&
            manager.Hand.SequenceEqual(afterGuard.Where(copy => copy != wardCopy)) &&
            firstAlly.CurrentArmor == 2 && guard.CurrentArmor == 8 &&
            game.Hero(1).CurrentArmor == 0 && !manager.Hand.Contains(wardCopy) && WardAppliedOnce(game, wardCopy, guard) &&
            game.Player(1).Gold == 5 && game.ExecutionId == OpeningMoves + 4,
            "C-30 ward shields only the chosen sleeping guard, leaving the first ally and hero untouched");
        Screenshot("DeployEventReleased");
        CheckColors();
        var probe = new GameObject("Geometry test");
        var camera = probe.AddComponent<Camera>();
        camera.enabled = false;
        using (var stretched = new BoardView(camera, probe.transform, new Vector2(1.4f, 1.15f)))
        {
            stretched.Layout(1, Vector2.zero);
            stretched.Sync(game.Board);
            Require(Enumerable.Range(0, BoardState.Size).All(i => stretched.HitTest(stretched.Center(i)) == i &&
                stretched.BoundAt(i) == game.Board.At(i)) && stretched.Center(0) != board.Center(0) &&
                game.Preview(BattleAction.Activate(1, game.Board.At(Caster).Id, "shot", game.Board.At(Foe).Id)).Success,
                "C-41 changing world geometry preserves rule targets");
        }

        using (var portrait = new BoardView(camera, probe.transform, new Vector2(1, 1.6f)))
            CheckPortrait(portrait);

        Destroy(probe);
        yield return null;
        yield return frame;
        CheckScenes();
        foreach (var step in CheckMeleeSkills())
            yield return step;
        CheckScenes();
        foreach (var step in CheckHeroes())
            yield return step;
    }

    // 仅在验收进程临时换图。刻意让 Sprite 偏离整张纹理的中心，左右色带用于识别拉伸和越界。
    private IEnumerable CheckArtwork()
    {
        const string id = "adept";
        var texture = new Texture2D(120, 40, TextureFormat.RGBA32, false);
        for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
                texture.SetPixel(x, y, x >= 32 && x < 64 ? Color.magenta : Color.green);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(8, 0, 80, 40), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
        var view = manager.View;
        var original = manager.Cards.Single(c => c.CardId == id).Artwork;
        view.SetArtwork(id, sprite);
        yield return new WaitForEndOfFrame();

        var image = ScreenCapture.CaptureScreenshotAsTexture();
        bool CenterBand(Vector2 point)
        {
            var color = image.GetPixel(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.y));
            return color.r > 0.8f && color.b > 0.8f && color.g < 0.2f;
        }
        var unit = transition.Current.unitRoot.GetComponentsInChildren<UnitView>()
            .Single(item => item.Cell == BoardState.Index(6, 3));
        var face = (RectTransform)unit.GetComponentInChildren<Canvas>().transform;
        var camera = Only<Camera>();
        Vector2 FacePoint(float u, float v)
        {
            var point = Rect.NormalizedToPoint(face.rect, new Vector2(u, 1 - v));
            return camera.WorldToScreenPoint(face.TransformPoint(point));
        }
        var slot = (RectTransform)HandButton(id).transform;
        // 直接从世界空间画布取样，避开角标与底部数值。
        bool cropped = CenterBand(FacePoint(0.15f, 0.32f)) && CenterBand(FacePoint(0.85f, 0.32f)) &&
            CenterBand(slot.TransformPoint(new Vector2(slot.rect.center.x - 5, slot.rect.yMax - 13)));
        bool clearTop = CenterBand(FacePoint(0.5f, 0.13f));

        view.SetArtwork(id, original);
        Destroy(image);
        Destroy(sprite);
        Destroy(texture);
        Require(cropped && manager.Battle.ExecutionId == 0, "portrait and hand share a centered sprite crop without stretching");
        Require(clearTop, "top center of the portrait remains clear of stat labels and opaque bars");
        yield return new WaitForEndOfFrame();
    }

    private void RemoveMouse()
    {
        InputSystem.onBeforeUpdate -= QueueMouse;
        InputSystem.RemoveDevice(testMouse);
        testMouse = null;
    }

    private static Vector2 ButtonPoint(HudButton control)
    {
        var rect = (RectTransform)control.button.transform;
        return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
    }

    private Vector2 CellPoint(int cell) => ScreenPoint(manager.View.Center(cell));

    private static Vector2 JournalPoint(int row)
    {
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        var screen = new Rect(Vector2.zero, new Vector2(Screen.width, Screen.height) / scale)
            { center = new Vector2(720, 450) };
        return ScreenPoint(BattleJournal.Icon(screen, row).center);
    }

    private static Vector2 ScreenPoint(Vector2 center)
    {
        float scale = Mathf.Min(Screen.width / 1440f, Screen.height / 900f);
        return new Vector2(Screen.width, Screen.height) * 0.5f +
            new Vector2(center.x - 720, 450 - center.y) * scale;
    }

    // 每个阶段都经过完整的输入、UI、LateUpdate 和绘制，按住期间单独检查预览。
    private IEnumerable Point(Vector2 position, bool left = false, bool right = false, float scroll = 0)
    {
        testState = new MouseState { position = position, scroll = Vector2.up * scroll }
            .WithButton(MouseButton.Left, left).WithButton(MouseButton.Right, right);
        yield return null;
        yield return new WaitForEndOfFrame();
    }

    private IEnumerable Click(Vector2 position, string preview = null)
    {
        foreach (var step in Point(position))
            yield return step;
        if (preview != null)
            Screenshot(preview);
        foreach (var step in Point(position, true))
            yield return step;
        foreach (var step in Point(position))
            yield return step;
    }

    // 保持按住，外层先检查高亮或中断，再独立松开，避免把预览当成已落地。
    private IEnumerable DragHandTo(HudButton slot, int cell)
    {
        var origin = ButtonPoint(slot);
        foreach (var step in Point(origin))
            yield return step;
        foreach (var step in Point(origin, true))
            yield return step;
        foreach (var step in Point(CellPoint(cell), true))
            yield return step;
    }

    private bool Deploying(HandCard copy, int row)
    {
        var empty = Enumerable.Range(0, BoardState.Columns).Select(c => BoardState.Index(row, c))
            .Where(c => manager.Battle.Board.At(c) == null);
        return transition.UI.IsDragging && manager.Mode == ActionKind.Play && manager.PlayingHandId == copy.Id &&
            manager.Playing == copy.Card && !Hud.confirm.gameObject.activeSelf &&
            !manager.View.AimVisible && manager.Legal.SetEquals(empty);
    }

    private bool AimingWard(HandCard ward)
    {
        var game = manager.Battle;
        var allies = Enumerable.Range(0, BoardState.TargetCount)
            .Where(cell => game.Board.TargetAt(cell)?.OwnerId == game.CurrentPlayer);
        return transition.UI.IsDragging && manager.Mode == ActionKind.Play && manager.PlayingHandId == ward.Id &&
            !Hud.confirm.gameObject.activeSelf && manager.Legal.SetEquals(allies);
    }

    private static bool WardAppliedOnce(BattleRules game, HandCard ward, UnitState ally)
    {
        var armor = game.LastResult.Events.Single(e => e.Kind == BattleEventType.Armor);
        return armor.TargetId == ally.Id && armor.Amount == 3 && game.GetCard(armor.SourceId)?.SourceHandId == ward.Id;
    }

    private bool DeploymentClosed() =>
        !transition.UI.IsDragging && !Hud.confirm.gameObject.activeSelf &&
        manager.View.LandingCell == -1 && manager.View.HeldBounds == default &&
        manager.Playing == null && manager.Mode != ActionKind.Play && manager.Legal.Count == 0;

    private bool FanRetracted() => transition.UI.HandLift == 0 && transition.UI.HandHover < 0;

    private IEnumerable DragTo(int from, int to)
    {
        foreach (var step in Point(CellPoint(from)))
            yield return step;
        foreach (var step in Point(CellPoint(from), true))
            yield return step;
        foreach (var step in Point(CellPoint(to), true))
            yield return step;
    }

    // 俯视投影的竖直方向有时呈直线，按相同飞行时间与地面匀速轨迹比较高度。
    private static void CheckArc(BoardView board, int from, int to)
    {
        var arrow = board.Aim;
        var source = board.Center(from);
        var target = board.Center(to);
        float height = (source.y + target.y) / 2 - arrow.Sample(0.5f).y;
        if (!arrow.Visible || !arrow.Valid || arrow.Start != source || arrow.End != target || !(height > 0))
            throw new InvalidOperationException($"牌心吸附或抛物高度异常 {from} -> {to}，高度 {height}");

        for (int i = 0; i <= 128; i++)
        {
            float t = i / 128f;
            var expected = Vector2.Lerp(source, target, t) - Vector2.up * (4 * height * t * (1 - t));
            if (!(Vector2.Distance(arrow.Sample(t), expected) < 0.01f))
                throw new InvalidOperationException($"瞄准投影不符合抛物轨迹 {from} -> {to}，采样 {i}");
        }
    }

    private void CheckArrow(int from, int to)
    {
        CheckArc(manager.View, from, to);
        var arrow = manager.View.Aim;
        var lines = Instances<LineRenderer>();
        var camera = Only<Camera>();
        bool FollowsArc(LineRenderer line)
        {
            if (!line.enabled || !line.sharedMaterial || !line.useWorldSpace ||
                !line.transform.IsChildOf(transition.Current.boardRoot) || line.positionCount != TargetArrow.Segments + 1)
                return false;

            var start = line.GetPosition(0);
            var end = line.GetPosition(TargetArrow.Segments);
            float height = line.GetPosition(TargetArrow.Segments / 2).y - start.y;
            if (!(height > 0) || Mathf.Abs(end.y - start.y) > 0.001f)
                return false;

            for (int i = 0; i < line.positionCount; i++)
            {
                float t = i / (float)TargetArrow.Segments;
                var point = line.GetPosition(i);
                // 透视下屏幕等间距采样对应不同的世界水平距离。单独验证世界高度和屏幕轨迹。
                float expectedHeight = start.y + 4 * height * t * (1 - t);
                Vector2 projection = camera.WorldToScreenPoint(point);
                if (!(Mathf.Abs(point.y - expectedHeight) < 0.001f &&
                    Vector2.Distance(projection, ScreenPoint(arrow.Sample(t))) < 1))
                    return false;
            }
            return true;
        }
        Require(lines.Length == 2 && lines.All(FollowsArc),
            $"shaft and rim keep parabolic lift and project center to center {from} -> {to}");
    }

    private IEnumerable CheckSnap(int from, int to, bool dragging)
    {
        var board = manager.View;
        CheckArrow(from, to);
        var start = board.Aim.Start;
        var end = board.Aim.End;
        var middle = board.Aim.Sample(0.5f);
        var map = transition.Current;
        var geometry = new BoardGeometry(map.boardRoot.position, map.cellSize, board.ViewerId);
        int execution = manager.Battle.ExecutionId;
        foreach (var corner in FaceCorners.Append(Vector2.one * 0.5f))
        {
            var uv = Vector2.Lerp(corner, Vector2.one * 0.5f, 0.06f);
            var point = BoardState.Contains(to) ? geometry.CardPoint(to, uv.x, uv.y) :
                Rect.NormalizedToPoint(geometry.PlayerCell(BoardState.ReserveOwner(to), to % BoardState.Columns), uv);
            foreach (var step in Point(ScreenPoint(point), dragging))
                yield return step;
            if (!board.AimValid || board.Aim.Start != start || board.Aim.End != end ||
                board.Aim.Sample(0.5f) != middle || manager.Battle.ExecutionId != execution)
                throw new InvalidOperationException($"指针在目标 {to} 的 {point} 位置时吸附不稳定或提前提交");
        }
        Require(transition.UI.IsDragging == dragging, $"target corners and center keep one stable center lock {from} -> {to}");
    }

    private static void CheckPortrait(BoardView board)
    {
        var unit = new UnitDefinition("probe", 10, 1, 0, 2, 1, 2, 3, Array.Empty<AbilityDefinition>());
        var battle = new BattleRules(new[] { unit }, capacity: 9);
        battle.Spawn("probe", 0, Ally);
        foreach (int distance in new[] { 1, 3 })
        for (int dr = -1; dr <= 1; dr++)
        for (int dc = -1; dc <= 1; dc++)
            if (dr != 0 || dc != 0)
                battle.Spawn("probe", distance == 1 ? 0 : 1, BoardState.Index(3 + dr * distance, 3 + dc * distance));

        board.Layout(1, Vector2.zero);
        board.Sync(battle.Board);
        int count = 0;
        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            if (cell == Ally || board.BoundAt(cell) == null)
                continue;
            board.ShowAim(Ally, board.Center(cell), cell, true, board.BoundAt(cell).OwnerId == 0);
            CheckArc(board, Ally, cell);
            count++;
        }
        Require(board.HitTest(board.Center(Ally)) == Ally && count == 16,
            "centered parabolic aim in all eight directions at one and three cells");
    }

    private IEnumerable CheckMirrorAndMovement()
    {
        var game = manager.Battle;
        int from = BoardState.Index(5, 3);
        var scout = game.Board.At(from);
        foreach (var step in ClickSkill(BoardState.Index(6, 3), "shot", true))
            yield return step;
        // 绕过界面的禁用项，仍从原指令入口验证无目标时的射线和拒绝反馈。
        manager.StartAction(ActionKind.Activate, manager.Selected.Card.Abilities.Single(a => a.EntryId == "shot"));
        foreach (var step in Point(CellPoint(BoardState.Index(1, 3))))
            yield return step;
        Require(manager.Legal.Count == 0 && manager.View.AimVisible && !manager.View.AimValid &&
            !Hud.confirm.gameObject.activeSelf && game.ExecutionId == 0, "opening ability shows invalid aim even with no enemy in range");
        var invalid = manager.View.Aim.End;
        var pointer = CellPoint(BoardState.Index(1, 3)) + Vector2.right * 14;
        foreach (var step in Point(pointer))
            yield return step;
        Require(manager.View.AimVisible && !manager.View.AimValid && manager.View.Aim.End != invalid &&
            Vector2.Distance(ScreenPoint(manager.View.Aim.End), pointer) < 1,
            "invalid target follows the pointer without a center lock");
        foreach (var step in Click(ButtonPoint(Hud.cancel)))
            yield return step;
        foreach (var step in Click(ButtonPoint(HandButton("guard"))))
            yield return step;
        foreach (var step in Click(CellPoint(Deployment)))
            yield return step;
        Require(DeploymentClosed() && game.ExecutionId == 0 && game.Board.At(Deployment) == null,
            "a unit click followed by a board click does not deploy");
        var guard = manager.Hand.Single(c => c.Card.CardId == "guard");
        foreach (var step in DragHandTo(HandButton("guard"), from))
            yield return step;
        Require(Deploying(guard, 5) && !manager.Legal.Contains(from) &&
            manager.Preview(from, out _, out _) == FailureReason.Occupied, "occupied squares are excluded from deployment");
        foreach (var step in Point(CellPoint(from)))
            yield return step;
        Require(DeploymentClosed() && game.ExecutionId == 0 && game.Player(1).Gold == 8 &&
            manager.Hand.Contains(guard) && game.Board.At(from) == scout,
            "occupied drop cannot overwrite the existing scout or spend a card");
        int reserve = BoardState.Reserve(1, 1);
        foreach (var step in DragHandTo(HandButton("guard"), reserve))
            yield return step;
        Require(Deploying(guard, 5) && !manager.Legal.Contains(reserve), "reserve targets are not deployment squares");
        foreach (var step in Point(CellPoint(reserve)))
            yield return step;
        Require(DeploymentClosed() && game.ExecutionId == 0 && game.Player(1).Gold == 8 &&
            manager.Hand.Contains(guard) && game.Hero(1).IsOffBoard, "release over a crown does not deploy or enter the hero");
        foreach (var step in Click(CellPoint(from)))
            yield return step;
        Require(manager.Selected == scout && manager.Mode == ActionKind.Move && transition.UI.Carousel == null &&
            game.ExecutionId == 0, "left click selects a passive unit without moving");
        int clicked = BoardState.Index(3, 2);
        foreach (var step in Click(CellPoint(clicked), "ClickMove"))
            yield return step;
        Require(game.ExecutionId == 1 && game.Board.At(clicked) == scout && scout.MovesLeft == 0 &&
            manager.Journal.Count == 0, "second left click moves to the previewed empty tile once");
        manager.ResetTest();
        yield return new WaitForEndOfFrame();
        game = manager.Battle;
        scout = game.Board.At(from);
        foreach (int column in new[] { 2, 4 })
        {
            int destination = BoardState.Index(3, column);
            foreach (var step in DragTo(from, destination))
                yield return step;
            Require(manager.Preview(destination, out var path, out _) == FailureReason.None &&
                path.SequenceEqual(new[] { BoardState.Index(4, column), destination }) &&
                game.ExecutionId == 0 && transition.UI.IsDragging, $"mirrored preview through (4,{column})");
            Screenshot(column == 2 ? "MirrorLeft" : "MirrorRight");
            foreach (var step in Point(CellPoint(from)))
                yield return step;
        }

        int distant = BoardState.Index(1, 3);
        foreach (var step in CheckTooltip(from))
            yield return step;
        foreach (var step in DragTo(from, distant))
            yield return step;
        Require(transition.UI.IsDragging && transition.UI.TooltipUnit == null,
            "dragging the inspected unit closes its tooltip on the first drag frame");
        yield return new WaitForSecondsRealtime(CombatUI.TooltipDelay + 0.05f);
        yield return new WaitForEndOfFrame();
        Require(transition.UI.TooltipUnit == null, "the enemy tooltip stays hidden while aiming a dragged attack");
        Require(transition.UI.IsDragging && !manager.View.AimValid && game.ExecutionId == 0,
            "out-of-range enemy cannot be attacked during drag");
        foreach (var step in Point(CellPoint(distant)))
            yield return step;
        Require(!transition.UI.IsDragging && !manager.View.AimVisible && game.ExecutionId == 0 &&
            game.Board.At(from) == scout && scout.MovesLeft == 1 && scout.AttacksLeft == 2,
            "invalid drop causes no partial move");

        int empty = BoardState.Index(3, 4);
        foreach (var step in DragTo(from, empty))
            yield return step;
        Require(transition.UI.IsDragging && game.ExecutionId == 0 && game.Board.At(from) == scout,
            "drag to empty cell waits for release");
        foreach (var step in Point(CellPoint(empty)))
            yield return step;
        Require(!transition.UI.IsDragging && !manager.View.AimVisible && game.ExecutionId == 1 &&
            game.Board.At(empty) == scout && scout.MovesLeft == 0 && scout.AttacksLeft == 2,
            "release over a reachable empty cell moves once without attacking");
        manager.ResetTest();
        yield return new WaitForEndOfFrame();
    }

    // 使用与普通拖拽相同的虚拟鼠标。只观察战区的真实命中、显示时机和指令状态。
    private IEnumerable CheckTooltip(int cell, string screenshot = null)
    {
        var ui = transition.UI;
        var unit = manager.Battle.Board.At(cell);
        var selected = manager.Selected;
        var mode = manager.Mode;
        int revision = manager.Revision;
        int execution = manager.Battle.ExecutionId;
        foreach (var step in Point(CellPoint(cell)))
            yield return step;
        var frame = new WaitForEndOfFrame();
        double start = Time.unscaledTimeAsDouble;
        bool delayed = true;
        while (Time.unscaledTimeAsDouble - start < CombatUI.TooltipDelay * 0.8f)
        {
            delayed &= ui.TooltipUnit == null;
            yield return frame;
        }
        Require(unit != null && delayed, $"hovering a new unit at {cell} starts a fresh delay");
        while (Time.unscaledTimeAsDouble - start < CombatUI.TooltipDelay + 0.05f)
            yield return frame;

        var box = ui.TooltipBounds;
        var card = manager.View.CardBounds(cell);
        float gap = Mathf.Max(card.xMin - box.xMax, box.xMin - card.xMax);
        var bottomLeft = ScreenPoint(new Vector2(box.xMin, box.yMax));
        var topRight = ScreenPoint(new Vector2(box.xMax, box.yMin));
        Require(ui.TooltipUnit == unit && box.width > 0 && box.height > 0 &&
            bottomLeft.x >= 0 && bottomLeft.y >= 0 && topRight.x <= Screen.width && topRight.y <= Screen.height &&
            gap > 0 && gap < 24 && !EventSystem.current.IsPointerOverGameObject() &&
            manager.Selected == selected && manager.Mode == mode && manager.Revision == revision &&
            manager.Battle.ExecutionId == execution,
            $"delayed tooltip for unit #{unit.Id} fits the screen beside its card and preserves selection and actions");
        if (screenshot != null)
            Screenshot(screenshot);
    }

    private IEnumerable CheckCardZoom()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var selected = manager.Selected;
        int revision = manager.Revision;
        var position = CellPoint(BoardState.Index(6, 3));
        try
        {
            foreach (var step in CheckTooltip(BoardState.Index(6, 3)))
                yield return step;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
            foreach (var step in Point(position))
                yield return step;
            Require(transition.UI.IsInspecting && transition.UI.TooltipUnit == null &&
                manager.Selected == selected && manager.Revision == revision,
                "Shift replaces the tooltip with an enlarged board portrait without changing the selection");
            Screenshot("CardZoom");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            foreach (var step in Point(position))
                yield return step;
            Require(!transition.UI.IsInspecting && manager.Revision == revision && manager.Battle.ExecutionId == 0,
                "releasing Shift restores the board and leaves combat unchanged");
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
        }
    }

    // 不改样卡。开局两位秘术师分别向中路推进，验证移动与攻击可在同回合穿插。
    private IEnumerable CheckRangedActions()
    {
        var game = manager.Battle;
        int start = BoardState.Index(6, 3);
        int enemyStart = BoardState.Index(0, 3);
        int flank = BoardState.Index(1, 6);
        var caster = game.Board.At(start);
        var enemy = game.Board.At(enemyStart);
        var scout = game.Board.At(flank);
        foreach (var step in Click(CellPoint(start)))
            yield return step;
        Require(manager.Selected == caster && manager.Mode == ActionKind.Move && transition.UI.Carousel == null &&
            game.ExecutionId == 0, "left click on a caster selects movement without opening skills");
        foreach (var step in RightClick(CellPoint(start)))
            yield return step;
        Require(!manager.InspectingUnit && manager.Mode == null && transition.UI.Carousel == null &&
            game.ExecutionId == 0, "first right click over the selected caster only cancels movement");
        foreach (var step in DragTo(start, Caster))
            yield return step;
        foreach (var step in Point(CellPoint(Caster)))
            yield return step;
        Require(game.ExecutionId == 1 && game.Board.At(Caster) == caster && caster.MovesLeft == 0 &&
            caster.AttacksLeft == 2 && manager.PreviewAbility(caster.Card.Abilities.Single(a => a.EntryId == "shot")) == FailureReason.None,
            "an adept can spend its movement and still aim a skill");
        Require(Hud.instruction.text == transition.UI.Text("test.rightSkill") &&
            !Hud.commands.gameObject.activeInHierarchy, "the hint points to skills when no basic attack is in reach");
        foreach (var step in ClickSkill(Caster, "shot"))
            yield return step;
        foreach (var step in Point(CellPoint(flank)))
            yield return step;
        CheckArrow(Caster, flank);
        Require(!transition.English && game.ExecutionId == 1 && game.Player(1).Spirituality == 6 &&
            scout.CurrentHealth == 6 && !Hud.confirm.gameObject.activeSelf, "skill preview after advancing uses the new position for free");
        Screenshot("RangedAdvance");
        foreach (var step in Click(CellPoint(flank)))
            yield return step;
        Require(!manager.View.AimVisible && game.ExecutionId == 2 && caster.MovesLeft == 0 && caster.AttacksLeft == 1 &&
            scout.CurrentHealth == 3 && scout.Attack == 2 && game.Player(1).Spirituality == 5,
            "one target click after moving applies damage and a status exactly once");

        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        foreach (var step in DragTo(enemyStart, Foe))
            yield return step;
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(game.TurnNumber == 3 && game.ExecutionId == 3 && game.Board.At(Foe) == enemy &&
            caster.MovesLeft == 1 && caster.AttacksLeft == 2 && game.Player(1).Spirituality == 6,
            "movement and attacks refresh independently on the next turn");

        foreach (var step in ClickSkill(Caster, "mark"))
            yield return step;
        foreach (var step in Click(CellPoint(Foe)))
            yield return step;
        Require(manager.Mode == ActionKind.Move && game.ExecutionId == 4 && game.Board.At(Caster) == caster &&
            enemy.Attack == 1 && caster.AttacksLeft == 1 && caster.MovesLeft == 1 && game.Player(1).Spirituality == 5,
            "an adept can cast from the ability chooser and keep its movement");
        Press(Hud.skip);
        foreach (var step in DragTo(Caster, Foe))
            yield return step;
        Require(manager.View.AimValid && manager.Preview(Foe, out var path, out _) == FailureReason.None &&
            path.SequenceEqual(new[] { Ally }) && game.ExecutionId == 4 && !Hud.melee.gameObject.activeSelf &&
            game.Preview(BattleAction.Activate(1, caster.Id, "shot", enemy.Id)).Success,
            "ranged drag previews a one-step melee approach even with a legal skill on the same enemy");
        Screenshot("RangedApproach");
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        Require(game.ExecutionId == 5 && !Hud.confirm.gameObject.activeSelf && !Hud.melee.gameObject.activeSelf &&
            game.Board.At(Ally) == caster && caster.MovesLeft == 0 && caster.AttacksLeft == 0 &&
            caster.CurrentHealth == 9 && enemy.CurrentHealth == 8 && game.Player(1).Spirituality == 5 &&
            caster.Uses("mark") == 1 && caster.Uses("shot") == 1,
            "skill then drag immediately resolves basic melee using one movement and two attacks");
        manager.ResetTest();
        yield return new WaitForEndOfFrame();
    }

    // 刻意把左翼斥候拖出对称布阵。从两侧观察同一局，只旋转战场，不调换规则坐标或手牌次序。
    private IEnumerable CheckTurnViews()
    {
        var game = manager.Battle;
        var view = manager.View;
        int start = BoardState.Index(5, 0), flank = BoardState.Index(3, 1);
        var scout = game.Board.At(start);
        foreach (var step in DragTo(start, flank))
            yield return step;
        foreach (var step in Point(CellPoint(flank)))
            yield return step;
        Require(scout != null && game.Board.At(flank) == scout && game.ExecutionId == 1,
            "P2 moves a single scout off the symmetric formation before changing seats");
        for (int i = 0; i < 2 && Hud.cancel.button.isActiveAndEnabled; i++)
            foreach (var step in Click(ButtonPoint(Hud.cancel)))
                yield return step;

        var positions = Enumerable.Range(0, BoardState.TargetCount).Select(view.Center).ToArray();
        var units = Enumerable.Range(0, BoardState.Size).Select(game.Board.At).ToArray();
        var tiles = transition.Current.boardRoot.GetComponentsInChildren<Renderer>()
            .Where(r => r.name.StartsWith("Cell (")).ToArray();
        var hand = Hud.samples.Take(manager.Hand.Count).Select(ButtonPoint).ToArray();
        int Opposite(int cell) => BoardState.Contains(cell) ? BoardState.Size - 1 - cell :
            BoardState.Reserve(1 - BoardState.ReserveOwner(cell), BoardState.Columns - 1 - cell % BoardState.Columns);
        for (int id = 1; id >= 0; id--)
        {
            if (id == 0)
                foreach (var step in Click(ButtonPoint(Hud.endTurn)))
                    yield return step;
            view.ClearFeedback();
            foreach (var step in Point(ScreenPoint(new Vector2(350, 450))))
                yield return step;
            Require(game.CurrentPlayer == id && manager.View == view && !Hud.commands.gameObject.activeInHierarchy &&
                tiles.Length == BoardState.Size &&
                tiles.All(tile => tile && tile.enabled && tile.transform.IsChildOf(transition.Current.boardRoot)) &&
                units.SequenceEqual(Enumerable.Range(0, BoardState.Size).Select(game.Board.At)) &&
                Enumerable.Range(0, positions.Length).All(cell =>
                    Vector2.Distance(view.Center(cell), positions[id == 1 ? cell : Opposite(cell)]) < 0.01f),
                $"P{id + 1} sees the same units and tiles from its own side, including both reversed reserve rows");
            CheckScenes();
            CheckFan();
            Require(hand.Length == manager.Hand.Count && manager.Hand.All(card => card.OwnerId == id) &&
                hand.Select((point, i) => Vector2.Distance(point, ButtonPoint(Hud.samples[i])) < 1).All(ok => ok),
                "the current hand stays upright in the same bottom slots across the camera turn");
            Screenshot(id == 1 ? "ViewP2" : "ViewP1");
            foreach (var step in CheckFanMotion(id == 1 ? 0 : hand.Length - 1,
                id == 1 ? "HandExpandedP2" : "HandExpandedP1"))
                yield return step;

            int source = BoardState.Index(id * (BoardState.Rows - 1), 3);
            int crown = BoardState.Reserve(id, 4);
            foreach (var step in ClickSkill(source, "heal"))
                yield return step;
            foreach (var step in Point(CellPoint(crown)))
                yield return step;
            foreach (var step in CheckSnap(source, crown, false))
                yield return step;
            var delta = view.Aim.End - view.Aim.Start;
            Require(delta.y > 0 && (id == 1 ? delta.x > 0 : delta.x < 0) &&
                game.Board.TargetAt(crown) == game.Hero(id) && game.ExecutionId == 1,
                $"P{id + 1} targets the next logical column on its own reserve row without spending");
            foreach (var step in Click(ButtonPoint(Hud.cancel)))
                yield return step;
        }
        manager.ResetTest();
        yield return new WaitForEndOfFrame();
        Require(manager.View.ViewerId == 1 && manager.Battle.ExecutionId == 0 &&
            manager.Battle.Board.At(flank) == null, "reset restores the P2 camera and original fixture");
    }

    private IEnumerable CheckDirectActions()
    {
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in CheckTurnViews())
            yield return step;
        foreach (var step in CheckTooltip(BoardState.Index(6, 3), "Tooltip"))
            yield return step;
        foreach (var step in CheckTooltip(BoardState.Index(1, 6)))
            yield return step;
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(transition.UI.TooltipUnit == null, "moving to an empty tile immediately clears the unit tooltip");
        foreach (var step in CheckCardZoom())
            yield return step;
        foreach (var step in CheckKeyboardOrders())
            yield return step;
        foreach (var step in CheckMirrorAndMovement())
            yield return step;
        foreach (var step in CheckRangedActions())
            yield return step;
        var game = manager.Battle;
        var frame = new WaitForEndOfFrame();
        int from = BoardState.Index(5, 2);
        int via = BoardState.Index(4, 2);
        int to = BoardState.Index(3, 2);
        var scout = game.Board.At(from);
        int enemy = BoardState.Index(1, 3);

        // 复现截屏前两步，真实鼠标输入选中斥候并落在直线终点。
        manager.SelectCell(BoardState.Index(6, 3));
        manager.DropOnCell(BoardState.Index(5, 4));
        manager.SelectCell(BoardState.Index(5, 3));
        manager.DropOnCell(Ally);
        foreach (var step in DragTo(from, to))
            yield return step;
        var reason = manager.Preview(to, out var path, out _);
        Require(reason == FailureReason.None && path.SequenceEqual(new[] { via, to }) && game.ExecutionId == 2 &&
            !Hud.confirm.gameObject.activeSelf && !Hud.melee.gameObject.activeSelf, "straight preview (5,2) (4,2) (3,2)");
        Screenshot("StraightPath");
        foreach (var step in Point(CellPoint(to)))
            yield return step;
        Require(game.ExecutionId == 3 && game.Board.At(to) == scout && scout.MovesLeft == 0 &&
            scout.AttacksLeft == 2 && !Hud.confirm.gameObject.activeSelf && manager.Journal.Count == 0, "drag moves on release without journal entries");

        manager.NextTurn();
        yield return frame;
        var attacker = game.Board.At(enemy);
        var defender = game.Board.At(Ally);
        foreach (var step in Click(CellPoint(Ally)))
            yield return step;
        Require(manager.Selected == defender && game.ExecutionId == 3 && game.Board.At(enemy) == attacker &&
            attacker.MovesLeft == 1 && attacker.AttacksLeft == 2 && defender.CurrentHealth == 6,
            "clicking an enemy with no actor selected is read-only");
        foreach (var step in Click(CellPoint(enemy)))
            yield return step;
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(manager.View.AimValid && manager.Preview(Ally, out var approach, out _) == FailureReason.None &&
            approach.SequenceEqual(new[] { Foe }) && game.ExecutionId == 3, "left click previews the same approach as dragging");
        Screenshot("ClickAttack");
        foreach (var step in RightClick(CellPoint(enemy)))
            yield return step;
        Require(!manager.InspectingUnit && !manager.View.AimVisible && game.ExecutionId == 3,
            "right click cancels a left-click attack preview");

        int flank = BoardState.Index(1, 6);
        foreach (var step in DragTo(flank, Ally))
            yield return step;
        foreach (var step in CheckSnap(flank, Ally, true))
            yield return step;
        Screenshot("ParabolicAttack");
        foreach (var step in Point(CellPoint(Ally), true, true))
            yield return step;
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(!transition.UI.IsDragging && !manager.View.AimVisible && game.ExecutionId == 3 &&
            game.Board.At(flank).MovesLeft == 1 && game.Board.At(flank).AttacksLeft == 2,
            "right-click cancels before release");

        foreach (var step in DragTo(enemy, Ally))
            yield return step;
        foreach (var step in Point(ButtonPoint(Hud.endTurn), true))
            yield return step;
        foreach (var step in Point(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(!transition.UI.IsDragging && !manager.View.AimVisible && game.ExecutionId == 3 &&
            game.TurnNumber == 2 && game.Board.At(enemy) == attacker && attacker.MovesLeft == 1 && attacker.AttacksLeft == 2,
            "release over HUD neither attacks nor presses end turn");

        foreach (var step in DragTo(enemy, Ally))
            yield return step;
        var oldUI = transition.UI;
        Require(oldUI.IsDragging && manager.View.AimVisible && transition.ReloadUI(), "reload UI while dragging");
        foreach (var step in WaitForScenes())
            yield return step;
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(!oldUI && !transition.UI.IsDragging && !manager.View.AimVisible && game.ExecutionId == 3 &&
            game.Board.At(enemy) == attacker && attacker.MovesLeft == 1 && attacker.AttacksLeft == 2,
            "release after UI reload cannot submit the old drag");

        foreach (var step in DragTo(enemy, Ally))
            yield return step;
        reason = manager.Preview(Ally, out path, out _);
        Require(transition.UI.IsDragging && manager.View.AimVisible && manager.View.AimValid &&
            reason == FailureReason.None && path.SequenceEqual(new[] { Foe }) && manager.Legal.Contains(Ally) &&
            attacker.MovesLeft == 1 && attacker.AttacksLeft == 2 && defender.CurrentHealth == 6,
            "drag shows a valid arrow and adjacent landing with no premature cost");
        foreach (var step in CheckSnap(enemy, Ally, true))
            yield return step;
        Screenshot("DragAttack");
        foreach (var step in Point(CellPoint(Ally)))
            yield return step;
        Require(!transition.UI.IsDragging && !manager.View.AimVisible && game.Board.At(Foe) == attacker && game.Board.At(Ally) == defender &&
            attacker.MovesLeft == 0 && attacker.AttacksLeft == 1 && attacker.CurrentHealth == 3 &&
            defender.CurrentHealth == 3 && game.ExecutionId == 4 && !Hud.melee.gameObject.activeSelf && !Hud.confirm.gameObject.activeSelf,
            "one release commits approach and exchange exactly once");
        manager.View.ClearFeedback();
        foreach (var step in DragTo(Foe, to))
            yield return step;
        foreach (var step in CheckSnap(Foe, to, true))
            yield return step;
        Require(manager.Journal.Count == 1 && manager.Journal[0].Fact.Kind == BattleEventType.Melee &&
            manager.Journal[0].Source == attacker && manager.Journal[0].Targets.Single() == defender,
            "the approach, counter and second preview do not duplicate the one attack in the journal");
        Screenshot("AdjacentDiagonal");
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        Require(!manager.View.AimVisible && attacker.AttacksLeft == 1 && game.ExecutionId == 4,
            "adjacent diagonal preview after approach spends no additional attack");
        manager.ResetTest();
        manager.SelectCell(BoardState.Index(5, 3));
        manager.DropOnCell(Ally);
        manager.NextTurn();
        yield return frame;
        game = manager.Battle;
        attacker = game.Board.At(enemy);
        defender = game.Board.At(Ally);
        foreach (var step in Click(CellPoint(enemy)))
            yield return step;
        foreach (var step in Click(CellPoint(Ally)))
            yield return step;
        Require(game.ExecutionId == 2 && game.Board.At(Foe) == attacker && attacker.MovesLeft == 0 &&
            attacker.AttacksLeft == 1 && defender.CurrentHealth == 3 && manager.Journal.Count == 1,
            "clicking an enemy after selecting the actor commits one approach and basic attack");
        RemoveMouse();
        manager.ResetTest();
        yield return frame;
    }

    // 仅在验收进程克隆样卡。原资产和正常开局均没有新增的近战技能。
    private IEnumerable CheckMeleeSkills()
    {
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        var frame = new WaitForEndOfFrame();
        var scene = transition.Current;
        var original = scene.setup;
        var setup = Instantiate(original);
        int index = Array.FindIndex(setup.cards, card => card.CardId == "adept");
        var melee = Instantiate((UnitCardData_SO)setup.cards[index]);
        JsonUtility.FromJsonOverwrite("{\"actionType\":0}", melee);
        for (int i = 0; i < setup.placement.Length; i++)
            if (setup.placement[i].card == setup.cards[index])
                setup.placement[i].card = melee;
        setup.cards[index] = melee;
        var deck = ScriptableObject.CreateInstance<DeckData_SO>();
        deck.entries = setup.cards.Select(card => new DeckData_SO.Entry { card = card, count = 1 }).ToArray();
        setup.p1Deck = setup.p2Deck = deck;
        scene.setup = setup;
        manager.StartMatch(scene);
        AdvanceToContact();
        yield return frame;
        var game = manager.Battle;
        var unit = game.Board.At(Caster);
        var target = game.Board.At(Foe);
        manager.SelectCell(Caster);
        Require(game.Preview(BattleAction.Activate(1, unit.Id, "shot", target.Id)).Success,
            "temporary melee unit has a legal active skill against its drag target");
        manager.DropOnCell(Foe);
        yield return frame;
        Require(!Hud.confirm.gameObject.activeSelf && !Hud.melee.gameObject.activeSelf && unit.MovesLeft == 0 &&
            unit.AttacksLeft == 1 && target.CurrentHealth == 4 && unit.CurrentHealth == 7 &&
            game.Player(1).Spirituality == 6 && game.ExecutionId == OpeningMoves + 1,
            "dragging a melee unit with active skills always performs basic melee directly");
        foreach (var step in ClickSkill(game.Board.Position(unit), "link"))
            yield return step;
        yield return frame;
        manager.SelectCell(Foe);
        yield return frame;
        Require(manager.ChoiceCount == 1 && manager.Chosen.Contains(Foe) &&
            manager.TargetCells.SequenceEqual(new[] { Foe }) && !Hud.confirm.gameObject.activeSelf &&
            game.ExecutionId == OpeningMoves + 1, "melee skill from the ability chooser still waits for the second target");
        manager.SelectCell(Ally);
        yield return frame;
        Require(game.ExecutionId == OpeningMoves + 2 && target.CurrentHealth == 1 && unit.AttacksLeft == 0 &&
            unit.MovesLeft == 0 && game.Player(1).Spirituality == 5 && unit.Uses("link") == 1,
            "melee approach then two-target skill share the same two attacks");

        // 临时施法者距己方场外行四格，双目标技能不能选齐，不消耗费用或行动。
        setup.placement = new[]
        {
            new CombatSetup_SO.Placement { card = melee, ownerId = 1, row = 3, column = 3 },
            new CombatSetup_SO.Placement { card = setup.cards.Single(c => c.CardId == "scout"), ownerId = 0, row = 2, column = 3 }
        };
        manager.StartMatch(scene);
        yield return frame;
        foreach (var step in ClickSkill(Ally, "link", true))
            yield return step;
        manager.StartAction(ActionKind.Activate, manager.Selected.Card.Abilities.Single(a => a.EntryId == "link"));
        yield return frame;
        manager.SelectCell(Foe);
        yield return frame;
        Require(manager.Legal.Count == 0 && !Hud.confirm.gameObject.activeSelf && manager.Battle.ExecutionId == 0 &&
            manager.Battle.Board.At(Ally).AttacksLeft == 2 && manager.Battle.Player(1).Spirituality == 6,
            "no ally on a valid ray to complete the skill leaves resources and actions untouched");
        Press(Hud.cancel);

        setup.placement[0].row = 4;
        setup.spirituality = setup.spiritCap = 0;
        manager.StartMatch(scene);
        manager.SelectCell(Caster);
        manager.DropOnCell(Foe);
        yield return frame;
        Require(!Hud.melee.gameObject.activeSelf && !Hud.confirm.gameObject.activeSelf && manager.Battle.ExecutionId == 1 &&
            manager.Battle.Board.At(Ally)?.MovesLeft == 0 && manager.Battle.Board.At(Foe).CurrentHealth == 4,
            "dragging with zero spirit still resolves basic melee");

        foreach (var step in CheckPicker(melee, scene))
            yield return step;
        // 只改临时卡牌的目标槽，检查没有手选目标的主动能力。
        var heal = melee.CardAbilities.Single(a => a.EntryId == "heal");
        JsonUtility.FromJsonOverwrite("{\"targets\":[0]}", heal);
        setup.spirituality = setup.spiritCap = 1;
        manager.StartMatch(scene);
        yield return frame;
        foreach (var step in ClickSkill(Caster, "heal"))
            yield return step;
        yield return frame;
        Require(manager.Battle.ExecutionId == 1 && manager.Battle.Player(1).Spirituality == 0 &&
            manager.Battle.Board.At(Caster).AttacksLeft == 1 && !Hud.confirm.gameObject.activeSelf && !manager.View.AimVisible,
            "self-only skill casts once on ability choice without an arrow or confirmation");

        var entries = (List<CardAbilityEntry>)melee.CardAbilities;
        entries.RemoveAll(a => a.Template.Trigger == AbilityTrigger.Activate && a != heal);
        manager.StartMatch(scene);
        yield return frame;
        foreach (var step in OpenSkills(CellPoint(Caster)))
            yield return step;
        Require(transition.UI.Carousel == null && manager.Battle.ExecutionId == 1 &&
            manager.Battle.Player(1).Spirituality == 0 && manager.Journal.Count == 1 &&
            manager.Journal[0].Fact.Kind == BattleEventType.Activated && manager.Journal[0].Fact.EntryId == "heal",
            "one automatic active ability plus passive triggers casts once with no chooser");
        foreach (var step in OpenSkills(CellPoint(Caster)))
            yield return step;
        Require(manager.Battle.ExecutionId == 1 && manager.Journal.Count == 1 &&
            Hud.instruction.text == transition.UI.Text("fail.Spirituality"),
            "a second click on a single unaffordable ability reports its cost and adds nothing");
        RemoveMouse();
        scene.setup = original;
        manager.StartMatch(scene);
        Destroy(melee);
        Destroy(deck);
        Destroy(setup);
        yield return null;
        yield return frame;
        Require(manager.Battle.Board.At(45).Definition.ActionType == ActionType.Ranged, "original test setup restored");
    }

    // 只在验收副本中改变主动技能数量，保留同一份被动启封。
    private IEnumerable CheckPicker(UnitCardData_SO card, CombatScene scene)
    {
        var frame = new WaitForEndOfFrame();
        var entries = (List<CardAbilityEntry>)card.CardAbilities;
        var all = entries.ToArray();
        var source = CellPoint(Ally); // 刚刚接敌后，施法者已从第 4 行走到第 3 行。
        foreach (var step in OpenSkills(source))
            yield return step;
        var picker = transition.UI.Carousel;
        Require(picker != null && picker.Count == 5 && picker.Visible == 3 && picker.Reason(0) == FailureReason.Spirituality,
            "a caster without spirit retains all five abilities and their reasons");
        int first = picker.Focus;
        foreach (var step in Point(source, scroll: -120))
            yield return step;
        foreach (var step in Point(source))
            yield return step;
        yield return new WaitForSecondsRealtime(0.24f);
        yield return frame;
        Require(picker.Focus != first && !picker.IsRotating, "the wheel rotates the skill cylinder");
        var center = ScreenPoint(picker.Center(picker.Focus));
        foreach (var step in Point(center, true))
            yield return step;
        foreach (var step in Point(center + Vector2.right * 156, true))
            yield return step;
        foreach (var step in Point(center + Vector2.right * 156))
            yield return step;
        yield return new WaitForSecondsRealtime(0.24f);
        yield return frame;
        Require(picker.Focus == first && transition.UI.Carousel == picker, "a horizontal drag rotates back without casting");
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        Require(manager.Battle.CurrentPlayer == 1 && transition.UI.Carousel == picker, "chooser blocks end-turn click-through");
        foreach (var step in Point(source, false, true))
            yield return step;
        foreach (var step in Point(source))
            yield return step;
        Require(transition.UI.Carousel == null && manager.Battle.ExecutionId == 1, "right click exits without committing");

        scene.setup.spiritCap = scene.setup.spirituality = 1;
        source = CellPoint(Caster);
        for (int n = 3; n > 0; n--)
        {
            entries.Clear();
            entries.AddRange(all.Where(a => a.Template.Trigger != AbilityTrigger.Activate));
            entries.AddRange(all.Where(a => a.Template.Trigger == AbilityTrigger.Activate).Take(n));
            manager.StartMatch(scene);
            yield return frame;
            foreach (var step in OpenSkills(source))
                yield return step;
            picker = transition.UI.Carousel;
            if (n == 1)
            {
                Require(picker == null && manager.Mode == ActionKind.Activate && manager.Legal.Contains(Foe) &&
                    manager.Battle.ExecutionId == 0 && manager.Journal.Count == 0,
                    "a single manual ability skips the chooser and waits for its real target");
                foreach (var step in Click(CellPoint(Foe)))
                    yield return step;
                Require(manager.Journal.Count == 1 && manager.Battle.ExecutionId == 1, "one target completes the single ability once");
                break;
            }

            Require(picker != null && picker.Count == n && picker.Visible == n && Mathf.Abs(picker.Center(0).x +
                picker.Center(n - 1).x - 1440) < 0.1f && picker.Center(AbilityCarousel.Next).x < 0,
                $"exactly {n} options centered on the board have no rotation controls");
            Screenshot(n == 2 ? "AbilityPair" : "AbilityTrio");
            foreach (var step in Click(ScreenPoint(picker.Center(AbilityCarousel.Close))))
                yield return step;
            Require(transition.UI.Carousel == null && manager.Journal.Count == 0 && manager.Battle.ExecutionId == 0,
                "closing a fixed set leaves the unit ready");

            if (n == 2)
            {
                // 中央这一格可以攻击邻近斥候，但够不到己方场外英雄。
                scene.setup.placement[0].row = 3;
                manager.StartMatch(scene);
                yield return frame;
                foreach (var step in OpenSkills(CellPoint(Ally)))
                    yield return step;
                picker = transition.UI.Carousel;
                Require(picker != null && picker.Count == 2 && picker.Reason(0) == FailureReason.None &&
                    picker.Reason(1) == FailureReason.OutOfRange && manager.Mode == null &&
                    manager.Battle.ExecutionId == 0 && manager.Journal.Count == 0,
                    "two owned abilities with only one legal option still require a choice");
                Screenshot("AbilityOneReady");
                foreach (var step in Click(ScreenPoint(picker.Center(AbilityCarousel.Close))))
                    yield return step;
                scene.setup.placement[0].row = 4;
            }
        }
        entries.Clear();
        entries.AddRange(all);
    }

    private bool HealthMatches(int id, int expected)
    {
        var panel = Hud.players[id];
        return panel.heroHealth.text.Replace(" ", "") == $"{expected}/30" &&
            Mathf.Approximately(panel.heroBar.rectTransform.anchorMax.x, expected / 30f);
    }

    // 虚拟鼠标的原点在窗口左下。当前行动方的头像换边后仍贴在同一角。
    private static Vector2 HeroPortraitPoint() =>
        new Vector2(57, 66) * Mathf.Min(Screen.width / 1440f, Screen.height / 900f);

    private IEnumerable DragHeroTo(int cell)
    {
        var portrait = HeroPortraitPoint();
        foreach (var step in Point(portrait))
            yield return step;
        foreach (var step in Point(portrait, true))
            yield return step;
        foreach (var step in Point(CellPoint(cell), true))
            yield return step;
    }

    private IEnumerable EnterHero(int cell, bool capture = false)
    {
        var game = manager.Battle;
        int owner = game.CurrentPlayer;
        var hero = game.Hero(owner);
        int before = game.ExecutionId;
        int row = BoardState.BackRow(owner);
        var empty = Enumerable.Range(row * BoardState.Columns, BoardState.Columns).Where(i => game.Board.At(i) == null);
        if (capture)
        {
            bool Unspent() => !transition.UI.IsDragging && manager.Mode != ActionKind.Return &&
                hero.IsOffBoard && hero.ReturnCell == -1 && !hero.Turn.HasActed && game.ExecutionId == before;
            foreach (var step in Click(HeroPortraitPoint()))
                yield return step;
            foreach (var step in Click(CellPoint(cell)))
                yield return step;
            Require(Unspent() && game.Board.At(cell) == null, "clicking portrait and back rank cannot enter a hero");

            int occupied = BoardState.Index(row, 3);
            var unit = game.Board.At(occupied);
            foreach (var step in DragHeroTo(occupied))
                yield return step;
            Require(unit != null && transition.UI.IsDragging && !manager.Legal.Contains(occupied),
                "occupied back-rank squares are excluded while dragging the portrait");
            foreach (var step in Point(CellPoint(occupied)))
                yield return step;
            Require(Unspent() && game.Board.At(occupied) == unit, "an occupied first-entry drop cannot displace its unit");

            foreach (var step in DragHeroTo(cell))
                yield return step;
            foreach (var step in Point(CellPoint(cell), true, true))
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            Require(Unspent(), "right-click cancels a legal portrait drag without spending the hero's action");

            foreach (var step in DragHeroTo(cell))
                yield return step;
            var oldUI = transition.UI;
            Require(oldUI.IsDragging && manager.Mode == ActionKind.Return && transition.ReloadUI(),
                "reload the UI while dragging the portrait over a legal square");
            foreach (var step in WaitForScenes())
                yield return step;
            foreach (var step in Point(CellPoint(cell)))
                yield return step;
            Require(!oldUI && Unspent() && game.Board.At(cell) == null && manager.Legal.Count == 0,
                "a stale release after UI reload cannot enter the hero or leave first-entry highlights");
        }
        foreach (var step in DragHeroTo(cell))
            yield return step;
        Require(transition.UI.IsDragging && manager.Mode == ActionKind.Return && manager.Selected == hero &&
            manager.Legal.SetEquals(empty) && manager.Legal.Contains(cell) && hero.IsOffBoard &&
            hero.ReturnCell == -1 && !hero.Turn.HasActed && game.ExecutionId == before && !Hud.confirm.gameObject.activeSelf,
            $"P{owner + 1} portrait drag offers only empty home back-rank squares without spending");
        if (capture)
            Screenshot("HeroFirstEntry");
        foreach (var step in Point(CellPoint(cell)))
            yield return step;
        Require(!transition.UI.IsDragging && game.ExecutionId == before + 1 && !hero.IsOffBoard && game.Board.At(cell) == hero &&
            manager.View.BoundAt(cell) == hero && hero.MovesLeft == 0 && hero.AttacksLeft == 0 &&
            game.Board.TargetAt(BoardState.Reserve(owner, 3)) == null,
            $"P{owner + 1} first entry commits once, takes all actions and closes its reserve row");
    }

    private IEnumerable WithdrawHero(int cell, int column, bool capture = false)
    {
        var game = manager.Battle;
        int owner = game.CurrentPlayer;
        var hero = game.Hero(owner);
        int before = game.ExecutionId;
        int target = BoardState.Reserve(owner, column);
        foreach (var step in DragTo(cell, target))
            yield return step;
        Require(transition.UI.IsDragging && manager.Mode == ActionKind.Move && manager.Selected == hero &&
            game.Board.At(cell) == hero && !hero.Turn.HasActed && game.ExecutionId == before &&
            Enumerable.Range(0, BoardState.Columns).All(c => manager.Legal.Contains(BoardState.Reserve(owner, c))),
            $"P{owner + 1} can drag the back-rank hero to any of seven reserve columns without spending early");
        if (capture)
            Screenshot("HeroWithdrawDrag");
        foreach (var step in Point(CellPoint(target)))
            yield return step;
        Require(!transition.UI.IsDragging && game.ExecutionId == before + 1 && hero.IsOffBoard &&
            hero.ReturnCell == cell && game.Board.TargetAt(target) == hero && game.Board.At(cell) == null &&
            hero.MovesLeft == 0 && hero.AttacksLeft == 0,
            $"P{owner + 1} withdrawal on release spends the whole turn and remembers the departure square");
    }

    private IEnumerable CheckHeroes()
    {
        var game = manager.Battle;
        var p1 = game.Hero(0);
        var p2 = game.Hero(1);
        int start1 = BoardState.Index(0, 1);
        int start2 = BoardState.Index(6, 5);
        int advance = BoardState.Index(4, 4);
        var frame = new WaitForEndOfFrame();
        Require(!game.IsFinished && p1 != p2 && p1.IsHero && p2.IsHero && p1.OwnerId == 0 && p2.OwnerId == 1 &&
            p1.IsOffBoard && p2.IsOffBoard && p1.ReturnCell == -1 && p2.ReturnCell == -1 &&
            manager.View.BoundAt(BoardState.Reserve(0, 0)) == p1 && manager.View.BoundAt(BoardState.Reserve(1, 6)) == p2 &&
            HealthMatches(0, 30) && HealthMatches(1, 30),
            "two separate heroes begin in reserve and match the player health panels");
        testMouse = InputSystem.AddDevice<Mouse>();
        InputSystem.onBeforeUpdate += QueueMouse;
        foreach (var step in EnterHero(start2, true))
            yield return step;
        foreach (var step in Point(CellPoint(advance)))
            yield return step;
        foreach (var step in CheckTooltip(start2, "TooltipHero"))
            yield return step;
        manager.NextTurn();
        yield return frame;
        foreach (var step in EnterHero(start1))
            yield return step;
        manager.NextTurn();
        manager.View.ClearFeedback();
        yield return frame;
        CheckScenes();

        // 使用原始布置推进两方英雄和 P2 秘术师。走近、互伤、治疗和最后一击都走实际鼠标输入。
        foreach (var step in DragTo(start2, advance))
            yield return step;
        foreach (var step in Point(CellPoint(advance)))
            yield return step;
        Require(game.Board.At(advance) == p2 && p2.MovesLeft == 0 && p2.AttacksLeft == 2,
            "dragging the hero to a free square uses only its movement");
        manager.SelectCell(BoardState.Index(6, 3));
        manager.DropOnCell(Caster);
        manager.NextTurn();
        manager.SelectCell(start1);
        manager.DropOnCell(Foe);
        manager.NextTurn();
        manager.View.ClearFeedback();
        yield return frame;
        int reserve = BoardState.Reserve(1, 0);
        int before = game.ExecutionId;
        foreach (var step in DragTo(advance, reserve))
            yield return step;
        Require(!manager.Legal.Contains(reserve) && manager.PreviewHeroSwitch() == FailureReason.WrongRow,
            "the reserve row is unavailable to a hero away from the back rank");
        foreach (var step in Point(CellPoint(reserve)))
            yield return step;
        Require(game.ExecutionId == before && game.Board.At(advance) == p2 && !p2.Turn.HasActed,
            "a fresh turn outside the back rank cannot withdraw by dragging");
        foreach (var step in DragTo(advance, Foe))
            yield return step;
        CheckArrow(advance, Foe);
        Require(game.Board.At(Foe) == p1 && p2.MovesLeft == 1 && p1.CurrentHealth == 30 && p2.CurrentHealth == 30,
            "hero against hero previews an approach without modifying the match");
        Screenshot("HeroAim");
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        int beside = game.Board.Position(p2);
        Require(BoardState.Distance(beside, Foe) == 1 && p2.MovesLeft == 0 && p2.AttacksLeft == 1 &&
            p1.CurrentHealth == 28 && p2.CurrentHealth == 28 && HealthMatches(0, 28) && HealthMatches(1, 28),
            "hero approach and retaliation update both units and panels exactly once");

        foreach (var step in ClickSkill(Caster, "heal"))
            yield return step;
        foreach (var step in Click(CellPoint(beside)))
            yield return step;
        Require(p2.CurrentHealth == 30 && HealthMatches(1, 30) && game.Player(1).Spirituality == 5,
            "an allied hero can be healed up to its maximum health");

        // 首轮已用一次普攻和一次治疗，补齐剩余攻击后共造成 7 点伤害。随后两轮各 10 点。
        var adept = game.Board.At(Caster);
        var shot = adept.Card.Abilities.Single(a => a.EntryId == "shot");
        for (int round = 0; round < 3; round++)
        {
            int count = round == 0 ? 1 : 2;
            manager.SelectCell(beside);
            for (int attack = 0; attack < count; attack++)
                manager.DropOnCell(Foe);
            manager.SelectCell(Caster);
            for (int cast = 0; cast < count; cast++)
            {
                manager.StartAction(ActionKind.Activate, shot);
                manager.SelectCell(Foe);
            }
            manager.NextTurn();
            manager.NextTurn();
        }
        manager.View.ClearFeedback();
        yield return frame;
        Require(!game.IsFinished && p1.CurrentHealth == 3 && HealthMatches(0, 3) && manager.Selected == adept,
            "a living hero at three health is still in play after three rounds of combat");
        var journal = manager.Journal;
        Require(journal.MaxOffset > 0 && journal.Count == 12 && transition.UI.JournalOffset == 0,
            "both heroes' movements and entries leave only the twelve attacks and casts");
        var logPoint = JournalPoint(0);
        var journalRevision = manager.Revision;
        foreach (var step in Point(logPoint))
            yield return step;
        Require(transition.UI.JournalHover == 0 && manager.Revision == journalRevision && manager.Selected == adept,
            "hovering the newest ability icon leaves the current selection intact");
        Screenshot("JournalAbility");
        foreach (var step in Point(logPoint, scroll: -120))
            yield return step;
        Require(transition.UI.JournalOffset > 0 && game.ExecutionId == journal.Count + 5, "scrolling older actions cannot submit an order");
        foreach (var step in Point(logPoint, scroll: 120))
            yield return step;
        Require(transition.UI.JournalOffset == 0, "reverse scroll returns to the latest actions");
        foreach (var step in Point(JournalPoint(2)))
            yield return step;
        Require(transition.UI.JournalHover == 2 && journal[journal.Count - 3].Fact.Kind == BattleEventType.Melee &&
            manager.Revision == journalRevision, "a melee icon can be inspected without changing the order");
        Screenshot("JournalAttack");
        foreach (var step in Point(ScreenPoint(new Vector2(350, 450))))
            yield return step;
        Require(transition.UI.JournalHover == -1, "leaving the journal hides its tooltip");
        Screenshot("JournalHistory");
        foreach (var step in ClickSkill(Caster, "shot"))
            yield return step;
        foreach (var step in Click(CellPoint(Foe), "HeroLethal"))
            yield return step;
        var result = game.LastResult;
        Require(game.IsFinished && game.WinnerId == 1 && p1.IsDead && !p2.IsDead && HealthMatches(0, 0) &&
            game.Board.At(Foe) == null && manager.View.BoundAt(Foe) == null && !manager.View.AimVisible &&
            result.Events.Count(e => e.Kind == BattleEventType.MatchEnded) == 1 &&
            result.Events.Last().Kind == BattleEventType.MatchEnded && !result.Events.Any(e => e.Kind == BattleEventType.Added),
            "one lethal cast ends the game immediately before the following status is applied");

        foreach (var step in CheckResultAndRestart(game, beside))
            yield return step;
        foreach (var step in CheckHeroDraw())
            yield return step;
        foreach (var step in CheckHeroReserve())
            yield return step;
        foreach (var step in CheckReserveMelee())
            yield return step;
        RemoveMouse();
        CheckScenes();
    }

    private IEnumerable CheckResultAndRestart(BattleRules game, int beside)
    {
        var result = game.LastResult;
        var p1 = game.Hero(0);
        var p2 = game.Hero(1);
        var adept = game.Board.At(Caster);
        bool Disabled(HudButton button) => !button.button.isActiveAndEnabled || !button.button.IsInteractable();
        Require(transition.UI.ShowingResult && Hud.instruction.text.Contains("P2") && Disabled(Hud.endTurn) &&
            Disabled(Hud.cancel) && Disabled(Hud.confirm) && Hud.samples.All(Disabled) && Hud.entries.All(Disabled) &&
            !Hud.confirm.gameObject.activeSelf && manager.Legal.Count == 0 && !Disabled(Hud.reset) && !Disabled(Hud.review),
            "victory disables combat controls and offers review and restart");
        Screenshot("HeroResult");

        int executions = game.ExecutionId;
        int turn = game.TurnNumber;
        int gold = game.Player(1).Gold;
        int spirit = game.Player(1).Spirituality;
        foreach (var step in Click(ButtonPoint(Hud.review)))
            yield return step;
        Require(!transition.UI.ShowingResult && game.IsFinished, "review reveals the board without resuming combat");
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        foreach (var step in DragHandTo(HandButton("guard"), Deployment))
            yield return step;
        Require(!transition.UI.IsDragging && manager.Playing == null && !manager.Legal.Contains(Deployment),
            "review does not accept a drag from a finished hand");
        foreach (var step in Point(CellPoint(Deployment)))
            yield return step;
        foreach (var step in DragTo(Caster, BoardState.Index(4, 2)))
            yield return step;
        foreach (var step in Point(CellPoint(BoardState.Index(4, 2))))
            yield return step;
        Require(game.Board.At(Caster) == adept && game.ExecutionId == executions && game.TurnNumber == turn &&
            game.LastResult == result && game.Player(1).Gold == gold && game.Player(1).Spirituality == spirit &&
            manager.Mode == null && !Hud.confirm.gameObject.activeSelf && !manager.View.AimVisible,
            "turn button, hand card and move drag cannot mutate a finished match during review");
        foreach (var step in Click(ButtonPoint(Hud.review)))
            yield return step;
        foreach (var step in ClickMenuItem(Hud.language))
            yield return step;
        Require(transition.English && transition.UI.ShowingResult && Hud.instruction.text.Contains("P2"),
            "review toggles back and the result follows the language");
        Screenshot("HeroResultEn");
        Require(transition.SwitchMap(), "switch map with a final result");
        foreach (var step in WaitForScenes())
            yield return step;
        Require(transition.ReloadUI(), "reload UI with a final result");
        foreach (var step in WaitForScenes())
            yield return step;
        Require(manager.Battle == game && game.Hero(0) == p1 && game.Hero(1) == p2 && game.WinnerId == 1 &&
            game.IsFinished && game.LastResult == result && transition.UI.ShowingResult && HealthMatches(0, 0) &&
            Hud.instruction.text.Contains("P2") && Disabled(Hud.endTurn) && manager.View.BoundAt(beside) == p2,
            "map and UI reload preserve the winner, health and original hero instances");
        Require(transition.English, "the new UI retains the result language");
        // 刚替换了 EventSystem，模拟从棋盘移动到新画布的语言按钮。
        foreach (var step in Point(CellPoint(beside)))
            yield return step;
        foreach (var step in ClickMenuItem(Hud.language))
            yield return step;
        Require(!transition.English, "new language control switches back to Chinese after the result");
        foreach (var step in Click(ButtonPoint(Hud.reset)))
            yield return step;
        var fresh = manager.Battle;
        Require(fresh != game && !fresh.IsFinished && !transition.UI.ShowingResult && fresh.ExecutionId == 0 &&
            fresh.TurnNumber == 1 && fresh.Hero(0) != p1 && fresh.Hero(1) != p2 &&
            fresh.Board.TargetAt(BoardState.Reserve(0, 1)) == fresh.Hero(0) &&
            fresh.Board.TargetAt(BoardState.Reserve(1, 5)) == fresh.Hero(1) &&
            HealthMatches(0, 30) && HealthMatches(1, 30) && !Disabled(Hud.endTurn) && Hud.samples.Take(4).All(b => !Disabled(b)) && !Hud.samples[4].gameObject.activeSelf,
            "one restart creates fresh heroes, a fresh turn and active controls");
    }

    // 只在临时副本上构造贴身同死，避免改变地图、样卡及开局配置。
    private IEnumerable CheckHeroDraw()
    {
        var frame = new WaitForEndOfFrame();
        var scene = transition.Current;
        var original = scene.setup;
        var setup = Instantiate(original);
        setup.p1Hero.maxHealth = setup.p2Hero.maxHealth = 2;
        scene.setup = setup;
        manager.StartMatch(scene);
        yield return frame;
        int p2 = BoardState.Index(6, 4);
        int p1 = BoardState.Index(0, 2);
        foreach (var step in EnterHero(p2))
            yield return step;
        manager.NextTurn();
        yield return new WaitForEndOfFrame();
        foreach (var step in EnterHero(p1))
            yield return step;
        manager.NextTurn();
        manager.SelectCell(p2);
        manager.DropOnCell(Caster);
        manager.NextTurn();
        manager.SelectCell(p1);
        manager.DropOnCell(Foe);
        manager.NextTurn();
        manager.View.ClearFeedback();
        yield return frame;
        foreach (var step in DragTo(Caster, Foe))
            yield return step;
        foreach (var step in Point(CellPoint(Foe)))
            yield return step;
        var draw = manager.Battle;
        Require(draw.IsFinished && draw.WinnerId == -1 && draw.Hero(0).IsDead && draw.Hero(1).IsDead &&
            draw.Board.At(Foe) == null && draw.Board.At(Ally) == null && transition.UI.ShowingResult &&
            Hud.instruction.text.Contains(transition.UI.Text("test.draw")), "simultaneous lethal melee displays a draw");
        Screenshot("HeroDraw");
        scene.setup = original;
        manager.StartMatch(scene);
        Destroy(setup);
        yield return frame;
    }

    // 使用原始布置。P2 横移后退场，P1 秘术师隔着不同列瞄准场外，斥候从侧翼占住原格。
    private IEnumerable CheckHeroReserve()
    {
        var game = manager.Battle;
        var hero = game.Hero(1);
        int start = BoardState.Index(6, 6);
        int home = BoardState.Index(6, 4);
        int source = BoardState.Index(4, 4);
        int approach = BoardState.Index(2, 2);
        int target = BoardState.Reserve(1, 4);
        int flank = BoardState.Index(1, 6);
        int middle = BoardState.Index(3, 6);
        int front = BoardState.Index(5, 6);
        var scout = game.Board.At(flank);
        foreach (var step in EnterHero(start))
            yield return step;
        manager.NextTurn();
        manager.SelectCell(BoardState.Index(0, 3));
        manager.DropOnCell(approach);
        var caster = game.Board.At(approach);
        manager.SelectCell(flank);
        manager.DropOnCell(middle);
        manager.NextTurn();
        manager.SelectCell(start);
        manager.DropOnCell(home);
        yield return new WaitForEndOfFrame();
        int before = game.ExecutionId;
        foreach (var step in DragTo(home, target))
            yield return step;
        Require(!manager.Legal.Contains(target) && manager.PreviewHeroSwitch() == FailureReason.AlreadyActed,
            "a moved hero has no legal reserve drop this turn");
        foreach (var step in Point(CellPoint(target)))
            yield return step;
        Require(game.Board.At(home) == hero && hero.AttacksLeft == 2 && !hero.IsOffBoard && game.ExecutionId == before,
            "even a lateral move along the back rank prevents withdrawal this turn");
        manager.NextTurn();
        manager.SelectCell(middle);
        manager.DropOnCell(front);
        manager.SelectCell(approach);
        manager.DropOnCell(source);
        manager.StartAction(ActionKind.Activate, caster.Card.Abilities.Single(a => a.EntryId == "shot"));
        manager.SelectCell(home);
        manager.NextTurn();
        manager.View.ClearFeedback();
        yield return new WaitForEndOfFrame();
        var mark = hero.Statuses.Single();
        foreach (var step in WithdrawHero(home, 0, true))
            yield return step;
        Require(hero.IsOffBoard && hero.ReturnCell == home && game.Board.Position(hero) == -1 &&
            hero.MovesLeft == 0 && hero.AttacksLeft == 0 && game.Board.At(home) == null &&
            hero.CurrentHealth == 27 && hero.Statuses.Single() == mark &&
            mark.RemainingTurns == 2 && HealthMatches(1, 27) &&
            Enumerable.Range(0, BoardState.Columns).All(c => game.Board.TargetAt(BoardState.Reserve(1, c)) == hero),
            "withdraw remembers the last square, preserves health and status and exposes one hero across seven columns");
        CheckScenes();
        Screenshot("HeroReserve");

        manager.NextTurn();
        manager.SelectCell(source);
        manager.View.ClearFeedback();
        yield return new WaitForEndOfFrame();
        foreach (var step in CheckReserveLink(source, target, home))
            yield return step;
        foreach (var step in ClickSkill(source, "shot"))
            yield return step;
        foreach (var step in Click(CellPoint(target)))
            yield return step;
        var freshMark = hero.Statuses.Last();
        Require(hero.CurrentHealth == 21 && freshMark != mark && freshMark.RemainingTurns == 2 && HealthMatches(1, 21),
            "a second cast on the same reserve hero adds damage and a new status");

        manager.SelectCell(front);
        manager.DropOnCell(home);
        manager.NextTurn();
        yield return new WaitForEndOfFrame();
        before = game.ExecutionId;
        foreach (var step in DragHeroTo(home))
            yield return step;
        Require(!manager.Legal.Contains(home) && hero.IsOffBoard && game.Board.At(home) == scout,
            "the occupied return square cannot be highlighted for re-entry");
        Screenshot("HeroReturnBlocked");
        foreach (var step in Point(CellPoint(home)))
            yield return step;
        foreach (var step in DragHeroTo(start))
            yield return step;
        foreach (var step in Point(CellPoint(start)))
            yield return step;
        Require(!transition.UI.IsDragging && hero.IsOffBoard && !hero.Turn.HasActed && hero.ReturnCell == home &&
            game.ExecutionId == before && game.Board.At(home) == scout && game.Board.At(start) == null,
            "an occupied return square cannot be bypassed by dragging the portrait to another free column");
        foreach (var step in ClickSkill(BoardState.Index(6, 3), "heal"))
            yield return step;
        foreach (var step in Click(CellPoint(target)))
            yield return step;
        Require(hero.CurrentHealth == 26 && HealthMatches(1, 26), "an allied ray heals the reserve hero");

        manager.NextTurn();
        manager.SelectCell(home);
        manager.DropOnCell(start);
        manager.SelectCell(source);
        manager.DropOnCell(BoardState.Index(3, 4));
        manager.StartAction(ActionKind.Activate, caster.Card.Abilities.Single(a => a.EntryId == "shot"));
        Require(manager.Preview(target, out _, out _) == FailureReason.OutOfRange && !manager.Legal.Contains(target),
            "the retreating adept is too far to hit the same reserve column");
        manager.NextTurn();
        manager.View.ClearFeedback();
        yield return new WaitForEndOfFrame();
        before = game.ExecutionId;
        int alternate = BoardState.Index(6, 1);
        foreach (var step in DragHeroTo(alternate))
            yield return step;
        Require(game.Board.At(alternate) == null && transition.UI.IsDragging && manager.Mode == ActionKind.Return &&
            manager.Legal.SetEquals(new[] { home }), "only the original square is highlighted when re-entry becomes legal");
        foreach (var step in Point(CellPoint(alternate)))
            yield return step;
        Require(game.ExecutionId == before && hero.IsOffBoard && !hero.Turn.HasActed && hero.ReturnCell == home,
            "a drop on another free column does not automatically return the hero");
        foreach (var step in DragHeroTo(home))
            yield return step;
        Screenshot("HeroReturnDrag");
        foreach (var step in Point(CellPoint(home)))
            yield return step;
        Require(game.ExecutionId == before + 1 && game.Hero(1) == hero && !hero.IsOffBoard && game.Board.At(home) == hero &&
            manager.View.BoundAt(home) == hero && game.Board.TargetAt(target) == null &&
            hero.MovesLeft == 0 && hero.AttacksLeft == 0 && game.Board.At(start) == scout &&
            hero.CurrentHealth == 26 && hero.Statuses.Single() == freshMark && freshMark.RemainingTurns == 1 &&
            hero.Attack == 1 && game.LastResult.Events.Single().Kind == BattleEventType.Returned,
            "re-entry restores the same hero on the exact departure square with remaining health and timed status");
        CheckScenes();
        Screenshot("HeroReturned");
    }

    private IEnumerable CheckReserveLink(int source, int target, int home)
    {
        var game = manager.Battle;
        var hero = game.Hero(1);
        int before = game.ExecutionId;
        int blocked = BoardState.Reserve(1, 1);
        int ally = BoardState.Index(1, 4);
        foreach (var step in ClickSkill(source, "link"))
            yield return step;
        foreach (var step in Click(CellPoint(blocked), "HeroReserveBlocked"))
            yield return step;
        Require(manager.Preview(blocked, out _, out int blocker) == FailureReason.Blocked &&
            blocker == BoardState.Index(5, 3) && manager.History.Last().error == FailureReason.Blocked &&
            manager.Preview(BoardState.Reserve(1, 5), out _, out _) == FailureReason.NotAligned &&
            manager.ChoiceCount == 0 && game.ExecutionId == before && manager.Legal.Contains(target),
            "the blocked diagonal and misaligned entry cannot fall back to the clear column");
        var slot = manager.View.CardBounds(target);
        var edge = slot.center + Vector2.left * (slot.width * 0.4f);
        foreach (var step in Point(ScreenPoint(edge)))
            yield return step;
        CheckArrow(source, target);
        // 在 P1 仍朝向青庭时核对所有格子，随后在暮庭重复检查。
        CheckScenes();
        Screenshot("HeroReserveAim");
        foreach (var step in Click(CellPoint(target)))
            yield return step;
        var oldMap = transition.Current;
        var oldUI = transition.UI;
        foreach (var step in ClickMenuItem(Hud.switchMap))
            yield return step;
        Require(!oldMap && transition.UI == oldUI && manager.View.ViewerId == 0 &&
            manager.TargetCells.SequenceEqual(new[] { target }), "menu map switch retains P1 orientation and chosen column");
        CheckScenes();
        var newMap = transition.Current;
        foreach (var step in ClickMenuItem(Hud.reloadUI))
            yield return step;
        Require(!oldUI && transition.Current == newMap && manager.View.ViewerId == 0,
            "menu UI reload preserves the current map and reversed P1 camera");
        CheckScenes();
        foreach (var step in Point(CellPoint(ally)))
            yield return step;
        CheckArrow(source, ally);
        Require(manager.Battle == game && manager.View.BoundAt(target) == hero && hero.ReturnCell == home &&
            manager.TargetCells.SequenceEqual(new[] { target }) && manager.Chosen.SetEquals(new[] { target }) &&
            hero.CurrentHealth == 27 && game.ExecutionId == before && game.Player(0).Spirituality == 6,
            "map and UI reload preserve the selected column, return square, hero and unspent action");
        Screenshot("HeroReserveLink");
        foreach (var step in Click(CellPoint(ally)))
            yield return step;
        Require(game.ExecutionId == before + 1 && game.Player(0).Spirituality == 5 &&
            game.Board.At(source).AttacksLeft == 1 && hero.CurrentHealth == 24 && HealthMatches(1, 24),
            "the second slot commits one drain and damages the reserve hero once");
    }

    // 仅在临时副本让 P1 空出角落，P2 走近后站在原格，换一列拖拽完成最后一击。
    private IEnumerable CheckReserveMelee()
    {
        var scene = transition.Current;
        var original = scene.setup;
        var setup = Instantiate(original);
        setup.firstPlayer = 0;
        setup.p1Hero.maxHealth = 6;
        int scoutIndex = Array.FindIndex(setup.placement, p => p.ownerId == 1 && p.card.CardId == "scout");
        setup.placement[scoutIndex].row = 2;
        setup.placement[scoutIndex].column = 0;
        scene.setup = setup;
        manager.StartMatch(scene);
        yield return new WaitForEndOfFrame();
        var game = manager.Battle;
        int corner = BoardState.Index(0, 0);
        int source = BoardState.Index(2, 0);
        int target = BoardState.Reserve(0, 0);
        var scout = game.Board.At(source);
        foreach (var step in EnterHero(corner))
            yield return step;
        manager.NextTurn();
        manager.NextTurn();
        yield return new WaitForEndOfFrame();
        foreach (var step in WithdrawHero(corner, 6))
            yield return step;
        foreach (var step in Click(ButtonPoint(Hud.endTurn)))
            yield return step;
        foreach (var step in Click(CellPoint(target)))
            yield return step;
        Require(manager.Selected == game.Hero(0) && game.Hero(0).CurrentHealth == 6,
            "clicking the opposing reserve row only inspects its hero");
        foreach (var step in DragTo(source, target))
            yield return step;
        CheckArrow(source, target);
        Require(manager.Preview(target, out var path, out _) == FailureReason.None &&
            path.SequenceEqual(new[] { BoardState.Index(1, 0), corner }) && game.Board.At(source) == scout,
            "dragging to the first column previews two steps ending on the battlefield");
        Screenshot("HeroReserveMelee");
        foreach (var step in Point(CellPoint(target)))
            yield return step;
        Require(game.Board.At(corner) == scout && scout.CurrentHealth == 6 && scout.MovesLeft == 0 &&
            scout.AttacksLeft == 1 && game.Hero(0).CurrentHealth == 3 &&
            !game.LastResult.Events.Any(e => e.Kind == BattleEventType.Counter),
            "the approach spends one move and one attack without a reserve counter");
        int adjacent = BoardState.Reserve(0, 1);
        foreach (var step in DragTo(corner, adjacent))
            yield return step;
        foreach (var step in Point(CellPoint(adjacent)))
            yield return step;
        Require(game.IsFinished && game.WinnerId == 1 && game.Hero(0).IsDead && transition.UI.ShowingResult &&
            game.Board.At(corner) == scout && manager.View.BoundAt(corner) == scout &&
            Enumerable.Range(0, BoardState.Columns).All(c => game.Board.TargetAt(BoardState.Reserve(0, c)) == null) &&
            game.LastResult.Events.Count(e => e.Kind == BattleEventType.MatchEnded) == 1,
            "lethal damage through a different column closes the whole row without removing its old square's occupant");
        Screenshot("HeroReserveResult");
        scene.setup = original;
        manager.StartMatch(scene);
        Destroy(setup);
        yield return new WaitForEndOfFrame();
    }

    private static void CheckColors()
    {
        var effects = new[]
        {
            new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = 2 }),
            new EffectDefinition(EffectType.Heal, 1),
            new EffectDefinition(EffectType.Heal, 1),
            new EffectDefinition(EffectType.Modify, 0, modifiers: new UnitStatModifiers { MaxHealth = -3 })
        };
        var cards = effects.Select((e, i) => new CardDefinition("event" + i, new[]
        {
            new AbilityDefinition("test", 1, AbilityTrigger.Unseal, new[] { AbilityTargetType.FirstAlly }, new[] { e })
        }));
        var battle = new BattleRules(cards.Append(new UnitDefinition("unit", 10, 0, 0, 1, 1, 1, 3,
            Array.Empty<AbilityDefinition>())));
        var unit = battle.Spawn("unit", 0, 0);
        battle.BeginTurn(0, 1);
        void Play(int i) => battle.Execute(BattleAction.Play(0, "event" + i));
        Play(0);
        Play(1);
        Require(unit.CurrentHealth == 11 && unit.MaxHealth == 12 && BoardView.HealthColor(unit).g < 0.5f, "C-38 11 red");
        Play(2);
        Require(unit.CurrentHealth == 12 && BoardView.HealthColor(unit).r < 0.5f, "C-38 12 green");
        Play(3);
        Require(unit.CurrentHealth == 9 && BoardView.HealthColor(unit).g > 0.5f &&
            BoardView.HealthColor(unit).b < 0.5f, "C-38 9 orange");
    }
}
#endif
