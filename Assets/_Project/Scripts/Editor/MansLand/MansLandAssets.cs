using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Third-party asset preparation for Man's Land:
//  * converts Built-in (Standard / Specular / Autodesk) and HDRP Lit materials of the imported packs to URP Lit
//    (Country House, Erbeilo lamps, Medieval ivy ...) so nothing renders pink,
//  * makes the chosen StampIT heightmaps readable (linear R16) for the terrain builder,
//  * "Survey" renders thumbnails + bounds of the prefabs / textures we use (Logs/MansLandSurvey) to plan placement.
public static class MansLandAssets
{
    public const string Store = "Assets/ThirdParty/AssetsFromStore";
    public const string StampDir = Store + "/Rowlan/Terrain/Stamps/Examples/Heightmaps";

    static readonly string[] ConvertFolders =
    {
        Store + "/ALP_Assets", Store + "/Erbeilo3D", Store + "/Magic Pig Games (Infinity PBR)",
    };

    // ------------------------------------------------------------------ material conversion
    [MenuItem("Tools/NoMansLand/Mans Land/0 - Convert Store Materials To URP")]
    public static void ConvertMaterials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", ConvertFolders))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null || m.shader == null) continue;
            string sn = m.shader.name;
            bool builtin = sn == "Standard" || sn == "Standard (Specular setup)" || sn == "Autodesk Interactive" || sn.StartsWith("Legacy Shaders/");
            bool hdrp = sn.StartsWith("HDRP/") || sn == "Hidden/InternalErrorShader";
            // read from the serialized data: a missing shader (HDRP in a URP project) exposes no properties
            var so = new SerializedObject(m);
            bool redo = sn == "Universal Render Pipeline/Lit" && STex(so, "_BaseMap") == null && (STex(so, "_BaseColorMap") != null || STex(so, "_MainTex") != null);
            if (!builtin && !hdrp && !redo) continue;
            bool fromHdrp = hdrp || STex(so, "_BaseColorMap") != null || STex(so, "_MaskMap") != null || SFloat(so, "_SurfaceType") != null;

            string baseName = STex(so, "_BaseColorMap") != null ? "_BaseColorMap" : "_MainTex";
            Texture baseMap = STex(so, baseName);
            Vector2 tiling = STexScale(so, baseName, out Vector2 offset);
            Color col = SColor(so, fromHdrp ? "_BaseColor" : "_Color") ?? SColor(so, "_BaseColor") ?? Color.white;
            Texture nrm = STex(so, "_NormalMap") ?? STex(so, "_BumpMap");
            float nScale = SFloat(so, "_NormalScale") ?? SFloat(so, "_BumpScale") ?? 1f;
            Texture mask = STex(so, "_MaskMap");                 // HDRP: R metal, G AO, B detail, A smooth
            Texture metalGloss = STex(so, "_MetallicGlossMap");
            float metal = SFloat(so, "_Metallic") ?? 0f;
            float smooth = SFloat(so, "_Smoothness") ?? SFloat(so, "_Glossiness") ?? 0.3f;
            Texture occ = STex(so, "_OcclusionMap");
            Texture emisMap = STex(so, "_EmissiveColorMap") ?? STex(so, "_EmissionMap");
            Color emis = SColor(so, "_EmissiveColor") ?? SColor(so, "_EmissionColor") ?? Color.black;
            bool emissive = emis.maxColorComponent > 0.01f && (emisMap != null || fromHdrp || System.Array.IndexOf(m.shaderKeywords, "_EMISSION") >= 0);
            float mode = SFloat(so, "_Mode") ?? 0f;                                                // built-in: 0 opaque 1 cutout 2 fade 3 transparent
            bool alphaClip = (!fromHdrp && mode == 1f) || (SFloat(so, "_AlphaCutoffEnable") ?? 0f) > 0.5f;
            float cutoff = SFloat(so, "_AlphaCutoff") ?? SFloat(so, "_Cutoff") ?? 0.5f;
            bool transparent = (!fromHdrp && mode >= 2f) || (fromHdrp && (SFloat(so, "_SurfaceType") ?? 0f) > 0.5f);
            bool twoSided = (SFloat(so, "_DoubleSidedEnable") ?? 0f) > 0.5f;
            if (fromHdrp && emis.maxColorComponent > 8f) emis *= 4f / emis.maxColorComponent;     // HDRP nits -> HDR colour

