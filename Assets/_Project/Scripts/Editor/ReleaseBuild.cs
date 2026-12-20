using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Release builds into the shared Builds folder (E:/GAME DATA/Data/Builds):
//   "Release EXE"  -> No Man's Land (.exe)/No Man's Land.exe   (Windows target)
//   "Release APK"  -> No Man's Land (.apk)/No man's Land.apk   (switch the editor target to Android first)
// Both set the version from Ui.Version (0.8 -> 0.8.0, Android version code 8) and write Logs/release_<kind>.txt.
public static class ReleaseBuild
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Data/Builds"));

    static void Version()
    {
        PlayerSettings.bundleVersion = Ui.Version + ".0";
        PlayerSettings.Android.bundleVersionCode = Mathf.RoundToInt(float.Parse(Ui.Version, System.Globalization.CultureInfo.InvariantCulture) * 10f);
        AssetDatabase.SaveAssets();
    }

    static string[] Scenes() => EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToArray();

    // run on the editor's next tick, outside the menu / command-file call, with no progress bar left over
    // (a leftover cancelable progress bar made BuildPlayer report "cancelled")
    static void Later(System.Action a)
    {
        EditorUtility.ClearProgressBar();
        EditorApplication.CallbackFunction f = null;
        f = () => { EditorApplication.update -= f; EditorUtility.ClearProgressBar(); a(); };
        EditorApplication.update += f;
    }

    [MenuItem("Tools/NoMansLand/Build/Release EXE")]
    public static void ExeMenu() => Later(Exe);

    [MenuItem("Tools/NoMansLand/Build/Release APK")]
    public static void ApkMenu() => Later(Apk);

    public static void Exe()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) { Done("exe", null, "switch the editor target to Windows first"); return; }
        Version();
        string path = Path.Combine(Root, "No Man's Land (.exe)", "No Man's Land.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        { scenes = Scenes(), locationPathName = path, target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone, options = BuildOptions.None });
        Done("exe", r, path);
    }

    public static void Apk()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) { Done("apk", null, "switch the editor target to Android first"); return; }
        Version();
        MobileTools.Settings();
        AndroidBuildFix.Fix();
        string path = Path.Combine(Root, "No Man's Land (.apk)", "No man's Land.apk");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        { scenes = Scenes(), locationPathName = path, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None });
        Done("apk", r, path);
    }

    static void Done(string kind, BuildReport r, string where)
    {
        var sb = new StringBuilder();
        int errors = r == null ? 1 : r.summary.totalErrors + (r.summary.result == BuildResult.Succeeded ? 0 : 1);
        if (r != null)
        {
            sb.AppendLine($"result {r.summary.result}  errors {r.summary.totalErrors}  warnings {r.summary.totalWarnings}  size {r.summary.totalSize / 1048576} MB  time {r.summary.totalTime.TotalSeconds:0} s");
            sb.AppendLine("version " + PlayerSettings.bundleVersion + " (code " + PlayerSettings.Android.bundleVersionCode + ")");
            sb.AppendLine("scenes: " + string.Join(", ", Scenes()));
            foreach (var step in r.steps)
                foreach (var m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception) sb.AppendLine($"[{step.name}] {m.type}: {m.content}");
        }
        else sb.AppendLine(where);
        File.WriteAllText(Path.Combine("Logs", "release_" + kind + ".txt"), sb.ToString());
        Debug.Log("[UiTest] release " + kind + ": " + sb.ToString().Split('\n')[0] + " -> " + where);
        Debug.Log($"[UiTest] end release {kind}, errors={errors}");
    }
}
