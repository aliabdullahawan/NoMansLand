using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Night lights for the homes and for the roads between the towns, added to the saved map without rebuilding it
// (Mans Land/Add Home And Road Lights; re-running replaces what it added before):
//  - every home gets a lantern on an iron wall bracket: Country Houses beside the front door, Viking huts on the wall
//    that faces their camp fire / the village square / the road, found by casting rays at the real wall meshes;
//    homes that already have a lantern there keep it;
//  - wooden lamp posts along the roads outside the old town and the port (those streets have their own lamps).
// All of them are MapLight lanterns / lamps: dark by day, on from dusk (the same on every client: they are part of
// the map scene). The same menu also sets the night colour grade's exposure (NightExposure).
public static partial class MansLandBuilder
{
    // homes = store buildings people live / work in (not towers, cranes, walls)
    static readonly HashSet<string> HomeKeys = new HashSet<string>
        { "House", "HouseGreen", "V_Small", "V_Straw", "V_Tall", "V_Big1", "V_Big2", "V_Barracks", "V_BarracksS", "V_Storage", "V_BigStorage", "V_Smith" };

    public const float NightExposure = 1.09f;            // night colour grade post exposure (was 0.95: +10 % brighter)
    const float OuterLampSpacing = 24f;                   // metres between lamp posts on the country roads
    const float WallLanternIntensity = 3f, WallLanternRange = 11f;
    static readonly Color WallLanternColor = new Color(1f, 0.72f, 0.42f);

    static readonly Vector2 OutpostC = new Vector2(96f, 124f);   // snow pass outpost (PlanLayout: ox, oz)

