using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Unity's built-in Mesh LOD (6.2+): simpler versions of a mesh stored in its own index buffer (no new vertices,
// no extra objects), picked by on-screen size. This finds every model file the game's scenes use, and turns it on
// for the heavy ones that have no hand-made LODs (LOD Group / _LODn meshes). Far houses, lamps, barrels then draw a
// fraction of their triangles; close up nothing changes.
public static class MeshLodTool
{
    const int MinTris = 1500;        // below this the saving is not worth it

    [MenuItem("Tools/NoMansLand/Perf/Report Heavy Models")] static void Report() => Run(false);
    [MenuItem("Tools/NoMansLand/Perf/Generate Mesh LODs For Heavy Models")] static void Generate() => Run(true);

    [MenuItem("Tools/NoMansLand/Perf/Mesh LOD Check")] static void Check()
    {
        var sb = new StringBuilder();
        foreach (var p in new[] { "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/Kar98/source/Kar98.fbx", "Assets/ThirdParty/StoreUsed/Viking Village/Models/Buildings/build_bighouse_01.fbx",
                                  "Assets/_Project/Art/Soldiers/Soldier_Tactical.fbx", "Assets/ThirdParty/StoreUsed/Viking Village/Models/Props/prop_barrels_02.fbx" })
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(p).OfType<Mesh>())
            {
                sb.Append(p.Substring(p.LastIndexOf('/') + 1) + " / " + m.name + ": lodCount " + m.lodCount + " sub " + m.subMeshCount + " idx0 " + m.GetIndexCount(0) + " ranges:");
                for (int l = 0; l < m.lodCount; l++) { var r = m.GetLod(0, l); sb.Append(" [" + r.indexStart + "+" + r.indexCount + "]"); }
                foreach (var pr in typeof(Mesh).GetProperties()) if (pr.Name.ToLower().Contains("lod") && pr.Name != "lodCount") try { sb.Append(" " + pr.Name + "=" + pr.GetValue(m)); } catch { }
                sb.AppendLine();
            }
        sb.AppendLine("quality meshLodThreshold " + QualitySettings.meshLodThreshold);
        foreach (var pr in typeof(QualitySettings).GetProperties(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)) if (pr.Name.ToLower().Contains("lod")) try { sb.AppendLine(" QS." + pr.Name + "=" + pr.GetValue(null)); } catch { }
        foreach (var pr in typeof(MeshRenderer).GetProperties()) if (pr.Name.ToLower().Contains("lod")) sb.AppendLine(" MR." + pr.Name);
        File.WriteAllText("Library/MansLandCmd/meshlod_check.txt", sb.ToString());
    }

    [MenuItem("Tools/NoMansLand/Perf/Report Terrain Grass And Trees")] static void TerrainReport()
    {
        var sb = new StringBuilder();
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        foreach (var p in AssetDatabase.GetDependencies(scenes, true).Where(d => AssetDatabase.GetMainAssetTypeAtPath(d) == typeof(TerrainData)))
        {
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(p);
            sb.AppendLine("== " + p + " size " + td.size + " detail res " + td.detailResolution + " per patch " + td.detailResolutionPerPatch + " wavingGrass " + td.wavingGrassAmount);
            var protos = td.detailPrototypes;
            for (int i = 0; i < protos.Length; i++)
            {
                var d = protos[i];
                long count = 0;
                var layer = td.GetDetailLayer(0, 0, td.detailWidth, td.detailHeight, i);
                foreach (var v in layer) count += v;
                long tris = 0; string name = d.prototypeTexture != null ? "texture " + d.prototypeTexture.name : "-";
                if (d.prototype != null)
                {
                    name = "mesh " + AssetDatabase.GetAssetPath(d.prototype) + " : " + d.prototype.name;
                    var mf = d.prototype.GetComponentInChildren<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) { var m = mf.sharedMesh; for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3; name += " [" + m.name + "]"; }
                }
                sb.AppendLine("  detail " + i + ": " + d.renderMode + " inst " + d.useInstancing + " tris " + tris + " density " + d.density + " sum " + count + " size " + d.minWidth.ToString("0.0") + "-" + d.maxWidth.ToString("0.0") + " x " + d.minHeight.ToString("0.0") + "-" + d.maxHeight.ToString("0.0") + " " + name);
            }
            var tcount = new int[td.treePrototypes.Length];
            foreach (var t in td.treeInstances) if (t.prototypeIndex < tcount.Length) tcount[t.prototypeIndex]++;
            for (int i = 0; i < td.treePrototypes.Length; i++)
            {
                var tp = td.treePrototypes[i];
                string info = tp.prefab != null ? AssetDatabase.GetAssetPath(tp.prefab) : "-";
                var lg = tp.prefab != null ? tp.prefab.GetComponentInChildren<LODGroup>() : null;
                if (lg != null)
                {
                    info += " LODs:";
                    foreach (var l in lg.GetLODs())
                    {
                        long tt = 0; bool sh = false;
                        foreach (var r in l.renderers) { var mf = r != null ? r.GetComponent<MeshFilter>() : null; if (mf != null && mf.sharedMesh != null) for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tt += mf.sharedMesh.GetIndexCount(s) / 3; if (r != null && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) sh = true; }
                        info += " " + (l.screenRelativeTransitionHeight * 100).ToString("0") + "%:" + tt + (sh ? "s" : "") + (l.renderers.Length > 0 && l.renderers[0] is BillboardRenderer ? "bb" : "");
                    }
                }
                else if (tp.prefab != null) { long tt = 0; foreach (var mf in tp.prefab.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tt += mf.sharedMesh.GetIndexCount(s) / 3; info += " no LOD group, tris " + tt; }
                sb.AppendLine("  tree " + i + ": x" + tcount[i] + " " + info);
            }
        }
        File.WriteAllText("Library/MansLandCmd/terrain_report.txt", sb.ToString());
    }

    static void Run(bool apply)
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        // the scenes, plus what is spawned at run time (soldiers, guns, effects: prefabs and Resources)
        var roots = scenes.Concat(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs", "Assets/_Project/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
                          .Concat(AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/_Project/Resources", "Assets/_Project/Data" }).Select(AssetDatabase.GUIDToAssetPath)).ToArray();
        var deps = AssetDatabase.GetDependencies(roots, true);
        // meshes that already sit in a LOD Group (in scenes or prefabs the scenes use): they have hand-made LODs
        var inLodGroup = new HashSet<string>();
        foreach (var p in deps.Where(d => d.EndsWith(".prefab")))
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null) continue;
            foreach (var g in go.GetComponentsInChildren<LODGroup>(true))
                foreach (var l in g.GetLODs()) foreach (var r in l.renderers)
                {
                    var m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r != null ? r.GetComponent<MeshFilter>()?.sharedMesh : null;
                    if (m != null) inLodGroup.Add(AssetDatabase.GetAssetPath(m));
                }
        }
        var sb = new StringBuilder();
        int changed = 0, already = 0; long trisAll = 0;
        var toImport = new List<string>();
        var rows = new List<(string path, long tris, int meshes, bool skinned, string note)>();
        foreach (var p in deps)
        {
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp == null) continue;
            var meshes = AssetDatabase.LoadAllAssetsAtPath(p).OfType<Mesh>().ToArray();
            if (meshes.Length == 0) continue;
            long tris = 0; bool skinned = false, lodNamed = false;
            foreach (var m in meshes)
            {
                for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3;
                if (m.bindposeCount > 0) skinned = true;
                if (System.Text.RegularExpressions.Regex.IsMatch(m.name, @"_LOD\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) lodNamed = true;
            }
            string note = lodNamed ? "has _LOD meshes" : inLodGroup.Contains(p) ? "in a LOD Group" : tris < MinTris ? "small" : p.Contains("GLOBAL CONTROLLER") ? "gizmo" : p.Contains("/CharacterAnimations/") ? "animation file" : "";
            rows.Add((p, tris, meshes.Length, skinned, note));
            trisAll += tris;
            if (note != "") continue;
            if (imp.generateMeshLods) { already++; continue; }
            if (!apply) continue;
            toImport.Add(p);
            changed++;
        }
        if (toImport.Count > 0)
        {
            AssetDatabase.StartAssetEditing();          // one batch: the imports run together when editing stops
            try { foreach (var p in toImport) { var mi = (ModelImporter)AssetImporter.GetAtPath(p); mi.generateMeshLods = true; mi.SaveAndReimport(); } }
            finally { AssetDatabase.StopAssetEditing(); }
        }
        sb.AppendLine("models " + rows.Count + ", " + trisAll / 1000 + "k tris; mesh LODs " + (apply ? "turned on for " + changed : "would turn on for " + rows.Count(r => r.note == "" )) + ", already on " + already);
        foreach (var r in rows.OrderByDescending(r => r.tris).Take(120))
            sb.AppendLine((r.tris / 1000f).ToString("0.0").PadLeft(7) + "k " + r.meshes.ToString().PadLeft(3) + " meshes  " + (r.note == "" ? (r.skinned ? "LOD skinned" : "LOD") : r.note).PadRight(16) + r.path);
        Directory.CreateDirectory("Library/MansLandCmd");
        File.WriteAllText("Library/MansLandCmd/heavy_models.txt", sb.ToString());
        Debug.Log("[MeshLod] " + sb.ToString().Split('\n')[0]);
    }
}
