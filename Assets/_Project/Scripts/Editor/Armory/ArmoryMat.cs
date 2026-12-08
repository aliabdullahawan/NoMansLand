using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Armory builder: URP Lit materials from loose PBR textures, and Built-in "Standard" -> URP conversion
// for the weapon packs.
public static class ArmoryMat
{
    public const string MatDir = ArmorySoldiers.Out + "/Materials";
    public const string TexDir = ArmorySoldiers.Out + "/Textures";

    public static Texture2D FindTex(string folder, string contains)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return null;
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileName(p).IndexOf(contains, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        return null;
    }

    static void SetImport(Texture2D t, bool normal, bool srgb)
    {
        if (t == null) return;
        var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
        if (ti == null) return;
        bool dirty = false;
        if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
        if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
        if (dirty) ti.SaveAndReimport();
    }

    // Pixels of any texture (readable or not), resampled, read back through the GPU (linear).
    static Color[] Pixels(Texture src, int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = t.GetPixels();
        Object.DestroyImmediate(t);
        return px;
    }

    // URP metallic map: R = metal, A = smoothness (1 - roughness).
    static Texture2D MetalSmooth(string name, Texture2D metal, Texture2D rough, bool roughIsGloss = false)
    {
        string p = TexDir + "/" + name + "_MS.png";
        var have = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        if (have != null) return have;
        Directory.CreateDirectory(TexDir);
        var any = metal != null ? metal : rough;
        int w = Mathf.Min(2048, any.width), h = Mathf.Min(2048, any.height);
        var m = metal != null ? Pixels(metal, w, h) : null;
        var r = rough != null ? Pixels(rough, w, h) : null;
        var outT = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        var px = new Color[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            float mv = m != null ? m[i].r : 0f;
            float sv = r != null ? (roughIsGloss ? r[i].r : 1f - r[i].r) : 0.4f;
            px[i] = new Color(mv, mv, mv, sv);
        }
        outT.SetPixels(px); outT.Apply();
        File.WriteAllBytes(p, outT.EncodeToPNG());
        Object.DestroyImmediate(outT);
        AssetDatabase.ImportAsset(p);
        var ti = (TextureImporter)AssetImporter.GetAtPath(p);
        ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.mipmapEnabled = true;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    public static Material Lit(string name, Texture2D baseMap, Texture2D normal, Texture2D metal, Texture2D rough, Texture2D ao, Texture2D emission,
                               Color? color = null, float smooth = 0.5f, bool roughIsGloss = false)
    {
        Directory.CreateDirectory(MatDir);
        string p = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, p); }
        m.shader = lit;
        m.shaderKeywords = new string[0];
        SetImport(normal, true, false); SetImport(metal, false, false); SetImport(rough, false, false); SetImport(ao, false, false);
        m.SetTexture("_BaseMap", baseMap);
        m.SetColor("_BaseColor", color ?? Color.white);
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        if (metal != null || rough != null)
        {
            m.SetTexture("_MetallicGlossMap", MetalSmooth(name, metal, rough, roughIsGloss));
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
        }
        else { m.SetTexture("_MetallicGlossMap", null); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth); }
        if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.EnableKeyword("_OCCLUSIONMAP"); }
        if (emission != null)
        {
            m.SetTexture("_EmissionMap", emission); m.SetColor("_EmissionColor", Color.white); m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // glTF metallicRoughness texture: B = metal, G = roughness
    public static Material LitGltf(string name, Texture2D baseMap, Texture2D mr, Texture2D normal)
    {
        var m = Lit(name, baseMap, normal, null, null, null, null);
        if (mr == null) return m;
        SetImport(mr, false, false);
        string p = TexDir + "/" + name + "_MS.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(p) == null)
        {
            Directory.CreateDirectory(TexDir);
            int w = Mathf.Min(2048, mr.width), h = Mathf.Min(2048, mr.height);
            var src = Pixels(mr, w, h);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(src[i].b, src[i].b, src[i].b, 1f - src[i].g);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(p, t.EncodeToPNG()); Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p); ti.sRGBTexture = false; ti.SaveAndReimport();
        }
        m.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(p));
        m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    public static void MakeTransparent(Material m, float alpha)
    {
        var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
        c.a = alpha;
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent; m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_Smoothness", 0.95f);
        EditorUtility.SetDirty(m);
    }

    // ------------------------------------------------------------------ Built-in Standard -> URP Lit (weapon packs)
    public static int ConvertStandard(string[] folders)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        int n = 0;
        foreach (var g in AssetDatabase.FindAssets("t:Material", folders.Where(AssetDatabase.IsValidFolder).ToArray()))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null || m.shader == null) continue;
            string sn = m.shader.name;
            if (sn != "Standard" && sn != "Standard (Specular setup)" && !sn.StartsWith("Legacy Shaders/") && sn != "Hidden/InternalErrorShader") continue;
            var so = new SerializedObject(m);
            Texture baseMap = STex(so, "_MainTex");
            Color col = SColor(so, "_Color") ?? Color.white;
            Texture nrm = STex(so, "_BumpMap");
            Texture mg = STex(so, "_MetallicGlossMap");
            float metal = SFloat(so, "_Metallic") ?? 0f;
            float smooth = SFloat(so, "_Glossiness") ?? 0.4f;
            Texture occ = STex(so, "_OcclusionMap");
            Texture emisMap = STex(so, "_EmissionMap");
            Color emis = SColor(so, "_EmissionColor") ?? Color.black;
            bool emissive = emis.maxColorComponent > 0.01f && System.Array.IndexOf(m.shaderKeywords, "_EMISSION") >= 0;
            float mode = SFloat(so, "_Mode") ?? 0f;
            bool lens = m.name.IndexOf("lens", System.StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("glass", System.StringComparison.OrdinalIgnoreCase) >= 0;

            m.shader = lit;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", col);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            if (mg != null) { m.SetTexture("_MetallicGlossMap", mg); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", smooth); }
            else { m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", Mathf.Clamp(smooth, 0.15f, 0.7f)); }
            if (occ != null) { m.SetTexture("_OcclusionMap", occ); m.EnableKeyword("_OCCLUSIONMAP"); }
            if (emissive)
            {
                m.SetTexture("_EmissionMap", emisMap); m.SetColor("_EmissionColor", emis); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (mode == 1f) { m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", SFloat(so, "_Cutoff") ?? 0.5f); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)RenderQueue.AlphaTest; }
            if (lens || mode >= 2f) MakeTransparent(m, lens ? Mathf.Min(col.a, 0.35f) : col.a);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            n++;
        }
        AssetDatabase.SaveAssets();
        return n;
    }

    static SerializedProperty Saved(SerializedObject so, string arr, string name)
    {
        var a = so.FindProperty("m_SavedProperties." + arr);
        if (a == null) return null;
        for (int i = 0; i < a.arraySize; i++)
        {
            var e = a.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("first").stringValue == name) return e.FindPropertyRelative("second");
        }
        return null;
    }
    static Texture STex(SerializedObject so, string n) => Saved(so, "m_TexEnvs", n)?.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
    static float? SFloat(SerializedObject so, string n) { var p = Saved(so, "m_Floats", n); return p != null ? p.floatValue : (float?)null; }
    static Color? SColor(SerializedObject so, string n) { var p = Saved(so, "m_Colors", n); return p != null ? p.colorValue : (Color?)null; }
}
