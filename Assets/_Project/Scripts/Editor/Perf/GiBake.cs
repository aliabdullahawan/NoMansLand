using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Global illumination for ULTRA / ULTIMATE / MAX: Unity's Adaptive Probe Volumes (APV) baked once for the map.
// The sun and the lamps stay real-time (the time of day moves them), so the bake holds "sky occlusion": how much sky
// each point of the map sees (inside houses, under roofs, between trees, in alleys less). At run time the sky light of
// the current time of day is multiplied by it, so every time of day gets the same soft shading without a new bake.
// The settings turn APV on only at ULTRA and up (SettingsApply); lower levels keep the old flat ambient light.
// Re-run after "2 - Build Map Scene" (a rebuilt map loses the GI marks and the bake).
public static class GiBake
{
    const string Scene = "Assets/_Project/Scenes/Man's Land.unity";
    const string SetPath = "Assets/_Project/Scenes/Man's Land/GI_BakingSet.asset";
    static double _startAt, _waitUntil;
    static int _stage;

    [MenuItem("Tools/NoMansLand/Look/Bake GI (APV)")]
    static void Bake()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("[GI] stop Play mode first"); return; }
        if (AdaptiveProbeVolumes.isRunning || Lightmapping.isRunning) { Debug.LogWarning("[GI] a bake is already running"); return; }
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty && active.path != Scene) { Debug.LogWarning("[GI] the open scene has unsaved changes: save it first"); return; }

        // 1. APV on in the render pipeline assets (the runtime copy turns it off again below ULTRA)
        foreach (var path in new[] { "Assets/Settings/PC_RPAsset.asset", "Assets/Settings/Mobile_RPAsset.asset" })
        {
            var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (a == null) continue;
            var so = new SerializedObject(a);
            so.FindProperty("m_LightProbeSystem").intValue = 1;                                    // Adaptive Probe Volumes
            so.FindProperty("m_ProbeVolumeSHBands").intValue = path.Contains("PC") ? 2 : 1;          // L2 on PC (sharper), L1 on phones
            so.FindProperty("m_SupportProbeVolumeGPUStreaming").boolValue = false;                 // forum: streaming caused ground artifacts
            so.FindProperty("m_SupportProbeVolumeDiskStreaming").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(a);
        }
        AssetDatabase.SaveAssets();

        // 2. the map, its static scenery marked as giving GI (lit by the probes, no lightmaps)
        // the map open for editing holds ~15 GB; it is closed again after the bake (Finish), back to the scene open before
        _reopen = active.path != Scene ? active.path : null;
        var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
        int marked = 0;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = r.gameObject;
            var flags = GameObjectUtility.GetStaticEditorFlags(go);
            if ((flags & (StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic)) == 0) continue;
            if (r.GetComponentInParent<Mirror.NetworkIdentity>() != null || r.GetComponentInParent<Rigidbody>() != null) continue;
            if ((flags & StaticEditorFlags.ContributeGI) == 0) { GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.ContributeGI); marked++; }
            r.receiveGI = ReceiveGI.LightProbes;
        }
        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, GameObjectUtility.GetStaticEditorFlags(t.gameObject) | StaticEditorFlags.ContributeGI);
            var tso = new SerializedObject(t);                           // the terrain also takes its light from the probes (no lightmap)
            var rgi = tso.FindProperty("m_ReceiveGI");
            if (rgi != null) { rgi.intValue = (int)ReceiveGI.LightProbes; tso.ApplyModifiedPropertiesWithoutUndo(); }
        }

        // 3. one global probe volume around everything that gives GI
        var pv = Object.FindFirstObjectByType<ProbeVolume>();
        if (pv == null) pv = new GameObject("GI Probe Volume").AddComponent<ProbeVolume>();
        pv.mode = ProbeVolume.Mode.Global;
        pv.fillEmptySpaces = false;

        // 4. the baking set: sky occlusion (with direction) for the time of day; probes 2 m apart near geometry
        var set = AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(SetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<ProbeVolumeBakingSet>();
            AssetDatabase.CreateAsset(set, SetPath);
        }
        set.minDistanceBetweenProbes = 3f;
        set.simplificationLevels = 3;
        set.skyOcclusion = true;
        set.skyOcclusionShadingDirection = true;
        set.skyOcclusionBakingSamples = 1024;
        set.skyOcclusionBakingBounces = 2;
        set.skyOcclusionAverageAlbedo = 0.5f;
        set.TryAddScene(AssetDatabase.AssetPathToGUID(Scene));
        EditorUtility.SetDirty(set);

        // 5. lighting settings: no real-time GI, no lightmaps. CPU baker for the probe light: with sky occlusion on, the
        //    sky is left out of that part (our lights are all real-time, so it is nearly empty), and the GPU baker ran out
        //    of video memory loading the whole map (OpenCL CL_MEM_OBJECT_ALLOCATION_FAILURE on the RTX 5050).
        //    The sky occlusion itself is traced on the GPU by its own compute pass.
        // the getter throws (not null) when the scene has no lighting settings yet
        if (!Lightmapping.TryGetLightingSettings(out var ls) || ls == null || AssetDatabase.GetAssetPath(ls) == "")
        {
            ls = new LightingSettings { name = "MansLand_Lighting" };
            AssetDatabase.CreateAsset(ls, "Assets/_Project/Scenes/Man's Land/MansLand_Lighting.lighting");
            Lightmapping.lightingSettings = ls;
        }
        ls.realtimeGI = false;
        ls.bakedGI = true;
        ls.lightmapper = LightingSettings.Lightmapper.ProgressiveCPU;
        EditorUtility.SetDirty(ls);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[GI] set up: " + marked + " renderers newly marked, volume " + pv.name + ", baking set " + SetPath);

        // 6. bake after a few editor frames (the pipeline restarts with APV on)
        _stage = 0; _waitUntil = EditorApplication.timeSinceStartup + 3.0; _failed = null; _peakGb = 0;
        // our own light step instead of Unity's light baker (see SkyOnlyLighting): it held the whole map in a CPU path
        // tracer (36 GB) to compute light that is zero here
        AdaptiveProbeVolumes.SetLightingBakerOverride(new SkyOnlyLighting());
        LogMemory("before bake");
        Application.logMessageReceived -= Watch;
        Application.logMessageReceived += Watch;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static string _failed;

    // any bake error stops the bake at once (otherwise APV keeps retrying every editor frame and floods the log)
    static void Watch(string msg, string stack, LogType type)
    {
        if (_failed != null || (type != LogType.Error && type != LogType.Exception)) return;
        if (msg.StartsWith("[GI]")) return;
        // only the bake's own errors (other tools may log errors meanwhile)
        string all = msg + " " + stack;
        if (!(all.Contains("ProbeVolume") || all.Contains("AdaptiveProbeVolumes") || all.Contains("Light baking") || all.Contains("OpenCL")
              || all.Contains("Lightmapp") || all.Contains("LightTransport") || all.Contains("APVBake"))) return;
        _failed = msg.Length > 200 ? msg.Substring(0, 200) : msg;
    }

    static float _peakGb, _startGb;
    const float MaxGrowthGb = 6f;      // stop the bake if the editor grows by more than this, or Windows is nearly out of memory
    const float MinFreeGb = 0.3f;      // Windows grows its automatic page file on demand; this low only when it cannot keep up

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MemStatus { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus status);

    // memory Windows can still hand out (commit), in GB
    internal static float FreeCommitGb()
    {
        var s = new MemStatus { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemStatus>() };
        return GlobalMemoryStatusEx(ref s) ? s.ullAvailPageFile / 1073741824f : 99f;
    }

    // the editor's committed memory, straight from Windows (Mono's Process sizes read 0 here)
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MemCounters
    {
        public uint cb, PageFaultCount;
        public System.UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(System.IntPtr process, out MemCounters counters, uint size);

    internal static float EditorGb()
    {
        var c = new MemCounters { cb = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemCounters>() };
        return K32GetProcessMemoryInfo(GetCurrentProcess(), out c, c.cb) ? c.PrivateUsage.ToUInt64() / 1073741824f : 0f;
    }

    static void LogMemory(string when)
    {
        Debug.Log("[GI] memory " + when + ": editor " + EditorGb().ToString("0.0") + " GB committed, Windows free " + FreeCommitGb().ToString("0.0") + " GB, Unity allocated "
                  + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1073741824f).ToString("0.0") + " GB, reserved "
                  + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1073741824f).ToString("0.0") + " GB, graphics "
                  + (UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1073741824f).ToString("0.0") + " GB, managed "
                  + (System.GC.GetTotalMemory(false) / 1073741824f).ToString("0.0") + " GB");
    }

    [MenuItem("Tools/NoMansLand/Look/Log Editor Memory")]
    static void LogMemoryMenu() => LogMemory("now");

    static string _reopen;

    static void Finish(string line)
    {
        if (!string.IsNullOrEmpty(_reopen) && System.IO.File.Exists(_reopen))
        {
            EditorSceneManager.OpenScene(_reopen, OpenSceneMode.Single);
            _reopen = null;
            EditorUtility.UnloadUnusedAssetsImmediate();
            System.GC.Collect();
        }
        AdaptiveProbeVolumes.SetLightingBakerOverride(null);
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Watch;
        Debug.Log(line);
    }

    [MenuItem("Tools/NoMansLand/Look/Cancel GI bake")]
    static void CancelBake()
    {
        if (AdaptiveProbeVolumes.isRunning) AdaptiveProbeVolumes.Cancel();
        Finish("[GI] end, cancelled");
    }

    static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (_failed != null)
        {
            if (AdaptiveProbeVolumes.isRunning) AdaptiveProbeVolumes.Cancel();
            Finish("[GI] end, failed: " + _failed);
            return;
        }
        if (now < _waitUntil) return;
        float gb = EditorGb();
        if (gb > _peakGb) _peakGb = gb;
        float free = FreeCommitGb();
        if (_stage == 1 && (gb > _startGb + MaxGrowthGb || free < MinFreeGb))
        {
            if (AdaptiveProbeVolumes.isRunning) AdaptiveProbeVolumes.Cancel();
            Finish("[GI] end, failed: memory guard (editor " + gb.ToString("0.0") + " GB, started at " + _startGb.ToString("0.0") + " GB, Windows free " + free.ToString("0.0") + " GB): stopped before the PC runs out of memory");
            return;
        }
        if (_stage == 0)
        {
            _startAt = now; _startGb = gb;
            if (!AdaptiveProbeVolumes.BakeAsync())
            {
                Finish("[GI] end, failed: the APV bake did not start (APV not active in the pipeline? no probe volume?)");
                return;
            }
            Debug.Log("[GI] bake started");
            _stage = 1; _waitUntil = now + 2.0;
            return;
        }
        if (AdaptiveProbeVolumes.isRunning) { _waitUntil = now + 1.0; return; }
        LogMemory("after bake (peak " + _peakGb.ToString("0.0") + " GB)");
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        long bytes = 0;
        foreach (var f in System.IO.Directory.GetFiles("Assets/_Project/Scenes/Man's Land", "*", System.IO.SearchOption.AllDirectories))
            if (f.Contains("GI_BakingSet") && !f.EndsWith(".meta")) bytes += new System.IO.FileInfo(f).Length;
        Finish("[GI] end, baked in " + (now - _startAt).ToString("0") + " s, data " + (bytes / 1048576f).ToString("0.0") + " MB");
    }
}

