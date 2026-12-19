using UnityEditor;
using UnityEngine;

// UI pictures keep their full size at every graphics level. The Textures setting (SettingsApply: global mipmap limit)
// drops the top mip levels of every texture to save memory, which made the menu backgrounds, map and HUD icons blurry
// on LOW. These are screen pictures, not game things, so they ignore that limit:
//   Resources/MenuArt, Resources/HudIcons, Resources/MapTop, Resources/EnemyDot, _Project/UI (gun / grenade icons),
//   the Stylized FPS UI pack, and every sprite of the project.
// Resources/HudIcons also import as sprites (button icons cut from the HUD sheets).
// "Tools > NoMansLand > UI > Keep UI Pictures Full Size" applies it to the pictures already imported.
public class UiTextureImport : AssetPostprocessor
{
    static readonly string[] Folders =
    {
        "Assets/_Project/Resources/MenuArt/", "Assets/_Project/Resources/HudIcons/", "Assets/_Project/Resources/MapTop.",
        "Assets/_Project/Resources/EnemyDot.", "Assets/_Project/UI/", "Assets/ThirdParty/StoreUsed/StylizedFPSUI_Lite/",
    };

    static bool IsUi(string path, TextureImporter ti)
    {
        foreach (var f in Folders) if (path.StartsWith(f)) return true;
        return ti.textureType == TextureImporterType.Sprite && path.StartsWith("Assets/_Project/");
    }

    void OnPreprocessTexture()
    {
        var ti = (TextureImporter)assetImporter;
        if (!IsUi(assetPath, ti)) return;
        ti.ignoreMipmapLimit = true;
        if (assetPath.StartsWith("Assets/_Project/Resources/HudIcons/"))
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;                      // drawn smaller than the 256 px picture: mips keep the edges smooth
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
        if (Menu(assetPath)) Sharp(ti);
    }

    // full-screen menu pictures: their own size (no squeeze to a power of two), one level, high-quality compression
    static bool Menu(string p) => p.StartsWith("Assets/_Project/Resources/MenuArt/");
    static bool IsSharp(TextureImporter ti) => ti.npotScale == TextureImporterNPOTScale.None && !ti.mipmapEnabled
        && ti.textureCompression == TextureImporterCompression.CompressedHQ && ti.maxTextureSize >= 2048;
    static void Sharp(TextureImporter ti)
    {
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.mipmapEnabled = false;
        ti.filterMode = FilterMode.Bilinear;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        if (ti.maxTextureSize < 2048) ti.maxTextureSize = 2048;
    }

    [MenuItem("Tools/NoMansLand/UI/Keep UI Pictures Full Size")]
    public static void Apply()
    {
        int n = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project", "Assets/ThirdParty/StoreUsed/StylizedFPSUI_Lite" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(p) is TextureImporter ti) || !IsUi(p, ti)) continue;
                bool hud = p.StartsWith("Assets/_Project/Resources/HudIcons/");
                if (ti.ignoreMipmapLimit && (!hud || ti.textureType == TextureImporterType.Sprite) && (!Menu(p) || IsSharp(ti))) continue;
                if (Menu(p)) Sharp(ti);
                ti.ignoreMipmapLimit = true;
                ti.SaveAndReimport();
                n++;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }
        Debug.Log("[UiTextureImport] full size at every graphics level: " + n + " pictures updated");
    }

    /// <summary>Proof for the report: every UI picture ignores the Textures limit, and at the lowest level (limit 3 =
    /// 1/8 size for game textures) the menu pictures still load at their full size; the Android format is listed.</summary>
    [MenuItem("Tools/NoMansLand/UI/Check UI Pictures Sharp")]
    public static void Check()
    {
        int all = 0, bad = 0, before = QualitySettings.globalTextureMipmapLimit;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project", "Assets/ThirdParty/StoreUsed/StylizedFPSUI_Lite" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(p) is TextureImporter ti) || !IsUi(p, ti)) continue;
            all++;
            if (!ti.ignoreMipmapLimit) { bad++; Debug.Log("[UiTest] NOT full size at low graphics: " + p); }
        }
        QualitySettings.globalTextureMipmapLimit = 3;
        try
        {
            foreach (var r in new[] { "MenuArt/BootBackground", "MenuArt/BootBackgroundClean", "MenuArt/NoticeBackground", "MenuArt/MenuStill", "HudIcons/fire", "MapTop" })
            {
                var t = Resources.Load<Texture2D>(r); if (t == null) continue;
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
                var an = ti.GetPlatformTextureSettings("Android");
                var fmt = an.overridden ? an.format : ti.GetAutomaticFormat("Android");
                var src = new Texture2D(2, 2); src.LoadImage(System.IO.File.ReadAllBytes(AssetDatabase.GetAssetPath(t)));
                bool sharp = t.activeMipmapLimit == 0 && (!r.StartsWith("MenuArt") || (t.width == src.width && t.height == src.height));
                Object.DestroyImmediate(src);
                if (!sharp) bad++;
                Debug.Log($"[UiTest] picture {r}: {t.width}x{t.height}, mips {t.mipmapCount}, at the lowest Textures level shown at mip {t.activeMipmapLimit} ({(sharp ? "full size" : "SMALLER")}), " +
                          $"Android {fmt} ({ti.textureCompression}), PC {t.format}");
            }
        }
        finally { QualitySettings.globalTextureMipmapLimit = before; }
        Debug.Log($"[UiTest] ui pictures: {all} checked, {bad} problems");
        Debug.Log("[UiTest] end uisharp, errors=" + bad);
    }
}
