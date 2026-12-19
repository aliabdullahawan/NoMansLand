using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

public static class GrassLiteTool
{
    const string TerrainPath = "Assets/_Project/Scenes/Man's Land/MansLand_Terrain.asset";
    const string MeshDir = "Assets/_Project/Art/Lite";
    const string PrefabDir = "Assets/_Project/Prefabs/Env/Details/Lite";
    const int MinTris = 300;

    [MenuItem("Tools/NoMansLand/Perf/Make Lite Grass")]
    static void Make()
    {
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
        Directory.CreateDirectory(MeshDir); Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Assets/_Project/Resources");
        var lib = AssetDatabase.LoadAssetAtPath<GrassLite>("Assets/_Project/Resources/GrassLite.asset");
        if (lib == null) { lib = ScriptableObject.CreateInstance<GrassLite>(); AssetDatabase.CreateAsset(lib, "Assets/_Project/Resources/GrassLite.asset"); }
        lib.full.Clear(); lib.lite.Clear();
        var sb = new StringBuilder();
        foreach (var d in td.detailPrototypes)
        {
            var prefab = d.prototype;
            if (prefab == null) continue;
            var mf = prefab.GetComponentInChildren<MeshFilter>();
            var src = mf != null ? mf.sharedMesh : null;
            if (src == null) continue;
            int tris = Tris(src);
            if (tris < MinTris) continue;
            Mesh lite = null; string how;
            // the maker's own LOD1, when the model file has one
            string srcPath = AssetDatabase.GetAssetPath(src);
            int lv = 0;
            if (src.name.EndsWith("_LOD0"))
                for (lv = 1; lv <= 3 && lite == null; lv++)
                {
                    string want = src.name.Substring(0, src.name.Length - 1) + lv;
                    var m = AssetDatabase.LoadAllAssetsAtPath(srcPath).OfType<Mesh>().FirstOrDefault(x => x.name == want);
                    if (m != null && Tris(m) <= tris * 0.65f) lite = m;        // at least a third lighter
                }
            if (lite != null) how = "maker LOD" + (lv - 1);
            else
            {
                lite = Simplify(src);
                if (lite == null) { sb.AppendLine("skip " + src.name + " (could not simplify)"); continue; }
                string mp = MeshDir + "/" + src.name + "_lite.asset";
                AssetDatabase.DeleteAsset(mp);
                AssetDatabase.CreateAsset(lite, mp);
                how = "simplified";
            }
            string pp = PrefabDir + "/" + prefab.name + "_Lite.prefab";
            var copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            copy.GetComponentInChildren<MeshFilter>().sharedMesh = lite;
            var saved = PrefabUtility.SaveAsPrefabAsset(copy, pp);
            Object.DestroyImmediate(copy);
            lib.full.Add(prefab); lib.lite.Add(saved);
            sb.AppendLine(prefab.name + ": " + tris + " -> " + Tris(lite) + " tris (" + how + ")");
        }
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        File.WriteAllText("Library/MansLandCmd/grass_lite.txt", sb.ToString());
        Debug.Log("[GrassLite]\n" + sb);
    }

    static int Tris(Mesh m) { long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3; return (int)t; }

    // Unity's mesh simplifier on a copy, then keep only its first simpler level
    static Mesh Simplify(Mesh src)
    {
        if (src.subMeshCount != 1) return null;
        var tmp = Object.Instantiate(src);
        MeshLodUtility.GenerateMeshLods(tmp, 1);
        if (tmp.lodCount < 2) { Object.DestroyImmediate(tmp); return null; }
        var range = tmp.GetLod(0, 1);
        int[] idx;
        using (var data = Mesh.AcquireReadOnlyMeshData(tmp))
        {
            var md = data[0];
            idx = new int[range.indexCount];
            if (md.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16)
            { var a = md.GetIndexData<ushort>(); for (int i = 0; i < idx.Length; i++) idx[i] = a[(int)range.indexStart + i]; }
            else
            { var a = md.GetIndexData<int>(); for (int i = 0; i < idx.Length; i++) idx[i] = a[(int)range.indexStart + i]; }
        }
        Object.DestroyImmediate(tmp);
        var lite = Object.Instantiate(src);
        lite.name = src.name + "_lite";
        lite.SetIndices(idx, MeshTopology.Triangles, 0, true, (int)src.GetSubMesh(0).baseVertex);
        lite.UploadMeshData(false);
        return lite;
    }
}
