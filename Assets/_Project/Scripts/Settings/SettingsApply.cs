using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// The nine graphics levels and what each one switches. A level never changes the resolution or the render scale:
// those are set by hand (Display). Each level is a mix of the quality options below; changing one option by hand
// makes the level CUSTOM. Phones get the same nine levels with a few mobile-friendly swaps (Fill).
public static class GraphicsLevels
{
    public static readonly string[] Names = { "VERY LOW", "LOW", "NORMAL", "BALANCED", "HIGH", "VERY HIGH", "ULTRA", "ULTIMATE", "MAX" };
    public const int Custom = 9;

    /// <summary>Phone or tablet (also the editor's "simulate phone" switch).</summary>
    public static bool Mobile => Application.isMobilePlatform || TouchInput.Simulate;

    /// <summary>ULTRA, ULTIMATE and MAX (or a Custom set with shadows and effects at the top): full quality on every
    /// device. None of the speed cuts apply (phone cuts, light grass, far effects pausing, the lighter first-person gun).</summary>
    public static bool IsTop(SettingsData d) => d != null && d.shadows >= 4 && d.effects >= 3;
    public static bool Top => IsTop(SettingsApply.Current);
    /// <summary>The phone speed cuts apply: a phone (or "simulate phone") below ULTRA.</summary>
    public static bool Lean => Mobile && !Top;

    //                                      VL  L   N   B   H   VH  U   UL  MAX
    static readonly int[] Tex =           { 0,  1,  2,  2,  3,  3,  3,  3,  3 };
    static readonly int[] Sh =            { 0,  1,  1,  2,  3,  3,  4,  4,  4 };
    static readonly int[] Light =         { 0,  1,  1,  2,  2,  3,  3,  4,  4 };
    static readonly int[] View =          { 0,  1,  2,  2,  3,  3,  4,  4,  4 };
    static readonly int[] Lod =           { 0,  1,  1,  2,  2,  3,  3,  4,  4 };
    static readonly int[] Grass =         { 0,  1,  1,  2,  2,  3,  3,  4,  4 };
    static readonly int[] Fx =            { 0,  0,  1,  1,  2,  2,  3,  3,  3 };
    static readonly int[] Shader =        { 0,  0,  1,  1,  2,  2,  3,  3,  3 };
    static readonly int[] Aa =            { 0,  1,  1,  2,  2,  3,  4,  4,  5 };
    static readonly int[] Aniso =         { 0,  0,  1,  1,  2,  2,  2,  3,  3 };

    public static void Fill(SettingsData d, int level)
    {
        level = Mathf.Clamp(level, 0, Names.Length - 1);
        d.preset = level;
        d.textures = Tex[level]; d.shadows = Sh[level]; d.lighting = Light[level]; d.viewDistance = View[level];
        d.lod = Lod[level]; d.grass = Grass[level]; d.effects = Fx[level]; d.shaderQuality = Shader[level];
        d.antiAliasing = Aa[level]; d.anisotropic = Aniso[level];
        d.ambientOcclusion = level >= 4;
        d.softShadows = level >= 3;
        d.bloom = level >= 2;
        d.hdr = level >= 2;
        d.postFx = level >= 1;
        d.volumetricFog = level >= 6;
        if (Mobile)
        {
            // tile-based phone GPUs: MSAA is nearly free and SMAA / FXAA are not; screen-space AO and HDR cost a lot
            d.antiAliasing = level == 0 ? 0 : level <= 3 ? 3 : 4;
            d.ambientOcclusion = level >= 6;                 // ULTRA and up: the full look, as on PC
            d.hdr = level >= 5;
            d.volumetricFog = level >= 6;
            d.textures = Mathf.Min(d.textures, level >= 6 ? 3 : 2);
        }
    }

