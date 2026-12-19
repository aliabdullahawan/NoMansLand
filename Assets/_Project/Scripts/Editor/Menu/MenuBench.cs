using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

// Benchmark: a LAN bot match at one graphics level, the view turning slowly all the way round.
// Logs frame time (CPU main / render thread / GPU), draw work, garbage, and the costliest profiler
// markers on the main and render threads, so optimisation goes where the time really goes.
// The editor adds its own cost: compare runs with each other, do not read them as build FPS.
public static partial class MenuPlayTest
{
    const string KBenchLevel = "NML_BenchLevel";

    [MenuItem("Tools/NoMansLand/Perf/Benchmark HIGH (PC)")] static void BenchHigh() => BenchStart(4);
    [MenuItem("Tools/NoMansLand/Perf/Benchmark VERY LOW (PC)")] static void BenchLow() => BenchStart(0);
    [MenuItem("Tools/NoMansLand/Perf/Benchmark MAX (PC)")] static void BenchMax() => BenchStart(8);
    [MenuItem("Tools/NoMansLand/Perf/Benchmark HIGH (Phone settings)")] static void BenchPhone() => BenchStart(4, true);

    [MenuItem("Tools/NoMansLand/Perf/LOD Look Shots (Phone settings)")] static void LookStart() { SessionState.SetBool("NML_BenchLook", true); BenchStart(4, true); }
    [MenuItem("Tools/NoMansLand/Look/Look Tour HIGH ULTRA MAX (PC)")] static void TourPc() { SessionState.SetBool("NML_Tour", true); BenchStart(4, false); }
    [MenuItem("Tools/NoMansLand/Look/Look Tour HIGH ULTRA MAX (Phone)")] static void TourPhone() { SessionState.SetBool("NML_Tour", true); BenchStart(4, true); }

    // every graphics level in one match (Old Town, the same spot, a 6 s spin each): bench_all[_phone].txt + a picture per level
    [MenuItem("Tools/NoMansLand/Perf/Benchmark ALL Levels quick (PC)")] static void BenchAllPc() { SessionState.SetBool("NML_BenchAll", true); BenchStart(4, false); }
    [MenuItem("Tools/NoMansLand/Perf/Benchmark ALL Levels quick (Phone settings)")] static void BenchAllPhone() { SessionState.SetBool("NML_BenchAll", true); BenchStart(4, true); }

