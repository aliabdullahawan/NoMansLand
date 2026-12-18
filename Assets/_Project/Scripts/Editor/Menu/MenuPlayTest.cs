using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Opens every menu screen by itself and takes a picture of each (Library/MansLandCmd/ui_*.png), logging "[UiTest]" lines
// and every error. Run from the watcher: "Tools/NoMansLand/UI/Test Settings" etc.
[InitializeOnLoad]
public static class MenuPlayTest
{
    const string KRun = "MLUI_run", KErr = "MLUI_err";
    static IEnumerator _it; static float _wait; static double _started;

    [MenuItem("Tools/NoMansLand/UI/Test Settings")] static void A() => Begin("settings", "Assets/_Project/Scenes/MainMenu.unity");
    [MenuItem("Tools/NoMansLand/UI/Test Menus")] static void B() => Begin("menus", "Assets/_Project/Scenes/Boot.unity");
    [MenuItem("Tools/NoMansLand/UI/Test Main Menu And Save Still")] static void C() => Begin("still", "Assets/_Project/Scenes/MainMenu.unity");
    [MenuItem("Tools/NoMansLand/UI/Test Soldier Poses")] static void D() => Begin("poses", "Assets/_Project/Scenes/MainMenu.unity");
    // as a phone (touch HUD, phone settings), then the graphics levels in a match; the simulate switch is put back after
    [MenuItem("Tools/NoMansLand/Mobile/Test Phone And Graphics Levels")] static void E()
    {
        SessionState.SetBool("NML_SimWas", EditorPrefs.GetBool("NML_SimulatePhone", false));
        EditorPrefs.SetBool("NML_SimulatePhone", true);
        Begin("phone", "Assets/_Project/Scenes/Boot.unity");
    }
    [MenuItem("Tools/NoMansLand/UI/Test Play From Menu Scene")] static void H() => Begin("menuboot", "Assets/_Project/Scenes/MainMenu.unity");
    [MenuItem("Tools/NoMansLand/UI/Test Armory Weapons")] static void G() => Begin("weapons", "Assets/_Project/Scenes/Boot.unity");
    [MenuItem("Tools/NoMansLand/Mobile/Test PC Graphics Levels")] static void F()
    {
        SessionState.SetBool("NML_SimWas", EditorPrefs.GetBool("NML_SimulatePhone", false));
        EditorPrefs.SetBool("NML_SimulatePhone", false);
        Begin("pclevels", "Assets/_Project/Scenes/Boot.unity");
    }

