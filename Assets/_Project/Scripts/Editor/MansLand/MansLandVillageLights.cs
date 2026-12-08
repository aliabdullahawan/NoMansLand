using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Street lamps around the oasis village square (lit at dusk / night by MapLight). BuildDesert places them on a full
// rebuild; the menu adds them to the saved map without rebuilding it.
public static partial class MansLandBuilder
{
    // x, z, yaw (lamp faces the square)
    static IEnumerable<Vector3> VillageLampSpots()
    {
        for (int i = 0; i < 8; i++)
        {
            float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            float r = i % 2 == 0 ? 21f : 27f;
            float x = OasisC.x + Mathf.Cos(a) * r, z = OasisC.y + Mathf.Sin(a) * r;
            yield return new Vector3(x, z, Mathf.Atan2(OasisC.x - x, OasisC.y - z) * Mathf.Rad2Deg);
        }
    }

    [MenuItem("Tools/NoMansLand/Mans Land/Add Village Street Lights")]
    public static void AddVillageStreetLights()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.name != "Man's Land") scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Man's Land.unity");
        T = Terrain.activeTerrain;
        var vill = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == "OasisVillage");
        if (T == null || vill == null) { Debug.LogError("[MansLand] no terrain / OasisVillage in the open scene"); return; }
        MakeFxMaterials();
        var old = vill.Find("VillageLamps");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var par = new GameObject("VillageLamps").transform;
        par.SetParent(vill, false);
        Physics.SyncTransforms();
        int n = 0;
        foreach (var s in VillageLampSpots())
        {
            Vector3 g = new Vector3(s.x, Ground(s.x, s.y), s.y);
            // keep clear of huts, fences, barrels, trees and the pond
            if (InPond(s.x, s.y, 1f)) continue;
            if (Physics.OverlapSphere(g + Vector3.up * 1.3f, 1f).Any(c => !(c is TerrainCollider) && !c.isTrigger)) continue;
            StreetLamp(par, s.x, s.y, s.z);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[MansLand] village street lights: {n}");
    }
}
