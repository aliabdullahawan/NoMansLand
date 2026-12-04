using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → NoMansLand → Generate Team Spawns
// Places 4 RED spawns along one end of the Ground and 4 BLUE spawns along the other,
// each facing the middle, under a "TeamSpawns" object. Then re-runs the cover generator
// so no crate/wall blocks a spawn. Edit positions by hand afterwards if you like.
public static class TeamSpawnGenerator
{
    [MenuItem("Tools/NoMansLand/Generate Team Spawns")]
    public static void Generate()
    {
        var scene = EditorSceneManager.GetActiveScene();
        var ground = GameObject.Find("Ground");
        if (ground == null || ground.GetComponent<Renderer>() == null)
        {
            Debug.LogError("[TeamSpawnGenerator] No 'Ground' object with a Renderer in the open scene.");
            return;
        }

        var old = GameObject.Find("TeamSpawns");
        if (old != null) Object.DestroyImmediate(old);
        var oldCover = GameObject.Find("CoverPack"); // remove so it doesn't block spawn placement
        if (oldCover != null) Object.DestroyImmediate(oldCover);
        Physics.SyncTransforms();

        Bounds a = ground.GetComponent<Renderer>().bounds;
        var root = new GameObject("TeamSpawns");
        Undo.RegisterCreatedObjectUndo(root, "Generate Team Spawns");

        // RED at the low-Z end, BLUE at the high-Z end.
        float inset = Mathf.Min(5f, a.extents.z * 0.2f);
        Place(root, 0, a, a.min.z + inset, Vector3.forward);
        Place(root, 1, a, a.max.z - inset, Vector3.back);

        EditorSceneManager.MarkSceneDirty(scene);
        CoverGenerator.Generate(); // re-adds cover with the new spawns kept clear, re-bakes, saves
        Debug.Log("[TeamSpawnGenerator] 4 RED + 4 BLUE spawns placed.");
    }

    static void Place(GameObject root, int team, Bounds a, float z, Vector3 facing)
    {
        string tn = team == 0 ? "RED" : "BLUE";
        for (int i = 0; i < 4; i++)
        {
            float x = Mathf.Lerp(a.min.x + 4f, a.max.x - 4f, (i + 0.5f) / 4f);
            Vector3 p = FindClear(new Vector3(x, a.max.y, z), a);

            var go = new GameObject("Spawn_" + tn + "_" + (i + 1));
            go.transform.SetParent(root.transform);
            go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(facing));
            go.AddComponent<TeamSpawn>().Team = team;
        }
    }

    // Nudge the spot until nothing (walls, ramps) overlaps a player-sized box there.
    static Vector3 FindClear(Vector3 p, Bounds a)
    {
        for (int r = 0; r < 12; r++)
        {
            for (int k = 0; k < 8; k++)
            {
                float ang = k * 45f * Mathf.Deg2Rad;
                Vector3 c = p + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                if (!a.Contains(new Vector3(c.x, a.center.y, c.z))) continue;
                var hits = Physics.OverlapBox(c + Vector3.up * 1f, new Vector3(0.8f, 0.9f, 0.8f));
                bool blocked = false;
                foreach (var h in hits) if (h.gameObject.name != "Ground") { blocked = true; break; }
                if (!blocked) return c;
                if (r == 0) break;
            }
        }
        return p;
    }
}
