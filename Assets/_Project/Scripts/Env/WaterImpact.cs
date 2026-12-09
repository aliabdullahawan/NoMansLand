using UnityEngine;

// A round hitting water: a thin white spout of drops thrown up, a puff of spray and a ring of foam spreading on the
// surface. Three shared world-space particle systems: a hit only emits into them, nothing is made per shot. The
// materials are copies of the particle pack's water-splash materials (the shader set-up the grenade splash already
// uses, so it is in builds) with plain see-through blending and white textures made here; dimmer at night.
public class WaterImpact : MonoBehaviour
{
    static WaterImpact _i;
    static bool _failed;
    ParticleSystem _spout, _spray, _ring;

    /// <summary>strength: about 1 for a rifle round, less for a pistol or a shotgun pellet, more for a sniper.</summary>
    public static bool Hit(Vector3 pos, float strength)
    {
        var w = Get();
        if (w == null) return false;
        w.Emit(pos, Mathf.Clamp(strength, 0.4f, 1.6f));
        return true;
    }

    static WaterImpact Get()
    {
        if (_i != null || _failed) return _i;
        var ec = EnvCatalog.I;
        if (ec == null || ec.waterSplash == null) return null;
        var go = new GameObject("WaterImpacts");
        DontDestroyOnLoad(go);
        var wi = go.AddComponent<WaterImpact>();
        if (!wi.Build(ec.waterSplash)) { Destroy(go); _failed = true; return null; }
        _i = wi;
        return _i;
    }

    static Material MatOf(GameObject prefab, string child)
    {
        foreach (var r in prefab.GetComponentsInChildren<ParticleSystemRenderer>(true))
            if (r.name == child && r.sharedMaterial != null) return r.sharedMaterial;
        return null;
    }

