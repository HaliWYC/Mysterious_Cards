using System.Collections.Generic;
using Mysterious_Cards.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// 在 Inspector 拖入场景，运行时只读路径，避免引入 UnityEditor 依赖。
[CustomPropertyDrawer(typeof(CombatMapAttribute))]
internal class CombatMapDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var path = property.stringValue;
        var scene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        if (!scene && !string.IsNullOrEmpty(path))
            label = new GUIContent("丢失 " + System.IO.Path.GetFileNameWithoutExtension(path), path);

        EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        var next = EditorGUI.ObjectField(position, label, scene, typeof(SceneAsset), false);
        if (EditorGUI.EndChangeCheck())
            property.stringValue = next ? AssetDatabase.GetAssetPath(next) : string.Empty;
        EditorGUI.EndProperty();
    }
}

public static class SceneWorkspace
{
    private const string Menu = "Mysterious Cards/Scenes/";
    private const string OpenMenu = Menu + "Open Debug Workspace";

    [MenuItem(OpenMenu, true)]
    private static bool CanOpen() => !EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode &&
        !EditorApplication.isCompiling && !BuildPipeline.isBuildingPlayer && PrefabStageUtility.GetCurrentPrefabStage() == null;

    // 只在主动调用菜单时补齐场景，不关闭、重载或保存已打开的场景。
    [MenuItem(OpenMenu, false, 1)]
    public static void OpenDebugWorkspace()
    {
        if (!CanOpen())
            return;

        var maps = Object.FindObjectsByType<CombatScene>(FindObjectsInactive.Include);
        if (maps.Length > 1)
        {
            Debug.LogWarning("已同时加载多张战斗地图。请只保留本次调试使用的地图。");
            return;
        }

        var paths = new[] { GameScenes.Boot, GameScenes.Persistent, GameScenes.UI,
            maps.Length == 1 ? maps[0].gameObject.scene.path : GameScenes.Combat };
        foreach (var path in paths)
        {
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
            {
                Debug.LogError($"调试工作区缺少场景 {path}");
                return;
            }
        }

        foreach (var path in paths)
        {
            if (!GameScenes.Loaded(path))
                EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }
        SceneManager.SetActiveScene(SceneManager.GetSceneByPath(GameScenes.Boot));
    }

    private static T Find<T>(string path) where T : Component =>
        GameScenes.Find<T>(SceneManager.GetSceneByPath(path));

    internal static void Select(Component component)
    {
        if (!component)
        {
            Debug.LogWarning($"找不到对应组件，请检查场景是否已加载。编辑模式可使用 {OpenMenu}。");
            return;
        }

        Selection.activeGameObject = component.gameObject;
        EditorGUIUtility.PingObject(component.gameObject);
    }

    [MenuItem(Menu + "Select Transition Manager", false, 20)]
    private static void SelectTransition() => Select(Find<TransitionManager>(GameScenes.Persistent));

    [MenuItem(Menu + "Select Combat Manager", false, 21)]
    private static void SelectManager() => Select(Find<CombatManager>(GameScenes.Persistent));

    [MenuItem(Menu + "Select UI", false, 22)]
    private static void SelectUI() => Select(Find<CombatUI>(GameScenes.UI));

    [MenuItem(Menu + "Select Combat Setup", false, 24)]
    private static void SelectSetup()
    {
        var scene = CurrentMap();
        if (scene && scene.setup)
        {
            Selection.activeObject = scene.setup;
            EditorGUIUtility.PingObject(scene.setup);
        }
        else
            Debug.LogWarning("请先打开含开局配置的战斗地图。");
    }

    [MenuItem(Menu + "Select Combat Scene", false, 23)]
    private static void SelectCombat() => Select(CurrentMap());

    private static CombatScene CurrentMap()
    {
        var manager = Find<TransitionManager>(GameScenes.Persistent);
        return manager && manager.Current ? manager.Current : Object.FindAnyObjectByType<CombatScene>();
    }
}

