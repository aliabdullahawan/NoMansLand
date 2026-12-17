using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Mirror;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using Random = System.Random;

// Builds the "Man's Land" map scene: a ~430 x 470 m island in a 600 m terrain, four sectors:
//   Forest (north, hills + lake) | Village (west, farms + windmill hill) | Port (east, quay + harbour)
//   Trenches (south, two WW1 lines, no man's land, beach)
// Each sector has its own RED / BLUE spawns and invisible walls, so TDM / DM can be played in one sector;
// the full map uses RED north / BLUE in the south HQ, bounded by the coast.
// Menu: Tools > NoMansLand > Mans Land > ...   Same seed = same map every time.
public static partial class MansLandBuilder
{
    public const string ScenePath = "Assets/_Project/Scenes/Man's Land.unity";
    const string DataDir = "Assets/_Project/Scenes/Man's Land";
    const string MeshDir = DataDir + "/Meshes";
    const string ArtDir = "Assets/_Project/Art";
    const string GenMatDir = ArtDir + "/Materials";
    const int Seed = 4242;

    static Random R;
    static Terrain T;
    static Transform Root;
    static readonly List<Vector3> Keep = new List<Vector3>();   // x, z, radius
    static readonly List<Vector4> Flat = new List<Vector4>();   // x, z, radius, target y

