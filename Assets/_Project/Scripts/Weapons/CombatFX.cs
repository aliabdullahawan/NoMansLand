using System.Collections.Generic;
using UnityEngine;

// Client-side look and sound of combat: muzzle flash + light, tracers, surface impacts and bullet holes, blood,
// spent cases, gunshots, explosions and camera shake. Nothing here touches gameplay; the server already decided the hits.
// Sound is fully 3D (see Hear): every world sound is panned by direction and shaped by where it is from the listener's
// head - near / far / very far (clip, loudness, air absorption, travel delay, silent past its range), behind (duller),
// below (through the floor: muffled, bassy), above (thin), behind a wall (occluded: muffled and quieter).
public class CombatFX : MonoBehaviour
{
    public const int ViewLayer = 30;          // first-person gun layer (drawn by the overlay camera)
    const int RayMask = ~(1 << 2);            // never the invisible sector walls / dropped guns / cases

    static CombatFX _i;
    static CombatFX I
    {
        get
        {
            if (_i == null)
            {
                var go = new GameObject("CombatFX");
                DontDestroyOnLoad(go);
                _i = go.AddComponent<CombatFX>();
                _i.Init();
            }
            return _i;
        }
    }

    // ------------------------------------------------------------------ pools
    class Voice { public AudioSource src; public AudioLowPassFilter lp; public AudioHighPassFilter hp; }
    static AnimationCurve _flat;
    readonly List<Voice> _voices = new List<Voice>();
    int _nextVoice;
    readonly List<Light> _lights = new List<Light>();
    readonly List<float> _lightEnd = new List<float>();
    readonly List<float> _lightPeak = new List<float>();
    class Tracer { public LineRenderer lr; public Vector3 a, b; public float t, len; public bool on; }
    readonly List<Tracer> _tracers = new List<Tracer>();
    readonly Queue<GameObject> _holes = new Queue<GameObject>();
    readonly Dictionary<int, int> _surfaceCache = new Dictionary<int, int>();
    Material _tracerMat;
    static float _shake;

