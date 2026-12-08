using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Snow-laden copies of the Terrain Sample pines for the snow pass and the high slopes.
// Same meshes / LODs / wind shader; only the leaf, billboard and bark textures get snow painted in:
//   - snow settles on the TOP edges of every needle clump (pixels whose texel above is empty / transparent),
//   - plus soft noisy clumps across the needles, and a light frosting on the bark.
// Results are cached in Scenes/Man's Land/SnowTrees (delete the folder to regenerate).
public static partial class MansLandBuilder
{
    static readonly Color SnowCol = new Color(0.9f, 0.93f, 0.97f);

    static GameObject SnowTree(string srcPath)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(srcPath);
        if (src == null) return null;
        string dir = DataDir + "/SnowTrees";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(DataDir, "SnowTrees");
        string pp = $"{dir}/{src.name}_Snow.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(pp);
        if (existing != null) return existing;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        var map = new Dictionary<Material, Material>();
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                if (!map.TryGetValue(mats[i], out var sm)) map[mats[i]] = sm = SnowMaterial(mats[i], dir);
                mats[i] = sm;
            }
            r.sharedMaterials = mats;
        }
        inst.name = src.name + "_Snow";
        var pf = PrefabUtility.SaveAsPrefabAsset(inst, pp);
        Object.DestroyImmediate(inst);
        return pf;
    }

    static Material SnowMaterial(Material m, string dir)
    {
        string mp = $"{dir}/{m.name}_Snow.mat";
        var sm = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (sm != null) return sm;
        sm = new Material(m);
        bool bark = m.name.ToLowerInvariant().Contains("bark");
        if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") is Texture2D tex)
        {
            var nt = SnowTexture(tex, dir, bark);
            if (nt != null) sm.SetTexture("_MainTex", nt);
        }
        // no grey multiply / autumn hue shift on the snow
        if (sm.HasProperty("_Color")) sm.SetColor("_Color", bark ? new Color(0.92f, 0.92f, 0.92f) : Color.white);
        if (sm.HasProperty("_HueVariationColor")) { var h = sm.GetColor("_HueVariationColor"); h.a = 0f; sm.SetColor("_HueVariationColor", h); }
        AssetDatabase.CreateAsset(sm, mp);
        return sm;
    }

    static Texture2D SnowTexture(Texture2D tex, string dir, bool bark)
    {
        string srcPath = AssetDatabase.GetAssetPath(tex);
        string op = $"{dir}/{tex.name}_Snow.png";
        var done = AssetDatabase.LoadAssetAtPath<Texture2D>(op);
        if (done != null) return done;

        int n = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(tex.width, tex.height)), 256, 2048);
        var px = MansLandAssets.ReadTexture(srcPath, n, false);
        if (px == null) return null;
        var outPx = new Color[px.Length];
        int reach = Mathf.Max(3, n / 90);              // how far "above" we look for open sky
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y * n + x;
                Color c = px[i];
                float u = x / (float)n, v = y / (float)n;
                float clumps = Mathf.PerlinNoise(u * 22f + 3.1f, v * 22f + 7.7f) * 0.65f + Mathf.PerlinNoise(u * 70f + 1.3f, v * 70f + 4.4f) * 0.35f;
                float snow;
                if (bark)
                {
                    snow = Sm(0.45f, 0.65f, clumps) * 0.7f;
                }
                else
                {
                    // texel above (v grows upwards in the texture): transparent => this is a top edge
                    float above = 1f;
                    for (int k = 1; k <= reach; k++)
                    {
                        int yy = Mathf.Min(n - 1, y + k);
                        above = Mathf.Min(above, px[yy * n + x].a);
                    }
                    float top = (1f - above) * c.a;
                    snow = Mathf.Max(top, Sm(0.36f, 0.56f, clumps) * 0.95f);
                    snow = Mathf.Max(snow, 0.35f);                       // overall frost
                }
                float shade = Mathf.Lerp(0.82f, 1f, c.grayscale * 1.6f);  // keep some of the needle's shading
                Color s = SnowCol * shade;
                outPx[i] = new Color(Mathf.Lerp(c.r, s.r, snow), Mathf.Lerp(c.g, s.g, snow), Mathf.Lerp(c.b, s.b, snow), c.a);
            }

        var t = new Texture2D(n, n, TextureFormat.RGBA32, false, false);
        t.SetPixels(outPx); t.Apply();
        File.WriteAllBytes(op, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(op);
        var src = (TextureImporter)AssetImporter.GetAtPath(srcPath);
        var ti = (TextureImporter)AssetImporter.GetAtPath(op);
        ti.sRGBTexture = true;
        ti.alphaIsTransparency = !bark;
        ti.mipmapEnabled = true;
        ti.wrapMode = src != null ? src.wrapMode : TextureWrapMode.Repeat;
        if (src != null) ti.mipMapsPreserveCoverage = src.mipMapsPreserveCoverage;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(op);
    }

    // 0 .. 1: how snowy the ground is here (same rule the terrain painter uses, without its noise)
    static float Snowiness(float x, float z)
    {
        var zn = Zones(x, z);
        float h = Raw(x, z);
        return Mathf.Max(zn.N * Sm(9f, 15f, h), Sm(30f, 44f, h) * Mathf.Max(Mountain(x, z), zn.N));
    }
}
