using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → No Man's Land → Generate Cover
// Fills the open map with crates, low walls and tall walls (under a "CoverPack" object),
// keeping spawn points and existing geometry clear, then re-bakes the NavMesh and saves.
// Running it again replaces the previous pack. Same seed = same layout.
public static class CoverGenerator
{
    const string RootName = "CoverPack";
    const int Seed = 1337;

    [MenuItem("Tools/NoMansLand/Generate Cover")]
    public static void Generate()
    {
        var scene = EditorSceneManager.GetActiveScene();

        var old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);

        var ground = GameObject.Find("Ground");
        if (ground == null || ground.GetComponent<Renderer>() == null)
        {
            Debug.LogError("[CoverGenerator] No 'Ground' object with a Renderer in the open scene.");
            return;
        }
        Bounds area = ground.GetComponent<Renderer>().bounds;
        float y0 = area.max.y;

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Generate Cover");

        Material crateMat = GetMat("M_Cover_Crate", new Color(0.45f, 0.36f, 0.24f));
        Material concreteMat = GetMat("M_Cover_Concrete", new Color(0.55f, 0.55f, 0.53f));
        Material sandMat = GetMat("M_Cover_Sandbag", new Color(0.62f, 0.56f, 0.42f));

        // Keep-out: spawn points (players + bots) and the centre where dummies stand.
        var keepOut = new List<Vector3>();
        foreach (var t in Object.FindObjectsByType<Transform>())
        {
            string n = t.name;
            if (n.StartsWith("Spawn") || n.StartsWith("BotSpot") || t.GetComponent<Mirror.NetworkStartPosition>() != null)
                keepOut.Add(t.position);
        }

        var placed = new List<Bounds>();
        var rng = new System.Random(Seed);
        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        // (name, size, material, count)
        var kinds = new (string n, Vector3 size, Material m, int count)[]
        {
            ("Crate",      new Vector3(1.2f, 1.2f, 1.2f), crateMat,    14),
            ("CrateStack", new Vector3(1.2f, 2.3f, 1.2f), crateMat,     5),
            ("LowWall",    new Vector3(3.0f, 1.0f, 0.5f), sandMat,     10),
            ("TallWall",   new Vector3(4.0f, 2.6f, 0.4f), concreteMat,  6),
        };

        float margin = 2f;
        int made = 0;
        foreach (var k in kinds)
        {
            for (int i = 0, tries = 0; i < k.count && tries < 400; tries++)
            {
                Vector3 p = new Vector3(Rand(area.min.x + margin, area.max.x - margin), 0f,
                                        Rand(area.min.z + margin, area.max.z - margin));
                float yaw = (float)(rng.Next(0, 4) * 90) + Rand(-12f, 12f);
                Vector3 center = new Vector3(p.x, y0 + k.size.y * 0.5f, p.z);

                bool bad = false;
                foreach (var s in keepOut)
                    if (Vector2.Distance(new Vector2(s.x, s.z), new Vector2(p.x, p.z)) < 4f) { bad = true; break; }
                if (bad) continue;

                var b = new Bounds(center, new Vector3(Mathf.Max(k.size.x, k.size.z), k.size.y, Mathf.Max(k.size.x, k.size.z)) + Vector3.one * 2.2f);
                foreach (var o in placed) if (o.Intersects(b)) { bad = true; break; }
                if (bad) continue;

                // don't intersect existing scene geometry (walls, ramps, stairs)
                var hits = Physics.OverlapBox(center, k.size * 0.5f + Vector3.one * 0.8f, Quaternion.Euler(0, yaw, 0));
                foreach (var h in hits) if (h.gameObject != ground) { bad = true; break; }
                if (bad) continue;

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = k.n + "_" + (i + 1).ToString("00");
                go.transform.SetParent(root.transform);
                go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = k.size;
                go.GetComponent<Renderer>().sharedMaterial = k.m;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);
                Physics.SyncTransforms();

                placed.Add(b);
                i++; made++;
            }
        }

        // Re-bake every NavMeshSurface so bots can path around the new cover.
        foreach (var surf in Object.FindObjectsByType<NavMeshSurface>())
            surf.BuildNavMesh();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[CoverGenerator] Placed {made} cover objects, re-baked NavMesh, saved '{scene.name}'.");
    }

    static Material GetMat(string name, Color c)
    {
        string dir = "Assets/_Project/Materials";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/_Project", "Materials");
        string path = dir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(shader);
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Smoothness", 0.15f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
