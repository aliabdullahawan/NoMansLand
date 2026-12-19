using System.Collections.Generic;
using UnityEngine;

// A placed map light (street lamp, lantern, flood light, fire). TimeOfDayApplier sets the "darkness" of the sky (0 day .. 1 night):
//   Lamp / Lantern / Flood: off in daylight, fading in from dusk, full at night.   Fire: always burning, brighter in the dark.
// Fires flicker. The optional glow renderer (emissive bulb) follows the light.
// Shadows: every map light can cast soft shadows (players / props get shadows from fires and lamps), but only the
// ShadowBudget lights nearest to the camera actually render them, re-picked a few times per second.
[RequireComponent(typeof(Light))]
public class MapLight : MonoBehaviour
{
    public enum Kind { Lamp, Lantern, Flood, Fire }

    public Kind kind = Kind.Lamp;
    public float baseIntensity = 3f;
    public Renderer glow;
    public ParticleSystem[] effects;
    [Tooltip("May this light cast shadows when it is one of the nearest to the camera?")]
    public bool castShadows = true;

    public static int ShadowBudget = 6;          // shadowed lights at once (point lights use 6 atlas slices each)
    public static float ShadowMaxDistance = 70f;  // beyond this a light never casts shadows

    static readonly List<MapLight> All = new List<MapLight>();
    static float _darkness;
    static float _nextPick;

    Light _light;
    float _factor = 1f, _seed;

    void Awake()
    {
        _light = GetComponent<Light>();
        _seed = Random.value * 100f;
        _light.shadows = LightShadows.None;
        // medium (512) shadow tier: 6 point lights x 6 faces then fit the additional-light atlas without downscaling
        var ad = GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
        if (ad == null) ad = gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
        ad.additionalLightsShadowResolutionTier = UnityEngine.Rendering.Universal.UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
    }

    void OnEnable() { All.Add(this); if (kind == Kind.Fire) Fires.Add(this); Apply(_darkness); Driver.Ensure(); }
    void OnDisable() { All.Remove(this); Fires.Remove(this); }

    static readonly List<MapLight> Fires = new List<MapLight>();
    const float FlickerReach = 90f;          // fires further away hold a steady light (nobody sees the flicker)

    // One update for every map light (was one Update per light: ~170 script calls a frame).
    class Driver : MonoBehaviour
    {
        static Driver _d;
        public static void Ensure()
        {
            if (_d != null) return;
            var go = new GameObject("MapLights");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            _d = go.AddComponent<Driver>();
        }
        void Update()
        {
            if (Time.unscaledTime >= _nextPick) { _nextPick = Time.unscaledTime + 0.25f; PickShadowCasters(); }
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            float t0 = Time.time * 7f;
            for (int i = 0; i < Fires.Count; i++)
            {
                var l = Fires[i];
                if (l == null || l._light == null || !l._light.enabled) continue;
                if ((l.transform.position - c).sqrMagnitude > FlickerReach * FlickerReach) continue;
                float t = t0 + l._seed;
                float f = 0.78f + 0.22f * Mathf.PerlinNoise(t, l._seed) + 0.08f * Mathf.Sin(t * 3.1f);
                l._light.intensity = l.baseIntensity * l._factor * f;
            }
        }
        void OnDestroy() { if (_d == this) _d = null; }
    }

    public static void ApplyAll(float darkness)
    {
        _darkness = Mathf.Clamp01(darkness);
        foreach (var l in All) if (l != null) l.Apply(_darkness);
        _nextPick = 0f;
    }

    void Apply(float d)
    {
        if (_light == null) _light = GetComponent<Light>();
        _factor = Factor(kind, d);
        bool on = _factor > 0.01f;
        _light.enabled = on;
        _light.intensity = baseIntensity * _factor;
        if (glow != null) glow.enabled = on;
    }

    // intensity multiplier of a light kind for a sky darkness (0 day .. 1 night)
    public static float Factor(Kind kind, float d)
    {
        switch (kind)
        {
            case Kind.Fire: return Mathf.Lerp(0.55f, 1.15f, d);                              // always burning
            case Kind.Flood: return Mathf.InverseLerp(0.3f, 1f, d);                          // only when it is really dark
            default: return d < 0.2f ? 0f : Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.2f, 1f, d));
        }
    }

    static readonly List<(float d, MapLight l)> _sorted = new List<(float, MapLight)>();

    static void PickShadowCasters()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        _sorted.Clear();
        foreach (var l in All)
        {
            if (l == null || l._light == null) continue;
            if (!l.castShadows || !l._light.enabled) { l._light.shadows = LightShadows.None; continue; }
            float d = (l.transform.position - c).sqrMagnitude;
            if (d > ShadowMaxDistance * ShadowMaxDistance) { l._light.shadows = LightShadows.None; continue; }
            _sorted.Add((d, l));
        }
        _sorted.Sort((a, b) => a.d.CompareTo(b.d));
        for (int i = 0; i < _sorted.Count; i++)
            _sorted[i].l._light.shadows = i < ShadowBudget ? LightShadows.Soft : LightShadows.None;
    }
}