    /// <summary>Which level a preset's values match, or Custom. The render scale is not part of a level.</summary>
    public static int Match(SettingsData d)
    {
        var t = new SettingsData();
        for (int l = 0; l < Names.Length; l++)
        {
            Fill(t, l);
            if (t.textures == d.textures && t.shadows == d.shadows && t.lighting == d.lighting && t.viewDistance == d.viewDistance
                && t.lod == d.lod && t.grass == d.grass && t.effects == d.effects && t.shaderQuality == d.shaderQuality
                && t.antiAliasing == d.antiAliasing && t.anisotropic == d.anisotropic && t.ambientOcclusion == d.ambientOcclusion
                && t.softShadows == d.softShadows && t.bloom == d.bloom && t.hdr == d.hdr && t.postFx == d.postFx
                && t.volumetricFog == d.volumetricFog) return l;
        }
        return Custom;
    }

    /// <summary>First-start level picked from the graphics memory, system memory and CPU cores.</summary>
    public static int Recommended()
    {
        int vram = SystemInfo.graphicsMemorySize, ram = SystemInfo.systemMemorySize, cores = SystemInfo.processorCount;
        if (Mobile)
        {
            // phones share memory between CPU and GPU: go by total memory and cores
            if (ram > 0 && ram < 3500) return 0;
            if (ram < 5500 || cores < 6) return 1;
            if (ram < 7500) return 2;
            return ram < 11000 ? 3 : 4;
        }
        int l = vram < 1500 ? 0 : vram < 2500 ? 1 : vram < 3500 ? 2 : vram < 5000 ? 3 : vram < 7000 ? 4 : vram < 9000 ? 5 : 6;
        if (ram > 0 && ram < 7000) l = Mathf.Min(l, 1);
        else if (ram > 0 && ram < 12000) l = Mathf.Min(l, 4);
        if (cores < 4) l = Mathf.Min(l, 2);
        return l;
    }

    /// <summary>The very first start only: values that are not part of a level but suit the device.</summary>
    public static void FirstStart(SettingsData d)
    {
        if (!Mobile) return;
        // phone screens are very sharp for their size: 75 % looks the same and is almost twice as fast
        d.renderScale = SystemInfo.systemMemorySize < 5500 ? 0.7f : 0.8f;
        d.fpsLimit = 60;
        d.vsync = false;
    }

    // ---- what the levels of each option mean (used by SettingsApply and the settings screen)
    /// <summary>Camera far plane per view distance, m (the fog is pulled in to end before it).</summary>
    public static readonly float[] FarPlane = { 300f, 400f, 520f, 650f, 800f };
    /// <summary>Fog never ends after this, so the far plane is never seen as a hard edge.</summary>
    public static float FogCap => FarPlane[Mathf.Clamp(SettingsApply.Current.viewDistance, 0, 4)] * (Lean ? 0.85f : 1f) * 0.95f;

    /// <summary>Rough graphics memory the current settings need at this resolution (shown under the preview), MB.</summary>
    public static int EstimateMemory(SettingsData d, int w, int h)
    {
        float px = w * h * d.renderScale * d.renderScale;
        float targets = px * (d.hdr ? 8f : 4f) * (d.antiAliasing >= 3 ? 1 << (d.antiAliasing - 2) : 1) * 3f / 1048576f;
        int[] texMb = { 700, 1100, 1700, 2600 };
        int[] shMb = { 0, 16, 32, 64, 96 };
        return Mathf.RoundToInt(texMb[Mathf.Clamp(d.textures, 0, 3)] + shMb[Mathf.Clamp(d.shadows, 0, 4)] + targets + d.grass * 60 + d.lod * 80
                                + d.lighting * 12 + d.viewDistance * 40 + (d.volumetricFog ? 90 : 0) + 350);
    }
}

// Puts the settings into effect: display, render pipeline, post-processing, terrain detail, audio, HUD, input.
public static class SettingsApply
{
    static UniversalRenderPipelineAsset _original, _copy;
    static RenderPipelineAsset _before;
    static bool _copyApv;
    /// <summary>Tests only: keep the baked global illumination off even at the top levels (side-by-side pictures).</summary>
    public static bool DebugGiOff;
    static readonly List<(ScriptableRendererFeature f, bool active)> _features = new List<(ScriptableRendererFeature, bool)>();
    static Volume _volume;
    static int _version;
    static Runner _run;

