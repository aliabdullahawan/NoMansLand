using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Walkable paths up the west hill above the trenches. Its sides are steeper than players and bots can climb (45
// degrees), and the top is capture point E of the trench sector. BuildTerrain uses the same ramps on a full rebuild;
// the menu puts them into the finished map without rebuilding it.
public static partial class MansLandBuilder
{
    struct Ramp { public Vector2 Low, High; public float HalfWidth; }

    static readonly Ramp[] Ramps =
    {
        new Ramp { Low = new Vector2(-112f, -140f), High = new Vector2(-136f, -132.5f), HalfWidth = 2.6f },   // from SP1's side
        new Ramp { Low = new Vector2(-117f, -104f), High = new Vector2(-133.5f, -119f), HalfWidth = 2.6f },   // from SP2's side
    };

    // how much of the ramp is at this place (1 on the path, 0 beside its banks) and the height there
    static float RampAt(Ramp r, float x, float z, float low, float high, out float h)
    {
        Vector2 ab = r.High - r.Low, p = new Vector2(x, z) - r.Low;
        float t = Vector2.Dot(p, ab) / ab.sqrMagnitude;
        h = Mathf.Lerp(low, high, Mathf.Clamp01(t));
        float d = (p - ab * Mathf.Clamp01(t)).magnitude;
        return 1f - Sm(r.HalfWidth, r.HalfWidth + 3.5f, d);
    }

    static void CarveRamps()
    {
        foreach (var r in Ramps)
        {
            float low = HmGet(r.Low.x, r.Low.y), high = HmGet(r.High.x, r.High.y), m = r.HalfWidth + 4f;
            var box = Rect.MinMaxRect(Mathf.Min(r.Low.x, r.High.x) - m, Mathf.Min(r.Low.y, r.High.y) - m, Mathf.Max(r.Low.x, r.High.x) + m, Mathf.Max(r.Low.y, r.High.y) + m);
            ForBox(box, (ix, iz, x, z) =>
            {
                float w = RampAt(r, x, z, low, high, out float h);
                if (w > 0f) HM[iz, ix] = Mathf.Lerp(HM[iz, ix], h, w);
            });
        }
    }

    [MenuItem("Tools/NoMansLand/Mans Land/Add Hill Paths")]
    public static void AddHillPaths()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
        T = Terrain.activeTerrain;
        var td = T.terrainData;
        int res = td.heightmapResolution;
        HMStep = TerrainSize / (res - 1);
        var hm = td.GetHeights(0, 0, res, res);
        HM = new float[res, res];
        for (int iz = 0; iz < res; iz++) for (int ix = 0; ix < res; ix++) HM[iz, ix] = hm[iz, ix] * TerrainHeight + TerrainBase;

        // what stands on the ground near the paths, and how high over it
        var props = new System.Collections.Generic.List<(Transform t, float over)>();
        foreach (var c in Object.FindObjectsByType<Renderer>())
        {
            var b = c.bounds;
            if (b.size.magnitude > 9f || !OnRamp(b.center.x, b.center.z, 0.05f)) continue;
            Transform root = c.transform;
            var prefab = PrefabUtility.GetOutermostPrefabInstanceRoot(c.gameObject);
            if (prefab != null) root = prefab.transform;            // a crate moves with its lid and hinges
            else while (root.parent != null && root.parent.GetComponent<LODGroup>() != null) root = root.parent;
            if (root.GetComponentsInChildren<Renderer>().Length > 60) continue;
            if (props.Exists(q => q.t == root)) continue;
            props.Add((root, root.position.y - Ground(root.position.x, root.position.z)));
        }

        CarveRamps();
        for (int iz = 0; iz < res; iz++) for (int ix = 0; ix < res; ix++) hm[iz, ix] = Mathf.Clamp01((HM[iz, ix] - TerrainBase) / TerrainHeight);
        Undo.RegisterCompleteObjectUndo(td, "Hill paths");
        td.SetHeights(0, 0, hm);
        T.Flush();

        // trodden soil and gravel on the path, no grass on it
        int an = td.alphamapResolution, L = td.alphamapLayers;
        var map = td.GetAlphamaps(0, 0, an, an);
        for (int iz = 0; iz < an; iz++)
            for (int ix = 0; ix < an; ix++)
            {
                float w = RampWeight((ix + 0.5f) / an * TerrainSize - TerrainSize * 0.5f, (iz + 0.5f) / an * TerrainSize - TerrainSize * 0.5f);
                if (w <= 0f) continue;
                for (int i = 0; i < L; i++) map[iz, ix, i] *= 1f - w;
                map[iz, ix, L_Soil] += w * 0.65f; map[iz, ix, L_Gravel] += w * 0.35f;
            }
        td.SetAlphamaps(0, 0, map);
        int dn = td.detailResolution;
        for (int l = 0; l < td.detailPrototypes.Length; l++)
        {
            var d = td.GetDetailLayer(0, 0, dn, dn, l);
            for (int iz = 0; iz < dn; iz++)
                for (int ix = 0; ix < dn; ix++)
                    if (d[iz, ix] != 0 && RampWeight((ix + 0.5f) / dn * TerrainSize - TerrainSize * 0.5f, (iz + 0.5f) / dn * TerrainSize - TerrainSize * 0.5f) > 0.4f) d[iz, ix] = 0;
            td.SetDetailLayer(0, 0, l, d);
        }

        foreach (var (t, over) in props)
        {
            var p = t.position;
            p.y = Ground(p.x, p.z) + over;
            if (Mathf.Abs(p.y - t.position.y) > 0.02f) { Debug.Log($"[MansLand] hill path: {t.name} moved {p.y - t.position.y:0.0} m"); t.position = p; }
        }
        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        HM = null;
        BakeNavMesh();          // saves the scene too
        Debug.Log("[MansLand] hill paths added");
    }

    static bool OnRamp(float x, float z, float min) => RampWeight(x, z) > min;
    static float RampWeight(float x, float z)
    {
        float w = 0f;
        foreach (var r in Ramps) w = Mathf.Max(w, RampAt(r, x, z, 0f, 1f, out _));
        return w;
    }
}
