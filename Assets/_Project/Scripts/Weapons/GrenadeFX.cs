using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

public enum GrenadeType { Frag = 0, Flash = 1, Stun = 2, Smoke = 3, Molotov = 4 }

// What each grenade does when it goes off.
//  Frag    - blast + shrapnel (Explosives.ServerBlast); the explosion look is picked from the effect packs.
//  Flash   - a white-out for everyone who looks towards it with nothing in between (less when looking away), a long
//            ringing in the ears with the world muffled; bots that see it are blinded.
//  Stun    - concussion: a hard thump, the view shakes and turns slow, legs heavy, hearing muffled; light damage.
//  Smoke   - after a short fuse a thick cloud rolls out and stays ~22 s; nobody (bots included) sees through it.
//  Molotov - the bottle breaks where it lands: burning ground for ~9 s that hurts anyone standing in it; goes out in water.
// Everything visible / audible runs on every client from the RPC (same seed = same fire spots); damage and bot
// reactions only on the server.
public static class GrenadeFX
{
    public const float SmokeRadius = 6.5f, SmokeTime = 22f;
    public const float FireRadius = 3.4f, FireTime = 9f, FireDps = 26f;
    public const float FlashRange = 28f, StunRadius = 10f;

    // ------------------------------------------------------------------ local player effects (read by look / motor / HUD)
    static float _blind, _blindStart, _blindLen;          // white-out 0..1 at the start, fading over _blindLen
    static float _stunEnd, _stunLen, _stunAmount;
    static float _deafEnd, _deafLen, _deafAmount;

    public static float LookScale => Mathf.Lerp(1f, 0.35f, Stun01);
    public static float MoveScale => Mathf.Lerp(1f, 0.55f, Stun01);
    static float Stun01 => Time.time >= _stunEnd ? 0f : _stunAmount * Mathf.Clamp01((_stunEnd - Time.time) / Mathf.Max(0.1f, _stunLen * 0.6f));
    public static float Deaf01 => Time.time >= _deafEnd ? 0f : _deafAmount * Mathf.Clamp01((_deafEnd - Time.time) / Mathf.Max(0.1f, _deafLen * 0.7f));
    public static float White01
    {
        get
        {
            float t = Time.time - _blindStart;
            if (t >= _blindLen || _blindLen <= 0f) return 0f;
            float hold = _blindLen * 0.35f;
            return _blind * (t < hold ? 1f : 1f - (t - hold) / (_blindLen - hold));
        }
    }

    public static void ResetLocal() { _blind = 0f; _blindLen = 0f; _stunEnd = 0f; _deafEnd = 0f; }

    static void Deafen(float amount, float seconds)
    {
        if (amount <= 0.01f) return;
        if (Deaf01 < amount) { _deafAmount = amount; _deafLen = seconds; _deafEnd = Time.time + seconds; }
    }

    // ------------------------------------------------------------------ smoke zones (bots can't see through)
    struct Zone { public Vector3 pos; public float radius, start, end; }
    static readonly List<Zone> _zones = new List<Zone>();

    public static void AddSmoke(Vector3 pos, float radius, float seconds)
    {
        _zones.RemoveAll(z => z.end < Time.time);
        _zones.Add(new Zone { pos = pos + Vector3.up * 1.2f, radius = radius, start = Time.time, end = Time.time + seconds });
    }

