using System.Linq;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Smoke test: Play from Boot, host a LAN match on Man's Land, cycle every sky preset, then stop.
// Every log line lands in Logs/mansland_console.txt; markers "[PlayTest]" bracket the run.
[InitializeOnLoad]
public static class MansLandPlayTest
{
    const string KActive = "MLPT_active", KStart = "MLPT_start", KHosted = "MLPT_hosted", KTod = "MLPT_tod", KErr = "MLPT_err";
    const double HostAfter = 6.0, Duration = 126.0, CycleFrom = 56.0, CycleStep = 2.4;

    static double _nextTod;

    static MansLandPlayTest()
    {
        EditorApplication.update += Tick;
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (!SessionState.GetBool(KActive, false) || !EditorApplication.isPlaying) return;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                SessionState.SetInt(KErr, SessionState.GetInt(KErr, 0) + 1);
        };
    }

    [MenuItem("Tools/NoMansLand/Mans Land/Play Test (host + skies)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) return;
        // save named scenes only: an untitled scratch scene would open a Save dialog and block the run
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var sc = SceneManager.GetSceneAt(i);
            if (sc.isDirty && !string.IsNullOrEmpty(sc.path)) EditorSceneManager.SaveScene(sc);
        }
        string boot = EditorBuildSettings.scenes.Length > 0 ? EditorBuildSettings.scenes[0].path : "Assets/_Project/Scenes/Boot.unity";
        EditorSceneManager.OpenScene(boot);
        SessionState.SetBool(KActive, true);
        SessionState.SetFloat(KStart, (float)EditorApplication.timeSinceStartup);
        SessionState.SetBool(KHosted, false);
        SessionState.SetInt(KTod, 0);
        SessionState.SetInt(KErr, 0);
        Debug.Log("[PlayTest] begin from " + boot);
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        if (!SessionState.GetBool(KActive, false)) return;
        double t = EditorApplication.timeSinceStartup - SessionState.GetFloat(KStart, 0f);
        if (!EditorApplication.isPlaying)
        {
            if (t > 20.0 && !EditorApplication.isPlayingOrWillChangePlaymode) Finish(t);
            return;
        }

        if (!SessionState.GetBool(KHosted, false) && t > HostAfter && NetworkManager.singleton != null)
        {
            SessionState.SetBool(KHosted, true);
            RoomSettings.MapIndex = 0;
            NetworkManager.singleton.onlineScene = RoomSettings.MapScenes[0];
            TransportSelector.EnableKcp(TransportSelector.FreePort(7900), "localhost");
            NetworkManager.singleton.StartHost();
            Debug.Log("[PlayTest] host started -> " + NetworkManager.singleton.onlineScene);
        }

        if (SceneManager.GetActiveScene().name == "Man's Land" && EditorApplication.timeSinceStartup > _nextTod)
        {
            int i = SessionState.GetInt(KTod, 0);
            if (i < TimeOfDayApplier.Presets.Length)
            {
                TimeOfDayApplier.Set(i);
                DoorCheck(i);
                Debug.Log($"[PlayTest] sky {i} {TimeOfDayApplier.Names[i]} ok, lights={Object.FindObjectsByType<Light>().Length}");
                SessionState.SetInt(KTod, i + 1);
            }
            _nextTod = EditorApplication.timeSinceStartup + 2.5;
        }

        AimCheck(t);
        WeaponCycle(t);
        if (t > Duration) Finish(t);
    }

    // Holds aim with a scope, then a red dot, fitted on the first-person gun, so the sight-picture code runs.
    static int _aimStep;
    static void AimCheck(double t)
    {
        if (t < 30.0) { _aimStep = 0; return; }
        var vm = Object.FindObjectsByType<ViewModel>(FindObjectsSortMode.None).FirstOrDefault(v => v.Gun != null);
        var cat = WeaponCatalog.I;
        if (vm == null || cat == null || cat.attachments == null) return;
        int want = t < 42.0 ? 1 : t < 54.0 ? 2 : 3;
        if (want == _aimStep) return;
        _aimStep = want;
        WeaponController.TestHoldAds = want < 3;
        if (want == 3) { Debug.Log("[PlayTest] aim check done"); return; }
        int ret = want == 1 ? 3 : 1;
        var optic = cat.attachments.FirstOrDefault(a => a != null && a.slot == AttachSlot.Optic && a.reticle == ret && a.fits.Contains("Rifle"));
        bool fit = optic != null && vm.Gun.Allows(AttachSlot.Optic);
        if (fit)
        {
            var mods = new AttachmentData[Gunsmith.Slots]; mods[(int)AttachSlot.Optic] = optic;
            vm.Gun.Fit(mods);
            vm.Gun.SetLayer(CombatFX.ViewLayer);
            foreach (var lr in vm.Gun.Lenses) if (lr != null) lr.enabled = false;
        }
        Debug.Log($"[PlayTest] aim check: {vm.Gun.name} sight {vm.Gun.SightKind} ({(fit ? optic.displayName : "built-in, no rail")})");
    }

    // Every primary and sidearm in turn on the local player (no attachments): equip, a hip snap, then aim and an aimed
    // snap of the real game camera (Library/MansLandCmd/game_NN_hip.png / _ads.png), so each gun's first-person hold is seen.
    static int _cycleIdx = -1, _cyclePhase;
    static void WeaponCycle(double t)
    {
        if (t < CycleFrom) { _cycleIdx = -1; _cyclePhase = 0; return; }
        var wc = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        if (wc == null || wc.Primaries == null) return;
        int nP = wc.Primaries.Length, nS = wc.Sidearms != null ? wc.Sidearms.Length : 0;
        int k = (int)((t - CycleFrom) / CycleStep);
        double ph = (t - CycleFrom) - k * CycleStep;
        if (k >= nP + nS) { if (_cycleIdx != int.MaxValue) { _cycleIdx = int.MaxValue; WeaponController.TestHoldAds = false; Debug.Log("[PlayTest] weapon cycle done"); } return; }
        if (k != _cycleIdx)
        {
            if (_cycleIdx < 0) TimeOfDayApplier.Set(2);     // noon: the hands must be visible in the snaps
            _cycleIdx = k; _cyclePhase = 0;
            WeaponController.TestHoldAds = false;
            var look = wc.GetComponent<PlayerLook>();
            if (look != null) look.TestLevel();
            if (k < nP) wc.CmdSetPrimary(k, ""); else wc.CmdSetSidearm(k - nP, "");
            return;
        }
        var cam = wc.Cam;
        var vm = wc.GetComponent<ViewModel>();
        string name = vm != null && vm.Gun != null ? vm.Gun.name : "none";
        if (_cyclePhase == 0 && ph > 1.0) { _cyclePhase = 1; Snap(cam, $"game_{k:00}_hip"); WeaponController.TestHoldAds = true; }
        else if (_cyclePhase == 1 && ph > 2.2)
        {
            _cyclePhase = 2; Snap(cam, $"game_{k:00}_ads");
            Debug.Log($"[PlayTest] weapon {k:00} {wc.CurrentWeapon?.name} gun {name} arms {(vm != null && vm.HasArms)} ads {wc.AdsBlend:0.00}");
        }
    }

    // Renders the game camera into Library/MansLandCmd/<name>.png (works with the editor unfocused).
    static void Snap(Camera cam, string name)
    {
        if (cam == null) return;
        var rt = new RenderTexture(960, 540, 24);
        var old = cam.targetTexture;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = old;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
        RenderTexture.active = prev;
        System.IO.File.WriteAllBytes("Library/MansLandCmd/" + name + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
    }

    // Store prefabs (HDRP originals) carry components whose scripts don't exist in this URP project.
    // Strip them from every prefab the map scene depends on, then from the scene's own objects.
    [MenuItem("Tools/NoMansLand/Mans Land/Clean Missing Scripts")]
    public static void CleanMissingScripts()
    {
        const string scenePath = "Assets/_Project/Scenes/Man's Land.unity";
        int prefabs = 0, removed = 0;
        foreach (string dep in AssetDatabase.GetDependencies(scenePath, true))
        {
            if (!dep.EndsWith(".prefab") || !dep.StartsWith("Assets/ThirdParty")) continue;
            var root = PrefabUtility.LoadPrefabContents(dep);
            int n = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (PrefabUtility.GetPrefabInstanceHandle(t.gameObject) == null || PrefabUtility.IsAddedGameObjectOverride(t.gameObject))
                    n += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            if (n > 0) { PrefabUtility.SaveAsPrefabAsset(root, dep); prefabs++; removed += n; Debug.Log($"[Clean] {dep}: {n}"); }
            PrefabUtility.UnloadPrefabContents(root);
        }
        var scene = EditorSceneManager.OpenScene(scenePath);
        int left = 0;
        foreach (var r in scene.GetRootGameObjects())
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
            {
                int c = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (c == 0) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject) && !PrefabUtility.IsAddedGameObjectOverride(t.gameObject)) { left += c; continue; }
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[Clean] removed {removed} missing-script components from {prefabs} prefabs + scene; still on prefab instances: {left}");
    }

    // Same as the TMP Importer window's "Import TMP Essentials" button, without the popup.
    [MenuItem("Tools/NoMansLand/Import TMP Essentials")]
    public static void ImportTmpEssentials()
    {
        TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);
        Debug.Log("[TMP] essential resources re-imported");
    }

    static Quaternion _doorRot0;
    static bool _doorWasOpen;

    static void DoorCheck(int step)
    {
        var ds = DoorSystem.Instance;
        var d = Door.Find(0);
        if (ds == null || d == null) { if (step == 0) Debug.LogWarning("[PlayTest] doors: none found"); return; }
        if (step == 1)
        {
            int open = 0; foreach (var x in Door.All) if (x.IsOpen) open++;
            Debug.Log($"[PlayTest] doors={ds.Count} open={open}");
            _doorRot0 = d.transform.rotation; _doorWasOpen = d.IsOpen;
            ds.Toggle(0);          // from the client: rejected, the test player is far away (reach check)
            ds.ServerToggle(0);    // server side: must swing
        }
        else if (step == 3)
        {
            float ang = Quaternion.Angle(_doorRot0, d.transform.rotation);
            Debug.Log($"[PlayTest] door 0 toggled: open {_doorWasOpen} -> {d.IsOpen}, swung {ang:0} deg");
        }
    }

    static void Finish(double t)
    {
        SessionState.SetBool(KActive, false);
        WeaponController.TestHoldAds = false;
        string scene = SceneManager.GetActiveScene().name;
        Debug.Log($"[PlayTest] end after {t:0}s  scene={scene}  hosted={SessionState.GetBool(KHosted, false)}  skies={SessionState.GetInt(KTod, 0)}  errors={SessionState.GetInt(KErr, 0)}");
        if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
    }
}
