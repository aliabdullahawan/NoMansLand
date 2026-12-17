using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Armory builder, helmet lights: H5, H5Women and Vanguard have lamps in their suits, the three realistic soldiers have
// none. They get what real soldiers carry: a small flashlight on the left side of the helmet and a marker light on the
// back of it. Both are put on the real helmet surface (found by a ray) and take over the bone weights of that very spot,
// so they stay on the helmet in every animation. They go out when the soldier dies (SoldierLook).
public static class SoldierGear
{
    const string MeshDir = ArmorySoldiers.Out + "/Meshes";
    const string Name = "HelmetLights";
    static readonly bool Log = false;    // true: print what every ray hits

    // directions seen from the middle of the head: x = his right, y = up, z = forward
    class Fit { public string id; public Vector3 lamp, marker, mid; public float sink = 0.005f; }

    static readonly Fit[] Fits =
    {
        new Fit { id = "Tactical",  lamp = new Vector3(-1f, 0.45f, 0.20f), marker = new Vector3(0.1f, 1f, -0.35f), mid = new Vector3(0f, 0f, 0.05f), sink = 0.010f },
        new Fit { id = "Mark",      lamp = new Vector3(-1f, 0.30f, 0.40f), marker = new Vector3(0f, 0.6f, -1f) },
        new Fit { id = "FinalEcho", lamp = new Vector3(-1f, 0.45f, 0.40f), marker = new Vector3(0f, 0.6f, -1f) },
    };

