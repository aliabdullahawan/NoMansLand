using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

// How well can soldiers be seen? The six soldiers stand at fixed places (6 spots, 6 to 70 m away) under all eight skies.
// Every picture is drawn four times: normal, without the soldiers, with the soldiers as coloured masks, and with the
// soldiers in URP's plain material (no shine), so the difference between a soldier and the ground behind is a number,
// and what the shine adds is a number too:
//   line  = how clear the clearest part of his outline is against the background right beside it
//   edge  = colour difference (Lab) between the outline of the soldier and the background right next to it
//   body  = colour difference between the soldier's pixels and what is behind them
//   hid   = share of his pixels that nobody can tell from the background (difference below 8)
// Library/MansLandCmd/look_<tag>.csv and look_<tag>_*.jpg; the tag is read from look_tag.txt. The places are kept in
// look_layout.txt, so "before" and "after" show exactly the same thing.
public static partial class BattlePlayTest
{
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Soldier Look")] static void LookMenu() => Begin("look");

    const string Dir = "Library/MansLandCmd/";
    static readonly int[] LookPoints = { 2, 6, 10, 13, 16, 18 };       // one capture point of every sector
    static readonly float[] LookDist = { 6f, 11f, 18f, 28f, 45f, 70f };
    class LookPlace { public Vector3 eye; public Vector3[] pos = new Vector3[6]; public bool[] ok = new bool[6]; }

    static Camera _lookCam;
    static SoldierBody[] _lookMen;
    static Material[] _lookMask;

