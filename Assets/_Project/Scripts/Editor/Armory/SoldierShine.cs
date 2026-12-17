using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Armory builder, soldiers you can see: every SOL_* material gets the NoMansLand/Soldier shader with values that fit
// that soldier (shiny gear, his own lights glow, bare skin looks like skin). The colours stay the original ones.
// Tactical and Vanguard get their original skins back: Art/Soldiers/Textures holds them, baked onto the game model.
public static class SoldierShine
{
    public const string Tex = "Assets/_Project/Art/Soldiers/Textures/";
    const string ShaderName = "NoMansLand/Soldier";

    class Look
    {
        public string mat;
        public float gloss = 0.1f, fill = 1.5f, rim = 1.3f, glint = 0.8f, skin = 0f, ao = 0.8f, bump = 1f;
        public bool twoSided;
        public Color glow = Color.black;
    }

    static readonly Color Lamps = new Color(1f, 1f, 1f) * 2.2f;     // the suit lights have their colour in the texture

    // one line for every material of the six soldiers
    static readonly Look[] Looks =
    {
        new Look { mat = "SOL_Tactical", fill = 2.2f, twoSided = true },
        new Look { mat = "SOL_Vanguard", rim = 0.9f, fill = 0.75f, gloss = 0f, twoSided = true, glow = new Color(1f, 0.22f, 0.05f) * 2.2f },
        new Look { mat = "SOL_Mark_Boots_2", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_Mark_Eye", rim = 1.5f, fill = 0.9f, gloss = 0.6f },
        new Look { mat = "SOL_Mark_Glasses", gloss = 0f, glint = 1.4f },
        new Look { mat = "SOL_Mark_Gloves_1", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_Mark_Head", rim = 1.5f, fill = 0.9f, gloss = 0f, skin = 1f },
        new Look { mat = "SOL_Mark_Helmet1", rim = 1.5f, fill = 0.9f, gloss = 0.2f },
        new Look { mat = "SOL_Mark_Kitel_1", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_Mark_Pants_1", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_Mark_Plate_1", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_Mark_Pouches_1", rim = 1.5f, fill = 0.9f },
        new Look { mat = "SOL_H5_06_Female_Techsuit_Thighs" },
        new Look { mat = "SOL_H5_06_Hellcat_Helmet", gloss = 0f, glow = Lamps },
        new Look { mat = "SOL_H5_06_Soldier_Body", gloss = 0f, glow = Lamps },
        new Look { mat = "SOL_H5_07_Hellcat_Helmet", gloss = 0f, glow = Lamps },
        new Look { mat = "SOL_H5_07_Male_Techsuit_Thighs" },
        new Look { mat = "SOL_H5_07_Soldier_Body", gloss = 0f, glow = Lamps },
        new Look { mat = "SOL_Echo_Helmet", rim = 1.6f, fill = 2.2f, skin = 1f },
        new Look { mat = "SOL_Echo_Outfit", rim = 1.6f, fill = 2.2f },
    };

    static Texture2D T(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + file);

    static void Import(string file, bool normal, bool srgb, int max)
    {
        var ti = AssetImporter.GetAtPath(Tex + file) as TextureImporter;
        if (ti == null) { Debug.LogError("[Armory] soldier texture missing: " + file); return; }
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == max && ti.textureCompression == TextureImporterCompression.CompressedHQ) return;
        ti.textureType = type; ti.sRGBTexture = srgb; ti.maxTextureSize = max; ti.mipmapEnabled = true; ti.anisoLevel = 4;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
    }

    /// <summary>URP Lit material of a soldier whose skin was baked in Blender (Tactical, Vanguard).</summary>
    public static Material Baked(string id)
    {
        Import(id + "_Color.jpg", false, true, 4096); Import(id + "_Normal.png", true, false, 2048);
        Import(id + "_Metal.png", false, false, 2048); Import(id + "_Rough.png", false, false, 2048); Import(id + "_AO.png", false, false, 2048);
        // the old metal / smoothness map belongs to the old texture layout: make it again when the bake is newer
        string ms = ArmoryMat.TexDir + "/SOL_" + id + "_MS.png";
        if (File.Exists(ms) && File.GetLastWriteTimeUtc(ms) < File.GetLastWriteTimeUtc(Tex + id + "_Rough.png")) AssetDatabase.DeleteAsset(ms);
        Texture2D glow = null;
        if (File.Exists(Tex + id + "_Glow.png")) { Import(id + "_Glow.png", false, false, 1024); glow = T(id + "_Glow.png"); }
        return ArmoryMat.Lit("SOL_" + id, T(id + "_Color.jpg"), T(id + "_Normal.png"), T(id + "_Metal.png"), T(id + "_Rough.png"), T(id + "_AO.png"), glow);
    }

    [MenuItem("Tools/NoMansLand/Armory/Soldier Shine")]
    public static void Apply()
    {
        Baked("Tactical"); Baked("Vanguard");
        var shader = Shader.Find(ShaderName);
        if (shader == null) { Debug.LogError("[Armory] shader missing: " + ShaderName); return; }
        int n = 0;
        foreach (var l in Looks)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ArmoryMat.MatDir + "/" + l.mat + ".mat");
            if (m == null) { Debug.LogError("[Armory] soldier material missing: " + l.mat); continue; }
            Dress(m, shader, l); n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] soldier shine on {n} materials");
    }

    static void Dress(Material m, Shader shader, Look l)
    {
        var keys = m.shaderKeywords.Where(k => k == "_NORMALMAP" || k == "_METALLICSPECGLOSSMAP" || k == "_OCCLUSIONMAP" || k == "_EMISSION").ToArray();
        m.shader = shader;
        m.shaderKeywords = keys;
        m.renderQueue = -1;
        m.SetFloat("_Gloss", l.gloss); m.SetFloat("_Fill", l.fill);
        m.SetFloat("_Rim", l.rim); m.SetFloat("_Glint", l.glint); m.SetFloat("_Skin", l.skin); m.SetFloat("_ClearAir", 0.5f);
        m.SetFloat("_OcclusionStrength", l.ao); m.SetFloat("_BumpScale", l.bump); m.SetFloat("_Cull", l.twoSided ? 0f : 2f);
        m.SetColor("_ShineColor", Color.white);
        if (m.IsKeywordEnabled("_EMISSION")) m.SetColor("_EmissionColor", l.glow);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
    }
}
