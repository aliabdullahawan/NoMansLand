using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Lists what has colliders on the map (grouped by prefab / object name), and the terrain's tree prototypes, so foliage
// that stops bullets can be found. Writes Library/MansLandCmd/foliage_probe.txt.
public static class FoliageProbe
{
    [MenuItem("Tools/NoMansLand/Mans Land/Probe Foliage Colliders")]
    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Man's Land.unity", OpenSceneMode.Additive);
        var sb = new StringBuilder();
        var cols = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>(true)).ToArray();
        string Key(Collider c)
        {
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(c.gameObject);
            string n = root != null ? root.name : c.transform.root.name + "/" + c.name;
            return System.Text.RegularExpressions.Regex.Replace(n, @"\s*\(\d+\)$", "");
        }
        foreach (var g in cols.GroupBy(c => Key(c) + " [" + c.GetType().Name + " L" + c.gameObject.layer + (c.isTrigger ? " trig" : "") + "]").OrderByDescending(g => g.Count()).Take(80))
        {
            var c = g.First(); var r = c.GetComponentInParent<Renderer>() ?? c.GetComponentInChildren<Renderer>();
            string mats = r != null ? string.Join(",", r.sharedMaterials.Where(m => m != null).Select(m => m.name).Take(4)) : "";
            sb.AppendLine($"{g.Count(),5}  {g.Key}  size {c.bounds.size}  mats {mats}");
        }
        foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
        {
            var d = t.terrainData;
            sb.AppendLine($"terrain {t.name}: trees {d.treeInstanceCount}, prototypes: {string.Join(", ", d.treePrototypes.Select(p => p.prefab != null ? p.prefab.name + (p.prefab.GetComponentInChildren<Collider>() != null ? "(collider)" : "") : "null"))}");
            sb.AppendLine($"  details: {string.Join(", ", d.detailPrototypes.Select(p => p.prototype != null ? p.prototype.name : p.prototypeTexture != null ? p.prototypeTexture.name : "?"))}");
        }
        System.IO.File.WriteAllText("Library/MansLandCmd/foliage_probe.txt", sb.ToString());
        EditorSceneManager.CloseScene(scene, true);
        Debug.Log("[Probe] foliage probe written");
    }
}
