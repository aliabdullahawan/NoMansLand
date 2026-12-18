using UnityEngine;
using UnityEngine.Rendering;

// Sky / sun / fog / colour-grade presets. Each preset has its own skybox (MoodWare city-street panoramas,
// the Erbeilo moonless HDRI at night) and its own post-processing volume.
// The server reads RoomSettings.TimeOfDay; clients get the index in MatchStateMsg.
// Also switches the map lights (MapLight, by darkness) and re-renders reflection probes so water reflects the right sky.
public class TimeOfDayApplier : MonoBehaviour
{
    [System.Serializable]
    public struct Preset
    {
        public string name;
        public float sunPitch, sunYaw, sunIntensity, shadowStrength;
        public Color sunColor, ambientSky, ambientEquator, ambientGround, fogColor;
        public float fogStart, fogEnd, skyExposure, skyRotation, reflections;
        [Range(0f, 1f)] public float darkness;   // 0 = full day (lamps off) .. 1 = night (lamps + fires full)
        public Color skyTint;
    }

    public static readonly Preset[] Presets =
    {
        P("Dawn",     8f, 105f, 1.5f, 0.75f, 0xFFB07A, new Color(0.46f, 0.47f, 0.60f), new Color(0.74f, 0.55f, 0.45f), new Color(0.27f, 0.22f, 0.20f), new Color(0.74f, 0.60f, 0.54f), 20f, 420f, 0.9f, 0f, 0.75f, 0.45f, new Color(1f, 0.86f, 0.8f)),
        P("Morning", 26f, 125f, 1.55f, 0.82f, 0xFFE2C0, new Color(0.56f, 0.64f, 0.80f), new Color(0.58f, 0.57f, 0.52f), new Color(0.30f, 0.27f, 0.22f), new Color(0.68f, 0.74f, 0.82f), 45f, 560f, 1.05f, 60f, 0.95f, 0f, Color.white),
        P("Noon",    58f, -35f, 1.65f, 0.85f, 0xFFF4E5, new Color(0.62f, 0.70f, 0.84f), new Color(0.55f, 0.56f, 0.52f), new Color(0.30f, 0.27f, 0.22f), new Color(0.70f, 0.77f, 0.84f), 60f, 650f, 1.1f, 0f, 1f, 0f, Color.white),
        P("Cloudy",  44f, 210f, 1.15f, 0.6f, 0xF2EEE6, new Color(0.60f, 0.64f, 0.70f), new Color(0.52f, 0.53f, 0.52f), new Color(0.28f, 0.27f, 0.25f), new Color(0.66f, 0.69f, 0.72f), 35f, 470f, 1.0f, 150f, 0.85f, 0f, Color.white),
        P("Overcast",50f, 20f, 0.75f, 0.3f, 0xE6E8EC, new Color(0.66f, 0.68f, 0.72f), new Color(0.55f, 0.56f, 0.57f), new Color(0.30f, 0.30f, 0.29f), new Color(0.70f, 0.72f, 0.74f), 20f, 360f, 1.0f, 0f, 0.7f, 0.1f, Color.white),
        P("Storm",   35f, 250f, 0.55f, 0.35f, 0xB8C2D0, new Color(0.38f, 0.41f, 0.47f), new Color(0.31f, 0.33f, 0.35f), new Color(0.17f, 0.17f, 0.18f), new Color(0.36f, 0.39f, 0.43f), 10f, 280f, 0.8f, 90f, 0.55f, 0.45f, Color.white),
        P("Dusk",     6f, 285f, 1.35f, 0.7f, 0xFF8E55, new Color(0.36f, 0.34f, 0.46f), new Color(0.62f, 0.40f, 0.32f), new Color(0.20f, 0.16f, 0.15f), new Color(0.52f, 0.40f, 0.38f), 15f, 380f, 1.0f, 200f, 0.6f, 0.65f, Color.white),
        P("Night",   40f, 140f, 0.42f, 0.7f, 0x9DB4E6, new Color(0.17f, 0.23f, 0.37f), new Color(0.11f, 0.14f, 0.21f), new Color(0.05f, 0.06f, 0.08f), new Color(0.045f, 0.08f, 0.13f), 6f, 260f, 0.55f, 225f, 0.3f, 1f, Color.white),
    };

    public static readonly string[] Names = BuildNames();
    public const int DefaultIndex = 2;   // Noon
    public static int Current = DefaultIndex;