    [MenuItem("Tools/NoMansLand/Mans Land/Add Home And Road Lights")]
    public static void AddHomeAndRoadLights()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.name != "Man's Land") scene = EditorSceneManager.OpenScene(ScenePath);
        T = Terrain.activeTerrain;
        var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "MansLand");
        if (T == null || root == null) { Debug.LogError("[MansLand] no terrain / MansLand root in the open scene"); return; }
        Root = root.transform;

        // the map plan (roads, buildings, camps) is deterministic: re-plan it to know where things face
        R = new System.Random(Seed);
        Keep.Clear(); Flat.Clear();
        PlanLayout();
        R = new System.Random(Seed + 101);
        MakeFxMaterials();

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t != null && (t.name == "HomeLanterns" || t.name == "OuterRoadLamps")) Object.DestroyImmediate(t.gameObject);
        string report = HomeAndRoadLights() + "; " + FixLampHeads();
        bool night = SetNightExposure(NightExposure);

        // the saved scene shows the default sky's lights (as BuildScene leaves them)
        float dark = TimeOfDayApplier.Presets[TimeOfDayApplier.DefaultIndex].darkness;
        foreach (var ml in Object.FindObjectsByType<MapLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var l = ml.GetComponent<Light>();
            float f = MapLight.Factor(ml.kind, dark);
            l.enabled = f > 0.01f; l.intensity = ml.baseIntensity * f;
            if (ml.glow != null) ml.glow.enabled = l.enabled;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[MansLand] {report}; night exposure {(night ? NightExposure.ToString("0.00") : "not found")}; " +
                  $"map lights now {Object.FindObjectsByType<MapLight>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length}");
    }

    // wall lanterns on the homes + lamp posts on the country roads (BuildScene calls this too, after the zip lines)
    static string HomeAndRoadLights()
    {
        Physics.SyncTransforms();
        var all = Object.FindObjectsByType<MapLight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var lamps = all.Select(l => l.transform.position).ToList();                                       // every light
        var lanterns = all.Where(l => l.kind == MapLight.Kind.Lamp || l.kind == MapLight.Kind.Lantern)
                          .Select(l => l.transform.position).ToList();                                     // lamps + lanterns
        int homes = HomeLanterns(lanterns, lamps, out int kept, out int failed);
        int posts = OuterRoadLamps(lamps, out var perRoad);
        return $"home lanterns: {homes} added, {kept} homes already lit, {failed} without a free wall; road lamps: {posts} ({string.Join(", ", perRoad)})";
    }

    // ------------------------------------------------------------------ homes
    static int HomeLanterns(List<Vector3> lanterns, List<Vector3> lamps, out int kept, out int failed)
    {
        kept = failed = 0; int posts = 0;
        var keyOf = new Dictionary<string, string>();
        foreach (var k in HomeKeys) if (StorePath.TryGetValue(k, out var p)) keyOf[p] = k;
        var inst = new List<(string key, GameObject go, Vector3 c)>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) continue;
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
            if (path != null && keyOf.TryGetValue(path, out var key)) inst.Add((key, t.gameObject, WorldBounds(t.gameObject).center));
        }

        int n = 0;
        var used = new HashSet<GameObject>();
        foreach (var sb in StoreBuildings)
        {
            if (!HomeKeys.Contains(sb.key)) continue;
            var m = inst.Where(i => i.key == sb.key && !used.Contains(i.go))
                        .OrderBy(i => (new Vector2(i.c.x, i.c.z) - new Vector2(sb.x, sb.z)).sqrMagnitude).FirstOrDefault();
            if (m.go == null || (new Vector2(m.c.x, m.c.z) - new Vector2(sb.x, sb.z)).magnitude > 4f) continue;
            used.Add(m.go);

            Vector3 c = m.c;
            bool house = sb.key.StartsWith("House");
            if (house)
            {
                // Country Houses (old town, homesteads) already have a lantern or lamp post at the front
                var hb = WorldBounds(m.go); hb.Expand(new Vector3(5f, 40f, 5f));
                if (lanterns.Any(l => hb.Contains(l))) { kept++; continue; }
            }
            Vector3 front = HomeFront(sb, c);
            Vector3? door = null; float doorHalf = 0.5f;
            if (house) door = FrontDoor(m.go, c, front, out doorHalf);
            if (!FindWall(m.go, c, front, door, doorHalf, out Vector3 wall, out Vector3 normal))
            {
                // low thatch down to the ground, open sheds: a lamp post in front instead
                if (HomePost(m.go, c, front, lamps)) { n++; posts++; } else { failed++; Debug.Log($"[MansLand] no place for a lantern at {m.go.name} ({sb.group})"); }
                continue;
            }
            Vector3 spot = wall + normal * 0.45f;
            if (lanterns.Any(l => (l - spot).sqrMagnitude < 4.5f * 4.5f)) { kept++; continue; }

            int sector = SectorOf(c.x, c.z);
            var par = LightsGroup(sector, "HomeLanterns");
            WallLantern(par, wall, normal);
            lamps.Add(spot); lanterns.Add(spot);
            n++;
        }
        if (posts > 0) Debug.Log($"[MansLand] {posts} homes got a lamp post (no wall for a lantern)");
        return n;
    }

    // a wooden lamp post 1.5 .. 3 m in front of the home (turning round it until a free spot is found)
    static bool HomePost(GameObject go, Vector3 c, Vector3 front, List<Vector3> lamps)
    {
        var b = WorldBounds(go);
        foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f })
            foreach (float gap in new[] { 1.6f, 2.6f })
            {
                Vector3 dir = Quaternion.Euler(0f, turn, 0f) * front;
                float half = Mathf.Abs(dir.x) * b.extents.x + Mathf.Abs(dir.z) * b.extents.z;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                Vector3 p = c + dir * (half + gap) + side * 1.6f;
                if (!OnLand(p.x, p.z, 1f) || InPond(p.x, p.z, 0.5f) || Slope(p.x, p.z) > 20f) continue;
                if (LineDist(Roads, p.x, p.z) < 0.6f) continue;
                Vector3 g = new Vector3(p.x, Ground(p.x, p.z), p.z);
                if (Physics.OverlapSphere(g + Vector3.up * 1.4f, 0.8f).Any(col => !(col is TerrainCollider) && !col.isTrigger)) continue;
                float yaw = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
                var par = LightsGroup(SectorOf(p.x, p.z), "HomeLanterns");
                WoodLamp(par, p.x, p.z, yaw);
                Physics.SyncTransforms();
                lamps.Add(g + Vector3.up * 3f);
                return true;
            }
        return false;
    }

    // which way the lantern side of a home faces (world, flat): the front door of a Country House, else the camp fire,
    // village square, outpost yard or nearest road the hut stands by
    static Vector3 HomeFront(StoreB sb, Vector3 c)
    {
        Vector2 here = new Vector2(c.x, c.z);
        Vector2 dir;
        if (sb.key.StartsWith("House")) dir = Dir(sb.yaw);
        else if (sb.group == "Desert") dir = OasisC - here;
        else if (Camps.Count > 0 && Camps.Min(k => (new Vector2(k.x, k.y) - here).magnitude) < 26f)
        {
            var k = Camps.OrderBy(q => (new Vector2(q.x, q.y) - here).sqrMagnitude).First();
            dir = new Vector2(k.x, k.y) - here;
        }
        else if (sb.group == "SnowPass" && (OutpostC - here).magnitude < 45f) dir = OutpostC - here;
        else dir = NearestRoadPoint(here) - here;
        if (dir.sqrMagnitude < 0.01f) dir = Dir(sb.yaw);
        dir.Normalize();
        return new Vector3(dir.x, 0f, dir.y);
    }

    // the door leaf nearest the front wall (centre, world) and its half width
    static Vector3? FrontDoor(GameObject go, Vector3 c, Vector3 front, out float half)
    {
        half = 0.5f; Vector3? best = null; float bestOut = float.MinValue;
        foreach (var d in go.GetComponentsInChildren<Door>(true))
        {
            var bc = d.GetComponent<BoxCollider>();
            if (bc == null) continue;
            Vector3 dc = d.transform.TransformPoint(bc.center);
            float o = Vector3.Dot(dc - c, front);
            if (o <= bestOut) continue;
            bestOut = o; best = dc;
            Vector3 s = Vector3.Scale(bc.size, d.transform.lossyScale);
            half = 0.5f * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
        }
        return best;
    }

    static Vector2 NearestRoadPoint(Vector2 p)
    {
        Vector2 best = p + Vector2.up; float bd = float.MaxValue;
        foreach (var l in Roads)
        {
            float d = l.Dist(p, out float s);
            if (d < bd) { bd = d; best = l.At(s, out _); }
        }
        return best;
    }

    // ------------------------------------------------------------------ wall search
    static readonly List<MeshCollider> _probe = new List<MeshCollider>();

    // temporary mesh colliders on the visible (LOD0) meshes of a building, so rays hit the real walls
    static void ProbeOn(GameObject go)
    {
        ProbeOff();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
            if (mf.GetComponentInParent<Door>() != null) continue;                 // door leaves swing open in game
            var lg = mf.GetComponentInParent<LODGroup>();
            if (lg != null)
            {
                var lods = lg.GetLODs();
                if (lods.Length > 0 && !lods[0].renderers.Contains(mr)) continue;
            }
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            _probe.Add(mc);
        }
        Physics.SyncTransforms();
    }

    static void ProbeOff()
    {
        foreach (var c in _probe) if (c != null) Object.DestroyImmediate(c);
        _probe.Clear();
    }

    static bool ProbeRay(Vector3 o, Vector3 d, float max, out RaycastHit best)
    {
        best = default; bool any = false; float bd = max;
        var ray = new Ray(o, d);
        foreach (var c in _probe)
            if (c != null && c.Raycast(ray, out var h, bd)) { best = h; bd = h.distance; any = true; }
        return any;
    }

    // material name of the hit triangle (windows / glass are no place for a lantern)
    static string HitMaterial(RaycastHit h)
    {
        var mc = h.collider as MeshCollider;
        var mr = mc != null ? mc.GetComponent<MeshRenderer>() : null;
        if (mc == null || mr == null || mc.sharedMesh == null) return "";
        var mesh = mc.sharedMesh; int idx = h.triangleIndex * 3;
        var mats = mr.sharedMaterials;
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            var sd = mesh.GetSubMesh(s);
            if (idx >= sd.indexStart && idx < sd.indexStart + sd.indexCount)
                return s < mats.Length && mats[s] != null ? mats[s].name.ToLowerInvariant() : "";
        }
        return "";
    }

    // A point on an outside wall facing about `front`, 1.9 .. 2.5 m above the ground, with room for the bracket and
    // the lantern (no roof, sill or beam in the way). Country Houses: beside the front door.
    static bool FindWall(GameObject go, Vector3 c, Vector3 front, Vector3? door, float doorHalf, out Vector3 wall, out Vector3 normal)
    {
        wall = normal = Vector3.zero;
        ProbeOn(go);
        try
        {
            var b = WorldBounds(go);
            float reach = new Vector2(b.extents.x, b.extents.z).magnitude + 3f;
            float[] turns = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f, 150f, -150f, 180f };
            float[] lats = { 0f, 1.1f, -1.1f, 2.2f, -2.2f };
            float[] heights = { 2.5f, 2.3f, 2.1f, 1.9f };
            foreach (float turn in turns)
            {
                Vector3 dir = Quaternion.Euler(0f, turn, 0f) * front;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                float halfAlong = Mathf.Abs(dir.x) * b.extents.x + Mathf.Abs(dir.z) * b.extents.z;
                // beside the door (either side), else along the wall from its middle
                var offs = new List<float>();
                Vector3 basePt = c;
                if (door.HasValue && turn == 0f)
                {
                    basePt = door.Value;
                    foreach (float s in new[] { 1f, -1f }) { offs.Add(s * (doorHalf + 0.55f)); offs.Add(s * (doorHalf + 1.1f)); }
                }
                else offs.AddRange(lats);
                foreach (float lat in offs)
                    foreach (float h in heights)
                    {
                        Vector3 o = basePt + side * lat + dir * reach;
                        Vector3 start = new Vector3(o.x, Ground(o.x, o.z) + h, o.z);   // height checked again at the wall foot
                        if (!ProbeRay(start, -dir, reach * 2f, out var hit)) continue;
                        if (Mathf.Abs(hit.normal.y) > 0.25f || Vector3.Dot(hit.normal, dir) < 0.55f) continue;   // roof / slanted
                        if (Vector3.Dot(hit.point - c, dir) < halfAlong * 0.5f) continue;                          // through a window or door hole
                        float foot = Ground(hit.point.x, hit.point.z);
                        float above = hit.point.y - foot;
                        if (above < 1.85f || above > 2.75f) continue;
                        string mat = HitMaterial(hit);
                        if (mat.Contains("glass") || mat.Contains("window")) continue;
                        Vector3 n = hit.normal; n.y = 0f; n.Normalize();
                        Vector3 lan = hit.point + n * 0.45f;
                        // room for the arm (0.5 m out), the lantern below it and a little above it
                        if (ProbeRay(hit.point + n * 0.06f + Vector3.up * 0.02f, n, 0.55f, out _)) continue;
                        if (ProbeRay(lan, Vector3.down, 0.7f, out _) || ProbeRay(lan, Vector3.up, 0.25f, out _)) continue;
                        if (ProbeRay(lan + side * 0.25f, -side, 0.5f, out _)) continue;
                        wall = hit.point; normal = n;
                        return true;
                    }
            }
            return false;
        }
        finally { ProbeOff(); }
    }

    // ------------------------------------------------------------------ the lantern
    static Material _ironMat;

    static void WallLantern(Transform parent, Vector3 wall, Vector3 n)
    {
        if (_ironMat == null) _ironMat = AssetDatabase.LoadAssetAtPath<Material>(GenMatDir + "/M_RustyMetal.mat");
        if (_ironMat == null) _ironMat = AssetDatabase.LoadAssetAtPath<Material>(GenMatDir + "/M_Cont_Frame.mat");
        var root = new GameObject("WallLantern").transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(wall, Quaternion.LookRotation(n, Vector3.up));

        // iron bracket (local: +z out of the wall): wall plate, arm, brace, hook
        IronPart(root, new Vector3(0f, -0.08f, 0.012f), new Vector3(0.09f, 0.32f, 0.024f), Quaternion.identity);
        IronPart(root, new Vector3(0f, 0f, 0.26f), new Vector3(0.03f, 0.03f, 0.52f), Quaternion.identity);
        Vector3 a = new Vector3(0f, -0.22f, 0.02f), e = new Vector3(0f, -0.01f, 0.3f);
        IronPart(root, (a + e) * 0.5f, new Vector3(0.022f, 0.022f, (e - a).magnitude), Quaternion.LookRotation(e - a));
        Vector3 hookTop = new Vector3(0f, -0.015f, 0.45f);
        IronPart(root, hookTop + new Vector3(0f, -0.04f, 0f), new Vector3(0.012f, 0.08f, 0.012f), Quaternion.identity);

        // the lantern hangs from the hook
        Vector3 hook = root.TransformPoint(hookTop + new Vector3(0f, -0.08f, 0f));
        var lan = SP("E_Lantern", hook.x, hook.z, Quaternion.LookRotation(n).eulerAngles.y, 0.7f, root);
        Vector3 glowAt = hook + Vector3.down * 0.18f;
        if (lan != null)
        {
            var lb = WorldBounds(lan);
            lan.transform.position += new Vector3(hook.x - lb.center.x, hook.y - lb.max.y, hook.z - lb.center.z);
            foreach (var r in lan.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; }
            glowAt = WorldBounds(lan).center;
        }
        var glow = GlowBall(root, glowAt, 0.1f, _glowMat);
        // the light sits a metre out from the wall: a soft wash on the wall instead of a blown-out spot, and the
        // ground in front of the door gets the pool of light
        Vector3 lp = glowAt + n * 0.6f - Vector3.up * 0.1f;
        AddLight(root, "LanternLight", lp, LightType.Point, WallLanternColor, WallLanternIntensity, WallLanternRange, MapLight.Kind.Lantern, glow);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.GetComponent<Light>() == null)
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
    }

    static void IronPart(Transform root, Vector3 pos, Vector3 size, Quaternion rot)
    {
        var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(p.GetComponent<Collider>());
        p.name = "Bracket";
        p.transform.SetParent(root, false);
        p.transform.localPosition = pos; p.transform.localRotation = rot; p.transform.localScale = size;
        var r = p.GetComponent<MeshRenderer>();
        if (_ironMat != null) r.sharedMaterial = _ironMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ country roads
    static int OuterRoadLamps(List<Vector3> lamps, out List<string> perRoad)
    {
        perRoad = new List<string>();
        var trees = new List<Vector2>();
        var td = T.terrainData;
        foreach (var ti in td.treeInstances)
            trees.Add(new Vector2(T.transform.position.x + ti.position.x * td.size.x, T.transform.position.z + ti.position.z * td.size.z));
        int n = 0;
        for (int ri = 0; ri < Roads.Count; ri++)
        {
            var rd = Roads[ri];
            int side = ri % 2 == 0 ? 1 : -1, here = 0;
            for (float s = 10f; s < rd.Length - 5f; s += OuterLampSpacing, side = -side)
            {
                Vector2 c = rd.At(s, out Vector2 tg);
                foreach (int sd in new[] { side, -side })                // the other side of the road if this one is blocked
                {
                    Vector2 nn = new Vector2(-tg.y, tg.x) * sd;
                    Vector2 p = c + nn * (rd.HalfWidth + 1.4f);
                    var zn = Zones(p.x, p.y);
                    if (zn.T >= 0.45f || zn.P >= 0.45f) { Why("town/port"); break; }      // town / port streets: RoadLamps lights them
                    if (zn.S >= 0.5f) { Why("battlefield"); break; }                     // no lamps on the battlefield
                    if (!OnLand(p.x, p.y, 1f) || InPond(p.x, p.y, 0.5f)) { Why("water"); continue; }
                    if (LineDist(Roads, p.x, p.y) < 0.9f || LineDist(Trenches, p.x, p.y) < 2f) { Why("road/trench"); continue; }
                    if (Slope(p.x, p.y) > 22f) { Why("slope"); continue; }
                    Vector3 g = new Vector3(p.x, Ground(p.x, p.y), p.y);
                    if (lamps.Any(l => (new Vector2(l.x, l.z) - p).sqrMagnitude < 13f * 13f)) { Why("lit"); break; }   // already lit
                    if (trees.Any(t => (t - p).sqrMagnitude < 1.6f * 1.6f)) { Why("tree"); continue; }
                    var hits = Physics.OverlapSphere(g + Vector3.up * 1.4f, 0.9f).Where(col => !(col is TerrainCollider) && !col.isTrigger).ToArray();
                    if (hits.Length > 0) { Why("blocked:" + hits[0].name); continue; }
                    float yaw = Mathf.Atan2(-nn.x, -nn.y) * Mathf.Rad2Deg;
                    var par = LightsGroup(SectorOf(p.x, p.y), "OuterRoadLamps");
                    OuterLamp(par, p.x, p.y, yaw);
                    lamps.Add(g + Vector3.up * 3f);
                    Physics.SyncTransforms();
                    n++; here++;
                    break;
                }
            }
            perRoad.Add($"road {ri}: {here}");
        }
        perRoad.Add("skips " + string.Join(" ", _why.OrderByDescending(k => k.Value).Select(k => $"{k.Key}={k.Value}")));
        _why.Clear();
        return n;
    }

    static readonly Dictionary<string, int> _why = new Dictionary<string, int>();
    static void Why(string r) { _why.TryGetValue(r, out int c); _why[r] = c + 1; }

    // the Erbeilo wooden lamp post of the old town
    static void OuterLamp(Transform parent, float x, float z, float yaw) => WoodLamp(parent, x, z, yaw);

    // Lamps already in the map whose light sits inside a closed head (Erbeilo posts, street lamps, lanterns): no
    // shadow maps (as one of the nearest lights the head's own shadow blacked the lamp out right where the player
    // stands), and the tall Erbeilo posts get the intensity WoodLamp now gives them (they barely lit the ground).
    static string FixLampHeads()
    {
        int closed = 0, wood = 0; float hSum = 0f;
        StorePath.TryGetValue("E_WoodLamp", out string woodPath);
        foreach (var ml in Object.FindObjectsByType<MapLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (ml.kind != MapLight.Kind.Lamp && ml.kind != MapLight.Kind.Lantern) continue;
            var par = ml.transform.parent;
            if (par != null && par.name == "WallLantern") continue;            // light hangs outside the lantern
            ml.castShadows = false; closed++;
            string path = par != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(par.gameObject) : null;
            if (path != null && path == woodPath && ml.kind == MapLight.Kind.Lamp)
            {
                var p = ml.transform.position;
                float h = p.y - Ground(p.x, p.z);
                var l = ml.GetComponent<Light>();
                ml.baseIntensity = WoodLampIntensity(h); l.intensity = ml.baseIntensity; l.range = WoodLampRange(h);
                wood++; hSum += h;
            }
            EditorUtility.SetDirty(ml);
        }
        return $"lamp heads without shadow maps: {closed}, Erbeilo posts re-lit: {wood} (light {(wood > 0 ? hSum / wood : 0f):0.0} m up -> {WoodLampIntensity(wood > 0 ? hSum / wood : 0f):0.0})";
    }

    // <sector group>/<name> in the saved map (sector groups are found by name, made only if missing)
    static Transform LightsGroup(int sector, string name)
    {
        string sg = sector >= 0 && sector < SectorGroupNames.Length ? SectorGroupNames[sector] : "Outskirts";
        var s = Root.Find(sg);
        if (s == null) { s = new GameObject(sg).transform; s.SetParent(Root, false); }
        var g = s.Find(name);
        if (g == null) { g = new GameObject(name).transform; g.SetParent(s, false); }
        return g;
    }

    // night colour grade exposure, in the saved post-processing profile
    static bool SetNightExposure(float ev)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DataDir + "/MansLand_PostFX_Night.asset");
        if (profile == null || !profile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var ca)) return false;
        ca.postExposure.Override(ev);
        EditorUtility.SetDirty(ca); EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return true;
    }
}
