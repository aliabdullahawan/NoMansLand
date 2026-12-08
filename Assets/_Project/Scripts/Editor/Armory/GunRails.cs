using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Optic rails for the single-mesh guns that came without one.
//  - Survey Gun Parts: every renderer of a few guns (materials, bounds in gun space), the top profile along the
//    barrel and a side picture with the markers, so mount points can be read off.
//  - Fit Optic Rails: M4 (the optic replaces its EOTech on the flat-top rail) and MP5 (claw mount + top rail
//    over the receiver, above the drum sight and the front hood).
public static class GunRails
{
    const string Cmd = "Library/MansLandCmd";
    const string GunDir = ArmoryGuns.GunDir;
    static readonly string[] SurveyGuns = { "GUN_M4", "GUN_MP5", "GUN_AR_T", "GUN_Colt1911" };

    // ------------------------------------------------------------------ survey
    [MenuItem("Tools/NoMansLand/Armory/Survey Gun Parts")]
    public static void Survey()
    {
        var log = new StringBuilder();
        var scene = EditorSceneManager.NewPreviewScene();
        var camGo = new GameObject("Cam"); SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
        cam.orthographic = true; cam.nearClipPlane = 0.001f; cam.farClipPlane = 20f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lg = new GameObject("Sun"); SceneManager.MoveGameObjectToScene(lg, scene);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 2.2f; lg.transform.rotation = Quaternion.Euler(30f, -60f, 0f);
        const int W = 1600, H = 560;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);

        foreach (var id in SurveyGuns)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{GunDir}/{id}.prefab");
            if (prefab == null) { log.AppendLine($"== {id}: missing"); continue; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            var gm = go.GetComponent<GunModel>();
            log.AppendLine($"== {id}  allowOptic {gm.allowOptic} holo {gm.builtInHolo} scope {gm.builtInScope} mount {(gm.opticMount != null ? gm.opticMount.localPosition.ToString("F3") : "-")} irons {gm.ironSights?.Length ?? 0}");
            foreach (var (n, t) in new[] { ("grip", gm.grip), ("fore", gm.foregrip), ("sight", gm.sight), ("muzzle", gm.muzzle), ("stock", gm.stock), ("mag", gm.mag), ("eject", gm.ejection) })
                if (t != null) log.AppendLine($"   {n,-7} {go.transform.InverseTransformPoint(t.position).ToString("F3")}");
            Bounds all = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var b = PartBounds(r, go.transform, out int vc);
                if (!any) { all = b; any = true; } else all.Encapsulate(b);
                string mats = string.Join(",", r.sharedMaterials.Select(m => m != null ? m.name : "null"));
                log.AppendLine($"   R {Path(r.transform, go.transform)} on={r.enabled && r.gameObject.activeInHierarchy} v{vc} [{mats}] min {b.min.ToString("F3")} max {b.max.ToString("F3")}");
            }
            // top profile near the bore line (|x| < 2 cm), per 1 cm of length
            var prof = new StringBuilder("   top:");
            var verts = AllVerts(go.transform, r => true);
            for (float z = Mathf.Floor(all.min.z * 100f) / 100f; z <= all.max.z; z += 0.01f)
            {
                float top = float.MinValue;
                foreach (var v in verts) if (v.z >= z && v.z < z + 0.01f && Mathf.Abs(v.x) < 0.02f) top = Mathf.Max(top, v.y);
                if (top > float.MinValue) prof.Append($" {z:F2}:{top:F3}");
            }
            log.AppendLine(prof.ToString());