    static MenuPlayTest()
    {
        EditorApplication.update += Tick;
        Application.logMessageReceived += (msg, stack, type) =>
        {
            if (SessionState.GetString(KRun, "") == "" || !EditorApplication.isPlaying) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("[MCP Unity]") || msg.Contains("Licensing::") || msg.Contains("AssistantPerf")) return;
            SessionState.SetInt(KErr, SessionState.GetInt(KErr, 0) + 1);
            if (SessionState.GetInt(KErr, 0) <= 8) Debug.Log("[UiTest] error: " + msg + "\n" + stack);
        };
    }

    static void Begin(string run, string scene)
    {
        if (EditorApplication.isPlaying) return;
        EditorSceneManager.OpenScene(scene);
        SessionState.SetString(KRun, run); SessionState.SetInt(KErr, 0);
        // menu-only tests stay in the menu scene; everything else starts from Boot like the game
        SessionState.SetBool("MLUI_menuOnly", scene.EndsWith("MainMenu.unity") && run != "menuboot");
        Debug.Log("[UiTest] begin " + run);
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        string run = SessionState.GetString(KRun, "");
        if (run == "" || !EditorApplication.isPlaying || EditorApplication.isPaused) { _it = null; return; }
        Application.runInBackground = true;
        EditorApplication.QueuePlayerLoopUpdate();
        if (_it == null) { _it = Script(run); _wait = Time.realtimeSinceStartup + 3f; _started = EditorApplication.timeSinceStartup; }
        if (Time.realtimeSinceStartup < _wait) return;
        bool more = false;
        try { more = _it.MoveNext(); } catch (System.Exception e) { Debug.LogException(e); }
        if (more && EditorApplication.timeSinceStartup - _started < (run == "phone" || run == "pclevels" ? 900 : 400)) { _wait = Time.realtimeSinceStartup + (_it.Current is float f ? f : 0f); return; }
        Debug.Log($"[UiTest] end {run}, errors={SessionState.GetInt(KErr, 0)}");
        SessionState.SetString(KRun, ""); _it = null;
        EditorApplication.isPlaying = false;
    }

    static void Log(string s) => Debug.Log("[UiTest] " + s);
    static void Shot(string n) => ScreenCapture.CaptureScreenshot("Library/MansLandCmd/ui_" + n + ".png");

    static IEnumerator Script(string run)
    {
        Log("screen " + Screen.width + "x" + Screen.height);
        if (run == "settings")
        {
            var root = MenuRoot.Ensure();
            var s = root.Push<SettingsScreen>();
            yield return 1f;
            var tabs = (W.Tabs)typeof(SettingsScreen).GetField("_tabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(s);
            var subF = typeof(SettingsScreen).GetField("_sub", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            for (int t = 0; t < 6; t++)
            {
                tabs.Set(t);
                yield return 0.6f;
                var sub = (W.Tabs)subF.GetValue(s);
                int subs = sub != null ? sub.items.Count : 1;
                for (int k = 0; k < subs; k++)
                {
                    if (sub != null) { sub.Set(k); yield return 0.6f; }
                    // focus the second row so the focus look is in the picture
                    var sels = s.GetComponentsInChildren<UiSel>();
                    var rows = new List<UiSel>();
                    foreach (var x in sels) if (x.name.StartsWith("Row ")) rows.Add(x);
                    if (rows.Count > 1) EventSystem.current.SetSelectedGameObject(rows[1].gameObject);
                    yield return 0.4f;
                    Shot("set_" + t + "_" + k);
                    Log("tab " + t + "." + k + " rows " + rows.Count);
                    yield return 0.5f;
                }
            }
            // the PlayStation drawing too
            int glyphs = GameSettings.Data.padGlyphs;
            GameSettings.Data.padGlyphs = 2;
            tabs.Set(2); yield return 0.6f;
            ((W.Tabs)subF.GetValue(s)).Set(1); yield return 0.9f;
            Shot("set_2_1_ps");
            yield return 0.5f;
            GameSettings.Data.padGlyphs = glyphs;
            // a drop-down list and a dialog
            tabs.Set(3);
            yield return 0.6f;
            foreach (var x in s.GetComponentsInChildren<UiSel>()) if (x.name == "Row Shadow Quality") { x.onClick(); break; }
            yield return 0.4f;
            Shot("set_popup");
            yield return 0.4f;
            Popup.Close();
            s.Back();
            yield return 0.4f;
            Shot("set_dialog");
            yield return 0.4f;
        }
        else if (run == "menus")
        {
            foreach (var x in Menus()) yield return x;
        }
        else if (run == "phone" || run == "pclevels")
        {
            foreach (var x in Phone(run == "phone")) yield return x;
            EditorPrefs.SetBool("NML_SimulatePhone", SessionState.GetBool("NML_SimWas", false));
        }
        else if (run == "menuboot")
        {
            float t0 = Time.realtimeSinceStartup;
            while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 40f)
            {
                var boot = MenuRoot.I != null ? MenuRoot.I.Top as BootScreen : null;
                if (boot != null && Field<bool>(boot, "_ready")) boot.Continue();
                var notice = MenuRoot.I != null ? MenuRoot.I.Top as NoticeScreen : null;
                if (notice != null) Call(notice, "Accept");
                yield return 0.5f;
            }
            Log("main: " + Top() + " network " + (Mirror.NetworkManager.singleton != null));
            RoomSettings.Mode = "TDM"; RoomSettings.MaxHumans = 10; RoomSettings.Sector = "Trenches"; RoomSettings.Bots = true; RoomSettings.MapIndex = 0;
            if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) RoomSettings.PlayerName = "Tester";
            var play = MenuRoot.I.Push<PlayScreen>();
            yield return 0.8f;
            SetStatic(typeof(PlayScreen), "_lan", true);
            Call(play, "Create");
            t0 = Time.realtimeSinceStartup;
            while (!(MenuRoot.I.Top is LobbyScreen) && Time.realtimeSinceStartup - t0 < 15f) yield return 0.25f;
            Log("room: " + Top() + " inRoom " + RoomFlow.InRoom);
            yield return 1f;
            Shot("mb_lobby");
            yield return 0.5f;
            Lobby.Leave();
            yield return 2f;
        }
        else if (run == "weapons")
        {
            float t0 = Time.realtimeSinceStartup;
            while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 40f)
            {
                var boot = MenuRoot.I != null ? MenuRoot.I.Top as BootScreen : null;
                if (boot != null && Field<bool>(boot, "_ready")) boot.Continue();
                var notice = MenuRoot.I != null ? MenuRoot.I.Top as NoticeScreen : null;
                if (notice != null) Call(notice, "Accept");
                yield return 0.5f;
            }
            Log("main: " + Top());
            ArmoryScreen.StartTab = 1;
            var arm = MenuRoot.I.Push<ArmoryScreen>();
            yield return 2f;
            Shot("w_armory");
            yield return 0.5f;
            var cat = WeaponCatalog.I;
            var gun = cat.primaries[Mathf.Min(5, cat.primaries.Length - 1)];
            Call(arm, "ViewGun", gun);
            yield return 1.5f;
            Shot("w_armory_gun");
            yield return 0.5f;
            Call(arm, "Modify");
            yield return 2f;
            Log("gunsmith: " + Top());
            Shot("w_gunsmith");
            yield return 0.5f;
            var gs = MenuRoot.I.Top;
            // pick the optic slot, then the third choice
            Call(gs, "PickSlot", 0, false);
            yield return 0.5f;
            var opts = Field<List<W.Row>>(gs, "_opts");
            Log("optic choices " + opts.Count);
            if (opts.Count > 2) opts[2].sel.onClick();
            yield return 1.5f;
            Shot("w_gunsmith_mod");
            yield return 0.5f;
            Call(gs, "PickSlot", 1, false);
            yield return 0.4f;
            opts = Field<List<W.Row>>(gs, "_opts");
            if (opts.Count > 1) opts[1].sel.onClick();
            yield return 1.2f;
            Shot("w_gunsmith_mod2");
            yield return 0.5f;
            MenuRoot.I.Pop();          // leaves without saving (the test keeps the saved build)
            yield return 1f;
            Log("back: " + Top());
            Shot("w_armory_back");
            yield return 0.5f;
            var tabs = Field<W.Tabs>(arm, "_tabs");
            tabs.Set(0);
            yield return 1.5f;
            Shot("w_soldier_tab");
        }
        else if (run == "poses")
        {
            foreach (var x in Poses()) yield return x;
        }
        else if (run == "still")
        {
            foreach (var x in Still()) yield return x;
        }
    }

    static T Field<T>(object o, string name) =>
        (T)o.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static).GetValue(o);
    static void SetStatic(System.Type t, string name, object v) =>
        t.GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, v);
    static void Call(object o, string name, params object[] args) =>
        o.GetType().GetMethod(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Invoke(o, args.Length == 0 ? null : args);
    static string Top() => MenuRoot.I != null && MenuRoot.I.Top != null ? MenuRoot.I.Top.GetType().Name : "none";

    static IEnumerable<object> Phone(bool phone)
    {
        string px = phone ? "p_" : "pc_";
        float t0 = Time.realtimeSinceStartup;
        // Boot: press past the title and the notice
        while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 40f)
        {
            var boot = MenuRoot.I != null ? MenuRoot.I.Top as BootScreen : null;
            if (boot != null && Field<bool>(boot, "_ready")) boot.Continue();
            var notice = MenuRoot.I != null ? MenuRoot.I.Top as NoticeScreen : null;
            if (notice != null) Call(notice, "Accept");
            yield return 0.5f;
        }
        Log("main menu: " + Top());
        var keep = GameSettings.Data.Copy();
        Log("touch on " + TouchInput.On + " mobile " + GraphicsLevels.Mobile + " recommended " + GraphicsLevels.Names[GraphicsLevels.Recommended()]);
        if (phone)
        {
            SettingsScreen.StartTab = 3;
            MenuRoot.I.Push<SettingsScreen>();
            yield return 1.5f;
            Shot(px + "gfx");
            yield return 0.5f;
            var tabs = Field<W.Tabs>(MenuRoot.I.Top, "_tabs");
            tabs.Set(6);
            yield return 1f;
            Shot(px + "touch");
            yield return 0.5f;
            TouchLayoutScreen.Target = GameSettings.Data.Copy();
            MenuRoot.I.Push<TouchLayoutScreen>();
            yield return 1f;
            TouchHud.Selected = 1;
            Call(MenuRoot.I.Top, "Paint");
            yield return 0.6f;
            Shot(px + "layout");
            yield return 0.5f;
            MenuRoot.I.Pop(); yield return 0.5f;
            MenuRoot.I.Pop(); yield return 0.8f;
            Log("back at " + Top());
        }

        // a LAN room, straight into the match
        RoomSettings.Mode = "TDM"; RoomSettings.MaxHumans = 10; RoomSettings.Sector = "Old Town"; RoomSettings.Bots = true; RoomSettings.MapIndex = 0;
        if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) RoomSettings.PlayerName = "Tester";
        var play = MenuRoot.I.Push<PlayScreen>();
        yield return 0.8f;
        SetStatic(typeof(PlayScreen), "_lan", true);
        Call(play, "Create");
        t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I.Top is LobbyScreen) && Time.realtimeSinceStartup - t0 < 15f) yield return 0.25f;
        RoomFlow.StartMatch(1f);
        t0 = Time.realtimeSinceStartup;
        while ((Mirror.NetworkClient.localPlayer == null || MenuRoot.Covers) && Time.realtimeSinceStartup - t0 < 150f) yield return 0.25f;
        yield return 4f;
        Log("in match: player " + (Mirror.NetworkClient.localPlayer != null) + " touch HUD " + TouchHud.Shown + " touch active " + TouchInput.Active
            + " (off by: " + TouchInput.LastOther + ") pad " + (UnityEngine.InputSystem.Gamepad.current != null ? UnityEngine.InputSystem.Gamepad.current.displayName : "none")
            + " captured " + GameInput.Captured + " menu " + GameInput.MenuOpen + " covers " + MenuRoot.Covers + " watched " + DetailCuller.Watched);
        Shot(px + "ingame");
        yield return 0.5f;

        // the levels: same view, frame time over 3 s each (the editor is slower than a build: compare, do not read as FPS)
        foreach (int lvl in new[] { 0, 2, 4, 6, 8 })
        {
            GraphicsLevels.Fill(GameSettings.Data, lvl);
            SettingsApply.All(GameSettings.Data);
            yield return 1.5f;
            int frames = 0; float start = Time.realtimeSinceStartup;
            int f0 = Time.frameCount;
            var rb = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count");
            var rs = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var rt = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            var rc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Shadow Casters Count");
            yield return 1.5f;
            long sb = rb.LastValue, ss = rs.LastValue, st = rt.LastValue, sc = rc.LastValue;
            rb.Dispose(); rs.Dispose(); rt.Dispose(); rc.Dispose();
            frames = Time.frameCount - f0;
            float ms = (Time.realtimeSinceStartup - start) * 1000f / Mathf.Max(1, frames);
            var cam = Camera.main;
            Log("level " + GraphicsLevels.Names[lvl] + ": " + ms.ToString("0.0") + " ms/frame, batches " + sb + ", set-pass " + ss
                + ", tris " + (st / 1000) + "k, shadow casters " + sc + ", far " + (cam != null ? cam.farClipPlane.ToString("0") : "-")
                + ", shadows " + QualitySettings.shadowDistance + "/" + (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.shadowDistance
                + ", lod " + QualitySettings.lodBias + ", mip " + QualitySettings.globalTextureMipmapLimit + ", fog end " + RenderSettings.fogEndDistance.ToString("0"));
            Shot(px + "lvl" + lvl);
            yield return 0.6f;
        }
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(keep), GameSettings.Data);
        SettingsApply.All(GameSettings.Data);
        Lobby.Leave();
        yield return 3f;
        Log("left: " + Top());
    }

    // the booth soldier at four turns, aiming and at low ready: Library/MansLandCmd/pose_<low>_<yaw>.png
    static IEnumerable<object> Poses()
    {
        yield return 3f;
        var booth = SoldierBooth.Open(600, 800);
        booth.Show(1, 0, WeaponCatalog.I != null && WeaponCatalog.I.primaries.Length > 0 ? WeaponCatalog.I.primaries[0] : null);
        yield return 1f;
        var body = Field<SoldierBody>(booth, "_body");
        foreach (float low in new[] { 0f, 1f })
            foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
            {
                if (body != null) body.lowReady = low;
                SetField(booth, "_yaw", yaw); SetField(booth, "_yawGoal", yaw);
                yield return 1.2f;
                var rt = SoldierBooth.Texture;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                System.IO.File.WriteAllBytes("Library/MansLandCmd/pose_" + (int)low + "_" + (int)yaw + ".png", tex.EncodeToPNG());
                Object.Destroy(tex);
            }
        Log("poses saved, body " + (body != null));
        SoldierBooth.Close();
    }

    static void SetField(object o, string name, object v)
    {
        var f = o.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        if (f != null) f.SetValue(o, v);
    }

    // the main menu over the 3D set, then the set alone saved as the photo the lowest graphics levels show
    static IEnumerable<object> Still()
    {
        float t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 15f) yield return 0.2f;
        Log("main menu " + Top() + " set " + (MenuSet.I != null) + " 3D " + MenuStage.Has3D + " preset " + GameSettings.Data.preset);
        yield return 4f;
        if (MenuSet.I != null)
        {
            var sp = MenuSet.I.soldierSpot; var sb = sp != null ? sp.GetComponentInChildren<SoldierBody>() : null;
            Log("yaw cam " + MenuSet.I.cam.transform.eulerAngles.y.ToString("0") + " spot " + (sp != null ? sp.eulerAngles.y.ToString("0") : "-")
                + " body " + (sb != null ? sb.transform.eulerAngles.y.ToString("0") : "-")
                + " model " + (sb != null && sb.transform.childCount > 0 ? sb.transform.GetChild(0).eulerAngles.y.ToString("0") : "-")
                + " anim " + (sb != null && sb.GetComponentInChildren<Animator>() != null ? sb.GetComponentInChildren<Animator>().transform.eulerAngles.y.ToString("0") : "-"));
        }
        Shot("s_main");
        yield return 0.6f;
        var set = MenuSet.I;
        if (set == null || set.cam == null) { Log("no set"); yield break; }
        var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 };
        // the photo is the place only: the soldier the player picks is not in it
        if (set.soldierSpot != null) set.soldierSpot.gameObject.SetActive(false);
        set.cam.targetTexture = rt;
        set.cam.Render();
        if (set.soldierSpot != null) set.soldierSpot.gameObject.SetActive(true);
        RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        set.cam.targetTexture = null;
        System.IO.File.WriteAllBytes("Library/MansLandCmd/MenuStill.jpg", tex.EncodeToJPG(90));
        Object.Destroy(tex); rt.Release(); Object.Destroy(rt);
        Log("still saved");
        yield return 0.5f;
        // the armory (soldier booth) and the waiting-room view of the set
        MenuRoot.I.Push<ArmoryScreen>();
        yield return 3f;
        Shot("s_armory");
        yield return 0.6f;
        MenuRoot.I.Pop();
        yield return 0.5f;
        MenuStage.Show(MenuStage.View.Lobby);
        foreach (var g in MenuRoot.I.GetComponentsInChildren<Canvas>()) g.enabled = false;
        yield return 3f;
        Shot("s_lobbyview");
        yield return 0.6f;
        foreach (var g in MenuRoot.I.GetComponentsInChildren<Canvas>()) g.enabled = true;
        // a low graphics level: the photo instead of the live set (only in memory, nothing saved)
        int was = GameSettings.Data.preset;
        GameSettings.Data.preset = 1;
        MenuStage.Show(MenuStage.View.Main);
        yield return 1.5f;
        Log("low: 3D " + MenuStage.Has3D + " cam " + (set.cam != null && set.cam.enabled) + " live " + (set.live != null && set.live.activeSelf));
        Shot("s_low");
        yield return 0.6f;
        GameSettings.Data.preset = was;
        MenuStage.Show(MenuStage.View.Main);
        yield return 1f;
        Log("back: 3D " + MenuStage.Has3D + " cam " + (set.cam != null && set.cam.enabled));
    }

    // the whole way: boot -> notice -> main menu -> play (3 pages) -> armory -> LAN room -> start -> loading -> match -> leave
    static IEnumerable<object> Menus()
    {
        float t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I != null && MenuRoot.I.Top is BootScreen) && Time.realtimeSinceStartup - t0 < 10f) yield return 0.2f;
        Log("top " + Top());
        yield return 1.2f;
        Shot("m_boot_a");
        yield return 0.5f;
        var boot = MenuRoot.I.Top as BootScreen;
        t0 = Time.realtimeSinceStartup;
        while (boot != null && !Field<bool>(boot, "_ready") && Time.realtimeSinceStartup - t0 < 20f) yield return 0.25f;
        Log("boot ready after " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " s, online " + Lobby.Online);
        yield return 1.0f;
        Shot("m_boot_b");
        yield return 0.5f;
        bool notice = GameSettings.Data.notice;
        boot.Continue();
        yield return 1.2f;
        Log("after continue: " + Top());
        if (MenuRoot.I.Top is NoticeScreen ns)
        {
            yield return 1.5f;
            Shot("m_notice");
            yield return 0.5f;
            Call(ns, "Accept");
        }
        t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 20f) yield return 0.25f;
        Log("main menu: " + Top() + " scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " 3D " + MenuStage.Has3D);
        yield return 1.5f;
        Shot("m_main");
        yield return 0.5f;

        // play: create room (capture, 20 players), browser, LAN page
        string mode = RoomSettings.Mode; int max = RoomSettings.MaxHumans; string sector = RoomSettings.Sector;
        RoomSettings.Mode = "Capture"; RoomSettings.MaxHumans = 20; RoomSettings.Sector = "Oasis";
        var play = MenuRoot.I.Push<PlayScreen>();
        yield return 1.2f;
        Shot("m_play_create");
        yield return 0.5f;
        var tabs = Field<W.Tabs>(play, "_tabs");
        tabs.Set(1); yield return 2.5f;
        Shot("m_play_browser");
        yield return 0.5f;
        tabs.Set(2); yield return 1.0f;
        Shot("m_play_lan");
        yield return 0.5f;
        tabs.Set(0); yield return 0.6f;
        RoomSettings.Mode = "Warfare"; RoomSettings.Normalize();
        tabs.Set(0); yield return 0.8f;
        Shot("m_play_warfare");
        yield return 0.5f;
        MenuRoot.I.Pop();
        RoomSettings.Mode = mode; RoomSettings.MaxHumans = max; RoomSettings.Sector = sector;
        yield return 0.6f;

        // armory: own choice, then another soldier
        int skin = RoomSettings.Skin;
        var arm = MenuRoot.I.Push<ArmoryScreen>();
        yield return 2.5f;
        Shot("m_armory");
        yield return 0.5f;
        RoomSettings.Skin = 4; Call(arm, "Refresh");
        yield return 2.0f;
        Shot("m_armory_4");
        yield return 0.5f;
        RoomSettings.Skin = skin; Call(arm, "Refresh");
        MenuRoot.I.Pop();
        yield return 0.8f;
        Shot("m_main_back");
        yield return 0.5f;

        // a LAN room: TDM in Trenches, bots on
        RoomSettings.Mode = "TDM"; RoomSettings.MaxHumans = 10; RoomSettings.Sector = "Trenches"; RoomSettings.Bots = true; RoomSettings.MapIndex = 0;
        if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) RoomSettings.PlayerName = "Tester";
        var p2 = MenuRoot.I.Push<PlayScreen>();
        yield return 0.8f;
        SetStatic(typeof(PlayScreen), "_lan", true);
        Call(p2, "Create");
        t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I.Top is LobbyScreen) && Time.realtimeSinceStartup - t0 < 15f) yield return 0.25f;
        Log("room: " + Top() + " inRoom " + RoomFlow.InRoom + " lan " + Lobby.Lan + " port " + TransportSelector.Port);
        yield return 1.5f;
        Shot("m_lobby");
        yield return 0.5f;
        RoomFlow.StartMatch(3f);
        yield return 1.2f;
        Shot("m_lobby_count");
        yield return 0.5f;
        t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I.Top is LoadingScreen) && Time.realtimeSinceStartup - t0 < 10f) yield return 0.05f;
        Log("loading: " + Top());
        yield return 0.6f;
        Shot("m_loading_a");
        yield return 0.5f;
        bool b = false;
        t0 = Time.realtimeSinceStartup;
        while (MenuRoot.I.Top is LoadingScreen && Time.realtimeSinceStartup - t0 < 120f)
        {
            if (!b && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MainMenu") { b = true; Shot("m_loading_b"); }
            yield return 0.1f;
        }
        Log("in match after " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " s: top " + Top() + " scene " +
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " player " + (Mirror.NetworkClient.localPlayer != null));
        yield return 3f;
        Shot("m_ingame");
        yield return 1f;
        // leave: back to the main menu
        Lobby.Leave();
        t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 40f) yield return 0.25f;
        Log("after leave: " + Top() + " scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        yield return 2f;
        Shot("m_main_after");
        yield return 0.5f;
        RoomSettings.Mode = mode; RoomSettings.MaxHumans = max; RoomSettings.Sector = sector;
        yield return 0.5f;
    }
}
