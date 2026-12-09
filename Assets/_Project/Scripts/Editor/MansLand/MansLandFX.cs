using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Water (sea, lake, pond), reflection probe, map lights (street lamps, flood lights, lanterns, fires),
// fire / smoke particles, zip lines and the dawn / noon / night post-processing volumes.
public static partial class MansLandBuilder
{
    const string GenTexDir = ArtDir + "/Textures/Generated";
    static Material _fireMat, _smokeMat, _glowMat, _glowFireMat;

    // ================================================================== generated textures + materials
    static Texture2D SavePng(Texture2D t, string name, bool normal, bool alpha)
    {
        Directory.CreateDirectory(GenTexDir);
        string p = GenTexDir + "/" + name + ".png";
        File.WriteAllBytes(p, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
        var imp = (TextureImporter)AssetImporter.GetAtPath(p);
        imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        imp.alphaIsTransparency = alpha;
        imp.wrapMode = normal ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    // tileable ripple normal map: sum of sines with integer frequencies
    static Texture2D WaterNormal()
    {
        const int N = 512;
        var waves = new List<Vector4>();   // kx, ky, amp, phase
        var rnd = new System.Random(7);
        for (int i = 0; i < 26; i++)
        {
            int kx = rnd.Next(-9, 10), ky = rnd.Next(-9, 10);
            if (kx == 0 && ky == 0) continue;
            float k = Mathf.Sqrt(kx * kx + ky * ky);
            waves.Add(new Vector4(kx, ky, 1f / Mathf.Pow(k, 1.3f), (float)rnd.NextDouble() * 6.283f));
        }
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N * 6.2831853f, v = y / (float)N * 6.2831853f, dx = 0f, dy = 0f;
                foreach (var w in waves)
                {
                    float c = Mathf.Cos(w.x * u + w.y * v + w.w) * w.z;
                    dx += c * w.x; dy += c * w.y;
                }
                Vector3 n = new Vector3(-dx * 0.09f, -dy * 0.09f, 1f).normalized;
                px[y * N + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        t.SetPixels(px); t.Apply();
        return SavePng(t, "water_nor_gl", true, false);
    }

    static Texture2D PuffTexture(string name, bool flame)
    {
        const int N = 128;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float r = flame ? Mathf.Sqrt(u * u * 1.6f + (v + 0.15f) * (v + 0.15f) * 0.7f) : Mathf.Sqrt(u * u + v * v);
                float n = Mathf.PerlinNoise(x * 0.06f + (flame ? 3f : 40f), y * 0.06f) * 0.6f + Mathf.PerlinNoise(x * 0.15f, y * 0.15f + 9f) * 0.4f;
                float a = Mathf.Clamp01(1f - r);
                a = flame ? Mathf.Pow(a, 1.5f) * Mathf.Lerp(0.6f, 1.2f, n) : Mathf.Pow(a, 1.8f) * Mathf.Lerp(0.45f, 1.1f, n);
                float core = flame ? Mathf.Clamp01(1f - r * 1.8f) : 0f;
                px[y * N + x] = new Color(1f, 1f - 0.1f * (1f - core), 1f - 0.25f * (1f - core), Mathf.Clamp01(a));
            }
        t.SetPixels(px); t.Apply();
        return SavePng(t, name, false, true);
    }

    static Material SaveMat(string name, Shader sh)
    {
        string p = GenMatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        else m.shader = sh;
        return m;
    }

    static void MakeFxMaterials()
    {
        var fire = PuffTexture("fx_flame", true);
        var smoke = PuffTexture("fx_smoke", false);
        _fireMat = SaveMat("M_FX_Fire", Shader.Find("NoMansLand/ParticleFire"));
        _fireMat.SetTexture("_MainTex", fire); _fireMat.SetFloat("_Intensity", 2.6f);
        _smokeMat = SaveMat("M_FX_Smoke", Shader.Find("NoMansLand/ParticleSmoke"));
        _smokeMat.SetTexture("_MainTex", smoke);
        _glowMat = SaveMat("M_LampGlow", Shader.Find("Universal Render Pipeline/Unlit"));
        _glowMat.SetColor("_BaseColor", new Color(3.6f, 2.76f, 1.68f));
        _glowFireMat = SaveMat("M_FireGlow", Shader.Find("Universal Render Pipeline/Unlit"));
        _glowFireMat.SetColor("_BaseColor", new Color(3.5f, 1.33f, 0.35f));
        foreach (var m in new[] { _fireMat, _smokeMat, _glowMat, _glowFireMat }) EditorUtility.SetDirty(m);
    }

    // ================================================================== lights
    static readonly Color LampColor = new Color(1f, 0.78f, 0.52f), FireColor = new Color(1f, 0.55f, 0.22f), FloodColor = new Color(0.92f, 0.95f, 1f);

    static Light AddLight(Transform parent, string name, Vector3 pos, LightType type, Color col, float intensity, float range,
                          MapLight.Kind kind, Renderer glow = null, float spot = 0f, Quaternion? rot = null, ParticleSystem[] fx = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
        var l = go.AddComponent<Light>();
        l.type = type; l.color = col; l.intensity = intensity; l.range = range;
        if (type == LightType.Spot) { l.spotAngle = spot; l.innerSpotAngle = spot * 0.55f; }
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;
        l.renderMode = LightRenderMode.ForcePixel;
        var ml = go.AddComponent<MapLight>();
        ml.kind = kind; ml.baseIntensity = intensity; ml.glow = glow; ml.effects = fx;
        if (kind == MapLight.Kind.Fire)
        {
            var em = go.AddComponent<AmbientEmitter>();
            em.kind = AmbientEmitter.Kind.Fire; em.onlyWhenLit = l;
            em.range = Mathf.Clamp(range * 1.6f, 12f, 30f); em.near = 2f; em.volume = Mathf.Clamp(intensity / 12f, 0.25f, 0.7f);
        }
        return l;
    }

    static Renderer GlowBall(Transform parent, Vector3 pos, float size, Material m)
    {
        var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.DestroyImmediate(s.GetComponent<Collider>());
        s.name = "Glow";
        s.transform.SetParent(parent, false);
        s.transform.position = pos;
        s.transform.localScale = Vector3.one * size;
        var r = s.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    // average position of the top-most vertices of a placed model (= where the lamp head is)
    static Vector3 TopPoint(GameObject go, float band = 0.5f)
    {
        float maxY = float.MinValue;
        var verts = new List<Vector3>();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            foreach (var v in mf.sharedMesh.vertices) { var w = mf.transform.TransformPoint(v); verts.Add(w); if (w.y > maxY) maxY = w.y; }
        }
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var w in verts) if (w.y > maxY - band) { sum += w; n++; }
        return n > 0 ? sum / n : go.transform.position + Vector3.up * 4f;
    }

    static void StreetLamp(Transform parent, float x, float z, float yaw)
    {
        var go = Put("street_lamp_01", x, z, yaw, 1f, parent);
        if (go == null) return;
        Vector3 head = TopPoint(go, 0.6f) - Vector3.up * 0.35f;
        var glow = GlowBall(go.transform, head, 0.22f, _glowMat);
        var l = AddLight(go.transform, "LampLight", head - Vector3.up * 0.15f, LightType.Point, LampColor, 16f, 22f, MapLight.Kind.Lamp, glow);
        l.GetComponent<MapLight>().castShadows = false;   // light inside the glass head
    }

    static void Floodlight(Transform parent, float x, float z, float yaw)
    {
        var root = new GameObject("FloodLight").transform;
        root.SetParent(parent, false);
        var k = new MeshKit();
        Vector3 b = G(x, z);
        float h = 7.5f;
        k.Cylinder(b - Vector3.up * 0.3f, b + Vector3.up * h, 0.13f, 0.09f, 10, M("Cont_Frame"));
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        k.Box(b + Vector3.up * (h - 0.1f) + r * new Vector3(0f, 0f, 0.35f), new Vector3(1.4f, 0.1f, 0.1f), r, M("Cont_Frame"));
        k.Box(b + Vector3.up * 0.6f, new Vector3(0.5f, 0.8f, 0.3f), r, M("MetalPlate"));                       // switch box
        Bk(k, "flood_pole", root);
        Quaternion aim = Quaternion.Euler(38f, yaw, 0f);
        foreach (float sx in new[] { -0.45f, 0.45f })
        {
            Vector3 lp = b + Vector3.up * (h + 0.15f) + r * new Vector3(sx, 0f, 0.45f);
            var m = PutAt("security_light", lp, aim, 1.4f, root);
            var glow = GlowBall(root, lp + aim * new Vector3(0f, 0f, 0.12f), 0.16f, _glowMat);
            glow.transform.localScale = new Vector3(0.26f, 0.12f, 0.06f);
            glow.transform.rotation = aim;
            if (sx < 0f) AddLight(root, "FloodSpot", lp + r * new Vector3(0.45f, 0f, 0.1f), LightType.Spot, FloodColor, 38f, 42f, MapLight.Kind.Flood, glow, 75f, aim);
        }
    }

    static void Lantern(Transform parent, Vector3 pos)
    {
        var go = PutAt("wooden_lantern_01", pos - Vector3.up * 0.26f, Quaternion.Euler(0f, Rf(0f, 360f), 0f), 1f, parent);
        Transform t = go != null ? go.transform : parent;
        var glow = GlowBall(t, pos, 0.12f, _glowMat);
        var l = AddLight(t, "LanternLight", pos + Vector3.up * 0.05f, LightType.Point, new Color(1f, 0.7f, 0.4f), 4.5f, 10f, MapLight.Kind.Lantern, glow);
        l.GetComponent<MapLight>().castShadows = false;   // light inside the lantern
    }

    static ParticleSystem Flames(Transform parent, Vector3 pos, float size)
    {
        var go = new GameObject("Flames");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(-90f, 0f, 0f));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 2f; main.loop = true; main.playOnAwake = true; main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * size, 1.3f * size);
        main.startSize = new ParticleSystem.MinMaxCurve(0.35f * size, 0.85f * size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.5f, 0.18f), new Color(1f, 0.78f, 0.35f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 90;
        main.gravityModifier = -0.08f;
        var em = ps.emission; em.rateOverTime = 26f * size;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 7f; sh.radius = 0.24f * size;
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.2f), 0.45f), new GradientColorKey(new Color(0.7f, 0.2f, 0.05f), 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = gr;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.25f)));
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _fireMat; r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    static ParticleSystem Smoke(Transform parent, Vector3 pos, float size, float darkness = 0.25f)
    {
        var go = new GameObject("Smoke");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(-90f, 0f, 0f));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 5f; main.loop = true; main.playOnAwake = true; main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f * Mathf.Sqrt(size), 7f * Mathf.Sqrt(size));
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f * size, 1.6f * size);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f * size, 1.6f * size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        Color c = new Color(darkness, darkness, darkness * 1.02f, 0.55f);
        main.startColor = new ParticleSystem.MinMaxGradient(c, c * 1.4f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;
        var em = ps.emission; em.rateOverTime = 5f * size;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 10f; sh.radius = 0.3f * size;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.4f, 0.9f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col.color = gr;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 3f)));
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _smokeMat; r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    static void FireBarrel(Transform parent, float x, float z)
    {
        var go = Put("barrel_stove", x, z, Rf(0f, 360f), 1f, parent);
        if (go == null) return;
        Vector3 top = G(x, z) + Vector3.up * 0.86f;
        var fx = new List<ParticleSystem>();
        var pack = PackFire(go.transform, top - Vector3.up * 0.08f, FirePool(false), 0.5f);
        if (pack != null) fx.AddRange(pack); else fx.Add(Flames(go.transform, top - Vector3.up * 0.05f, 0.75f));
        fx.Add(Smoke(go.transform, top + Vector3.up * 0.6f, 0.6f));
        var glow = GlowBall(go.transform, top - Vector3.up * 0.04f, 0.42f, _glowFireMat);
        glow.transform.localScale = new Vector3(0.48f, 0.06f, 0.48f);
        AddLight(go.transform, "FireLight", top + Vector3.up * 0.45f, LightType.Point, FireColor, 5f, 11f, MapLight.Kind.Fire, null, 0f, null, fx.ToArray());
        if (go.GetComponentInChildren<Collider>() == null) go.AddComponent<CapsuleCollider>().height = 0.9f;
    }

    static void Campfire(Transform parent, float x, float z)
    {
        var root = new GameObject("Campfire").transform;
        root.SetParent(parent, false);
        root.position = G(x, z);
        var k = new MeshKit();
        for (int i = 0; i < 9; i++)
        {
            float a = i / 9f * Mathf.PI * 2f;
            Vector3 p = G(x + Mathf.Cos(a) * 0.75f, z + Mathf.Sin(a) * 0.75f);
            k.Box(p + Vector3.up * 0.08f, new Vector3(0.32f, 0.22f, 0.26f), Quaternion.Euler(Rf(-10f, 10f), a * Mathf.Rad2Deg, Rf(-10f, 10f)), M("StoneWall"));
        }
        Vector3 c = G(x, z);
        var logs = ScanLogs();
        if (logs.Count > 0)
        {
            for (int i = 0; i < 4; i++)                                                // scanned logs stacked as a teepee
            {
                float a = (i * 90f + Rf(-15f, 15f)) * Mathf.Deg2Rad;
                Vector3 foot = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.45f, tip = c + Vector3.up * 0.6f;
                PlaceLog(root, logs[R.Next(logs.Count)], (foot + tip) * 0.5f, tip - foot, 0.9f, false);
            }
            for (int i = 0; i < 2; i++)                                                // seat logs
            {
                Quaternion r = Quaternion.Euler(0f, Rf(0f, 360f), 0f);
                PlaceLog(root, logs[R.Next(logs.Count)], c + r * new Vector3(0f, 0.2f, 2.2f), r * Vector3.right, Rf(1.8f, 2.2f), true, true);
            }
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                float a = i * 45f + Rf(-10f, 10f);
                Quaternion r = Quaternion.Euler(0f, a, 0f);
                k.Cylinder(c + r * new Vector3(-0.5f, 0.05f, 0f), c + r * new Vector3(0.5f, 0.25f, 0f), 0.07f, 0.06f, 6, M("BurntWood"));
            }
            for (int i = 0; i < 2; i++)                                                // seats
            {
                float a = Rf(0f, 360f);
                Quaternion r = Quaternion.Euler(0f, a, 0f);
                Vector3 p = c + r * new Vector3(0f, 0f, 2.2f);
                k.Cylinder(p + r * new Vector3(-0.9f, 0.22f, 0f), p + r * new Vector3(0.9f, 0.22f, 0f), 0.22f, 0.2f, 10, M("Bark"));
            }
        }
        k.Bake(Unique("campfire"), root, Vector3.zero, Quaternion.identity, MeshDir, false);
        var fx = new List<ParticleSystem>();
        var pack = PackFire(root, c + Vector3.up * 0.04f, FirePool(false), Rf(0.9f, 1.15f));
        if (pack != null) fx.AddRange(pack); else fx.Add(Flames(root, c + Vector3.up * 0.1f, 1f));
        fx.Add(Smoke(root, c + Vector3.up * 1.1f, 0.8f));
        var glow = GlowBall(root, c + Vector3.up * 0.1f, 0.6f, _glowFireMat);
        glow.transform.localScale = new Vector3(0.7f, 0.1f, 0.7f);
        AddLight(root, "FireLight", c + Vector3.up * 0.8f, LightType.Point, FireColor, 7f, 14f, MapLight.Kind.Fire, null, 0f, null, fx.ToArray());
    }

    static void BurningWreck(Transform parent, float x, float z, float yaw)
    {
        var go = Put("covered_car", x, z, yaw, 1f, parent, 0.15f, 6f);
        if (go == null) return;
        PutAt("covered_car", go.transform.position, go.transform.rotation, 1f, parent, true);
        Object.DestroyImmediate(go);
        var root = new GameObject("BurningWreck").transform;
        root.SetParent(parent, false);
        Vector3 c = G(x, z) + Vector3.up * 1.1f;
        var fx = new List<ParticleSystem>();
        var cat = EnvCatalog.I;
        var p1 = PackFire(root, c - Vector3.up * 0.2f, cat != null ? cat.fireMedium : null, 1f);
        if (p1 != null) fx.AddRange(p1); else fx.Add(Flames(root, c, 1.5f));
        Vector3 c2 = c + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, -0.2f, 1.2f);
        var p2 = PackFire(root, new Vector3(c2.x, Ground(c2.x, c2.z) + 0.05f, c2.z), FirePool(false, true), 0.8f);
        if (p2 != null) fx.AddRange(p2); else fx.Add(Flames(root, c2, 1.1f));
        fx.Add(Smoke(root, c + Vector3.up * 1.5f, 2f, 0.12f));
        AddLight(root, "FireLight", c + Vector3.up * 1.2f, LightType.Point, FireColor, 10f, 18f, MapLight.Kind.Fire, null, 0f, null, fx.ToArray());
    }

    // ================================================================== water
    static Material WaterMat(string name, Texture2D nor, Color shallow, Color deep, float clarity, float waveH, float waveL, float normStr, float tile, float foam)
    {
        var m = SaveMat(name, Shader.Find("NoMansLand/Water"));
        m.SetColor("_ShallowColor", shallow); m.SetColor("_DeepColor", deep);
        m.SetFloat("_Clarity", clarity); m.SetTexture("_NormalMap", nor);
        m.SetFloat("_NormalStrength", normStr); m.SetFloat("_NormalTiling", tile);
        m.SetFloat("_WaveHeight", waveH); m.SetFloat("_WaveLength", waveL);
        m.SetFloat("_FoamDepth", foam);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material m)
    {
        string p = MeshDir + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(p) != null) AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(mesh, p);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    static void BuildWater()
    {
        var g = Group("Water");
        var nor = WaterNormal();
        // the store water (Simple Water Shader URP, made by Env/Prepare Env Assets) if it renders here, else our own water
        Material packSea = PackWater("M_Water_Sea"), packLake = PackWater("M_Water_Lake"), packCanal = PackWater("M_Water_Canal");
        var sea = packSea != null ? packSea : WaterMat("M_Sea", nor, new Color(0.10f, 0.42f, 0.44f), new Color(0.03f, 0.12f, 0.18f), 5f, 0.26f, 26f, 0.55f, 17f, 1.1f);
        var lake = packLake != null ? packLake : WaterMat("M_Lake", nor, new Color(0.16f, 0.30f, 0.22f), new Color(0.03f, 0.09f, 0.07f), 1.4f, 0.02f, 6f, 0.45f, 6f, 0.35f);
        float su = packSea != null ? WaterUV : 1f, lu = packLake != null ? WaterUV : 1f;

        // sea: a fine grid around the island (waves need vertices) + a coarse skirt out to the horizon
        const float half = 360f, cell = 3.6f;
        int n = Mathf.RoundToInt(half * 2f / cell);
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int iz = 0; iz <= n; iz++)
            for (int ix = 0; ix <= n; ix++)
            {
                float x = -half + ix * cell, z = -half + iz * cell;
                v.Add(new Vector3(x, 0f, z)); uv.Add(new Vector2(x, z) * su);
            }
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                int a = iz * (n + 1) + ix;
                float cx = -half + (ix + 0.5f) * cell, cz = -half + (iz + 0.5f) * cell;
                if (IslandD(cx, cz) < 0.75f && !InHarbour(cx, cz)) continue;   // nothing to see under the island
                tri.Add(a); tri.Add(a + n + 1); tri.Add(a + 1);
                tri.Add(a + 1); tri.Add(a + n + 1); tri.Add(a + n + 2);
            }
        var mesh = new Mesh { name = "sea", indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        var nrm = new Vector3[v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
        mesh.normals = nrm;
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        var bnd = mesh.bounds; bnd.Expand(new Vector3(0f, 2f, 0f)); mesh.bounds = bnd;
        MeshObject("sea", g, mesh, sea);

        const float far = 5000f;
        var sk = new Mesh { name = "sea_skirt" };
        sk.vertices = new[]
        {
            new Vector3(-half, 0f, -half), new Vector3(half, 0f, -half), new Vector3(half, 0f, half), new Vector3(-half, 0f, half),
            new Vector3(-far, 0f, -far), new Vector3(far, 0f, -far), new Vector3(far, 0f, far), new Vector3(-far, 0f, far),
        };
        sk.uv = new[] { new Vector2(-half, -half) * su, new Vector2(half, -half) * su, new Vector2(half, half) * su, new Vector2(-half, half) * su,
                        new Vector2(-far, -far) * su, new Vector2(far, -far) * su, new Vector2(far, far) * su, new Vector2(-far, far) * su };
        sk.triangles = new[] { 0, 1, 4, 1, 5, 4, 1, 2, 5, 2, 6, 5, 2, 3, 6, 3, 7, 6, 3, 0, 7, 0, 4, 7 };
        sk.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        sk.RecalculateTangents();
        MeshObject("sea_skirt", g, sk, sea);

        // lake and pond discs
        foreach (var p in Ponds)
        {
            const int seg = 64;
            var pv = new List<Vector3> { new Vector3(p.C.x, p.Level, p.C.y) };
            var pu = new List<Vector2> { p.C * lu };
            var pt = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f, r = PondShape(p, a) * 1.12f;
                var w = new Vector3(p.C.x + Mathf.Cos(a) * r, p.Level, p.C.y + Mathf.Sin(a) * r);
                pv.Add(w); pu.Add(new Vector2(w.x, w.z) * lu);
                if (i > 0) { pt.Add(0); pt.Add(i + 1); pt.Add(i); }
            }
            var pm = new Mesh { name = "pond_" + p.Name };
            pm.SetVertices(pv); pm.SetUVs(0, pu); pm.SetTriangles(pt, 0);
            var pn = new Vector3[pv.Count]; for (int i = 0; i < pn.Length; i++) pn[i] = Vector3.up;
            pm.normals = pn; pm.RecalculateBounds(); pm.RecalculateTangents();
            var pgo = MeshObject("water_" + p.Name, g, pm, lake);
            var wb = pgo.AddComponent<WaterBody>();
            wb.kind = WaterBody.Kind.Pond; wb.center = p.C; wb.radius = p.R * 1.12f; wb.level = p.Level;
        }
        CanalWater(g, packCanal != null ? packCanal : lake, packCanal != null ? WaterUV : lu);

        // one realtime probe over the whole island: re-rendered by TimeOfDayApplier when the sky changes
        var pr = new GameObject("ReflectionProbe_Island");
        pr.transform.SetParent(g, false);
        pr.transform.position = new Vector3(0f, 14f, 0f);
        var probe = pr.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.size = new Vector3(TerrainSize + 200f, 160f, TerrainSize + 200f);
        probe.resolution = 128;
        probe.hdr = true;
        probe.farClipPlane = 900f;
        probe.boxProjection = false;
        probe.cullingMask = ~(1 << 2);
    }

    // ================================================================== zip lines
    static void PoleFrame(MeshKit k, Vector3 cable, Vector3 along, float groundY)
    {
        Material wood = M("RoughWood");
        along.y = 0f; along.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, along);
        float top = cable.y + 0.35f;
        foreach (float s in new[] { -1.1f, 1.1f })
        {
            Vector3 b = new Vector3(cable.x, groundY - 0.6f, cable.z) + side * s;
            k.Cylinder(b, new Vector3(b.x, top, b.z), 0.16f, 0.13f, 8, wood);
            Vector3 brace = b - along * 2.2f; brace.y = Ground(brace.x, brace.z) - 0.3f;
            k.Cylinder(brace, new Vector3(b.x, cable.y - 0.6f, b.z), 0.08f, 0.08f, 6, wood);
        }
        k.Box(cable + Vector3.up * 0.12f, new Vector3(2.5f, 0.18f, 0.2f), Quaternion.LookRotation(along), wood);
        // stand-on platform + ramp when the cable is out of reach from the ground
        float ph = cable.y - groundY - 2.95f;
        if (ph > 0.3f)
        {
            Vector3 pc = new Vector3(cable.x, groundY + ph, cable.z) - along * 0.4f;
            k.Box(pc - Vector3.up * 0.08f, new Vector3(2.6f, 0.16f, 2.2f), Quaternion.LookRotation(along), M("WoodPlanks"));
            foreach (float s in new[] { -1f, 1f })
                foreach (float a in new[] { -0.9f, 0.9f })
                {
                    Vector3 lp = pc + side * s * 1.15f + along * a;
                    k.Box(new Vector3(lp.x, (groundY - 0.5f + pc.y) * 0.5f, lp.z), new Vector3(0.14f, pc.y - groundY + 0.5f, 0.14f), wood);
                }
            float rl = ph / Mathf.Tan(28f * Mathf.Deg2Rad);
            Vector3 hi = pc - along * 1.1f, lo = hi - along * rl; lo.y = Ground(lo.x, lo.z);
            Vector3 d = hi - lo;
            k.Box((hi + lo) * 0.5f - Vector3.up * 0.07f, new Vector3(1.3f, 0.14f, d.magnitude), Quaternion.LookRotation(d.normalized), M("WoodPlanks"));
        }
    }

    // highest collider surface under a point (terrain, roofs, containers ...), ignoring layer 2
    static float TopSurface(float x, float z)
    {
        if (Physics.SphereCast(new Vector3(x, 300f, z), 0.45f, Vector3.down, out var hit, 400f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return Ground(x, z);
    }

    static void BuildZipLines()
    {
        var g = Group("ZipLines");
        Physics.SyncTransforms();
        foreach (var z in Zips)
        {
            float gA = Ground(z.A.x, z.A.y), gB = Ground(z.B.x, z.B.y);
            bool tower = z.TowerA > 0f;
            Vector3 A = new Vector3(z.A.x, gA + (tower ? z.TowerA + 3.1f : 3f), z.A.y);
            float skipA = tower ? 4.6f / Mathf.Max(1f, Vector2.Distance(z.A, z.B)) : 0.06f;   // the tower itself is not an obstacle
            Vector3 B = new Vector3(z.B.x, gB + 2.6f, z.B.y);

            // lift the ends until the rider (feet = cable - HangDrop) clears everything below the cable
            for (int it = 0; it < 12; it++)
            {
                float worst = 0f, wt = 0f;
                for (float t = skipA; t < 0.95f; t += 0.015f)
                {
                    Vector3 p = Vector3.Lerp(A, B, t);
                    float need = TopSurface(p.x, p.z) + 0.35f - (p.y - ZipLine.HangDrop);
                    if (need > worst) { worst = need; wt = t; }
                }
                if (worst <= 0.01f) break;
                if (tower) B.y += worst / Mathf.Max(0.2f, wt) + 0.05f;
                else { A.y += worst + 0.05f; B.y += worst + 0.05f; }
            }
            if (B.y > A.y - 1f) Debug.LogWarning($"[MansLand] {z.Name}: not downhill enough (A {A.y:0.0} / B {B.y:0.0}).");
            if (B.y - gB > 7f) Debug.LogWarning($"[MansLand] {z.Name}: end pole is {B.y - gB:0.0} m tall.");

            var root = new GameObject(z.Name).transform;
            root.SetParent(g, false);
            var kp = new MeshKit();
            Vector3 dir = B - A;
            if (!tower) PoleFrame(kp, A, dir, gA);
            PoleFrame(kp, B, -dir, gB);
            Bk(kp, z.Name + "_poles", root);
            var kc = new MeshKit();
            // slight sag drawn as 8 segments (the ride itself follows the straight line, the sag is only ~10 cm)
            Vector3 prev = A;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                Vector3 p = Vector3.Lerp(A, B, t) - Vector3.up * (0.4f * t * (1f - t));
                kc.Beam(prev, p, 0.04f, 0.04f, M("Cont_Frame"));
                prev = p;
            }
            Bk(kc, z.Name + "_cable", root, false, ShadowCastingMode.Off);
            var zl = root.gameObject.AddComponent<ZipLine>();
            zl.A = A; zl.B = B;
        }
    }

    // ================================================================== time-of-day volumes
    static Volume TodVolume(Transform parent, string name, float weight, float exposure, float contrast, float saturation,
                            float temp, float tint, Color filter, float bloomI, float bloomT, float vignette)
    {
        string pp = DataDir + "/MansLand_PostFX_" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(pp) != null) AssetDatabase.DeleteAsset(pp);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, pp);
        var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
        var ca = profile.Add<ColorAdjustments>(true);
        ca.postExposure.Override(exposure); ca.contrast.Override(contrast); ca.saturation.Override(saturation); ca.colorFilter.Override(filter);
        var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(temp); wb.tint.Override(tint);
        var bl = profile.Add<Bloom>(true); bl.intensity.Override(bloomI); bl.threshold.Override(bloomT); bl.scatter.Override(0.68f); bl.highQualityFiltering.Override(true);
        var vg = profile.Add<Vignette>(true); vg.intensity.Override(vignette); vg.smoothness.Override(0.45f);
        foreach (var c in profile.components) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, profile); }
        EditorUtility.SetDirty(profile);

        var go = new GameObject("Volume_" + name);
        go.transform.SetParent(parent, false);
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.weight = weight;
        vol.sharedProfile = profile;
        return vol;
    }
}
