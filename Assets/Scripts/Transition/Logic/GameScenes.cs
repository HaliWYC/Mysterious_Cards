using UnityEngine;
using UnityEngine.SceneManagement;

// 路径与 Build Settings 对应。不会把当前激活的任意场景当成战斗场景。
public static class GameScenes
{
    public const string Boot = "Assets/Scenes/Boot.unity";
    public const string Persistent = "Assets/Scenes/Persistent.unity";
    public const string UI = "Assets/Scenes/UI.unity";
    public const string Combat = "Assets/Scenes/Combat.unity";
    public const string CombatTest = "Assets/Scenes/CombatTest.unity";

    public static bool IsMapPath(string path) => !string.IsNullOrWhiteSpace(path) &&
        path != Boot && path != Persistent && path != UI;

    public static bool Loaded(string path) => !string.IsNullOrEmpty(path) && SceneManager.GetSceneByPath(path).isLoaded;

    public static T Find<T>(Scene scene) where T : Component
    {
        if (scene.isLoaded)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var component = root.GetComponentInChildren<T>(true);
                if (component)
                    return component;
            }
        }

        return null;
    }
}

public sealed class CombatMapAttribute : PropertyAttribute { }