    static IEnumerable<object> AllLevels(string sector, StringBuilder report)
    {
        var player = Mirror.NetworkClient.localPlayer != null ? Mirror.NetworkClient.localPlayer.transform : null;
        var look = player != null ? player.GetComponent<PlayerLook>() : null;
        if (look != null) look.TestLevel();
        float yaw0 = player != null ? player.eulerAngles.y : 0f;
        bool phone = SessionState.GetBool("NML_BenchPhone", false);
        UnityEngine.Profiling.Profiler.enabled = true;        // the render counters (batches) need the profiler on
        ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true;
        report.AppendLine("level | fps (wall) | frame ms | cpu main median | gpu median | gpu p95 | tris avg | batches avg | render scale | " + Screen.width + "x" + Screen.height + (phone ? " phone settings" : " PC"));
        for (int level = 0; level < GraphicsLevels.Names.Length; level++)
        {
            GraphicsLevels.Fill(GameSettings.Data, level);
            GameSettings.Data.fpsLimit = 0; GameSettings.Data.vsync = false;
            SettingsApply.All(GameSettings.Data);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            if (player != null) player.rotation = Quaternion.Euler(0f, yaw0, 0f);
            yield return 4f;                                   // shaders of the new level compiled, streaming settled
            ScreenCapture.CaptureScreenshot("Library/MansLandCmd/ui_benchall_" + (phone ? "p" : "pc") + "_" + level + ".png");
            yield return 0.5f;
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            const float seconds = 6f;
            float start = Time.realtimeSinceStartup; int f0 = Time.frameCount, lastFrame = -1, n = 0;
            long sumT = 0, sumB = 0;
            var cpu = new List<float>(); var gpu = new List<float>(); var timings = new FrameTiming[1];
            while (Time.realtimeSinceStartup - start < seconds)
            {
                float t = (Time.realtimeSinceStartup - start) / seconds;
                if (player != null) player.rotation = Quaternion.Euler(0f, yaw0 + t * 360f, 0f);
                if (Time.frameCount != lastFrame)
                {
                    lastFrame = Time.frameCount;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0) { cpu.Add((float)timings[0].cpuMainThreadFrameTime); gpu.Add((float)timings[0].gpuFrameTime); }
                    sumT += tris.LastValue; sumB += batches.LastValue; n++;
                }
                yield return 0f;
            }
            int frames = Mathf.Max(1, Time.frameCount - f0);
            float wall = (Time.realtimeSinceStartup - start) * 1000f / frames;
            tris.Dispose(); batches.Dispose(); n = Mathf.Max(1, n);
            string P(List<float> l, float q) { var s = l.Where(v => v > 0f).OrderBy(v => v).ToList(); return s.Count == 0 ? "-" : s[Mathf.Clamp((int)(q * s.Count), 0, s.Count - 1)].ToString("0.00"); }
            string line = GraphicsLevels.Names[level] + " | " + (1000f / wall).ToString("0") + " | " + wall.ToString("0.00") + " | " + P(cpu, .5f) + " | " + P(gpu, .5f) + " | " + P(gpu, .95f)
                          + " | " + (sumT / n / 1000) + "k | " + (sumB / n) + " | " + GameSettings.Data.renderScale.ToString("0.00");
            report.AppendLine(line);
            Log("benchall " + line);
        }
        ProfilerDriver.enabled = false;
    }

    [MenuItem("Tools/NoMansLand/Perf/MAX Cost Check (PC)")] static void MaxCostPc() { SessionState.SetBool("NML_MaxCost", true); BenchStart(8, false); }

    // MAX at dusk with one thing at a time set one step lower: which option costs the frame time
    static IEnumerable<object> MaxCost(string sector, StringBuilder report)
    {
        TimeOfDayApplier.Set(TimeOfDayApplier.FromName("Dusk"));
        var tests = new (string name, System.Action<SettingsData> change)[]
        {
            ("MAX as is", d => { }),
            ("anti-aliasing 4 (MSAA 4x)", d => d.antiAliasing = 4),
            ("anti-aliasing 3", d => d.antiAliasing = 3),
            ("lighting 3", d => d.lighting = 3),
            ("lighting 2", d => d.lighting = 2),
            ("grass 3", d => d.grass = 3),
            ("lod 3", d => d.lod = 3),
            ("shadows 3", d => d.shadows = 3),
            ("ambient occlusion off", d => d.ambientOcclusion = false),
            ("volumetric fog off", d => d.volumetricFog = false),
            ("MAX again", d => { }),
        };
        foreach (var (name, change) in tests)
        {
            GraphicsLevels.Fill(GameSettings.Data, 8);
            change(GameSettings.Data);
            GameSettings.Data.fpsLimit = 0; GameSettings.Data.vsync = false;
            SettingsApply.All(GameSettings.Data);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return 2f;
            int f0 = Time.frameCount; float s0 = Time.realtimeSinceStartup;
            yield return 3f;
            float ms = (Time.realtimeSinceStartup - s0) * 1000f / Mathf.Max(1, Time.frameCount - f0);
            int shadowLights = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled && l.type != LightType.Directional && l.shadows != LightShadows.None) shadowLights++;
            report.AppendLine(sector + " dusk " + name + ": " + ms.ToString("0.0") + " ms/frame (wall)  shadowed lamps " + shadowLights);
            Log("maxcost " + sector + " " + name + " " + ms.ToString("0.0"));
        }
    }

    // which textures fill the memory (the editor builds for Android: phone formats a PC graphics card cannot read
    // may be kept uncompressed in the editor only)
    static void LogTextureMemory(string sector)
    {
        long total = 0; int n = 0;
        var byFormat = new Dictionary<string, (int n, long bytes)>();
        foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
        {
            long b = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
            total += b; n++;
            string f = t.graphicsFormat.ToString();
            byFormat.TryGetValue(f, out var e);
            byFormat[f] = (e.n + 1, e.bytes + b);
        }
        long rt = 0; foreach (var r in Resources.FindObjectsOfTypeAll<RenderTexture>()) rt += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(r);
        long mesh = 0; int meshes = 0; foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) { mesh += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m); meshes++; }
        var top = string.Join(", ", byFormat.OrderByDescending(kv => kv.Value.bytes).Take(6).Select(kv => kv.Key + " " + kv.Value.n + "x " + (kv.Value.bytes / 1048576) + " MB"));
        Log("memory in " + sector + ": textures " + n + " = " + (total / 1048576) + " MB [" + top + "] | render textures " + (rt / 1048576) + " MB | meshes " + meshes + " = " + (mesh / 1048576)
            + " MB | editor " + GiBake.EditorGb().ToString("0.0") + " GB, Unity reserved " + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1073741824f).ToString("0.0") + " GB");
    }

    // is the baked global illumination (APV) really drawing now?
    static string GiState()
    {
        var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        var prv = UnityEngine.Rendering.ProbeReferenceVolume.instance;
        var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        object on = typeof(UnityEngine.Rendering.ProbeReferenceVolume).GetProperty("enabledBySRP", bf)?.GetValue(prv);
        object cells = typeof(UnityEngine.Rendering.ProbeReferenceVolume).GetField("m_LoadedCells", bf)?.GetValue(prv);
        object n = cells?.GetType().GetProperty("size")?.GetValue(cells);
        return "GI " + (urp != null ? urp.lightProbeSystem.ToString() : "?") + ", APV on " + on + ", cells " + n + ", sky occlusion " + prv.skyOcclusion
               + ", set " + (prv.currentBakingSet != null ? prv.currentBakingSet.name : "none");
    }

    // the same three views at HIGH, ULTRA and MAX, at noon and at dusk: ui_tour_<sector>_<time>_<level>_<view>.png
    // (+ a short frame-time sample per level in bench_tour.txt) to judge each look change by eye
    static IEnumerable<object> Tour(string sector, StringBuilder report)
    {
        var cam = Camera.main;
        if (cam == null) yield break;
        string tag = sector.Replace(' ', '_');
        var look = Mirror.NetworkClient.localPlayer != null ? Mirror.NetworkClient.localPlayer.GetComponent<PlayerLook>() : null;
        var vm = Object.FindFirstObjectByType<ViewModel>();
        var lp = Mirror.NetworkClient.localPlayer;
        PlayerMotor motor = lp != null ? lp.GetComponent<PlayerMotor>() : null;
        Vector3 spot = lp != null ? lp.transform.position : Vector3.zero;
        Quaternion spotRot = lp != null ? lp.transform.rotation : Quaternion.identity;
        LogTextureMemory(sector);
        foreach (var tod in new[] { "Noon", "Dusk" })
        {
            TimeOfDayApplier.Set(TimeOfDayApplier.FromName(tod));
            foreach (int run in new[] { 4, 6, 8, -8 })        // -8: MAX with the baked GI forced off (side by side)
            {
                int lv = Mathf.Abs(run);
                SettingsApply.DebugGiOff = run < 0;
                GraphicsLevels.Fill(GameSettings.Data, lv);
                GameSettings.Data.fpsLimit = 0; GameSettings.Data.vsync = false;
                SettingsApply.All(GameSettings.Data);
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                yield return 4f;                          // the switch itself (pipeline restart, shaders, GI data) settles
                // frame time: median and slow-frame share over 4 s, so a one-off stall does not count
                var frames = new List<float>();
                float s0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - s0 < 4f) { frames.Add(Time.unscaledDeltaTime * 1000f); yield return null; }
                frames.Sort();
                float med = frames.Count > 0 ? frames[frames.Count / 2] : 0f, p95 = frames.Count > 0 ? frames[(int)(frames.Count * 0.95f)] : 0f;
                string name = GraphicsLevels.Names[lv] + (run < 0 ? " no GI" : "");
                report.AppendLine(sector + " " + tod + " " + name + ": median " + med.ToString("0.0") + " ms (" + (1000f / Mathf.Max(0.1f, med)).ToString("0") + " fps), 95% under " + p95.ToString("0.0") + " ms | " + GiState() + " | editor " + GiBake.EditorGb().ToString("0.0") + " GB, Windows free " + GiBake.FreeCommitGb().ToString("0.0") + " GB");
                if (motor != null) { motor.ServerTeleport(spot, spotRot); yield return 0.6f; }   // the same spot for every row
                var keepRot = cam.transform.rotation;
                for (int v = 0; v < 3; v++)
                {
                    cam.transform.rotation = Quaternion.Euler(v == 2 ? 8f : 2f, v * 120f + 30f, 0f);
                    CamShot("tour_" + tag + "_" + tod + "_" + GraphicsLevels.Names[lv].Replace(' ', '_') + (run < 0 ? "_NOGI" : "") + "_" + v, cam);
                }
                cam.transform.rotation = keepRot;
                yield return 0.2f;
            }
        }
        SettingsApply.DebugGiOff = false;
        Log("tour " + tag + " done");
        System.IO.File.WriteAllText("Library/MansLandCmd/bench_tour.txt", report.ToString());
    }

    [MenuItem("Tools/NoMansLand/Perf/LOD Look Shots (PC)")] static void LookStartPc() { SessionState.SetBool("NML_BenchLook", true); BenchStart(4, false); }

    static void BenchStart(int level, bool phone = false)
    {
        SessionState.SetInt(KBenchLevel, level);
        SessionState.SetBool("NML_SimWas", EditorPrefs.GetBool("NML_SimulatePhone", false));
        SessionState.SetBool("NML_BenchPhone", phone);
        EditorPrefs.SetBool("NML_SimulatePhone", phone);
        PlayerSettings.enableFrameTimingStats = true;   // CPU/GPU frame times (FrameTimingManager); also used by dynamic resolution
        Begin("bench", "Assets/_Project/Scenes/Boot.unity");
    }

    static IEnumerable<object> Bench()
    {
        int level = SessionState.GetInt(KBenchLevel, 4);
        float t0 = Time.realtimeSinceStartup;
        while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 40f)
        {
            var boot = MenuRoot.I != null ? MenuRoot.I.Top as BootScreen : null;
            if (boot != null && Field<bool>(boot, "_ready")) boot.Continue();
            var notice = MenuRoot.I != null ? MenuRoot.I.Top as NoticeScreen : null;
            if (notice != null) Call(notice, "Accept");
            yield return 0.5f;
        }
        var keep = GameSettings.Data.Copy();
        var report = new StringBuilder();
        bool all = SessionState.GetBool("NML_BenchAll", false);
        foreach (var sector in all ? new[] { "Old Town" } : new[] { "Old Town", "Forest" })
        {
            RoomSettings.Mode = "TDM"; RoomSettings.MaxHumans = 10; RoomSettings.Sector = sector; RoomSettings.Bots = !SessionState.GetBool("NML_Tour", false); RoomSettings.MapIndex = 0;   // the look tour: a still scene
            if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) RoomSettings.PlayerName = "Tester";
            var play = MenuRoot.I.Push<PlayScreen>();
            yield return 0.8f;
            SetStatic(typeof(PlayScreen), "_lan", true);
            Call(play, "Create");
            t0 = Time.realtimeSinceStartup;
            while (!(MenuRoot.I.Top is LobbyScreen) && Time.realtimeSinceStartup - t0 < 15f) yield return 0.25f;
            RoomFlow.StartMatch(1f);
            t0 = Time.realtimeSinceStartup;
            yield return 3f;
            // in the map, looking through the soldier's own camera, the match running
            while (!BenchInMap() && Time.realtimeSinceStartup - t0 < 180f) yield return 0.25f;
            // and the world really drawn (not still behind the loading picture)
            using (var tc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
            {
                float t1 = Time.realtimeSinceStartup;
                while (tc.LastValue < 200000 && Time.realtimeSinceStartup - t1 < 90f) yield return 0.5f;
            }
            Log("bench in map after " + (Time.realtimeSinceStartup - t0).ToString("0") + " s (editor " + GiBake.EditorGb().ToString("0.0") + " GB, Windows free " + GiBake.FreeCommitGb().ToString("0.0") + " GB): " + BenchInMap() + " phase " + Match.PhaseName + " scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            if (!BenchInMap())
            {
                var lp0 = Mirror.NetworkClient.localPlayer; var cam0 = Camera.main;
                string top = "";
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (mb.isActiveAndEnabled && mb.GetType().Name.EndsWith("Screen")) top += mb.GetType().Name + " ";
                Log("bench NOT in map: player " + (lp0 != null) + (lp0 != null && lp0.TryGetComponent(out Health h0) ? " dead " + h0.IsDead : "")
                    + " | main cam " + (cam0 != null ? cam0.name + " under " + (cam0.transform.parent != null ? cam0.transform.root.name : "-") : "none")
                    + " | menu covers " + MenuRoot.Covers + " screens [" + top + "] | terrains " + Terrain.activeTerrains.Length + " | connected " + Mirror.NetworkClient.isConnected + " ready " + Mirror.NetworkClient.ready
                    + " auth " + (Mirror.NetworkClient.connection != null && Mirror.NetworkClient.connection.isAuthenticated) + " loading " + Mirror.NetworkClient.isLoadingScene + "/" + (Mirror.NetworkManager.loadingSceneAsync != null));
                CamShot("bench_stuck_" + sector.Replace(' ', '_'));
                ScreenCapture.CaptureScreenshot("Library/MansLandCmd/ui_bench_stuck_screen.png");
            }
            GraphicsLevels.Fill(GameSettings.Data, level);
            GameSettings.Data.fpsLimit = 0; GameSettings.Data.vsync = false;                 // unlimited: measure the real cost
            SettingsApply.All(GameSettings.Data);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            // the same place every run: the middle of the sector, unhurt (so runs compare)
            HealthTest.PlayersUnhurt = true;
            int si = System.Array.IndexOf(BattleMap.SectorNames, sector);
            var lp = Mirror.NetworkClient.localPlayer;
            if (si >= 0 && lp != null && lp.TryGetComponent(out PlayerMotor motor))
            {
                var c = BattleMap.SectorBox[si].center;
                var spots = BattleMap.SectorSpots(si);
                Vector3 at = spots.Count > 0 ? spots.OrderBy(p => (new Vector2(p.x, p.z) - c).sqrMagnitude).First() : BattleMap.Ground(c.x, c.y);
                motor.ServerTeleport(at + Vector3.up * 0.1f, Quaternion.identity);
            }
            yield return 4f;                               // bots spread out, shaders warm

            if (all) { foreach (var x in AllLevels(sector, report)) yield return x; }
            else if (SessionState.GetBool("NML_MaxCost", false)) { foreach (var x in MaxCost(sector, report)) yield return x; }
            else if (SessionState.GetBool("NML_Tour", false)) { foreach (var x in Tour(sector, report)) yield return x; }
            else if (SessionState.GetBool("NML_BenchLook", false)) { foreach (var x in LookShots(sector)) yield return x; }
            else foreach (var x in BenchSample(sector, level, report)) yield return x;
            HealthTest.PlayersUnhurt = false;
            Lobby.Leave();
            t0 = Time.realtimeSinceStartup;
            while (!(MenuRoot.I != null && MenuRoot.I.Top is MainMenuScreen) && Time.realtimeSinceStartup - t0 < 30f) yield return 0.5f;
            yield return 2f;
        }
        SessionState.SetBool("NML_BenchLook", false);
        bool tour = SessionState.GetBool("NML_Tour", false) || SessionState.GetBool("NML_MaxCost", false);
        SessionState.SetBool("NML_MaxCost", false);
        SessionState.SetBool("NML_Tour", false);
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(keep), GameSettings.Data);
        SettingsApply.All(GameSettings.Data);
        bool phone = SessionState.GetBool("NML_BenchPhone", false);
        EditorPrefs.SetBool("NML_SimulatePhone", SessionState.GetBool("NML_SimWas", false));
        SessionState.SetBool("NML_BenchAll", false);
        System.IO.File.WriteAllText("Library/MansLandCmd/bench_" + (all ? "all" : tour ? "tour" : GraphicsLevels.Names[level].Replace(' ', '_')) + (phone ? "_phone" : "") + ".txt", report.ToString());
        Log("bench end " + (all ? "all" : GraphicsLevels.Names[level]) + (phone ? " phone" : ""));
    }

    /// <summary>The world camera straight to a PNG (works while the editor window is hidden).</summary>
    public static void CamShot(string name, Camera cam = null)
    {
        cam = cam != null ? cam : Camera.main;
        if (cam == null) return;
        var rt = RenderTexture.GetTemporary(1600, 720, 24, RenderTextureFormat.ARGB32);
        var keep = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = keep;
        var was = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = was;
        RenderTexture.ReleaseTemporary(rt);
        System.IO.File.WriteAllBytes("Library/MansLandCmd/ui_" + name + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    // the same views with the full models and with the settings' LOD / light grass, to compare by eye
    static IEnumerable<object> LookShots(string sector)
    {
        var cam = Camera.main;
        string tag = sector.Replace(' ', '_');
        var targets = new List<(string name, Renderer r)>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null;
            if (m == null || m.lodCount < 2) continue;
            bool soldier = r is SkinnedMeshRenderer && r.GetComponentInParent<BotBrain>() != null;
            bool house = m.name.StartsWith("build_bighouse") || m.name.StartsWith("build_storage");
            if ((soldier && !targets.Exists(t => t.name == "soldier")) || (house && !targets.Exists(t => t.name == "house")))
                targets.Add((soldier ? "soldier" : "house", r));
        }
        float keepT = QualitySettings.meshLodThreshold;
        foreach (var (name, r) in targets)
        {
            var b = r.bounds;
            foreach (float d in name == "soldier" ? new[] { 6f, 20f, 45f } : new[] { 15f, 40f, 90f })
            {
                var pos = b.center + new Vector3(0.6f, 0.15f, -0.8f).normalized * d;
                pos.y = Mathf.Max(pos.y, b.min.y + 1.6f);
                var keepPos = cam.transform.position; var keepRot = cam.transform.rotation;
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(b.center - pos));
                QualitySettings.meshLodThreshold = 0.01f; CamShot("look_" + name + "_" + d + "_full", cam);
                QualitySettings.meshLodThreshold = keepT; CamShot("look_" + name + "_" + d + "_lod", cam);
                cam.transform.SetPositionAndRotation(keepPos, keepRot);
                yield return 0.2f;
            }
        }
        // grass: full and light, from the player's own view looking down a little
        var ter = Terrain.activeTerrain;
        var look = Mirror.NetworkClient.localPlayer != null ? Mirror.NetworkClient.localPlayer.GetComponent<PlayerLook>() : null;
        if (look != null) look.TestPitch(-12f);
        GrassLite.Use(ter, false); yield return 1f; CamShot("look_grass_" + tag + "_full", cam);
        GrassLite.Use(ter, true); yield return 1f; CamShot("look_grass_" + tag + "_lite", cam);
        if (look != null) look.TestLevel();
        // the first-person gun up close: full mesh and the capped Mesh LOD (ViewModel caps it)
        GunModel fpGun = null;
        foreach (var g in Object.FindObjectsByType<GunModel>(FindObjectsSortMode.None)) if (g.name.StartsWith("FP_")) fpGun = g;
        if (fpGun != null)
        {
            var go = new GameObject("LookGunCam");
            var gc = go.AddComponent<Camera>();
            gc.cullingMask = 1 << CombatFX.ViewLayer; gc.clearFlags = CameraClearFlags.SolidColor; gc.backgroundColor = new Color(0.45f, 0.5f, 0.55f);
            gc.nearClipPlane = 0.01f; gc.fieldOfView = 30f;
            var bounds = new Bounds(fpGun.transform.position, Vector3.zero);
            foreach (var r in fpGun.GetComponentsInChildren<MeshRenderer>()) bounds.Encapsulate(r.bounds);
            float far = bounds.extents.magnitude / Mathf.Tan(15f * Mathf.Deg2Rad) * 1.1f;
            foreach (var (side, view) in new[] { ("side", fpGun.transform.right), ("near", -fpGun.transform.forward * 0.35f + fpGun.transform.right + fpGun.transform.up * 0.3f) })
            {
                go.transform.SetPositionAndRotation(bounds.center + view.normalized * (side == "near" ? far * 0.45f : far), Quaternion.LookRotation(-view.normalized));
                fpGun.CapDetail(-1); foreach (var r in fpGun.GetComponentsInChildren<MeshRenderer>()) r.forceMeshLod = 0;
                CamShot("look_gun_" + side + "_full", gc);
                fpGun.CapDetail(GraphicsLevels.Mobile ? 15000 : 30000);
                CamShot("look_gun_" + side + "_capped", gc);
            }
            Object.Destroy(go);
            Log("look gun " + fpGun.name);
        }
        Log("look shots " + tag + ": " + targets.Count + " targets");
    }

    static bool BenchInMap()
    {
        var lp = Mirror.NetworkClient.localPlayer;
        var cam = Camera.main;
        return lp != null && cam != null && cam.transform.IsChildOf(lp.transform) && !MenuRoot.Covers && Match.Live
               && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MainMenu" && Terrain.activeTerrains.Length > 0;
    }

    static IEnumerable<object> BenchSample(string sector, int level, StringBuilder report)
    {
        var player = Mirror.NetworkClient.localPlayer != null ? Mirror.NetworkClient.localPlayer.transform : null;
        var look = player != null ? player.GetComponent<PlayerLook>() : null;
        if (look != null) look.TestLevel();
        float yaw0 = player != null ? player.eulerAngles.y : 0f;

        var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1024);
        var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        var casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
        var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        var gcCount = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");

        // profiler capture for the marker breakdown
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        UnityEngine.Profiling.Profiler.enabled = true;

        string census = BenchCensus();
        CamShot("bench_" + sector.Replace(' ', '_') + (SessionState.GetBool("NML_BenchPhone", false) ? "_phone" : ""));
        const float seconds = 16f;
        float start = Time.realtimeSinceStartup;
        int f0 = Time.frameCount;
        var cpu = new List<float>(); var rt = new List<float>(); var gpu = new List<float>(); var ft = new List<float>();
        long sumB = 0, sumS = 0, sumT = 0, sumC = 0, sumGc = 0, sumGcN = 0; int n = 0;
        var timings = new FrameTiming[1];
        int lastFrame = -1;
        while (Time.realtimeSinceStartup - start < seconds)
        {
            float t = (Time.realtimeSinceStartup - start) / seconds;
            if (player != null) player.rotation = Quaternion.Euler(0f, yaw0 + t * 360f, 0f);
            if (Time.frameCount != lastFrame)
            {
                lastFrame = Time.frameCount;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    cpu.Add((float)timings[0].cpuMainThreadFrameTime); rt.Add((float)timings[0].cpuRenderThreadFrameTime);
                    gpu.Add((float)timings[0].gpuFrameTime); ft.Add((float)timings[0].cpuFrameTime);
                }
                sumB += batches.LastValue; sumS += setpass.LastValue; sumT += tris.LastValue; sumC += casters.LastValue;
                sumGc += gc.LastValue; sumGcN += gcCount.LastValue; n++;
            }
            yield return 0f;
        }
        int frames = Time.frameCount - f0;
        float wall = (Time.realtimeSinceStartup - start) * 1000f / Mathf.Max(1, frames);
        ProfilerDriver.enabled = false;
        main.Dispose(); batches.Dispose(); setpass.Dispose(); tris.Dispose(); casters.Dispose(); gc.Dispose(); gcCount.Dispose();
        n = Mathf.Max(1, n);

        string P(List<float> l, float q) { if (l.Count == 0) return "-"; var s = l.Where(v => v > 0f).OrderBy(v => v).ToList(); return s.Count == 0 ? "-" : s[Mathf.Clamp((int)(q * s.Count), 0, s.Count - 1)].ToString("0.00"); }
        var sb = new StringBuilder();
        sb.AppendLine("=== " + sector + " @ " + GraphicsLevels.Names[level] + "  " + Screen.width + "x" + Screen.height + "  scale " + GameSettings.Data.renderScale.ToString("0.00") + "  bots " + Object.FindObjectsByType<BotBrain>(FindObjectsSortMode.None).Length);
        sb.AppendLine("frame (wall) " + wall.ToString("0.00") + " ms = " + (1000f / wall).ToString("0") + " fps over " + frames + " frames");
        sb.AppendLine("cpu main median " + P(cpu, .5f) + " p95 " + P(cpu, .95f) + " | render thread median " + P(rt, .5f) + " p95 " + P(rt, .95f) + " | gpu median " + P(gpu, .5f) + " p95 " + P(gpu, .95f) + " | cpu frame median " + P(ft, .5f));
        sb.AppendLine("batches " + sumB / n + "  set-pass " + sumS / n + "  tris " + sumT / n / 1000 + "k  shadow casters " + sumC / n + "  gc " + (sumGc / n) + " B/frame in " + (sumGcN / n) + " allocs");
        // does Mesh LOD switch? the same view with a very low and a very high threshold
        {
            float keepT = QualitySettings.meshLodThreshold;
            var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            string line = "mesh LOD test (tris by threshold):";
            foreach (float th in new[] { 0.01f, keepT, 10f, 100f })
            {
                QualitySettings.meshLodThreshold = th;
                for (int w = 0; w < 30; w++) yield return 0f;
                line += " " + th.ToString("0.##") + "=" + tr.LastValue / 1000 + "k";
            }
            QualitySettings.meshLodThreshold = keepT;
            sb.AppendLine(line);

            // what each part costs: switch it off for a moment (triangles, GPU ms, CPU main ms)
            var ter = Terrain.activeTerrain;
            var sun = RenderSettings.sun;
            var timing = new FrameTiming[1];
            System.Func<string> measure = () => "";
            var parts = new List<(string name, System.Action off, System.Action on)>
            {
                ("everything", () => { }, () => { }),
                ("terrain ground", () => ter.drawHeightmap = false, () => ter.drawHeightmap = true),
                ("trees+grass", () => ter.drawTreesAndFoliage = false, () => ter.drawTreesAndFoliage = true),
                ("grass only", () => ter.detailObjectDensity = 0f, null),
                ("sun shadows", () => { if (sun != null) sun.shadows = LightShadows.None; }, () => { if (sun != null) sun.shadows = LightShadows.Soft; }),
                ("skinned soldiers", () => { foreach (var s in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) s.forceRenderingOff = true; },
                                     () => { foreach (var s in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) s.forceRenderingOff = false; }),
                ("particles", () => { foreach (var s in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None)) s.forceRenderingOff = true; },
                              () => { foreach (var s in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None)) s.forceRenderingOff = false; }),
            };
            float dens = ter != null ? ter.detailObjectDensity : 0f;
            var shadowWas = sun != null ? sun.shadows : LightShadows.None;
            sb.AppendLine("-- cost of each part (switched off: triangles saved, GPU ms saved, CPU main ms saved):");
            float baseG = 0, baseC = 0; long baseT = 0;
            foreach (var (name, off, on) in parts)
            {
                if (ter == null && name.Contains("terrain")) continue;
                off();
                for (int w = 0; w < 20; w++) yield return 0f;
                float g = 0, c = 0; int k = 0;
                for (int w = 0; w < 40; w++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0) { g += (float)timing[0].gpuFrameTime; c += (float)timing[0].cpuMainThreadFrameTime; k++; }
                    yield return 0f;
                }
                k = Mathf.Max(1, k); g /= k; c /= k;
                long t = tr.LastValue;
                if (name == "everything") { baseG = g; baseC = c; baseT = t; sb.AppendLine("   all on: " + t / 1000 + "k tris, gpu " + g.ToString("0.00") + " ms, cpu " + c.ToString("0.00") + " ms"); }
                else sb.AppendLine("   " + name.PadRight(17) + (baseT - t) / 1000 + "k tris, gpu " + (baseG - g).ToString("0.00") + " ms, cpu " + (baseC - c).ToString("0.00") + " ms");
                if (on != null) on();
                if (name == "grass only") ter.detailObjectDensity = dens;
                if (name == "sun shadows" && sun != null) sun.shadows = shadowWas;
            }
            tr.Dispose();
        }
        sb.Append(census);
        sb.Append(BenchMarkers());
        report.Append(sb).AppendLine();
        Log("bench\n" + sb);
    }

    // what is in view: the meshes with the most triangles, terrain, lights, render pipeline
    static string BenchCensus()
    {
        var sb = new StringBuilder();
        var cam = Camera.main;
        if (cam == null) return "(no main camera)\n";
        var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        sb.AppendLine("camera " + cam.name + " at " + cam.transform.position.ToString("0") + " far " + cam.farClipPlane.ToString("0") + " occlusion " + cam.useOcclusionCulling
            + " | urp " + (urp != null ? urp.name + " scale " + urp.renderScale.ToString("0.00") + " msaa " + urp.msaaSampleCount + " hdr " + urp.supportsHDR + " shadow " + urp.shadowDistance.ToString("0") + "m x" + urp.shadowCascadeCount
            + " res " + urp.mainLightShadowmapResolution + " soft " + urp.supportsSoftShadows + " addLights " + urp.additionalLightsRenderingMode + " max " + urp.maxAdditionalLightsCount
            + " addShadows " + urp.supportsAdditionalLightShadows + " depthTex " + urp.supportsCameraDepthTexture + " opaqueTex " + urp.supportsCameraOpaqueTexture : "-")
            + " | lodBias " + QualitySettings.lodBias + " meshLod " + QualitySettings.meshLodThreshold.ToString("0.00") + " maxLOD " + QualitySettings.maximumLODLevel + " | map effects running " + DetailCuller.FxState);
        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
        var byMesh = new Dictionary<string, (long tris, int count, int shadow)>();
        long total = 0, shadowTris = 0; int vis = 0, all = 0, skinned = 0, noLod = 0;
        var lodOf = new Dictionary<Renderer, bool>();
        foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            foreach (var l in g.GetLODs()) foreach (var r in l.renderers) if (r != null) lodOf[r] = true;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            all++;
            if (!r.isVisible) continue;
            Mesh m = r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : r is SkinnedMeshRenderer sk ? sk.sharedMesh : null;
            if (m == null) continue;
            bool inView = GeometryUtility.TestPlanesAABB(planes, r.bounds);
            long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3;
            bool shadow = r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
            if (shadow) shadowTris += t;
            if (!inView) continue;
            vis++; total += t;
            if (r is SkinnedMeshRenderer) skinned++;
            if (!lodOf.ContainsKey(r) && t > 3000) noLod++;
            string key = m.name + (lodOf.ContainsKey(r) ? "" : " [no LOD]");
            byMesh.TryGetValue(key, out var e);
            byMesh[key] = (e.tris + t, e.count + 1, e.shadow + (shadow ? 1 : 0));
        }
        // materials drawn without the SRP Batcher (each costs a full material set-up per draw)
        var notSrp = new Dictionary<string, int>();
        var codeM = typeof(UnityEditor.ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        var shaderSeen = new Dictionary<Shader, int>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.isVisible || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                if (!shaderSeen.TryGetValue(m.shader, out int code))
                {
                    code = 0;
                    try { if (codeM != null) code = (int)codeM.Invoke(null, new object[] { m.shader, 0 }); } catch { code = -1; }
                    shaderSeen[m.shader] = code;
                }
                if (code != 0) { string k = m.shader.name + " (code " + code + ", " + r.GetType().Name + ")"; notSrp[k] = (notSrp.TryGetValue(k, out int c) ? c : 0) + 1; }
            }
        }
        sb.AppendLine("-- shaders not SRP-Batcher compatible, in view (renderers):");
        foreach (var kv in notSrp.OrderByDescending(k => k.Value).Take(15)) sb.AppendLine("   x" + kv.Value.ToString().PadRight(5) + kv.Key);
        sb.AppendLine("renderers on " + all + ", visible in view " + vis + " (" + skinned + " skinned, " + noLod + " big meshes with no LOD), mesh tris in view " + total / 1000 + "k, tris of visible shadow casters " + shadowTris / 1000 + "k");
        sb.AppendLine("-- meshes in view by triangles (sum, count, casting shadows):");
        foreach (var kv in byMesh.OrderByDescending(k => k.Value.tris).Take(30))
            sb.AppendLine("   " + (kv.Value.tris / 1000f).ToString("0.0").PadLeft(7) + "k  x" + kv.Value.count.ToString().PadRight(4) + " sh " + kv.Value.shadow.ToString().PadRight(4) + kv.Key);
        foreach (var t in Terrain.activeTerrains)
        {
            var d = t.terrainData;
            sb.AppendLine("terrain " + t.name + " size " + d.size.ToString("0") + " hm " + d.heightmapResolution + " err " + t.heightmapPixelError.ToString("0.0") + " basemap " + t.basemapDistance.ToString("0")
                + " instanced " + t.drawInstanced + " trees " + d.treeInstanceCount + " (" + d.treePrototypes.Length + " kinds) dist " + t.treeDistance.ToString("0") + " billboard " + t.treeBillboardDistance.ToString("0") + " fullLOD " + t.treeMaximumFullLODCount
                + " | details " + d.detailPrototypes.Length + " kinds res " + d.detailResolution + " dens " + t.detailObjectDensity.ToString("0.00") + " dist " + t.detailObjectDistance.ToString("0") + " shadows " + t.shadowCastingMode + " layers " + d.terrainLayers.Length);
        }
        int lights = 0, shadowLights = 0, ps = 0, psAlive = 0;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled) { lights++; if (l.shadows != LightShadows.None) shadowLights++; }
        foreach (var p in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) { ps++; if (p.IsAlive(false)) psAlive++; }
        sb.AppendLine("lights on " + lights + " (" + shadowLights + " with shadows), particle systems " + ps + " (" + psAlive + " alive), animators " + Object.FindObjectsByType<Animator>(FindObjectsSortMode.None).Length
            + ", audio sources " + Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Length + ", colliders " + Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length
            + ", reflection probes " + Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Length + ", monobehaviours " + Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Length);
        return sb.ToString();
    }

    // self time per marker (merged by name), averaged over the captured frames, main and render threads
    static string BenchMarkers()
    {
        int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
        if (first < 0 || last < first) return "(no profiler frames)\n";
        first = Mathf.Max(first, last - 600);
        var sb = new StringBuilder();
        // find the thread indices by name from one frame
        var threads = new List<(int idx, string name)>();
        for (int ti = 0; ti < 64; ti++)
        {
            using (var raw = ProfilerDriver.GetRawFrameDataView(last, ti))
            {
                if (raw == null || !raw.valid) break;
                if (raw.threadName == "Main Thread" || raw.threadName == "Render Thread") threads.Add((ti, raw.threadName));
            }
        }
        foreach (var (idx, tname) in threads)
        {
            var self = new Dictionary<string, double>(); var gcBy = new Dictionary<string, double>(); var calls = new Dictionary<string, double>();
            int frames = 0;
            var kids = new List<int>(); var stack = new Stack<int>();
            var allocAt = new Dictionary<string, double>(); var parentOf = new Dictionary<int, int>();
            for (int f = first; f <= last; f++)
            {
                using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, idx, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnSelfTime, false))
                {
                    if (v == null || !v.valid) continue;
                    frames++;
                    stack.Clear(); stack.Push(v.GetRootItemID()); parentOf.Clear();
                    while (stack.Count > 0)
                    {
                        int id = stack.Pop();
                        v.GetItemChildren(id, kids);
                        foreach (int k in kids)
                        {
                            string name = v.GetItemName(k);
                            if (name == "EditorLoop") continue;     // editor-only cost
                            double st = v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnSelfTime);
                            double g = v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnGcMemory);
                            double c = v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnCalls);
                            self[name] = (self.TryGetValue(name, out var a) ? a : 0) + st;
                            if (g > 0) gcBy[name] = (gcBy.TryGetValue(name, out var b) ? b : 0) + g;
                            calls[name] = (calls.TryGetValue(name, out var cc) ? cc : 0) + c;
                            parentOf[k] = id;
                            if (name == "GC.Alloc" && g > 0)
                            {
                                // where: the two markers above it
                                string at = v.GetItemName(id);
                                if (parentOf.TryGetValue(id, out int pp)) at = v.GetItemName(pp) + " > " + at;
                                allocAt[at] = (allocAt.TryGetValue(at, out var aa) ? aa : 0) + g;
                            }
                            stack.Push(k);
                        }
                    }
                }
            }
            if (frames == 0) continue;
            sb.AppendLine("-- " + tname + " top self time (ms/frame over " + frames + " frames):");
            foreach (var kv in self.OrderByDescending(k => k.Value).Take(tname == "Main Thread" ? 40 : 20))
                sb.AppendLine("   " + (kv.Value / frames).ToString("0.000").PadLeft(7) + "  x" + (calls[kv.Key] / frames).ToString("0").PadRight(5) + kv.Key);
            if (tname == "Main Thread")
            {
                sb.AppendLine("-- garbage by marker (bytes/frame):");
                foreach (var kv in allocAt.OrderByDescending(k => k.Value).Take(25))
                    sb.AppendLine("   " + (kv.Value / frames).ToString("0").PadLeft(7) + "  " + kv.Key);
            }
        }
        return sb.ToString();
    }
}