    void Init()
    {
        for (int i = 0; i < 48; i++)
        {
            var g = new GameObject("Voice" + i); g.transform.SetParent(transform, false);
            var v = new Voice { src = g.AddComponent<AudioSource>(), lp = g.AddComponent<AudioLowPassFilter>(), hp = g.AddComponent<AudioHighPassFilter>() };
            v.src.playOnAwake = false; v.src.dopplerLevel = 0f; v.src.spread = 30f;
            v.lp.cutoffFrequency = 22000f; v.hp.cutoffFrequency = 10f;
            _voices.Add(v);
        }
        for (int i = 0; i < 6; i++)
        {
            var g = new GameObject("FlashLight" + i); g.transform.SetParent(transform, false);
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false;
            l.color = new Color(1f, 0.72f, 0.38f);
            _lights.Add(l); _lightEnd.Add(0f); _lightPeak.Add(0f);
        }
        _flat = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 1f));
        var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        _tracerMat = new Material(sh);
        _tracerMat.color = new Color(1f, 0.82f, 0.5f, 0.9f);
    }

    void Update()
    {
        float now = Time.time;
        for (int i = 0; i < _lights.Count; i++)
        {
            var l = _lights[i];
            if (!l.enabled) continue;
            float left = _lightEnd[i] - now;
            if (left <= 0f) l.enabled = false;
            else l.intensity = _lightPeak[i] * Mathf.Clamp01(left / 0.06f);
        }
        float dt = Time.deltaTime;
        foreach (var t in _tracers)
        {
            if (!t.on) continue;
            t.t += dt * 420f;
            float total = Vector3.Distance(t.a, t.b);
            if (t.t - t.len > total) { t.on = false; t.lr.enabled = false; continue; }
            Vector3 d = (t.b - t.a).normalized;
            t.lr.SetPosition(0, t.a + d * Mathf.Clamp(t.t - t.len, 0f, total));
            t.lr.SetPosition(1, t.a + d * Mathf.Clamp(t.t, 0f, total));
        }
        _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.2f);
    }

    // Small random camera rotation while something big went off nearby (PlayerLook adds it).
    public static Vector3 ShakeEuler()
    {
        if (_shake <= 0.001f) return Vector3.zero;
        float t = Time.time * 38f, a = _shake * _shake * 2.2f;
        return new Vector3((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * a, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * a, (Mathf.PerlinNoise(t, t) - 0.5f) * a * 0.6f);
    }

    // ------------------------------------------------------------------ audio
    static AudioListener _listener; static float _listenerSearch = -99f;
    static Transform Ear
    {
        get
        {
            if ((_listener == null || !_listener.isActiveAndEnabled) && Time.unscaledTime - _listenerSearch > 0.5f)
            {
                _listenerSearch = Time.unscaledTime;
                _listener = null;
                foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled) { _listener = l; break; }
            }
            if (_listener != null && _listener.isActiveAndEnabled) return _listener.transform;
            var cam = Camera.main;
            return cam != null ? cam.transform : null;
        }
    }
    static Vector3 ListenerPos { get { var t = Ear; return t != null ? t.position : Vector3.zero; } }

    // how each cue changes a sound (cutoff = low-pass multiplier, gain = loudness multiplier)
    public static float BehindCut = 0.42f, BehindGain = 0.8f;
    public static float BelowCut = 0.22f, BelowGain = 0.62f;
    public static float AboveHighPass = 650f, AboveGain = 0.85f;
    public static float OccludedCut = 0.25f, OccludedGain = 0.5f;
    // loudness falls as (minDist / d)^Rolloff: 1 = the inverse-distance law; a little less keeps far gunfire readable
    public static float Rolloff = 0.75f;

    /// <summary>What reaches the listener from a sound at src: loudness, low-pass, high-pass, and the cues behind them.</summary>
    public struct Heard
    {
        public bool audible;
        public float gain, cutoff, highPass, distance, behind, below, above;
        public bool occluded;
        public override string ToString() =>
            audible ? $"d {distance:0}m gain {gain:0.000} lp {cutoff:0}Hz hp {highPass:0}Hz behind {behind:0.00} below {below:0.00} above {above:0.00} occluded {occluded}" : $"d {distance:0}m silent";
    }

    /// <param name="minDist">full loudness up to here</param>
    /// <param name="range">silent from here on (the loudness fades to nothing over its last quarter)</param>
    public static Heard Hear(Vector3 src, Vector3 earPos, Quaternion earRot, float minDist, float range, bool occlusion)
    {
        var h = new Heard { gain = 1f, cutoff = 22000f, highPass = 10f };
        Vector3 to = src - earPos;
        float d = to.magnitude;
        h.distance = d;
        if (d >= range) return h;
        h.audible = true;
        // loudness: falls with distance past minDist (Rolloff), faded out over the last quarter of the range
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range * 0.75f, range, d));
        h.gain = Mathf.Pow(minDist / Mathf.Max(minDist, d), Rolloff) * fade;
        // air absorption: the farther, the duller
        h.cutoff = Mathf.Lerp(22000f, 1100f, Mathf.Pow(d / range, 0.6f));
        if (d > 0.5f)
        {
            Vector3 dir = to / d;
            h.behind = Mathf.Clamp01((-(Quaternion.Inverse(earRot) * dir).z - 0.15f) / 0.85f);
            // up / down: steep enough and at least a storey away (floors are horizontal)
            float flat = new Vector2(to.x, to.z).magnitude;
            float steep = Mathf.Clamp01(Mathf.Abs(to.y) / (flat + 1.5f) * 1.6f);
            float storey = Mathf.Clamp01((Mathf.Abs(to.y) - 1.5f) / 2f);
            if (to.y < 0f) h.below = steep * storey; else h.above = steep * storey;
        }
        h.cutoff *= Mathf.Lerp(1f, BehindCut, h.behind) * Mathf.Lerp(1f, BelowCut, h.below);
        h.gain *= Mathf.Lerp(1f, BehindGain, h.behind) * Mathf.Lerp(1f, BelowGain, h.below) * Mathf.Lerp(1f, AboveGain, h.above);
        h.highPass = Mathf.Lerp(10f, AboveHighPass, h.above);
        if (occlusion && d > 1.5f && d < 250f && Blocked(earPos, src))
        {
            h.occluded = true;
            h.cutoff *= OccludedCut; h.gain *= OccludedGain;
        }
        h.cutoff = Mathf.Clamp(h.cutoff, 280f, 22000f);
        return h;
    }

    // a wall / floor / ceiling between the ear and the sound (people, and anything right at either end, don't count)
    static bool Blocked(Vector3 ear, Vector3 src)
    {
        Vector3 d = src - ear; float len = d.magnitude;
        if (len < 1e-3f) return false;
        d /= len;
        Vector3 o = ear + d * 0.5f; float max = len - 1.1f;
        for (int k = 0; k < 4 && max > 0f; k++)
        {
            if (!Physics.Raycast(o, d, out var hit, max, RayMask, QueryTriggerInteraction.Ignore)) return false;
            if (hit.collider.GetComponentInParent<Health>() == null && hit.collider.gameObject.layer != ViewLayer) return true;
            float moved = hit.distance + 0.05f; o += d * moved; max -= moved;
        }
        return false;
    }

    Voice NextVoice()
    {
        for (int k = 0; k < _voices.Count; k++)
        {
            var v = _voices[(_nextVoice + k) % _voices.Count];
            if (!v.src.isPlaying) { _nextVoice = (_nextVoice + k + 1) % _voices.Count; return v; }
        }
        var steal = _voices[_nextVoice]; _nextVoice = (_nextVoice + 1) % _voices.Count;
        steal.src.Stop();
        return steal;
    }

    // One-shot. Fully 3D sounds (spatial 1) go through Hear: silent past maxDist, shaped by direction, floors and walls.
    // delay = sound travel time; cutoff = an extra low-pass (Hz) the caller wants (suppressor ...).
    public static void PlayAt(AudioClip clip, Vector3 pos, float volume, float pitch = 1f, float minDist = 4f, float maxDist = 120f, float delay = 0f, float cutoff = 22000f, float spatial = 1f)
    {
        if (clip == null || volume <= 0f) return;
        float hp = 10f;
        bool world = spatial >= 0.99f;
        if (world)
        {
            var ear = Ear;
            if (ear != null)
            {
                var h = Hear(pos, ear.position, ear.rotation, minDist, maxDist, true);
                if (!h.audible || h.gain * volume < 0.004f) return;      // too far: nothing at all
                volume *= h.gain; cutoff = Mathf.Min(cutoff, h.cutoff); hp = h.highPass;
            }
        }
        var v = I.NextVoice();
        v.src.transform.position = pos;
        v.src.clip = clip; v.src.volume = Mathf.Clamp01(volume); v.src.pitch = pitch;
        v.src.spatialBlend = spatial;
        if (world)
        {
            // loudness is already worked out above: the source itself must not fade it again (only pan it)
            v.src.rolloffMode = AudioRolloffMode.Custom;
            v.src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _flat);
            v.src.minDistance = 1f; v.src.maxDistance = Mathf.Max(maxDist, 2f);
        }
        else
        {
            v.src.rolloffMode = AudioRolloffMode.Logarithmic;
            v.src.minDistance = minDist; v.src.maxDistance = maxDist;
        }
        v.lp.cutoffFrequency = cutoff;
        v.hp.cutoffFrequency = hp;
        if (delay > 0.005f) v.src.PlayDelayed(delay); else v.src.Play();
    }

    /// <summary>How far a gunshot carries (metres): silent beyond.</summary>
    public static float ShotRange(WeaponData w, bool suppressed)
    {
        if (w == null) return 500f;
        if (suppressed) return w.IsPistol ? 70f : 110f;
        switch (w.weaponClass)
        {
            case WeaponClass.Pistol: return 420f;
            case WeaponClass.SMG: return 480f;
            case WeaponClass.LMG: case WeaponClass.SR: return 900f;
            case WeaponClass.Launcher: return 550f;
            default: return 700f;
        }
    }

    /// <summary>Gunshot distance band: 0 near, 1 mid, 2 far, 3 very far (a dull thump), -1 out of earshot.</summary>
    public static int ShotBand(float dist, float range) =>
        dist >= range ? -1 : dist < 40f ? 0 : dist < 130f ? 1 : dist < range * 0.55f ? 2 : 3;

    public static void Play2D(AudioClip clip, float volume, float pitch = 1f)
    {
        if (clip == null) return;
        PlayAt(clip, ListenerPos, volume, pitch, 1f, 50f, 0f, 22000f, 0f);
    }

    static AudioClip Pick(AudioClip[] list)
    {
        if (list == null || list.Length == 0) return null;
        return list[Random.Range(0, list.Length)];
    }

    // Is there a roof over this point? (rooms, bunkers, under bridges) -> room echo instead of open-air tail
    public static bool IsIndoors(Vector3 p)
    {
        if (!Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, out var hit, 22f, RayMask, QueryTriggerInteraction.Ignore)) return false;
        return hit.collider.GetComponentInParent<Health>() == null;
    }

    public static void Gunshot(WeaponData w, GunStats s, Vector3 pos, bool local)
    {
        if (w == null) return;
        float dist = local ? 0f : Vector3.Distance(pos, ListenerPos);
        float range = ShotRange(w, s.suppressed);
        int band = local ? 0 : ShotBand(dist, range);
        if (band < 0) return;                                    // out of earshot
        float pitch = w.shotPitch * Random.Range(0.97f, 1.03f) * (s.suppressed ? 1.08f : 1f) * (band == 3 ? 0.94f : 1f);
        float vol = w.shotVolume * (s.suppressed ? 0.32f : 1f);
        float delay = dist / 343f;
        float cutoff = s.suppressed ? 3200f : band == 3 ? 2200f : 22000f;   // very far: only the low thump is left
        bool hasDistant = w.fireDistant != null && w.fireDistant.Length > 0;
        AudioClip shot = band >= 2 && hasDistant ? Pick(w.fireDistant) : Pick(w.fireClose);
        if (shot == null) shot = Pick(w.fireDistant);
        if (local) PlayAt(shot, pos, vol, pitch, 2f, 60f, 0f, cutoff, 0.25f);
        else
        {
            PlayAt(shot, pos, vol, pitch, s.suppressed ? 3f : 9f, range, delay, cutoff);
            // mid range: the distant crack layered under the close report, so it fades from one to the other
            if (band == 1 && hasDistant && !s.suppressed)
                PlayAt(Pick(w.fireDistant), pos, vol * Mathf.InverseLerp(40f, 130f, dist), pitch, 9f, range, delay, cutoff);
        }

        // echo / room tail (carries a little farther than the shot itself in the open)
        bool indoor = IsIndoors(pos);
        var tail = Pick(indoor ? (w.tailIndoor != null && w.tailIndoor.Length > 0 ? w.tailIndoor : w.tailOutdoor) : w.tailOutdoor);
        if (tail != null)
        {
            float tv = vol * (indoor ? 0.75f : 0.6f) * (s.suppressed ? 0.35f : 1f);
            PlayAt(tail, pos, tv, pitch, indoor ? 6f : 25f, indoor ? Mathf.Min(range, 160f) : range * 1.1f, delay + 0.03f, Mathf.Min(cutoff, indoor ? 9000f : 7000f), local ? 0.5f : 1f);
        }
        if (w.cycle != null && (local || dist < 30f))
            PlayAt(w.cycle, pos, local ? 0.8f : 0.6f, 1f, 2f, 30f, delay + Mathf.Min(0.35f, w.SecondsPerShot * 0.45f), 22000f, local ? 0.2f : 1f);
    }

    // ------------------------------------------------------------------ visuals
    static void SetLayer(GameObject go, int layer)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    public static void Flash(WeaponData w, GunStats s, Vector3 point, Quaternion rot, Transform follow, bool firstPerson)
    {
        var cat = WeaponCatalog.I;
        if (w == null || cat == null || s.suppressed) return;
        float scale = Mathf.Max(0.2f, w.flashScale) * (s.hidesFlash ? 0.45f : 1f);
        var list = firstPerson && cat.muzzleFlashes != null && cat.muzzleFlashes.Length > 0 ? cat.muzzleFlashes : cat.muzzleFlashes3P;
        if (list == null || list.Length == 0) list = cat.muzzleFlashes;
        if (list != null && list.Length > 0)
        {
            var prefab = list[Mathf.Abs(w.flashStyle) % list.Length];
            if (prefab != null)
            {
                // keep the prefab's own orientation (WarFX flashes are authored pointing along their parent's +Z)
                var go = Instantiate(prefab, point, rot * Quaternion.Euler(cat.flashEuler) * prefab.transform.localRotation);
                if (follow != null) go.transform.SetParent(follow, true);
                go.transform.localScale *= scale;
                if (firstPerson) SetLayer(go, ViewLayer);
                Destroy(go, 0.35f);
            }
        }
        I.LightFlash(point, s.hidesFlash ? 1.2f : 3.2f, 7f, 0.06f);
    }

    void LightFlash(Vector3 p, float intensity, float range, float time)
    {
        int best = 0; float oldest = float.MaxValue;
        for (int i = 0; i < _lights.Count; i++)
        {
            if (!_lights[i].enabled) { best = i; break; }
            if (_lightEnd[i] < oldest) { oldest = _lightEnd[i]; best = i; }
        }
        var l = _lights[best];
        l.transform.position = p; l.range = range; l.intensity = intensity; l.enabled = true;
        _lightEnd[best] = Time.time + time; _lightPeak[best] = intensity;
    }

    public static void TracerLine(Vector3 from, Vector3 to, float width = 0.02f)
    {
        var me = I;
        Tracer t = null;
        foreach (var x in me._tracers) if (!x.on) { t = x; break; }
        if (t == null)
        {
            if (me._tracers.Count >= 64) return;
            var g = new GameObject("Tracer"); g.transform.SetParent(me.transform, false);
            var lr = g.AddComponent<LineRenderer>();
            lr.positionCount = 2; lr.useWorldSpace = true; lr.material = me._tracerMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 1f));
            lr.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(new Color(1f, 0.6f, 0.25f), 0f), new GradientColorKey(new Color(1f, 0.92f, 0.7f), 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 1f) }
            };
            t = new Tracer { lr = lr };
            me._tracers.Add(t);
        }
        t.a = from; t.b = to; t.t = 0f; t.len = Mathf.Min(7f, Vector3.Distance(from, to) * 0.5f); t.on = true;
        t.lr.widthMultiplier = width;
        t.lr.SetPosition(0, from); t.lr.SetPosition(1, from);
        t.lr.enabled = true;
    }

    // Raycast that skips the shooter's own colliders (hitboxes around the camera).
    public static bool Cast(Vector3 origin, Vector3 dir, float max, Transform ignore, out RaycastHit hit)
    {
        for (int k = 0; k < 4; k++)
        {
            if (!Physics.Raycast(origin, dir, out hit, max, RayMask, QueryTriggerInteraction.Ignore)) return false;
            if (ignore == null || !hit.collider.transform.IsChildOf(ignore)) return true;
            float moved = hit.distance + 0.02f;
            origin += dir * moved; max -= moved;
            if (max <= 0f) break;
        }
        hit = default;
        return false;
    }

    // Full shot: flash, sound, case, tracer(s), impact(s). origin/dir = where the bullet really flew (camera / eye).
    public static void Shot(WeaponData w, GunStats s, GunModel gun, Transform fallbackMuzzle, Vector3 origin, Vector3 dir,
                            bool firstPerson, bool local, Transform shooter, int seed = 0)
    {
        if (w == null) return;
        Transform mz = gun != null && gun.muzzle != null ? gun.muzzle : fallbackMuzzle;
        Vector3 mp = gun != null ? gun.MuzzlePoint : mz != null ? mz.position : origin;
        Quaternion mr = mz != null ? mz.rotation : Quaternion.LookRotation(dir);

        Flash(w, s, mp, mr, mz, firstPerson);
        Gunshot(w, s, firstPerson ? ListenerPos + dir * 0.5f : mp, local);
        if (w.ejectsCases && !w.launcher)
        {
            float wait = w.fireMode == FireMode.Bolt || w.weaponClass == WeaponClass.Shotgun ? Mathf.Min(0.45f, w.SecondsPerShot * 0.5f) : 0f;
            if (wait <= 0f) Casing(w, gun, firstPerson);
            else I.StartCoroutine(I.CasingLater(w, gun, firstPerson, wait));
        }
        if (w.launcher) return; // the round itself is the visual

        int pellets = Mathf.Clamp(w.pellets, 1, 8);
        var rng = new System.Random(seed);
        for (int p = 0; p < pellets; p++)
        {
            Vector3 d = pellets > 1 ? PelletDir(dir, rng) : dir;
            bool hitSomething = Cast(origin, d, 600f, shooter, out var hit);
            Vector3 end = hitSomething ? hit.point : origin + d * 400f;
            float dist = Vector3.Distance(origin, end);
            // tracer: every rifle shot from 3rd person, every 3rd in first person (keeps the sight clear)
            if (dist > 4f && (!firstPerson || Random.value < 0.35f) && (pellets == 1 || p < 2))
                TracerLine(mp, end, firstPerson ? 0.012f : 0.022f);
            if (hitSomething) Impact(hit, d);
        }
    }

    // Shotgun pellet spread, identical on the server and every client (same seed).
    public static Vector3 PelletDir(Vector3 dir, System.Random rng)
    {
        return (dir + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 0.12f).normalized;
    }

    System.Collections.IEnumerator CasingLater(WeaponData w, GunModel gun, bool fp, float wait)
    {
        yield return new WaitForSeconds(wait);
        if (gun != null) Casing(w, gun, fp);
    }

    public static void Casing(WeaponData w, GunModel gun, bool firstPerson)
    {
        var cat = WeaponCatalog.I;
        if (cat == null || gun == null) return;
        if (!firstPerson && Vector3.Distance(gun.transform.position, ListenerPos) > 30f) return;
        GameObject prefab = w.weaponClass == WeaponClass.Shotgun ? cat.casingShell
            : w.IsPistol || w.weaponClass == WeaponClass.SMG ? cat.casingPistol : cat.casingRifle;
        if (prefab == null) prefab = cat.casingRifle;
        if (prefab == null) return;
        Transform port = gun.ejection != null ? gun.ejection : gun.transform;
        var go = Instantiate(prefab, port.position, port.rotation * Quaternion.Euler(0f, 90f, 0f));
        SetLayer(go, 2);
        if (go.GetComponentInChildren<Collider>() == null)
        {
            var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(0.012f, 0.012f, 0.045f);
        }
        if (!go.TryGetComponent<Rigidbody>(out var rb)) rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.02f; rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.linearVelocity = port.right * Random.Range(1.6f, 2.6f) + port.up * Random.Range(1.2f, 2.0f) - port.forward * Random.Range(0.1f, 0.6f);
        rb.angularVelocity = Random.insideUnitSphere * 25f;
        Destroy(go, 4f);
        var clip = Pick(cat.casingDrop);
        if (clip != null && Random.value < 0.8f)
        {
            Vector3 ground = port.position + Vector3.down * 1.2f;
            if (Physics.Raycast(port.position, Vector3.down, out var gh, 3f, RayMask, QueryTriggerInteraction.Ignore)) ground = gh.point;
            float fall = Mathf.Sqrt(2f * Mathf.Max(0.05f, port.position.y - ground.y) / 9.81f) + 0.12f;
            PlayAt(clip, ground, firstPerson ? 0.35f : 0.25f, Random.Range(0.9f, 1.15f), 1f, 18f, fall);
        }
    }

    // ------------------------------------------------------------------ impacts
    enum Surf { Concrete, Dirt, Wood, Metal, Sand, Soft }

    Surf Classify(Collider c)
    {
        if (c == null) return Surf.Concrete;
        int id = c.GetHashCode();
        if (_surfaceCache.TryGetValue(id, out int s)) return (Surf)s;
        Surf res = Surf.Concrete;
        if (c is TerrainCollider) res = Surf.Dirt;
        else
        {
            string n = c.name.ToLowerInvariant();
            var r = c.GetComponent<Renderer>(); if (r == null) r = c.GetComponentInParent<Renderer>();
            if (r != null && r.sharedMaterial != null) n += " " + r.sharedMaterial.name.ToLowerInvariant();
            if (c.transform.parent != null) n += " " + c.transform.parent.name.ToLowerInvariant();
            if (c.sharedMaterial != null) n += " " + c.sharedMaterial.name.ToLowerInvariant();
            if (Has(n, "metal", "steel", "iron", "car", "truck", "container", "pipe", "tank", "barrel", "vehicle", "rail", "sign", "fence_metal", "crane", "zip")) res = Surf.Metal;
            else if (Has(n, "wood", "plank", "crate", "door", "tree", "log", "trunk", "pallet", "fence", "bark", "pine", "hut", "cabin", "table", "chair")) res = Surf.Wood;
            else if (Has(n, "sand", "beach", "dune")) res = Surf.Sand;
            else if (Has(n, "snow", "ground", "grass", "dirt", "mud", "soil", "terrain", "hill", "field")) res = Surf.Dirt;
            else if (Has(n, "bag", "cloth", "tent", "foliage", "leaf", "bush", "hay")) res = Surf.Soft;
        }
        _surfaceCache[id] = (int)res;
        return res;
    }

    static bool Has(string n, params string[] keys)
    {
        foreach (var k in keys) if (n.Contains(k)) return true;
        return false;
    }

    public static void Impact(RaycastHit hit, Vector3 dir)
    {
        var cat = WeaponCatalog.I;
        if (cat == null || hit.collider == null) return;
        var h = hit.collider.GetComponentInParent<Health>();
        if (h != null)
        {
            if (h.IsDead) return;
            Blood(hit.point, hit.normal, dir);
            return;
        }
        var me = I;
        Surf s = me.Classify(hit.collider);
        GameObject prefab = s == Surf.Dirt ? cat.impactDirt : s == Surf.Wood ? cat.impactWood : s == Surf.Metal ? cat.impactMetal
            : s == Surf.Sand ? cat.impactSand : s == Surf.Soft ? cat.impactSoft : cat.impactConcrete;
        if (prefab == null) prefab = cat.impactConcrete ?? cat.impactDirt;
        if (prefab != null)
        {
            // impacts are authored for a floor (emitting up): turn "up" onto the surface normal
            var go = Instantiate(prefab, hit.point + hit.normal * 0.01f, Quaternion.FromToRotation(Vector3.up, hit.normal) * prefab.transform.localRotation);
            // stick to moving things (doors)
            if (hit.rigidbody != null || hit.collider.GetComponentInParent<Door>() != null) go.transform.SetParent(hit.collider.transform, true);
            me._holes.Enqueue(go);
            while (me._holes.Count > 60) { var old = me._holes.Dequeue(); if (old != null) Destroy(old); }
            Destroy(go, 14f);
        }
        float dist = Vector3.Distance(hit.point, ListenerPos);
        if (dist < 60f)
        {
            if ((s == Surf.Metal || s == Surf.Concrete) && Random.value < (s == Surf.Metal ? 0.45f : 0.15f))
                PlayAt(Pick(cat.ricochet), hit.point, 0.5f, Random.Range(0.9f, 1.15f), 3f, 60f, dist / 343f);
            else if (cat.bulletImpactDirt != null && cat.bulletImpactDirt.Length > 0)
                PlayAt(Pick(cat.bulletImpactDirt), hit.point, 0.35f, Random.Range(0.9f, 1.1f), 2f, 35f, dist / 343f);
        }
    }

    public static void Blood(Vector3 point, Vector3 normal, Vector3 dir)
    {
        var cat = WeaponCatalog.I;
        if (cat == null) return;
        Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        // spray leaving the wound along the bullet's path, landing on the ground behind the target
        if (cat.bloodHit != null)
        {
            var go = Instantiate(cat.bloodHit, point, Quaternion.LookRotation(flat) * Quaternion.Euler(cat.bloodEuler) * cat.bloodHit.transform.localRotation);
            Destroy(go, 6f);
        }
        if (cat.bloodSplat != null && Random.value < 0.6f
            && Physics.Raycast(point + flat.normalized * Random.Range(0.3f, 0.9f), Vector3.down, out var g, 2.5f, RayMask, QueryTriggerInteraction.Ignore)
            && g.collider.GetComponentInParent<Health>() == null)
        {
            var sp = Instantiate(cat.bloodSplat, g.point + g.normal * 0.01f, Quaternion.FromToRotation(Vector3.up, g.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * cat.bloodSplat.transform.localRotation);
            var me = I;
            me._holes.Enqueue(sp);
            Destroy(sp, 20f);
        }
    }

    // ------------------------------------------------------------------ explosions
    public static void Explosion(Vector3 pos, float radius, bool launcher)
    {
        var cat = WeaponCatalog.I;
        if (cat == null) return;
        bool grounded = Physics.Raycast(pos + Vector3.up * 0.3f, Vector3.down, 1.6f, RayMask, QueryTriggerInteraction.Ignore);
        GameObject prefab = launcher && cat.launcherExplosion != null ? cat.launcherExplosion : grounded && cat.explosionGround != null ? cat.explosionGround : cat.explosion;
        if (prefab != null) Destroy(Instantiate(prefab, pos, prefab.transform.localRotation), 8f);
        float dist = Vector3.Distance(pos, ListenerPos);
        PlayAt(Pick(cat.explosionClips), pos, 1f, Random.Range(0.92f, 1.05f), 18f, 1200f, dist / 343f, dist > 500f ? 1600f : 22000f);
        I.LightFlash(pos + Vector3.up * 0.6f, 14f, radius * 3.5f, 0.18f);
        float near = 1f - Mathf.Clamp01(dist / (radius * 5f));
        _shake = Mathf.Max(_shake, near * 1.4f);
        // scorch / dirt mark
        if (grounded && cat.impactDirt != null && Physics.Raycast(pos + Vector3.up * 0.3f, Vector3.down, out var g, 2f, RayMask, QueryTriggerInteraction.Ignore))
        {
            var mark = Instantiate(cat.impactDirt, g.point + g.normal * 0.02f, Quaternion.FromToRotation(Vector3.up, g.normal) * cat.impactDirt.transform.localRotation);
            mark.transform.localScale *= 6f;
            Destroy(mark, 20f);
        }
    }
}
