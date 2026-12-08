using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Survey of every sight in the catalog: a rear view (looking down the line of sight, glass hidden, so the open
// window shows the orange background) and a side view per optic, numbered, plus a text table of the glass parts
// (size, depth, window shape) and the other materials. Writes optics_rear.png / optics_side.png / optics.txt.
public static class OpticSurvey
{
    const string Cmd = "Library/MansLandCmd";

    [MenuItem("Tools/NoMansLand/Armory/Survey Optics")]
    public static void Run()
    {
        var cat = ArmoryBuild.Catalog();
        var optics = cat.attachments.Where(a => a != null && a.slot == AttachSlot.Optic && a.prefab != null && a.reticle > 0)
                                    .OrderBy(a => a.name).ToList();
        var scene = EditorSceneManager.NewPreviewScene();
        var camGo = new GameObject("Cam"); SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0.62f, 0.1f);
        cam.orthographic = true; cam.nearClipPlane = 0.001f; cam.farClipPlane = 20f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lg = new GameObject("Sun"); SceneManager.MoveGameObjectToScene(lg, scene);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 2.2f; lg.transform.rotation = Quaternion.Euler(30f, -50f, 0f);

        const int W = 200, H = 150, COLS = 8;
        int rows = (optics.Count + COLS - 1) / COLS;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var rear = new Texture2D(W * COLS, H * rows, TextureFormat.RGB24, false);
        var side = new Texture2D(W * COLS, H * rows, TextureFormat.RGB24, false);
        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        log.AppendLine("idx | asset | name | ret zoom | L x H x W (m) | eye(z) | lens: z, w x h, fill (0.785 round, 1 square) | other materials");
        for (int i = 0; i < optics.Count; i++)
        {
            var a = optics[i];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(a.prefab, scene);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            var rends = go.GetComponentsInChildren<Renderer>(true);
            Bounds b = default; bool any = false;
            foreach (var r in rends) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            var lenses = rends.Where(IsLens).ToList();
            var lensInfo = new List<string>();
            foreach (var r in lenses.OrderBy(r => r.bounds.center.z))
            {
                float fill = Fill(r);
                lensInfo.Add($"[{r.bounds.center.z:F3} {r.bounds.size.x * 1000f:F0}x{r.bounds.size.y * 1000f:F0}mm f{fill:F2}]");
                r.enabled = false;
            }
            var others = rends.Where(r => !IsLens(r)).SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct();

            int col = i % COLS, row = rows - 1 - i / COLS;
            // rear: looking down +Z from behind
            cam.transform.SetPositionAndRotation(new Vector3(b.center.x, b.center.y, b.min.z - 2f), Quaternion.identity);
            cam.orthographicSize = Mathf.Max(b.size.y, b.size.x * H / W) * 0.6f;
            Grab(cam, rt, cell);
            var px = cell.GetPixels();
            Mark(px, W, H, cam.WorldToScreenPoint(a.eye), Color.cyan);
            Digits(px, W, H, i);
            rear.SetPixels(col * W, row * H, W, H, px);
            // side: from +X (gun's right), muzzle to the right of the picture
            cam.transform.SetPositionAndRotation(new Vector3(b.max.x + 2f, b.center.y, b.center.z), Quaternion.LookRotation(Vector3.left));
            cam.orthographicSize = Mathf.Max(b.size.y, b.size.z * H / W) * 0.6f;
            Grab(cam, rt, cell);
            px = cell.GetPixels();
            Mark(px, W, H, cam.WorldToScreenPoint(a.eye), Color.cyan);
            Digits(px, W, H, i);
            side.SetPixels(col * W, row * H, W, H, px);

            log.AppendLine($"{i} | {a.name} | {a.displayName} | r{a.reticle} z{a.zoom:F0} | {b.size.z:F3}x{b.size.y:F3}x{b.size.x:F3} | {a.eye.z:F3} | {string.Join(" ", lensInfo)} | {string.Join(", ", others)}");
            Object.DestroyImmediate(go);
        }
        rear.Apply(); side.Apply();
        File.WriteAllBytes($"{Cmd}/optics_rear.png", rear.EncodeToPNG());
        File.WriteAllBytes($"{Cmd}/optics_side.png", side.EncodeToPNG());
        File.WriteAllText($"{Cmd}/optics.txt", log.ToString());
        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(rear); Object.DestroyImmediate(side); Object.DestroyImmediate(cell);
        EditorSceneManager.ClosePreviewScene(scene);
        Debug.Log($"[OpticSurvey] {optics.Count} optics");
    }

    // same rule as GunModel.FindLenses: every material is glass
    static bool IsLens(Renderer r)
    {
        var ms = r.sharedMaterials;
        if (ms.Length == 0) return false;
        foreach (var m in ms)
            if (m == null || (m.name.IndexOf("Lens", System.StringComparison.OrdinalIgnoreCase) < 0 && m.name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) < 0)) return false;
        return true;
    }

    // convex hull area / bounding box area of the glass seen down the line of sight (0.785 = round, 1 = square)
    static float Fill(Renderer r)
    {
        Mesh mesh = null;
        if (r is SkinnedMeshRenderer s) mesh = s.sharedMesh;
        else if (r.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;
        if (mesh == null || !mesh.isReadable) return -1f;
        var pts = mesh.vertices.Select(v => { var w = r.transform.TransformPoint(v); return new Vector2(w.x, w.y); }).Distinct().OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        if (pts.Count < 3) return -1f;
        var hull = new List<Vector2>();
        for (int pass = 0; pass < 2; pass++)
        {
            int start = hull.Count;
            foreach (var p in pass == 0 ? pts : Enumerable.Reverse(pts))
            {
                while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        float area = 0f;
        for (int k = 0; k < hull.Count; k++) { var p = hull[k]; var q = hull[(k + 1) % hull.Count]; area += p.x * q.y - q.x * p.y; }
        area = Mathf.Abs(area) * 0.5f;
        float bw = pts.Max(p => p.x) - pts.Min(p => p.x), bh = pts.Max(p => p.y) - pts.Min(p => p.y);
        return bw * bh > 1e-9f ? area / (bw * bh) : -1f;
    }

    static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

    static void Grab(Camera cam, RenderTexture rt, Texture2D cell)
    {
        cam.Render();
        RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); cell.Apply(); RenderTexture.active = null;
    }

    static void Mark(Color[] px, int W, int H, Vector3 s, Color c)
    {
        int cx = Mathf.RoundToInt(s.x), cy = Mathf.RoundToInt(s.y);
        for (int k = -4; k <= 4; k++)
        {
            Set(px, W, H, cx + k, cy, c); Set(px, W, H, cx, cy + k, c);
        }
    }

    static void Set(Color[] px, int W, int H, int x, int y, Color c) { if (x >= 0 && y >= 0 && x < W && y < H) px[y * W + x] = c; }

    // 3x5 digits, scaled x3, top-left corner
    static readonly string[] Font = { "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001", "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111" };
    static void Digits(Color[] px, int W, int H, int n)
    {
        string s = n.ToString();
        for (int d = 0; d < s.Length; d++)
        {
            string g = Font[s[d] - '0'];
            for (int gy = 0; gy < 5; gy++)
                for (int gx = 0; gx < 3; gx++)
                    for (int k = 0; k < 9; k++)
                    {
                        int x = 4 + d * 12 + gx * 3 + k % 3, y = H - 4 - gy * 3 - k / 3;
                        Set(px, W, H, x, y, g[gy * 3 + gx] == '1' ? Color.black : Color.white);
                    }
        }
    }
}
