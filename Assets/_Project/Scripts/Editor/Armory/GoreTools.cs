using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Wet-blood decal sheet for Gore: 4 pool shapes (bottom row) and 4 splat shapes with droplets and streaks (top row).
// The alpha is the blood's depth (0.5 at the edge, 1 in the deepest part, below 0.5 outside), so the material's
// cut-off can make a pool spread from its middle and later dry from its edges. Saved as a texture and a URP Lit
// alpha-clip material (glossy, it is wet) and put on the weapon catalog, so builds include it.
public static class GoreTools
{
    const string TexPath = "Assets/_Project/Data/T_BloodDecals.png", MatPath = "Assets/_Project/Data/M_BloodDecal.mat";
    const int Cell = 256, Cols = 4, Rows = 2;

    class Blob
    {
        public float cx, cy, r, depth = 1f, stretch = 1f, ang;
        public float[] amp, freq, phase;
        // 1 x depth in the middle, 0 at the (wavy) edge, below 0 outside
        public float Depth(float u, float v)
        {
            float dx = u - cx, dy = v - cy, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
            float a = (dx * ca + dy * sa) / stretch, b = -dx * sa + dy * ca;
            float rr = Mathf.Sqrt(a * a + b * b), th = Mathf.Atan2(b, a), R = r;
            if (amp != null) { float k = 1f; for (int i = 0; i < amp.Length; i++) k += amp[i] * Mathf.Sin(freq[i] * th + phase[i]); R *= k; }
            return (R - rr) / R * depth;
        }
    }

