using System.Linq;
using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Smoke test: Play from Boot, host a LAN match on Man's Land, cycle every sky preset, then stop.
// Every log line lands in Logs/mansland_console.txt; markers "[PlayTest]" bracket the run.
[InitializeOnLoad]
public static class MansLandPlayTest
{
    const string KNight = "MLPT_night", KSights = "MLPT_sights", KActive = "MLPT_active", KStart = "MLPT_start", KHosted = "MLPT_hosted", KTod = "MLPT_tod", KErr = "MLPT_err";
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
    public static void Run() => Begin(false);

    // Short run at noon: every kind of sight on a rifle (red dot, holo, 2x .. 8x, square windows), the built-in
    // scopes and a pistol dot, aimed, snapped with the scope overlay (sight_NN_*.png); muzzle flash snaps (flash_NN.png).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Sights")]
    public static void RunSights() => Begin(true);

    // Short run at night: hosts, switches to the Night sky and photographs the lit villages, a home lantern, the
    // country-road lamps, the old town street and the player's own view (Library/MansLandCmd/night_*.png).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Night Lights")]
    public static void RunNight() => Begin(false, true);

    static void Begin(bool sights, bool night = false)
    {
        if (EditorApplication.isPlaying) return;
        SessionState.SetBool(KSights, sights);
        SessionState.SetBool(KNight, night);
        _tourStep = 0; _tour = null;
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

        if (SessionState.GetBool(KNight, false))
        {
            NightTour(t);
            if (t > 75.0) Finish(t);
            return;
        }
        bool sightsRun = SessionState.GetBool(KSights, false);
        if (sightsRun)
        {
            SightCycle(t);
            if (t > SightsFrom + Sights.Length * SightStep + 3.0) Finish(t);
            return;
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
        GoreCheck(t);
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

    // Bodies and blood: three bullet wounds on the bot nearest the player, then a kill (server side, no attacker); a
    // camera next to it photographs the body going down with blood spreading, and the body left behind after the bot
    // respawned elsewhere (Library/MansLandCmd/gore_1_down.png, gore_2_left.png).
    static int _goreStep; static Vector3 _gorePos, _goreEye; static Health _goreBot; static double _goreAt;
    static void GoreCheck(double t)
    {
        if (t < 34.0) { _goreStep = 0; return; }
        if (_goreStep == 0)
        {
            var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
            if (me == null || !NetworkServer.active) return;
            var bot = Object.FindObjectsByType<BotBrain>(FindObjectsSortMode.None).Select(b => b.GetComponent<Health>())
                .Where(h => h != null && !h.IsDead).OrderBy(h => (h.transform.position - me.transform.position).sqrMagnitude).FirstOrDefault();
            if (bot == null) return;
            _goreBot = bot; _gorePos = bot.transform.position; _goreAt = t;
            Vector3 toBot = bot.transform.position - me.transform.position; toBot.y = 0f;
            Vector3 dir = toBot.sqrMagnitude > 0.01f ? toBot.normalized : Vector3.forward;
            for (int i = 0; i < 3; i++) CombatFX.Blood(_gorePos + Vector3.up * (1.0f + 0.2f * i), -dir, dir);
            bot.ServerTakeDamage(9999f, null);
            TimeOfDayApplier.Set(2);   // noon: blood and body in plain daylight
            // the camera stands 3.2 m from the body, on the side with a clear view (player's side first)
            _goreEye = _gorePos - dir * 3.2f + Vector3.up * 2.1f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 d = Quaternion.Euler(0f, k * 45f, 0f) * -dir;
                Vector3 e = _gorePos + d * 3.2f + Vector3.up * 2.1f;
                if (!Physics.Linecast(e, _gorePos + Vector3.up * 0.3f, out var hit) || hit.collider.GetComponentInParent<Health>() == bot)
                { _goreEye = e; break; }
            }
            _goreStep = 1;
            Debug.Log($"[PlayTest] gore: killed {bot.name} {toBot.magnitude:0} m from the player");
        }
        else if (_goreStep == 1 && t > _goreAt + 2.6) { SnapFrom(_goreEye, _gorePos, "gore_1_down"); _goreStep = 2; }
        else if (_goreStep == 2 && t > _goreAt + 8.0)
        {
            SnapFrom(_goreEye, _gorePos, "gore_2_left");
            int decals = Object.FindObjectsByType<BloodDecal>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            Debug.Log($"[PlayTest] gore: corpses {Corpse.Count}, blood decals {decals}, bot up again {(_goreBot != null && !_goreBot.IsDead)} " +
                      $"{(_goreBot != null ? Vector3.Distance(_goreBot.transform.position, _gorePos) : 0f):0} m away");
            _goreStep = 3;
        }
    }

    static void SnapFrom(Vector3 eye, Vector3 target, string name)
    {
        var go = new GameObject("GoreCam");
        var cam = go.AddComponent<Camera>();
        var main = Camera.main;
        if (main != null) cam.CopyFrom(main);
        cam.cullingMask = main != null ? main.cullingMask & ~(1 << CombatFX.ViewLayer) : ~(1 << CombatFX.ViewLayer);
        cam.fieldOfView = 55f; cam.nearClipPlane = 0.05f; cam.enabled = false;
        // same colour grade as the game camera (exposure, tonemapping, bloom)
        var src = main != null ? main.GetComponent<UniversalAdditionalCameraData>() : null;
        var dst = cam.GetUniversalAdditionalCameraData();
        if (src != null)
        {
            dst.renderPostProcessing = src.renderPostProcessing; dst.antialiasing = src.antialiasing;
            dst.antialiasingQuality = src.antialiasingQuality; dst.renderShadows = src.renderShadows;
            dst.volumeLayerMask = src.volumeLayerMask; dst.dithering = src.dithering; dst.stopNaN = src.stopNaN;
        }
        go.transform.position = eye; go.transform.LookAt(target + Vector3.up * 0.2f);
        Snap(cam, name, false);
        Object.DestroyImmediate(go);
    }

    // Night lights: switch to Night, then one photo every 0.8 s from the shots below.
    static int _tourStep; static double _tourAt;
    static System.Collections.Generic.List<(string name, Vector3 eye, Vector3 target)> _tour;
    static void NightTour(double t)
    {
        if (SceneManager.GetActiveScene().name != "Man's Land") { _tourStep = 0; return; }
        var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        if (me == null || Terrain.activeTerrain == null) return;
        if (_tourStep == 0)
        {
            TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Night"));
            _tourAt = t; _tourStep = 1; _tour = null;
            Debug.Log("[PlayTest] night tour: sky set to Night");
            return;
        }
        if (t < _tourAt + 3.0 + (_tourStep - 1) * 0.8) return;
        if (_tour == null) _tour = TourShots();
        int i = _tourStep - 1;
        if (i < _tour.Count)
        {
            var s = _tour[i];
            if (s.name == "night_player") Snap(me.Cam, s.name); else SnapFrom(s.eye, s.target, s.name);
            Debug.Log($"[PlayTest] night shot {s.name} eye {s.eye:F0}");
            _tourStep++;
            return;
        }
        int on = 0, all = 0;
        foreach (var ml in Object.FindObjectsByType<MapLight>(FindObjectsSortMode.None)) { all++; if (ml.GetComponent<Light>().enabled) on++; }
        Debug.Log($"[PlayTest] night tour done: map lights {on}/{all} on, wall lanterns {Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(x => x.name == "WallLantern")}");
        Finish(t);
    }

    static System.Collections.Generic.List<(string, Vector3, Vector3)> TourShots()
    {
        var l = new System.Collections.Generic.List<(string, Vector3, Vector3)>();
        var ter = Terrain.activeTerrain;
        Vector3 P(float x, float z, float up) => new Vector3(x, ter.SampleHeight(new Vector3(x, 0f, z)) + ter.transform.position.y + up, z);
        // from the side with the clearest view of the middle
        void Overview(string n, Vector3 tgt, float dist, float h)
        {
            Vector3 best = tgt + Vector3.up * h; float bestFree = -1f;
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f * Mathf.Deg2Rad;
                Vector3 e = P(tgt.x + Mathf.Cos(a) * dist, tgt.z + Mathf.Sin(a) * dist, h);
                float free = Physics.Linecast(e, tgt, out var hit) ? hit.distance : 1e5f;
                if (free > bestFree) { bestFree = free; best = e; }
            }
            l.Add((n, best, tgt));
        }
        Overview("night_oasis", P(152f, -128f, 1.5f), 34f, 9f);
        Overview("night_camp", P(-158f, 70f, 1.5f), 24f, 7f);
        Overview("night_outpost", P(96f, 118f, 1.5f), 34f, 9f);
        var lanterns = Object.FindObjectsByType<MapLight>(FindObjectsSortMode.None)
            .Where(m => m.transform.parent != null && m.transform.parent.name == "WallLantern").Select(m => m.transform.parent).ToList();
        Vector3 oasis = P(152f, -128f, 0f);
        var hut = lanterns.OrderBy(r => (r.position - oasis).sqrMagnitude).FirstOrDefault();
        if (hut != null)
        {
            Vector3 e = hut.position + hut.forward * 7f + Vector3.down * 0.4f;
            e.y = Mathf.Max(e.y, P(e.x, e.z, 1.6f).y);
            l.Add(("night_hut", e, hut.position + Vector3.down * 1.1f));
        }
        var camp = lanterns.OrderBy(r => (r.position - P(-158f, 70f, 0f)).sqrMagnitude).FirstOrDefault();
        if (camp != null)
        {
            Vector3 e = camp.position + camp.forward * 8f;
            e.y = Mathf.Max(e.y, P(e.x, e.z, 1.7f).y);
            l.Add(("night_camp_hut", e, camp.position + Vector3.down * 1.1f));
        }
        int j = 0;
        foreach (var g in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name == "OuterRoadLamps"))
            foreach (Transform post in g)
                if (j < 3) Overview($"night_road_{j++}", post.position + Vector3.up * 1.2f, 11f, 2.2f);
        l.Add(("night_town", P(-128f, -12f, 2.2f), P(-95f, -12f, 1.5f)));
        l.Add(("night_player", Vector3.zero, Vector3.zero));
        return l;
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

