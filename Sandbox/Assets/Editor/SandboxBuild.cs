using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Command-line entry points: import TextMeshPro's resources once, then build the sandbox player.</summary>
public static class SandboxBuild
{
    public static void ImportTmp()
    {
        if (Directory.Exists("Assets/TextMesh Pro")) return;
        var package = Directory.GetFiles("Library/PackageCache", "TMP Essential Resources.unitypackage", SearchOption.AllDirectories).FirstOrDefault();
        if (package == null) { Debug.LogError("TMP Essential Resources package not found."); EditorApplication.Exit(1); return; }
        // The import is queued, not immediate: run this method WITHOUT -quit and exit from the callbacks.
        AssetDatabase.importPackageCompleted += _ => { AssetDatabase.Refresh(); EditorApplication.Exit(0); };
        AssetDatabase.importPackageFailed += (_, error) => { Debug.LogError("TMP import failed: " + error); EditorApplication.Exit(1); };
        AssetDatabase.importPackageCancelled += _ => EditorApplication.Exit(1);
        AssetDatabase.ImportPackage(package, false);
    }

    public static void Build()
    {
        var scene = "Assets/Sandbox.unity";
        if (!File.Exists(scene))
        {
            var created = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(created, scene);
        }
        PlayerSettings.productName = "AetherSandbox";
        PlayerSettings.companyName = "AETHER";
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { scene },
            locationPathName = "Build/AetherSandbox.x86_64",
            target = BuildTarget.StandaloneLinux64,
            options = BuildOptions.None,
        });
        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("Sandbox build failed: " + report.summary.result);
            EditorApplication.Exit(1);
        }
    }
}