    [MenuItem("Tools/NoMansLand/Look/Make Blood Decals")]
    public static void Make()
    {
        int W = Cell * Cols, H = Cell * Rows;
        var px = new Color32[W * H];
        var preview = new Color32[W * H];
        var rng = new System.Random(1911);
        for (int i = 0; i < Cols * Rows; i++)
        {
            bool pool = i < Cols;
            var shapes = pool ? PoolShapes(rng) : SplatShapes(rng);
            int ox = (i % Cols) * Cell, oy = (i / Cols) * Cell;
            float seed = i * 13.7f;
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    float u = (x + 0.5f) / Cell, v = (y + 0.5f) / Cell, d = -1f;
                    foreach (var s in shapes) d = Mathf.Max(d, s.Depth(u, v));
                    float n = Mathf.PerlinNoise(u * 11f + seed, v * 11f) * 0.16f - 0.08f + Mathf.PerlinNoise(u * 37f, v * 37f + seed) * 0.08f - 0.04f;
                    var c = Shade(d, pool, n);
                    px[(oy + y) * W + ox + x] = c;
                    bool on = c.a >= 128;
                    preview[(oy + y) * W + ox + x] = on ? new Color32(c.r, c.g, c.b, 255) : new Color32(120, 118, 110, 255);
                }
        }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.SetPixels32(px); tex.Apply();
        System.IO.File.WriteAllBytes(TexPath, tex.EncodeToPNG());
        tex.SetPixels32(preview); tex.Apply();
        System.IO.File.WriteAllBytes("Library/MansLandCmd/blood_decals.png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(TexPath, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(TexPath);
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = true;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.mipmapEnabled = true;
        ti.mipMapsPreserveCoverage = true;
        ti.alphaTestReferenceValue = 0.5f;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 4;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
        var t2 = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);

        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) { Debug.LogError("[Gore] URP Lit shader missing"); return; }
        var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, MatPath); }
        m.shader = sh;
        m.SetTexture("_BaseMap", t2); m.mainTexture = t2;
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 0f);
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", 0.8f);                  // wet
        m.SetFloat("_SmoothnessTextureChannel", 0f);
        m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        m.SetFloat("_ReceiveShadows", 1f);
        m.SetFloat("_Cull", (float)CullMode.Back);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = (int)RenderQueue.AlphaTest;
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);

        var cat = ArmoryBuild.Catalog();
        cat.bloodDecal = m; EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log("[Gore] blood decals ready: " + TexPath + " + " + MatPath);
    }

    static float F(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    static float[] Rand(System.Random r, int n, float a, float b) { var x = new float[n]; for (int i = 0; i < n; i++) x[i] = F(r, a, b); return x; }

    // one wide pool with a wavy edge and a few lobes running out of it
    static List<Blob> PoolShapes(System.Random r)
    {
        var l = new List<Blob>();
        float cx = 0.5f + F(r, -0.03f, 0.03f), cy = 0.5f + F(r, -0.03f, 0.03f);
        l.Add(new Blob { cx = cx, cy = cy, r = F(r, 0.27f, 0.31f), stretch = F(r, 1f, 1.15f), ang = F(r, 0f, 6.28f),
                         amp = new[] { F(r, 0.06f, 0.12f), F(r, 0.05f, 0.09f), F(r, 0.03f, 0.05f), F(r, 0.015f, 0.03f) },
                         freq = new[] { 2f, 3f, 5f, 8f }, phase = Rand(r, 4, 0f, 6.28f) });
        int lobes = r.Next(2, 5);
        for (int k = 0; k < lobes; k++)
        {
            float a = F(r, 0f, 6.28f), dist = F(r, 0.2f, 0.27f), rad = F(r, 0.07f, 0.11f);
            l.Add(new Blob { cx = cx + Mathf.Cos(a) * dist, cy = cy + Mathf.Sin(a) * dist, r = rad, depth = 0.38f,
                             amp = new[] { 0.1f }, freq = new[] { 3f }, phase = new[] { F(r, 0f, 6.28f) } });
        }
        return l;
    }

    // a splash: a smaller wavy blob, droplets thrown mostly one way, a few streaks
    static List<Blob> SplatShapes(System.Random r)
    {
        var l = new List<Blob>();
        l.Add(new Blob { cx = 0.5f, cy = 0.5f, r = F(r, 0.12f, 0.16f), stretch = F(r, 1f, 1.3f), ang = F(r, 0f, 6.28f),
                         amp = new[] { F(r, 0.1f, 0.18f), F(r, 0.06f, 0.1f), F(r, 0.04f, 0.07f) },
                         freq = new[] { 3f, 5f, 9f }, phase = Rand(r, 3, 0f, 6.28f) });
        float main = F(r, 0f, 6.28f);
        int drops = r.Next(14, 24);
        for (int k = 0; k < drops; k++)
        {
            float a = main + F(r, -1.3f, 1.3f) * (k % 4 == 0 ? 2.4f : 1f), dist = F(r, 0.16f, 0.36f);
            float rad = Mathf.Lerp(0.034f, 0.01f, (dist - 0.16f) / 0.2f) * F(r, 0.7f, 1.2f), st = F(r, 1f, 2f);
            l.Add(new Blob { cx = 0.5f + Mathf.Cos(a) * dist, cy = 0.5f + Mathf.Sin(a) * dist, r = rad, stretch = st, ang = a, depth = F(r, 0.55f, 0.8f) });
        }
        int streaks = r.Next(2, 4);
        for (int k = 0; k < streaks; k++)
        {
            float a = main + F(r, -0.7f, 0.7f), dist = F(r, 0.17f, 0.24f);
            l.Add(new Blob { cx = 0.5f + Mathf.Cos(a) * dist, cy = 0.5f + Mathf.Sin(a) * dist, r = F(r, 0.018f, 0.028f), stretch = F(r, 3f, 4.2f), ang = a, depth = 0.7f });
        }
        return l;
    }

    // dark red, darker where the blood is deep; alpha = depth (0.5 at the edge)
    static Color32 Shade(float d, bool pool, float noise)
    {
        float a = d > 0f ? 0.5f + 0.5f * Mathf.Pow(Mathf.Clamp01(d), 0.55f) : 0.5f * Mathf.Clamp01(1f + d * 14f);
        float t = Mathf.Clamp01(d * 1.6f);
        Color thin = pool ? new Color(0.40f, 0.03f, 0.025f) : new Color(0.47f, 0.04f, 0.03f);
        Color deep = pool ? new Color(0.16f, 0.008f, 0.008f) : new Color(0.24f, 0.012f, 0.01f);
        Color c = Color.Lerp(thin, deep, t) * (1f + noise);
        return new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), (byte)(Mathf.Clamp01(a) * 255f));
    }
}