    // sight test: (primary weapon asset or "" for the first optic-ready AR, optic asset or "" for none); "S:" = sidearm
    static readonly (string gun, string optic)[] Sights =
    {
        ("", "AT_Optic_A"), ("", "AT_Optic_Q"), ("", "AT_Optic_AJ"), ("", "AT_Optic_I"), ("", "AT_Optic_S"), ("", "AT_Optic_U"),
        ("", "AT_Optic_H"), ("", "AT_Optic_L"), ("", "AT_Optic_J"), ("", "AT_Optic_AM"), ("", "AT_Optic_AR"), ("", "AT_Optic_Recon_B"),
        ("", "AT_WWII_Optic_Remote_Range_A"), ("", ""), ("WD_SR_AWM", ""), ("WD_LMG_M249", ""), ("WD_AR_M4", ""),
        ("S:WD_Pistol_P", "AT_Optic_Pistol_A"), ("S:WD_PT_M1911", ""),
        // Dec 2026 fixes: tube dots on the Ranger MK2, optics on the M4 / MP5, the MP5's own dot
        ("WD_AR_T", "AT_Optic_AQ"), ("WD_AR_T", "AT_Optic_AG"), ("WD_AR_M4", "AT_Optic_AL"), ("WD_SMG_MP5", ""), ("WD_SMG_MP5", "AT_Optic_I"),
    };
    const double SightsFrom = 20.0, SightStep = 3.0;
    static int _sightIdx = -1, _sightPhase;
    static void SightCycle(double t)
    {
        if (t < SightsFrom) { _sightIdx = -1; return; }
        var wc = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        var cat = WeaponCatalog.I;
        if (wc == null || wc.Primaries == null || cat == null) return;
        int k = (int)((t - SightsFrom) / SightStep);
        double ph = (t - SightsFrom) - k * SightStep;
        if (k >= Sights.Length) { WeaponController.TestHoldAds = false; return; }
        if (k != _sightIdx)
        {
            if (_sightIdx < 0) TimeOfDayApplier.Set(2);
            _sightIdx = k; _sightPhase = 0;
            WeaponController.TestHoldAds = false;
            var look = wc.GetComponent<PlayerLook>();
            if (look != null) look.TestLevel();
            var (gun, optic) = Sights[k];
            var mods = new AttachmentData[Gunsmith.Slots];
            var a = string.IsNullOrEmpty(optic) ? null : cat.attachments.FirstOrDefault(x => x != null && x.name == optic);
            if (a != null) mods[(int)AttachSlot.Optic] = a;
            string code = Gunsmith.Encode(mods);
            if (gun.StartsWith("S:"))
            {
                int si = System.Array.FindIndex(wc.Sidearms, w => w != null && w.name == gun.Substring(2));
                wc.CmdSetSidearm(Mathf.Max(0, si), code);
            }
            else
            {
                int pi = gun == "" ? System.Array.FindIndex(wc.Primaries, w => w != null && w.weaponClass == WeaponClass.AR && w.Gun != null
                                         && w.Gun.GetComponent<GunModel>().allowOptic && !w.Gun.GetComponent<GunModel>().builtInHolo && !w.Gun.GetComponent<GunModel>().builtInScope)
                                   : System.Array.FindIndex(wc.Primaries, w => w != null && w.name == gun);
                wc.CmdSetPrimary(Mathf.Max(0, pi), code);
            }
            return;
        }
        var vm = wc.GetComponent<ViewModel>();
        if (_sightPhase == 0 && ph > 0.9)
        {
            _sightPhase = 1;
            // muzzle flash snap at the hip (the flash lives ~45 ms: drawn right now, then snapped)
            if (vm != null && vm.Gun != null && wc.CurrentWeapon != null && (k % 4 == 0 || k >= 13))
            {
                var mz = vm.Gun.muzzle;
                CombatFX.Flash(wc.CurrentWeapon, wc.CurrentStats, vm.Gun.MuzzlePoint, mz != null ? mz.rotation : vm.Gun.transform.rotation, mz, true);
                Snap(wc.Cam, $"flash_{k:00}");
            }
            WeaponController.TestHoldAds = true;
        }
        else if (_sightPhase == 1 && ((wc.AdsBlend >= 0.995f && ph > 2.0) || ph > SightStep - 0.15))
        {
            _sightPhase = 2;
            string tag = (string.IsNullOrEmpty(Sights[k].optic) ? Sights[k].gun.Replace("S:", "") : Sights[k].optic).Replace("AT_", "").Replace("WD_", "");
            Snap(wc.Cam, $"sight_{k:00}_{tag}");
            var g = vm != null ? vm.Gun : null;
            var so = Object.FindAnyObjectByType<ScopeOverlay>();
            string eyeInfo = so != null && g != null && g.SightKind == ScopeOverlay.Kind.Scope
                ? $" eye ({so.EyePx.x:0},{so.EyePx.y:0}) axis ({so.AxisPx.x:0},{so.AxisPx.y:0}) shadow ({so.EyeShadowOffset.x:0},{so.EyeShadowOffset.y:0}) look {wc.LookScale:0.00}" : "";
            Debug.Log($"[PlayTest] sight {k:00} {tag}: gun {(g != null ? g.name : "-")} kind {(g != null ? g.SightKind.ToString() : "-")} mag {(g != null ? g.Magnification : 0f):0.#} ads {wc.AdsBlend:0.00} fov {wc.CameraFov:0.0} adsFov {wc.AdsFov:0.0} spread {wc.CurrentSpreadDeg:0.000}{eyeInfo}");
        }
    }

