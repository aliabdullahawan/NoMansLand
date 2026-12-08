using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Store assets used by the map, by short key: Country House (old town / homesteads), Viking Village (huts, outpost,
// props, torches), Terrain Sample (rocks), Erbeilo (well, lamps, rocks). Only the parts the map needs.
// Each one is placed snapped to the ground; Country Houses get colour-aged material variants and some open doors.
public static partial class MansLandBuilder
{
    const string ALP = MansLandAssets.Store + "/ALP_Assets/country house01/Prefabs/";
    const string VIK = MansLandAssets.Store + "/Viking Village/Prefabs/";
    const string ERB = MansLandAssets.Store + "/Erbeilo3D/";
    const string TDR = MansLandAssets.Store + "/TerrainDemoScene_URP/Prefabs/Rocks/";

    static readonly Dictionary<string, string> StorePath = new Dictionary<string, string>
    {
        // Country House
        { "House", ALP + "House_Prefab.prefab" }, { "HouseGreen", ALP + "House_Green_Prefab.prefab" },
        // Viking buildings
        { "V_Small", VIK + "Buildings/pf_build_small_house_01.prefab" }, { "V_Straw", VIK + "Buildings/pf_build_small_house_straw_roof_01.prefab" },
        { "V_Tall", VIK + "Buildings/pf_build_small_house_tall_roof_01.prefab" }, { "V_Big1", VIK + "Buildings/pf_build_bighouse_01.prefab" },
        { "V_Big2", VIK + "Buildings/pf_build_bighouse_02.prefab" }, { "V_Barracks", VIK + "Buildings/pf_build_barracks_01.prefab" },
        { "V_BarracksS", VIK + "Buildings/pf_build_barracks_single_01.prefab" }, { "V_Storage", VIK + "Buildings/pf_build_storage_01.prefab" },
        { "V_BigStorage", VIK + "Buildings/pf_build_big_storage_01.prefab" }, { "V_Smith", VIK + "Buildings/pf_build_blacksmith_01.prefab" },
        { "V_Tower", VIK + "Buildings/pf_build_tower_01.prefab" }, { "V_WallCorner", VIK + "Buildings/pf_build_wall_corner_01.prefab" },
        { "V_WallPanel", VIK + "Buildings/pf_build_wall_panel_01.prefab" }, { "V_Gate", VIK + "Buildings/pf_build_gate_01.prefab" },
        { "V_Crane", VIK + "Buildings/pf_build_crane_01.prefab" }, { "V_Boat1", VIK + "Buildings/pf_build_boat_01.prefab" },
        { "V_Boat2", VIK + "Buildings/pf_build_boat_02.prefab" },
        // Viking props
        { "V_Barrel", VIK + "Props/pf_barrel_01.prefab" }, { "V_BarrelFish", VIK + "Props/pf_barrel_fish_01.prefab" },
        { "V_Barrels1", VIK + "Props/pf_barrels_01.prefab" }, { "V_Barrels2", VIK + "Props/pf_barrels_02.prefab" },
        { "V_Boulder", VIK + "Props/pf_boulder_01.prefab" }, { "V_BoulderS", VIK + "Props/pf_boulder_01_040.prefab" },
        { "V_BoulderL", VIK + "Props/pf_boulder_01_150.prefab" }, { "V_Buckets", VIK + "Props/pf_buckets_01.prefab" },
        { "V_Fence1", VIK + "Props/pf_fence_01.prefab" }, { "V_Fence1T", VIK + "Props/pf_fence_01_tripple.prefab" },
        { "V_Fence2", VIK + "Props/pf_fence_02.prefab" }, { "V_Fence2D", VIK + "Props/pf_fence_02_double.prefab" },
        { "V_Fence2Q", VIK + "Props/pf_fence_02_quad.prefab" }, { "V_FishStick", VIK + "Props/pf_fish_stick_01.prefab" },
        { "V_LogPile", VIK + "Props/pf_logpile_01.prefab" }, { "V_Menhir1", VIK + "Props/pf_menhir_01.prefab" },
        { "V_Menhir2", VIK + "Props/pf_menhir_02.prefab" }, { "V_PlankPile1", VIK + "Props/pf_plankpile_01.prefab" },
        { "V_PlankPile3", VIK + "Props/pf_plankpile_03.prefab" }, { "V_Scaffold", VIK + "Props/pf_scaffold_01.prefab" },
        { "V_Shed1", VIK + "Props/pf_shed_01.prefab" }, { "V_Shed2", VIK + "Props/pf_shed_02.prefab" },
        { "V_Shield1", VIK + "Props/pf_shield_01.prefab" }, { "V_TorchStick", VIK + "Props/pf_torch_stick_01.prefab" },
        { "V_WallLogs", VIK + "Props/pf_wall_logs_04.prefab" }, { "V_Rune", VIK + "Props/pf_rune_01.prefab" },
        { "V_SkullStick", VIK + "Props/pf_skull_stick_01.prefab" }, { "V_Pillar", VIK + "Props/pf_pillar_04.prefab" },
        // Terrain Sample rocks
        { "R_OverA", TDR + "Rock_Overgrown_A.prefab" }, { "R_OverB", TDR + "Rock_Overgrown_B.prefab" },
        { "R_OverC", TDR + "Rock_Overgrown_C.prefab" }, { "R_OverD", TDR + "Rock_Overgrown_D.prefab" },
        { "R_A2", TDR + "Rock_A_02.prefab" }, { "R_C2", TDR + "Rock_C_02.prefab" }, { "R_D", TDR + "Rock_D.prefab" },
        // Erbeilo
        { "E_Well", ERB + "Houses/Well.prefab" }, { "E_WellStone", ERB + "3D Model/Well/Prefab/well_stone.prefab" },
        { "E_WoodLamp", ERB + "3D Model/Lamp/Prefab/WoodLamp.prefab" }, { "E_Lantern", ERB + "3D Model/Lamp/Prefab/lantern.prefab" },
        { "E_StoneLantern", ERB + "3D Model/Lamp/Prefab/Stone_Lantern_Mossy.prefab" }, { "E_Rock", ERB + "3D Model/Rock/Prefab/Rock.prefab" },
        { "E_Cliff", ERB + "3D Model/Rock/Prefab/Cliff.prefab" }, { "E_RockyStair", ERB + "3D Model/Stair/Prefab/Rocky_Stair.prefab" },
    };

    // footprint (x, z) in metres at scale 1 (from the asset survey)
    static readonly Dictionary<string, Vector2> StoreFP = new Dictionary<string, Vector2>
    {
        { "House", new Vector2(14.8f, 12.6f) }, { "HouseGreen", new Vector2(14.8f, 12.6f) },
        { "V_Small", new Vector2(10.2f, 8.4f) }, { "V_Straw", new Vector2(10.2f, 8.5f) }, { "V_Tall", new Vector2(12.8f, 10.3f) },
        { "V_Big1", new Vector2(10.5f, 10.9f) }, { "V_Big2", new Vector2(10.6f, 8.9f) }, { "V_Barracks", new Vector2(9.7f, 13.5f) },
        { "V_BarracksS", new Vector2(9.9f, 8.1f) }, { "V_Storage", new Vector2(4f, 9f) }, { "V_BigStorage", new Vector2(18.5f, 24.6f) },
        { "V_Smith", new Vector2(24.9f, 18.2f) }, { "V_Tower", new Vector2(4.4f, 4.1f) }, { "V_Crane", new Vector2(6.4f, 13.8f) },
    };

    static Vector2 StoreFootprint(string key) => StoreFP.TryGetValue(key, out var v) ? v : new Vector2(3f, 3f);

    static readonly Dictionary<string, GameObject> StoreCache = new Dictionary<string, GameObject>();

    static GameObject StorePrefab(string key)
    {
        if (StoreCache.TryGetValue(key, out var pf) && pf != null) return pf;
        if (!StorePath.TryGetValue(key, out var path)) { Debug.LogWarning("[MansLand] unknown store key " + key); return null; }
        pf = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (pf == null) Debug.LogWarning("[MansLand] missing store prefab " + path);
        return StoreCache[key] = pf;
    }

    static Bounds WorldBounds(GameObject go)
    {
        bool any = false; var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // Places a store prefab. center: shift so the visual footprint is centred on (x, z) and sit it on the lowest corner.
    static GameObject SP(string key, float x, float z, float yaw, float scale, Transform parent,
                         float sink = 0f, float tilt = 0f, bool center = false, bool collide = false)
    {
        var pf = StorePrefab(key);
        if (pf == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        Quaternion rot = Quaternion.Euler(tilt != 0f ? Rf(-tilt, tilt) : 0f, yaw, tilt != 0f ? Rf(-tilt, tilt) : 0f);
        go.transform.SetPositionAndRotation(new Vector3(x, Ground(x, z) - sink * scale, z), rot);
        go.transform.localScale = Vector3.one * scale;
        if (center)
        {
            var b = WorldBounds(go);
            Vector3 shift = new Vector3(x - b.center.x, 0f, z - b.center.z);
            float gy = Ground(x, z);
            foreach (var c in new[] { new Vector2(b.min.x, b.min.z), new Vector2(b.max.x, b.min.z), new Vector2(b.min.x, b.max.z), new Vector2(b.max.x, b.max.z) })
                gy = Mathf.Min(gy, Ground(c.x + shift.x, c.y + shift.z));
            go.transform.position = new Vector3(go.transform.position.x + shift.x, gy - sink * scale, go.transform.position.z + shift.z);
        }
        if (collide) AddMeshColliders(go);
        // store prefabs ship HDRP-unit lights (e.g. Erbeilo lantern = 43,703) that blow URP out to white;
        // the map adds its own tuned MapLight lights, so the built-in ones are switched off
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        return go;
    }

    static void AddMeshColliders(GameObject go)
    {
        if (go.GetComponentInChildren<Collider>() != null) return;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null && mf.GetComponent<LODGroup>() == null)
            {
                // only LOD0 (or meshes outside a LODGroup)
                var lg = mf.GetComponentInParent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    bool lod0 = false;
                    if (lods.Length > 0) foreach (var r in lods[0].renderers) if (r != null && r.gameObject == mf.gameObject) lod0 = true;
                    if (!lod0) continue;
                }
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
    }

    // ------------------------------------------------------------------ Country House: front door direction, aged variants, open doors
    static readonly Dictionary<string, float> FrontYawCache = new Dictionary<string, float>();

    // yaw (degrees) of the side of the prefab that has the outside door, measured in the prefab's own space
    static float FrontYaw(string key)
    {
        if (FrontYawCache.TryGetValue(key, out float y)) return y;
        y = 0f;
        var pf = StorePrefab(key);
        if (pf != null)
        {
            var tmp = (GameObject)PrefabUtility.InstantiatePrefab(pf);
            tmp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var b = WorldBounds(tmp);
            float best = -1f; Vector3 bestV = Vector3.forward;
            foreach (Transform t in tmp.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                Vector3 v = t.position - b.center; v.y = 0f;
                // how close to the outside wall (normalised by the half extents)
                float sx = Mathf.Abs(v.x) / Mathf.Max(0.1f, b.extents.x), sz = Mathf.Abs(v.z) / Mathf.Max(0.1f, b.extents.z);
                float s = Mathf.Max(sx, sz);
                if (s > best) { best = s; bestV = sx > sz ? new Vector3(Mathf.Sign(v.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z)); }
            }
            y = Mathf.Atan2(bestV.x, bestV.z) * Mathf.Rad2Deg;
            Object.DestroyImmediate(tmp);
        }
        return FrontYawCache[key] = y;
    }

    // 0 = original, 1 = warm aged plaster, 2 = grey weathered, 3 = dark old wood, 4 = sun-bleached (desert)
    static readonly Color[] AgeTint =
    {
        Color.white, new Color(1f, 0.9f, 0.78f), new Color(0.82f, 0.84f, 0.86f), new Color(0.72f, 0.67f, 0.62f), new Color(1.08f, 0.98f, 0.84f),
    };

    static readonly Dictionary<(Material, int), Material> VariantCache = new Dictionary<(Material, int), Material>();

    static Material Variant(Material m, int tint)
    {
        if (m == null || tint <= 0 || tint >= AgeTint.Length) return m;
        string ln = m.name.ToLowerInvariant();
        if (ln.Contains("glass") || ln.Contains("window") || ln.Contains("leaf") || ln.Contains("foliage")) return m;
        if (VariantCache.TryGetValue((m, tint), out var v) && v != null) return v;
        string dir = DataDir + "/Variants";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(DataDir, "Variants");
        string p = $"{dir}/{Safe(m.name)}_age{tint}.mat";
        v = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (v == null) { v = new Material(m); AssetDatabase.CreateAsset(v, p); }
        else v.CopyPropertiesFromMaterial(m);
        Color tc = AgeTint[tint];
        foreach (var prop in new[] { "_BaseColor", "_Color" })
            if (v.HasProperty(prop)) { Color c = m.GetColor(prop); v.SetColor(prop, new Color(c.r * tc.r, c.g * tc.g, c.b * tc.b, c.a)); }
        if (v.HasProperty("_Smoothness")) v.SetFloat("_Smoothness", m.GetFloat("_Smoothness") * 0.8f);
        EditorUtility.SetDirty(v);
        return VariantCache[(m, tint)] = v;
    }

    static void AgeVariant(GameObject go, int tint)
    {
        if (tint <= 0) return;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Variant(mats[i], tint);
            r.sharedMaterials = mats;
        }
    }

    // Country House door leaves ("Door01_pr", "Door03_pr (1)", ...): each gets a Door component (hinge on the edge
    // nearest its pivot, swinging inwards), a box collider to click / bump into, and a stable id for DoorSystem.
    static int _doorId;

    static bool IsDoorName(string n) => n.Length > 4 && n.StartsWith("Door", System.StringComparison.OrdinalIgnoreCase) && char.IsDigit(n[4]);

    static void SetupDoors(GameObject house, float openChance)
    {
        Vector3 houseC = WorldBounds(house).center;
        foreach (Transform t in house.GetComponentsInChildren<Transform>(true))
        {
            if (t == house.transform || !IsDoorName(t.name)) continue;
            if (t.parent != null && IsDoorName(t.parent.name)) continue;
            var mfs = t.GetComponentsInChildren<MeshFilter>(true);
            if (mfs.Length == 0) continue;

            // bounds in the door's own space
            bool any = false; var lb = new Bounds();
            foreach (var mf in mfs)
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    var lp = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { lb = new Bounds(lp, Vector3.zero); any = true; } else lb.Encapsulate(lp);
                }
            }
            if (!any || lb.size.y < 0.5f) continue;

            // width runs along local X or Z; hinge on the edge nearest the pivot
            bool alongX = lb.size.x >= lb.size.z;
            float lo = alongX ? lb.min.x : lb.min.z, hi = alongX ? lb.max.x : lb.max.z;
            float edge = Mathf.Abs(lo) <= Mathf.Abs(hi) ? lo : hi;
            Vector3 hinge = alongX ? new Vector3(edge, lb.center.y, lb.center.z) : new Vector3(lb.center.x, lb.center.y, edge);

            // swing inwards: the sign that brings the leaf's centre closer to the house centre
            Vector3 hw = t.TransformPoint(hinge), cw = t.TransformPoint(lb.center);
            Vector3 plus = hw + Quaternion.AngleAxis(90f, t.up) * (cw - hw), minus = hw + Quaternion.AngleAxis(-90f, t.up) * (cw - hw);
            float sign = Flat2(plus - houseC) <= Flat2(minus - houseC) ? 1f : -1f;

            // own collider instead of whatever the prefab had (disabled, so the prefab instance stays intact)
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = lb.center;
            box.size = new Vector3(Mathf.Max(lb.size.x, 0.08f), lb.size.y, Mathf.Max(lb.size.z, 0.08f));

            var door = t.gameObject.AddComponent<Door>();
            door.id = _doorId++;
            door.hingeLocal = hinge;
            door.openAngle = 95f * sign;
            door.startOpen = Chance(openChance);

            foreach (Transform c in t.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(c.gameObject, 0);   // moving: no static batching / navmesh-static
        }
    }

    static float Flat2(Vector3 v) => v.x * v.x + v.z * v.z;

    static void BuildStoreBuildings()
    {
        foreach (var b in StoreBuildings)
        {
            var parent = Sub(SectorOf(b.x, b.z), b.group);
            float yaw = b.face ? b.yaw - FrontYaw(b.key) : b.yaw;
            var go = SP(b.key, b.x, b.z, yaw, b.scale, parent, 0f, 0f, true, true);
            if (go == null) continue;
            AgeVariant(go, b.tint);
            if (b.key.StartsWith("House")) SetupDoors(go, 0.35f);
            Placed.Add((b, go));
        }
    }

    // ------------------------------------------------------------------ lights from store props
    // Viking torch on a stick: wooden stick + flames + flickering fire light (casts shadows when near the camera).
    static void TorchStick(Transform parent, float x, float z)
    {
        var go = SP("V_TorchStick", x, z, Rf(0f, 360f), 1f, parent, -1.25f, 3f);
        if (go == null) return;
        var b = WorldBounds(go);
        Vector3 top = new Vector3(b.center.x, b.max.y + 0.05f, b.center.z);
        var f = Flames(go.transform, top, 0.38f);
        var s = Smoke(go.transform, top + Vector3.up * 0.5f, 0.25f, 0.2f);
        AddLight(go.transform, "TorchLight", top + Vector3.up * 0.35f, LightType.Point, FireColor, 3.2f, 9f, MapLight.Kind.Fire, null, 0f, null, new[] { f, s });
        if (go.GetComponentInChildren<Collider>() == null) { var c = go.AddComponent<CapsuleCollider>(); c.radius = 0.12f; c.height = 3f; c.center = Vector3.up * 0.2f; }
    }

    // Erbeilo wooden lamp post (old town, forest paths)
    static void WoodLamp(Transform parent, float x, float z, float yaw)
    {
        var go = SP("E_WoodLamp", x, z, yaw, 1.25f, parent);
        if (go == null) return;
        AddMeshColliders(go);
        Vector3 head = TopPoint(go, 0.5f) - Vector3.up * 0.45f;
        var glow = GlowBall(go.transform, head, 0.16f, _glowMat);
        float h = head.y - Ground(x, z);
        var l = AddLight(go.transform, "LampLight", head, LightType.Point, LampColor, WoodLampIntensity(h), WoodLampRange(h), MapLight.Kind.Lamp, glow);
        l.GetComponent<MapLight>().castShadows = false;   // the light sits inside the lamp box: its own shadow would black it out
    }

    // the light of the tall Erbeilo post is ~4.5 m up: about 0.8 lux-ish on the ground below it (the moon gives ~0.27)
    static float WoodLampIntensity(float h) => Mathf.Clamp(0.8f * h * h, 3.2f, 24f);
    static float WoodLampRange(float h) => Mathf.Max(12f, h * 3.6f);

    // Erbeilo hanging lantern (porches, camps)
    static void StoreLantern(Transform parent, Vector3 pos)
    {
        var go = SP("E_Lantern", pos.x, pos.z, Rf(0f, 360f), 0.7f, parent);
        if (go == null) { Lantern(parent, pos); return; }
        go.transform.position = pos;
        var glow = GlowBall(go.transform, pos + Vector3.up * 0.1f, 0.12f, _glowMat);
        var l = AddLight(go.transform, "LanternLight", pos + Vector3.up * 0.1f, LightType.Point, new Color(1f, 0.7f, 0.4f), 2.6f, 9f, MapLight.Kind.Lantern, glow);
        l.GetComponent<MapLight>().castShadows = false;
    }
}
