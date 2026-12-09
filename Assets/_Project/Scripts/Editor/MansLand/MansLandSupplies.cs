using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Ammo supply crates (SupplyCrate / SupplyNet at runtime): a handful of spots in every sector, out in the
// open, away from the team spawns, plus one by each WW1 supply dump. Each match the server opens a random
// share of them; walking onto an open one tops up the spare rounds of both guns (and one frag), then that
// crate is gone for a while. A crate is an open grenade crate with its lid off, two ammo cases and a green
// chem light (no colliders: it is a pick-up, not cover).
public static partial class MansLandBuilder
{
    static readonly List<Vector2> SupplyHints = new List<Vector2>();     // in front of the WW1 supply dumps
    const string GrenadeProps = "Assets/ThirdParty/AssetsFromStore/RealisticGrenadesPack/Props/";
    const string AmmoCasePf = "Assets/ThirdParty/AssetsFromStore/Low Poly Weapon Series V 1/Prefabs/New/Cases/AmmoCase_A.prefab";
    const int MaxSupplies = 64;     // SupplyNet keeps the open set in one 64-bit mask

    static void BuildSupplies()
    {
        var crate = AssetDatabase.LoadAssetAtPath<GameObject>(GrenadeProps + "GrenadeCrate.fbx");
        var lid = AssetDatabase.LoadAssetAtPath<GameObject>(GrenadeProps + "GrenadeCrateLid.fbx");
        var cases = AssetDatabase.LoadAssetAtPath<GameObject>(AmmoCasePf);
        if (crate == null && cases == null) { Debug.LogWarning("[MansLand] no supply crate models found"); return; }
        var glow = SaveMat("M_SupplyGlow", Shader.Find("Universal Render Pipeline/Unlit"));
        glow.SetColor("_BaseColor", new Color(0.55f, 2.6f, 0.4f));
        EditorUtility.SetDirty(glow);

        var spawns = SpawnPoints();
        var spots = new List<(Vector2 p, int sector)>();
        float foot = 1.4f, gap = 20f;      // a second, tighter pass fills the crowded sectors (old town)
        bool Ok(float x, float z)
        {
            if (!OnLand(x, z, 1.0f) || !Free(x, z, foot) || InsideBuilding(x, z, -1.5f)) return false;
            if (Slope(x, z) > 16f || Raw(x, z) > 70f) return false;
            if (LineDist(Trenches, x, z) < 2.4f) return false;
            var p = new Vector2(x, z);
            foreach (var s in spawns) if ((new Vector2(s.x, s.z) - p).sqrMagnitude < 16f * 16f) return false;
            foreach (var q in spots) if ((q.p - p).sqrMagnitude < gap * gap) return false;
            return true;
        }

        foreach (var h in SupplyHints)
        {
            int s = SectorOf(h.x, h.y);
            if (s >= 0 && FindFree(h, 2.5f, 1.2f, out Vector2 p) && Ok(p.x, p.y)) spots.Add((p, s));
        }
        int[] want = { 7, 7, 7, 9, 6 };     // Forest, Old Town, Port, Trenches, Snow Pass
        for (int pass = 0; pass < 2; pass++)
        {
            foot = pass == 0 ? 1.4f : 0.8f; gap = pass == 0 ? 20f : 14f;
            for (int s = 0; s < SectorRect.Length && s < want.Length; s++)
            {
                Rect r = SectorRect[s];
                var inner = new Rect(r.xMin + 8f, r.yMin + 8f, r.width - 16f, r.height - 16f);
                int have = spots.FindAll(q => q.sector == s).Count;
                if (have >= want[s]) continue;
                foreach (var p in Scatter(inner, want[s] - have, gap, Ok, 60)) spots.Add((p, s));
            }
        }
        spots.Sort((a, b) => a.sector != b.sector ? a.sector.CompareTo(b.sector) : a.p.x.CompareTo(b.p.x));
        if (spots.Count > MaxSupplies) spots.RemoveRange(MaxSupplies, spots.Count - MaxSupplies);

        var group = Group("Supplies");
        var per = new int[SectorRect.Length];
        for (int i = 0; i < spots.Count; i++)
        {
            var (p, s) = spots[i];
            var root = new GameObject($"Supply_{i:00}_{MapSector.Names[s].Replace(" ", "")}");
            root.transform.SetParent(group, false);
            root.transform.position = new Vector3(p.x, Ground(p.x, p.y), p.y);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(root.transform, false);
            SupplyVisual(vis, p, Rf(0f, 360f), crate, lid, cases, glow);
            var sc = root.AddComponent<SupplyCrate>();
            sc.index = i;
            sc.sector = s;
            sc.visual = vis.gameObject;
            Reserve(p.x, p.y, 1.4f);
            per[s]++;
        }
        Debug.Log($"[MansLand] supply crates: {spots.Count} (forest {per[0]}, old town {per[1]}, port {per[2]}, trenches {per[3]}, snow pass {per[4]})");
    }

    static void SupplyVisual(Transform vis, Vector2 p, float yaw, GameObject crate, GameObject lid, GameObject cases, Material glow)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 At(float x, float z)
        {
            Vector3 w = new Vector3(p.x, 0f, p.y) + rot * new Vector3(x, 0f, z);
            w.y = Ground(w.x, w.z);
            return w;
        }
        SupplyModel(crate, vis, At(0f, 0f), yaw, 0.8f);
        SupplyModel(lid, vis, At(0.72f, 0.12f), yaw + 74f, 0.8f);
        float top = 0f;
        var low = SupplyModel(cases, vis, At(-0.66f, 0.05f), yaw - 8f, 0.44f);
        if (low != null)
        {
            Vector3 b = At(-0.66f, 0.05f);
            top = WorldBounds(low).max.y;
            SupplyModel(cases, vis, new Vector3(b.x, top, b.z), yaw + 7f, 0.42f);
            top += WorldBounds(low).size.y * 0.95f;
        }
        // the chem light lying on the top case (glows through the bloom at night)
        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stick.name = "ChemLight";
        Object.DestroyImmediate(stick.GetComponent<Collider>());
        stick.transform.SetParent(vis, false);
        Vector3 sp = At(-0.66f, 0.05f);
        stick.transform.position = new Vector3(sp.x, (top > 0f ? top : Ground(sp.x, sp.z)) + 0.016f, sp.z);
        stick.transform.rotation = Quaternion.Euler(0f, yaw + 35f, 90f);
        stick.transform.localScale = new Vector3(0.03f, 0.08f, 0.03f);
        var mr = stick.GetComponent<MeshRenderer>();
        mr.sharedMaterial = glow;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        MarkStatic(stick);
    }

    // a store model, widest side `size` metres, its bottom centre on basePos (colliders removed)
    static GameObject SupplyModel(GameObject pf, Transform parent, Vector3 basePos, float yaw, float size)
    {
        if (pf == null) return null;
        var shape = PrefabShape(pf);
        float s = size / Mathf.Max(0.05f, Mathf.Max(shape.size.x, shape.size.z));
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        var rot = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * s;
        go.transform.SetPositionAndRotation(basePos - rot * (new Vector3(shape.center.x, shape.min.y, shape.center.z) * s), rot);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        MarkStatic(go);
        return go;
    }
}
