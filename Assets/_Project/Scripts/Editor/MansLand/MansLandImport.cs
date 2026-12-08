using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Import rules for the "Man's Land" art (Assets/_Project/Art):
//  - textures: normal maps flagged, ARM maps linear, terrain sets 2K, props 1K, foliage alpha kept for cut-out
//  - models (exported from Blender with _LOD0/_LOD1/_LOD2 children): LOD distances, colliders, no shadows on tiny props
public class MansLandImport : AssetPostprocessor
{
    const string Art = "Assets/_Project/Art/";

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Art + "Textures")) return;
        var ti = (TextureImporter)assetImporter;
        string f = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
        bool prop = assetPath.Contains("/Props/");
        bool foliage = assetPath.Contains("/Foliage/");

        if (f.Contains("_nor")) ti.textureType = TextureImporterType.NormalMap;
        else if (f.Contains("_arm")) ti.sRGBTexture = false;
        ti.maxTextureSize = prop || foliage ? 1024 : 2048;
        ti.anisoLevel = prop ? 2 : 4;
        ti.mipmapEnabled = true;
        ti.textureCompression = TextureImporterCompression.Compressed;
        if (f.Contains("rgba"))
        {
            ti.alphaIsTransparency = true;
            ti.mipMapsPreserveCoverage = true;
            ti.alphaTestReferenceValue = 0.45f;
        }
    }

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Art + "Models")) return;
        var mi = (ModelImporter)assetImporter;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importBlendShapes = false;
        mi.addCollider = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
    }

    void OnPostprocessModel(GameObject g)
    {
        if (!assetPath.StartsWith(Art + "Models")) return;
        string n = Path.GetFileNameWithoutExtension(assetPath);
        bool tree = n.StartsWith("Tree_");
        bool bush = n.StartsWith("Bush_") || n.StartsWith("dry_branches");

        var lg = g.GetComponentInChildren<LODGroup>();
        Renderer lowest = null, highest = null;
        if (lg != null)
        {
            var lods = lg.GetLODs();
            float[] h;
            if (tree) h = new[] { 0.30f, 0.10f, 0.012f };
            else if (bush) h = new[] { 0.12f, 0.03f };
            else if (lods.Length >= 2) h = new[] { 0.20f, 0.015f };
            else h = new[] { 0.015f };
            for (int i = 0; i < lods.Length; i++)
                lods[i].screenRelativeTransitionHeight = h[Mathf.Min(i, h.Length - 1)] * (i < h.Length ? 1f : 0.5f);
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            if (lods.Length > 0 && lods[0].renderers.Length > 0) highest = lods[0].renderers[0];
            var last = lods[lods.Length - 1];
            if (last.renderers.Length > 0) lowest = last.renderers[0];
        }
        else
        {
            var r = g.GetComponentInChildren<MeshRenderer>();
            highest = lowest = r;
        }

        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            Vector3 s = r.bounds.size;
            if (Mathf.Max(s.x, s.y, s.z) < 0.7f) r.shadowCastingMode = ShadowCastingMode.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
        }

        if (bush || highest == null) return;
        if (tree)
        {
            var b = highest.bounds;
            var cap = highest.gameObject.AddComponent<CapsuleCollider>();
            float hgt = b.size.y * 0.55f;
            cap.radius = Mathf.Clamp(b.size.y * 0.018f + 0.1f, 0.15f, 0.5f);
            cap.height = hgt;
            cap.center = highest.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y + hgt * 0.5f, b.center.z));
            Vector3 lu = highest.transform.InverseTransformDirection(Vector3.up);
            float ax = Mathf.Abs(lu.x), ay = Mathf.Abs(lu.y), az = Mathf.Abs(lu.z);
            cap.direction = ay >= ax && ay >= az ? 1 : (ax >= az ? 0 : 2);
            float k = 1f / Mathf.Max(0.0001f, highest.transform.lossyScale.y);
            cap.height *= k; cap.radius *= k;
        }
        else
        {
            var mf = lowest.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mc = lowest.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
        }
    }
}