    /// <summary>Lighter menus (no 3D soldier shadows, fewer moving parts) at the two lowest levels or with Reduce Motion.</summary>
    public static bool MenuRich => GameSettings.Data.preset >= 2 && GameSettings.Data.preset != GraphicsLevels.Custom || GameSettings.Data.preset == GraphicsLevels.Custom && GameSettings.Data.shadows > 0;
    public static bool Motion => !GameSettings.Data.reduceMotion && GameSettings.Data.preset >= 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _original = null; _copy = null; _before = null; _features.Clear(); _volume = null; _run = null; _fogSet = -1f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        GameInput.Init();
        GameSettings.Apply();
    }

    public static void All(SettingsData d)
    {
        _current = null;
        _version++;
        if (_run == null)
        {
            var go = new GameObject("SettingsApply");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            _run = go.AddComponent<Runner>();
        }
        Display(d);
        Pipeline(d);
        Quality(d);
        PostFx(d);
        Terrains(d);
        Volumetric(d);
        Cameras(d, true);
        Audio(d, Application.isFocused || !d.muteInBackground);
        Game(d);
        GameInput.ApplyMask();
    }

    /// <summary>Live preview while editing (sound, colour, HUD): cheap and undone by GameSettings.Apply().</summary>
    /// <summary>The values in effect right now (the edited copy while previewing in Settings).</summary>
    public static SettingsData Current => _current ?? GameSettings.Data;
    static SettingsData _current;

    public static void Preview(SettingsData d)
    {
        _current = d;
        PostFx(d);
        Cameras(d, true);
        Audio(d, true);
        Game(d);
    }

    // ------------------------------------------------------------------ display
    static void Display(SettingsData d)
    {
        if (GraphicsLevels.Mobile)
        {
            // phones: no vsync switch, and without a target they run at 30
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = d.fpsLimit > 0 ? d.fpsLimit : 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            if (Application.isMobilePlatform) return;
        }
        else
        {
            QualitySettings.vSyncCount = d.vsync ? 1 : 0;
            Application.targetFrameRate = d.vsync ? -1 : d.fpsLimit > 0 ? d.fpsLimit : -1;
        }
        if (Application.isEditor || Application.isMobilePlatform) return;
        var mode = d.displayMode == 0 ? FullScreenMode.ExclusiveFullScreen : d.displayMode == 2 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
        int w = d.resW > 0 ? d.resW : Screen.currentResolution.width, h = d.resH > 0 ? d.resH : Screen.currentResolution.height;
        var rr = Screen.currentResolution.refreshRateRatio;
        if (d.refresh > 0) rr = new RefreshRate { numerator = (uint)d.refresh, denominator = 1 };
        if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode || (d.refresh > 0 && Mathf.Abs((float)Screen.currentResolution.refreshRateRatio.value - d.refresh) > 1f))
            Screen.SetResolution(w, h, mode, rr);
    }

    // ------------------------------------------------------------------ render pipeline (a runtime copy, the asset on disk never changes)
    static void Pipeline(SettingsData d)
    {
        var current = QualitySettings.renderPipeline as UniversalRenderPipelineAsset ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if (current == null) return;
        if (_copy == null || current != _copy) _before = QualitySettings.renderPipeline;   // what to put back when the game closes
        var source = _copy != null && current == _copy ? _original : current;
#if UNITY_EDITOR
        // the editor builds for one platform (Android) but tests both: start from the asset a real PC / phone uses
        int qi = System.Array.IndexOf(QualitySettings.names, GraphicsLevels.Mobile ? "Mobile" : "PC");
        if (qi >= 0 && QualitySettings.GetRenderPipelineAssetAt(qi) is UniversalRenderPipelineAsset byPlatform) source = byPlatform;
#endif
        // global illumination (Adaptive Probe Volumes, baked by Look/Bake GI) only at ULTRA and up; the probe system is
        // read when the pipeline starts, so a change makes a fresh copy (the pipeline restarts once)
        bool apv = GraphicsLevels.IsTop(d) && !DebugGiOff && source.lightProbeSystem == LightProbeSystem.ProbeVolumes;
        if (_copy == null || current != _copy || _original != source || _copyApv != apv)
        {
            _original = source;
            _copyApv = apv;
            _copy = Object.Instantiate(_original);
            Field(_copy, "m_LightProbeSystem", apv ? 1 : 0);
            _copy.name = _original.name + " (settings)";
            QualitySettings.renderPipeline = _copy;
            Application.quitting -= Restore;
            Application.quitting += Restore;
        }
        var a = _copy;
        bool mobile = GraphicsLevels.Mobile && !GraphicsLevels.IsTop(d);     // phone cuts (none at ULTRA and up)
        // resolution: only the render scale chosen by hand
        a.renderScale = d.renderScale;
        a.upscalingFilter = d.renderScale < 0.99f ? (d.shaderQuality == 0 || mobile ? UpscalingFilterSelection.Linear : UpscalingFilterSelection.FSR) : UpscalingFilterSelection.Auto;
        a.msaaSampleCount = d.antiAliasing == 3 ? 2 : d.antiAliasing == 4 ? 4 : d.antiAliasing == 5 ? 8 : 1;
        a.supportsHDR = d.hdr;

        // sun shadows: reach, cascades, map size, filter
        float[] dist = { 0f, 40f, 70f, 110f, 150f };
        int[] cascades = { 1, 1, 2, 3, 4 };
        int[] res = { 256, 1024, 2048, 2048, 4096 };
        int s = Mathf.Clamp(d.shadows, 0, 4);
        a.shadowDistance = dist[s] * (mobile ? 0.55f : 1f);           // phones: the sun shadow pass was a third of the frame; past ~60 m a phone screen shows no shadow detail
        if (GraphicsLevels.IsTop(d) && s >= 4 && !GraphicsLevels.Mobile) a.shadowDistance = 200f;   // PC top levels: shadows on houses and trees further out (the sun pass was ~0.1 ms here)
        a.shadowCascadeCount = mobile ? Mathf.Min(cascades[s], 2) : cascades[s];
        Field(a, "m_MainLightShadowsSupported", s > 0);
        Field(a, "m_MainLightShadowmapResolution", mobile ? Mathf.Min(res[s], 2048) : res[s]);
        Field(a, "m_SoftShadowsSupported", d.softShadows && s > 0);
        Field(a, "m_SoftShadowQuality", d.shaderQuality <= 1 || mobile && d.shaderQuality <= 2 ? 1 : d.shaderQuality == 2 ? 2 : 3);      // low / medium / high filter (phones: low up to HIGH)

        // lamps and fires: how many light one object, per pixel or (cheaper) per vertex, and their shadows
        int L = Mathf.Clamp(d.lighting, 0, 4);
        int[] lights = { 2, 4, 4, 6, 8 };
        Field(a, "m_AdditionalLightsRenderingMode", L <= 1 ? 2 : 1);            // 2 per vertex, 1 per pixel
        a.maxAdditionalLightsCount = lights[L];
        Field(a, "m_AdditionalLightShadowsSupported", L >= 3 && s >= 2);
        Field(a, "m_AdditionalLightsShadowmapResolution", L >= 4 && !mobile ? 4096 : L >= 3 ? 2048 : 1024);
        int[] budget = { 0, 0, 2, 4, 6 };
        float[] reach = { 0f, 0f, 35f, 55f, 70f };
        MapLight.ShadowBudget = mobile ? Mathf.Min(budget[L], 2) : budget[L];
        MapLight.ShadowMaxDistance = reach[L];

        // shader quality: reflections, light cookies, the copy of the screen water and glass read, colour LUT
        int q = Mathf.Clamp(d.shaderQuality, 0, 3);
        Field(a, "m_SupportsLightCookies", q >= 2);
        Field(a, "m_ReflectionProbeBlending", q >= 2);
        Field(a, "m_ReflectionProbeBoxProjection", q >= 1);
        Field(a, "m_OpaqueDownsampling", q == 0 ? 2 : q <= 2 ? 1 : 0);          // 4x box, 2x bilinear, full size
        Field(a, "m_ColorGradingLutSize", q == 0 ? 16 : 32);
        Field(a, "m_UseFastSRGBLinearConversion", mobile && q <= 1);
        if (mobile)
        {
            // phones: the depth picture (water edges, soft particles) from MEDIUM, the screen copy (water refraction) from HIGH
            a.supportsCameraDepthTexture = q >= 1;
            a.supportsCameraOpaqueTexture = q >= 2;
        }

        // screen-space ambient occlusion: a renderer feature (state restored when the game closes)
        var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(a) as ScriptableRendererData[];
        if (list != null)
            foreach (var rd in list)
            {
                if (rd == null) continue;
                foreach (var f in rd.rendererFeatures)
                {
                    if (f == null || !(f.GetType().Name.Contains("AmbientOcclusion"))) continue;
                    if (!_features.Exists(x => x.f == f)) _features.Add((f, f.isActive));
                    bool orig = _features.Find(x => x.f == f).active;
                    f.SetActive(orig && d.ambientOcclusion);
                    AoQuality(f, GraphicsLevels.IsTop(d));
                }
            }
    }

    // ULTRA and up: the AO with high sample counts (cleaner contact shade in corners, under props and eaves); the renderer
    // asset's own values come back below that and when the game closes
    static object _aoOrig; static ScriptableRendererFeature _aoFeature;
    static void AoQuality(ScriptableRendererFeature f, bool top)
    {
        var sf = f.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance);
        var s = sf?.GetValue(f);
        if (s == null) return;
        var t = s.GetType();
        if (_aoOrig == null || _aoFeature != f)
        {
            _aoFeature = f;
            _aoOrig = new[] { t.GetField("Samples", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s), t.GetField("NormalSamples", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s) };
        }
        var orig = (object[])_aoOrig;
        Field(s, "Samples", top ? 0 : orig[0]);            // AOSampleOption.High = 0
        Field(s, "NormalSamples", top ? 2 : orig[1]);      // NormalQuality.High = 2
    }

    static void Restore()
    {
        if (_aoFeature != null && _aoOrig is object[] ao) { AoQuality(_aoFeature, false); _aoFeature = null; _aoOrig = null; }
        foreach (var (f, active) in _features) if (f != null) f.SetActive(active);
        _features.Clear();
        if (_original != null) QualitySettings.renderPipeline = _before;
        _copy = null;
    }

    static void Field(object o, string name, object value)
    {
        var f = o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        if (f == null) return;
        try { f.SetValue(o, f.FieldType.IsEnum ? System.Enum.ToObject(f.FieldType, value) : value); } catch { }
    }

    // ------------------------------------------------------------------ quality settings
    static void Quality(SettingsData d)
    {
        int[] mip = { 3, 2, 1, 0 };
        QualitySettings.globalTextureMipmapLimit = mip[Mathf.Clamp(d.textures, 0, 3)];
        float[] lod = { 0.5f, 0.8f, 1.2f, 1.7f, 2.4f };
        bool lean = GraphicsLevels.Mobile && !GraphicsLevels.IsTop(d), top = GraphicsLevels.IsTop(d);
        QualitySettings.lodBias = lod[Mathf.Clamp(d.lod, 0, 4)] * (lean ? 0.8f : 1f);     // phones: trees and rocks step down a little sooner
        // Unity's Mesh LOD (generated on import for the heavy models): higher = simpler sooner. Phones a little sooner
        // (small sharp screens hide it). 1 is Unity's default balance.
        float[] meshLod = { 2.6f, 1.9f, 1.4f, 1f, 0.7f };
        // ULTRA and up: simpler versions only far away (half the threshold)
        QualitySettings.meshLodThreshold = meshLod[Mathf.Clamp(d.lod, 0, 4)] * (lean ? 1.25f : top ? 0.5f : 1f);
        QualitySettings.skinWeights = d.lod <= 0 ? SkinWeights.TwoBones : SkinWeights.FourBones;
        QualitySettings.billboardsFaceCameraPosition = d.lod >= 3;
        QualitySettings.anisotropicFiltering = d.anisotropic <= 0 ? AnisotropicFiltering.Disable : d.anisotropic >= 3 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
        if (d.anisotropic >= 3) Texture.SetGlobalAnisotropicFilteringLimits(16, 16);
        else if (d.anisotropic == 1) Texture.SetGlobalAnisotropicFilteringLimits(2, 2);
        else Texture.SetGlobalAnisotropicFilteringLimits(1, 16);
        int[] budget = { 64, 256, 1024, 4096 };
        QualitySettings.particleRaycastBudget = budget[Mathf.Clamp(d.effects, 0, 3)];
        QualitySettings.softParticles = d.effects >= 2;
        QualitySettings.realtimeReflectionProbes = d.shaderQuality >= 2;
        DetailCuller.Apply(d);
    }

    // ------------------------------------------------------------------ post-processing: one global volume on top of the map's own
    static void PostFx(SettingsData d)
    {
        if (_volume == null)
        {
            var go = new GameObject("SettingsVolume");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 1000f;
            _volume.weight = 1f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            p.Add<ColorAdjustments>(true); p.Add<Bloom>(true); p.Add<FilmGrain>(true); p.Add<Vignette>(true);
            p.Add<ChromaticAberration>(true); p.Add<MotionBlur>(true);
            _volume.sharedProfile = p;
        }
        var prof = _volume.sharedProfile;
        prof.TryGet(out ColorAdjustments ca); prof.TryGet(out Bloom bl); prof.TryGet(out FilmGrain fg);
        prof.TryGet(out Vignette vg); prof.TryGet(out ChromaticAberration chr); prof.TryGet(out MotionBlur mb);

        Set(ca.postExposure, d.brightness * 1.2f, Mathf.Abs(d.brightness) > 0.001f);
        Set(ca.contrast, d.contrast * 40f, Mathf.Abs(d.contrast) > 0.001f);
        Set(ca.saturation, d.saturation * 60f, Mathf.Abs(d.saturation) > 0.001f);
        Set(bl.intensity, 0f, !d.bloom);
        fg.type.Override(FilmGrainLookup.Thin1);
        fg.type.overrideState = d.filmGrain;
        Set(fg.intensity, d.filmGrain ? Mathf.Clamp01(d.grain) : 0f, true);
        Set(vg.intensity, 0f, !d.vignette);
        Set(chr.intensity, d.chromatic ? 0.22f : 0f, true);
        Set(mb.intensity, d.motionBlur == 0 ? 0f : d.motionBlur == 1 ? 0.2f : 0.5f, true);
        mb.quality.Override(d.motionBlur >= 2 ? MotionBlurQuality.High : MotionBlurQuality.Low);
    }

    static void Set(FloatParameter p, float v, bool on) { p.value = v; p.overrideState = on; }
    static void Set(ClampedFloatParameter p, float v, bool on) { p.value = v; p.overrideState = on; }
    static void Set(MinFloatParameter p, float v, bool on) { p.value = v; p.overrideState = on; }

    // ------------------------------------------------------------------ cameras: anti-aliasing, post-processing and view distance on every game camera
    static readonly Dictionary<Camera, int> _camDone = new Dictionary<Camera, int>();

    static void Cameras(SettingsData d, bool force)
    {
        float far = GraphicsLevels.FarPlane[Mathf.Clamp(d.viewDistance, 0, 4)] * (GraphicsLevels.Mobile && !GraphicsLevels.IsTop(d) ? 0.85f : 1f);
        foreach (var cam in Camera.allCameras)
        {
            if (cam == null || cam.targetTexture != null || cam.cameraType != CameraType.Game) continue;
            if (!force && _camDone.TryGetValue(cam, out int v) && v == _version) continue;
            _camDone[cam] = _version;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base) continue;
            data.antialiasing = d.antiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing
                              : d.antiAliasing == 2 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            data.antialiasingQuality = d.shaderQuality <= 0 ? AntialiasingQuality.Low : d.shaderQuality == 1 ? AntialiasingQuality.Medium : AntialiasingQuality.High;
            data.renderPostProcessing = d.postFx;
            data.allowHDROutput = d.hdr;
            // only the world cameras (the menu set and the players' view), never tiny booth or gun cameras
            if (cam.farClipPlane > 150f) cam.farClipPlane = far;
            cam.useOcclusionCulling = true;
        }
        Fog();
    }

    /// <summary>Keeps the map's fog ending before the far plane (TimeOfDayApplier sets the fog; this pulls it in).</summary>
    // The map, sky and weather set the fog they want; the view distance only ever pulls it closer. The wanted values are
    // kept, so a longer view distance later gives the full fog back (not the shortened one).
    static float _fogSet = -1f, _fogWantEnd, _fogWantStart;

    public static void Fog()
    {
        if (!RenderSettings.fog) return;
        float end = RenderSettings.fogEndDistance, start = RenderSettings.fogStartDistance;
        if (_fogSet < 0f || Mathf.Abs(end - _fogSet) > 0.01f) { _fogWantEnd = end; _fogWantStart = start; }     // set by someone else since
        float cap = GraphicsLevels.FogCap;
        float e = Mathf.Min(_fogWantEnd, cap);
        RenderSettings.fogEndDistance = e;
        RenderSettings.fogStartDistance = e < _fogWantEnd ? Mathf.Min(_fogWantStart, e * 0.4f) : _fogWantStart;
        _fogSet = e;
    }

    // ------------------------------------------------------------------ volumetric ground fog (the map's fog volumes; only ever switched off)
    static readonly Dictionary<BKPureNature.PureVolumetricFog, bool> _fogs = new Dictionary<BKPureNature.PureVolumetricFog, bool>();

    static void Volumetric(SettingsData d)
    {
        foreach (var f in Object.FindObjectsByType<BKPureNature.PureVolumetricFog>(FindObjectsInactive.Include))
        {
            if (f == null) continue;
            if (!_fogs.TryGetValue(f, out bool was)) { was = f.enabled; _fogs[f] = was; }
            f.enabled = was && d.volumetricFog;
        }
    }

    // ------------------------------------------------------------------ terrain: grass, trees, far terrain shading, terrain shadows (per scene)
    struct TerrainOrig { public float dens, dist, err, trees, billboard, basemap; public int fullTrees; public UnityEngine.Rendering.ShadowCastingMode shadows; }
    static readonly Dictionary<Terrain, TerrainOrig> _terrain = new Dictionary<Terrain, TerrainOrig>();

    static void Terrains(SettingsData d)
    {
        float[] dens = { 0f, 0.35f, 0.6f, 0.85f, 1f };
        float[] dist = { 0f, 0.45f, 0.7f, 1f, 1.3f };
        float[] err = { 2.2f, 1.6f, 1.2f, 1f, 0.7f };
        float[] trees = { 0.4f, 0.55f, 0.7f, 0.85f, 1f };          // by view distance
        float[] bill = { 0.3f, 0.5f, 0.7f, 1f, 1.3f };             // by object detail
        float[] basemap = { 60f, 120f, 250f, -1f };                // by shader quality (-1 = as made)
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null) continue;
            if (!_terrain.TryGetValue(t, out var o))
            {
                o = new TerrainOrig { dens = t.detailObjectDensity, dist = t.detailObjectDistance, err = t.heightmapPixelError, trees = t.treeDistance,
                                      billboard = t.treeBillboardDistance, basemap = t.basemapDistance, fullTrees = t.treeMaximumFullLODCount, shadows = t.shadowCastingMode };
                _terrain[t] = o;
            }
            int g = Mathf.Clamp(d.grass, 0, 4), l = Mathf.Clamp(d.lod, 0, 4), v = Mathf.Clamp(d.viewDistance, 0, 4), q = Mathf.Clamp(d.shaderQuality, 0, 3);
            bool mobile = GraphicsLevels.Mobile && !GraphicsLevels.IsTop(d);     // ULTRA and up: no phone cuts
            // phones: lighter grass meshes, a little less of it and not as far (a small screen does not show the difference;
            // grass was a third of the phone's frame). PCs: the light grass up to HIGH (side by side it looks the same and
            // halves grass triangles); VERY HIGH and above keep the full meshes.
            GrassLite.Use(t, mobile || g <= 2);
            t.detailObjectDensity = o.dens * dens[g] * (mobile ? 0.8f : 1f);
            t.detailObjectDistance = o.dist * dist[g] * (mobile ? 0.8f : 1f);
            t.heightmapPixelError = Mathf.Clamp(o.err * err[l], 1f, 200f);
            t.treeDistance = o.trees * trees[v];
            t.treeBillboardDistance = Mathf.Min(o.billboard * (GraphicsLevels.IsTop(d) && l >= 4 ? 1.9f : bill[l]), t.treeDistance);   // top: real 3D trees to ~300 m
            t.treeMaximumFullLODCount = l <= 0 ? Mathf.Min(o.fullTrees, 20) : l == 1 ? Mathf.Min(o.fullTrees, 50) : o.fullTrees;
            t.basemapDistance = basemap[q] < 0f ? o.basemap : Mathf.Min(o.basemap, basemap[q]);
            if (GraphicsLevels.IsTop(d)) t.basemapDistance = Mathf.Max(o.basemap, 400f);     // top: full ground textures to 400 m (sharper far fields and hills)
            // the ground's own shadow (hills on the ground behind them): PCs from BALANCED, phones only at ULTRA
            t.shadowCastingMode = d.shadows <= 1 || mobile && d.shadows < 4 ? UnityEngine.Rendering.ShadowCastingMode.Off : o.shadows;
        }
    }

    // ------------------------------------------------------------------ audio
    static void Audio(SettingsData d, bool focused)
    {
        GameAudio.MasterVolume = focused ? d.master : 0f;
        GameAudio.SetBusVolumes(d.sfx, d.ambience, d.ui);
        GameAudio.NightMode(d.nightMode);
        GameAudio.SetOutputDevice(d.outputDevice);
        Footsteps.Volume = d.footsteps;
    }

    // ------------------------------------------------------------------ game and HUD
    public static readonly Color[] CrossColors =
    {
        new Color(0.55f, 1f, 0.55f), new Color(0.95f, 0.95f, 0.92f), new Color(1f, 0.86f, 0.35f), new Color(0.45f, 0.9f, 1f), new Color(1f, 0.38f, 0.32f),
    };
    public static readonly string[] CrossColorNames = { "GREEN", "WHITE", "YELLOW", "CYAN", "RED" };

    static void Game(SettingsData d)
    {
        ViewModel.BobScale = d.weaponBob;
        GameHUD.ShowFps = false;            // the match HUD's own counter: replaced by FpsMeter (every screen)
        FpsMeter.Show = d.showFps;
        FpsMeter.ColorIndex = d.fpsColor;
        GameHUD.Scale = d.hudScale;
        WeaponController.ShowDamageNumbers = d.damageNumbers;
        MatchHUD.ShowFeed = d.killFeed;
        Nameplates.ShowFriendNames = d.friendNames;
        var c = CrossColors[Mathf.Clamp(d.crosshairColor, 0, CrossColors.Length - 1)];
        c.a = 0.95f * Mathf.Clamp01(d.crosshairOpacity);
        Crosshair.Color = c;
        Crosshair.CenterDot = d.crossDot; Crosshair.Dynamic = d.crossDynamic; Crosshair.Outline = d.crossOutline;
        Crosshair.Gap = d.crossGap; Crosshair.Length = d.crossLength; Crosshair.Thickness = d.crossThickness;
        var h = CrossColors[Mathf.Clamp(d.hitColor, 0, CrossColors.Length - 1)]; h.a = c.a;
        Crosshair.HitColor = h; Crosshair.HitColorOn = d.hitColorOn; Crosshair.HitMarker = d.hitMarker;
        Crosshair.SniperCross = d.sniperCross; Crosshair.ShotgunCircle = d.shotgunCircle;
        var l = CrossColors[Mathf.Clamp(d.throwLineColor, 0, CrossColors.Length - 1)]; l.a = 0.95f;
        GrenadeThrower.ArcColor = l;
    }

    class Runner : MonoBehaviour
    {
        float _next;
        void OnEnable() => SceneManager.sceneLoaded += Loaded;
        void OnDisable() => SceneManager.sceneLoaded -= Loaded;
        void Loaded(Scene s, LoadSceneMode m)
        {
            _terrain.Clear();
            _camDone.Clear();
            _fogs.Clear();
            Terrains(GameSettings.Data);
            Volumetric(GameSettings.Data);
            Cameras(GameSettings.Data, true);
            DetailCuller.Rebuild();
        }
        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            Cameras(GameSettings.Data, false);          // the player's camera arrives with the player
        }
        void OnApplicationFocus(bool f) => Audio(GameSettings.Data, f || !GameSettings.Data.muteInBackground);
    }
}