// The "lighting" step of the APV bake, made light. With sky occlusion on, Unity leaves the sky out of this step, and all
// our lights are real-time, so the light it would bake is zero everywhere. What still matters from it is "validity":
// probes stuck inside a wall, a rock or under the ground must be marked, or their (black) sky occlusion leaks onto the
// surfaces near them. That is found here with physics rays (12 directions, back faces count as "inside"), in slices on
// the editor's main thread, so the editor stays responsive and memory stays tiny.
sealed class SkyOnlyLighting : AdaptiveProbeVolumes.LightingBaker
{
    NativeArray<SphericalHarmonicsL2> _irradiance;
    NativeArray<float> _validity;
    NativeArray<Vector4> _occlusion;
    NativeArray<Vector3> _positions;
    ulong _step, _count;
    Terrain[] _terrains;
    static readonly Vector3[] Dirs = MakeDirs();

    public override ulong currentStep => _step;
    public override ulong stepCount => _count;
    public override NativeArray<SphericalHarmonicsL2> irradiance => _irradiance;
    public override NativeArray<float> validity => _validity;
    public override NativeArray<Vector4> occlusion => _occlusion;

    public override void Initialize(bool bakeProbeOcclusion, NativeArray<Vector3> probePositions) => Init(probePositions);
    public override void Initialize(bool bakeProbeOcclusion, NativeArray<Vector3> probePositions, NativeArray<uint> bakedRenderingLayerMasks) => Init(probePositions);