    static IEnumerator Look()
    {
        string tag = File.Exists(Dir + "look_tag.txt") ? File.ReadAllText(Dir + "look_tag.txt").Trim() : "now";
        var main = Camera.main;
        var go = new GameObject("LookCam");
        _lookCam = go.AddComponent<Camera>();
        _lookCam.CopyFrom(main); _lookCam.targetTexture = null; _lookCam.enabled = false; _lookCam.fieldOfView = 60f; _lookCam.nearClipPlane = 0.05f;
        var d0 = main.GetComponent<UniversalAdditionalCameraData>(); var d1 = _lookCam.GetUniversalAdditionalCameraData();
        d1.renderPostProcessing = true; if (d0 != null) { d1.volumeLayerMask = d0.volumeLayerMask; d1.antialiasing = d0.antialiasing; }
        d1.renderShadows = true;

        var cat = WeaponCatalog.I;
        _lookMen = new SoldierBody[6]; _lookMask = new Material[6];
        Color[] pure = { new Color(1, 0, 0), new Color(0, 1, 0), new Color(0, 0, 1), new Color(1, 1, 0), new Color(0, 1, 1), new Color(1, 0, 1) };
        for (int i = 0; i < 6; i++)
        {
            var g = new GameObject("LookMan" + i); g.SetActive(false);
            var sb = g.AddComponent<SoldierBody>();
            sb.standalone = true; sb.team = i / 3; sb.variant = i % 3; sb.weapon = cat.primaries[(i * 5) % cat.primaries.Length];
            g.SetActive(true);
            _lookMen[i] = sb;
            _lookMask[i] = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            _lookMask[i].SetColor("_Color", pure[i]); _lookMask[i].SetInt("_ZWrite", 1); _lookMask[i].SetInt("_Cull", 0); _lookMask[i].SetInt("_SrcBlend", 1); _lookMask[i].SetInt("_DstBlend", 0);
        }
        // the player himself out of the pictures
        foreach (var r in Me.GetComponentsInChildren<Renderer>(true)) r.enabled = false;

        var places = Layout();
        var csv = new StringBuilder("sky,spot,man,dist,pixels,L,edge,body,hid,line,L0,edge0,body0,hid0,line0\n");
        var sums = new Dictionary<string, float[]>();
        string only = File.Exists(Dir + "look_skies.txt") ? File.ReadAllText(Dir + "look_skies.txt").Trim() : "";
        for (int sky = 0; sky < TimeOfDayApplier.Presets.Length; sky++)
        {
            string sn = TimeOfDayApplier.Names[sky];
            if (only != "" && !only.Split(',').Contains(sn)) continue;
            TimeOfDayApplier.Set(sky); yield return 1f;
            for (int s = 0; s < places.Count; s++)
            {
                var pl = places[s];
                for (int i = 0; i < 6; i++)
                {
                    var t = _lookMen[i].transform;
                    t.position = pl.ok[i] ? pl.pos[i] : new Vector3(0f, -500f, i * 5f);
                    float yaw = Quaternion.LookRotation(Flat(pl.eye - pl.pos[i])).eulerAngles.y + (i * 53 + s * 31) % 120 - 60f;
                    t.rotation = Quaternion.Euler(0f, yaw, 0f);
                    _lookMen[i].testVelocity = i % 3 == 1 ? new Vector3(0f, 0f, 1.6f) : Vector3.zero;
                    _lookMen[i].testCrouch = i % 3 == 2 && s % 2 == 1;
                }
                Vector3 mid = Vector3.zero; int n = 0;
                for (int i = 0; i < 6; i++) if (pl.ok[i]) { mid += (pl.pos[i] + Vector3.up * 1.1f - pl.eye).normalized; n++; }
                _lookCam.transform.SetPositionAndRotation(pl.eye, Quaternion.LookRotation(n > 0 ? mid / n : Vector3.forward));
                yield return 0.7f;
                Measure(tag, sn, s, pl, csv, sums);
            }
            var row = Row(tag, sn, places[1].eye); while (row.MoveNext()) yield return row.Current;
        }
        File.WriteAllText(Dir + "look_" + tag + ".csv", csv.ToString());
        string Say(float[] v) => $"line {v[10] / v[0]:0.0} -> {v[5] / v[0]:0.0} ({100f * (v[5] / v[10] - 1f):+0;-0}%), edge {v[7] / v[0]:0.0} -> {v[2] / v[0]:0.0}, body {v[8] / v[0]:0.0} -> {v[3] / v[0]:0.0}, hidden {100f * v[9] / v[0]:0}% -> {100f * v[4] / v[0]:0}%, brightness {v[6] / v[0]:0.0} -> {v[1] / v[0]:0.0}";
        var all = new float[11];
        foreach (var kv in sums)
        {
            for (int k = 0; k < 11; k++) all[k] += kv.Value[k];
            Log($"look {tag} {kv.Key}: {Say(kv.Value)}");
        }
        Log($"look {tag} ALL ({all[0]:0} views, plain -> shiny): {Say(all)}");
        foreach (var m in _lookMen) Object.Destroy(m.gameObject);
        Object.Destroy(go);
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

    // ------------------------------------------------------------------ the fixed places
    static bool TreeBetween(Vector3 a, Vector3 b, float r)
    {
        foreach (var t in Terrain.activeTerrains)
        {
            var td = t.terrainData; if (td == null) continue;
            Vector3 o = t.transform.position, size = td.size; Vector2 a2 = new Vector2(a.x, a.z), ab = new Vector2(b.x, b.z) - a2; float l2 = Mathf.Max(0.01f, ab.sqrMagnitude);
            foreach (var tr in td.treeInstances)
            {
                Vector3 p = o + Vector3.Scale(tr.position, size); var p2 = new Vector2(p.x, p.z);
                float k = Mathf.Clamp01(Vector2.Dot(p2 - a2, ab) / l2);
                if ((a2 + ab * k - p2).sqrMagnitude < r * r) return true;
            }
        }
        return false;
    }

    static List<LookPlace> Layout()
    {
        string f = Dir + "look_layout.txt";
        var l = new List<LookPlace>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (File.Exists(f))
        {
            foreach (var line in File.ReadAllLines(f))
            {
                if (line.Trim() == "") continue;
                var n = line.Split(' ').Select(x => float.Parse(x, inv)).ToArray();
                var p = new LookPlace { eye = new Vector3(n[0], n[1], n[2]) };
                for (int i = 0; i < 6; i++) { p.ok[i] = n[3 + i * 4] > 0f; p.pos[i] = new Vector3(n[4 + i * 4], n[5 + i * 4], n[6 + i * 4]); }
                l.Add(p);
            }
            return l;
        }
        var sb = new StringBuilder();
        for (int s = 0; s < LookPoints.Length; s++)
        {
            int pt = LookPoints[s];
            LookPlace best = null; int bn = -1;
            foreach (var c in BattleMap.PointSpots(pt).Concat(BattleMap.SectorSpots(BattleMap.Points[pt].sector).Take(30)))
            {
                Vector3 eye = c + Vector3.up * 1.7f;
                for (int dir = 0; dir < 360; dir += 45)
                {
                    var p = new LookPlace { eye = eye }; int n = 0; var used = new List<float>();
                    for (int i = 5; i >= 0; i--)
                    {
                        float dist = LookDist[(i + s) % 6]; float space = Mathf.Max(4f, Mathf.Atan2(1.2f, dist) * Mathf.Rad2Deg + 3f);
                        for (int a = -26; a <= 26; a += 3)
                        {
                            int ang = a * ((i & 1) == 0 ? 1 : -1);
                            if (used.Any(u => Mathf.Abs(u - ang) < space)) continue;
                            Vector3 q = c + Quaternion.Euler(0f, dir + ang, 0f) * Vector3.forward * dist;
                            if (!NavMesh.SamplePosition(BattleMap.Ground(q.x, q.z), out NavMeshHit h, 1.2f, NavMesh.AllAreas)) continue;
                            q = h.position;
                            if (Physics.Linecast(eye, q + Vector3.up * 0.7f, ~(1 << 2), QueryTriggerInteraction.Ignore) || Physics.Linecast(eye, q + Vector3.up * 1.7f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                            if (TreeBetween(eye, q, 1.1f)) continue;
                            p.pos[i] = q; p.ok[i] = true; used.Add(ang); n++;
                            break;
                        }
                    }
                    if (n > bn) { bn = n; best = p; }
                    if (bn == 6) break;
                }
                if (bn == 6) break;
            }
            l.Add(best);
            Log($"look spot {s}: point {Match.Letter(pt)} eye {best.eye:F0}, {bn} of 6 soldiers placed");
            sb.Append(string.Format(inv, "{0:F3} {1:F3} {2:F3}", best.eye.x, best.eye.y, best.eye.z));
            for (int i = 0; i < 6; i++) sb.Append(string.Format(inv, " {0} {1:F3} {2:F3} {3:F3}", best.ok[i] ? 1 : 0, best.pos[i].x, best.pos[i].y, best.pos[i].z));
            sb.AppendLine();
        }
        File.WriteAllText(f, sb.ToString());
        return l;
    }

    // ------------------------------------------------------------------ pictures and numbers
    static Color32[] Render(Camera cam, int W, int H, bool post, string save = null)
    {
        var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt; cam.aspect = W / (float)H;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = post;
        cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
        if (save != null) File.WriteAllBytes(Dir + save + ".jpg", tex.EncodeToJPG(90));
        var px = tex.GetPixels32();
        Object.DestroyImmediate(tex);
        return px;
    }

    static Vector3 Lab(Color32 c)
    {
        Color l = ((Color)c).linear;
        float X = (0.4124f * l.r + 0.3576f * l.g + 0.1805f * l.b) / 0.9505f, Y = 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b, Z = (0.0193f * l.r + 0.1192f * l.g + 0.9505f * l.b) / 1.089f;
        float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
        float fx = F(X), fy = F(Y), fz = F(Z);
        return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
    }

    static void Measure(string tag, string sky, int spot, LookPlace pl, StringBuilder csv, Dictionary<string, float[]> sums)
    {
        const int W = 1600, H = 900;
        var rends = _lookMen.Select(m => m.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy).ToArray()).ToArray();
        var A = Render(_lookCam, W, H, true, $"look_{tag}_{spot}_{sky}");
        var mats = rends.Select(rs => rs.Select(r => r.sharedMaterials).ToArray()).ToArray();
        for (int i = 0; i < 6; i++) foreach (var r in rends[i]) { var m = new Material[r.sharedMaterials.Length]; for (int k = 0; k < m.Length; k++) m[k] = _lookMask[i]; r.sharedMaterials = m; }
        var M = Render(_lookCam, W, H, false);
        for (int i = 0; i < 6; i++) for (int k = 0; k < rends[i].Length; k++) rends[i][k].sharedMaterials = mats[i][k].Select(Plain).ToArray();
        var P = Render(_lookCam, W, H, true, tag == "pairs" ? $"look_plain_{spot}_{sky}" : null);
        for (int i = 0; i < 6; i++) for (int k = 0; k < rends[i].Length; k++) rends[i][k].sharedMaterials = mats[i][k];
        foreach (var rs in rends) foreach (var r in rs) r.forceRenderingOff = true;
        var B = Render(_lookCam, W, H, true);
        foreach (var rs in rends) foreach (var r in rs) r.forceRenderingOff = false;

        var id = new sbyte[W * H];
        for (int i = 0; i < id.Length; i++)
        {
            Color32 c = M[i]; int r = c.r > 100 ? 1 : c.r < 8 ? 0 : 9, g = c.g > 100 ? 1 : c.g < 8 ? 0 : 9, b = c.b > 100 ? 1 : c.b < 8 ? 0 : 9, code = r * 100 + g * 10 + b;
            id[i] = (sbyte)(code == 100 ? 0 : code == 10 ? 1 : code == 1 ? 2 : code == 110 ? 3 : code == 11 ? 4 : code == 101 ? 5 : -1);
        }
        for (int man = 0; man < 6; man++)
        {
            if (!pl.ok[man]) continue;
            if (!Compare(A, B, id, W, H, man, out int count, out var a) || !Compare(P, B, id, W, H, man, out _, out var p)) continue;
            csv.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3:F0},{4},{5:F1},{6:F1},{7:F1},{8:F2},{9:F1},{10:F1},{11:F1},{12:F1},{13:F2},{14:F1}", sky, spot, man, Vector3.Distance(pl.eye, pl.pos[man]), count,
                a[0], a[1], a[2], a[3], a[4], p[0], p[1], p[2], p[3], p[4]));
            string key = "sky " + sky;
            if (!sums.TryGetValue(key, out var v)) sums[key] = v = new float[11];
            v[0]++; for (int i = 0; i < 5; i++) { v[1 + i] += a[i]; v[6 + i] += p[i]; }
        }
    }

    // brightness, edge, body, hidden, line of one soldier in picture A against the same picture without soldiers (B)
    static bool Compare(Color32[] A, Color32[] B, sbyte[] id, int W, int H, int man, out int count, out float[] res)
    {
        res = null;
        int x0 = W, x1 = -1, y0 = H, y1 = -1; count = 0;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (id[y * W + x] == man) { count++; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        if (count < 60) return false;
        float L = 0f, body = 0f; int hid = 0;
        const int R = 4;
        int bx0 = Mathf.Max(R, x0 - R), bx1 = Mathf.Min(W - 1 - R, x1 + R), by0 = Mathf.Max(R, y0 - R), by1 = Mathf.Min(H - 1 - R, y1 + R), bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
        var flag = new byte[Mathf.Max(1, bw * bh)];       // 1 = outline (inside), 2 = background next to it
        for (int y = by0; y <= by1; y++)
            for (int x = bx0; x <= bx1; x++)
            {
                int p = y * W + x;
                if (id[p] != man) continue;
                var la = Lab(A[p]); L += la.x;
                float de = (la - Lab(B[p])).magnitude; body += de; if (de < 8f) hid++;
                if (id[p - 1] >= 0 && id[p + 1] >= 0 && id[p - W] >= 0 && id[p + W] >= 0) continue;
                for (int dy = -R; dy <= R; dy++) for (int dx = -R; dx <= R; dx++)
                {
                    if (dx * dx + dy * dy > R * R) continue;
                    int q = (y + dy) * W + x + dx, qi = id[q], fx = x + dx - bx0, fy = y + dy - by0;
                    if (fx < 0 || fy < 0 || fx >= bw || fy >= bh) continue;
                    if (qi == man) flag[fy * bw + fx] = 1; else if (qi < 0) flag[fy * bw + fx] = 2;
                }
            }
        // the outline in 4 x 5 pieces: each against the background right beside it. line = its clearest fifth: a thin
        // bright edge on a dark body is easy to see, an average would call it grey
        float edge = 0f, line = 0f, wsum = 0f; var px = new List<Vector3>(); var diff = new List<float>();
        for (int cy = 0; cy < 5; cy++) for (int cx = 0; cx < 4; cx++)
        {
            Vector3 ins = Vector3.zero, outs = Vector3.zero; int ni = 0, no = 0; px.Clear(); diff.Clear();
            for (int y = bh * cy / 5; y < bh * (cy + 1) / 5; y++) for (int x = bw * cx / 4; x < bw * (cx + 1) / 4; x++)
            {
                byte k = flag[y * bw + x]; if (k == 0) continue;
                var lab = Lab(A[(by0 + y) * W + bx0 + x]); if (k == 1) { ins += lab; ni++; px.Add(lab); } else { outs += lab; no++; }
            }
            if (ni < 5 || no < 5) continue;
            outs /= no;
            foreach (var c in px) diff.Add((c - outs).magnitude);
            diff.Sort(); int from = diff.Count * 4 / 5; float top = 0f; for (int i = from; i < diff.Count; i++) top += diff[i];
            float w = Mathf.Min(ni, no); edge += (ins / ni - outs).magnitude * w; line += top / (diff.Count - from) * w; wsum += w;
        }
        if (wsum < 1f) return false;
        res = new[] { L / count, edge / wsum, body / count, hid / (float)count, line / wsum };
        return true;
    }

    // the same soldier without the shine: URP's plain material with the same textures
    static readonly Dictionary<Material, Material> _plain = new Dictionary<Material, Material>();
    static Material Plain(Material m)
    {
        if (m == null || m.shader.name != "NoMansLand/Soldier") return m;
        if (_plain.TryGetValue(m, out var p) && p != null) return p;
        p = new Material(m) { shader = Shader.Find("Universal Render Pipeline/Lit") };
        if (m.IsKeywordEnabled("_EMISSION")) p.SetColor("_EmissionColor", m.name.StartsWith("SOL_Vanguard") ? Color.black : Color.white);
        return _plain[m] = p;
    }

    static IEnumerator Row(string tag, string sky, Vector3 eye)
    {
        Vector3 f = _lookCam.transform.forward; f.y = 0f; f.Normalize(); Vector3 right = Vector3.Cross(Vector3.up, f);
        Vector3 c = BattleMap.Ground(eye.x, eye.z) + f * 6.5f;
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = c + right * ((i - 2.5f) * 1.45f);
            if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out RaycastHit h, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p = h.point;
            _lookMen[i].transform.SetPositionAndRotation(p, Quaternion.LookRotation(-f) * Quaternion.Euler(0f, 25f - i * 10f, 0f));
            _lookMen[i].testVelocity = Vector3.zero; _lookMen[i].testCrouch = false;
        }
        yield return 1f;
        Vector3 look = c + Vector3.up * 1.0f;
        _lookCam.transform.position = look - f * 7.2f + Vector3.up * 0.55f; _lookCam.transform.LookAt(look);
        _lookCam.fieldOfView = 38f;
        Render(_lookCam, 1920, 900, true, $"look_{tag}_row_{sky}");
        const int C = 480;
        var sheet = new Texture2D(C * 6, C, TextureFormat.RGB24, false);
        _lookCam.fieldOfView = 28f;
        for (int i = 0; i < 6; i++)
        {
            var head = _lookMen[i].Anim != null ? _lookMen[i].Anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) continue;
            Vector3 hp = head.position + Vector3.up * 0.03f, ff = _lookMen[i].transform.forward;
            _lookCam.transform.position = hp + (ff + Vector3.Cross(Vector3.up, ff) * 0.35f).normalized * 1.7f + Vector3.up * 0.05f; _lookCam.transform.LookAt(hp - Vector3.up * 0.12f);
            sheet.SetPixels32(i * C, 0, C, C, Render(_lookCam, C, C, true));
        }
        sheet.Apply(); File.WriteAllBytes(Dir + $"look_{tag}_faces_{sky}.jpg", sheet.EncodeToJPG(92)); Object.DestroyImmediate(sheet);
        _lookCam.fieldOfView = 60f;
    }
}
