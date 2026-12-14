using System;
using System.Linq;
using Mysterious_Cards.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 只用于独立的 Unity 批处理进程。自动进出 Play 后退出该进程。
public static class CombatSessionChecks
{
    private const string Workspace = "DebugWorkspace";
    private const string Menu = "Mysterious Cards/Scenes/Open Debug Workspace";
    private static readonly string[] WorkspacePaths = { GameScenes.Boot, GameScenes.Persistent, GameScenes.UI, GameScenes.Combat };
    private static readonly string[] Starts = { Workspace, GameScenes.Boot, GameScenes.Persistent, GameScenes.UI, GameScenes.Combat, GameScenes.CombatTest };
    private enum Phase { Prepare, Enter, Starting, Switching, Reloading, Leaving, Restored }
    private static Phase phase;
    private static int index;
    private static int pass;
    private static int delay;
    private static double deadline;
    private static string editState;
    private static string loggedError;
    private static TransitionManager persistent;
    private static CombatManager manager;
    private static CombatScene map;
    private static CombatUI ui;
    private static BoardView view;
    private static BattleRules battle;
    private static BattleRules previous;
    private static int player;
    private static int seed;
    private static int[] handIds;
    private static int deckCount;
    private static string StartPath => Starts[index];
    private static string Label => $"{System.IO.Path.GetFileNameWithoutExtension(StartPath)} #{pass + 1}";
    private static string InitialMap => StartPath == GameScenes.CombatTest ? GameScenes.CombatTest : GameScenes.Combat;
    private static string NextMap => InitialMap == GameScenes.Combat ? GameScenes.CombatTest : GameScenes.Combat;
    private static string Loaded => string.Join(", ", Enumerable.Range(0, SceneManager.sceneCount)
        .Select(i => SceneManager.GetSceneAt(i).name)) + " active=" + SceneManager.GetActiveScene().name;
    private static string EditState => string.Join(" | ", EditorSceneManager.GetSceneManagerSetup().Select(s =>
    {
        var scene = SceneManager.GetSceneByPath(s.path);
        return $"{s.path} active={s.isActive} loaded={s.isLoaded} dirty={scene.isDirty} roots={scene.rootCount}";
    }));

    public static void Begin()
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("请用 -batchmode 在独立工程副本上执行场景回归。");