            m.shader = lit;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", baseMap);
            m.SetTextureScale("_BaseMap", tiling); m.SetTextureOffset("_BaseMap", offset);
            m.SetColor("_BaseColor", col);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", nScale); m.EnableKeyword("_NORMALMAP"); }
            if (mask != null)
            {
                // URP reads metal from R and smoothness from A of the metallic map: the HDRP mask map fits as is
                m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f);
                m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
            }
            else if (metalGloss != null) { m.SetTexture("_MetallicGlossMap", metalGloss); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", smooth); }
            else { m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", Mathf.Min(smooth, 0.6f)); }
            if (occ != null && mask == null) { m.SetTexture("_OcclusionMap", occ); m.EnableKeyword("_OCCLUSIONMAP"); }
            if (emissive)
            {
                m.SetTexture("_EmissionMap", emisMap); m.SetColor("_EmissionColor", emis); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (alphaClip) { m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", cutoff); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)RenderQueue.AlphaTest; m.SetOverrideTag("RenderType", "TransparentCutout"); }
            if (transparent)
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent; m.SetOverrideTag("RenderType", "Transparent");
            }
            if (twoSided || alphaClip) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[MansLand] Converted {n} store materials to URP Lit.");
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
    static Vector2 STexScale(SerializedObject so, string n, out Vector2 offset)
    {
        var p = Saved(so, "m_TexEnvs", n);
        offset = p != null ? p.FindPropertyRelative("m_Offset").vector2Value : Vector2.zero;
        return p != null ? p.FindPropertyRelative("m_Scale").vector2Value : Vector2.one;
    }
    static float? SFloat(SerializedObject so, string n) { var p = Saved(so, "m_Floats", n); return p != null ? p.floatValue : (float?)null; }
    static Color? SColor(SerializedObject so, string n) { var p = Saved(so, "m_Colors", n); return p != null ? p.colorValue : (Color?)null; }

    // ------------------------------------------------------------------ StampIT heightmaps
    public static Texture2D Stamp(string name)
    {
        string p = $"{StampDir}/{name}.png";
        var ti = AssetImporter.GetAtPath(p) as TextureImporter;
        if (ti == null) { Debug.LogWarning("[MansLand] missing stamp " + name); return null; }
        var ps = ti.GetDefaultPlatformTextureSettings();
        if (!ti.isReadable || ti.sRGBTexture || ti.mipmapEnabled || ps.format != TextureImporterFormat.R16 || ti.maxTextureSize < 2048)
        {
            ti.isReadable = true; ti.sRGBTexture = false; ti.mipmapEnabled = false;
            ti.textureType = TextureImporterType.Default; ti.npotScale = TextureImporterNPOTScale.None;
            ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 2048;                                      // 2 m stamps on a 0.25 m map are plenty, half the memory
            ps.format = TextureImporterFormat.R16; ps.textureCompression = TextureImporterCompression.Uncompressed; ps.maxTextureSize = 2048;
            ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    // Pixels of any texture (readable or not) resampled to size x size, read back through the GPU.
    public static Color[] ReadTexture(string path, int size, bool linear = true)
    {
        var src = AssetDatabase.LoadAssetAtPath<Texture>(path);
        if (src == null) { Debug.LogWarning("[MansLand] missing texture " + path); return null; }
        var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32,
                                            linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false, linear);
        t.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        t.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = t.GetPixels();
        UnityEngine.Object.DestroyImmediate(t);
        return px;
    }

    // ------------------------------------------------------------------ survey
    [MenuItem("Tools/NoMansLand/Mans Land/Survey Store Assets")]
    public static void Survey()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MansLandSurvey"));
        Directory.CreateDirectory(dir);

        var prefabs = new List<string>();
        void AddAll(string folder, System.Func<string, bool> ok = null)
        {
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (ok == null || ok(Path.GetFileNameWithoutExtension(p))) prefabs.Add(p);
            }
        }
        AddAll(Store + "/ALP_Assets/country house01/Prefabs");
        AddAll(Store + "/Viking Village", n => !n.EndsWith("_low") && !n.Contains("FPS") && !n.Contains("Camera") && n != "Water" && n != "SeaVisual" && n != "AccessibleVolume");
        AddAll(Store + "/TerrainDemoScene_URP/Prefabs", n => !n.Contains("Shot") && !n.Contains("Probe") && !n.Contains("Bookmark") && !n.Contains("Terrain") && n != "Bar" && n != "Description" && n != "Fader" && n != "Titles" && n != "MorningSun" && n != "GlobalVolume" && n != "SkyboxMountains");
        AddAll(Store + "/Erbeilo3D", n => n.Contains("amp") || n.Contains("antern") || n.StartsWith("Well") || n.StartsWith("well_stone") || n.StartsWith("Ivy_A1") || n.StartsWith("Rock") || n.StartsWith("Cliff"));
        AddAll(Store + "/Magic Pig Games (Infinity PBR)", n => n.StartsWith("Ivy_Demo2_0"));
        RenderPrefabSheets(prefabs, dir);

        var tex = new List<string>();
        foreach (var g in AssetDatabase.FindAssets("t:TerrainLayer", new[] { Store }))
            tex.Add(AssetDatabase.GUIDToAssetPath(g));
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { StampDir })) tex.Add(AssetDatabase.GUIDToAssetPath(g));
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { Store + "/Assets MOOD WARE" })) tex.Add(AssetDatabase.GUIDToAssetPath(g));
        RenderTextureSheet(tex, dir);
        Debug.Log("[MansLand] Survey written to " + dir);
    }

    // Logs/MansLandSurvey/list.txt: asset paths, one per line (prefabs -> list_prefabs_N.png, textures / materials -> textures sheet)
    [MenuItem("Tools/NoMansLand/Mans Land/Survey From List")]
    public static void SurveyList()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MansLandSurvey"));
        string listFile = Path.Combine(dir, "list.txt");
        if (!File.Exists(listFile)) { Debug.LogWarning("[MansLand] no list.txt"); return; }
        var pf = new List<string>(); var tx = new List<string>();
        foreach (var raw in File.ReadAllLines(listFile))
        {
            string l = raw.Trim();
            if (l.Length == 0) continue;
            if (l.EndsWith(".prefab") || l.EndsWith(".fbx")) pf.Add(l); else tx.Add(l);
        }
        string sub = Path.Combine(dir, "list");
        Directory.CreateDirectory(sub);
        if (pf.Count > 0) RenderPrefabSheets(pf, sub);
        if (tx.Count > 0) RenderTextureSheet(tx, sub, 4, 400);
        Debug.Log("[MansLand] List survey written to " + sub);
    }

    public const string DemoTerrainDir = Store + "/TerrainDemoScene_URP/Terrain/Data";

    [MenuItem("Tools/NoMansLand/Mans Land/Dump Demo Terrain")]
    public static void DumpDemoTerrain()
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets("t:TerrainData", new[] { DemoTerrainDir }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(p);
            sb.AppendLine($"== {p} size {td.size} detailRes {td.detailResolution} perPatch {td.detailResolutionPerPatch} trees {td.treeInstanceCount}");
            sb.AppendLine($"   wavingGrass amount {td.wavingGrassAmount} speed {td.wavingGrassSpeed} strength {td.wavingGrassStrength} tint {td.wavingGrassTint}");
            sb.AppendLine($"   scatterMode {td.detailScatterMode}");
            var dp = td.detailPrototypes;
            for (int i = 0; i < dp.Length; i++)
            {
                var d = dp[i];
                int[,] layer = td.GetDetailLayer(0, 0, td.detailResolution, td.detailResolution, i);
                long sum = 0; int nz = 0; foreach (var v in layer) { sum += v; if (v > 0) nz++; }
                sb.AppendLine($"   detail {i}: {(d.prototype ? d.prototype.name : d.prototypeTexture ? d.prototypeTexture.name : "?")} mesh {d.usePrototypeMesh} mode {d.renderMode} inst {d.useInstancing} w {d.minWidth}-{d.maxWidth} h {d.minHeight}-{d.maxHeight} noise {d.noiseSpread} density {d.density} align {d.alignToGround} pos {d.positionJitter} healthy {d.healthyColor} dry {d.dryColor} sum {sum} cells {nz} avg {(nz > 0 ? (float)sum / nz : 0):F2}");
            }
            var tp = td.treePrototypes;
            for (int i = 0; i < tp.Length; i++) sb.AppendLine($"   tree {i}: {(tp[i].prefab ? AssetDatabase.GetAssetPath(tp[i].prefab) : "?")} bend {tp[i].bendFactor} navObstacle {tp[i].navMeshLod}");
            var tl = td.terrainLayers;
            for (int i = 0; i < tl.Length; i++) if (tl[i] != null) sb.AppendLine($"   layer {i}: {tl[i].name} tile {tl[i].tileSize} mask {(tl[i].maskMapTexture ? tl[i].maskMapTexture.name : "-")} normal {(tl[i].normalMapTexture ? tl[i].normalMapTexture.name : "-")}");
        }
        foreach (var g in AssetDatabase.FindAssets("t:TerrainLayer", new[] { Store + "/ObjectiveEnvironment_Assets", Store + "/Erbeilo3D" }))
        {
            var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(AssetDatabase.GUIDToAssetPath(g));
            sb.AppendLine($"layer {AssetDatabase.GUIDToAssetPath(g)} tile {tl.tileSize} diffuse {(tl.diffuseTexture ? tl.diffuseTexture.name : "-")} normal {(tl.normalMapTexture ? tl.normalMapTexture.name : "-")} mask {(tl.maskMapTexture ? tl.maskMapTexture.name : "-")} smooth {tl.smoothness} metal {tl.metallic}");
        }
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MansLandSurvey"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "demo_terrain.txt"), sb.ToString());
        Debug.Log("[MansLand] demo terrain dumped");
    }

    static void RenderPrefabSheets(List<string> prefabs, string dir)
    {
        const int C = 300, COLS = 6, ROWS = 5, PER = COLS * ROWS;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var origin = new Vector3(20000f, 0f, 20000f);
        var camGo = new GameObject("SurveyCam");
        SceneManager_Move(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.42f, 0.47f, 0.52f);
        cam.fieldOfView = 35f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lightGo = new GameObject("SurveySun");
        SceneManager_Move(lightGo, scene);
        var sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.3f; sun.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(45f, -40f, 0f);
        var ambMode = RenderSettings.ambientMode; var amb = RenderSettings.ambientLight; bool fog = RenderSettings.fog;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f); RenderSettings.fog = false;

        var rt = new RenderTexture(C, C, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var cell = new Texture2D(C, C, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        int sheets = (prefabs.Count + PER - 1) / PER;
        for (int s = 0; s < sheets; s++)
        {
            var sheet = new Texture2D(C * COLS, C * ROWS, TextureFormat.RGB24, false);
            var fill = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(30, 30, 30, 255);
            sheet.SetPixels32(fill);
            for (int k = 0; k < PER; k++)
            {
                int idx = s * PER + k;
                if (idx >= prefabs.Count) break;
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[idx]);
                if (pf == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, scene);
                go.transform.position = origin;
                var rs = go.GetComponentsInChildren<Renderer>();
                Bounds b = new Bounds(origin, Vector3.one * 0.5f);
                bool first = true;
                var shaders = new HashSet<string>();
                int missing = 0;
                foreach (var r in rs)
                {
                    if (r is ParticleSystemRenderer) continue;
                    if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                    foreach (var m in r.sharedMaterials) { if (m == null) missing++; else shaders.Add(m.shader.name); }
                }
                float rad = Mathf.Max(0.3f, b.extents.magnitude);
                float dist = rad / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
                Vector3 dirV = new Vector3(-0.75f, 0.5f, -1f).normalized;
                camGo.transform.position = b.center + dirV * dist;
                camGo.transform.LookAt(b.center);
                cam.nearClipPlane = Mathf.Max(0.02f, dist - rad * 2f);
                cam.farClipPlane = dist + rad * 2f;
                cam.Render();
                RenderTexture.active = rt;
                cell.ReadPixels(new Rect(0, 0, C, C), 0, 0); cell.Apply();
                RenderTexture.active = null;
                int col = k % COLS, row = ROWS - 1 - k / COLS;
                sheet.SetPixels(col * C, row * C, C, C, cell.GetPixels());
                Vector3 sz = b.size, off = b.center - origin;
                log.AppendLine($"sheet{s} #{k:00} {Path.GetFileNameWithoutExtension(prefabs[idx])} | size {sz.x:F1} x {sz.y:F1} x {sz.z:F1} | minY {b.min.y - origin.y:F2} | centre off {off.x:F1},{off.z:F1} | rend {rs.Length} | missingMat {missing} | {string.Join(", ", shaders)} | {prefabs[idx]}");
                Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, $"prefabs_{s}.png"), sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }
        File.WriteAllText(Path.Combine(dir, "prefabs.txt"), log.ToString());
        RenderSettings.ambientMode = ambMode; RenderSettings.ambientLight = amb; RenderSettings.fog = fog;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(cell);
        EditorSceneManager.CloseScene(scene, true);
    }

    static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene s) =>
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, s);

    static void RenderTextureSheet(List<string> paths, string dir, int COLS = 8, int C = 200)
    {
        int rows = (paths.Count + COLS - 1) / COLS;
        var sheet = new Texture2D(C * COLS, C * rows, TextureFormat.RGB24, false);
        var rt = new RenderTexture(C, C, 0);
        var cell = new Texture2D(C, C, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        for (int i = 0; i < paths.Count; i++)
        {
            Texture t = null;
            string p = paths[i];
            if (p.EndsWith(".terrainlayer")) t = AssetDatabase.LoadAssetAtPath<TerrainLayer>(p)?.diffuseTexture;
            else if (p.EndsWith(".mat"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m != null) t = m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null ? m.GetTexture("_MainTex")
                                 : m.HasProperty("_FrontTex") ? m.GetTexture("_FrontTex") : m.HasProperty("_Tex") ? m.GetTexture("_Tex") : null;
            }
            else t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (t == null || t.dimension != TextureDimension.Tex2D) { log.AppendLine($"#{i:00} (none) {p}"); continue; }
            Graphics.Blit(t, rt);
            RenderTexture.active = rt;
            cell.ReadPixels(new Rect(0, 0, C, C), 0, 0); cell.Apply();
            RenderTexture.active = null;
            int col = i % COLS, row = rows - 1 - i / COLS;
            sheet.SetPixels(col * C, row * C, C, C, cell.GetPixels());
            log.AppendLine($"#{i:00} {Path.GetFileNameWithoutExtension(p)} {t.width}x{t.height} {p}");
        }
        sheet.Apply();
        File.WriteAllBytes(Path.Combine(dir, "textures.png"), sheet.EncodeToPNG());
        File.WriteAllText(Path.Combine(dir, "textures.txt"), log.ToString());
        Object.DestroyImmediate(sheet); Object.DestroyImmediate(rt); Object.DestroyImmediate(cell);
    }
}