internal abstract class BattleInspector : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    protected static void DrawBattle(BattleRules battle)
    {
        if (battle == null)
            return;

        EditorGUILayout.Space();
        string current = battle.CurrentPlayer < 0 ? "未开始" : $"P{battle.CurrentPlayer + 1}";
        EditorGUILayout.LabelField($"回合 {battle.TurnNumber}    {current}    结算 #{battle.ExecutionId}",
            EditorStyles.boldLabel);
        if (battle.HasDecks)
            EditorGUILayout.LabelField("本局洗牌种子", battle.DeckSeed.ToString());
        if (battle.IsFinished)
            EditorGUILayout.HelpBox(battle.WinnerId < 0 ? "对局结束，双方平局。" :
                $"对局结束，P{battle.WinnerId + 1} 获胜。", MessageType.Info);
        for (int id = 0; id < 2; id++)
        {
            var player = battle.Player(id);
            EditorGUILayout.LabelField($"P{id + 1}    第 {player.TurnsTaken} 次行动回合    金镑 {player.Gold}/{player.MaxGold}    灵性 {player.Spirituality}/{player.MaxSpirituality}");
            if (battle.HasDecks)
                EditorGUILayout.LabelField($"手牌 {player.Hand.Count}/{player.HandLimit}    牌库 {player.DeckCount}    弃牌 {player.DiscardCount}    疲劳 {player.Fatigue}");
            var hero = battle.Hero(id);
            if (hero == null)
                continue;

            int cell = battle.Board.Position(hero);
            string location = hero.IsDead ? "死亡" : BoardState.Contains(cell)
                ? $"({cell / BoardState.Columns}, {cell % BoardState.Columns})" : "场外";
            if (hero.IsOffBoard)
            {
                int origin = hero.ReturnCell;
                location = origin < 0 ? "场外 · 首次进场待选" :
                    $"场外 · 返场 ({origin / BoardState.Columns}, {origin % BoardState.Columns})" + (battle.Board.At(origin) == null ? "" : " 已占用");
            }
            EditorGUILayout.LabelField($"英雄 #{hero.Id}    {location}");
            EditorGUILayout.LabelField($"生命 {hero.CurrentHealth}/{hero.MaxHealth}    攻 {hero.Attack}    甲 {hero.CurrentArmor}");
            if (hero.IsOffBoard)
            {
                if (hero.IsStealthed)
                    EditorGUILayout.LabelField("隐匿", hero.StealthTurns < 0 ? "永久" : $"剩余 {hero.StealthTurns} 回合");
                foreach (var status in hero.Statuses)
                {
                    string duration = status.RemainingTurns == 0 ? "持续" : $"剩余 {status.RemainingTurns} 回合";
                    EditorGUILayout.LabelField(status.Effect.StatusId, $"来源 #{status.SourceId}   {duration}");
                }
            }
        }
    }
}

[CustomEditor(typeof(TransitionManager))]
internal class TransitionManagerInspector : BattleInspector
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("场景加载状态", EditorStyles.boldLabel);
        var active = SceneManager.GetActiveScene();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            EditorGUILayout.LabelField(scene.name, scene == active ? "当前活动" : scene.isLoaded ? "已加载" : "未加载");
        }

        if (!Application.isPlaying)
            return;

        var manager = (TransitionManager)target;
        if (!string.IsNullOrEmpty(manager.Status))
            EditorGUILayout.HelpBox(manager.Status, MessageType.Info);
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField("对局管理", manager.Combat, typeof(CombatManager), true);
            EditorGUILayout.ObjectField("界面", manager.UI, typeof(CombatUI), true);
            EditorGUILayout.ObjectField("战斗场景", manager.Current, typeof(CombatScene), true);
        }
        if (manager.Current)
            EditorGUILayout.LabelField("当前地图", manager.Current.mapKey);
        using (new EditorGUI.DisabledScope(manager.IsBusy || !manager.Current || !manager.Combat))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("切换地图"))
                manager.SwitchMap();
            if (GUILayout.Button("重载 UI"))
                manager.ReloadUI();
            if (GUILayout.Button("重置测试"))
                manager.Combat.ResetTest();
        }
        if (manager.Combat)
            DrawBattle(manager.Combat.Battle);
    }
}

[CustomEditor(typeof(CombatManager))]
internal class CombatManagerInspector : BattleInspector
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        if (Application.isPlaying)
            DrawBattle(((CombatManager)target).Battle);
    }
}

