using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RoomReleaseBuild
{
    // 只设置隔离工程的 UI 场景，编辑器常用存档和其他发行版继续使用原有初值。
    private static void PrepareManuscripts()
    {
        if (!File.Exists(Path.Combine(Application.dataPath, "..", "..", ".rooms-cache")))
            throw new BuildFailedException("请在隔离工程中设置试玩存档。");
        var scene = EditorSceneManager.OpenScene(GameScenes.UI);
        var ui = GameScenes.Find<CombatUI>(scene);
        ui.hall.coins = 2000;
        ui.hall.shards = 0;
        ui.hall.dust = 0;
        ui.hall.saveSlot = "Manuscripts.2000.v1";
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new BuildFailedException("无法保存隔离工程的试玩资源配置。");
        Debug.Log($"Playtest {ui.hall.saveSlot} coins={ui.hall.coins} manuscripts={ui.hall.shards} dust={ui.hall.dust}");
    }

    public static void CheckManuscripts()
    {
        PrepareManuscripts();
        DeckStudioChecks.BeginPrayer();
    }

    public static void Run()
    {
        string destination = Environment.GetEnvironmentVariable("MC_OUT_PLAYER");
        BuildTarget target = destination.EndsWith(".app") ? BuildTarget.StandaloneOSX : BuildTarget.StandaloneWindows64;
        if (EditorUserBuildSettings.activeBuildTarget != target ||
            !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            throw new BuildFailedException("Platform module unavailable.");
        if (Environment.GetEnvironmentVariable("MC_HOST_LABEL") == "Manuscripts") PrepareManuscripts();
        CombatSceneChecks.Check();
        ExportRoomConfig.Export();
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length != 5 || scenes[0] != "Assets/Scenes/Boot.unity")
            throw new BuildFailedException("Unexpected enabled scenes.");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        if (target == BuildTarget.StandaloneOSX)
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.x64ARM64;
        var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone);
        if (defines.Split(';').Any(d => d == "COMBAT_CHECKS" || d == "ROOM_CHECKS"))
            throw new BuildFailedException("Test flags are not for distribution.");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes, target = target, locationPathName = destination,
            options = BuildOptions.CompressWithLz4HC
        });
        var summary = report.summary;
        Debug.Log($"Playtest {summary.result} {summary.platform} {summary.options} {summary.totalSize} bytes, {summary.totalErrors} errors, {summary.totalWarnings} warnings");
        if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0 || summary.platform != target)
            throw new BuildFailedException("Playtest build failed.");
    }
}
