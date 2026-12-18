using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

// Tools > NoMansLand > Mobile
//   Simulate Phone        play in the editor as on a phone: touch HUD on (the mouse is one finger), phone graphics levels
//   Set Android Settings  package, IL2CPP ARM64, Vulkan + OpenGL ES 3, ASTC textures, landscape only (no switch, no build)
//   Build Android APK     the settings above, then switch to Android (re-imports every texture: long) and build the .apk
// A Windows build never shows the touch HUD: TouchInput is only on when Application.isMobilePlatform.
public static class MobileTools
{
    const string Sim = "Tools/NoMansLand/Mobile/Simulate Phone";
    const string Pref = "NML_SimulatePhone";

    [MenuItem(Sim, false, 1)]
    static void ToggleSimulate()
    {
        bool on = !EditorPrefs.GetBool(Pref, false);
        EditorPrefs.SetBool(Pref, on);
        Debug.Log("[Mobile] simulate phone " + (on ? "ON: the touch HUD shows in play mode, the mouse is one finger" : "OFF"));
    }

    [MenuItem(Sim, true)]
    static bool ToggleSimulateCheck()
    {
        Menu.SetChecked(Sim, EditorPrefs.GetBool(Pref, false));
        return !EditorApplication.isPlaying;
    }

    [MenuItem("Tools/NoMansLand/Mobile/Set Android Settings", false, 20)]
    public static void Settings()
    {
        var t = NamedBuildTarget.Android;
        string company = new string((PlayerSettings.companyName ?? "studio").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (company.Length == 0 || char.IsDigit(company[0])) company = "studio" + company;
        PlayerSettings.SetApplicationIdentifier(t, "com." + company + ".nomansland");
        PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26;            // Android 8.0: Vulkan and good OpenGL ES 3
        PlayerSettings.Android.forceInternetPermission = true;                   // LAN and online rooms
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.Android.renderOutsideSafeArea = true;                     // the HUD keeps to the safe area itself
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        AssetDatabase.SaveAssets();
        Debug.Log("[Mobile] Android settings set: " + PlayerSettings.GetApplicationIdentifier(t) + ", IL2CPP ARM64, Vulkan + GLES3, ASTC, landscape");
    }

    [MenuItem("Tools/NoMansLand/Mobile/Build Android APK", false, 21)]
    static void Build()
    {
        if (!EditorUtility.DisplayDialog("Build Android APK",
                "This switches the project to Android (every texture is re-compressed; it can take a long time) and builds Builds/Android/NoMansLand.apk.\n\nSwitch back to Windows afterwards for the PC build.",
                "Build", "Cancel")) return;
        Settings();
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Android"));
        Directory.CreateDirectory(dir);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes, locationPathName = Path.Combine(dir, "NoMansLand.apk"), target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android,
        });
        Debug.Log("[Mobile] build " + report.summary.result + ", " + (report.summary.totalSize / 1048576f).ToString("0") + " MB, " + report.summary.totalErrors + " errors");
    }
}