    [SerializeField] Light _sun;
    [Tooltip("One skybox per preset (same order as Presets).")]
    [SerializeField] Material[] _skies = new Material[0];
    [Tooltip("One global volume per preset (only the current one gets weight 1).")]
    [SerializeField] Volume[] _volumes = new Volume[0];

    static TimeOfDayApplier _instance;
    Material _skyCopy;
    int _skyCopyOf = -1;
    bool _applied;

    static Preset P(string n, float pitch, float yaw, float inten, float shadow, int sunHex, Color aSky, Color aEq, Color aGr, Color fog,
                    float fogStart, float fogEnd, float skyExp, float skyRot, float refl, float dark, Color tint) =>
        new Preset { name = n, sunPitch = pitch, sunYaw = yaw, sunIntensity = inten, shadowStrength = shadow, sunColor = Hex(sunHex),
                     ambientSky = aSky, ambientEquator = aEq, ambientGround = aGr, fogColor = fog, fogStart = fogStart, fogEnd = fogEnd,
                     skyExposure = skyExp, skyRotation = skyRot, reflections = refl, darkness = dark, skyTint = tint };

    static string[] BuildNames()
    {
        var n = new string[Presets.Length];
        for (int i = 0; i < n.Length; i++) n[i] = Presets[i].name;
        return n;
    }

    public static int FromName(string n)
    {
        for (int i = 0; i < Names.Length; i++)
            if (string.Equals(Names[i], n, System.StringComparison.OrdinalIgnoreCase)) return i;
        return DefaultIndex;
    }

    void Awake() { _instance = this; }
    public static bool HasInstance => _instance != null;
    void Start() { Apply(Current); }

    public static void Set(int tod)
    {
        tod = Mathf.Clamp(tod, 0, Presets.Length - 1);
        if (tod == Current && _instance != null && _instance._applied) return;
        Current = tod;
        if (_instance != null) _instance.Apply(tod);
    }

