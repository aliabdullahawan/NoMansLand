using Mirror;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > NoMansLand > Mans Land > Bake Occlusion Culling
// Marks the map for Unity's occlusion culling and bakes it, so whatever is hidden behind houses, walls, rocks and
// hills is not drawn at all (on top of what is outside the view, which Unity never draws).
//   Occluder (hides things): big solid objects (2.5 m or more on two sides, opaque, not leaves or glass) and the terrain.
//   Occludee (can be hidden): every other object that never moves.
//   Left out: anything that moves (doors, network objects, physics bodies), particles and see-through water.
// Run it again after the map changes. The bake takes a few minutes.
public static class OcclusionBake
{
    const string MapPath = "Assets/_Project/Scenes/Man's Land.unity";

    [MenuItem("Tools/NoMansLand/Mans Land/Bake Occlusion Culling")]
    public static void Bake()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[Occlusion] stop play mode first"); return; }
        var scene = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
        int occluders = 0, occludees = 0, skipped = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (Moves(r.transform)) { skipped++; continue; }
                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                bool solid = Solid(r);
                flags |= StaticEditorFlags.OccludeeStatic;
                if (solid) flags |= StaticEditorFlags.OccluderStatic;
                else flags &= ~StaticEditorFlags.OccluderStatic;
                if (!Opaque(r)) flags &= ~StaticEditorFlags.OccludeeStatic & ~StaticEditorFlags.OccluderStatic;     // water, glass: always drawn
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
                if ((flags & StaticEditorFlags.OccluderStatic) != 0) occluders++; else if ((flags & StaticEditorFlags.OccludeeStatic) != 0) occludees++;
            }
            foreach (var t in root.GetComponentsInChildren<Terrain>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, GameObjectUtility.GetStaticEditorFlags(t.gameObject) | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                occluders++;
            }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Occlusion] marked " + occluders + " occluders, " + occludees + " occludees, " + skipped + " moving left out; baking...");

        StaticOcclusionCulling.smallestOccluder = 3f;      // a wall or hut; small props only get hidden
        StaticOcclusionCulling.smallestHole = 0.25f;       // see through gaps of a door or window size
        StaticOcclusionCulling.backfaceThreshold = 100f;
        var t0 = System.DateTime.Now;
        bool ok = StaticOcclusionCulling.Compute();
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Occlusion] bake " + (ok ? "done" : "FAILED") + " in " + (System.DateTime.Now - t0).TotalSeconds.ToString("0") + " s, data " +
                  (StaticOcclusionCulling.umbraDataSize / 1024) + " KB");
    }

    static bool Moves(Transform t) =>
        t.GetComponentInParent<Rigidbody>(true) != null || t.GetComponentInParent<NetworkIdentity>(true) != null || t.GetComponentInParent<Door>(true) != null;

    static bool Opaque(Renderer r)
    {
        foreach (var m in r.sharedMaterials)
        {
            if (m == null) continue;
            if (m.renderQueue >= 2450 && m.renderQueue < 2500) continue;     // alpha-tested: hides nothing, can be hidden
            if (m.renderQueue >= 2500) return false;                          // see-through
        }
        return true;
    }

    static bool Solid(Renderer r)
    {
        var s = r.bounds.size;
        int big = (s.x >= 2.5f ? 1 : 0) + (s.y >= 2.5f ? 1 : 0) + (s.z >= 2.5f ? 1 : 0);
        if (big < 2) return false;
        foreach (var m in r.sharedMaterials)
        {
            if (m == null) return false;
            if (m.renderQueue > 2000) return false;                          // alpha-tested or see-through
            if (m.IsKeywordEnabled("_ALPHATEST_ON")) return false;
            string n = (m.shader != null ? m.shader.name : "") + " " + m.name;
            n = n.ToLowerInvariant();
            if (n.Contains("leaf") || n.Contains("leaves") || n.Contains("foliage") || n.Contains("grass") || n.Contains("glass") || n.Contains("fence") || n.Contains("net")) return false;
        }
        return true;
    }
}