    // Renders the game camera into Library/MansLandCmd/<name>.png (works with the editor unfocused), with the scope
    // overlay (scope picture / red dot) drawn in: its canvas is switched to this camera for the shot.
    static void Snap(Camera cam, string name, bool overlay = true)
    {
        if (cam == null) return;
        int W = Mathf.Max(320, Screen.width), H = Mathf.Max(180, Screen.height);
        var rt = new RenderTexture(W, H, 24);
        var so = overlay ? Object.FindAnyObjectByType<ScopeOverlay>() : null;   // side cameras: no sight picture
        Canvas cv = so != null ? so.GetComponent<Canvas>() : null;
        if (cv != null)
        {
            foreach (var sc in so.GetComponentsInChildren<Camera>()) if (sc.enabled) sc.Render();
            // in game the overlay canvas is drawn over everything; here it is a plane in front of the camera, so the
            // near plane moves in for the shot and the canvas sits in front of even a scope's eyepiece
            cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = cam; cv.planeDistance = 0.006f;
            Canvas.ForceUpdateCanvases();
        }
        var old = cam.targetTexture; float near = cam.nearClipPlane;
        if (cv != null) cam.nearClipPlane = 0.005f;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = old; cam.nearClipPlane = near;
        if (cv != null) { cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.worldCamera = null; }
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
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