    /// <summary>Is the line from a to b hidden by a smoke cloud?</summary>
    public static bool SmokeBlocks(Vector3 a, Vector3 b)
    {
        float now = Time.time;
        foreach (var z in _zones)
        {
            if (now > z.end || now < z.start + 1.2f) continue;           // the cloud needs a moment to build up
            float grow = Mathf.Clamp01((now - z.start - 1.2f) / 2.5f) * Mathf.Clamp01((z.end - now) / 3f);
            float r = z.radius * Mathf.Lerp(0.5f, 1f, grow);
            Vector3 ab = b - a; float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-4f ? Mathf.Clamp01(Vector3.Dot(z.pos - a, ab) / len2) : 0f;
            if ((a + ab * t - z.pos).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ client: what you see and hear
    public static void Explode(GrenadeType type, int id, Vector3 pos)
    {
        bool wet = InWater(pos, out float level);
        switch (type)
        {
            case GrenadeType.Frag: Frag(id, pos, wet, level); break;
            case GrenadeType.Flash: Flash(pos); break;
            case GrenadeType.Stun: Stun(pos); break;
            case GrenadeType.Smoke: Smoke(id, pos, wet); break;
            case GrenadeType.Molotov: Molotov(id, pos, wet, level); break;
        }
    }

    static bool InWater(Vector3 pos, out float level) => WaterBody.SurfaceAt(pos, out level) && pos.y < level + 0.25f;

    static void Frag(int id, Vector3 pos, bool wet, float level)
    {
        var wc = WeaponCatalog.I; var ec = EnvCatalog.I;
        GameObject look = null;
        // the look of the blast: one of the pack explosions (same pick on every client)
        if (ec != null && ec.explosions != null && ec.explosions.Length > 0 && (id % 3) != 0) look = EnvCatalog.PickBy(ec.explosions, id / 3);
        CombatFX.Explosion(pos, wc != null ? wc.grenadeRadius : 7.5f, false, look);
        if (wet) Splash(new Vector3(pos.x, level, pos.z), 1.6f);
    }

    static void Flash(Vector3 pos)
    {
        var ec = EnvCatalog.I; var wc = WeaponCatalog.I;
        CombatFX.LightAt(pos + Vector3.up * 0.4f, 60f, 30f, 0.16f, new Color(0.95f, 0.97f, 1f));
        var bang = ec != null ? EnvCatalog.Pick(ec.bang) : null;
        if (bang == null && wc != null) bang = PickClip(wc.explosionClips);
        CombatFX.PlayAt(bang, pos, 1f, 1.35f, 14f, 500f, Vector3.Distance(pos, EarPos) / 343f);
        CombatFX.AddShake(0.35f);
        // the local player: how much of the flash reaches the eyes
        var cam = Camera.main;
        if (cam == null || !LocalAlive()) return;
        Vector3 eye = cam.transform.position, to = pos + Vector3.up * 0.15f - eye;
        float d = to.magnitude;
        if (d > FlashRange) return;
        bool clear = !Physics.Linecast(eye, pos + Vector3.up * 0.15f, out var hit, ~((1 << 2) | (1 << CombatFX.ViewLayer)), QueryTriggerInteraction.Ignore)
                     || hit.collider.GetComponentInParent<Health>() != null;
        float facing = Vector3.Dot(cam.transform.forward, to / Mathf.Max(d, 0.01f));
        float k = clear ? (facing > 0.3f ? 1f : facing > -0.2f ? 0.55f : 0.2f) : (d < 4f ? 0.15f : 0f);
        k *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f, FlashRange, d));
        if (k > 0.02f)
        {
            _blind = Mathf.Max(White01, Mathf.Clamp01(k * 1.1f));
            _blindStart = Time.time; _blindLen = Mathf.Lerp(1.2f, 5.5f, k);
        }
        float ears = 1f - Mathf.InverseLerp(4f, 18f, d);
        if (ears > 0.05f)
        {
            Deafen(Mathf.Clamp01(ears), Mathf.Lerp(2f, 6f, ears));
            if (!GameAudio.Ui(Tinnitus, Mathf.Clamp01(ears * 0.55f))) CombatFX.Play2D(Tinnitus, Mathf.Clamp01(ears * 0.55f), 1f);
        }
    }

    static void Stun(Vector3 pos)
    {
        var ec = EnvCatalog.I; var wc = WeaponCatalog.I;
        CombatFX.LightAt(pos + Vector3.up * 0.4f, 22f, 16f, 0.1f, new Color(1f, 0.92f, 0.8f));
        var bang = ec != null ? EnvCatalog.Pick(ec.bang) : null;
        if (bang == null && wc != null) bang = PickClip(wc.explosionClips);
        CombatFX.PlayAt(bang, pos, 1f, 0.8f, 12f, 400f, Vector3.Distance(pos, EarPos) / 343f, 9000f);
        var cam = Camera.main;
        if (cam == null || !LocalAlive()) return;
        float d = Vector3.Distance(cam.transform.position, pos);
        if (d > StunRadius * 1.6f) return;
        bool clear = !Physics.Linecast(cam.transform.position, pos + Vector3.up * 0.2f, ~((1 << 2) | (1 << CombatFX.ViewLayer)), QueryTriggerInteraction.Ignore);
        float k = (1f - Mathf.InverseLerp(2f, StunRadius * 1.6f, d)) * (clear ? 1f : 0.45f);
        if (k <= 0.03f) return;
        CombatFX.AddShake(Mathf.Lerp(0.6f, 1.6f, k));
        _stunAmount = Mathf.Max(Stun01, k); _stunLen = Mathf.Lerp(1.5f, 4.5f, k); _stunEnd = Time.time + _stunLen;
        Deafen(k * 0.8f, Mathf.Lerp(1.5f, 4f, k));
    }

    static void Smoke(int id, Vector3 pos, bool wet)
    {
        AddSmoke(pos, SmokeRadius, SmokeTime);
        var ec = EnvCatalog.I;
        var hiss = ec != null ? EnvCatalog.Pick(ec.smokeHiss) : null;
        if (hiss != null) CombatFX.PlayAt(hiss, pos, 0.75f, Random.Range(0.95f, 1.05f), 3f, 45f);
        // the colour of the can: mostly white, sometimes a signal colour (same on every client)
        Color[] tints = { new Color(0.86f, 0.86f, 0.86f), new Color(0.82f, 0.84f, 0.86f), new Color(0.9f, 0.9f, 0.88f), new Color(0.45f, 0.75f, 0.42f), new Color(0.85f, 0.35f, 0.3f), new Color(0.62f, 0.45f, 0.78f), new Color(0.92f, 0.82f, 0.36f) };
        Color tint = tints[(id & 0x7fffffff) % tints.Length];
        var root = new GameObject("SmokeCloud");
        root.transform.position = pos;
        var ps = MakeSmokeCloud(root.transform, tint, ec != null ? ec.smokeMat : null);
        // a burst plume from the pack on top, now and then
        if (ec != null && ec.smokeCloud != null && (id % 2) == 0)
        {
            var plume = Object.Instantiate(ec.smokeCloud, pos, Quaternion.identity, root.transform);
            plume.transform.localScale = Vector3.one * 2.2f;
        }
        root.AddComponent<FxLife>().Init(SmokeTime, 7f, new[] { ps }, null);
    }

    static ParticleSystem MakeSmokeCloud(Transform parent, Color tint, Material mat)
    {
        var go = new GameObject("Cloud");
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = SmokeTime; main.loop = false; main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 13f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(3f, 5.5f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        Color c = new Color(tint.r, tint.g, tint.b, 0.92f);
        main.startColor = new ParticleSystem.MinMaxGradient(c, c * 0.92f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 420;
        main.gravityModifier = -0.012f;
        var em = ps.emission;
        em.rateOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 34f), new Keyframe(0.15f, 26f), new Keyframe(0.8f, 16f), new Keyframe(1f, 0f)));
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 1.2f;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.45f); vel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.25f); vel.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.35f);
        var limit = ps.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 0.9f; limit.dampen = 0.12f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.85f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = gr;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.5f)));
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        if (mat != null) r.sharedMaterial = mat;
        ps.Play();
        return ps;
    }

    static void Molotov(int id, Vector3 pos, bool wet, float level)
    {
        var ec = EnvCatalog.I;
        var glass = ec != null ? EnvCatalog.Pick(ec.glassBreak) : null;
        CombatFX.PlayAt(glass, pos, 1f, Random.Range(0.9f, 1.1f), 4f, 70f);
        if (wet) { Splash(new Vector3(pos.x, level, pos.z), 0.8f); return; }      // the flame goes out
        var root = new GameObject("MolotovFire");
        root.transform.position = pos;
        var rng = new System.Random(id);
        var fx = new List<ParticleSystem>();
        int n = 6 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = i == 0 ? 0f : Mathf.Sqrt((float)rng.NextDouble()) * FireRadius * 0.85f;
            Vector3 p = pos + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var g, 3f, ~((1 << 2) | (1 << CombatFX.ViewLayer)), QueryTriggerInteraction.Ignore)) p = g.point;
            if (WaterBody.SurfaceAt(p, out float wl) && p.y < wl + 0.05f) continue;    // no fire on the water
            GameObject[] pool = ec == null ? null : i == 0 ? First(ec.fireMedium, ec.fireSmall, ec.fireFloor) : (rng.Next(2) == 0 ? First(ec.fireFloor, ec.fireSmall) : First(ec.fireSmall, ec.fireFloor));
            GameObject prefab = pool != null && pool.Length > 0 ? pool[rng.Next(pool.Length)] : null;
            if (prefab == null) continue;
            var f = Object.Instantiate(prefab, p, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), root.transform);
            f.transform.localScale *= i == 0 ? 1f : 0.55f + (float)rng.NextDouble() * 0.45f;
            foreach (var s in f.GetComponentsInChildren<ParticleSystem>(true)) fx.Add(s);
            foreach (var au in f.GetComponentsInChildren<AudioSource>(true)) Object.Destroy(au);    // the fire sound is ours
        }
        // light and crackle
        var lg = new GameObject("FireLight");
        lg.transform.SetParent(root.transform, false);
        lg.transform.position = pos + Vector3.up * 0.9f;
        var light = lg.AddComponent<Light>();
        light.type = LightType.Point; light.color = new Color(1f, 0.55f, 0.22f); light.range = 11f; light.intensity = 5f; light.shadows = LightShadows.None;
        var em = root.AddComponent<AmbientEmitter>();
        em.kind = AmbientEmitter.Kind.Fire; em.range = 40f; em.near = 3f; em.volume = 0.9f;
        CombatFX.PlayAt(PickClip(WeaponCatalog.I != null ? WeaponCatalog.I.explosionClips : null), pos, 0.35f, 0.62f, 6f, 120f, Vector3.Distance(pos, EarPos) / 343f, 2500f);
        root.AddComponent<FxLife>().Init(FireTime, 3.5f, fx.ToArray(), light);
    }

    public static void Splash(Vector3 pos, float size)
    {
        var ec = EnvCatalog.I;
        if (ec != null && ec.waterSplash != null)
        {
            var s = Object.Instantiate(ec.waterSplash, pos, Quaternion.identity);
            s.transform.localScale *= size;
            Object.Destroy(s, 6f);
        }
        if (ec != null) CombatFX.PlayAt(EnvCatalog.Pick(ec.stepWater), pos, Mathf.Clamp01(0.6f * size), 0.7f, 4f, 60f);
    }

    static GameObject[] First(params GameObject[][] lists)
    {
        foreach (var l in lists) if (l != null && l.Length > 0) return l;
        return null;
    }

    static AudioClip PickClip(AudioClip[] list) => list == null || list.Length == 0 ? null : list[Random.Range(0, list.Length)];

    static Vector3 EarPos { get { var e = CombatFX.Listener; return e != null ? e.position : Vector3.zero; } }

    static bool LocalAlive()
    {
        var p = NetworkClient.localPlayer;
        if (p == null) return false;
        var h = p.GetComponent<Health>();
        return h == null || !h.IsDead;
    }

    // the ringing in the ears (made once)
    static AudioClip _tinnitus;
    static AudioClip Tinnitus
    {
        get
        {
            if (_tinnitus != null) return _tinnitus;
            const int rate = 44100; const float len = 5f;
            int n = (int)(rate * len);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t / 0.05f) * Mathf.Pow(1f - t / len, 1.6f);
                float wob = 1f + 0.004f * Mathf.Sin(t * 2f * Mathf.PI * 3.1f);
                d[i] = env * (0.6f * Mathf.Sin(2f * Mathf.PI * 3520f * wob * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 4170f * t)) * 0.5f;
            }
            _tinnitus = AudioClip.Create("Tinnitus", n, 1, rate, false);
            _tinnitus.SetData(d, 0);
            return _tinnitus;
        }
    }

    // ------------------------------------------------------------------ server
    [Server]
    public static void ServerFlash(Vector3 pos) => BotBrain.NotifyFlash(pos, FlashRange, 1f);

    [Server]
    public static void ServerStun(Vector3 pos, NetworkIdentity attacker)
    {
        Explosives.ServerBlast(pos, StunRadius * 0.5f, 18f, attacker);
        BotBrain.NotifyFlash(pos, StunRadius, 0.4f);
    }

    [Server]
    public static void ServerSmoke(Vector3 pos) => AddSmoke(pos, SmokeRadius, SmokeTime);

    /// <summary>Burning ground: damage over time to whoever stands in it (run by the thrower's behaviour).</summary>
    [Server]
    public static IEnumerator ServerBurn(Vector3 pos, NetworkIdentity attacker)
    {
        if (InWater(pos, out _)) yield break;
        BotBrain.NotifyBlast(pos, FireRadius * 2.5f, attacker);
        float end = Time.time + FireTime;
        var hit = new HashSet<Health>();
        while (Time.time < end)
        {
            hit.Clear();
            foreach (var c in Physics.OverlapSphere(pos + Vector3.up * 0.8f, FireRadius, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                var h = c.GetComponentInParent<Health>();
                if (h == null || h.IsDead || !hit.Add(h)) continue;
                float dy = h.transform.position.y - pos.y;
                if (dy < -1.5f || dy > 2.2f) continue;
                h.ServerTakeDamage(FireDps * 0.25f, attacker, false);
            }
            yield return new WaitForSeconds(0.25f);
        }
    }
}

// Lets an effect burn / puff for its time, then stops the emitters, dims the light and cleans up.
public class FxLife : MonoBehaviour
{
    float _end, _fade; ParticleSystem[] _fx; Light _light; float _base; bool _stopped;

    public void Init(float seconds, float fadeSeconds, ParticleSystem[] fx, Light light)
    {
        _end = Time.time + seconds; _fade = fadeSeconds; _fx = fx; _light = light;
        _base = light != null ? light.intensity : 0f;
    }

    void Update()
    {
        float now = Time.time;
        if (_light != null)
        {
            float k = now < _end ? 1f : 1f - (now - _end) / _fade;
            _light.intensity = _base * Mathf.Clamp01(k) * (0.82f + 0.18f * Mathf.PerlinNoise(now * 9f, 0.3f));
        }
        if (!_stopped && now >= _end)
        {
            _stopped = true;
            if (_fx != null) foreach (var p in _fx) if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var em = GetComponent<AmbientEmitter>();
            if (em != null) em.volume *= 0.5f;
        }
        if (now >= _end + _fade) Destroy(gameObject);
    }
}
