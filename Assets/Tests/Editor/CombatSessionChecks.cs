using System;
using System.Linq;
using Mysterious_Cards.Cards;
using Mysterious_Cards.Combat;
using Mysterious_Cards.Effects;
using Newtonsoft.Json;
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
    private enum Phase { Prepare, Enter, Starting, TurnChanged, Switching, Reloading, Leaving, Restored }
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
    private static int changedFrame;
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
        var hall = t.UI.hall;
        Require(hall != null && hall.background && hall.modes && hall.icons, "lobby illustrations missing");
        Require(Single<EventSystem>(GameScenes.UI) == EventSystem.current &&
            Single<InputSystemUIInputModule>(GameScenes.UI).isActiveAndEnabled, "UI input is not current");
        var hud = Single<CombatHud>(GameScenes.UI);
        var current = t.Current;
        bool canEnd = current.Battle.OpeningPlayer < 0 && !current.Battle.HasPendingScry && !current.Battle.IsFinished;
        Require(hud.endTurn.button.interactable == canEnd && !string.IsNullOrWhiteSpace(hud.turn.text),
            $"end-turn button should be {(canEnd ? "enabled" : "disabled")} on turn {current.Battle.TurnNumber}");
        Require(ReferenceEquals(t.Combat.Battle, current.Battle) && t.Combat.View == current.View, "combat/model/view detached");
        int viewer = current.Battle.CurrentPlayer;
        var camera = Single<Camera>(GameScenes.Persistent);
        Require(!camera.orthographic && Vector3.Angle(camera.transform.forward,
                new Vector3(0, -1, viewer == 1 ? 1 : -1)) < 0.1f &&
            current.View.PlayerCenter(viewer, 3).y > current.View.PlayerCenter(1 - viewer, 3).y,
            $"P{viewer + 1} should see its own hero below the board after loading {expected}");
        Require(current.boardRoot.childCount == 1 && current.unitRoot.childCount == 4, "runtime board groups missing or duplicated");
        var board = current.Battle.Board;
        for (int id = 0; id < 2; id++)
        {
            var hero = current.Battle.Hero(id);
            var panel = hud.players[id];
            var pool = current.Battle.Player(id);
            Require(panel.playerName.text == t.UI.Text(id == viewer ? "test.ownTag" : "test.enemyTag"),
                "Hero badge should follow the local viewpoint after a turn or scene change");
            Require(panel.gold.text.EndsWith($"{pool.Gold}/{pool.MaxGold}") &&
                panel.spirit.text.EndsWith($"{pool.Spirituality}/{pool.MaxSpirituality}") &&
                !string.IsNullOrWhiteSpace(panel.heroLabel.text), $"P{id + 1} stale resource HUD after transition");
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
        int first = map.setup.randomFirstPlayer ? battle.DeckSeed & 1 : map.setup.firstPlayer;
        Require(!ReferenceEquals(previous, battle) && battle.TurnNumber == 1 && player == first &&
            battle.OpeningPlayer == 1 - player,
            "battle state persisted across Play sessions");
        foreach (var p in map.setup.OpeningUnits)
        {
            var unit = battle.Board.At(BoardState.Index(p.row, p.column));
            Require(unit != null && unit.OwnerId == p.ownerId && unit.Definition.CardId == p.card.CardId, "initial placement mismatch");
        }
        manager.NextTurn();
        Require(battle.TurnNumber == 1 && battle.OpeningPlayer == 1 - player, "cannot end turn during opening");
        Require(battle.ChooseOpening(1 - player, "readHand") && battle.ChooseOpening(player, "dream") &&
            battle.OpeningPlayer < 0, "could not finish opening selection");
        manager.NextTurn();
        Require(battle.TurnNumber == 2 && battle.CurrentPlayer == 1 - player, "NextTurn failed");
        seed = battle.DeckSeed;
        var active = battle.Player(battle.CurrentPlayer);
        handIds = active.Hand.Select(card => card.Id).ToArray();
        deckCount = active.DeckCount;
        changedFrame = Time.frameCount;
        Set(Phase.TurnChanged);
    }

    private static void TurnChanged(TransitionManager t)
    {
        // 等待 LateUpdate 更新按钮状态，避免切图后的重新绑定掩盖过期界面。
        if (Time.frameCount <= changedFrame + 1) return;
        Validate(t, InitialMap);
        Debug.Log($"CombatSessionChecks {Label} start PASS, new match, P{player + 1} first, turn 1 -> 2, " + Loaded);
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

    // 只改内存副本。即使在 Inspector 中重新分配了守望，这份固定局面也能测试两种效果。
    private static CardDefinition[] KeywordFrameCards()
    {
        var vigil = AssetDatabase.LoadAssetAtPath<UnitKeywordData_SO>("Assets/GameData/Keywords/守望.asset");
        Require(vigil && vigil.Build() == UnitKeyword.Vigil, "missing Vigil keyword");
        var copies = map.setup.cards.Where(c => c.CardId is "guard" or "adept" or "ward" or "mend")
            .Select(c => Object.Instantiate(c)).ToArray();
        try
        {
            foreach (var card in copies)
            {
                using var serialized = new SerializedObject(card);
                if (card is UnitCardData_SO)
                {
                    var list = serialized.FindProperty("keywords");
                    list.ClearArray();
                    if (card.CardId == "guard")
                    {
                        list.arraySize = 1;
                        list.GetArrayElementAtIndex(0).objectReferenceValue = vigil;
                    }
                }
                else
                {
                    string op = card.CardId == "ward" ? "赋予" : "移除";
                    var asset = AssetDatabase.LoadAssetAtPath<KeywordEffectData_SO>($"Assets/GameData/Effects/{op}守望.asset");
                    Require(asset && asset.Keyword == vigil, $"missing {op}守望");
                    serialized.FindProperty("cardAbilities.Array.data[0].effects.Array.data[0].effect").objectReferenceValue = asset;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            var definitions = DefinitionBuilder.Build(copies);
            // 和房间导出使用相同的字段映射，确认关键词与作用目标都经过序列化。
            var json = JsonConvert.SerializeObject(definitions.Values);
            return JsonConvert.DeserializeObject<GameConfig.Card[]>(json).Select(c => c.Build()).ToArray();
        }
        finally
        {
            foreach (var copy in copies) Object.DestroyImmediate(copy);
        }
    }

    // 正常开局只有场外英雄。用实装卡表检查双方视角下的守望、行动图标和攻击预览。
    private static void CheckCardFrames()
    {
        // 仅在这份视图样本中复用灰山羊立绘，验证无主生物换边时仍使用独立的中立牌框。
        var creature = new Mysterious_Cards.Cards.UnitDefinition(AdvancementRecipe.GoatCardId,
            5, 0, 0, 0, 0, 0, 0, Array.Empty<Mysterious_Cards.Ability.AbilityDefinition>());
        var sample = new BattleRules(KeywordFrameCards().Append(creature));
        var neutral = sample.SpawnNeutral(creature.CardId, BoardState.Index(3, 5));
        Color? neutralTint = null;
        for (int side = 0; side < 2; side++)
        {
            int row = 2 + side * 2;
            sample.Spawn("adept", side, BoardState.Index(row, 3));
            sample.Spawn("guard", side, BoardState.Index(row, 2));
        }
        try
        {
            for (int viewer = 0; viewer < 2; viewer++)
            {
                Require(sample.BeginTurn(viewer, viewer + 1), "frame test turn failed");
                int ownRow = 2 + viewer * 2, otherRow = 6 - ownRow;
                var caster = sample.Board.At(BoardState.Index(ownRow, 3));
                var target = sample.Board.At(BoardState.Index(otherRow, 3));
                int guardCell = BoardState.Index(otherRow, 2), step = BoardState.Index(3, 3);
                var guard = sample.Board.At(guardCell);
                var blocked = sample.Preview(BattleAction.Approach(viewer, caster.Id, target.Id, step));
                Require(guard.TauntActive && blocked.Reason == FailureReason.Taunted && blocked.BlockerCell == guardCell &&
                    sample.Preview(BattleAction.Approach(viewer, caster.Id, guard.Id, step)).Success &&
                    sample.Preview(BattleAction.Activate(viewer, caster.Id, "mark", target.Id)).Success,
                    "guard should prevent basic attacks on an adjacent ally only");
                Require(sample.Preview(BattleAction.Move(viewer, caster.Id, step)).Success &&
                    sample.Preview(BattleAction.Move(viewer, caster.Id, step, BoardState.Index(3, 4))).Reason == FailureReason.OutOfRange,
                    "adept should be able to move one step only");
                map.Bind(sample);
                Canvas.ForceUpdateCanvases();
                var units = map.unitRoot.GetComponentsInChildren<UnitView>();
                var friendly = ReadFrame(units.Single(u => u.State == caster));
                var enemy = ReadFrame(units.Single(u => u.State == target));
                var protector = ReadFrame(units.Single(u => u.State == guard), checkPortrait: true);
                var ownGuard = ReadFrame(units.Single(u => u.Cell == BoardState.Index(ownRow, 2)));
                var neutralView = units.Single(u => u.State == neutral);
                var frame = ReadFrame(neutralView);
                Require(neutralView.transform.parent.name == "Neutral" && frame.tint != friendly.tint &&
                    frame.tint != enemy.tint && (!neutralTint.HasValue || neutralTint.Value == frame.tint),
                    $"P{viewer + 1} neutral unit should have a separate group and stable tint");
                neutralTint = frame.tint;
                Require(ownGuard.tint == friendly.tint && protector.tint == enemy.tint && protector.vertices > enemy.vertices,
                    $"P{viewer + 1} missing Vigil castle badge or team color");
                Require(friendly.tint != enemy.tint && friendly.vertices > enemy.vertices,
                    $"P{viewer + 1} missing team distinction or action icons");
                foreach (var spell in new[] { "ward", "mend" })
                {
                    var play = BattleAction.Play(viewer, spell);
                    play.Targets = new[] { caster.Id };
                    bool granted = spell == "ward";
                    Require(sample.Execute(play).Success && caster.TauntActive == granted &&
                        !caster.Definition.HasKeyword(UnitKeyword.Vigil) && !target.TauntActive,
                        "keyword effect should only change the targeted copy");
                    map.Bind(sample);
                    Canvas.ForceUpdateCanvases();
                    ReadFrame(map.unitRoot.GetComponentsInChildren<UnitView>().Single(u => u.State == caster));
                }
            }
        }
        finally
        {
            map.Bind(battle);
        }

        static (Color tint, int vertices) ReadFrame(UnitView unit, bool checkPortrait = false)
        {
            var team = unit.transform.Find("Card Surface/Team");
            var renderer = team ? team.GetComponent<CanvasRenderer>() : null;
            var mesh = renderer ? renderer.GetMesh() : null;
            Require(renderer && renderer.materialCount > 0 && !renderer.cull && mesh && mesh.vertexCount > 0,
                $"missing rendered card frame at cell {unit.Cell}");
            var rect = ((RectTransform)team).rect;
            var points = mesh.vertices;
            var badge = points.Where(p => p.y > rect.yMax).ToArray();
            const float halfHeight = 13, halfWidth = 18, baseHalfWidth = 15, epsilon = .01f;
            Require((badge.Length > 0) == unit.State.TauntActive, $"unexpected Vigil badge at cell {unit.Cell}");
            if (unit.State.TauntActive)
            {
                float top = rect.yMax + halfHeight, bottom = rect.yMax - halfHeight;
                Require(badge.All(p => Mathf.Abs(p.x - rect.center.x) <= halfWidth + epsilon) &&
                    Mathf.Abs(badge.Max(p => p.y) - top) < epsilon &&
                    points.Any(p => Mathf.Abs(p.y - bottom) < epsilon && Mathf.Abs(p.x - rect.center.x) <= baseHalfWidth + epsilon),
                    $"Vigil badge should straddle the top edge at cell {unit.Cell}");
            }
            if (checkPortrait)
            {
                // 敌方守卫没有行动图标。只允许堡垒底座从顶边中央伸入立绘。
                var indices = mesh.triangles;
                const float rim = 7.01f;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    var a = points[indices[i]];
                    var b = points[indices[i + 1]];
                    var c = points[indices[i + 2]];
                    var min = Vector3.Min(a, Vector3.Min(b, c));
                    var max = Vector3.Max(a, Vector3.Max(b, c));
                    bool castleBase = min.y >= rect.yMax - halfHeight - epsilon &&
                        min.x >= rect.center.x - baseHalfWidth - epsilon && max.x <= rect.center.x + baseHalfWidth + epsilon;
                    Require(castleBase || max.x <= rect.xMin + rim || min.x >= rect.xMax - rim ||
                        max.y <= rect.yMin + rim || min.y >= rect.yMax - rim,
                        "Vigil badge extends beyond the top center of the portrait");
                }
            }
            return (team.GetComponent<UnityEngine.UI.Graphic>().color, mesh.vertexCount);
        }
    }

    private static void Reloaded(TransitionManager t)
    {
        CheckContinuity(t);
        Require(!ui && t.UI != ui && t.Current == map && t.Current.View == view, "UI reload leaked old UI or changed map");
        Single<CombatHud>(GameScenes.UI).endTurn.button.onClick.Invoke();
        Require(battle.TurnNumber == 3 && battle.CurrentPlayer == player && battle.Player(player).TurnsTaken == 2,
            "reloaded UI callback ran zero or multiple times");
        CheckCardFrames();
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
        Debug.Log($"CombatSessionChecks PASS {Starts.Length} starts x 2 sessions; 12 map switches, 12 UI reloads, 12 frame checks for both players, 12 edit state restores");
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
                case Phase.TurnChanged:
                case Phase.Switching:
                case Phase.Reloading:
                    if (!Application.isPlaying || !EditorApplication.isPlaying) return;
                    var t = TransitionManager.Instance;
                    if (!Ready(t)) return;
                    if (phase == Phase.Starting) Started(t);
                    else if (phase == Phase.TurnChanged) TurnChanged(t);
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