    bool Build(GameObject prefab)
    {
        var src = MatOf(prefab, "SmallDrops");
        if (src == null) return false;

        _spout = Make("Spout", src, DropTex(), ParticleSystemRenderMode.Stretch, 1f, 600);
        var r = _spout.GetComponent<ParticleSystemRenderer>();
        r.velocityScale = 0.045f; r.lengthScale = 1.5f;
        Fade(_spout, 0.6f);
        var sz = _spout.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.55f));

        _spray = Make("Spray", src, MistTex(), ParticleSystemRenderMode.Billboard, 0.2f, 160);
        Fade(_spray, 0.3f);
        var sz2 = _spray.sizeOverLifetime; sz2.enabled = true; sz2.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 1.25f));

        _ring = Make("Ring", src, RingTex(), ParticleSystemRenderMode.HorizontalBillboard, 0f, 60);
        Fade(_ring, 0.2f);
        var sz3 = _ring.sizeOverLifetime; sz3.enabled = true; sz3.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f, 0f, 2.4f), new Keyframe(1f, 1f, 0.2f, 0f)));
        return true;
    }

    ParticleSystem Make(string name, Material src, Texture2D tex, ParticleSystemRenderMode mode, float gravity, int max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.gravityModifier = gravity; main.maxParticles = max;
        main.startSpeed = 0f; main.startLifetime = 1f; main.startSize = 0.1f;
        var em = ps.emission; em.enabled = false;           // only Emit()
        var sh = ps.shape; sh.enabled = false;
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = mode;
        // plain see-through blending (the pack's material adds light): only the blend factors and the picture change
        var m = new Material(src) { name = name + " (bullet splash)" };
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        m.renderQueue = 3000;
        rend.sharedMaterial = m;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rend.receiveShadows = false;
        ps.Play();
        return ps;
    }

    // alpha holds, then fades out over the rest of the life
    static void Fade(ParticleSystem ps, float from)
    {
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, from), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    // white spray is lit by the sky: full by day, grey at night
    static float Lum()
    {
        var p = TimeOfDayApplier.Presets[Mathf.Clamp(TimeOfDayApplier.Current, 0, TimeOfDayApplier.Presets.Length - 1)];
        return Mathf.Lerp(0.95f, 0.3f, p.darkness);
    }

    void Emit(Vector3 pos, float s)
    {
        float l = Lum();
        Color white = new Color(0.93f * l, 0.97f * l, 1f * l, 1f);
        // the spout: drops thrown up in a narrow cone, falling back
        int n = Mathf.RoundToInt(Random.Range(12, 18) * Mathf.Lerp(0.6f, 1f, s));
        for (int k = 0; k < n; k++)
        {
            Vector2 c = Random.insideUnitCircle * 0.3f;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos + new Vector3(c.x, 0.01f, c.y) * 0.25f,
                velocity = new Vector3(c.x, 1f, c.y).normalized * Random.Range(1.6f, 4.4f) * Mathf.Sqrt(s),
                startSize = Random.Range(0.03f, 0.055f) * s,
                startLifetime = Random.Range(0.4f, 0.8f),
                startColor = new Color(white.r, white.g, white.b, Random.Range(0.8f, 1f)),
            };
            _spout.Emit(ep, 1);
        }
        // the jet: a few fast drops straight up in the middle, the tall white streak you see first
        for (int k = 0; k < 4; k++)
        {
            Vector2 c = Random.insideUnitCircle * 0.08f;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos + Vector3.up * 0.02f,
                velocity = new Vector3(c.x, 1f, c.y).normalized * Random.Range(3.8f, 5.6f) * Mathf.Sqrt(s),
                startSize = Random.Range(0.055f, 0.08f) * s,
                startLifetime = Random.Range(0.45f, 0.7f),
                startColor = new Color(white.r, white.g, white.b, 0.9f),
            };
            _spout.Emit(ep, 1);
        }
        // spray: a few puffs low over the spot
        for (int k = 0; k < 3; k++)
        {
            Vector2 c = Random.insideUnitCircle * 0.5f;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos + Vector3.up * (Random.Range(0.06f, 0.2f) * s),
                velocity = new Vector3(c.x, Random.Range(0.6f, 1.4f), c.y) * Mathf.Sqrt(s),
                startSize = Random.Range(0.35f, 0.6f) * s,
                startLifetime = Random.Range(0.5f, 0.8f),
                rotation = Random.Range(0f, 360f),
                startColor = new Color(white.r, white.g, white.b, 0.62f),
            };
            _spray.Emit(ep, 1);
        }
        // the ring of foam
        var rp = new ParticleSystem.EmitParams
        {
            position = pos + Vector3.up * 0.02f,
            startSize = Random.Range(0.75f, 1.05f) * s,
            startLifetime = Random.Range(0.8f, 1.1f),
            rotation = Random.Range(0f, 360f),
            startColor = new Color(white.r, white.g, white.b, 0.6f),
        };
        _ring.Emit(rp, 1);
    }

    // ------------------------------------------------------------------ pictures (white; the shape is in the alpha)
    static Texture2D NewTex(int size, string name) =>
        new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = name };

    static Texture2D DropTex()
    {
        const int S = 32;
        var t = NewTex(S, "SplashDrop");
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 2.2f)));
            }
        t.Apply(true, true);
        return t;
    }

    static Texture2D MistTex()
    {
        const int S = 64;
        var t = NewTex(S, "SplashMist");
        var rng = new System.Random(5150);
        // a few soft lumps make it ragged rather than a clean disc
        var lumps = new Vector3[7];
        for (int i = 0; i < lumps.Length; i++)
            lumps[i] = new Vector3((float)rng.NextDouble() * 0.9f - 0.45f, (float)rng.NextDouble() * 0.9f - 0.45f, 0.25f + (float)rng.NextDouble() * 0.25f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                float a = 0f;
                foreach (var b in lumps)
                {
                    float ex = dx - b.x, ey = dy - b.y;
                    a += Mathf.Exp(-(ex * ex + ey * ey) / (2f * b.z * b.z)) * 0.55f;
                }
                float edge = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 1.6f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a) * edge));
            }
        t.Apply(true, true);
        return t;
    }

    static Texture2D RingTex()
    {
        const int S = 128;
        var t = NewTex(S, "SplashRing");
        var rng = new System.Random(77);
        var wob = new float[12];
        for (int i = 0; i < wob.Length; i++) wob[i] = (float)rng.NextDouble();
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = (Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f) * wob.Length;
                int i0 = (int)ang % wob.Length, i1 = (i0 + 1) % wob.Length;
                float w = Mathf.Lerp(wob[i0], wob[i1], ang - Mathf.Floor(ang));
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.8f) / (0.05f + 0.03f * w), 2f));      // the bright edge
                float inner = r < 0.8f ? 0.18f * Mathf.SmoothStep(0.2f, 0.8f, r) : 0f;        // thin foam inside
                float a = Mathf.Clamp01(ring * (0.65f + 0.35f * w) + inner);
                if (r > 0.98f) a = 0f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply(true, true);
        return t;
    }
}