    void Init(NativeArray<Vector3> positions)
    {
        _count = (ulong)positions.Length; _step = 0;
        _positions = new NativeArray<Vector3>(positions, Allocator.Persistent);
        _irradiance = new NativeArray<SphericalHarmonicsL2>(positions.Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        _validity = new NativeArray<float>(positions.Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        _occlusion = new NativeArray<Vector4>(positions.Length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        _terrains = Terrain.activeTerrains;
        Physics.SyncTransforms();
        Debug.Log("[GI] probes: " + positions.Length);
    }

    public override bool Step()
    {
        bool keep = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        int end = (int)System.Math.Min(_count, _step + 20000);
        for (int i = (int)_step; i < end; i++) _validity[i] = Invalid(_positions[i]);
        Physics.queriesHitBackfaces = keep;
        _step = (ulong)end;
        return true;
    }

    float Invalid(Vector3 p)
    {
        foreach (var t in _terrains)
        {
            var o = t.GetPosition(); var s = t.terrainData.size;
            if (p.x >= o.x && p.z >= o.z && p.x <= o.x + s.x && p.z <= o.z + s.z && p.y < t.SampleHeight(p) + o.y - 0.05f) return 1f;
        }
        int back = 0;
        foreach (var d in Dirs)
            if (Physics.Raycast(p, d, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && Vector3.Dot(hit.normal, d) > 0f) back++;
        return back / (float)Dirs.Length;
    }

    static Vector3[] MakeDirs()
    {
        // 12 evenly spread directions (icosahedron corners)
        float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new[] { new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                        new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                        new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1) };
        for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
        return v;
    }

    public override void Dispose()
    {
        if (_irradiance.IsCreated) _irradiance.Dispose();
        if (_validity.IsCreated) _validity.Dispose();
        if (_occlusion.IsCreated) _occlusion.Dispose();
        if (_positions.IsCreated) _positions.Dispose();
    }
}