            // side picture, muzzle to the right
            float sz = Mathf.Max(all.size.y, all.size.z * H / W) * 0.56f;
            cam.orthographicSize = sz;
            cam.transform.SetPositionAndRotation(new Vector3(all.max.x + 2f, all.center.y, all.center.z), Quaternion.LookRotation(Vector3.left));
            cam.Render();
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
            var px = tex.GetPixels();
            // 1 cm ticks along the bottom (5 cm long ticks), 1 cm ticks up the left edge, gun space
            for (float z = Mathf.Ceil((all.min.z - 0.05f) * 100f) / 100f; z <= all.max.z + 0.05f; z += 0.01f)
            {
                var s = cam.WorldToScreenPoint(go.transform.TransformPoint(new Vector3(0f, 0f, z)));
                int k = Mathf.RoundToInt(z * 100f) % 5 == 0 ? 16 : 6;
                for (int y = 0; y < k; y++) Set(px, W, H, Mathf.RoundToInt(s.x), y, Color.black);
            }
            for (float y = Mathf.Ceil((all.min.y - 0.03f) * 100f) / 100f; y <= all.max.y + 0.03f; y += 0.01f)
            {
                var s = cam.WorldToScreenPoint(go.transform.TransformPoint(new Vector3(0f, y, all.center.z)));
                int k = Mathf.RoundToInt(y * 100f) % 5 == 0 ? 16 : 6;
                for (int x = 0; x < k; x++) Set(px, W, H, x, Mathf.RoundToInt(s.y), Color.black);
                if (Mathf.RoundToInt(y * 100f) == 0) for (int x = 0; x < W; x += 3) Set(px, W, H, x, Mathf.RoundToInt(s.y), Color.white);
            }
            void Mark(Transform t, Color c)
            {
                if (t == null) return;
                var s = cam.WorldToScreenPoint(t.position);
                for (int k = -7; k <= 7; k++) { Set(px, W, H, Mathf.RoundToInt(s.x) + k, Mathf.RoundToInt(s.y), c); Set(px, W, H, Mathf.RoundToInt(s.x), Mathf.RoundToInt(s.y) + k, c); }
            }
            Mark(gm.sight, Color.cyan); Mark(gm.grip, Color.green); Mark(gm.foregrip, Color.yellow); Mark(gm.muzzle, Color.red); Mark(gm.opticMount, Color.magenta);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes($"{Cmd}/gunparts_{id}.png", tex.EncodeToPNG());
            // the same without the gun's own sights (what is left when an optic is fitted), mount marked
            if (gm.ironSights != null && gm.ironSights.Length > 0)
            {
                foreach (var r in gm.ironSights) if (r != null) r.enabled = false;
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                px = tex.GetPixels(); Mark(gm.opticMount, Color.magenta); tex.SetPixels(px); tex.Apply();
                File.WriteAllBytes($"{Cmd}/gunparts_{id}_noirons.png", tex.EncodeToPNG());
                foreach (var r in gm.ironSights) if (r != null) r.enabled = true;
            }
            foreach (var r in gm.Lenses) if (r != null) r.enabled = false;   // rear view: as the first-person gun shows it

