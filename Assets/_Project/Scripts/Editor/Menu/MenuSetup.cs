using UnityEditor;
using UnityEngine;

// Import settings for the menu assets: music streamed from disk (small memory, no load hitch), background pictures
// without mip maps, fonts left as dynamic fonts (TextMeshPro builds its atlas at run time).
public static class MenuSetup
{
    [MenuItem("Tools/NoMansLand/UI/Setup Menu Assets")]
    public static void Run()
    {
        int music = 0, pics = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Project/Resources/Music" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) continue;
            var s = imp.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            s.preloadAudioData = false;
            imp.defaultSampleSettings = s;
            imp.loadInBackground = true;
            imp.forceToMono = false;
            imp.SaveAndReimport();
            music++;
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project/Resources/MenuArt" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = false;
            imp.sRGBTexture = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
            pics++;
        }
        Debug.Log("[MenuSetup] music " + music + " streamed, pictures " + pics);
    }
}
