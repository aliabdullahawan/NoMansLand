using System.Collections.Generic;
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
    const string KThermal = "MLPT_thermal", KHud = "MLPT_hud", KSteps = "MLPT_steps", KFx = "MLPT_fx", KWater = "MLPT_water", KNight = "MLPT_night", KSights = "MLPT_sights", KActive = "MLPT_active", KStart = "MLPT_start", KHosted = "MLPT_hosted", KTod = "MLPT_tod", KErr = "MLPT_err";
    const double HostAfter = 6.0, Duration = 126.0, CycleFrom = 56.0, CycleStep = 2.4;

    static double _nextTod, _lastTick;
    static int _hitches;

    static MansLandPlayTest()
    {
        EditorApplication.update += Tick;
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (!SessionState.GetBool(KActive, false) || !EditorApplication.isPlaying) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("[MCP Unity]") || msg.Contains("Licensing::")) return;      // editor tools, not the game
            SessionState.SetInt(KErr, SessionState.GetInt(KErr, 0) + 1);
            if (SessionState.GetInt(KErr, 0) <= 5) Debug.Log("[PlayTest] error #" + SessionState.GetInt(KErr, 0) + ": " + msg);
        };
    }

    [MenuItem("Tools/NoMansLand/Mans Land/Play Test (host + skies)")]
    public static void Run() => Begin(false);

    // Short run at noon: every kind of sight on a rifle (red dot, holo, 2x .. 8x, square windows), the built-in
    // scopes and a pistol dot, aimed, snapped with the scope overlay (sight_NN_*.png); muzzle flash snaps (flash_NN.png).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Sights")]
    public static void RunSights() => Begin(true);

    // Thermal scopes: the sight run with the six thermal scopes (1x .. 8x) at noon, then 4x and 8x at night; before each
    // one the training dummy is put in front of the player (further out for stronger scopes), so the shots show a warm
    // body in the white-hot picture (sight_NN_Thermal_*.png). The log says how many bodies were drawn hot.
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Thermal")]
    public static void RunThermal() => Begin(true, thermal: true);

    // Short run at night: hosts, switches to the Night sky and photographs the lit villages, a home lantern, the
    // country-road lamps, the old town street and the player's own view (Library/MansLandCmd/night_*.png).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Night Lights")]
    public static void RunNight() => Begin(false, true);

    // Water: hosts, then photographs every kind of water (the lake, the next biggest pond, the canals, the harbour sea,
    // a flooded shell hole) at noon and at night, one sheet per sky (Library/MansLandCmd/water_noon.png, water_night.png).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Water")]
    public static void RunWater() => Begin(false, false, true);

    // FX: hosts at night, then one hip-fire shot photographed frame by frame (fx_muzzle.png) and each kind of frag
    // blast at eight moments over six seconds (fx_blast_wfx / big / small.png): every flash must happen once.
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test FX")]
    public static void RunFx() => Begin(false, false, false, true);

    // HUD: hosts at noon (no bots), then photographs the HUD with the primary, the sidearm, each grenade in hand, right
    // after a heavy hit, out of ammo and at night (Library/MansLandCmd/hud_N_*.png) and stacks the bottom of every
    // shot on one sheet (hud_sheet.png); each shot logs what the HUD says next to what the game says.
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test HUD")]
    public static void RunHud() => Begin(false, false, false, false, true);

    // Steps: hosts at noon (no bots), then on each kind of ground it can find (terrain paint, wood, metal, concrete,
    // shallow water) walks, sprints and jumps the player and logs every step heard: the surface, the clip, how loud;
    // the jump / landing sounds and the breathing (run loop, catching the breath after a long sprint).
    [MenuItem("Tools/NoMansLand/Mans Land/Play Test Steps")]
    public static void RunSteps() => Begin(false, steps: true);

    static void Begin(bool sights, bool night = false, bool water = false, bool fx = false, bool hud = false, bool steps = false, bool thermal = false)
    {
        if (EditorApplication.isPlaying) return;
        SessionState.SetBool(KThermal, thermal);
        SessionState.SetBool(KSteps, steps);
        _stepsStep = 0; _stepSpots = null;
        SessionState.SetBool(KSights, sights);
        SessionState.SetBool(KNight, night);
        SessionState.SetBool(KWater, water);
        SessionState.SetBool(KFx, fx);
        SessionState.SetBool(KHud, hud);
        _hudStep = 0; _hudShots.Clear();
        _fxStep = 0; _fxSheet = null;
        _tourStep = 0; _tour = null; _lastTick = 0; _hitches = 0; _waterStep = 0;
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
        NoMenuForTests.Set(true);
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

        PlayerMotor.TestNoInput = true;           // keys typed in other windows must not move / fire the test player
        double nowEd = EditorApplication.timeSinceStartup;
        if (_lastTick > 0 && nowEd - _lastTick > 1.5 && _hitches < 12)
        {
            _hitches++;
            var lp = NetworkClient.localPlayer;
            Debug.Log($"[PlayTest] hitch {nowEd - _lastTick:0.0}s at t={t:0} (game time {Time.time:0.0}, scene {SceneManager.GetActiveScene().name}, player {(lp != null ? lp.transform.position.ToString("F0") : "-")})");
        }
        _lastTick = nowEd;

        if (!SessionState.GetBool(KHosted, false) && t > HostAfter && NetworkManager.singleton != null)
        {
            SessionState.SetBool(KHosted, true);
            RoomSettings.MapIndex = 0;
            // the FX frames and the HUD shots: nobody shooting at the test player
            RoomSettings.Bots = !SessionState.GetBool(KFx, false) && !SessionState.GetBool(KHud, false) && !SessionState.GetBool(KSteps, false);
            NetworkManager.singleton.onlineScene = RoomSettings.MapScenes[0];
            TransportSelector.EnableKcp(TransportSelector.FreePort(7900), "localhost");
            NetworkManager.singleton.StartHost();
            Debug.Log("[PlayTest] host started -> " + NetworkManager.singleton.onlineScene);
        }

        if (SessionState.GetBool(KSteps, false))
        {
            StepsTour(t);
            if (t > 200.0) Finish(t);
            return;
        }
        if (SessionState.GetBool(KHud, false))
        {
            HudTour(t);
            if (t > 100.0) Finish(t);
            return;
        }

        if (SessionState.GetBool(KFx, false))
        {
            FxTour(t);
            if (t > 110.0) Finish(t);
            return;
        }
        if (SessionState.GetBool(KWater, false))
        {
            WaterTour(t);
            if (t > 120.0) Finish(t);
            return;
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

        SupplyHudCheck(t);
        AimCheck(t);
        GoreCheck(t);
        WeaponCycle(t);
        if (t > Duration) Finish(t);
    }

    // The HUD, spare rounds, health regeneration and an ammo supply crate pick-up (host): a 40 hp hit, the spare
    // rounds emptied, the player put on the nearest open crate; then the restock, the HUD texts and the regen.
    // Waits are in game time: an editor hitch stalls the game clock, not the wall clock.
    static int _supStep;
    static float _supAt, _supHitAt, _supSeen, _supHp;
    static SupplyCrate _supCrate;
    static void SupplyHudCheck(double t)
    {
        if (t < 16.0) { _supStep = 0; _supSeen = -1f; return; }
        if (_supStep >= 9 || !NetworkServer.active) return;
        var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        if (me == null) return;
        var hp = me.GetComponent<Health>();
        var motor = me.GetComponent<PlayerMotor>();
        if (hp == null || motor == null || hp.IsDead) return;
        float now = Time.time;
        switch (_supStep)
        {
            case 0:
            {
                if (_supSeen < 0f) { _supSeen = now; return; }
                if (now < _supSeen + 2f) return;          // the HUD shows from the first frame with a gun
                int open = SupplyCrate.All.Count(c => c != null && c.Up);
                Debug.Log($"[PlayTest] hud: visible {GameHUD.Visible}, ammo {me.CurrentAmmo}/{me.CurrentMagSize} + {me.CurrentReserve} spare, health {hp.Current:0}/{hp.Max:0}; supply crates {SupplyCrate.All.Count}, open {open}");
                hp.ServerTakeDamage(40f, null);
                _supHp = hp.Current; _supAt = _supHitAt = now; _supStep = 1;
                break;
            }
            case 1:
                if (now < _supAt + 1f) return;
                _supCrate = SupplyCrate.All.Where(c => c != null && c.Up).OrderBy(c => (c.transform.position - me.transform.position).sqrMagnitude).FirstOrDefault();
                if (_supCrate == null) { Debug.LogWarning("[PlayTest] supplies: no open crate"); _supStep = 9; return; }
                me.ServerSetReserve(0, 0);
                me.ServerSetReserve(1, 0);
                motor.ServerTeleport(_supCrate.transform.position + Vector3.up * 0.15f, Quaternion.identity);
                _supAt = now; _supStep = 2;
                break;
            case 2:
            {
                // until the crate is taken (or 3 s of game time)
                if (_supCrate != null && _supCrate.Up && now < _supAt + 3f) return;
                if (now < _supAt + 0.8f) return;               // the toast and the HUD have caught up
                var gh = Object.FindAnyObjectByType<GameHUD>();
                string Txt(string n)
                {
                    var tr = gh != null ? gh.GetComponentsInChildren<TMPro.TMP_Text>(true).FirstOrDefault(x => x.name == n) : null;
                    return tr != null ? HudPlain(tr.text) : "-";
                }
                var toasts = gh != null ? gh.GetComponentsInChildren<Indigolay.StylizedFPSUI.Lite.Toast>(true) : new Indigolay.StylizedFPSUI.Lite.Toast[0];
                float dist = _supCrate != null ? Vector3.Distance(_supCrate.transform.position, me.transform.position) : -1f;
                Debug.Log($"[PlayTest] supplies: crate {(_supCrate != null ? _supCrate.name : "-")} taken {(_supCrate != null && !_supCrate.Up)} ({now - _supAt:0.0} s, player {dist:0.0} m from it), spare rounds {me.ReserveFor(0)} / {me.ReserveFor(1)}, toasts {toasts.Length} '{(toasts.Length > 0 ? toasts[0].Message : "")}'");
                Debug.Log($"[PlayTest] hud texts: gun '{Txt("GunName")}', ammo '{Txt("Ammo")}', hint '{Txt("Hint")}', fps '{Txt("Fps")}', grenades {string.Join(" ", Enumerable.Range(0, GrenadeThrower.Types).Select(i => GrenadeThrower.Names[i] + " " + Txt("NadeCount_" + i)))}");
                SnapHud("hud_supply");
                _supStep = 3;
                break;
            }
            case 3:
                if (now < _supHitAt + 10f) return;            // regeneration starts 5 s after the hit
                Debug.Log($"[PlayTest] regen: {_supHp:0} hp right after the hit -> {hp.Current:0} hp {now - _supHitAt:0} s (game time) later");
                _supStep = 9;
                break;
        }
    }

    // The HUD as the player sees it: a capture of the Game view at the end of this frame (the file lands a frame or two
    // later). Re-rendering the camera with the canvases moved in front of it (SnapWithCanvases) loses TextMeshPro text.
    static void SnapHud(string name)
    {
        ScreenCapture.CaptureScreenshot("Library/MansLandCmd/" + name + ".png");
    }

    // overlay canvases are not drawn by Camera.Render: put them in front of the camera for the shot
    static void SnapWithCanvases(Camera cam, string name, System.Collections.Generic.IEnumerable<Canvas> canvases)
    {
        var cvs = canvases.Where(c => c != null && c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
        foreach (var c in cvs) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.02f; }
        Canvas.ForceUpdateCanvases();
        foreach (var c in cvs) foreach (var tx in c.GetComponentsInChildren<TMPro.TMP_Text>()) tx.ForceMeshUpdate(true, true);
        Snap(cam, name, false);
        foreach (var c in cvs) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
        Canvas.ForceUpdateCanvases();
        foreach (var c in cvs) foreach (var tx in c.GetComponentsInChildren<TMPro.TMP_Text>()) tx.ForceMeshUpdate(true, true);
    }

    static string HudPlain(string rich) => System.Text.RegularExpressions.Regex.Replace(rich ?? "", "<[^>]*>", "").Replace((char)10, ' ').Trim();

    // The HUD tour (host, game time): one change, 1.2 s for the HUD and the first-person model to catch up, a shot.
    static int _hudStep;
    static float _hudAt;
    static bool _hudShotTaken;
    static readonly System.Collections.Generic.List<string> _hudShots = new System.Collections.Generic.List<string>();
    static readonly string[] HudNames = { "hud_1_primary", "hud_2_sidearm", "hud_3_smoke", "hud_4_flash", "hud_5_molotov", "hud_6_stun", "hud_7_frag", "hud_8_hurt", "hud_9_empty", "hud_10_night" };
    static void HudTour(double t)
    {
        if (_hudStep >= 99 || SceneManager.GetActiveScene().name != "Man's Land" || !NetworkServer.active) return;
        var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        if (me == null) return;
        var hp = me.GetComponent<Health>();
        var gt = me.GetComponent<GrenadeThrower>();
        if (hp == null || gt == null || hp.IsDead) return;
        float now = Time.time;
        if (_hudStep == 0)
        {
            if (!GameHUD.Visible) { _hudAt = now; return; }
            if (now < _hudAt + 2f) return;
            TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Noon"));
            _hudAt = now; _hudStep = 1; _hudShotTaken = false;
            return;
        }
        int i = _hudStep - 1;
        if (!_hudShotTaken)
        {
            // 1.2 s for the HUD and the first-person model to catch up; the hurt shot right after the hit (red edges, trail)
            if (now < _hudAt + (i == 7 ? 0.35f : 1.2f)) return;
            if (i >= HudNames.Length)
            {
                HudSheet();
                _hudStep = 99;
                Finish(t);
                return;
            }
            HudShot(HudNames[i], me);
            _hudShotTaken = true; _hudAt = now;
            return;
        }
        if (now < _hudAt + 0.3f) return;      // the capture is made at the end of a frame: no change until it is written
        _hudShotTaken = false; _hudAt = now; _hudStep++;
        switch (i)
        {
            case 0: me.CmdEquip(1); break;
            case 1: me.CmdEquip(0); gt.TestHold(GrenadeType.Smoke, true); break;
            case 2: gt.TestHold(GrenadeType.Flash, true); break;
            case 3: gt.TestHold(GrenadeType.Molotov, true); break;
            case 4: me.SetHands(true); gt.TestHold(GrenadeType.Frag, false); break;      // empty hands (the stun grenade is gone)
            case 5: gt.TestHold(GrenadeType.Frag, true); break;
            case 6: gt.TestHold(GrenadeType.Frag, false); hp.ServerTakeDamage(72f, null); break;
            case 7: me.ServerSetAmmo(0, 0); me.ServerSetReserve(0, 0); break;
            case 8:
                me.ServerSetAmmo(0, me.CurrentMagSize); me.ServerSetReserve(0, 999);
                TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Night"));
                break;
        }
    }

    // what the HUD shows next to what the game says, then the shot
    static void HudShot(string name, WeaponController me)
    {
        var gh = Object.FindAnyObjectByType<GameHUD>();
        var texts = gh != null ? gh.GetComponentsInChildren<TMPro.TMP_Text>(true) : new TMPro.TMP_Text[0];
        var imgs = gh != null ? gh.GetComponentsInChildren<UnityEngine.UI.Image>(true) : new UnityEngine.UI.Image[0];
        string Txt(string n) { var tr = texts.FirstOrDefault(x => x.name == n); return tr != null ? HudPlain(tr.text) : "-"; }
        string Pic(UnityEngine.UI.Image im) => im == null ? "-" : (im.sprite != null ? im.sprite.name : "none") + (im.enabled ? "" : " (hidden)");
        string Slot(int i)
        {
            var s = imgs.FirstOrDefault(x => x.name == "Slot_" + i);
            if (s == null) return "-";
            var icon = s.transform.Find("Icon"); var lit = s.transform.Find("Lit");
            bool on = lit != null && lit.GetComponent<UnityEngine.UI.Image>().enabled;
            return (on ? "[" : "") + Pic(icon != null ? icon.GetComponent<UnityEngine.UI.Image>() : null) + (on ? "]" : "");
        }
        var gt = me.GetComponent<GrenadeThrower>();
        var hp = me.GetComponent<Health>();
        string nades = string.Join(" ", Enumerable.Range(0, GrenadeThrower.Types).Select(i => GrenadeThrower.Names[i] + " " + Txt("NadeCount_" + i) + "/" + gt.CountOf((GrenadeType)i)));
        var w = me.CurrentWeapon;
        Debug.Log($"[PlayTest] {name}: hud {(GameHUD.Visible ? "on" : "OFF")}; in hand '{Txt("GunName")}' ({(gt.Active ? gt.Selected + " grenade" : w != null ? w.displayName : "-")}), picture {Pic(imgs.FirstOrDefault(x => x.name == "GunPicture"))}, " +
                  $"ammo '{Txt("Ammo")}' (game {me.CurrentAmmo} / {me.CurrentReserve}), mode '{Txt("FireMode")}'; health '{Txt("Health")}' (game {hp.Current:0}), name '{Txt("PlayerName")}', hint '{Txt("Hint")}'; " +
                  $"slots {Slot(0)} | {Slot(1)} | {string.Join(" ", Enumerable.Range(2, 5).Select(Slot))}; grenades hud/game {nades}");
        SnapHud(name);
        _hudShots.Add(name);
    }

    // the bottom quarter of every HUD shot, stacked (Library/MansLandCmd/hud_sheet.png)
    static void HudSheet()
    {
        var bands = new System.Collections.Generic.List<Texture2D>();
        int W = 0, H = 0;
        foreach (var n in _hudShots)
        {
            string p = "Library/MansLandCmd/" + n + ".png";
            if (!System.IO.File.Exists(p)) continue;
            var src = new Texture2D(2, 2);
            src.LoadImage(System.IO.File.ReadAllBytes(p));
            int h = Mathf.RoundToInt(src.height * 0.27f);
            var band = new Texture2D(src.width, h, TextureFormat.RGB24, false);
            band.SetPixels(src.GetPixels(0, 0, src.width, h));
            band.Apply();
            Object.DestroyImmediate(src);
            bands.Add(band);
            W = Mathf.Max(W, band.width); H += band.height + 4;
        }
        if (bands.Count == 0) { Debug.LogWarning("[PlayTest] hud sheet: no shots"); return; }
        var sheet = new Texture2D(W, H, TextureFormat.RGB24, false);
        var fill = new Color32[W * H];
        for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(230, 60, 160, 255);
        sheet.SetPixels32(fill);
        int y = H;
        foreach (var b in bands)
        {
            y -= b.height;
            sheet.SetPixels(0, y, b.width, b.height, b.GetPixels());
            y -= 4;
            Object.DestroyImmediate(b);
        }
        sheet.Apply();
        System.IO.File.WriteAllBytes("Library/MansLandCmd/hud_sheet.png", sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);
        Debug.Log($"[PlayTest] hud sheet: {bands.Count} shots, {W}x{H} -> Library/MansLandCmd/hud_sheet.png");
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
        var cam = ShotCam();
        cam.transform.position = eye; cam.transform.LookAt(target + Vector3.up * 0.2f);
        Snap(cam, name, false);
        Object.DestroyImmediate(cam.gameObject);
    }

    // a side camera with the game camera's look (exposure, tonemapping, bloom), without the first-person view layer
    static Camera ShotCam()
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
        return cam;
    }

    // ------------------------------------------------------------------ FX frames
    sealed class Sheet
    {
        readonly Texture2D _tex; readonly RenderTexture _rt; readonly int _tw, _th, _cols, _rows;
        public Sheet(int tw, int th, int cols, int rows)
        {
            _tw = tw; _th = th; _cols = cols; _rows = rows;
            _tex = new Texture2D(tw * cols, th * rows, TextureFormat.RGB24, false);
            _rt = new RenderTexture(tw, th, 24);
        }
        public int Count => _cols * _rows;
        public void Shot(Camera cam, int i)
        {
            var old = cam.targetTexture;
            cam.targetTexture = _rt; cam.Render(); cam.targetTexture = old;
            var prev = RenderTexture.active; RenderTexture.active = _rt;
            _tex.ReadPixels(new Rect(0, 0, _tw, _th), (i % _cols) * _tw, (_rows - 1 - i / _cols) * _th);
            RenderTexture.active = prev;
        }
        public void Save(string name)
        {
            _tex.Apply();
            System.IO.File.WriteAllBytes("Library/MansLandCmd/" + name + ".png", _tex.EncodeToPNG());
            Object.DestroyImmediate(_tex); _rt.Release(); Object.DestroyImmediate(_rt);
        }
    }

    static int _fxStep, _fxFrame, _fxBlast;
    static float _fxAt;
    static Sheet _fxSheet;
    static Camera _fxCam;
    static readonly float[] BlastTimes = { 0.03f, 0.15f, 0.5f, 1.2f, 2.1f, 3.2f, 4.2f, 6.2f };
    static readonly (int id, string name)[] Blasts = { (3, "wfx"), (1, "big"), (4, "small") };
    static void FxTour(double t)
    {
        if (SceneManager.GetActiveScene().name != "Man's Land") { _fxStep = 0; return; }
        var wc = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        var vm = wc != null ? wc.GetComponent<ViewModel>() : null;
        if (wc == null || vm == null || vm.Gun == null || wc.Cam == null || wc.CurrentWeapon == null || _fxStep > 3) return;
        float now = Time.time;
        if (_fxStep == 0)
        {
            TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Night"));
            var look = wc.GetComponent<PlayerLook>();
            if (look != null) look.TestLevel();                  // level view, the gun up at the hip
            _fxAt = now; _fxStep = 1; _fxFrame = -1;
            return;
        }
        if (_fxStep == 1)                                        // one shot, the ten frames after it
        {
            if (now < _fxAt + 4.5f) return;
            if (_fxFrame < 0)
            {
                _fxSheet = new Sheet(480, 270, 5, 2);
                var cp = wc.Cam.transform;
                CombatFX.Shot(wc.CurrentWeapon, wc.CurrentStats, vm.Gun, cp, cp.position, cp.forward, true, true, wc.transform, 12345);
                vm.OnFired();
                var hpx = wc.GetComponent<Health>(); var gt = wc.GetComponent<GrenadeThrower>();
                var gr = vm.Gun.GetComponentsInChildren<Renderer>(true);
                Vector3 lp = wc.Cam.transform.InverseTransformPoint(vm.Gun.MuzzlePoint);
                Debug.Log($"[PlayTest] fx: shot {wc.CurrentWeapon.name} at {Time.frameCount}: dead {(hpx != null && hpx.IsDead)}, gun active {vm.Gun.gameObject.activeInHierarchy}, " +
                          $"grenade out {(gt != null && gt.Active)}, view layer drawn {((wc.Cam.cullingMask >> CombatFX.ViewLayer) & 1) == 1}, gun layer {vm.Gun.gameObject.layer}, " +
                          $"renderers {gr.Length} (enabled {gr.Count(r => r.enabled)}), muzzle in camera space {lp:F2}, cam {wc.Cam.name} enabled {wc.Cam.enabled} main {Camera.main == wc.Cam}");
                _fxFrame = 0;
            }
            _fxSheet.Shot(wc.Cam, _fxFrame);
            if (++_fxFrame < _fxSheet.Count) return;
            _fxSheet.Save("fx_muzzle"); _fxSheet = null;
            _fxStep = 2; _fxBlast = 0; _fxFrame = -1;
            return;
        }
        // each kind of frag blast, 14 m ahead (a different bearing each), photographed at the BlastTimes
        if (_fxFrame < 0)
        {
            var (id, name) = Blasts[_fxBlast];
            var eye = wc.Cam.transform.position;
            Vector3 fwd = wc.transform.forward; fwd.y = 0f; fwd.Normalize();
            fwd = Quaternion.Euler(0f, (_fxBlast - 1) * 35f, 0f) * fwd;
            var ter = Terrain.activeTerrain;
            Vector3 pos = eye + fwd * 14f; pos.y = ter.SampleHeight(pos) + ter.transform.position.y + 0.15f;
            if (_fxCam == null) _fxCam = ShotCam();
            _fxCam.transform.position = eye + Vector3.up * 0.4f; _fxCam.transform.LookAt(pos + Vector3.up * 2f);
            _fxSheet = new Sheet(480, 270, 4, 2);
            GrenadeFX.Explode(GrenadeType.Frag, id, pos);
            Debug.Log($"[PlayTest] fx: blast {name} (id {id}) at {pos:F0}");
            _fxAt = now; _fxFrame = 0;
            return;
        }
        if (now < _fxAt + BlastTimes[_fxFrame]) return;
        _fxSheet.Shot(_fxCam, _fxFrame);
        if (++_fxFrame < BlastTimes.Length) return;
        _fxSheet.Save("fx_blast_" + Blasts[_fxBlast].name); _fxSheet = null; _fxFrame = -1;
        if (++_fxBlast < Blasts.Length) return;
        Object.DestroyImmediate(_fxCam.gameObject); _fxCam = null;
        _fxStep = 4;
        Finish(t);
    }

    // ------------------------------------------------------------------ footsteps by ground
    static int _stepsStep, _spotIdx, _stepsAt0, _jumps0, _lands0, _rec0;
    static double _stepsAt;
    static List<(Footsteps.Surface s, Vector3 p, float yaw)> _stepSpots;
    static Dictionary<Footsteps.Surface, int> _heard;
    static List<string> _heardClips;
    static float _heardVol, _breathMax;
    static AudioClip _lastClipSeen;

    static void StepsTour(double t)
    {
        if (SceneManager.GetActiveScene().name != "Man's Land") { _stepsStep = 0; return; }
        var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        var motor = me != null ? me.GetComponent<PlayerMotor>() : null;
        var look = me != null ? me.GetComponent<PlayerLook>() : null;
        if (me == null || motor == null || look == null || Terrain.activeTerrain == null) return;
        // what the last frame's steps were
        if (_heard != null && Footsteps.LastClip != null && Footsteps.LastClip != _lastClipSeen)
        {
            _lastClipSeen = Footsteps.LastClip;
            _heard.TryGetValue(Footsteps.LastSurface, out int c); _heard[Footsteps.LastSurface] = c + 1;
            if (_heardClips.Count < 4) _heardClips.Add(Footsteps.LastClip.name);
            _heardVol = Mathf.Max(_heardVol, Footsteps.LastVolume);
        }
        _breathMax = Mathf.Max(_breathMax, Breathing.Level);
        double e = t - _stepsAt;
        switch (_stepsStep)
        {
            case 0:
                TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Noon"));
                _stepSpots = FindStepSpots();
                var run = FindRunTrack();
                if (run.HasValue) _stepSpots.Insert(0, run.Value);   // first: one long sprint on open ground (breathing)
                Debug.Log($"[PlayTest] steps: background volume {Ambience.MasterVolume:0.00}, walk/run boost {Footsteps.WalkRunBoost:0.00}, long-run track {(run.HasValue ? run.Value.p.ToString("F0") : "none")}");
                Debug.Log($"[PlayTest] steps: {_stepSpots.Count} kinds of ground found: " + string.Join(", ", _stepSpots.Select(x => $"{x.s} {x.p:F0}")));
                _spotIdx = 0; _stepsStep = 1; _stepsAt = t;
                return;
            case 1:     // stand on the next spot
                if (e < 2.0) return;
                if (_spotIdx >= _stepSpots.Count) { _stepsStep = 9; _stepsAt = t; return; }
                var sp = _stepSpots[_spotIdx];
                PlayerMotor.TestMove = Vector2.zero; PlayerMotor.TestSprint = false;
                motor.ServerTeleport(sp.p + Vector3.up * 0.15f, Quaternion.Euler(0f, sp.yaw, 0f));
                look.TestLevel();
                _heard = new Dictionary<Footsteps.Surface, int>(); _heardClips = new List<string>(); _heardVol = 0f; _breathMax = 0f;
                _stepsAt0 = Footsteps.Steps; _jumps0 = Footsteps.Jumps; _lands0 = Footsteps.Landings; _rec0 = Breathing.Recovers;
                _stepsStep = 2; _stepsAt = t;
                return;
            case 2:     // walk
                if (e < 1.0) return;
                PlayerMotor.TestMove = new Vector2(0f, 1f);
                if (e < 3.0) return;
                PlayerMotor.TestSprint = true;    // sprint
                _stepsStep = 3; _stepsAt = t;
                return;
            case 3:
                bool longRun = _spotIdx == 0;      // one long sprint: the breathing comes in, then the catch-breath
                if (e < (longRun ? 7.5 : 2.5)) return;
                PlayerMotor.TestSprint = false; PlayerMotor.TestMove = Vector2.zero;
                motor.TestJump();
                _stepsStep = 4; _stepsAt = t;
                return;
            case 4:
                if (e < 3.0) return;
                var s0 = _stepSpots[_spotIdx];
                Debug.Log($"[PlayTest] steps on {s0.s} at {s0.p:F0}: {Footsteps.Steps - _stepsAt0} steps heard (" + string.Join(", ", _heard.Select(k => $"{k.Key} {k.Value}")) + $"), loudest {_heardVol:0.00}, e.g. {string.Join(" | ", _heardClips)}; jump {Footsteps.Jumps - _jumps0} landing {Footsteps.Landings - _lands0}; breathing up to {_breathMax:0.00}, out of breath {Breathing.Run:0.0}s, catch-breath {Breathing.Recovers - _rec0}; rain {Weather.RainAmount:0.00}");
                _heard = null;
                _spotIdx++; _stepsStep = 1; _stepsAt = t;
                return;
            case 9:
                PlayerMotor.TestMove = Vector2.zero; PlayerMotor.TestSprint = false;
                if (e < 1.0) return;
                _stepsStep = 10;
                Finish(t);
                return;
        }
    }

    // 45 m of flat, open, dry ground in a straight line (the long sprint)
    static (Footsteps.Surface s, Vector3 p, float yaw)? FindRunTrack()
    {
        var ter = Terrain.activeTerrain;
        var d = ter.terrainData; Vector3 o = ter.transform.position;
        var rnd = new System.Random(9);
        const int mask = ~((1 << 2) | (1 << 30));
        bool Open(Vector3 xz, out Vector3 p)
        {
            p = default;
            if (!Physics.Raycast(new Vector3(xz.x, o.y + d.size.y + 50f, xz.z), Vector3.down, out var hit, d.size.y + 120f, mask, QueryTriggerInteraction.Ignore)) return false;
            p = hit.point;
            return Vector3.Angle(hit.normal, Vector3.up) < 12f && hit.collider is TerrainCollider
                   && !Physics.CheckSphere(p + Vector3.up * 1.1f, 0.6f, mask, QueryTriggerInteraction.Ignore)
                   && !WaterBody.SurfaceAt(p, out _);
        }
        for (int i = 0; i < 4000; i++)
        {
            var xz = new Vector3(o.x + (float)rnd.NextDouble() * d.size.x, 0f, o.z + (float)rnd.NextDouble() * d.size.z);
            if (!Open(xz, out var p)) continue;
            for (int k = 0; k < 8; k++)
            {
                var dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                bool ok = true; float y = p.y;
                for (float m = 3f; m <= 48f && ok; m += 3f)
                {
                    ok = Open(p + dir * m, out var q) && Mathf.Abs(q.y - y) < 1.2f;
                    if (ok) y = q.y;
                }
                if (ok) return (Footsteps.Under(p + Vector3.up * 0.02f, out _), p, k * 45f);
            }
        }
        return null;
    }

    // one flat, dry, open spot per kind of ground (terrain paint and the objects standing on it), facing a way that
    // stays on that ground for a few metres
    static List<(Footsteps.Surface, Vector3, float)> FindStepSpots()
    {
        var ter = Terrain.activeTerrain;
        var d = ter.terrainData; Vector3 o = ter.transform.position;
        var found = new Dictionary<Footsteps.Surface, (Vector3, float)>();
        var rnd = new System.Random(5);
        const int mask = ~((1 << 2) | (1 << 30));
        bool Ground(Vector3 xz, out Vector3 p, out Footsteps.Surface s)
        {
            p = default; s = Footsteps.Surface.Dirt;
            if (!Physics.Raycast(new Vector3(xz.x, o.y + d.size.y + 50f, xz.z), Vector3.down, out var hit, d.size.y + 120f, mask, QueryTriggerInteraction.Ignore)) return false;
            if (Vector3.Angle(hit.normal, Vector3.up) > 18f) return false;
            p = hit.point;
            if (Physics.CheckSphere(p + Vector3.up * 1.1f, 0.45f, mask, QueryTriggerInteraction.Ignore)) return false;   // no room to stand
            s = Footsteps.Under(p + Vector3.up * 0.02f, out _);
            return true;
        }
        for (int i = 0; i < 20000 && found.Count < 14; i++)
        {
            var xz = new Vector3(o.x + (float)rnd.NextDouble() * d.size.x, 0f, o.z + (float)rnd.NextDouble() * d.size.z);
            if (!Ground(xz, out var p, out var s) || found.ContainsKey(s) || s == Footsteps.Surface.Puddle) continue;
            if (p.y < WaterBody.SeaLevel + 0.3f && s != Footsteps.Surface.Water) continue;
            // a direction that keeps the same ground for 8 m (the run)
            for (int k = 0; k < 8; k++)
            {
                float yaw = k * 45f;
                var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                bool same = true;
                for (float m = 2f; m <= 8f && same; m += 2f)
                    same = Ground(p + dir * m, out _, out var s2) && s2 == s;
                if (same) { found[s] = (p, yaw); break; }
            }
        }
        return found.OrderBy(x => x.Key).Select(x => (x.Key, x.Value.Item1, x.Value.Item2)).ToList();
    }

    static int _waterStep, _wbFrame;
    static double _waterAt;
    static float _wbAt;
    static Vector3 _underPos, _homePos;
    static Camera _wbCam;
    static Sheet _wbSheet;
    static readonly float[] SplashTimes = { 0.05f, 0.15f, 0.3f, 0.55f };
    static void WaterTour(double t)
    {
        if (SceneManager.GetActiveScene().name != "Man's Land") { _waterStep = 0; return; }
        var me = Object.FindObjectsByType<WeaponController>(FindObjectsSortMode.None).FirstOrDefault(w => w.isLocalPlayer);
        var motor = me != null ? me.GetComponent<PlayerMotor>() : null;
        var look = me != null ? me.GetComponent<PlayerLook>() : null;
        if (me == null || motor == null || look == null || Terrain.activeTerrain == null || _waterStep > 7) return;
        float now = Time.time;
        switch (_waterStep)
        {
            case 0: TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Noon")); _waterAt = t; _waterStep = 1; return;
            case 1:
            {
                if (t < _waterAt + 3.0) return;
                WaterSheet("water_noon");
                FindUnderwaterSpot();
                _homePos = motor.transform.position;
                // three rounds into the biggest lake, photographed from a camera hovering over it
                var lake = WaterBody.Bodies.Where(b => b != null && b.kind == WaterBody.Kind.Pond && !b.name.StartsWith("shellhole")).OrderByDescending(b => b.radius).First();
                var c = new Vector3(lake.center.x, lake.level, lake.center.y);
                var dir = new Vector3(1f, 0f, -1f).normalized;
                Vector3 eye = c + dir * 5.5f + Vector3.up * 1.6f, aim = c;
                if (_wbCam == null) _wbCam = ShotCam();
                _wbCam.transform.position = eye; _wbCam.transform.LookAt(aim);
                _wbCam.fieldOfView = 42f;
                var right = _wbCam.transform.right;
                int wet = 0;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 o = eye + Vector3.up * 0.8f + right * 0.4f;
                    Vector3 d = (aim + right * ((i - 1) * 0.9f) - o).normalized;
                    if (WaterBody.RayEnter(o, o + d * 80f, out _)) wet++;
                    CombatFX.Shot(me.CurrentWeapon, me.CurrentStats, null, null, o, d, false, false, me.transform, 100 + i);
                }
                Debug.Log($"[PlayTest] water bullets: 3 rounds into {lake.name} (radius {lake.radius:0}, level {lake.level:0.0}) from {eye:F1}: {wet} go in the water");
                _wbSheet = new Sheet(640, 360, 2, 2); _wbFrame = 0; _wbAt = now; _waterStep = 2;
                Time.timeScale = 0.2f;                       // slow motion: the editor's slow frames would miss the start
                return;
            }
            case 2:
                if (now < _wbAt + SplashTimes[_wbFrame]) return;
                _wbSheet.Shot(_wbCam, _wbFrame);
                var wi = Object.FindAnyObjectByType<WaterImpact>();
                if (wi != null) Debug.Log($"[PlayTest] water splash t+{now - _wbAt:0.00}s: " + string.Join(", ", wi.GetComponentsInChildren<ParticleSystem>().Select(q => $"{q.name} {q.particleCount}")));
                if (++_wbFrame < SplashTimes.Length) return;
                _wbSheet.Save("water_bullet"); _wbSheet = null;
                Time.timeScale = 1f;
                motor.ServerTeleport(_underPos, Quaternion.Euler(0f, 30f, 0f));
                look.TestLevel();
                _wbAt = now; _waterStep = 3;
                return;
            case 3:
                if (now < _wbAt + 2f) return;
                UnderSnap(me, "water_under_noon");
                look.TestPitch(35f);
                _wbAt = now; _waterStep = 4;
                return;
            case 4:
                if (now < _wbAt + 0.4f) return;
                UnderSnap(me, "water_under_noon_up");
                look.TestLevel();
                motor.ServerTeleport(_homePos, Quaternion.identity);
                TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Night"));
                _waterAt = t; _waterStep = 5;
                return;
            case 5:
                if (t < _waterAt + 3.0) return;
                if (Underwater.Active) Debug.LogWarning("[PlayTest] water: still under water after coming out");
                WaterSheet("water_night");
                motor.ServerTeleport(_underPos, Quaternion.Euler(0f, 30f, 0f));
                _wbAt = now; _waterStep = 6;
                return;
            case 6:
                if (now < _wbAt + 2f) return;
                UnderSnap(me, "water_under_night");
                motor.ServerTeleport(_homePos, Quaternion.identity);
                _wbAt = now; _waterStep = 7;
                return;
            case 7:
                if (now < _wbAt + 1.5f) return;
                Debug.Log($"[PlayTest] water: out again, under {Underwater.Active} ({Underwater.Amount:0.00}), fog {RenderSettings.fogMode} {RenderSettings.fogStartDistance:0}..{RenderSettings.fogEndDistance:0} m, sky clear {Camera.main.clearFlags}, far {Camera.main.farClipPlane:0}");
                if (_wbCam != null) Object.DestroyImmediate(_wbCam.gameObject);
                _waterStep = 8;
                Finish(t);
                return;
        }
    }

    // the deepest lake bed (or else the harbour) to stand in with the head well under
    static void FindUnderwaterSpot()
    {
        var ter = Terrain.activeTerrain;
        float G(Vector3 q) => ter.SampleHeight(q) + ter.transform.position.y;
        var lake = WaterBody.Bodies.Where(b => b != null && b.kind == WaterBody.Kind.Pond && !b.name.StartsWith("shellhole")).OrderByDescending(b => b.radius).First();
        Vector3 best = default; float deep = 0f;
        for (int i = 0; i < 200; i++)
        {
            float a = i * 2.39996f, r = Mathf.Sqrt(i / 200f) * lake.radius * 0.8f;
            var q = new Vector3(lake.center.x + Mathf.Cos(a) * r, 0f, lake.center.y + Mathf.Sin(a) * r);
            float d = lake.level - G(q);
            if (d > deep) { deep = d; best = q; }
        }
        string where = lake.name;
        if (deep < 2.1f)
        {
            // the lake is too shallow to put a head under: the sea off the harbour
            where = "sea";
            for (float x = 170f; x < 330f; x += 4f)
            {
                var q = new Vector3(x, 0f, 19f);
                float d = WaterBody.SeaLevel - G(q);
                if (d > 2.6f) { best = q; deep = d; break; }
            }
        }
        best.y = G(best) + 0.2f;
        _underPos = best;
        Debug.Log($"[PlayTest] water: under-water spot in the {where} {_underPos:F1} ({deep:0.0} m deep; the lake is {lake.level - G(new Vector3(lake.center.x, 0f, lake.center.y)):0.0} m deep in the middle)");
    }

    static void UnderSnap(WeaponController me, string name)
    {
        var cam = me.Cam;
        var uw = Object.FindAnyObjectByType<Underwater>();
        var gh = Object.FindAnyObjectByType<GameHUD>();
        var cvs = new System.Collections.Generic.List<Canvas>();
        if (uw != null) cvs.AddRange(uw.GetComponentsInChildren<Canvas>());
        if (gh != null) cvs.AddRange(gh.GetComponentsInChildren<Canvas>());
        Debug.Log($"[PlayTest] {name}: eye {cam.transform.position:F1} pitch {-cam.transform.eulerAngles.x:0}, under {Underwater.Active} ({Underwater.Amount:0.00}) in the {Underwater.WaterName}, light {Underwater.Light01:0.00}, fog {RenderSettings.fogMode} {RenderSettings.fogStartDistance:0.0}..{RenderSettings.fogEndDistance:0.0} m colour {RenderSettings.fogColor}, clear {cam.clearFlags}, far {cam.farClipPlane:0}, audio muffle {GameAudio.Underwater:0.00}");
        SnapWithCanvases(cam, name, cvs);
    }

    static void WaterSheet(string name)
    {
        var ter = Terrain.activeTerrain;
        float GroundAt(Vector3 q) => ter.SampleHeight(q) + ter.transform.position.y;
        Vector3 Eye(Vector3 target, Vector3 from, float up) { from.y = Mathf.Max(GroundAt(from) + 1.7f, target.y + up); return from; }
        var shots = new System.Collections.Generic.List<(string what, Vector3 eye, Vector3 target)>();
        var bodies = WaterBody.Bodies.Where(b => b != null).ToList();
        foreach (var pd in bodies.Where(b => b.kind == WaterBody.Kind.Pond && !b.name.StartsWith("shellhole")).OrderByDescending(b => b.radius).Take(2))
        {
            var c = new Vector3(pd.center.x, pd.level, pd.center.y);
            Vector3 best = c; float low = float.MaxValue;          // the shore side with the lowest ground: an open view
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                var e = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (pd.radius * 1.3f + 4f);
                if (GroundAt(e) < low) { low = GroundAt(e); best = e; }
            }
            shots.Add((pd.name, Eye(c, best, 4f), c));
        }
        foreach (var cn in bodies.Where(b => b.kind == WaterBody.Kind.Canal && b.points.Length > 1 && b.levels.Length == b.points.Length))
        {
            int mi = Mathf.Max(1, cn.points.Length / 2);
            Vector2 a = cn.points[mi - 1], b = cn.points[mi], mid = (a + b) * 0.5f, tg = (b - a).normalized, nn = new Vector2(-tg.y, tg.x);
            var c = new Vector3(mid.x, (cn.levels[mi - 1] + cn.levels[mi]) * 0.5f, mid.y);
            var from = c + new Vector3(nn.x, 0f, nn.y) * (cn.halfWidth + 3f) - new Vector3(tg.x, 0f, tg.y) * 3f;
            shots.Add((cn.name, Eye(c, from, 6f), c + new Vector3(tg.x, 0f, tg.y) * 2f));     // from above the banks
        }
        var port = bodies.FirstOrDefault(b => b.kind == WaterBody.Kind.Canal && !b.running && b.points.Length > 1);
        if (port != null)
        {
            Vector2 q = port.points[0], dir = (port.points[0] - port.points[1]).normalized;
            var c = new Vector3(q.x + dir.x * 40f, WaterBody.SeaLevel, q.y + dir.y * 40f);
            shots.Add(("harbour sea", Eye(c, new Vector3(q.x - dir.x * 4f, 0f, q.y - dir.y * 4f), 6f), c));
        }
        var hole = bodies.Where(b => b.kind == WaterBody.Kind.Pond && b.name.StartsWith("shellhole")).OrderByDescending(b => b.radius).FirstOrDefault();
        if (hole != null)
        {
            var c = new Vector3(hole.center.x, hole.level, hole.center.y);
            shots.Add((hole.name, Eye(c, c + new Vector3(hole.radius + 2.5f, 0f, hole.radius + 2.5f), 2.2f), c));
        }

        const int TW = 640, TH = 360, Cols = 3;
        int rows = Mathf.Max(1, (shots.Count + Cols - 1) / Cols);
        var sheet = new Texture2D(TW * Cols, TH * rows, TextureFormat.RGB24, false);
        var rt = new RenderTexture(TW, TH, 24);
        var cam = ShotCam();
        var prev = RenderTexture.active;
        for (int i = 0; i < shots.Count; i++)
        {
            var sh = shots[i];
            cam.transform.position = sh.eye; cam.transform.LookAt(sh.target);
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            sheet.ReadPixels(new Rect(0, 0, TW, TH), (i % Cols) * TW, (rows - 1 - i / Cols) * TH);
            var r = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(m => m.name == sh.what);
            Debug.Log($"[PlayTest] {name} {i}: {sh.what} eye {sh.eye:F0} -> {sh.target:F0}" + (r != null ? $", shader {r.sharedMaterial.shader.name}, bounds y {r.bounds.min.y:0.0}..{r.bounds.max.y:0.0}" : ""));
        }
        RenderTexture.active = prev;
        sheet.Apply();
        System.IO.File.WriteAllBytes("Library/MansLandCmd/" + name + ".png", sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(cam.gameObject);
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
    static (string gun, string optic)[] Sights => SessionState.GetBool(KThermal, false) ? ThermalSights : AllSights;
    static readonly (string gun, string optic)[] ThermalSights =
    {
        ("", "AT_Thermal_1x"), ("", "AT_Thermal_2x"), ("", "AT_Thermal_3x"), ("", "AT_Thermal_4x"), ("", "AT_Thermal_6x"), ("", "AT_Thermal_8x"),
        ("", "AT_Thermal_1x_Red"), ("", "AT_Thermal_4x_Red"), ("", "AT_Thermal_8x_Red"),
        ("", "AT_Thermal_4x"), ("", "AT_Thermal_8x"), ("", "AT_Thermal_4x_Red"), ("", "AT_Thermal_8x_Red"),   // night
    };
    const int ThermalNightFrom = 9;
    static readonly (string gun, string optic)[] AllSights =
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
            bool therm = SessionState.GetBool(KThermal, false);
            if (_sightIdx < 0 || therm) TimeOfDayApplier.Set(therm && k >= ThermalNightFrom ? TimeOfDayApplier.FromName("Night") : 2);
            _sightIdx = k; _sightPhase = 0;
            WeaponController.TestHoldAds = false;
            var look = wc.GetComponent<PlayerLook>();
            if (look != null) look.TestLevel();
            var (gun, optic) = Sights[k];
            if (therm) ThermalTarget(wc, optic);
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
            if (SessionState.GetBool(KThermal, false) && k >= ThermalNightFrom) tag += "_night";
            Snap(wc.Cam, $"sight_{k:00}_{tag}");
            if (SessionState.GetBool(KThermal, false)) SnapScopePicture($"sight_{k:00}_{tag}_scope");
            var g = vm != null ? vm.Gun : null;
            var so = Object.FindAnyObjectByType<ScopeOverlay>();
            string eyeInfo = so != null && g != null && g.SightKind == ScopeOverlay.Kind.Scope
                ? $" eye ({so.EyePx.x:0},{so.EyePx.y:0}) axis ({so.AxisPx.x:0},{so.AxisPx.y:0}) shadow ({so.EyeShadowOffset.x:0},{so.EyeShadowOffset.y:0}) look {wc.LookScale:0.00}" +
                  (g.Thermal ? $" thermal mode {g.ThermalMode} on {so.ThermalOn} hot renderers {so.HotCount} flames {so.FlameCount}" +
                   (_thermalTarget != null && wc.Cam != null ? $" target at view {(Vector2)wc.Cam.WorldToViewportPoint(_thermalTarget.transform.position + Vector3.up * 1.1f):F2} {Vector3.Distance(_thermalTarget.transform.position, wc.transform.position):0} m" : "") : "") : "";
            Debug.Log($"[PlayTest] sight {k:00} {tag}: gun {(g != null ? g.name : "-")} kind {(g != null ? g.SightKind.ToString() : "-")} mag {(g != null ? g.Magnification : 0f):0.#} ads {wc.AdsBlend:0.00} fov {wc.CameraFov:0.0} adsFov {wc.AdsFov:0.0} spread {wc.CurrentSpreadDeg:0.000}{eyeInfo}");
        }
    }

    // Thermal run: the training dummy (or, without one, the nearest bot) stands on the ground straight ahead of the player,
    // facing them, further out for stronger scopes.
    static GameObject _thermalFire; static Health _thermalTarget;

    // terrain trees have no colliders: a tree trunk within `r` metres of the line of sight blocks the view
    static bool TreeInTheWay(Vector3 a, Vector3 b, float r)
    {
        foreach (var t in Terrain.activeTerrains)
        {
            var td = t.terrainData; if (td == null) continue;
            Vector3 o = t.transform.position, size = td.size;
            foreach (var tr in td.treeInstances)
            {
                Vector3 p = o + Vector3.Scale(tr.position, size);
                Vector2 p2 = new Vector2(p.x, p.z), a2 = new Vector2(a.x, a.z), b2 = new Vector2(b.x, b.z);
                Vector2 ab = b2 - a2; float k = Mathf.Clamp01(Vector2.Dot(p2 - a2, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                if (k > 0.03f && k < 0.97f && (a2 + ab * k - p2).sqrMagnitude < r * r) return true;
            }
        }
        return false;
    }
    static void ThermalTarget(WeaponController wc, string optic)
    {
        var all = Object.FindObjectsByType<Health>(FindObjectsSortMode.None).Where(h => h != null && !h.IsDead && h.gameObject != wc.gameObject).ToList();
        var target = all.FirstOrDefault(h => h.GetComponent<BotBrain>() == null && h.GetComponent<PlayerMotor>() == null)
                     ?? all.Where(h => h.GetComponent<BotBrain>() != null).OrderBy(h => (h.transform.position - wc.transform.position).sqrMagnitude).FirstOrDefault();
        if (target == null) { Debug.Log("[PlayTest] thermal: no target to place"); return; }
        int mag = 4; int.TryParse(new string(optic.Where(char.IsDigit).ToArray()), out mag);
        float dist = 7f + 3.4f * Mathf.Max(1, mag);
        // turn the player to the most open direction (longest clear view at eye height, ground not far below)
        Vector3 eye0 = wc.transform.position + Vector3.up * 1.6f;
        float bestYaw = wc.transform.eulerAngles.y, best = -1f;
        for (int i = 0; i < 36; i++)
        {
            float yaw = i * 10f;
            Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float free = Physics.Raycast(eye0, d, out var h, 60f) ? h.distance : 60f;
            if (free < dist + 4f) continue;
            Vector3 at = eye0 + d * dist;
            if (!Physics.Raycast(at + Vector3.up * 5f, Vector3.down, out var g, 30f) || Mathf.Abs(g.point.y - wc.transform.position.y) > 3f) continue;
            if (TreeInTheWay(eye0, at, 1.4f) || TreeInTheWay(eye0, at + Vector3.Cross(Vector3.up, d) * 2.2f, 1.4f)) continue;
            if (free > best) { best = free; bestYaw = yaw; }
        }
        wc.transform.rotation = Quaternion.Euler(0f, bestYaw, 0f);
        Vector3 fwd = wc.transform.forward; fwd.y = 0f; fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
        Vector3 p = wc.transform.position + fwd * dist;
        foreach (var hit in Physics.RaycastAll(p + Vector3.up * 40f, Vector3.down, 90f).OrderBy(h => h.distance))
            if (hit.collider.GetComponentInParent<Health>() == null) { p = hit.point; break; }
        // a camp fire burning 2.2 m to the dummy's side, so the shots show fire too
        var env = EnvCatalog.I;
        var firePrefab = env != null && env.fireMedium != null ? env.fireMedium.FirstOrDefault(f => f != null) : null;
        if (firePrefab != null)
        {
            if (_thermalFire == null) _thermalFire = Object.Instantiate(firePrefab);
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            Vector3 fp = p + side * 2.2f;
            if (Physics.Raycast(fp + Vector3.up * 5f, Vector3.down, out var fg, 20f)) fp = fg.point;
            _thermalFire.transform.position = fp;
        }
        _thermalTarget = target;
        var agent = target.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(p); else target.transform.position = p;
        target.transform.rotation = Quaternion.LookRotation(-fwd);
        bool clear = !Physics.Linecast(wc.Cam != null ? wc.Cam.transform.position : wc.transform.position + Vector3.up * 1.6f, p + Vector3.up * 1.2f, out var block)
                     || block.collider.GetComponentInParent<Health>() == target;
        Debug.Log($"[PlayTest] thermal: {target.name} placed {dist:0} m ahead for {optic} (line of sight {(clear ? "clear" : "blocked by " + block.collider.name)})");
    }

    // Thermal run: the scope picture exactly as the player sees it inside the eyepiece (scope camera through the thermal
    // material), without the game camera's post-processing that the full-screen snap puts over the overlay.
    static void SnapScopePicture(string name)
    {
        var so = Object.FindAnyObjectByType<ScopeOverlay>();
        var sc = so != null ? so.GetComponentInChildren<Camera>() : null;
        if (sc == null || sc.targetTexture == null) return;
        var cat = WeaponCatalog.I;
        var vm = Object.FindObjectsByType<ViewModel>(FindObjectsSortMode.None).FirstOrDefault(v => v.Gun != null);
        var mat = vm != null && vm.Gun.ThermalMode == 2 ? cat.thermalViewRed : cat.thermalView;
        sc.Render();
        var src = sc.targetTexture;
        var rt = RenderTexture.GetTemporary(src.width, src.height, 0);
        Graphics.Blit(src, rt, mat);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        System.IO.File.WriteAllBytes("Library/MansLandCmd/" + name + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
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
        Time.timeScale = 1f;
        SessionState.SetBool(KActive, false);
        WeaponController.TestHoldAds = false;
        PlayerMotor.TestNoInput = false;
        if (SessionState.GetBool(KFx, false) || SessionState.GetBool(KHud, false) || SessionState.GetBool(KSteps, false)) RoomSettings.Bots = true;      // the FX / HUD / steps runs switched them off
        PlayerMotor.TestMove = Vector2.zero; PlayerMotor.TestSprint = false;
        string scene = SceneManager.GetActiveScene().name;
        Debug.Log($"[PlayTest] end after {t:0}s  scene={scene}  hosted={SessionState.GetBool(KHosted, false)}  skies={SessionState.GetInt(KTod, 0)}  errors={SessionState.GetInt(KErr, 0)}");
        if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
    }
}
