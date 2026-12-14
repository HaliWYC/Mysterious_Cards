using UnityEngine;
using UnityEngine.SceneManagement;

// Boot 单独打开，或从 UI、Combat 直接 Play，最终都由同一个 Persistent 接管。
public class StartGame : MonoBehaviour
{
    private void Start() => LoadPersistent();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void DirectPlay()
    {
        if (!GameScenes.Loaded(GameScenes.Boot) &&
            (GameScenes.Loaded(GameScenes.UI) || GameScenes.Find<CombatScene>(SceneManager.GetActiveScene())))
            LoadPersistent();
    }

    private static void LoadPersistent()
    {
        if (GameScenes.Loaded(GameScenes.Persistent))
            return;

        if (!Application.CanStreamedLevelBeLoaded(GameScenes.Persistent))
        {
            Debug.LogError("Build Settings 缺少 Persistent 场景。");
            return;
        }

        SceneManager.LoadSceneAsync(GameScenes.Persistent, LoadSceneMode.Additive);
    }
}
