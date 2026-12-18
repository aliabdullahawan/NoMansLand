using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Weather of the match, client side (each client runs its own from the synced sky and fog level):
//  * rain (storm: heavy, overcast: light) that follows the listener; the rain look is picked at random per match from
//    the rain packs (EnvCatalog.rainFx). Up in the snow pass / on the high slopes it falls as snow instead, never in
//    the desert. Rain stops on roofs (particle collision).
//  * storm lightning: the sky flashes from the side of the strike, a bolt can be seen far away, and the thunder rolls
//    in from that side after the light (sound travels 343 m/s).
//  * fog: the host's fog slider (0..100) thickens the scene fog and the volumetric ground fog (BK Pure Volumetric Fog).
public class Weather : MonoBehaviour
{
    public static int FogLevel = 20;
    public static float RainAmount { get; private set; }
    public static float SnowAmount { get; private set; }
    public static float Flash { get; private set; }

    static Weather _i;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null) return;
        var go = new GameObject("Weather");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<Weather>();
    }

    // ------------------------------------------------------------------ rain / snow rigs
    class Rig
    {
        public GameObject go;
        public ParticleSystem[] ps;
        public float[] rate;
        public Transform fall, mist;
        public bool rainMaker;
        public float height;
    }

    Rig _rain, _snow;
    int _rainStyle = -1;
    const int RainMask = ~((1 << 2) | (1 << 30));      // not the ignore-raycast / first-person layers

    Rig MakeRig(GameObject prefab, bool snow)
    {
        if (prefab == null) return null;
        var go = Instantiate(prefab, transform);
        go.name = prefab.name;
        go.transform.localPosition = Vector3.zero;
        var r = new Rig { go = go, ps = go.GetComponentsInChildren<ParticleSystem>(true) };
        r.rate = new float[r.ps.Length];
        r.height = Mathf.Clamp(prefab.transform.localPosition.y, 10f, 30f);
        for (int k = 0; k < r.ps.Length; k++)
        {
            var p = r.ps[k];
            string n = p.name.ToLowerInvariant();
            if (n.Contains("rainfall")) { r.fall = p.transform; r.rainMaker = true; }
            else if (n.Contains("rainmist")) r.mist = p.transform;
            var main = p.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true; main.loop = true;
            float life = Mathf.Max(0.1f, main.startLifetime.constantMax);
            float rate = p.emission.rateOverTimeMultiplier;
            if (n.Contains("explosion")) rate = -1f;                     // splashes: emitted by the collisions
            else if (rate <= 0.01f) rate = main.maxParticles / life;
            r.rate[k] = rate;
            if (rate > 0f && !n.Contains("mist"))
            {
                // rain stops on roofs and the ground (RainMaker makes its splashes from the collision messages)
                var col = p.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.mode = ParticleSystemCollisionMode.Collision3D;
                col.quality = ParticleSystemCollisionQuality.Medium;
                col.voxelSize = 0.6f;
                col.collidesWith = RainMask;
                col.lifetimeLoss = 1f;
                col.bounce = 0f; col.dampen = 1f;
                col.enableDynamicColliders = false;
                col.sendCollisionMessages = n.Contains("rainfall");
            }
            var em = p.emission; em.rateOverTimeMultiplier = 0f;
            p.Play(false);
        }
        if (!r.rainMaker && snow) r.height = Mathf.Max(r.height, 14f);
        go.SetActive(false);
        return r;
    }

    static void Drive(Rig r, float amount, Transform ear)
    {
        if (r == null) return;
        bool on = amount > 0.005f && ear != null;
        if (on && !r.go.activeSelf) r.go.SetActive(true);
        for (int k = 0; k < r.ps.Length; k++)
        {
            if (r.rate[k] < 0f) continue;
            var em = r.ps[k].emission;
            bool mist = r.ps[k].transform == r.mist;
            float a = mist ? (amount >= 0.5f ? amount * amount : 0f) : amount;
            em.rateOverTimeMultiplier = on ? r.rate[k] * a : 0f;
        }
        if (ear == null) return;
        Vector3 e = ear.position;
        Quaternion yaw = Quaternion.Euler(0f, ear.eulerAngles.y, 0f);
        if (r.rainMaker)
        {
            if (r.fall != null) r.fall.SetPositionAndRotation(e + yaw * new Vector3(0f, 25f, -7f), yaw);
            if (r.mist != null) r.mist.position = e + Vector3.up * 3f;
        }
        else r.go.transform.position = e + Vector3.up * r.height + yaw * Vector3.forward * 4f;
        // fully stopped and nothing left in the air: switch it off
        if (!on && r.go.activeSelf)
        {
            bool alive = false;
            foreach (var p in r.ps) if (p.particleCount > 0) { alive = true; break; }
            if (!alive) r.go.SetActive(false);
        }
    }

    // ------------------------------------------------------------------ lightning
    Light _flashLight;
    LineRenderer _bolt;
    float _nextStrike, _strikeAt = -99f, _strikePeak;
    bool _strikeBolt;
    Vector3 _strikeDir;
    readonly List<(float at, Vector3 dir, float d01)> _thunder = new List<(float, Vector3, float)>();
    Material _sky; float _skyBase;

    void EnsureLightning(EnvCatalog cat)
    {
        if (_flashLight == null)
        {
            var g = new GameObject("LightningFlash");
            g.transform.SetParent(transform, false);
            _flashLight = g.AddComponent<Light>();
            _flashLight.type = LightType.Directional;
            _flashLight.color = new Color(0.78f, 0.84f, 1f);
            _flashLight.shadows = LightShadows.None;
            _flashLight.intensity = 0f;
            _flashLight.enabled = false;
        }
        if (_bolt == null && cat != null && cat.boltMat != null)
        {
            var g = new GameObject("LightningBolt");
            g.transform.SetParent(transform, false);
            _bolt = g.AddComponent<LineRenderer>();
            _bolt.sharedMaterial = cat.boltMat;
            _bolt.useWorldSpace = true;
            _bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bolt.receiveShadows = false;
            _bolt.numCornerVertices = 0; _bolt.numCapVertices = 0;
            _bolt.alignment = LineAlignment.View;
            _bolt.enabled = false;
        }
    }

    void Strike(Transform ear)
    {
        float dist = Random.value < 0.15f ? Random.Range(140f, 320f) : Random.Range(320f, 1500f);
        float d01 = Mathf.InverseLerp(140f, 1500f, dist);
        _strikeDir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        _strikeAt = Time.time;
        _strikePeak = Mathf.Lerp(2.6f, 0.55f, d01) * Random.Range(0.8f, 1.15f);
        Vector3 src = _strikeDir * dist + Vector3.up * 420f;
        _flashLight.transform.rotation = Quaternion.LookRotation(-src.normalized);
        _strikeBolt = _bolt != null && dist < 1300f && Random.value < 0.7f;
        if (_strikeBolt)
        {
            Vector3 ground = ear.position + _strikeDir * dist;
            var t = Terrain.activeTerrain;
            ground.y = t != null ? Mathf.Max(WaterBody.SeaLevel, t.SampleHeight(ground) + t.transform.position.y) : 0f;
            Vector3 top = ground + Vector3.up * Random.Range(230f, 330f) + Random.insideUnitSphere * 40f;
            int n = 16;
            _bolt.positionCount = n;
            Vector3 side = Vector3.Cross(_strikeDir, Vector3.up).normalized;
            Vector3 p = top;
            for (int i = 0; i < n; i++)
            {
                float u = i / (n - 1f);
                Vector3 straight = Vector3.Lerp(top, ground, u);
                if (i > 0 && i < n - 1) p = straight + side * Random.Range(-22f, 22f) * (1f - u * 0.6f) + _strikeDir * Random.Range(-10f, 10f);
                else p = straight;
                _bolt.SetPosition(i, p);
            }
            float w = Mathf.Lerp(1.6f, 4.5f, d01);
            _bolt.widthCurve = new AnimationCurve(new Keyframe(0f, w * 1.3f), new Keyframe(1f, w * 0.5f));
        }
        _thunder.Add((Time.time + dist / 343f, _strikeDir, d01));
    }

    static float Pattern(float t)
    {
        if (t < 0f) return 0f;
        if (t < 0.05f) return 1f;
        if (t < 0.09f) return 0.2f;
        if (t < 0.16f) return 0.85f;
        if (t < 0.22f) return 0.3f;
        if (t < 0.27f) return 0.6f;
        if (t < 0.6f) return Mathf.Lerp(0.45f, 0f, (t - 0.27f) / 0.33f);
        return 0f;
    }

    void UpdateLightning(bool storm, Transform ear, EnvCatalog cat)
    {
        EnsureLightning(cat);
        float now = Time.time;
        if (storm && ear != null && now >= _nextStrike)
        {
            if (_nextStrike > 0f) Strike(ear);
            _nextStrike = now + Random.Range(7f, 22f);
        }
        if (!storm) _nextStrike = now + Random.Range(3f, 8f);
        float k = Pattern(now - _strikeAt);
        Flash = k * Mathf.Clamp01(_strikePeak / 2.6f);
        bool lit = k > 0.001f && storm;
        _flashLight.enabled = lit;
        _flashLight.intensity = lit ? _strikePeak * k : 0f;
        if (_bolt != null) _bolt.enabled = lit && _strikeBolt && k > 0.5f;
        // the sky lights up too
        var sky = RenderSettings.skybox;
        if (lit && sky != null && sky.HasProperty("_Exposure"))
        {
            if (_sky != sky) { _sky = sky; _skyBase = sky.GetFloat("_Exposure"); }
            sky.SetFloat("_Exposure", _skyBase * (1f + k * _strikePeak * 0.9f));
        }
        else if (_sky != null)
        {
            if (_sky == sky) _sky.SetFloat("_Exposure", _skyBase);
            _sky = null;
        }
        for (int i = _thunder.Count - 1; i >= 0; i--)
        {
            if (now < _thunder[i].at) continue;
            Ambience.Thunder(_thunder[i].dir, _thunder[i].d01);
            _thunder.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ fog
    Component _bk; FieldInfo _bkDensity; bool _bkSearched; float _bkSearchAt;
    static readonly float[] GroundFog = { 1.5f, 1.1f, 0.6f, 0.9f, 1.2f, 1.35f, 1.1f, 1.0f };   // per sky preset

    void ApplyFog(int tod)
    {
        var p = TimeOfDayApplier.Presets[tod];
        float f = Mathf.Clamp01(FogLevel / 100f);
        // 0 = much clearer than the sky's own fog, 20 = as the sky sets it, 100 = thick (about 1/7 of the view)
        float scale = f <= 0.2f ? Mathf.Lerp(1.7f, 1f, f / 0.2f) : Mathf.Lerp(1f, 0.14f, Mathf.Pow((f - 0.2f) / 0.8f, 0.8f));
        scale *= Mathf.Lerp(1f, 0.72f, Mathf.Max(RainAmount, SnowAmount));
        RenderSettings.fogStartDistance = p.fogStart * Mathf.Min(1f, scale);
        RenderSettings.fogEndDistance = Mathf.Max(RenderSettings.fogStartDistance + 25f, p.fogEnd * scale);

        if (_bk == null && (!_bkSearched || Time.unscaledTime > _bkSearchAt))
        {
            _bkSearched = true; _bkSearchAt = Time.unscaledTime + 3f;
            var type = System.Type.GetType("BKPureNature.PureVolumetricFog, BKPureNature.PureVolumetricFog");
            if (type != null)
            {
                var found = FindFirstObjectByType(type, FindObjectsInactive.Include) as Component;
                if (found != null)
                {
                    _bk = found;
                    _bkDensity = type.GetField("density", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    var follow = type.GetField("followSceneFogColor", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (follow != null && follow.FieldType == typeof(bool)) follow.SetValue(_bk, true);
                }
            }
        }
        if (_bk != null && _bkDensity != null)
        {
            float d = f <= 0.001f ? 0f : Mathf.Lerp(0.0015f, 0.034f, Mathf.Pow(f, 1.35f)) * GroundFog[Mathf.Clamp(tod, 0, GroundFog.Length - 1)];
            d *= Mathf.Lerp(1f, 1.3f, Mathf.Max(RainAmount, SnowAmount));
            _bkDensity.SetValue(_bk, Mathf.Clamp(d, 0f, 0.3f));
            var b = _bk as Behaviour;
            if (b != null) b.enabled = d > 0.0004f;
        }
    }

    // ------------------------------------------------------------------ main
    void LateUpdate()
    {
        var cat = EnvCatalog.I;
        var ear = CombatFX.Listener;
        bool inMap = TimeOfDayApplier.HasInstance;
        float dt = Time.deltaTime;
        int tod = Mathf.Clamp(TimeOfDayApplier.Current, 0, TimeOfDayApplier.Presets.Length - 1);
        string sky = TimeOfDayApplier.Names[tod];

        float rainT = 0f, snowT = 0f;
        if (inMap && ear != null)
        {
            float wet = sky == "Storm" ? 1f : sky == "Overcast" ? 0.38f : 0f;
            var z = ZoneMap.At(ear.position);
            float cold = Mathf.Clamp01(Mathf.Max(z.snow, Mathf.InverseLerp(45f, 80f, ear.position.y)));
            float flurry = cold * (sky == "Noon" || sky == "Morning" ? 0.1f : 0.28f);
            rainT = wet * (1f - cold) * (1f - 0.85f * z.desert);
            snowT = Mathf.Max(wet * cold, flurry);
        }
        RainAmount = Mathf.MoveTowards(RainAmount, rainT, dt * 0.2f);
        SnowAmount = Mathf.MoveTowards(SnowAmount, snowT, dt * 0.2f);

        if (inMap && cat != null)
        {
            if (_rain == null && cat.rainFx != null && cat.rainFx.Length > 0)
            {
                _rainStyle = Random.Range(0, cat.rainFx.Length);
                _rain = MakeRig(cat.rainFx[_rainStyle], false);
            }
            if (_snow == null && cat.snowFx != null) _snow = MakeRig(cat.snowFx, true);
        }
        // no rain or snow falling around a head under water
        Drive(_rain, inMap && !global::Underwater.Active ? RainAmount : 0f, ear);
        Drive(_snow, inMap && !global::Underwater.Active ? SnowAmount : 0f, ear);
        UpdateLightning(inMap && sky == "Storm", ear, cat);
        if (inMap) { ApplyFog(tod); SettingsApply.Fog(); }     // the view distance setting caps it
    }

    // a new match: pick another rain look
    public static void Reroll()
    {
        if (_i == null || _i._rain == null) return;
        Destroy(_i._rain.go);
        _i._rain = null;
    }
}