        Debug.Log("CombatSessionChecks settings enabled=" + EditorSettings.enterPlayModeOptionsEnabled + " " + EditorSettings.enterPlayModeOptions);
        const EnterPlayModeOptions flags = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
        if (!EditorSettings.enterPlayModeOptionsEnabled || (EditorSettings.enterPlayModeOptions & flags) != flags)
        {
            Debug.LogError("CombatSessionChecks requires disabled domain and scene reload. Aborting without changing the project settings.");
            EditorApplication.Exit(1);
            return;
        }
        index = pass = 0;
        previous = null;
        loggedError = null;
        EditorApplication.update += Step;
        EditorApplication.playModeStateChanged += Mode;
        Application.logMessageReceived += Capture;
        Set(Phase.Prepare);
    }

    private static void Capture(string message, string trace, LogType type)
    {
        if (loggedError == null && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert))
            loggedError = message + "\n" + trace;
    }

    private static void Set(Phase value, int wait = 3)
    {
        phase = value;
        delay = wait;
        deadline = EditorApplication.timeSinceStartup + 35;
    }

    private static void Mode(PlayModeStateChange mode)
    {
        if (mode == PlayModeStateChange.EnteredPlayMode) Set(Phase.Starting, 8);
        if (mode == PlayModeStateChange.EnteredEditMode && phase == Phase.Leaving) Set(Phase.Restored, 5);
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static T Single<T>(string path) where T : Component
    {
        var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
        Require(all.Length == 1 && all[0].gameObject.scene.path == path, typeof(T).Name + " expected once in " + path + ", got " +
            string.Join(", ", all.Select(c => c.gameObject.scene.name + "/" + c.name)));
        return all[0];
    }

    private static void Prepare()
    {
        EditorSceneManager.OpenScene(StartPath == Workspace ? GameScenes.Boot : StartPath, OpenSceneMode.Single);
        Require(SceneManager.sceneCount == 1, "single open failed");
        if (StartPath == Workspace)
        {
            bool invoked = EditorApplication.ExecuteMenuItem(Menu);
            if (!invoked)
            {
                Debug.LogWarning("CombatSessionChecks menu command unavailable in batch, calling SceneWorkspace.OpenDebugWorkspace directly");
                SceneWorkspace.OpenDebugWorkspace();
            }
            Require(SceneManager.sceneCount == 4 && WorkspacePaths.All(GameScenes.Loaded) &&
                SceneManager.GetActiveScene().path == GameScenes.Boot, "workspace did not produce Boot + Persistent + UI + Combat");
            var before = EditState;
            SceneWorkspace.OpenDebugWorkspace();
            Require(before == EditState, "reopening workspace changed scene setup");
            Debug.Log($"CombatSessionChecks workspace PASS menu={invoked} idempotent " + Loaded);
        }
        Require(!EditorSceneManager.GetSceneManagerSetup().Any(s => SceneManager.GetSceneByPath(s.path).isDirty),
            "workspace has dirty scenes");
        editState = EditState;
        Set(Phase.Enter);
    }

    private static bool Ready(TransitionManager t)
    {
        return t && !t.IsBusy && t.Current && t.Current.gameObject.scene.isLoaded && t.Combat &&
            t.Combat.Battle != null && t.Current.View != null && t.UI && t.UI.isActiveAndEnabled;
    }

    private static void Validate(TransitionManager t, string expected)
    {
        Require(SceneManager.sceneCount == 3 && !GameScenes.Loaded(GameScenes.Boot) &&
            SceneManager.GetActiveScene().path == expected, "expected Persistent, UI and active " + expected);
        Require(Single<TransitionManager>(GameScenes.Persistent) == t && Single<CombatManager>(GameScenes.Persistent) == t.Combat,
            "unexpected manager binding");
        Require(Single<CombatUI>(GameScenes.UI) == t.UI && Single<CombatScene>(expected) == t.Current, "scene binding mismatch");
        Require(Single<EventSystem>(GameScenes.UI) == EventSystem.current &&
            Single<InputSystemUIInputModule>(GameScenes.UI).isActiveAndEnabled, "UI input is not current");
        var hud = Single<CombatHud>(GameScenes.UI);
        Require(hud.endTurn.button.interactable && !string.IsNullOrWhiteSpace(hud.turn.text), "HUD unavailable");
        var current = t.Current;
        Require(ReferenceEquals(t.Combat.Battle, current.Battle) && t.Combat.View == current.View, "combat/model/view detached");
        int viewer = current.Battle.CurrentPlayer;
        var camera = Single<Camera>(GameScenes.Persistent);
        Require(!camera.orthographic && Vector3.Angle(camera.transform.forward,
                new Vector3(0, -1, viewer == 1 ? 1 : -1)) < 0.1f &&
            current.View.PlayerCenter(viewer, 3).y > current.View.PlayerCenter(1 - viewer, 3).y,
            $"P{viewer + 1} should see its own hero below the board after loading {expected}");
        Require(current.boardRoot.childCount == 1 && current.unitRoot.childCount == 3, "runtime board groups missing or duplicated");
        var board = current.Battle.Board;
        for (int id = 0; id < 2; id++)
        {
            var hero = current.Battle.Hero(id);
            Require(hero != null && hero.IsHero && !hero.IsDead && hero.OwnerId == id &&
                hero.IsOffBoard && hero.ReturnCell == -1 && board.Position(hero) == -1 &&
                Enumerable.Range(0, BoardState.Columns).All(c => current.View.BoundAt(BoardState.Reserve(id, c)) == hero) &&
                hero.CurrentHealth == hero.MaxHealth &&
                !current.Battle.IsFinished && !hud.review.gameObject.activeSelf, "unexpected hero or result after transition");
        }
        int units = 0;
        for (int cell = 0; cell < BoardState.Size; cell++)
        {
            Require(current.View.BoundAt(cell) == board.At(cell), "view binding incorrect at cell " + cell);
            if (board.At(cell) != null) units++;
        }
        Require(units == current.setup.OpeningUnits.Length && Object.FindObjectsByType<UnitView>().Length == units,
            "missing or duplicate unit views");
        var active = current.Battle.Player(current.Battle.CurrentPlayer);
        Require(current.Battle.HasDecks && hud.samples.Length == 10 &&
            hud.samples.Select((slot, index) => slot.gameObject.activeInHierarchy == (index < active.Hand.Count)).All(ok => ok),
            "visible hand does not match current player");
        Require(hud.menu.button.isActiveAndEnabled && !hud.debugPanel.gameObject.activeInHierarchy &&
            !hud.commands.gameObject.activeInHierarchy &&
            !hud.switchMap.gameObject.activeInHierarchy && !hud.reloadUI.gameObject.activeInHierarchy &&
            !hud.logs.Any(label => label.gameObject.activeInHierarchy),
            "a fresh battlefield should keep the menu, log and selection panels closed");
    }

    private static void Started(TransitionManager t)
    {
        Validate(t, InitialMap);
        persistent = t;
        manager = t.Combat;
        map = t.Current;
        view = map.View;
        ui = t.UI;
        battle = manager.Battle;
        player = battle.CurrentPlayer;
        Require(!ReferenceEquals(previous, battle) && battle.TurnNumber == 1 && player == map.setup.firstPlayer,
            "battle state persisted across Play sessions");
        foreach (var p in map.setup.OpeningUnits)
        {
            var unit = battle.Board.At(BoardState.Index(p.row, p.column));
            Require(unit != null && unit.OwnerId == p.ownerId && unit.Definition.CardId == p.card.CardId, "initial placement mismatch");
        }
        manager.NextTurn();
        Require(battle.TurnNumber == 2 && battle.CurrentPlayer == 1 - player, "NextTurn failed");
        seed = battle.DeckSeed;
        var active = battle.Player(battle.CurrentPlayer);
        handIds = active.Hand.Select(card => card.Id).ToArray();
        deckCount = active.DeckCount;
        Debug.Log($"CombatSessionChecks {Label} start PASS, new match, turn 1 -> 2, " + Loaded);
        Set(Phase.Switching, 5);
        Require(t.SwitchMap(), "map change rejected");
        Require(t.IsBusy && !t.ReloadUI() && !t.SwitchMap(), "parallel transition accepted during map load");
    }

    private static void CheckContinuity(TransitionManager t)
    {
        Validate(t, NextMap);
        var active = battle.Player(battle.CurrentPlayer);
        Require(battle.DeckSeed == seed && active.Hand.Select(card => card.Id).SequenceEqual(handIds) &&
            active.DeckCount == deckCount && active.TurnsTaken == 1, "scene transition redrew or reshuffled cards");
        Require(t == persistent && t.Combat == manager && ReferenceEquals(t.Combat.Battle, battle) &&
            battle.TurnNumber == 2 && battle.CurrentPlayer == 1 - player, "manager or turn changed during transition");
    }

    private static void Switched(TransitionManager t)
    {
        CheckContinuity(t);
        Require(t.UI == ui && t.Current != map && t.Current.View != view && !map, "map reload leaked old objects or replaced UI");
        map = t.Current;
        view = map.View;
        Debug.Log($"CombatSessionChecks {Label} map PASS, turn 2 retained, " + Loaded);
        Set(Phase.Reloading, 5);
        Require(t.ReloadUI(), "UI reload rejected");
        Require(t.IsBusy && !t.SwitchMap() && !t.ReloadUI(), "parallel transition accepted during UI load");
    }

    private static void Reloaded(TransitionManager t)
    {
        CheckContinuity(t);
        Require(!ui && t.UI != ui && t.Current == map && t.Current.View == view, "UI reload leaked old UI or changed map");
        Single<CombatHud>(GameScenes.UI).endTurn.button.onClick.Invoke();
        Require(battle.TurnNumber == 3 && battle.CurrentPlayer == player && battle.Player(player).TurnsTaken == 2,
            "reloaded UI callback ran zero or multiple times");
        previous = battle;
        Debug.Log($"CombatSessionChecks {Label} UI PASS, battle retained, one button callback turn 2 -> 3");
        Set(Phase.Leaving);
        EditorApplication.ExitPlaymode();
    }

    private static void Restored()
    {
        Require(editState == EditState, "editor scene setup not restored\nexpected " + editState + "\nactual   " + EditState);
        Require(Object.FindObjectsByType<UnitView>(FindObjectsInactive.Include).Length == 0, "editor retained runtime views");
        Debug.Log($"CombatSessionChecks {Label} edit PASS, " + Loaded);
        if (pass++ == 0)
        {
            Set(Phase.Enter);
            return;
        }
        pass = 0;
        if (++index < Starts.Length)
        {
            Set(Phase.Prepare);
            return;
        }
        Stop();
        Debug.Log($"CombatSessionChecks PASS {Starts.Length} starts x 2 sessions; 12 map switches, 12 UI reloads, 12 edit state restores");
        EditorApplication.Exit(0);
    }

    private static void Stop()
    {
        Application.logMessageReceived -= Capture;
        EditorApplication.update -= Step;
        EditorApplication.playModeStateChanged -= Mode;
    }

    private static void Step()
    {
        try
        {
            if (loggedError != null) throw new InvalidOperationException("Unity error: " + loggedError);
            if (EditorApplication.timeSinceStartup > deadline)
            {
                var t = TransitionManager.Instance;
                throw new TimeoutException(t ? "TransitionManager " + t.Status + " busy=" + t.IsBusy : "no TransitionManager");
            }
            if (delay-- > 0 || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            switch (phase)
            {
                case Phase.Prepare: Prepare(); break;
                case Phase.Enter:
                    if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                    Debug.Log($"CombatSessionChecks {Label} entering " + Loaded);
                    Set(Phase.Starting, 8);
                    EditorApplication.EnterPlaymode();
                    break;
                case Phase.Starting:
                case Phase.Switching:
                case Phase.Reloading:
                    if (!Application.isPlaying || !EditorApplication.isPlaying) return;
                    var t = TransitionManager.Instance;
                    if (!Ready(t)) return;
                    if (phase == Phase.Starting) Started(t);
                    else if (phase == Phase.Switching) Switched(t);
                    else Reloaded(t);
                    break;
                case Phase.Restored: Restored(); break;
            }
        }
        catch (Exception error)
        {
            Stop();
            Debug.LogError($"CombatSessionChecks FAIL {Label} {phase}, {Loaded}\n{error}");
            EditorApplication.Exit(1);
        }
    }
}
