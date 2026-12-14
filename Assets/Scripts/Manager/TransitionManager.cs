using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Persistent 常驻。只按保存的场景句柄卸载，不依赖编辑器当前选中的 Active Scene。
public class TransitionManager : MonoBehaviour
{
    [SerializeField] private CombatManager combat;

    [Header("战斗地图，首项为默认地图，按列表顺序切换")]
    [SerializeField, CombatMap] private string[] maps = { GameScenes.Combat, GameScenes.CombatTest };

    public static TransitionManager Instance { get; private set; }
    public CombatManager Combat => combat;
    public CombatScene Current { get; private set; }
    public CombatUI UI { get; private set; }
    public bool English { get; internal set; }
    public bool IsBusy { get; private set; }
    public string Status { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void NewSession() => Instance = null;

    private void Start()
    {
        if (Instance && Instance != this)
        {
            enabled = false;
            if (Instance.gameObject.scene != gameObject.scene)
                SceneManager.UnloadSceneAsync(gameObject.scene);
            return;
        }

        Instance = this;
        English = false;
        UI = null;
        Current = null;
        if (maps == null || maps.Length == 0)
        {
            Status = "Persistent 尚未配置战斗地图";
            Debug.LogError(Status);
            return;
        }

        // 只打开地图调试时尊重编辑器选择。Boot 单独启动时使用列表首项。
        string active = SceneManager.GetActiveScene().path;
        string path = Array.IndexOf(maps, active) >= 0 ? active : Array.Find(maps, GameScenes.Loaded);
        StartCoroutine(Transition(path ?? maps[0], false));
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public bool SwitchMap()
    {
        if (!Current || IsBusy)
            return false;

        int index = Array.IndexOf(maps, Current.gameObject.scene.path);
        if (maps.Length < 2)
            return false;

        StartCoroutine(Transition(maps[(index + 1) % maps.Length], false));
        return true;
    }

    public bool ReloadUI()
    {
        if (!Current || IsBusy)
            return false;

        StartCoroutine(Transition(Current.gameObject.scene.path, true));
        return true;
    }

    private IEnumerator Transition(string path, bool reloadUI)
    {
        IsBusy = true;
        Status = reloadUI ? "重载 UI" : "加载 " + path;
        if (UI)
            UI.SetInput(false);

        try
        {
            if (!GameScenes.IsMapPath(path) || !CanLoad(GameScenes.UI) || !CanLoad(path))
            {
                Status = "请检查 Build Settings";
                Debug.LogError($"{Status} 中的 UI 和 {path}。");
                yield break;
            }

            if (reloadUI && UI)
            {
                var previousUI = UI.gameObject.scene;
                UI = null;
                yield return SceneManager.UnloadSceneAsync(previousUI);
            }

            if (!GameScenes.Loaded(GameScenes.UI))
                yield return SceneManager.LoadSceneAsync(GameScenes.UI, LoadSceneMode.Additive);
            if (!UI)
                UI = GameScenes.Find<CombatUI>(SceneManager.GetSceneByPath(GameScenes.UI));
            if (!UI || !combat)
            {
                Status = "缺少 CombatUI 或 CombatManager";
                Debug.LogError(Status);
                yield break;
            }

            UI.SetInput(false);
            bool loaded = GameScenes.Loaded(path);
            if (!loaded)
                yield return SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);

            var scene = SceneManager.GetSceneByPath(path);
            var previous = Current;
            if (!TryActivate(scene))
            {
                if (!loaded && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
                yield break;
            }

            UI.Bind(this);
            if (previous && previous != Current)
            {
                var oldMap = previous.gameObject.scene;
                previous.Detach();
                yield return SceneManager.UnloadSceneAsync(oldMap);
            }
            else if (!previous)
            {
                // 处理编辑时同时打开多张地图的情况，其他工作场景保持原样。
                foreach (string candidate in maps)
                {
                    if (candidate == path || !GameScenes.IsMapPath(candidate))
                        continue;

                    var extra = SceneManager.GetSceneByPath(candidate);
                    if (GameScenes.Find<CombatScene>(extra))
                        yield return SceneManager.UnloadSceneAsync(extra);
                }
            }

            if (GameScenes.Loaded(GameScenes.Boot))
                yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(GameScenes.Boot));

            Status = "就绪 · " + scene.name;
        }
        finally
        {
            IsBusy = false;
            if (UI && Current)
                UI.SetInput(true);
        }
    }

    private static bool CanLoad(string path) => GameScenes.Loaded(path) || Application.CanStreamedLevelBeLoaded(path);

    // 新地图先完成校验和绑定。配置有误时仍能用上一张地图继续操作。
    private bool TryActivate(Scene scene)
    {
        try
        {
            var next = GameScenes.Find<CombatScene>(scene);
            if (!next || !next.setup)
                throw new InvalidOperationException($"{scene.path} 缺少 CombatScene 或 setup。");

            if (!Current)
                combat.StartMatch(next);
            else if (Current != next)
                combat.Attach(next);

            SceneManager.SetActiveScene(scene);
            Current = next;
            return true;
        }
        catch (Exception exception)
        {
            Status = exception.Message;
            Debug.LogException(exception);
            return false;
        }
    }
}
