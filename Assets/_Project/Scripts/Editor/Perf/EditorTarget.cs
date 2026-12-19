using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// Which platform the editor imports assets for. On "Android" the textures are in the phone format (ASTC), which a PC
// graphics card cannot read: the editor then keeps big uncompressed copies (the map in Play mode reached ~24 GB and
// Unity closed). On "Windows" the textures are in the PC format. Players are not affected either way; only the editor.
// Switch back to Android before building the APK (Unity keeps both imports, so that switch is quicker).
public static class EditorTarget
{
    [MenuItem("Tools/NoMansLand/Perf/Editor Target: Windows (less memory)")]
    static void ToWindows() => Switch(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);

    [MenuItem("Tools/NoMansLand/Perf/Editor Target: Android (for APK builds)")]
    static void ToAndroid() => Switch(BuildTargetGroup.Android, BuildTarget.Android);

    static void Switch(BuildTargetGroup group, BuildTarget target)
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[Target] stop Play mode first"); return; }
        if (EditorUserBuildSettings.activeBuildTarget == target) { Debug.Log("[Target] end, already " + target); return; }
        Debug.Log("[Target] switching from " + EditorUserBuildSettings.activeBuildTarget + " to " + target + " (re-import)");
        double t0 = EditorApplication.timeSinceStartup;
        bool ok = EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
        Debug.Log("[Target] end, " + (ok ? "now " : "FAILED, still ") + EditorUserBuildSettings.activeBuildTarget + " after "
                  + (EditorApplication.timeSinceStartup - t0).ToString("0") + " s");
    }
}
