using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

// Tools > NoMansLand > Build:
//   "Use DirectX 11 (stable)"     Windows renders with D3D11 first (D3D12 fallback); the editor picks it up after a restart.
//   "Build Windows Player (exe)"  builds every enabled scene to Builds/Windows/NoMansLand.exe and writes Logs/build_report.txt.
public static class MansLandBuild
{
    const string Out = "Builds/Windows/NoMansLand.exe";

    [MenuItem("Tools/NoMansLand/Build/Use DirectX 11 (stable)")]
    public static void UseDx11()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
        AssetDatabase.SaveAssets();
        Debug.Log("[MansLand] Windows graphics APIs: D3D11, D3D12 (editor uses it after a restart).");
    }

    [MenuItem("Tools/NoMansLand/Build/Restart Editor")]
    public static void RestartEditor() => EditorApplication.OpenProject(Directory.GetCurrentDirectory());

    [MenuItem("Tools/NoMansLand/Build/Build Windows Player (exe)")]
    public static void BuildWindows()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(Out));
        var opts = new BuildPlayerOptions
        {
            scenes = scenes, locationPathName = Out, target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone, options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        var sb = new StringBuilder();
        sb.AppendLine($"result {report.summary.result}  errors {report.summary.totalErrors}  warnings {report.summary.totalWarnings}  " +
                      $"size {report.summary.totalSize / (1024 * 1024)} MB  time {report.summary.totalTime}");
        sb.AppendLine("scenes: " + string.Join(", ", scenes));
        foreach (var step in report.steps)
            foreach (var m in step.messages)
                if (m.type == LogType.Error || m.type == LogType.Exception) sb.AppendLine($"[{step.name}] {m.type}: {m.content}");
        File.WriteAllText(Path.Combine("Logs", "build_report.txt"), sb.ToString());
        Debug.Log("[MansLand] Build " + report.summary.result + " -> " + Path.GetFullPath(Out));
    }
}