            // rear view down the sight line from just behind the sight (near plane cuts the stock away), 1 cm grid
            if (gm.sight != null)
            {
                Vector3 s0 = go.transform.InverseTransformPoint(gm.sight.position);
                float zCam = gm.opticMount != null ? go.transform.InverseTransformPoint(gm.opticMount.position).z - 0.12f : s0.z - 0.03f;
                cam.orthographicSize = 0.05f;
                cam.transform.SetPositionAndRotation(go.transform.TransformPoint(new Vector3(0f, s0.y, zCam)), go.transform.rotation);
                var rt2 = new RenderTexture(600, 600, 24) { antiAliasing = 4 };
                var t2 = new Texture2D(600, 600, TextureFormat.RGB24, false);
                cam.targetTexture = rt2; cam.Render();
                RenderTexture.active = rt2; t2.ReadPixels(new Rect(0, 0, 600, 600), 0, 0); RenderTexture.active = null;
                var p2 = t2.GetPixels();
                for (int k = -5; k <= 5; k++)
                {
                    // 1 cm lines: 600 px over 10 cm
                    int c = 300 + k * 60;
                    for (int q = 0; q < 600; q += 2) { Set(p2, 600, 600, c, q, k == 0 ? Color.white : Color.gray); Set(p2, 600, 600, q, c, k == 0 ? Color.white : Color.gray); }
                }
                t2.SetPixels(p2); t2.Apply();
                File.WriteAllBytes($"{Cmd}/gunparts_{id}_rear.png", t2.EncodeToPNG());
                log.AppendLine($"   rear view centre (0, {s0.y:F3}) from z {zCam:F3}, 1 cm grid");
                cam.targetTexture = rt; Object.DestroyImmediate(rt2); Object.DestroyImmediate(t2);
            }
            Object.DestroyImmediate(go);
        }

        // where the pack optics have their pivot (the point that sits on the mount)
        var cat = ArmoryBuild.Catalog();
        log.AppendLine("== optic pivots (bounds relative to the prefab pivot)");
        foreach (var a in cat.attachments.Where(a => a != null && a.slot == AttachSlot.Optic && a.prefab != null && a.reticle > 0 && !string.IsNullOrEmpty(a.fits)).OrderBy(a => a.name))
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(a.prefab, scene);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            Bounds b = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            log.AppendLine($"   {a.name,-34} r{a.reticle} x{a.magnification:F0} z {b.min.z:F3}..{b.max.z:F3} y {b.min.y:F3}..{b.max.y:F3} eye {a.eye.ToString("F3")} lensR {a.lensRadius:F4}");
            Object.DestroyImmediate(go);
        }

        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        EditorSceneManager.ClosePreviewScene(scene);
        File.WriteAllText($"{Cmd}/gunparts.txt", log.ToString());
        Debug.Log("[GunRails] survey written");
    }

    // ------------------------------------------------------------------ fit
    const string PartsDir = GunDir + "/Parts";

    [MenuItem("Tools/NoMansLand/Armory/Fit Optic Rails (M4, MP5)")]
    public static void FitMenu()
    {
        foreach (var id in new[] { "M4", "MP5" })
        {
            string path = $"{GunDir}/GUN_{id}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            var gm = root.GetComponent<GunModel>();
            string msg = gm != null ? Apply(root, gm, id) : "no GunModel";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[GunRails] {id}: {msg}");
        }
        AssetDatabase.SaveAssets();
    }

    /// <summary>Called by the Armory builder on a freshly built sketch gun (canonical space, grip at the origin) and by the menu.</summary>
    public static string Apply(GameObject root, GunModel gm, string id)
    {
        switch (id)
        {
            case "M4": return M4(root, gm);
            case "MP5": return MP5(root, gm);
        }
        return "no rail work";
    }

    // Glass of a built-in sight: face-on triangles inside the window box that are tall (a pane, or a strip of one)
    // or a small square in the middle (the sight's own painted reticle). Frame posts reach outside the box, frame
    // bars are low, hood bits are small.
    static bool IsGlass(Vector3 a, Vector3 b, Vector3 c, float halfX, float y0, float y1, float z0, float z1)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.sqrMagnitude < 1e-14f || Mathf.Abs(n.normalized.z) < 0.85f) return false;
        float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y)), minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
        float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
        float mz = (a.z + b.z + c.z) / 3f, mx = (a.x + b.x + c.x) / 3f;
        if (mz < z0 || mz > z1 || Mathf.Max(Mathf.Abs(maxX), Mathf.Abs(minX)) > halfX || minY < y0 || maxY > y1) return false;
        return maxY - minY > 0.02f || (maxX - minX > 0.008f && maxY - minY > 0.008f && Mathf.Abs(mx) < 0.008f);
    }

    // back to the model's own mesh (the menu can run again on an already split prefab)
    static void Unsplit(MeshRenderer r)
    {
        foreach (Transform c in r.transform.Cast<Transform>().ToList())
            if (c.name == "DotHousing" || c.name == "DotGlass" || c.name == "SightGlass" || c.name == "Part2") Object.DestroyImmediate(c.gameObject);
        var mf = r.GetComponent<MeshFilter>();
        var src = mf != null ? PrefabUtility.GetCorrespondingObjectFromSource(mf) : null;
        if (src != null && src.sharedMesh != null) mf.sharedMesh = src.sharedMesh;
    }

    // M4 flat-top: the fitted optic replaces the EOTech on the receiver rail; the EOTech's glass (and its painted
    // reticle) is hidden on the first-person gun so the view through the window is clear (the holo ring is drawn).
    static string M4(GameObject root, GunModel gm)
    {
        var rs = root.GetComponentsInChildren<MeshRenderer>(true);
        var eotech = rs.FirstOrDefault(r => r.sharedMaterials.Any(m => m != null && m.name.StartsWith("GUN_M4_Scope")));
        if (eotech == null) return "EOTech not found";
        Unsplit(eotech);
        var eb = PartBounds(eotech, root.transform, out _);
        // rail top: the receiver just behind the EOTech's base
        float rail = TopY(root.transform, r => r != eotech && r.sharedMaterials.Any(m => m != null && m.name.StartsWith("GUN_M4_Receiver")), eb.min.z - 0.05f, eb.min.z - 0.005f, 0.012f);
        if (rail == float.MinValue) return "rail not found";
        // window: 3.7 x 3.0 cm (rear view), panes at the back and front of the hood
        float wy = gm.sight != null ? gm.sight.localPosition.y : 0.161f;
        int[] counts = new int[3];
        var parts = Split(eotech, root.transform, "M4_EOTech", (a, b, c) => IsGlass(a, b, c, 0.0186f, wy - 0.0125f, wy + 0.0205f, eb.min.z, eb.max.z) ? 2 : 0, counts, "Part1", "SightGlass");
        var glass = parts[2];
        gm.builtInLenses = glass != null ? new[] { glass } : null;
        gm.opticMount = MountMarker(root.transform, gm.opticMount, new Vector3(0f, rail, eb.center.z - 0.015f));
        gm.ironSights = glass != null ? new[] { eotech, glass } : new[] { eotech };
        gm.allowOptic = true;
        return $"rail top {rail:F3}, mount {gm.opticMount.localPosition:F3}, glass tris {counts[2]} of {counts[0] + counts[2]}, EOTech hidden with an optic";
    }

    // MP5: the model carries a small red dot on a top rail. Its housing and glass become their own renderers (the glass
    // is hidden on the first-person gun, the whole dot goes when an optic is fitted), the eye moves into its window.
    static string MP5(GameObject root, GunModel gm)
    {
        var objs = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Object_")).ToList();
        if (objs.Count == 0) return "mesh not found";
        foreach (var r in objs) Unsplit(r);
        var all = AllVerts(root.transform, r => objs.Contains(r as MeshRenderer));
        // rail top in front of the dot, then the dot: everything standing on the rail between the receiver's ends
        float rail = float.MinValue;
        foreach (var v in all) if (v.z > 0.12f && v.z < 0.18f && Mathf.Abs(v.x) < 0.012f) rail = Mathf.Max(rail, v.y);
        if (rail == float.MinValue) return "rail not found";
        float railMin = float.MaxValue, railMax = float.MinValue;
        foreach (var v in all) if (Mathf.Abs(v.y - rail) < 0.0015f && Mathf.Abs(v.x) < 0.012f && v.z > -0.05f && v.z < 0.25f) { railMin = Mathf.Min(railMin, v.z); railMax = Mathf.Max(railMax, v.z); }
        float dz0 = float.MaxValue, dz1 = float.MinValue;
        foreach (var v in all) if (v.y > rail + 0.004f && v.z > railMin - 0.01f && v.z < railMax && Mathf.Abs(v.x) < 0.03f) { dz0 = Mathf.Min(dz0, v.z); dz1 = Mathf.Max(dz1, v.z); }
        if (dz0 > dz1) return "dot not found";
        dz0 -= 0.004f; dz1 += 0.004f;

        // housing: everything standing on the rail there; glass: two panes (3.2 x 3.1 cm) inside the frame, whose posts
        // reach out to 1.73 cm
        int Classify(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 m = (a + b + c) / 3f;
            float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y)), minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
            if (m.z < dz0 || m.z > dz1 || Mathf.Abs(m.x) > 0.03f || maxY < rail + 0.0025f || minY < rail - 0.012f) return 0;
            return IsGlass(a, b, c, 0.0166f, rail + 0.0083f, rail + 0.0405f, dz0, dz1) ? 2 : 1;
        }
        var housing = new List<Renderer>(); var glass = new List<Renderer>();
        int[] counts = new int[3];
        foreach (var r in objs)
        {
            var parts = Split(r, root.transform, "MP5_" + r.name, Classify, counts, "DotHousing", "DotGlass");
            if (parts[1] != null) housing.Add(parts[1]);
            if (parts[2] != null) glass.Add(parts[2]);
        }
        if (glass.Count == 0) return $"dot z {dz0:F3}..{dz1:F3}: no glass found (tris {counts[0]}/{counts[1]}/{counts[2]})";
        // eye: centre of the glass, at its rear pane
        Bounds gb = default; bool any = false;
        foreach (var g in glass) { var b = PartBounds(g, root.transform, out _); if (!any) { gb = b; any = true; } else gb.Encapsulate(b); }
        gm.sight.localPosition = new Vector3(0f, gb.center.y, gb.min.z);
        gm.scopeRadius = Mathf.Min(gb.extents.x, gb.extents.y);
        gm.builtInDot = true; gm.builtInHolo = false; gm.builtInScope = false;
        gm.builtInLenses = glass.ToArray();
        gm.ironSights = housing.Concat(glass).ToArray();
        // optic mount: on the rail, a little behind its middle so long scopes clear the front sight
        gm.opticMount = MountMarker(root.transform, gm.opticMount, new Vector3(0f, rail, (railMin + railMax) * 0.5f - 0.015f));
        gm.allowOptic = true;
        return $"rail top {rail:F4} z {railMin:F3}..{railMax:F3}, dot z {dz0:F3}..{dz1:F3}, glass {gb.min:F3}..{gb.max:F3}, tris body/housing/glass {counts[0]}/{counts[1]}/{counts[2]}, eye {gm.sight.localPosition:F3}, mount {gm.opticMount.localPosition:F3}";
    }

    [MenuItem("Tools/NoMansLand/Armory/Debug Sight Windows")]
    public static void DebugWindows()
    {
        var sb = new StringBuilder();
        foreach (var (id, part, x, y0, y1, z0, z1) in new[] { ("GUN_M4", "polySurface509", 0.019f, 0.150f, 0.182f, 0.03f, 0.14f), ("GUN_MP5", "DotHousing", 0.017f, 0.147f, 0.182f, 0.05f, 0.105f) })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{GunDir}/{id}.prefab");
            var root = prefab.transform;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true).Where(r => r.name == part))
            {
                var m = MeshOf(r); var mx = root.worldToLocalMatrix * r.transform.localToWorldMatrix; var vs = m.vertices;
                sb.AppendLine($"== {id} {Path(r.transform, root)} subs {m.subMeshCount}");
                var rows = new List<string>();
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s);
                    for (int k = 0; k + 2 < t.Length; k += 3)
                    {
                        Vector3 a = mx.MultiplyPoint3x4(vs[t[k]]), b = mx.MultiplyPoint3x4(vs[t[k + 1]]), c = mx.MultiplyPoint3x4(vs[t[k + 2]]);
                        Vector3 ce = (a + b + c) / 3f;
                        if (Mathf.Abs(ce.x) > x || ce.y < y0 || ce.y > y1 || ce.z < z0 || ce.z > z1) continue;
                        var n = Vector3.Cross(b - a, c - a).normalized;
                        if (Mathf.Abs(n.z) < 0.3f) continue;
                        float xs = Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                        float ys = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                        rows.Add($"   s{s} z {ce.z:F4} c ({ce.x:F4},{ce.y:F4}) span {xs * 1000f:F1}x{ys * 1000f:F1}mm nz {n.z:F2} uv {m.uv[t[k]].x:F2},{m.uv[t[k]].y:F2}");
                    }
                }
                foreach (var row in rows.OrderBy(q => q)) sb.AppendLine(row);
            }
        }
        File.WriteAllText($"{Cmd}/windows.txt", sb.ToString());
        Debug.Log("[GunRails] windows written");
    }

    static Transform MountMarker(Transform root, Transform existing, Vector3 pos)
    {
        var t = existing;
        if (t == null) { t = root.Find("OpticMount"); }
        if (t == null) { t = new GameObject("OpticMount").transform; t.SetParent(root, false); }
        t.localPosition = pos; t.localRotation = Quaternion.identity;
        return t;
    }

    // highest point of the selected renderers in a slice along the barrel, near the bore line
    static float TopY(Transform root, System.Func<Renderer, bool> use, float z0, float z1, float halfX)
    {
        float top = float.MinValue;
        foreach (var v in AllVerts(root, use)) if (v.z >= z0 && v.z <= z1 && Mathf.Abs(v.x) <= halfX) top = Mathf.Max(top, v.y);
        return top;
    }

    // Splits renderer r's mesh by triangle class (gun space): class 0 stays on r, classes 1 and 2 become child renderers.
    static Renderer[] Split(MeshRenderer r, Transform root, string prefix, System.Func<Vector3, Vector3, Vector3, int> classify, int[] counts, string name1 = "Part1", string name2 = "Part2")
    {
        var res = new Renderer[3];
        var mf = r.GetComponent<MeshFilter>();
        var src = mf != null ? mf.sharedMesh : null;
        if (src == null) return res;
        var mx = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
        var v = src.vertices;
        var g = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) g[i] = mx.MultiplyPoint3x4(v[i]);
        int subs = src.subMeshCount;
        var lists = new List<int>[3, subs];
        for (int c = 0; c < 3; c++) for (int s = 0; s < subs; s++) lists[c, s] = new List<int>();
        for (int s = 0; s < subs; s++)
        {
            var tri = src.GetTriangles(s);
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int c = classify(g[tri[k]], g[tri[k + 1]], g[tri[k + 2]]);
                lists[c, s].Add(tri[k]); lists[c, s].Add(tri[k + 1]); lists[c, s].Add(tri[k + 2]);
                counts[c]++;
            }
        }
        string[] names = { "Body", name1, name2 };
        Directory.CreateDirectory(PartsDir);
        for (int c = 0; c < 3; c++)
        {
            int n = 0; for (int s = 0; s < subs; s++) n += lists[c, s].Count;
            if (n == 0 && c > 0) continue;
            var m = Object.Instantiate(src);
            m.name = prefix + "_" + names[c];
            for (int s = 0; s < subs; s++) m.SetTriangles(lists[c, s], s, false);
            m.RecalculateBounds();
            m = SaveMesh(m, $"{PartsDir}/{m.name}.asset");
            if (c == 0) { mf.sharedMesh = m; res[0] = r; continue; }
            var go = new GameObject(names[c]);
            go.transform.SetParent(r.transform, false);
            go.layer = r.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var nr = go.AddComponent<MeshRenderer>();
            nr.sharedMaterials = r.sharedMaterials;
            nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows;
            res[c] = nr;
        }
        return res;
    }

    // a new mesh asset, or the existing one refilled through the mesh API (keeps its GUID; CopySerialized into a loaded
    // mesh left the old triangles on the GPU)
    static Mesh SaveMesh(Mesh m, string path)
    {
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(m, path); return m; }
        old.Clear();
        old.indexFormat = m.indexFormat;
        old.SetVertices(m.vertices);
        if (m.normals.Length > 0) old.SetNormals(m.normals);
        if (m.tangents.Length > 0) old.SetTangents(m.tangents);
        if (m.colors32.Length > 0) old.SetColors(m.colors32);
        var uv = new List<Vector4>();
        for (int ch = 0; ch < 8; ch++) { uv.Clear(); m.GetUVs(ch, uv); if (uv.Count > 0) old.SetUVs(ch, uv); }
        old.subMeshCount = m.subMeshCount;
        for (int s = 0; s < m.subMeshCount; s++) old.SetTriangles(m.GetTriangles(s), s, false);
        old.RecalculateBounds();
        Object.DestroyImmediate(m);
        EditorUtility.SetDirty(old);
        return old;
    }

    static string Path(Transform t, Transform root)
    {
        var s = t.name;
        while (t.parent != null && t.parent != root) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }

    static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;

    // vertices the triangles use (split meshes keep every vertex of the source mesh)
    static IEnumerable<Vector3> UsedVerts(Mesh m)
    {
        var vs = m.vertices;
        var used = new bool[vs.Length];
        for (int s = 0; s < m.subMeshCount; s++) foreach (int i in m.GetTriangles(s)) used[i] = true;
        for (int i = 0; i < vs.Length; i++) if (used[i]) yield return vs[i];
    }

    static Bounds PartBounds(Renderer r, Transform root, out int count)
    {
        var b = new Bounds(); count = 0;
        var m = MeshOf(r);
        if (m == null) return b;
        var mx = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
        foreach (var v in UsedVerts(m)) { var p = mx.MultiplyPoint3x4(v); if (count++ == 0) b = new Bounds(p, Vector3.zero); else b.Encapsulate(p); }
        return b;
    }

    static List<Vector3> AllVerts(Transform root, System.Func<Renderer, bool> use)
    {
        var res = new List<Vector3>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || !use(r)) continue;
            var m = MeshOf(r);
            if (m == null) continue;
            var mx = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
            foreach (var v in UsedVerts(m)) res.Add(mx.MultiplyPoint3x4(v));
        }
        return res;
    }

    static void Set(Color[] px, int W, int H, int x, int y, Color c) { if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = c; }
}