    [MenuItem("Tools/NoMansLand/Armory/Soldier Gear")]
    public static void Apply()
    {
        var shader = Shader.Find("NoMansLand/Soldier");
        if (shader == null) { Debug.LogError("[Armory] shader missing: NoMansLand/Soldier"); return; }
        var mats = new[] { Mat("SOL_Lamp_Body", shader, new Color(0.035f, 0.035f, 0.035f), 0.5f, Color.black, null),
                           Mat("SOL_Lamp_Glow", shader, new Color(0.30f, 0.30f, 0.30f), 0.9f, new Color(1f, 0.97f, 0.90f) * 6f, LensTexture()) };
        foreach (var f in Fits)
        {
            string p = ArmorySoldiers.SoldierPrefabs + "/SOL_" + f.id + ".prefab";
            if (!File.Exists(p)) { Debug.LogError("[Armory] soldier prefab missing: " + p); continue; }
            var root = PrefabUtility.LoadPrefabContents(p);
            try
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t != null && (t.name.StartsWith("Helmet") && (t.name == Name || t.name == "HelmetLamp" || t.name == "HelmetMarker"))).ToArray()) Object.DestroyImmediate(t.gameObject);
                var bones = ArmorySoldiers.MapBones(root.transform);
                if (!bones.TryGetValue("Head", out var head)) { Debug.LogError("[Armory] no head bone: " + f.id); continue; }
                var tris = HeadSurface(root, head, out Vector3 c); c += f.mid;
                var skin = new Skin();
                skin.Add(LampModel(), tris, c, f.lamp, f.sink, false, f.id + " flashlight");
                skin.Add(MarkerModel(), tris, c, f.marker, f.sink, true, f.id + " marker light");
                if (skin.v.Count == 0) continue;
                var go = new GameObject(Name); go.transform.SetParent(root.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = Save(skin.Fill, Name + "_" + f.id);
                r.bones = skin.bones.ToArray(); r.rootBone = head; r.sharedMaterials = mats;
                r.updateWhenOffscreen = true; r.skinnedMotionVectors = false;
                PrefabUtility.SaveAsPrefabAsset(root, p);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Armory] helmet lights fitted");
    }

    // ------------------------------------------------------------------ the helmet surface
    class Tri { public Vector3 a, b, c; public SkinnedMeshRenderer s; public BoneWeight wa, wb, wc; }

    static float On(BoneWeight x, HashSet<int> set) =>
        (set.Contains(x.boneIndex0) ? x.weight0 : 0f) + (set.Contains(x.boneIndex1) ? x.weight1 : 0f) + (set.Contains(x.boneIndex2) ? x.weight2 : 0f) + (set.Contains(x.boneIndex3) ? x.weight3 : 0f);

    // the surface that moves (mostly) with the head, and the middle of the skull
    static List<Tri> HeadSurface(GameObject root, Transform head, out Vector3 centre)
    {
        var res = new List<Tri>(); var xs = new List<float>(); var zs = new List<float>(); float top = float.MinValue;
        foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var onHead = new HashSet<int>(); for (int i = 0; i < s.bones.Length; i++) if (s.bones[i] != null && s.bones[i].IsChildOf(head)) onHead.Add(i);
            if (onHead.Count == 0) continue;
            var near = new HashSet<int>(onHead); for (int i = 0; i < s.bones.Length; i++) if (s.bones[i] == head.parent) near.Add(i);
            var m = new Mesh(); s.BakeMesh(m, true);
            var v = m.vertices; var t = m.triangles; var M = s.transform.localToWorldMatrix; var w = s.sharedMesh.boneWeights;
            for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
            for (int i = 0; i < t.Length; i += 3)
            {
                if (On(w[t[i]], near) < 0.5f || On(w[t[i + 1]], near) < 0.5f || On(w[t[i + 2]], near) < 0.5f) continue;
                res.Add(new Tri { a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], s = s, wa = w[t[i]], wb = w[t[i + 1]], wc = w[t[i + 2]] });
                if (On(w[t[i]], onHead) > 0.8f && v[t[i]].y > head.position.y + 0.06f) { xs.Add(v[t[i]].x); zs.Add(v[t[i]].z); top = Mathf.Max(top, v[t[i]].y); }
            }
            Object.DestroyImmediate(m);
        }
        // the middle of the skull: half way between the sides (without single loose corners), under the top
        if (xs.Count == 0) { centre = head.position + Vector3.up * 0.1f; return res; }
        xs.Sort(); zs.Sort();
        float Mid(List<float> l) => (l[(int)(l.Count * 0.03f)] + l[(int)(l.Count * 0.97f)]) * 0.5f;
        centre = new Vector3(Mid(xs), Mathf.Min(top - 0.115f, head.position.y + 0.14f), Mid(zs));
        Debug.Log($"[Armory] {root.name}: {res.Count} head triangles, top {top - head.position.y:F3}, middle {centre - head.position:F3} from the head bone");
        return res;
    }

    // how the surface around this point moves: the bones of all corners within 2.5 cm, the four strongest of them
    static List<(int bone, float w)> WeightsAround(List<Tri> tris, SkinnedMeshRenderer s, Vector3 p)
    {
        var sum = new Dictionary<int, float>();
        void Add(Vector3 v, BoneWeight w)
        {
            float k = 1f - (v - p).magnitude / 0.025f; if (k <= 0f) return;
            void One(int b, float x) { if (x > 0f) sum[b] = (sum.TryGetValue(b, out float o) ? o : 0f) + x * k; }
            One(w.boneIndex0, w.weight0); One(w.boneIndex1, w.weight1); One(w.boneIndex2, w.weight2); One(w.boneIndex3, w.weight3);
        }
        foreach (var t in tris) if (t.s == s) { Add(t.a, t.wa); Add(t.b, t.wb); Add(t.c, t.wc); }
        var best = sum.OrderByDescending(x => x.Value).Take(4).ToList(); float all = best.Sum(x => x.Value);
        return best.Select(x => (x.Key, x.Value / all)).ToList();
    }

    static Tri Outermost(List<Tri> tris, Vector3 o, Vector3 d, out Vector3 hit, out Vector3 normal)
    {
        float best = 0.05f; Tri res = null; hit = normal = Vector3.zero; var hits = new List<(float k, Tri t)>();
        foreach (var t in tris)
        {
            Vector3 e1 = t.b - t.a, e2 = t.c - t.a, p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f) continue;
            Vector3 s = o - t.a; float u = Vector3.Dot(s, p) / det; if (u < 0f || u > 1f) continue;
            Vector3 q = Vector3.Cross(s, e1); float v = Vector3.Dot(d, q) / det; if (v < 0f || u + v > 1f) continue;
            float k = Vector3.Dot(e2, q) / det;
            if (Log) hits.Add((k, t));
            if (k > best && k < 0.20f) { best = k; res = t; hit = o + d * k; normal = Vector3.Cross(e1, e2).normalized; }
        }
        if (Log) Debug.Log("[Armory] ray " + d.ToString("F2") + ": " + string.Join(" | ", hits.OrderBy(x => x.k).Select(x => $"{x.k:F3} {x.t.s.bones[x.t.wa.boneIndex0].name} {x.t.wa.weight0:F2}")));
        return res;
    }

    // ------------------------------------------------------------------ one skinned mesh out of the little models
    class Skin
    {
        public readonly List<Vector3> v = new List<Vector3>(); readonly List<Vector2> uv = new List<Vector2>(); readonly List<BoneWeight> w = new List<BoneWeight>();
        readonly List<int>[] t = { new List<int>(), new List<int>() };
        public readonly List<Transform> bones = new List<Transform>(); readonly List<Matrix4x4> binds = new List<Matrix4x4>();

        public void Add(Model m, List<Tri> tris, Vector3 c, Vector3 dir, float sink, bool flat, string what)
        {
            dir.Normalize();
            var hitTri = Outermost(tris, c, dir, out Vector3 hit, out Vector3 n);
            if (hitTri == null) { Debug.LogError("[Armory] no helmet surface for the " + what); return; }
            if (Vector3.Dot(n, dir) < 0f) n = -n;
            n = Vector3.Slerp(n, dir, 0.5f);                                    // straps and bolts: do not follow every bump
            // the flashlight looks forward and stands on the helmet with its foot; the marker lies flat on it
            var fwd = flat ? Vector3.ProjectOnPlane(Vector3.down, n) : Vector3.ProjectOnPlane(Vector3.forward, n);
            var place = Matrix4x4.TRS(hit - n * sink, Quaternion.LookRotation(fwd.normalized, n), Vector3.one);

            // the bones of this spot, and the way from the world back into the space its mesh was modelled in
            var bp = hitTri.s.sharedMesh.bindposes; var bl = hitTri.s.bones; var around = WeightsAround(tris, hitTri.s, hit);
            if (around.Count == 0) around.Add((hitTri.wa.boneIndex0, 1f));
            var M = new Matrix4x4(); var mine = new BoneWeight(); string log = "";
            for (int k = 0; k < around.Count; k++)
            {
                (int b, float x) = around[k];
                var X = bl[b].localToWorldMatrix * bp[b];
                for (int i = 0; i < 16; i++) M[i] += X[i] * x;
                int id = -1;
                for (int i = 0; i < bones.Count; i++) if (bones[i] == bl[b] && binds[i] == bp[b]) id = i;
                if (id < 0) { id = bones.Count; bones.Add(bl[b]); binds.Add(bp[b]); }
                if (k == 0) { mine.boneIndex0 = id; mine.weight0 = x; } else if (k == 1) { mine.boneIndex1 = id; mine.weight1 = x; } else if (k == 2) { mine.boneIndex2 = id; mine.weight2 = x; } else { mine.boneIndex3 = id; mine.weight3 = x; }
                log += $" {bl[b].name} {x:F2}";
            }
            var back = M.inverse * place; bool mirrored = back.determinant < 0f;
            int first = v.Count;
            foreach (var p in m.v) { v.Add(back.MultiplyPoint3x4(p)); w.Add(mine); }
            uv.AddRange(m.uv);
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < m.t[s].Count; i += 3)
                { t[s].Add(first + m.t[s][i]); t[s].Add(first + m.t[s][mirrored ? i + 2 : i + 1]); t[s].Add(first + m.t[s][mirrored ? i + 1 : i + 2]); }
            Debug.Log($"[Armory] {what} at {hit - c:F3} from the middle of the head, bones{log}");
        }

        public void Fill(Mesh m)
        {
            m.Clear(); m.SetVertices(v); m.SetUVs(0, uv); m.subMeshCount = 2;
            m.SetTriangles(t[0], 0); m.SetTriangles(t[1], 1);
            m.boneWeights = w.ToArray(); m.bindposes = binds.ToArray();
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); m.UploadMeshData(false);
        }
    }

    // ------------------------------------------------------------------ the two little models (metres, y = away from the helmet, z = forward)
    class Model
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] t = { new List<int>(), new List<int>() };
        void Quad(int s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            t[s].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        public void Box(int s, Vector3 c, Vector3 h)
        {
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up, w = Vector3.Cross(n, u);
                Vector3 N = Vector3.Scale(n, h), U = Vector3.Scale(u, h), Wd = Vector3.Scale(w, h);
                Quad(s, c + N - U - Wd, c + N + U - Wd, c + N + U + Wd, c + N - U + Wd, new Vector2(0.3f, 0.3f), new Vector2(0.3f, 0.7f), new Vector2(0.7f, 0.7f), new Vector2(0.7f, 0.3f));
            }
        }
        // a tube along z: rings of (z, radius), closed at both ends; the texture lies on it as seen from the front
        public void Tube(int s, Vector3 c, (float z, float r)[] rings, int seg = 16)
        {
            float max = rings.Max(x => x.r);
            Vector3 P(float z, float r, int k) { float a = k * Mathf.PI * 2f / seg; return c + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z); }
            Vector2 U(float r, int k) { float a = k * Mathf.PI * 2f / seg; return new Vector2(0.5f + Mathf.Cos(a) * 0.5f * r / max, 0.5f + Mathf.Sin(a) * 0.5f * r / max); }
            for (int i = 0; i + 1 < rings.Length; i++)
                for (int k = 0; k < seg; k++)
                    Quad(s, P(rings[i].z, rings[i].r, k), P(rings[i].z, rings[i].r, k + 1), P(rings[i + 1].z, rings[i + 1].r, k + 1), P(rings[i + 1].z, rings[i + 1].r, k),
                        U(rings[i].r, k), U(rings[i].r, k + 1), U(rings[i + 1].r, k + 1), U(rings[i + 1].r, k));
            foreach (int e in new[] { 0, rings.Length - 1 })
                for (int k = 0; k < seg; k++)
                {
                    int i = v.Count; v.Add(c + Vector3.forward * rings[e].z); v.Add(P(rings[e].z, rings[e].r, k)); v.Add(P(rings[e].z, rings[e].r, k + 1));
                    uv.Add(new Vector2(0.5f, 0.5f)); uv.Add(U(rings[e].r, k)); uv.Add(U(rings[e].r, k + 1));
                    t[s].AddRange(e == 0 ? new[] { i, i + 2, i + 1 } : new[] { i, i + 1, i + 2 });
                }
        }
    }

    static Model LampModel()
    {
        var b = new Model();
        var c = new Vector3(0f, 0.014f, 0f);
        b.Box(0, new Vector3(0f, 0.001f, -0.004f), new Vector3(0.007f, 0.009f, 0.016f));                                    // foot
        b.Tube(0, c, new[] { (-0.036f, 0.0060f), (-0.032f, 0.0085f), (0.010f, 0.0085f), (0.016f, 0.0115f), (0.034f, 0.0115f), (0.034f, 0.0095f), (0.029f, 0.0090f) });
        b.Tube(1, c, new[] { (0.0285f, 0.0092f), (0.0305f, 0.0055f) });                                                     // lens, a little inside the rim
        return b;
    }

    static Model MarkerModel()
    {
        var b = new Model();
        b.Box(0, new Vector3(0f, 0.003f, 0f), new Vector3(0.013f, 0.007f, 0.021f));
        b.Box(0, new Vector3(0f, 0.010f, -0.012f), new Vector3(0.009f, 0.002f, 0.006f));
        b.Box(1, new Vector3(0f, 0.0100f, 0.008f), new Vector3(0.008f, 0.005f, 0.009f));                                    // window, on the lower end
        return b;
    }

    // what a switched-on lamp looks like from the front: a bright middle, a darker reflector, a thin bright edge
    static Texture2D LensTexture()
    {
        const int N = 64; string p = ArmoryMat.TexDir + "/SOL_Lamp_Lens.png";
        var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = new Vector2((x + 0.5f) / N - 0.5f, (y + 0.5f) / N - 0.5f).magnitude * 2f;
                float l = Mathf.Lerp(1f, 0.16f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 0.55f, r))) + 0.22f * Mathf.Exp(-Mathf.Pow((r - 0.80f) / 0.09f, 2f));
                l *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.05f, r)) * 0.9f;
                tex.SetPixel(x, y, new Color(l, l, l));
            }
        File.WriteAllBytes(p, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(p);
        if (AssetImporter.GetAtPath(p) is TextureImporter ti && (ti.maxTextureSize != 64 || ti.wrapMode != TextureWrapMode.Clamp))
        { ti.sRGBTexture = true; ti.maxTextureSize = 64; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static Mesh Save(System.Action<Mesh> fill, string name)
    {
        Directory.CreateDirectory(MeshDir);
        string p = MeshDir + "/" + name + ".asset";
        var m = AssetDatabase.LoadAssetAtPath<Mesh>(p); bool isNew = m == null;
        if (isNew) m = new Mesh { name = name };
        fill(m);
        if (isNew) AssetDatabase.CreateAsset(m, p); else EditorUtility.SetDirty(m);
        return m;
    }

    static Material Mat(string name, Shader shader, Color c, float smooth, Color glow, Texture2D glowTex)
    {
        string p = ArmoryMat.MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, p); }
        m.shader = shader; m.shaderKeywords = new string[0];
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Gloss", 0f); m.SetFloat("_Fill", 1f); m.SetFloat("_Rim", 0.5f); m.SetFloat("_Glint", 0.6f); m.SetFloat("_Skin", 0f); m.SetFloat("_ClearAir", 0.5f);
        m.SetColor("_EmissionColor", glow); m.SetTexture("_EmissionMap", glowTex);
        if (glow.maxColorComponent > 0.01f) m.EnableKeyword("_EMISSION");
        m.enableInstancing = true; EditorUtility.SetDirty(m);
        return m;
    }
}
