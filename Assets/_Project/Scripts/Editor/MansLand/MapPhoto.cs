using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// The map from straight above (no perspective), used by the deploy map. South is up, like the planning picture
// (Data/Blender/Map Data/MAP.png): right on the picture = -x, down = +z.
public static class MapPhoto
{
    public const string Path = "Assets/_Project/Resources/MapTop.png";

    [MenuItem("Tools/NoMansLand/Mans Land/Photograph Map From Above")]
    public static void Shoot()
    {
        const string scenePath = "Assets/_Project/Scenes/Man's Land.unity";
        if (EditorSceneManager.GetActiveScene().path != scenePath) EditorSceneManager.OpenScene(scenePath);
        const int S = 2048;
        var go = new GameObject("MapPhotoCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = BattleMap.PhotoHalf;
        cam.aspect = 1f;
        cam.nearClipPlane = 1f; cam.farClipPlane = 700f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.16f, 0.2f);
        go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        go.transform.SetPositionAndRotation(new Vector3(BattleMap.PhotoCenter.x, 400f, BattleMap.PhotoCenter.y), Quaternion.Euler(90f, 180f, 0f));
        var rt = new RenderTexture(S, S, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        bool fog = RenderSettings.fog;
        float bias = QualitySettings.lodBias;
        RenderSettings.fog = false;
        QualitySettings.lodBias = 50f;
        try { cam.Render(); }
        finally { RenderSettings.fog = fog; QualitySettings.lodBias = bias; }
        var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path, tex.EncodeToPNG());
        cam.targetTexture = null;
        Object.DestroyImmediate(go); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(Path);
        if (AssetImporter.GetAtPath(Path) is TextureImporter ti)
        {
            ti.mipmapEnabled = true; ti.maxTextureSize = 2048; ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None; ti.SaveAndReimport();
        }
        Debug.Log("[MansLand] map photo saved: " + Path);
    }
}