    void Apply(int tod)
    {
        _applied = true;
        tod = Mathf.Clamp(tod, 0, Presets.Length - 1);
        var p = Presets[tod];

        // runtime copy of the preset's sky so play mode never edits the asset
        Material src = _skies != null && tod < _skies.Length && _skies[tod] != null ? _skies[tod] : RenderSettings.skybox;
        if (src != null && (_skyCopy == null || _skyCopyOf != tod))
        {
            if (_skyCopy != null) { if (Application.isPlaying) Destroy(_skyCopy); else DestroyImmediate(_skyCopy); }
            _skyCopy = new Material(src) { name = src.name + " (runtime)" };
            _skyCopyOf = tod;
        }
        if (_skyCopy != null)
        {
            if (_skyCopy.HasProperty("_Exposure")) _skyCopy.SetFloat("_Exposure", p.skyExposure);
            if (_skyCopy.HasProperty("_Rotation")) _skyCopy.SetFloat("_Rotation", p.skyRotation);
            if (_skyCopy.HasProperty("_Tint")) _skyCopy.SetColor("_Tint", p.skyTint * 0.5f);   // Panoramic / Cubemap: 0.5 grey = neutral
            RenderSettings.skybox = _skyCopy;
        }

        if (_sun != null)
        {
            _sun.transform.rotation = Quaternion.Euler(p.sunPitch, p.sunYaw, 0f);
            _sun.color = p.sunColor;
            _sun.intensity = p.sunIntensity;
            _sun.shadowStrength = Mathf.Min(1f, p.shadowStrength + 0.2f);   // darker, clearer shadows
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        // less fill light in daylight so shadows (your own too) read darker; night keeps its ambient
        float fill = Mathf.Lerp(0.78f, 1f, p.darkness);
        RenderSettings.ambientSkyColor = p.ambientSky * fill;
        RenderSettings.ambientEquatorColor = p.ambientEquator * fill;
        RenderSettings.ambientGroundColor = p.ambientGround * fill;
        RenderSettings.reflectionIntensity = p.reflections;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = p.fogColor;
        RenderSettings.fogStartDistance = p.fogStart;
        RenderSettings.fogEndDistance = p.fogEnd;
        SettingsApply.Fog();               // ends before the far plane of the chosen view distance

        if (_volumes != null)
            for (int i = 0; i < _volumes.Length; i++)
                if (_volumes[i] != null) _volumes[i].weight = i == tod ? 1f : 0f;

        MapLight.ApplyAll(p.darkness);
        DynamicGI.UpdateEnvironment();
        foreach (var probe in FindObjectsByType<ReflectionProbe>())
            if (probe.mode == ReflectionProbeMode.Realtime) probe.RenderProbe();
    }

    // ---------------------------------------------------------------- daylight for one camera (thermal scopes)
    // Between DaylightBegin and DaylightEnd the sun, ambient light, fog and sky are Noon's, so a camera rendering in
    // between (a thermal scope) sees the world as at noon. Nothing happens when it already is noon.
    bool _dayOn;
    Quaternion _svSunRot; Color _svSunColor; float _svSunInt, _svSunShadow;
    SphericalHarmonicsL2 _svProbe; Color _svFog; float _svFogStart, _svFogEnd; Material _svSky; AmbientMode _svMode;
    Color _svAmbSky, _svAmbEq, _svAmbGr;
    Material _noonSky;

    public static void DaylightBegin()
    {
        var a = _instance;
        if (a == null || a._dayOn || Current == DefaultIndex) return;
        a._dayOn = true;
        var p = Presets[DefaultIndex];
        if (a._sun != null)
        {
            a._svSunRot = a._sun.transform.rotation; a._svSunColor = a._sun.color; a._svSunInt = a._sun.intensity; a._svSunShadow = a._sun.shadowStrength;
            a._sun.transform.rotation = Quaternion.Euler(p.sunPitch, p.sunYaw, 0f);
            a._sun.color = p.sunColor; a._sun.intensity = p.sunIntensity; a._sun.shadowStrength = Mathf.Min(1f, p.shadowStrength + 0.2f);
        }
        a._svProbe = RenderSettings.ambientProbe; a._svMode = RenderSettings.ambientMode;
        a._svAmbSky = RenderSettings.ambientSkyColor; a._svAmbEq = RenderSettings.ambientEquatorColor; a._svAmbGr = RenderSettings.ambientGroundColor;
        a._svFog = RenderSettings.fogColor; a._svFogStart = RenderSettings.fogStartDistance; a._svFogEnd = RenderSettings.fogEndDistance;
        a._svSky = RenderSettings.skybox;
        const float fill = 0.78f;
        RenderSettings.ambientSkyColor = p.ambientSky * fill; RenderSettings.ambientEquatorColor = p.ambientEquator * fill; RenderSettings.ambientGroundColor = p.ambientGround * fill;
        var sh = new SphericalHarmonicsL2();
        sh.AddAmbientLight(p.ambientEquator * fill);
        sh.AddDirectionalLight(Vector3.up, (p.ambientSky - p.ambientEquator) * fill, 1f);
        sh.AddDirectionalLight(Vector3.down, (p.ambientGround - p.ambientEquator) * fill * 0.5f, 1f);
        RenderSettings.ambientProbe = sh;
        RenderSettings.fogColor = p.fogColor; RenderSettings.fogStartDistance = p.fogStart; RenderSettings.fogEndDistance = p.fogEnd;
        var noonSrc = a._skies != null && DefaultIndex < a._skies.Length ? a._skies[DefaultIndex] : null;
        if (noonSrc != null)
        {
            if (a._noonSky == null)
            {
                a._noonSky = new Material(noonSrc) { name = noonSrc.name + " (scope)" };
                if (a._noonSky.HasProperty("_Exposure")) a._noonSky.SetFloat("_Exposure", p.skyExposure);
                if (a._noonSky.HasProperty("_Rotation")) a._noonSky.SetFloat("_Rotation", p.skyRotation);
                if (a._noonSky.HasProperty("_Tint")) a._noonSky.SetColor("_Tint", p.skyTint * 0.5f);
            }
            RenderSettings.skybox = a._noonSky;
        }
    }

    public static void DaylightEnd()
    {
        var a = _instance;
        if (a == null || !a._dayOn) return;
        a._dayOn = false;
        if (a._sun != null)
        {
            a._sun.transform.rotation = a._svSunRot; a._sun.color = a._svSunColor; a._sun.intensity = a._svSunInt; a._sun.shadowStrength = a._svSunShadow;
        }
        RenderSettings.ambientMode = a._svMode;
        RenderSettings.ambientSkyColor = a._svAmbSky; RenderSettings.ambientEquatorColor = a._svAmbEq; RenderSettings.ambientGroundColor = a._svAmbGr;
        RenderSettings.ambientProbe = a._svProbe;
        RenderSettings.fogColor = a._svFog; RenderSettings.fogStartDistance = a._svFogStart; RenderSettings.fogEndDistance = a._svFogEnd;
        RenderSettings.skybox = a._svSky;
    }

    void OnDestroy()
    {
        DaylightEnd();
        if (_noonSky != null) Destroy(_noonSky);
    }

    static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
}