    // ------------------------------------------------------------------ menus
    [MenuItem("Tools/NoMansLand/Mans Land/1 - Setup Materials")]
    public static void SetupMaterials()
    {
        Directory.CreateDirectory(GenMatDir);
        AssetDatabase.Refresh();

        // a) materials of the Blender / Poly Haven models (manifest written by the Blender export)
        string manifest = ArtDir + "/Models/materials.json";
        if (File.Exists(manifest))
        {
            foreach (var kv in ParseManifest(File.ReadAllText(manifest)))
            {
                var e = kv.Value;
                var baseMap = e.TryGetValue("diff", out var dp) ? AssetDatabase.LoadAssetAtPath<Texture2D>(dp) : null;
                var nor = e.TryGetValue("nor", out var np) ? AssetDatabase.LoadAssetAtPath<Texture2D>(np) : null;
                float smooth = e.TryGetValue("smooth", out var sm) ? float.Parse(sm, System.Globalization.CultureInfo.InvariantCulture) : 0.2f;
                bool cut = e.ContainsKey("cutout");
                bool two = e.TryGetValue("twoSided", out var ts) && ts.StartsWith("t", StringComparison.OrdinalIgnoreCase);
                MakeLit(GenMatDir + "/" + Safe(kv.Key) + ".mat", baseMap, nor, smooth, Color.white, cut, 0.45f, two);
            }
        }

        // b) surface materials for the procedural buildings / props
        foreach (var s in Surfaces)
            MakeLit(GenMatDir + "/M_" + s.name + ".mat", Tex(s.tex, "diff"), Tex(s.tex, "nor_gl"), s.smooth, s.tint, false, 0f, false, s.metal);

        // c) point every model at the generated materials
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ArtDir + "/Models" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp == null) continue;
            bool changed = false;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
            {
                if (!(o is Material mat)) continue;
                var gen = AssetDatabase.LoadAssetAtPath<Material>(GenMatDir + "/" + Safe(mat.name) + ".mat");
                if (gen == null) continue;
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), gen);
                changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[MansLand] Materials ready.");
    }

    [MenuItem("Tools/NoMansLand/Mans Land/2 - Build Map Scene")]
    public static void BuildScene()
    {
        EditorSceneManager.SaveOpenScenes();
        Directory.CreateDirectory(MeshDir);
        AssetDatabase.Refresh();
        foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir }))
            AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(g));

        R = new Random(Seed);
        Keep.Clear(); Flat.Clear(); UsedNames.Clear(); SectorGroups.Clear(); ModelCache.Clear(); SupplyHints.Clear();
        Placed.Clear(); _doorId = 0; StoreCache.Clear(); VariantCache.Clear(); FrontYawCache.Clear();
        LoadMaterials();
        MakeFxMaterials();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Root = new GameObject("MansLand").transform;

        PlanLayout();              // map plan: buildings, roads, trenches, ponds, zip lines -> flat zones + keep-out circles
        BuildTerrain();
        BuildWater();
        BuildCanals();
        BuildBuildings();
        BuildPort();
        BuildOldTown();
        BuildTrenchesSector();
        BuildForest();
        BuildDesert();
        BuildSnowPass();
        BuildCoast();
        RoadLamps();
        BuildZipLines();
        BuildNature();
        Debug.Log("[MansLand] " + HomeAndRoadLights());
        BuildSpawnsAndSectors();
        BuildSupplies();
        BuildLighting();
        BuildRuntime();
        BuildEnvRuntime();
        // the saved scene shows the default sky's lights (MapLight re-applies them at runtime)
        float dark = TimeOfDayApplier.Presets[TimeOfDayApplier.DefaultIndex].darkness;
        foreach (var ml in Object.FindObjectsByType<MapLight>())
        {
            var l = ml.GetComponent<Light>();
            float f = MapLight.Factor(ml.kind, dark);
            l.enabled = f > 0.01f; l.intensity = ml.baseIntensity * f;
            if (ml.glow != null) ml.glow.enabled = l.enabled;
        }
        FixPlayerCamera();
        TuneRenderPipeline();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (l.enabled && l.type != LightType.Directional && l.intensity > 20f)
            {
                Debug.LogWarning($"[MansLand] disabling over-bright light {l.name} ({l.intensity:0})");
                l.enabled = false;
            }

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        Debug.Log("[MansLand] Scene built and saved: " + ScenePath);
    }

    [MenuItem("Tools/NoMansLand/Mans Land/3 - Bake NavMesh")]
    public static void BakeNavMesh()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
        var surf = Object.FindAnyObjectByType<NavMeshSurface>();
        if (surf == null) { Debug.LogError("[MansLand] No NavMeshSurface in the scene."); return; }

        // sector walls must not end up in the NavMesh
        var walls = new List<GameObject>();
        foreach (var a in Object.FindObjectsByType<SectorArea>(FindObjectsInactive.Include))
            foreach (Transform c in a.transform) { if (c.gameObject.activeSelf) walls.Add(c.gameObject); c.gameObject.SetActive(false); }
        Physics.SyncTransforms();
        WalkerSize();
        surf.BuildNavMesh();
        foreach (var w in walls) w.SetActive(true);

        string p = DataDir + "/NavMesh.asset";
        if (AssetDatabase.LoadAssetAtPath<NavMeshData>(p) != null) AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(surf.navMeshData, p);
        EditorUtility.SetDirty(surf);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[MansLand] NavMesh baked and saved.");
    }

    // The soldiers are 2 m tall (SoldierBody.Size): the NavMesh only leads them where they fit standing up.
    static void WalkerSize()
    {
        var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset")[0]);
        var all = so.FindProperty("m_Settings");
        for (int i = 0; i < all.arraySize; i++)
        {
            var s = all.GetArrayElementAtIndex(i);
            if (s.FindPropertyRelative("agentTypeID").intValue == 0) s.FindPropertyRelative("agentHeight").floatValue = 2f;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/NoMansLand/Mans Land/Build Everything (1+2+3)")]
    public static void BuildAll()
    {
        SetupMaterials();
        BuildScene();
        BakeNavMesh();
    }

    // ------------------------------------------------------------------ materials
    struct Surf { public string name, tex; public float smooth, metal, tile; public Color tint; }
    static Surf S(string n, string t, float tile, float sm = 0.15f, Color? tint = null, float metal = 0f) =>
        new Surf { name = n, tex = t, tile = tile, smooth = sm, tint = tint ?? Color.white, metal = metal };

    static readonly Surf[] Surfaces =
    {
        S("Plaster", "plastered_wall_02", 2.2f),
        S("PlasterWarm", "plastered_wall_02", 2.2f, 0.15f, new Color(1f, 0.9f, 0.76f)),
        S("Brick", "brick_wall_02", 2f),
        S("Concrete", "concrete_wall_008", 2.7f),
        S("Factory", "factory_wall", 3f, 0.25f),
        S("RoofTiles", "clay_roof_tiles", 2f, 0.2f),
        S("WoodPlanks", "wood_planks_grey", 2f, 0.1f),
        S("RoughWood", "rough_wood", 1.5f, 0.1f),
        S("MetalPlate", "metal_plate", 2f, 0.35f, new Color(0.75f, 0.75f, 0.75f), 0.6f),
        S("RustyMetal", "rusty_metal_02", 2f, 0.25f, null, 0.3f),
        S("CraneYellow", "metal_plate", 2f, 0.35f, new Color(1f, 0.78f, 0.15f), 0.3f),
        S("Cont_Red", "corrugated_iron", 2.4f, 0.3f, new Color(0.62f, 0.2f, 0.15f), 0.3f),
        S("Cont_Blue", "corrugated_iron", 2.4f, 0.3f, new Color(0.18f, 0.32f, 0.55f), 0.3f),
        S("Cont_Green", "corrugated_iron", 2.4f, 0.3f, new Color(0.22f, 0.4f, 0.24f), 0.3f),
        S("Cont_Orange", "corrugated_iron", 2.4f, 0.3f, new Color(0.8f, 0.42f, 0.14f), 0.3f),
        S("Cont_Grey", "corrugated_iron", 2.4f, 0.3f, new Color(0.6f, 0.6f, 0.58f), 0.3f),
        S("Cont_Frame", "rusty_metal_02", 1.5f, 0.25f, new Color(0.45f, 0.42f, 0.4f), 0.4f),
        S("Sandbag", "coast_sand_01", 0.7f, 0.05f, new Color(0.82f, 0.74f, 0.58f)),
        S("Asphalt", "asphalt_02", 4f, 0.2f),
        S("StoneWall", "rock_wall_08", 2.5f, 0.1f),
        S("BurntWood", "rough_wood", 1.5f, 0.05f, new Color(0.26f, 0.23f, 0.21f)),
        S("Bark", "rough_wood", 1.2f, 0.08f, new Color(0.62f, 0.48f, 0.36f)),
        S("Hay", "sparse_grass", 1.2f, 0.05f, new Color(1.15f, 0.95f, 0.55f)),
        S("Canvas", "plastered_wall_02", 1.5f, 0.1f, new Color(0.52f, 0.52f, 0.38f)),
    };

    static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    static Material M(string n) => Mats.TryGetValue(n, out var m) ? m : null;

    static void LoadMaterials()
    {
        Mats.Clear(); MeshKit.Tile.Clear();
        foreach (var s in Surfaces)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(GenMatDir + "/M_" + s.name + ".mat");
            if (m == null) throw new Exception("[MansLand] Run '1 - Setup Materials' first (missing M_" + s.name + ").");
            Mats[s.name] = m;
            MeshKit.Tile[m] = s.tile;
        }
        // the store tree bark (scanned, tiling) for logs, seats, trunks and chevaux de frise
        var bark = AssetDatabase.LoadAssetAtPath<Material>(MansLandAssets.Store + "/TreeBarkMaterialPack/URP/Materials/M_TreeBark_03.mat");
        if (bark != null) { Mats["Bark"] = bark; MeshKit.Tile[bark] = 1.4f; }
    }

    static Texture2D Tex(string set, string kind) =>
        AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/Textures/{set}/{set}_{kind}.jpg");

    static Material MakeLit(string path, Texture tex, Texture nor, float smooth, Color tint,
                            bool cutout, float cutoff, bool twoSided, float metal = 0f)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", tint);
        if (nor != null) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_EnvironmentReflections", metal > 0.1f ? 1f : 0f);
        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", cutoff);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }
        if (twoSided) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static string Safe(string n) => Regex.Replace(n, @"[^A-Za-z0-9_\-]", "_");

    static Dictionary<string, Dictionary<string, string>> ParseManifest(string json)
    {
        var res = new Dictionary<string, Dictionary<string, string>>();
        foreach (System.Text.RegularExpressions.Match m in Regex.Matches(json, "\"([^\"]+)\"\\s*:\\s*\\{([^{}]*)\\}"))
        {
            var d = new Dictionary<string, string>();
            foreach (System.Text.RegularExpressions.Match kv in Regex.Matches(m.Groups[2].Value, "\"([^\"]+)\"\\s*:\\s*(\"([^\"]*)\"|[^,\\s]+)"))
                d[kv.Groups[1].Value] = kv.Groups[3].Success ? kv.Groups[3].Value : kv.Groups[2].Value;
            res[m.Groups[1].Value] = d;
        }
        return res;
    }

    // ------------------------------------------------------------------ helpers
    static float Rf(float a, float b) => a + (float)R.NextDouble() * (b - a);
    static int Ri(int a, int bExclusive) => R.Next(a, bExclusive);
    static bool Chance(float p) => R.NextDouble() < p;
    static T Pick<T>(params T[] items) => items[R.Next(items.Length)];
    static float Sm(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

    static Transform Group(string name, Transform parent = null)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent != null ? parent : Root, false);
        return t;
    }

    static float Ground(float x, float z) => T.SampleHeight(new Vector3(x, 0f, z)) + T.transform.position.y;

    static bool Free(float x, float z, float r)
    {
        if (!OnLand(x, z, 1.0f)) return false;
        if (!KeepFree(x, z, r)) return false;
        if (InPond(x, z, r)) return false;
        if (LineDist(Roads, x, z) < r + 0.6f) return false;
        if (LineDist(Trenches, x, z) < r + 0.8f) return false;
        if (CanalLines.Count > 0 && LineDist(CanalLines, x, z) < r + 1.2f) return false;
        return true;
    }

    static void Reserve(float x, float z, float r) => Keep.Add(new Vector3(x, z, r));

    static readonly Dictionary<string, GameObject> ModelCache = new Dictionary<string, GameObject>();

    static GameObject Put(string model, float x, float z, float yaw, float scale, Transform parent,
                          float sink = 0f, float tilt = 0f)
    {
        if (!ModelCache.TryGetValue(model, out var prefab) || prefab == null)
            ModelCache[model] = prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ArtDir}/Models/{model}.fbx");
        if (prefab == null) { Debug.LogWarning("[MansLand] missing model " + model); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        float y = Ground(x, z) - sink * scale;
        Quaternion rot = Quaternion.Euler(tilt != 0f ? Rf(-tilt, tilt) : 0f, yaw, tilt != 0f ? Rf(-tilt, tilt) : 0f);
        go.transform.SetPositionAndRotation(new Vector3(x, y, z), rot);
        go.transform.localScale = Vector3.one * scale;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        return go;
    }

    // Poisson-ish scatter inside a rect; ok() can veto a point.
    static List<Vector2> Scatter(Rect area, int want, float minDist, Func<float, float, bool> ok, int triesPerPoint = 12)
    {
        var pts = new List<Vector2>();
        int tries = want * triesPerPoint;
        float md2 = minDist * minDist;
        while (pts.Count < want && tries-- > 0)
        {
            var p = new Vector2(Rf(area.xMin, area.xMax), Rf(area.yMin, area.yMax));
            if (ok != null && !ok(p.x, p.y)) continue;
            bool close = false;
            foreach (var q in pts) if ((q - p).sqrMagnitude < md2) { close = true; break; }
            if (!close) pts.Add(p);
        }
        return pts;
    }

    static GameObject InvisibleWall(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name) { layer = 2 }; // Ignore Raycast: bullets and bot sight pass through
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }

    // ------------------------------------------------------------------ scene plumbing
    struct SpawnDef { public string name; public int team, sector; public float x, z; public Vector2 look; }

    static List<SpawnDef> SpawnPoints()
    {
        var l = new List<SpawnDef>();
        void Add(int sector, int team, Vector2 look, params float[] xz)
        {
            string sn = sector < 0 ? "Full" : AreaNames[sector];
            for (int i = 0; i + 1 < xz.Length; i += 2)
                l.Add(new SpawnDef { name = $"Spawn_{sn}_{(team == 0 ? "RED" : "BLUE")}_{i / 2 + 1}", team = team, sector = sector, x = xz[i], z = xz[i + 1], look = look });
        }
        Add(0, 0, new Vector2(-90f, 95f), -180f, 62f, -181f, 74f, -180f, 104f, -178f, 116f);                 // forest: west / east edges
        Add(0, 1, new Vector2(-90f, 95f), -6f, 60f, -8f, 74f, -10f, 104f, -6f, 118f);
        Add(1, 0, new Vector2(-95f, -10f), -182f, -40f, -183f, -24f, -182f, 4f, -180f, 24f);               // old town: west / east
        Add(1, 1, new Vector2(-95f, -10f), -16f, -40f, -15f, -26f, -14f, 4f, -16f, 22f);
        Add(2, 0, new Vector2(90f, 20f), 18f, 0f, 18f, 12f, 18f, 24f, 19f, 66f);                           // port: town side / quay
        Add(2, 1, new Vector2(90f, 20f), QuayX - 6f, -14f, QuayX - 6f, 12f, QuayX - 6f, 26f, QuayX - 7f, 66f);
        Add(3, 0, new Vector2(0f, -125f), -70f, -76f, -30f, -76f, 10f, -77f, 50f, -76f);                    // trenches: north line / HQ
        Add(3, 1, new Vector2(0f, -125f), -15f, -176f, -5f, -175f, 5f, -174f, 15f, -175f);
        Add(4, 0, new Vector2(96f, 120f), 22f, 92f, 22f, 104f, 24f, 116f, 26f, 128f);                       // snow pass: west / east
        Add(4, 1, new Vector2(96f, 120f), 172f, 96f, 172f, 108f, 170f, 120f, 168f, 132f);
        Add(-1, 0, new Vector2(0f, -40f), -80f, 128f, -66f, 126f, -52f, 128f, -38f, 126f);                   // full map: north forest / south HQ
        Add(-1, 1, new Vector2(0f, -40f), -16f, -184f, -6f, -186f, -16f, -170f, -6f, -169f);
        return l;
    }

    static void BuildSpawnsAndSectors()
    {
        var sp = Group("TeamSpawns");
        var all = SpawnPoints();
        foreach (var d in all)
            AddSpawn(sp, d.name, d.team, d.sector, new Vector3(d.x, 0f, d.z), new Vector3(d.look.x, 0f, d.look.y));

        // deploy points (full map: a dead player picks a section and lands on a random one of these)
        var dp = Group("DeployPoints");
        for (int s = 0; s < SectorRect.Length; s++)
        {
            Rect r = SectorRect[s];
            Rect inner = new Rect(r.xMin + 6f, r.yMin + 6f, r.width - 12f, r.height - 12f);
            var pts = Scatter(inner, 36, 9f, (x, z) =>      // roads are fine to land on
                OnLand(x, z, 1.0f) && KeepFree(x, z, 1.6f) && !InPond(x, z, 1.6f) && LineDist(Trenches, x, z) > 2.4f &&
                !InsideBuilding(x, z, -2f) && Slope(x, z) < 22f && Raw(x, z) < 70f, 20);
            int n = 0;
            foreach (var p in pts)
            {
                var look = new Vector3(r.center.x, 0f, r.center.y);
                if ((look - new Vector3(p.x, 0f, p.y)).sqrMagnitude < 4f) look += Vector3.forward * 5f;
                AddSpawn(dp, $"Deploy_{AreaNames[s]}_{n++}", -1, s, new Vector3(p.x, 0f, p.y), look);
                Reserve(p.x, p.y, 1.2f);
            }
            if (n < 8) Debug.LogWarning($"[MansLand] only {n} deploy points in {AreaNames[s]}");
        }

        // spawn cover: two sandbag walls a few metres in front of every spawn group (HQ has its walls)
        var kc = new MeshKit();
        for (int s = -1; s < SectorRect.Length; s++)
            for (int team = 0; team < 2; team++)
            {
                var grp = all.FindAll(d => d.sector == s && d.team == team);
                if (grp.Count == 0) continue;
                Vector2 c = Vector2.zero;
                foreach (var d in grp) c += new Vector2(d.x, d.z);
                c /= grp.Count;
                if (c.y < -165f) continue;
                Vector2 fwd = (grp[0].look - c).normalized, side = new Vector2(fwd.y, -fwd.x);
                foreach (float o in new[] { -5f, 5f })
                {
                    Vector2 m = c + fwd * 6.5f + side * o;
                    if (LineDist(Trenches, m.x, m.y) < 1.5f || LineDist(Roads, m.x, m.y) < 0.5f) continue;
                    Vector2 a = m - side * 2.2f, b = m + side * 2.2f;
                    SandbagWall(kc, new Vector3(a.x, 0f, a.y), new Vector3(b.x, 0f, b.y), 6);
                }
            }
        Bk(kc, "spawn_cover", Group("SpawnCover"));

        // sector areas: rect + four walls each
        var areas = Group("SectorAreas");
        for (int s = 0; s < SectorRect.Length; s++)
        {
            Rect r = SectorRect[s];
            var a = new GameObject("Area_" + AreaNames[s]).AddComponent<SectorArea>();
            a.transform.SetParent(areas, false);
            a.transform.position = new Vector3(r.center.x, 0f, r.center.y);
            a.Index = s;
            a.Size = new Vector3(r.width, 80f, r.height);
            InvisibleWall(a.transform, "Wall_N", new Vector3(r.center.x, 25f, r.yMax + 0.5f), new Vector3(r.width + 4f, 80f, 1f));
            InvisibleWall(a.transform, "Wall_S", new Vector3(r.center.x, 25f, r.yMin - 0.5f), new Vector3(r.width + 4f, 80f, 1f));
            InvisibleWall(a.transform, "Wall_W", new Vector3(r.xMin - 0.5f, 25f, r.center.y), new Vector3(1f, 80f, r.height + 4f));
            InvisibleWall(a.transform, "Wall_E", new Vector3(r.xMax + 0.5f, 25f, r.center.y), new Vector3(1f, 80f, r.height + 4f));
        }

        // full map: the coast itself (about knee-deep water), the quay edge and the foot of the mountains
        var full = new GameObject("Area_FullMap").AddComponent<SectorArea>();
        full.transform.SetParent(areas, false);
        full.Index = -1;
        full.Size = new Vector3(TerrainSize, 80f, TerrainSize);
        var ring = new List<Vector2>();
        for (float ang = 0f; ang < 360f; ang += 1.5f) ring.Add(BoundaryPoint(ang));
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Count], d = b - a;
            if (d.sqrMagnitude < 0.01f) continue;
            var w = InvisibleWall(full.transform, "Coast_" + i, new Vector3((a.x + b.x) * 0.5f, 25f, (a.y + b.y) * 0.5f), new Vector3(1f, 80f, d.magnitude + 0.8f));
            w.transform.rotation = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
        }
    }

    static void AddSpawn(Transform parent, string name, int team, int sector, Vector3 p, Vector3 look)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        p.y = Ground(p.x, p.z) + 0.1f;
        Vector3 dir = look - p; dir.y = 0f;
        go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward));
        var ts = go.AddComponent<TeamSpawn>();
        ts.Team = team;
        ts.Sector = sector;
    }

    static void BuildLighting()
    {
        var lighting = Group("Lighting");
        var sunGo = new GameObject("Sun");
        sunGo.transform.SetParent(lighting, false);
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        sun.intensity = 1.6f;
        sun.color = new Color(1f, 0.957f, 0.898f);
        sunGo.transform.rotation = Quaternion.Euler(60f, -35f, 0f);
        RenderSettings.sun = sun;

        var tod = sunGo.AddComponent<TimeOfDayApplier>();
        var so = new SerializedObject(tod);
        so.FindProperty("_sun").objectReferenceValue = sun;
        so.ApplyModifiedPropertiesWithoutUndo();

        // one sky per time-of-day preset: MoodWare city-street panoramas, the Erbeilo moonless HDRI at night
        var skies = new Material[TimeOfDayApplier.Presets.Length];
        for (int i = 0; i < skies.Length; i++) skies[i] = SkyFor(TimeOfDayApplier.Presets[i].name);
        RenderSettings.skybox = skies[TimeOfDayApplier.DefaultIndex];
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 60f;
        RenderSettings.fogEndDistance = 650f;
        RenderSettings.fogColor = new Color(0.70f, 0.77f, 0.84f);
        RenderSettings.ambientMode = AmbientMode.Trilight;              // noon values (TimeOfDayApplier sets them at runtime)
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.84f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.56f, 0.52f);
        RenderSettings.ambientGroundColor = new Color(0.30f, 0.27f, 0.22f);
        RenderSettings.reflectionIntensity = 1f;
        DynamicGI.UpdateEnvironment();

        // one colour grade per preset; TimeOfDayApplier sets the weights (only one is 1 at a time)
        var vols = new[]
        {
            TodVolume(lighting, "Dawn", 0f, 0.25f, 12f, -2f, 15f, 4f, new Color(1f, 0.94f, 0.86f), 0.42f, 1.05f, 0.2f),
            TodVolume(lighting, "Morning", 0f, 0.15f, 10f, 0f, 5f, 0f, Color.white, 0.24f, 1.2f, 0.15f),
            TodVolume(lighting, "Noon", 1f, 0.2f, 10f, -4f, 4f, 0f, Color.white, 0.2f, 1.2f, 0.15f),
            TodVolume(lighting, "Cloudy", 0f, 0.25f, 12f, -10f, -2f, 0f, Color.white, 0.18f, 1.2f, 0.18f),
            TodVolume(lighting, "Overcast", 0f, 0.35f, 8f, -18f, -6f, 0f, new Color(0.95f, 0.97f, 1f), 0.15f, 1.2f, 0.2f),
            TodVolume(lighting, "Storm", 0f, 0.3f, 18f, -30f, -12f, 2f, new Color(0.86f, 0.9f, 0.98f), 0.24f, 1.1f, 0.3f),
            TodVolume(lighting, "Dusk", 0f, 0.25f, 14f, 0f, 22f, 6f, new Color(1f, 0.9f, 0.82f), 0.48f, 1.0f, 0.25f),
            TodVolume(lighting, "Night", 0f, NightExposure, 6f, -22f, -18f, 0f, new Color(0.86f, 0.92f, 1.05f), 0.6f, 0.9f, 0.3f),
        };
        AssetDatabase.SaveAssets();
        so = new SerializedObject(tod);
        var vp = so.FindProperty("_volumes");
        vp.arraySize = vols.Length;
        for (int i = 0; i < vols.Length; i++) vp.GetArrayElementAtIndex(i).objectReferenceValue = vols[i];
        var sp = so.FindProperty("_skies");
        sp.arraySize = skies.Length;
        for (int i = 0; i < skies.Length; i++) sp.GetArrayElementAtIndex(i).objectReferenceValue = skies[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    const string SkyDir = MansLandAssets.Store + "/Assets MOOD WARE/_MW Skybox/MAT/";

    static Material SkyFor(string preset)
    {
        string file;
        switch (preset)
        {
            case "Dawn": case "Dusk": file = "M02_pan"; break;
            case "Morning": file = "Skybox 22_pan"; break;
            case "Cloudy": file = "Skybox 21_pan"; break;
            case "Overcast": file = "Skybox 20_pan"; break;
            case "Storm": file = "Skybox 23_pan 1"; break;
            case "Night": file = null; break;
            default: file = "Skybox 17_pan"; break;
        }
        Material m = file != null ? AssetDatabase.LoadAssetAtPath<Material>(SkyDir + file + ".mat") : null;
        if (m != null) return m;
        // night (and fallback): Erbeilo's moonless HDRI as a panoramic sky
        string p = DataDir + "/MansLand_NightSky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(p);
        var hdr = AssetDatabase.LoadAssetAtPath<Texture>(MansLandAssets.Store + "/Erbeilo3D/otherTexture/moonless_golf_8k.hdr");
        bool cube = hdr is Cubemap;
        var shader = Shader.Find(cube ? "Skybox/Cubemap" : "Skybox/Panoramic");
        if (sky == null) { sky = new Material(shader); AssetDatabase.CreateAsset(sky, p); }
        sky.shader = shader;
        sky.SetTexture(cube ? "_Tex" : "_MainTex", hdr);
        sky.SetFloat("_Exposure", 0.55f);
        sky.SetFloat("_Rotation", 225f);
        sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
        EditorUtility.SetDirty(sky);
        if (file != null) Debug.LogWarning("[MansLand] sky material missing: " + file);
        return sky;
    }

    // shadows far enough for the open island, plenty of per-pixel lights for lamps / fires
    static void TuneRenderPipeline()
    {
        var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
        if (urp == null) return;
        urp.shadowDistance = 160f;
        urp.shadowCascadeCount = 4;
        urp.supportsCameraDepthTexture = true;
        urp.supportsCameraOpaqueTexture = true;
        // fires / lamps / flood lights cast soft shadows on players and props (MapLight keeps the nearest ones shadowed)
        var so = new SerializedObject(urp);
        void SetB(string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; else Debug.LogWarning("[MansLand] URP field missing " + n); }
        void SetI(string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; else Debug.LogWarning("[MansLand] URP field missing " + n); }
        SetI("m_AdditionalLightsRenderingMode", 1);          // per pixel
        SetB("m_AdditionalLightShadowsSupported", true);
        SetI("m_AdditionalLightsShadowmapResolution", 4096);
        SetI("m_AdditionalLightsShadowResolutionTierLow", 256);
        SetI("m_AdditionalLightsShadowResolutionTierMedium", 512);
        SetI("m_AdditionalLightsShadowResolutionTierHigh", 1024);
        SetB("m_SoftShadowsSupported", true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        AssetDatabase.SaveAssets();
    }

    static void BuildRuntime()
    {
        var rt = Group("Runtime");
        var nav = new GameObject("NavMesh");
        nav.transform.SetParent(rt, false);
        var surf = nav.AddComponent<NavMeshSurface>();
        surf.collectObjects = CollectObjects.All;
        surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surf.layerMask = ~(1 << 2);

        // Doors: one networked object holds every door's open / closed state.
        var doors = new GameObject("DoorSystem");
        doors.transform.SetParent(rt, false);
        doors.AddComponent<NetworkIdentity>();
        doors.AddComponent<DoorSystem>();

        // Test dummy (kept for testing, like the greybox): one per sector + full map.
        var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/PF_Dummy.prefab");
        if (dummyPrefab == null) { Debug.LogWarning("[MansLand] No Dummy prefab found - DummySpawner skipped."); return; }

        var ds = new GameObject("DummySpawner");
        ds.transform.SetParent(rt, false);
        ds.AddComponent<NetworkIdentity>();
        var spawner = ds.AddComponent<DummySpawner>();
        float[] cx = { -80f, -120f, -60f, 60f, -20f, 70f };    // full, forest, old town, port, trenches, snow pass
        float[] cz = { -2f, 100f, -2f, 18f, -74f, 112f };
        var pts = new Transform[cx.Length];
        for (int i = 0; i < cx.Length; i++)
        {
            var t = new GameObject("DummySpot_" + (i == 0 ? "Full" : AreaNames[i - 1])).transform;
            t.SetParent(ds.transform, false);
            float x = cx[i], z = cz[i];
            t.position = new Vector3(x, Ground(x, z) + 1f, z);
            t.rotation = Quaternion.Euler(0f, 90f, 0f);
            pts[i] = t;
        }
        var so = new SerializedObject(spawner);
        so.FindProperty("_dummyPrefab").objectReferenceValue = dummyPrefab;
        var arr = so.FindProperty("_perSector");
        arr.arraySize = pts.Length;
        for (int i = 0; i < pts.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = pts[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Player camera: see far enough for the big map (fog hides the end) and render the colour grade.
    static void FixPlayerCamera()
    {
        string p = "Assets/_Project/Prefabs/PF_Player.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(p) == null) return;
        var root = PrefabUtility.LoadPrefabContents(p);
        try
        {
            foreach (var cam in root.GetComponentsInChildren<Camera>(true))
            {
                cam.farClipPlane = 900f;
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }
            PrefabUtility.SaveAsPrefabAsset(root, p);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void AddToBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (list.Exists(s => s.path == ScenePath)) return;
        list.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }
}
