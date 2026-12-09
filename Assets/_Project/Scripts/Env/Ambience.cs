using System.Collections.Generic;
using UnityEngine;

// Background sound of the map, client side only (played through GameAudio: FMOD, or Unity audio as fallback).
//  * Beds: rings of world-anchored voices around the listener (surround: turn your head and the field stays put),
//    each voice a different take (or a different place in the same take), cross-faded when the sky / place changes:
//      time of day (dawn birds, noon forest, dusk insects, night crickets), wind (plain / cold / storm), rain,
//      and the sea (the ring is pulled towards the side the sea is on).
//  * Emitters: waves along the shore, running water in the canals, crackling fires - the nearest ones get a 3D voice.
//  * One-shots around the listener: leaves rustling in the forest, wind gusts, thunder (Weather calls Thunder()).
//  * Indoors (a roof overhead) everything outside is duller and quieter; rain drums softly on the roof.
// Which clip plays is picked at random from the catalog lists (EnvCatalog), so every match sounds a little different.
public class Ambience : MonoBehaviour
{
    /// <summary>All background sound (beds, wind, rain, sea, river, fire, leaves, gusts, thunder, the far battle): kept
    /// soft under the game's own sounds.</summary>
    public static float MasterVolume = 0.3f;

    static Ambience _i;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null) return;
        var go = new GameObject("Ambience");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<Ambience>();
    }

    // ------------------------------------------------------------------ beds
    class Bed
    {
        public GameAudio.Loop[] voice;
        public float[] angle;          // degrees around the listener (world-anchored)
        public float radius, height;
        public AudioClip[] set;        // what is playing
        public AudioClip[] want;       // what should play
        public float level, target;    // smoothed / wanted loudness
        public float fade;             // cross-fade gain (goes to 0 while switching sets)
        public float roofCut = 1f;     // extra dullness indoors (rain on the roof)
        public Vector3 pull;           // offset of the ring centre (sea: towards the water)
    }

    readonly List<Bed> _beds = new List<Bed>();
    Bed _time, _wind, _rain, _sea;

    // ------------------------------------------------------------------ emitters
    class Voice { public GameAudio.Loop loop; public AmbientEmitter owner; public float gain; }
    readonly List<Voice> _voices = new List<Voice>();
    readonly List<AmbientEmitter> _near = new List<AmbientEmitter>();
    float _nextPick, _nextEval, _nextLeaves, _nextGust, _nextBattle, _indoor, _indoorTarget;

    void Awake()
    {
        _time = MakeBed(4, 14f, 3f, 0.8f, 80f);
        _wind = MakeBed(3, 18f, 6f, 0.7f, 90f);
        _rain = MakeBed(3, 6f, 4f, 0.55f, 120f);
        _sea = MakeBed(2, 20f, 0f, 0.85f, 90f);
        for (int i = 0; i < 7; i++) _voices.Add(new Voice { loop = new GameAudio.Loop(GameAudio.Bus.Ambience, 1f, 40f) });
    }

    Bed MakeBed(int n, float radius, float height, float spatial, float spread)
    {
        var b = new Bed { voice = new GameAudio.Loop[n], angle = new float[n], radius = radius, height = height };
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < n; i++)
        {
            b.voice[i] = new GameAudio.Loop(GameAudio.Bus.Ambience, spatial, spread);
            b.angle[i] = start + i * 360f / n;
        }
        _beds.Add(b);
        return b;
    }

    // ------------------------------------------------------------------ state
    void Update()
    {
        var ear = CombatFX.Listener;
        var cat = EnvCatalog.I;
        bool on = ear != null && cat != null && TimeOfDayApplier.HasInstance;
        float dt = Time.unscaledDeltaTime;
        if (!on)
        {
            foreach (var b in _beds) { b.target = 0f; b.want = null; }
            foreach (var v in _voices) v.owner = null;
        }
        else if (Time.unscaledTime >= _nextEval)
        {
            _nextEval = Time.unscaledTime + 0.25f;
            Evaluate(ear.position, cat);
        }
        _indoor = Mathf.MoveTowards(_indoor, _indoorTarget, dt * 2.5f);
        Vector3 ep = ear != null ? ear.position : Vector3.zero;
        foreach (var b in _beds) UpdateBed(b, ep, dt);
        UpdateEmitters(ep, dt, on, cat);
        if (on) OneShots(ep, cat);
    }

    static string Sky => TimeOfDayApplier.Names[Mathf.Clamp(TimeOfDayApplier.Current, 0, TimeOfDayApplier.Names.Length - 1)];

    void Evaluate(Vector3 ear, EnvCatalog cat)
    {
        _indoorTarget = CombatFX.IsIndoors(ear) ? 1f : 0f;
        string sky = Sky;
        var z = ZoneMap.At(ear);
        float rain = Weather.RainAmount;
        float high = Mathf.InverseLerp(45f, 80f, ear.y);              // mountain slopes: colder, windier
        float cold = Mathf.Clamp01(Mathf.Max(z.snow, high));

        // time of day
        AudioClip[] t;
        switch (sky)
        {
            case "Dawn": case "Morning": t = Or(cat.dawn, cat.day); break;
            case "Dusk": t = Or(cat.dusk, cat.night); break;
            case "Night": t = Or(cat.night, cat.dusk); break;
            default: t = Or(cat.day, cat.dawn); break;
        }
        float life = sky == "Storm" ? 0.25f : sky == "Overcast" ? 0.7f : 1f;
        _time.want = t;
        _time.target = 0.34f * life * (1f - 0.75f * cold) * (1f - 0.55f * rain) * (1f - 0.45f * z.desert) * (1f - 0.35f * z.sea);

        // wind
        float windy;
        switch (sky)
        {
            case "Cloudy": windy = 0.22f; break;
            case "Overcast": windy = 0.28f; break;
            case "Storm": windy = 0.5f; break;
            case "Night": windy = 0.07f; break;
            default: windy = 0.1f; break;
        }
        windy += cold * 0.28f + z.desert * 0.08f + z.sea * 0.05f;
        _wind.want = sky == "Storm" ? Or(cat.storm, cat.wind) : cold > 0.45f ? Or(cat.cold, cat.wind) : Or(cat.wind, cat.cold);
        _wind.target = Mathf.Clamp(windy, 0f, 0.6f);

        // rain (snow falls silently)
        _rain.want = cat.rain;
        _rain.target = rain * 0.6f;
        _rain.roofCut = 0.06f;                                        // on the roof: deep and soft

        // the sea: louder near the shore, pulled towards the water
        _sea.want = cat.ocean;
        _sea.target = Mathf.Clamp01(z.sea * 1.15f) * 0.5f;
        _sea.pull = SeaDirection(ear) * 16f;
    }

    static AudioClip[] Or(AudioClip[] a, AudioClip[] b) => a != null && a.Length > 0 ? a : b;

    static Vector3 SeaDirection(Vector3 p)
    {
        if (!ZoneMap.Has) return Vector3.zero;
        const float d = 24f;
        float e = ZoneMap.At(p + Vector3.right * d).sea - ZoneMap.At(p - Vector3.right * d).sea;
        float n = ZoneMap.At(p + Vector3.forward * d).sea - ZoneMap.At(p - Vector3.forward * d).sea;
        var v = new Vector3(e, 0f, n);
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero;
    }

    void UpdateBed(Bed b, Vector3 ear, float dt)
    {
        bool switching = b.want != b.set;
        // switching sets: fade the old take out, then start the new one (a random clip and place per voice)
        b.fade = Mathf.MoveTowards(b.fade, switching || b.target <= 0.001f ? 0f : 1f, dt * (switching ? 0.6f : 0.35f));
        if (switching && b.fade <= 0.001f)
        {
            b.set = b.want;
            int first = b.set != null && b.set.Length > 0 ? Random.Range(0, b.set.Length) : 0;
            for (int i = 0; i < b.voice.Length; i++)
            {
                if (b.set == null || b.set.Length == 0) { b.voice[i].Stop(); continue; }
                // a different take per voice when there are several, else the same take from a different place
                var clip = b.set[(first + i) % b.set.Length];
                if (clip == null) { b.voice[i].Stop(); continue; }
                b.voice[i].Play(clip, Random.Range(0f, Mathf.Max(0f, clip.length - 1f)), Random.Range(0.97f, 1.03f));
            }
        }
        b.level = Mathf.MoveTowards(b.level, b.target, dt * 0.25f);
        float indoorGain = Mathf.Lerp(1f, b == _rain ? 0.8f : 0.45f, _indoor);
        float vol = b.level * b.fade * indoorGain * MasterVolume / Mathf.Sqrt(b.voice.Length);
        float cut = Mathf.Lerp(22000f, 1300f * (b == _rain ? b.roofCut * 8f : 1f), _indoor);
        for (int i = 0; i < b.voice.Length; i++)
        {
            float a = b.angle[i] * Mathf.Deg2Rad;
            b.voice[i].Set(ear + b.pull + new Vector3(Mathf.Cos(a) * b.radius, b.height, Mathf.Sin(a) * b.radius), vol, cut);
            b.angle[i] += dt * 1.5f;           // slow drift of the ring so the field breathes a little
        }
    }

    // ------------------------------------------------------------------ emitters
    void UpdateEmitters(Vector3 ear, float dt, bool on, EnvCatalog cat)
    {
        if (on && Time.unscaledTime >= _nextPick)
        {
            _nextPick = Time.unscaledTime + 0.5f;
            _near.Clear();
            foreach (var e in AmbientEmitter.Emitters)
                if (e != null && e.Active && (e.transform.position - ear).sqrMagnitude < e.range * e.range) _near.Add(e);
            _near.Sort((a, b) => ((a.transform.position - ear).magnitude / a.range).CompareTo((b.transform.position - ear).magnitude / b.range));
            if (_near.Count > _voices.Count) _near.RemoveRange(_voices.Count, _near.Count - _voices.Count);
            // free the voices whose emitter is no longer among the nearest (they fade out first)
            foreach (var v in _voices) if (v.owner != null && !_near.Contains(v.owner)) v.owner = null;
            foreach (var e in _near)
            {
                bool has = false;
                foreach (var v in _voices) if (v.owner == e) { has = true; break; }
                if (has) continue;
                foreach (var v in _voices)
                {
                    if (v.owner != null || v.gain > 0.01f) continue;
                    var set = e.kind == AmbientEmitter.Kind.Ocean ? cat.ocean : e.kind == AmbientEmitter.Kind.River ? cat.river : cat.fire;
                    var clip = EnvCatalog.PickBy(set, e.GetHashCode() & 0x7fffffff);
                    if (clip == null) break;
                    v.owner = e;
                    v.loop.Play(clip, Random.Range(0f, Mathf.Max(0f, clip.length - 1f)), Random.Range(0.95f, 1.05f));
                    break;
                }
            }
        }
        foreach (var v in _voices)
        {
            float want = 0f, cut = 22000f;
            Vector3 pos = ear;
            if (v.owner != null && on)
            {
                var e = v.owner;
                pos = e.transform.position;
                float d = Vector3.Distance(ear, pos);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(e.range * 0.6f, e.range, d));
                want = e.volume * Mathf.Pow(e.near / Mathf.Max(e.near, d), 0.85f) * fade * Mathf.Lerp(1f, 0.5f, _indoor);
                cut = Mathf.Lerp(22000f, 1500f, _indoor) * Mathf.Lerp(1f, 0.35f, Mathf.InverseLerp(e.near, e.range, d));
            }
            v.gain = Mathf.MoveTowards(v.gain, want, dt * 0.8f);
            v.loop.Set(pos, v.gain * MasterVolume, cut);
            if (v.gain <= 0.0005f && v.owner == null && v.loop.Playing) v.loop.Stop();
        }
    }

    // ------------------------------------------------------------------ one-shots around the listener
    void OneShots(Vector3 ear, EnvCatalog cat)
    {
        float now = Time.time;
        string sky = Sky;
        var z = ZoneMap.At(ear);
        bool daylight = sky != "Night" && sky != "Storm";
        if (now >= _nextLeaves)
        {
            _nextLeaves = now + Random.Range(6f, 15f);
            if (daylight && z.forest > 0.3f && Weather.RainAmount < 0.3f && _indoorTarget < 0.5f)
                CombatFX.PlayAt(EnvCatalog.Pick(cat.leaves), Around(ear, 6f, 16f, 1.5f, 5f), Random.Range(0.25f, 0.45f) * MasterVolume, Random.Range(0.9f, 1.1f), 3f, 40f);
        }
        // the front never sleeps: far-off machine-gun bursts and shell bursts over the trenches (quiet and dull)
        if (now >= _nextBattle)
        {
            _nextBattle = now + Random.Range(16f, 40f);
            if (z.south > 0.35f)
            {
                bool shell = Random.value < 0.4f;
                var wc = WeaponCatalog.I;
                var clip = shell ? (wc != null ? EnvCatalog.Pick(wc.explosionClips) : null) : EnvCatalog.Pick(cat.battleFar);
                if (clip != null)
                {
                    float a = Random.Range(0f, Mathf.PI * 2f), d = Random.Range(420f, 950f);
                    Vector3 p = ear + new Vector3(Mathf.Cos(a) * d, Random.Range(15f, 40f), Mathf.Sin(a) * d);
                    float k = Mathf.Clamp01((z.south - 0.35f) / 0.4f) * (_indoorTarget > 0.5f ? 0.6f : 1f);
                    float vol = (shell ? Random.Range(0.22f, 0.34f) : Random.Range(0.12f, 0.2f)) * k * MasterVolume;
                    float pitch = shell ? Random.Range(0.62f, 0.8f) : Random.Range(0.92f, 1.04f);
                    CombatFX.PlayAt(clip, p, vol, pitch, 1500f, 5000f, 0f, shell ? Random.Range(450f, 800f) : Random.Range(900f, 1600f));
                }
            }
        }
        if (now >= _nextGust)
        {
            _nextGust = now + Random.Range(9f, 22f);
            float windy = (sky == "Storm" ? 0.8f : sky == "Overcast" || sky == "Cloudy" ? 0.45f : 0.15f) + z.snow * 0.5f + z.desert * 0.2f;
            if (Random.value < windy)
                CombatFX.PlayAt(EnvCatalog.Pick(cat.gust), Around(ear, 18f, 34f, 3f, 9f), Mathf.Clamp01(0.2f + windy * 0.35f) * MasterVolume, Random.Range(0.85f, 1.1f), 12f, 90f);
        }
    }

    static Vector3 Around(Vector3 p, float r0, float r1, float y0, float y1)
    {
        float a = Random.Range(0f, Mathf.PI * 2f), r = Random.Range(r0, r1);
        return p + new Vector3(Mathf.Cos(a) * r, Random.Range(y0, y1), Mathf.Sin(a) * r);
    }

    // Thunder rolling in from the side of the strike: dist01 0 = close (sharp crack) .. 1 = far away (low rumble).
    public static void Thunder(Vector3 dir, float dist01)
    {
        var cat = EnvCatalog.I;
        var ear = CombatFX.Listener;
        if (cat == null || ear == null) return;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
        Vector3 p = ear.position + dir.normalized * Mathf.Lerp(60f, 900f, dist01) + Vector3.up * Mathf.Lerp(120f, 300f, dist01);
        float vol = Mathf.Lerp(1f, 0.55f, dist01) * MasterVolume;
        float pitch = Mathf.Lerp(1.05f, 0.78f, dist01) * Random.Range(0.95f, 1.05f);
        CombatFX.PlayAt(EnvCatalog.Pick(cat.thunder), p, vol, pitch, 2000f, 6000f, 0f, Mathf.Lerp(22000f, 1800f, dist01));
    }
}
