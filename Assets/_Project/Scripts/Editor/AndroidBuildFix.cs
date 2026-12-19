using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Android build settings for this game:
// - Vulkan first, OpenGL ES 3.1+ as the backup. The bought foliage shaders (Toby Foliage Engine) are made for shader
//   target 4.5: OpenGL ES 3.0 cannot run them ("set your shader target to 3.5"), ES 3.1 can, so "Use OpenGL ES 3.0 shaders" is off.
//   Without a backup, a phone whose Vulkan Unity refuses shows "Unable to initialize the Unity Engine Graphics API".
// - Google Pixel 6 / 6 Pro / 6a (Mali-G78) are always allowed to use Vulkan (Unity's own filter can block them).
// - No light cookies on the Mobile render asset: no light in the game uses one, and the extra texture pushed the cliff
//   shader over the 16 texture-sampler limit on Vulkan ("maximum ps_5_0 sampler register index (16) exceeded").
public static class AndroidBuildFix
{
    [MenuItem("Tools/NoMansLand/Mobile/Fix Android Build Settings")]
    public static void Fix()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        // Unity 6.6: the Player Settings toggle "Use OpenGL ES 3.0 shaders" is stored as the inverse of openGLRequireES31
        // (the C# property is a no-op now): set the stored value so ES 3.1 shaders are compiled
        var ps = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
        var es31 = ps.FindProperty("openGLRequireES31");
        string es30Was = es31 != null ? "use ES3.0 shaders was " + !es31.boolValue : "not found";
        if (es31 != null) { es31.boolValue = true; ps.ApplyModifiedPropertiesWithoutUndo(); es30Was += ", now " + !es31.boolValue; }

        PlayerSettings.Android.androidVulkanAllowFilterList = new[]
        {
            // plain ECMAScript regex only: the player matches these with C++ std::regex, which has no "(?i)" and
            // crashes the app at start on a bad pattern ("regex_error was thrown in -fno-exceptions mode")
            new AndroidDeviceFilterData { brandName = ".*[Gg]oogle.*", productName = ".*(oriole|raven|bluejay).*" },   // Pixel 6, 6 Pro, 6a (also *_beta)
        };

        // a shooter: landscape only (either way round), never portrait
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        var rp = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/Mobile_RPAsset.asset");
        if (rp != null)
        {
            var so = new SerializedObject(rp);
            var p = so.FindProperty("m_SupportsLightCookies");
            if (p != null) { p.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(rp);
        }
        AssetDatabase.SaveAssets();

        var allow = PlayerSettings.Android.androidVulkanAllowFilterList;
        Debug.Log("[AndroidFix] auto " + PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android)
            + ", APIs " + string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))
            + ", ES3.0 shaders: " + es30Was
            + ", vulkan allow " + (allow != null ? allow.Length : 0) + " (" + (allow != null && allow.Length > 0 ? allow[0].brandName + " / " + allow[0].productName : "") + ")"
            + ", orientation " + PlayerSettings.defaultInterfaceOrientation + " portrait " + PlayerSettings.allowedAutorotateToPortrait
            + ", mobile light cookies " + (rp != null ? new SerializedObject(rp).FindProperty("m_SupportsLightCookies").boolValue.ToString() : "asset missing"));
    }

    // Builds the phone .apk to the usual folder (same as the Build window), logging the result.
    [MenuItem("Tools/NoMansLand/Mobile/Build APK For Phone Test")]
    public static void BuildApk()
    {
        MobileTools.Settings();     // package, IL2CPP ARM64, ASTC ...
        Fix();
        var scenes = new System.Collections.Generic.List<string>();
        foreach (var s in EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../Data/Builds/No Man's Land (.apk)/No man's Land.apk"));
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes.ToArray(), locationPathName = path, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None,
        });
        Debug.Log("[AndroidBuild] " + r.summary.result + " in " + r.summary.totalTime.TotalSeconds.ToString("0") + " s, errors " + r.summary.totalErrors + ", size " + (r.summary.totalSize / 1048576) + " MB -> " + path);
    }
}