[CustomEditor(typeof(CombatScene))]
internal class CombatSceneInspector : BattleInspector
{
    private readonly List<UnitView> units = new();

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var scene = (CombatScene)target;
        if (!Application.isPlaying || scene.Battle == null || !scene.unitRoot)
            return;

        DrawBattle(scene.Battle);
        EditorGUILayout.LabelField("场上单位（点击定位）", EditorStyles.boldLabel);
        scene.unitRoot.GetComponentsInChildren(false, units);
        foreach (var view in units)
        {
            if (view.State != null && view.State == scene.Battle.Board.At(view.Cell) && GUILayout.Button(view.name))
                SceneWorkspace.Select(view);
        }
    }
}

[CustomEditor(typeof(UnitView))]
internal class UnitViewInspector : BattleInspector
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var view = (UnitView)target;
        // 显示对象可被回收复用，不能缓存上一位单位的状态。
        var unit = view.State;
        EditorGUILayout.LabelField("显示池编号", view.Id.ToString());
        if (unit == null)
        {
            EditorGUILayout.LabelField("未绑定单位");
            return;
        }

        string owner = unit.IsNeutralCreature ? "中立生物" : $"P{unit.OwnerId + 1}";
        EditorGUILayout.LabelField($"{owner}    #{unit.Id}    {unit.Card.CardId}", EditorStyles.boldLabel);
        if (unit.SourceHandId != 0)
            EditorGUILayout.LabelField("来源手牌", $"#{unit.SourceHandId}");
        EditorGUILayout.LabelField("格子（行，列）",
            $"{view.Cell}  ({view.Cell / BoardState.Columns}, {view.Cell % BoardState.Columns})");
        EditorGUILayout.LabelField("单位类型", unit.Definition.ActionType.ToString());
        bool innate = unit.Definition.HasKeyword(UnitKeyword.Vigil);
        string vigil = unit.HasKeyword(UnitKeyword.Vigil)
            ? (innate ? "自带" : "战斗中获得") + (unit.IsStealthed ? "（隐匿中暂停）" : "")
            : innate ? "已移除" : "无";
        EditorGUILayout.LabelField("守望", vigil);
        if (unit.HeroSequence is SequenceRank sequence)
            EditorGUILayout.LabelField("英雄序列", ((int)sequence).ToString());
        EditorGUILayout.LabelField("状态", unit.IsDead ? "死亡" : unit.IsSleeping ? "休眠" : "在场");
        EditorGUILayout.LabelField("生命 / 上限", $"{unit.CurrentHealth} / {unit.MaxHealth}");
        EditorGUILayout.LabelField("攻击 / 护甲", $"{unit.Attack} / {unit.CurrentArmor}");
        EditorGUILayout.LabelField("移动 / 能力范围", $"{unit.MovementRange} / {unit.AbilityRange}");
        EditorGUILayout.LabelField("剩余移动", $"{unit.MovesLeft} / {unit.MaxMovesPerTurn}");
        EditorGUILayout.LabelField("剩余攻击", $"{unit.AttacksLeft} / {unit.MaxAttacksPerTurn}");
        if (unit.IsStealthed)
            EditorGUILayout.LabelField("隐匿", unit.StealthTurns < 0 ? "永久" : $"剩余 {unit.StealthTurns} 回合");
        if (unit.Definition.ChargeRules.Count > 0 || unit.Charges > 0)
            EditorGUILayout.LabelField("共鸣", unit.Definition.ChargeLimit > 0
                ? $"{unit.Charges} / {unit.Definition.ChargeLimit}" : unit.Charges.ToString());

        EditorGUILayout.LabelField($"能力 ({unit.Card.Abilities.Count})", EditorStyles.boldLabel);
        foreach (var entry in unit.Card.Abilities)
            EditorGUILayout.LabelField(entry.EntryId, $"{entry.Trigger}   已用 {unit.Uses(entry.EntryId)} 次");

        EditorGUILayout.LabelField($"附加状态 ({unit.Statuses.Count})", EditorStyles.boldLabel);
        foreach (var status in unit.Statuses)
        {
            string duration = status.RemainingTurns == 0 ? "持续" : $"剩余 {status.RemainingTurns} 回合";
            EditorGUILayout.LabelField(status.Effect.StatusId, $"来源 #{status.SourceId}   {duration}");
        }
    }
}
