using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Canals, the store water look, the environment runtime objects and the nature pass.
//   * Port Canal (moderate): from the harbour basin west into the container yard. Sea level, stone quay walls, two
//     steel bridges, concrete ramps out of the water and a slipway at the west end.
//   * Mill Stream (little): a running stream from the lake's south-west shore down to a new mill pond.
//   * water: Simple Water Shader (IgniteCoders) materials made by "Env/Prepare Env Assets" (UV0 = world xz / 50).
//   * runtime: zone map (ambience / weather), sound emitters (shore waves, harbour, stream; every fire light adds its
//     own), water bodies (wading, splashes), BK volumetric ground fog (the host's fog slider), Toby foliage wind.
//   * nature: Toby Foliage Engine grass + flowers (terrain details), rocks, cliff rocks and shrubs, scanned wood logs,
//     fallen trunks and stumps with the Tree Bark materials, log camp fires with the store fire effects.
public static partial class MansLandBuilder
{
    // ================================================================== canals: plan
    class Canal
    {
        public string Name;
        public Line L;                      // centre line; L.HalfWidth = outer half width (water + wall, or the bank top)
        public float[] LvlS;                // water level every metre along L
        public float Water, Wall, Bed, Bank;
        public bool Running;

        public float LevelAt(float s)
        {
            if (LvlS == null || LvlS.Length == 0) return 0f;
            float f = Mathf.Clamp(s, 0f, LvlS.Length - 1.001f);
            int i = (int)f;
            return Mathf.Lerp(LvlS[i], LvlS[Mathf.Min(i + 1, LvlS.Length - 1)], f - i);
        }
    }

    static readonly List<Canal> Canals = new List<Canal>();
    static readonly List<Line> CanalLines = new List<Line>();
    static readonly List<Vector2> CanalBridges = new List<Vector2>();   // x = canal index, y = distance along it
    static Vector2 PortCanalGap;                                         // z range of the canal mouth in the quay wall
    const float PortCanalZ = 19f;
    const float WaterUV = 1f / 50f;                                      // water meshes: UV0 = world xz / 50

    static void PlanCanals()
    {
        Canals.Clear(); CanalLines.Clear(); CanalBridges.Clear(); PortCanalGap = Vector2.zero;

        // ---- Port Canal: harbour basin -> container yard (sea level, stone quays)
        var pc = new Canal { Name = "PortCanal", Water = 4f, Wall = 0.6f, Bed = 1.3f };
        pc.L = new Line { HalfWidth = pc.Water + pc.Wall };
        pc.L.P.AddRange(new[] { new Vector2(QuayX + 1.6f, PortCanalZ), new Vector2(150f, PortCanalZ), new Vector2(128f, 20f),
                                new Vector2(106f, 21.5f), new Vector2(86f, 22.5f), new Vector2(72f, 22.5f) });
        pc.L.Finish();
        pc.LvlS = new float[Mathf.CeilToInt(pc.L.Length) + 2];             // sea level all along
        AddCanal(pc);
        PortCanalGap = new Vector2(PortCanalZ - pc.L.HalfWidth, PortCanalZ + pc.L.HalfWidth);
        foreach (float bx in new[] { 146f, 104f })
        {
            float s = SAtX(pc.L, bx);
            CanalBridges.Add(new Vector2(0f, s));
            Vector2 c = pc.L.At(s, out Vector2 tg), n = new Vector2(-tg.y, tg.x);
            foreach (int side in new[] { -1, 1 }) { Vector2 e = c + n * side * (pc.L.HalfWidth + 3.5f); Reserve(e.x, e.y, 3.2f); }
        }

        // ---- Mill Stream: lake (south-west shore) -> mill pond
        int li = Ponds.FindIndex(p => p.Name == "Lake");
        if (li < 0) return;
        var lake = Ponds[li];
        var mill = new Pond { Name = "MillPond", C = new Vector2(-147f, 46f), R = 6.2f, Depth = 0.9f };
        var st = new Canal { Name = "MillStream", Water = 1.1f, Bed = 0.55f, Bank = 3.2f, Running = true };
        st.L = new Line { HalfWidth = st.Bank };
        Vector2 last = new Vector2(-137f, 49.5f);
        st.L.P.Add(lake.C + (new Vector2(-108f, 73f) - lake.C).normalized * lake.R * 0.8f);
        st.L.P.AddRange(new[] { new Vector2(-117f, 63f), new Vector2(-127f, 55f), last });
        st.L.P.Add(mill.C + (last - mill.C).normalized * mill.R * 0.55f);
        st.L.Finish();
        // water level: from the lake surface down, about 0.6 m under the ground, never rising
        int cnt = Mathf.CeilToInt(st.L.Length) + 2;
        st.LvlS = new float[cnt];
        float lvl = lake.Level, cut = 0f;
        for (int i = 0; i < cnt; i++)
        {
            var p = st.L.At(i, out _);
            bool inLake = Vector2.Distance(p, lake.C) < lake.R * 0.9f;
            float g = Raw(p.x, p.y);
            if (i > 0 && !inLake) lvl = Mathf.Min(lvl - 0.012f, g - 0.6f);
            st.LvlS[i] = lvl;
            if (!inLake) cut = Mathf.Max(cut, g - lvl);
        }
        mill.Level = lvl - 0.03f;
        Ponds.Add(mill);
        AddCanal(st);
        CanalBridges.Add(new Vector2(Canals.Count - 1, st.L.Length * 0.52f));
        Debug.Log($"[MansLand] canals: port canal {pc.L.Length:0} m; mill stream {st.L.Length:0} m, lake {lake.Level:0.00} -> mill pond {mill.Level:0.00}, deepest cut {cut:0.0} m");
    }

    static void AddCanal(Canal c)
    {
        Canals.Add(c); CanalLines.Add(c.L);
        for (float s = 0f; s <= c.L.Length; s += 2.5f) { var p = c.L.At(s, out _); Reserve(p.x, p.y, c.L.HalfWidth + 0.4f); }
    }

    static float SAtX(Line l, float x)
    {
        float best = 0f, bd = float.MaxValue;
        for (float s = 0f; s <= l.Length; s += 0.25f)
        {
            float d = Mathf.Abs(l.At(s, out _).x - x);
            if (d < bd) { bd = d; best = s; }
        }
        return best;
    }

    // distance to the nearest pond in pond radii (1 = on the shore line)
    static float PondRel(float x, float z)
    {
        float best = 99f;
        foreach (var p in Ponds)
        {
            Vector2 d = new Vector2(x, z) - p.C;
            if (d.sqrMagnitude > p.R * p.R * 4f) continue;
            best = Mathf.Min(best, d.magnitude / PondShape(p, Mathf.Atan2(d.y, d.x)));
        }
        return best;
    }

    // ground under the water of a pond / canal (deeper than `depth`)?
    static bool UnderInlandWater(float x, float z, float depth)
    {
        float h = HmGet(x, z); var p = new Vector2(x, z);
        foreach (var pd in Ponds) if ((p - pd.C).sqrMagnitude < pd.R * pd.R * 1.6f && h < pd.Level - depth) return true;
        foreach (var c in Canals)
        {
            if (!c.L.Bounds(c.L.HalfWidth).Contains(p)) continue;
            float d = c.L.Dist(p, out float s);
            if (d < c.L.HalfWidth && h < c.LevelAt(s) - depth) return true;
        }
        return false;
    }

    // 0..1: wet ground along the pond shores and the stream banks (reeds, tall grass)
    static float WetNear(float x, float z)
    {
        float w = 0f; var p = new Vector2(x, z);
        foreach (var pd in Ponds)
        {
            float d = Vector2.Distance(p, pd.C) / pd.R;
            if (d < 1.7f) w = Mathf.Max(w, Sm(0.98f, 1.1f, d) * (1f - Sm(1.3f, 1.7f, d)));
        }
        foreach (var c in Canals)
        {
            if (c.Wall > 0f || !c.L.Bounds(c.Bank + 3f).Contains(p)) continue;
            float d = c.L.Dist(p, out _);
            w = Mathf.Max(w, Sm(c.Water + 0.25f, c.Water + 0.8f, d) * (1f - Sm(c.Bank, c.Bank + 2.5f, d)));
        }
        return w;
    }

    // ================================================================== canals: terrain
    static void CarveCanals()
    {
        foreach (var c in Canals)
        {
            var cc = c;
            bool stone = c.Wall > 0f;
            float reach = stone ? c.Water + c.Wall : c.Bank + 2.5f;
            ForBox(c.L.Bounds(reach + 0.5f), (ix, iz, x, z) =>
            {
                float d = cc.L.Dist(new Vector2(x, z), out float s);
                if (d > reach) return;
                float lv = cc.LevelAt(s), h = HM[iz, ix];
                if (stone)
                {
                    // flat bed under the water; the edge rises inside the quay wall; the west end climbs out as a slipway
                    float target = Mathf.Lerp(lv - cc.Bed, h, Sm(cc.L.Length - 11f, cc.L.Length, s));
                    float t = Mathf.Clamp01((d - cc.Water - 0.05f) / Mathf.Max(0.05f, cc.Wall - 0.1f));
                    HM[iz, ix] = Mathf.Min(h, Mathf.Lerp(target, h, t));
                    return;
                }
                // earth stream: rounded bed, sloped banks up to the ground (raised into a low levee where the ground dips)
                bool pond = PondRel(x, z) < 1.3f;
                float top = pond ? h : Mathf.Max(h, lv + 0.32f);
                float k = d / cc.Water, v;
                if (d < cc.Water) v = lv - cc.Bed * (1f - 0.45f * k * k);
                else if (d < cc.Bank) v = Mathf.Lerp(lv - cc.Bed * 0.55f, top, Sm(cc.Water, cc.Bank, d));
                else v = Mathf.Lerp(top, h, Sm(cc.Bank, reach, d));
                HM[iz, ix] = pond ? Mathf.Min(h, v) : v;
            });
        }
    }

    // terrain paint: x = muddy stream bed / banks, y = gravel along the stone quays
    static Vector2 CanalPaint(float x, float z)
    {
        Vector2 r = Vector2.zero; var p = new Vector2(x, z);
        foreach (var c in Canals)
        {
            if (!c.L.Bounds(c.L.HalfWidth + 2f).Contains(p)) continue;
            float d = c.L.Dist(p, out _);
            if (c.Wall > 0f) r.y = Mathf.Max(r.y, 1f - Sm(c.L.HalfWidth + 0.3f, c.L.HalfWidth + 1.6f, d));
            else r.x = Mathf.Max(r.x, 1f - Sm(c.Water + 0.4f, c.Bank + 0.6f, d));
        }
        return r;
    }

    // the quay wall pieces left and right of the port canal mouth
    static IEnumerable<Vector2> QuaySpans(float a, float b)
    {
        if (PortCanalGap == Vector2.zero || PortCanalGap.y <= a || PortCanalGap.x >= b) { yield return new Vector2(a, b); yield break; }
        if (PortCanalGap.x > a) yield return new Vector2(a, PortCanalGap.x);
        if (PortCanalGap.y < b) yield return new Vector2(PortCanalGap.y, b);
    }

    static bool InQuayGap(float z, float pad) => PortCanalGap != Vector2.zero && z > PortCanalGap.x - pad && z < PortCanalGap.y + pad;

    // ================================================================== water
    static Material PackWater(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Env/" + name + ".mat");
        if (m == null || m.shader == null || !m.shader.isSupported) return null;
        return m;
    }

    static void CanalWater(Transform g, Material mat, float uvScale)
    {
        foreach (var c in Canals)
        {
            float s0, s1, hw;
            if (c.Wall > 0f)
            {
                s0 = SAtX(c.L, 165.65f);                                    // the harbour sea mesh starts there
                s1 = c.L.Length;
                while (s1 > s0 + 2f && Mathf.Lerp(-c.Bed, 2.4f, Sm(c.L.Length - 11f, c.L.Length, s1)) > -0.05f) s1 -= 0.25f;
                s1 += 0.4f;                                                 // the slipway: into the rising bed
                hw = c.Water + 0.08f;                                       // tucked into the quay walls
            }
            else
            {
                s0 = 0f; s1 = c.L.Length;
                while (s0 < s1 - 2f && PondRel(c.L.At(s0, out _).x, c.L.At(s0, out _).y) < 1.05f) s0 += 0.25f;
                while (s1 > s0 + 2f && PondRel(c.L.At(s1, out _).x, c.L.At(s1, out _).y) < 1.05f) s1 -= 0.25f;
                s0 = Mathf.Max(0f, s0 - 0.8f); s1 = Mathf.Min(c.L.Length, s1 + 0.8f);
                hw = c.Bank - 0.25f;                                        // under the bank slopes
            }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int n = Mathf.Max(2, Mathf.CeilToInt(s1 - s0) + 1);
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Lerp(s0, s1, i / (float)(n - 1));
                Vector2 p = c.L.At(s, out Vector2 tg), nn = new Vector2(-tg.y, tg.x);
                float y = c.LevelAt(s);
                for (int j = 0; j <= 2; j++)
                {
                    Vector2 q = p + nn * (hw * (j - 1));
                    v.Add(new Vector3(q.x, y, q.y)); uv.Add(q * uvScale);
                }
                if (i == 0) continue;
                int a = (i - 1) * 3, b = i * 3;
                for (int j = 0; j < 2; j++)
                {
                    tri.Add(a + j); tri.Add(a + j + 1); tri.Add(b + j);
                    tri.Add(a + j + 1); tri.Add(b + j + 1); tri.Add(b + j);
                }
            }
            var mesh = new Mesh { name = "canal_" + c.Name };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            var nrm = new Vector3[v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.normals = nrm; mesh.RecalculateBounds(); mesh.RecalculateTangents();
            var go = MeshObject("water_" + c.Name, g, mesh, mat);
            var wb = go.AddComponent<WaterBody>();
            wb.kind = WaterBody.Kind.Canal;
            wb.points = c.L.P.ToArray();
            wb.levels = new float[c.L.P.Count];
            for (int i = 0; i < wb.levels.Length; i++) wb.levels[i] = c.LevelAt(c.L.Cum[i]);
            wb.halfWidth = c.Wall > 0f ? c.Water : c.Water + 0.6f;
            wb.running = c.Running;
        }
    }

    // ================================================================== canals: walls, bridges, ramps, stream dressing
    static void BuildCanals()
    {
        for (int ci = 0; ci < Canals.Count; ci++)
        {
            var c = Canals[ci];
            Vector2 mid = c.L.At(c.L.Length * 0.5f, out _);
            var par = Sub(SectorOf(mid.x, mid.y), c.Name);
            if (c.Wall > 0f) StoneCanal(c, ci, par); else MillStream(c, ci, par);
        }
    }

    static void StoneCanal(Canal c, int ci, Transform par)
    {
        var k = new MeshKit();
        Material stone = M("StoneWall"), cope = M("Concrete"), dark = M("Cont_Frame");
        float s0 = SAtX(c.L, QuayX + 1.0f), s1 = c.L.Length;
        for (float s = s0; s < s1 - 0.01f; s += 2f)
        {
            float e = Mathf.Min(s1, s + 2f), sm = (s + e) * 0.5f;
            Vector2 cp = c.L.At(sm, out Vector2 tg), n = new Vector2(-tg.y, tg.x);
            Quaternion rot = Quaternion.LookRotation(new Vector3(tg.x, 0f, tg.y));
            float bot = sm < s0 + 3f ? -8.6f : c.LevelAt(sm) - c.Bed - 0.6f;   // the mouth: down to the harbour floor
            foreach (int side in new[] { -1, 1 })
            {
                Vector2 w = cp + n * side * (c.Water + c.Wall * 0.5f), o = cp + n * side * (c.Water + c.Wall + 0.4f);
                float top = Ground(o.x, o.y) + 0.05f;
                k.Box(new Vector3(w.x, (top + bot) * 0.5f, w.y), new Vector3(c.Wall, top - bot, e - s + 0.03f), rot, stone);
                Vector2 kp = cp + n * side * (c.Water + 0.2f);
                k.Box(new Vector3(kp.x, top + 0.06f, kp.y), new Vector3(0.42f, 0.12f, e - s + 0.01f), rot, cope);   // coping
            }
        }
        for (float s = s0 + 6f; s < s1 - 14f; s += 13f)                                  // mooring bollards
            foreach (int side in new[] { -1, 1 })
            {
                Vector2 cp = c.L.At(s + (side > 0 ? 0f : 6.5f), out Vector2 tg);
                Vector2 b = cp + new Vector2(-tg.y, tg.x) * side * (c.Water + c.Wall + 0.45f);
                if (!KeepFreeOfBridges(ci, c, b)) continue;
                float y = Ground(b.x, b.y);
                k.Cylinder(new Vector3(b.x, y - 0.1f, b.y), new Vector3(b.x, y + 0.55f, b.y), 0.17f, 0.2f, 10, dark);
            }
        Bk(k, "canal_quay_stone", par);

        var kb = new MeshKit(); var kr = new MeshKit();
        foreach (var br in CanalBridges)
        {
            if ((int)br.x != ci) continue;
            CanalBridge(kb, c, br.y, true);
            CanalRamp(kr, c, br.y + 4.6f, br.y + 12.6f, 1);
            CanalRamp(kr, c, br.y - 4.6f, br.y - 12.6f, -1);
            Vector2 cp = c.L.At(br.y, out Vector2 tg), n = new Vector2(-tg.y, tg.x);
            Vector2 lp = cp + n * (c.L.HalfWidth + 1.6f) + tg * 3.3f;
            StreetLamp(par, lp.x, lp.y, Mathf.Atan2(-n.x, -n.y) * Mathf.Rad2Deg);
            Reserve(lp.x, lp.y, 1f);
        }
        Bk(kb, "canal_bridge_steel", par);
        Bk(kr, "canal_steps_stone", par);
    }

    static bool KeepFreeOfBridges(int ci, Canal c, Vector2 p)
    {
        foreach (var br in CanalBridges)
        {
            if ((int)br.x != ci) continue;
            if ((c.L.At(br.y, out _) - p).magnitude < c.L.HalfWidth + 4f) return false;
        }
        return true;
    }

    static void CanalBridge(MeshKit k, Canal c, float s, bool steel)
    {
        Vector2 cp = c.L.At(s, out Vector2 tg), n = new Vector2(-tg.y, tg.x);
        float half = c.L.HalfWidth + (steel ? 1.3f : 0.9f), width = steel ? 4.6f : 1.6f;
        Vector2 ea = cp + n * (half + 0.3f), eb = cp - n * (half + 0.3f);
        float top = Mathf.Max(Ground(ea.x, ea.y), Ground(eb.x, eb.y)) + 0.03f;
        Quaternion rot = Quaternion.LookRotation(new Vector3(n.x, 0f, n.y));          // local z across the water
        Vector3 C = new Vector3(cp.x, top, cp.y);
        Material deck = steel ? M("MetalPlate") : M("WoodPlanks"), frame = steel ? M("Cont_Frame") : M("RoughWood");
        k.Box(C - Vector3.up * 0.16f, new Vector3(width, 0.32f, half * 2f), rot, deck);
        foreach (float sx in new[] { -0.36f, 0.36f })                                  // girders
            k.Box(C + rot * new Vector3(sx * width, -0.62f, 0f), new Vector3(steel ? 0.28f : 0.2f, 0.6f, half * 2f - 0.2f), rot, frame);
        foreach (float sx in new[] { -0.5f, 0.5f })                                    // railings
        {
            float rx = sx * width - Mathf.Sign(sx) * 0.06f;
            for (float zz = -half + 0.3f; zz <= half - 0.3f + 0.01f; zz += steel ? 1.4f : 1.1f)
                k.Box(C + rot * new Vector3(rx, 0.5f, zz), new Vector3(0.07f, 1.0f, 0.07f), rot, frame);
            k.Box(C + rot * new Vector3(rx, 1.0f, 0f), new Vector3(0.08f, 0.07f, half * 2f - 0.5f), rot, frame);
            k.Box(C + rot * new Vector3(rx, 0.55f, 0f), new Vector3(0.05f, 0.05f, half * 2f - 0.5f), rot, frame);
        }
    }

    // concrete ramp along a quay wall from the canal bed (sLow) up to the quay (sHigh), landing + handrail
    static void CanalRamp(MeshKit k, Canal c, float sHigh, float sLow, int side)
    {
        sHigh = Mathf.Clamp(sHigh, 1f, c.L.Length - 12f); sLow = Mathf.Clamp(sLow, 1f, c.L.Length - 12f);
        Vector2 a = c.L.At(sHigh, out Vector2 ta), b = c.L.At(sLow, out _);
        Vector2 n = new Vector2(-ta.y, ta.x) * side;
        float off = c.Water - 0.85f;
        Vector2 pa = a + n * off, pb = b + n * off, q = a + n * (c.Water + c.Wall + 0.4f);
        float yTop = Ground(q.x, q.y) + 0.04f, yBot = c.LevelAt(sLow) - c.Bed;
        Vector3 A = new Vector3(pa.x, yTop, pa.y), B = new Vector3(pb.x, yBot, pb.y), d = A - B;
        if (d.magnitude < 1f) return;
        Quaternion r = Quaternion.LookRotation(d.normalized);
        Material conc = M("Concrete"), dark = M("Cont_Frame");
        k.Box((A + B) * 0.5f - r * Vector3.up * 0.18f, new Vector3(1.6f, 0.36f, d.magnitude + 0.2f), r, conc);
        Vector3 flat = new Vector3(d.x, 0f, d.z).normalized;
        Quaternion rf = Quaternion.LookRotation(flat);
        k.Box(A + flat * 0.8f - Vector3.up * 0.18f, new Vector3(1.6f, 0.36f, 1.7f), rf, conc);         // landing
        Vector3 rail = new Vector3(-n.x, 0f, -n.y) * 0.74f;
        for (float t = 0.1f; t <= 1.0f; t += 0.18f)
        {
            Vector3 p = Vector3.Lerp(B, A, t) + rail;
            k.Box(p + Vector3.up * 0.5f, new Vector3(0.05f, 1.0f, 0.05f), rf, dark);
        }
        k.Beam(B + rail + Vector3.up * 1.0f, A + rail + Vector3.up * 1.0f, 0.06f, 0.06f, dark);
    }

    static void MillStream(Canal c, int ci, Transform par)
    {
        var k = new MeshKit();
        foreach (var br in CanalBridges) if ((int)br.x == ci) CanalBridge(k, c, br.y, false);
        Bk(k, "footbridge_wood", par);
        foreach (var br in CanalBridges)
        {
            if ((int)br.x != ci) continue;
            Vector2 cp = c.L.At(br.y, out Vector2 tg), n = new Vector2(-tg.y, tg.x);
            Vector2 lp = cp + n * (c.Bank + 1.6f) + tg * 1.3f;
            var kp = new MeshKit();
            Vector3 g = G(lp.x, lp.y);
            kp.Cylinder(g - Vector3.up * 0.4f, g + Vector3.up * 2.3f, 0.08f, 0.07f, 8, M("RoughWood"));
            kp.Box(g + Vector3.up * 2.25f + new Vector3(tg.x, 0f, tg.y) * 0.25f, new Vector3(0.06f, 0.06f, 0.6f), Quaternion.LookRotation(new Vector3(tg.x, 0f, tg.y)), M("RoughWood"));
            Bk(kp, "lantern_post_wood", par);
            Lantern(par, g + Vector3.up * 1.95f + new Vector3(tg.x, 0f, tg.y) * 0.5f);
            Reserve(lp.x, lp.y, 0.8f);
        }
        // stones along the water line
        var rocks = TobyList(TobyStatic, "RocksTTFEL_A", "RocksTTFEL_B", "RocksTTFEL_C", "RocksTTFEL_D");
        if (rocks.Count == 0) return;
        for (float s = 3f; s < c.L.Length - 2f; s += Rf(3f, 6f))
        {
            Vector2 cp = c.L.At(s, out Vector2 tg);
            int side = Chance(0.5f) ? 1 : -1;
            Vector2 p = cp + new Vector2(-tg.y, tg.x) * side * (c.Water + Rf(0.1f, 0.6f));
            if (PondRel(p.x, p.y) < 1.2f || !KeepFreeOfBridges(ci, c, p)) continue;
            PlaceSized(Pick(rocks.ToArray()), p.x, p.y, Rf(0f, 360f), Rf(0.5f, 0.9f), par, 0.25f, 10f, false);
        }
    }

    // ================================================================== environment runtime objects
    static void BuildEnvRuntime()
    {
        var g = Group("Environment");
        BakeZoneMap(g);
        var em = Group("SoundEmitters", g);
        int waves = 0;
        for (float ang = 0f; ang < 360f; ang += 8f)
            if (CoastAt(ang, 0.35f, out var p)) { Emitter(em, "Waves", new Vector3(p.x, 0.6f, p.y), AmbientEmitter.Kind.Ocean, 75f, 14f, 0.55f); waves++; }
        foreach (float z in new[] { -18f, 12f, 44f })
            Emitter(em, "Harbour", new Vector3(QuayX + 6f, 0.5f, z), AmbientEmitter.Kind.Ocean, 45f, 8f, 0.3f);
        foreach (var c in Canals)
        {
            if (!c.Running) continue;
            for (float s = 2f; s < c.L.Length; s += 11f)
            {
                var q = c.L.At(s, out _);
                Emitter(em, "Stream", new Vector3(q.x, c.LevelAt(s) + 0.3f, q.y), AmbientEmitter.Kind.River, 26f, 3f, 0.5f);
            }
        }
        AddVolumetricFog(g);
        AddTobyController(g);
        Debug.Log($"[MansLand] environment: zone map, {waves} shore emitters, {Object.FindObjectsByType<AmbientEmitter>().Length} sound emitters in all");
    }

    static void Emitter(Transform parent, string name, Vector3 pos, AmbientEmitter.Kind kind, float range, float near, float vol)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var e = go.AddComponent<AmbientEmitter>();
        e.kind = kind; e.range = range; e.near = near; e.volume = vol;
    }

    static byte Byte01(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

    static void BakeZoneMap(Transform parent)
    {
        var go = new GameObject("ZoneMap");
        go.transform.SetParent(parent, false);
        var zm = go.AddComponent<ZoneMap>();
        const int res = 64, sr = 128;
        zm.res = res; zm.origin = -TerrainSize * 0.5f; zm.size = TerrainSize;
        float cell = TerrainSize / res, sc = TerrainSize / sr;
        var sea = new bool[sr, sr];                                                    // open sea on a 4 m grid
        for (int iz = 0; iz < sr; iz++)
            for (int ix = 0; ix < sr; ix++)
            {
                float x = zm.origin + (ix + 0.5f) * sc, z = zm.origin + (iz + 0.5f) * sc;
                sea[iz, ix] = Raw(x, z) < -0.4f || InHarbour(x, z);
            }
        int rr = Mathf.CeilToInt(90f / sc);
        var data = new byte[res * res * ZoneMap.Channels];
        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float x = zm.origin + (ix + 0.5f) * cell, z = zm.origin + (iz + 0.5f) * cell;
                var zn = Zones(x, z);
                float h = HmGet(x, z);
                float snow = Mathf.Max(zn.N, Sm(28f, 44f, h) * Mathf.Max(Mountain(x, z), zn.N));
                int cx = Mathf.Clamp((int)((x - zm.origin) / sc), 0, sr - 1), cz = Mathf.Clamp((int)((z - zm.origin) / sc), 0, sr - 1);
                float best = 1e9f;
                for (int dz = -rr; dz <= rr; dz++)
                    for (int dx = -rr; dx <= rr; dx++)
                    {
                        int qx = cx + dx, qz = cz + dz;
                        if (qx < 0 || qz < 0 || qx >= sr || qz >= sr || !sea[qz, qx]) continue;
                        float d2 = (dx * dx + dz * dz) * sc * sc;
                        if (d2 < best) best = d2;
                    }
                float seaK = 1f - Sm(0f, 80f, Mathf.Sqrt(best));
                float wd = 1e9f; var p = new Vector2(x, z);
                foreach (var pd in Ponds) wd = Mathf.Min(wd, Vector2.Distance(p, pd.C) - pd.R);
                foreach (var c in Canals) wd = Mathf.Min(wd, c.L.Dist(p, out _) - c.Water);
                int o = (iz * res + ix) * ZoneMap.Channels;
                data[o + ZoneMap.Snow] = Byte01(snow);
                data[o + ZoneMap.Forest] = Byte01(zn.F);
                data[o + ZoneMap.Town] = Byte01(zn.T);
                data[o + ZoneMap.Port] = Byte01(zn.P);
                data[o + ZoneMap.South] = Byte01(zn.S);
                data[o + ZoneMap.Desert] = Byte01(zn.D);
                data[o + ZoneMap.Sea] = Byte01(seaK);
                data[o + ZoneMap.Water] = Byte01(1f - Sm(0f, 45f, wd));
            }
        zm.data = data;
    }

    static void AddVolumetricFog(Transform parent)
    {
        var type = System.Type.GetType("BKPureNature.PureVolumetricFog, BKPureNature.PureVolumetricFog");
        if (type == null) { Debug.LogWarning("[MansLand] BK Pure Volumetric Fog not found: no ground fog."); return; }
        var go = new GameObject("VolumetricFog");
        go.transform.SetParent(parent, false);
        var c = go.AddComponent(type);
        SetMember(c, "findActiveTerrainsAutomatically", true);
        SetMember(c, "followSceneFogColor", true);
        SetMember(c, "density", 0.006f);
        foreach (var l in Object.FindObjectsByType<Light>())
            if (l.type == LightType.Directional) { SetMember(c, "directionalLight", l); break; }
    }

    static void SetMember(object o, string name, object value)
    {
        if (o == null || value == null) return;
        const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var t = o.GetType();
        var f = t.GetField(name, bf);
        if (f != null && f.FieldType.IsAssignableFrom(value.GetType())) { f.SetValue(o, value); return; }
        var p = t.GetProperty(name, bf);
        if (p != null && p.CanWrite && p.PropertyType.IsAssignableFrom(value.GetType())) p.SetValue(o, value);
    }

    const string TobyRoot = MansLandAssets.Store + "/Toby Fredson/The Toby Foliage Engine/";
    const string TobyStatic = TobyRoot + "(TTFE)_Demo/Prefabs/Prefabs_Static/";
    const string TobyShrubDir = TobyRoot + "(TTFE)_Demo/Prefabs/Prefabs_Vegetation/Vegetation_Trees/VTSpecies_Shrub/";
    const string TobyShrubFallDir = TobyRoot + "(TTFE)_Demo/Prefabs/Prefabs_Vegetation - (SL)/Vegetation_Trees - (SL)/VTSpecies_Shrub Fall/";
    const string TobyPlantDir = TobyRoot + "(TTFE)_Demo/Prefabs/Prefabs_Vegetation/Vegetation_Plants/";

    static void AddTobyController(Transform parent)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(TobyRoot + "(TTFE)_Core/Resources/(TTFE) GLOBAL CONTROLLER/(TTFE) GLOBAL CONTROLLER.prefab");
        if (pf == null) return;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.name = "TobyFoliage_GlobalController";
    }

    // ================================================================== Toby plants as terrain details
    // role 0 short meadow grass, 1 tall grass + reeds on wet ground, 2 flowers, 3 single tufts
    static readonly (string rel, int role, float w0, float w1, float h0, float h1)[] TobyPlantList =
    {
        ("VP_Grass/GrassShort_A.prefab", 0, 0.8f, 1.25f, 0.8f, 1.3f),
        ("VP_Grass/GrassShort_C.prefab", 0, 0.8f, 1.25f, 0.8f, 1.3f),
        ("VP_Grass/GrassMedium_A.prefab", 1, 0.85f, 1.2f, 0.85f, 1.35f),
        ("VP_Grass/GrassBig_A.prefab", 1, 0.8f, 1.1f, 0.8f, 1.2f),
        ("VP_Flowers/FlowersWTTFE-A.prefab", 2, 0.8f, 1.2f, 0.8f, 1.2f),
        ("VP_Flowers/FlowersWTTFE-C.prefab", 2, 0.8f, 1.2f, 0.8f, 1.2f),
        ("VP_Flowers/FlowersWTTFE-E.prefab", 2, 0.8f, 1.2f, 0.8f, 1.2f),
        ("VP_GrassSingle/Grass_Single_B.prefab", 3, 0.9f, 1.3f, 0.9f, 1.4f),
    };
    const string DetailOut = "Assets/_Project/Prefabs/Env/Details";

    // terrain details need the mesh on the prefab root: one LOD0 copy of each Toby plant
    static GameObject TobyDetailPrefab(string rel)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(TobyPlantDir + rel);
        if (src == null) return null;
        MeshFilter lod0 = null;
        foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh != null && (lod0 == null || mf.name.EndsWith("LOD0"))) lod0 = mf;
        var mr = lod0 != null ? lod0.GetComponent<MeshRenderer>() : null;
        if (mr == null) return null;
        if (!AssetDatabase.IsValidFolder(DetailOut)) AssetDatabase.CreateFolder("Assets/_Project/Prefabs/Env", "Details");
        string name = System.IO.Path.GetFileNameWithoutExtension(rel);
        var tmp = new GameObject("D_" + name);
        tmp.AddComponent<MeshFilter>().sharedMesh = lod0.sharedMesh;
        var r = tmp.AddComponent<MeshRenderer>();
        r.sharedMaterials = mr.sharedMaterials;
        r.shadowCastingMode = ShadowCastingMode.Off;
        var pf = PrefabUtility.SaveAsPrefabAsset(tmp, DetailOut + "/D_" + name + ".prefab");
        Object.DestroyImmediate(tmp);
        foreach (var m in mr.sharedMaterials)
            if (m != null && !m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
        return pf;
    }

    static DetailPrototype TobyDetail(string rel, float w0, float w1, float h0, float h1)
    {
        var pf = TobyDetailPrefab(rel);
        if (pf == null) { Debug.LogWarning("[MansLand] Toby plant missing " + rel); return null; }
        return new DetailPrototype
        {
            prototype = pf, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
            minWidth = w0, maxWidth = w1, minHeight = h0, maxHeight = h1, noiseSpread = 0.3f, density = 1f,
            positionJitter = 0.5f, alignToGround = 0.3f, useDensityScaling = true,
            healthyColor = Color.white, dryColor = new Color(0.92f, 0.88f, 0.76f),
        };
    }

    // ================================================================== nature pass
    static List<GameObject> TobyList(string dir, params string[] names)
    {
        var l = new List<GameObject>();
        foreach (var n in names) { var g = AssetDatabase.LoadAssetAtPath<GameObject>(dir + n + ".prefab"); if (g != null) l.Add(g); }
        return l;
    }

    static Transform NatGroup(Vector2 p) => Sub(SectorOf(p.x, p.y), "Nature");

    static readonly Dictionary<GameObject, Bounds> ShapeCache = new Dictionary<GameObject, Bounds>();

    // bounds of all meshes of a prefab in its root's own space
    static Bounds PrefabShape(GameObject pf)
    {
        if (ShapeCache.TryGetValue(pf, out var b)) return b;
        bool any = false; b = new Bounds();
        var inv = pf.transform.worldToLocalMatrix;
        foreach (var mf in pf.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var m = inv * mf.transform.localToWorldMatrix;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                var p = m.MultiplyPoint3x4(corner);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        if (!any) b = new Bounds(Vector3.zero, Vector3.one);
        ShapeCache[pf] = b;
        return b;
    }

    static void MarkStatic(GameObject go)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
    }

    // a store prefab sized so its widest side is `size` metres (size <= 0: keep its scale x scaleMul), sunk by sinkFrac of its height
    static GameObject PlaceSized(GameObject pf, float x, float z, float yaw, float size, Transform parent, float sinkFrac, float tilt, bool collide, float scaleMul = 1f)
    {
        if (pf == null) return null;
        var shape = PrefabShape(pf);
        float s = size > 0f ? size / Mathf.Max(0.05f, Mathf.Max(shape.size.x, shape.size.z)) : scaleMul;
        if (shape.size.y * s > 6.5f && size <= 0f) s *= 6.5f / (shape.size.y * s);     // keep shrubs shrub-sized
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        Quaternion rot = Quaternion.Euler(tilt != 0f ? Rf(-tilt, tilt) : 0f, yaw, tilt != 0f ? Rf(-tilt, tilt) : 0f);
        go.transform.localScale = Vector3.one * s;
        go.transform.SetPositionAndRotation(new Vector3(x, Ground(x, z) - (shape.min.y + shape.size.y * sinkFrac) * s, z), rot);
        if (collide && go.GetComponentInChildren<Collider>() == null) AddMeshColliders(go);
        MarkStatic(go);
        return go;
    }

    static List<GameObject> _logs;
    const string LogDir = MansLandAssets.Store + "/AwesomeFreeScans/WoodLogs/Prefabs/LowEndPC/";

    static List<GameObject> ScanLogs()
    {
        if (_logs != null && _logs.TrueForAll(g => g != null)) return _logs;
        _logs = new List<GameObject>();
        for (int i = 1; i <= 20; i++)
        {
            var g = AssetDatabase.LoadAssetAtPath<GameObject>($"{LogDir}SM_AFS_Log{i:00}_LowEndPC.prefab");
            if (g != null) _logs.Add(g);
        }
        return _logs;
    }

    // a scanned log along `dir`, `length` metres long, centred on `center` (onGround: dropped onto the ground)
    static GameObject PlaceLog(Transform parent, GameObject pf, Vector3 center, Vector3 dir, float length, bool collide, bool onGround = false)
    {
        var shape = PrefabShape(pf);
        Vector3 ext = shape.size;
        int axis = ext.x >= ext.y && ext.x >= ext.z ? 0 : ext.y >= ext.z ? 1 : 2;
        Vector3 la = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        float s = length / Mathf.Max(0.01f, ext[axis]);
        dir = dir.normalized;
        Quaternion rot = Quaternion.AngleAxis(Rf(0f, 360f), dir) * Quaternion.FromToRotation(la, dir);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.localScale = Vector3.one * s;
        go.transform.SetPositionAndRotation(center - rot * (shape.center * s), rot);
        if (onGround)
        {
            var b = WorldBounds(go);
            go.transform.position += Vector3.up * (Ground(b.center.x, b.center.z) - 0.04f - b.min.y);
        }
        foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = collide;
        MarkStatic(go);
        return go;
    }

    static GameObject[] FirePool(bool medium, bool floor = false)
    {
        var cat = EnvCatalog.I;
        if (cat == null) return null;
        var l = new List<GameObject>();
        if (cat.fireSmall != null) l.AddRange(cat.fireSmall);
        if (medium && cat.fireMedium != null) l.AddRange(cat.fireMedium);
        if (floor && cat.fireFloor != null) l.AddRange(cat.fireFloor);
        l.RemoveAll(g => g == null);
        return l.ToArray();
    }

    // one of the store fire effects (Free Fire VFX / Particle Pack), picked at random
    static ParticleSystem[] PackFire(Transform parent, Vector3 pos, GameObject[] pool, float scale)
    {
        if (pool == null || pool.Length == 0) return null;
        var pf = pool[R.Next(pool.Length)];
        if (pf == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, Rf(0f, 360f), 0f) * pf.transform.rotation);
        go.transform.localScale = pf.transform.localScale * scale;
        var ps = go.GetComponentsInChildren<ParticleSystem>(true);
        foreach (var p in ps)
        {
            var main = p.main;
            main.playOnAwake = true; main.loop = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        return ps.Length > 0 ? ps : null;
    }

    static bool FindFree(Vector2 c, float search, float r, out Vector2 p)
    {
        for (int i = 0; i < 30; i++)
        {
            p = i == 0 ? c : c + new Vector2(Rf(-search, search), Rf(-search, search));
            if (Free(p.x, p.y, r) && LineDist(Trenches, p.x, p.y) > r) return true;
        }
        p = c;
        return false;
    }

    static void BuildNature()
    {
        var rocks = TobyList(TobyStatic, "RocksTTFEL_A", "RocksTTFEL_B", "RocksTTFEL_C", "RocksTTFEL_D", "RocksTTFEL_E", "RocksTTFEL_F", "RocksTTFEL_G");
        var cliffs = TobyList(TobyStatic, "CliffRockTTFEL_A", "CliffRockTTFEL_B", "CliffRockTTFEL_A Grass", "CliffRockTTFEL_B Grass");
        var shrubs = TobyList(TobyShrubDir, "ShrubBush_B", "ShrubBush_C", "ShrubTree_C", "ShrubTree(NR)_D");
        var dry = TobyList(TobyShrubFallDir, "ShrubBush_B_Fall", "ShrubBush_C_Fall", "ShrubTree_C_Fall", "ShrubTree(NR)_D_Fall");
        var forest = new Rect(-215f, 30f, 230f, 160f);
        int placed = 0;

        void Rock(GameObject pf, Vector2 p, float size, float keep, float sink = 0.18f)
        {
            if (PlaceSized(pf, p.x, p.y, Rf(0f, 360f), size, NatGroup(p), sink, 8f, true) != null) { Reserve(p.x, p.y, keep); placed++; }
        }
        void Shrub(GameObject pf, Vector2 p, float keep)
        {
            if (PlaceSized(pf, p.x, p.y, Rf(0f, 360f), 0f, NatGroup(p), 0.02f, 3f, false, Rf(0.8f, 1.2f)) != null) { Reserve(p.x, p.y, keep); placed++; }
        }

        if (rocks.Count > 0)
        {
            foreach (var p in Scatter(forest, 46, 9f, (x, z) => WF(x, z) > 0.4f && Mountain(x, z) < 0.6f && Free(x, z, 1.6f)))
                Rock(Pick(rocks.ToArray()), p, Rf(0.9f, 2.6f), 1.6f);
            foreach (var p in Scatter(new Rect(-200f, -70f, 200f, 110f), 16, 12f, (x, z) => WT(x, z) > 0.5f && Free(x, z, 1.4f) && LineDist(Roads, x, z) > 3f))
                Rock(Pick(rocks.ToArray()), p, Rf(0.7f, 1.6f), 1.4f);
            foreach (var p in Scatter(new Rect(-172f, -200f, 300f, 130f), 20, 11f, (x, z) => WS(x, z) > 0.5f && Free(x, z, 1.5f) && LineDist(Trenches, x, z) > 2.5f))
                Rock(Pick(rocks.ToArray()), p, Rf(0.8f, 2.0f), 1.5f);
        }
        if (cliffs.Count > 0)
            foreach (var p in Scatter(new Rect(-215f, 40f, 420f, 150f), 16, 20f, (x, z) => (WF(x, z) > 0.4f || WN(x, z) > 0.4f) && Mountain(x, z) < 0.7f && Slope(x, z) > 13f && Free(x, z, 4f)))
                Rock(Pick(cliffs.ToArray()), p, Rf(4.5f, 8f), 4.5f, 0.3f);
        if (shrubs.Count > 0)
        {
            foreach (var p in Scatter(forest, 60, 7f, (x, z) => WF(x, z) > 0.3f && Mountain(x, z) < 0.5f && Free(x, z, 1.4f)))
                Shrub(Pick(shrubs.ToArray()), p, 1.4f);
            foreach (var p in Scatter(new Rect(-200f, -70f, 200f, 110f), 26, 6f, (x, z) => WT(x, z) > 0.55f && Free(x, z, 1.3f) && LineDist(Roads, x, z) > 2f))
                Shrub(Pick(shrubs.ToArray()), p, 1.3f);
            foreach (var pd in Ponds)
            {
                if (pd.Name == "Oasis") continue;
                var pond = pd;
                foreach (var p in Scatter(new Rect(pd.C.x - pd.R * 2.8f, pd.C.y - pd.R * 2.8f, pd.R * 5.6f, pd.R * 5.6f), 6, 4f, (x, z) =>
                         { float d = Vector2.Distance(new Vector2(x, z), pond.C) / pond.R; return d > 1.55f && d < 2.6f && Free(x, z, 1.2f); }))
                    Shrub(Pick(shrubs.ToArray()), p, 1.2f);
            }
        }
        if (dry.Count > 0)
            foreach (var p in Scatter(new Rect(-172f, -230f, 400f, 160f), 26, 9f, (x, z) => (WS(x, z) > 0.5f || WD(x, z) > 0.45f) && Free(x, z, 1.3f) && LineDist(Trenches, x, z) > 2f))
                Shrub(Pick(dry.ToArray()), p, 1.3f);

        ScannedLogs();
        BarkWood();
        Debug.Log($"[MansLand] nature: {placed} Toby rocks + shrubs");
    }

    static void ScannedLogs()
    {
        var logs = ScanLogs();
        if (logs.Count == 0) return;
        var forest = new Rect(-215f, 30f, 230f, 160f);
        foreach (var p in Scatter(forest, 34, 9f, (x, z) => WF(x, z) > 0.45f && Mountain(x, z) < 0.6f && Free(x, z, 1.8f)))
        {
            float a = Rf(0f, Mathf.PI * 2f);
            PlaceLog(NatGroup(p), Pick(logs.ToArray()), G(p.x, p.y), new Vector3(Mathf.Cos(a), Rf(-0.06f, 0.06f), Mathf.Sin(a)), Rf(2.2f, 4.2f), true, true);
            Reserve(p.x, p.y, 1.8f);
        }
        // log piles: by the mill pond, along the forest road, at the HQ and in the snow pass outpost
        foreach (var c in new[] { new Vector2(-156f, 40f), new Vector2(-138f, 58f), new Vector2(-36f, 90f), new Vector2(-60f, 118f), new Vector2(22f, -170f), new Vector2(84f, 108f) })
            if (FindFree(c, 9f, 2.6f, out Vector2 p)) { LogPileScan(NatGroup(p), p.x, p.y, Rf(0f, 180f), logs); Reserve(p.x, p.y, 2.8f); }
    }

    static void LogPileScan(Transform parent, float x, float z, float yaw, List<GameObject> logs)
    {
        Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        float g = Ground(x, z);
        int[] rows = { 4, 3, 2 };
        for (int row = 0; row < rows.Length; row++)
            for (int i = 0; i < rows[row]; i++)
            {
                float lx = (i - (rows[row] - 1) * 0.5f) * 0.36f;
                Vector3 c = new Vector3(x, g + 0.18f + row * 0.3f, z) + side * lx;
                PlaceLog(parent, Pick(logs.ToArray()), c, along + side * Rf(-0.04f, 0.04f), Rf(2.6f, 3.0f), true);
            }
    }

    const string BarkDir = MansLandAssets.Store + "/TreeBarkMaterialPack/URP/Materials/";

    static List<Material> BarkMats()
    {
        var l = new List<Material>();
        for (int i = 1; i <= 9; i++)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{BarkDir}M_TreeBark_{i:00}.mat");
            if (m != null) { l.Add(m); MeshKit.Tile[m] = 1.6f; }
        }
        return l;
    }

    // fallen trunks with broken branch stubs and sawn stumps, in the Tree Bark materials
    static void BarkWood()
    {
        var barks = BarkMats();
        if (barks.Count == 0) return;
        var k = new MeshKit();
        Material cut = M("RoughWood");
        var forest = new Rect(-215f, 30f, 230f, 160f);
        foreach (var p in Scatter(forest, 26, 12f, (x, z) => WF(x, z) > 0.45f && Mountain(x, z) < 0.6f && Free(x, z, 3f)))
        {
            Material bark = barks[R.Next(barks.Count)];
            float yaw = Rf(0f, Mathf.PI * 2f), len = Rf(5f, 10f), r0 = Rf(0.26f, 0.42f);
            Vector2 d = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw));
            Vector2 a = p - d * len * 0.5f, b = p + d * len * 0.5f;
            if (!Free(a.x, a.y, 0.8f) || !Free(b.x, b.y, 0.8f)) continue;
            Vector3 A = G(a.x, a.y) + Vector3.up * r0 * 0.75f, B = G(b.x, b.y) + Vector3.up * r0 * 0.55f;
            k.Cylinder(A, B, r0, r0 * 0.62f, 12, bark);
            k.Cylinder(A - (B - A).normalized * 0.02f, A, r0 * 0.98f, r0 * 0.98f, 12, cut);
            for (int i = Ri(1, 4); i > 0; i--)
            {
                Vector3 s = Vector3.Lerp(A, B, Rf(0.3f, 0.9f));
                Vector3 bd = new Vector3(Rf(-1f, 1f), Rf(0.2f, 1f), Rf(-1f, 1f)).normalized * Rf(0.6f, 1.6f);
                k.Cylinder(s, s + bd, r0 * 0.28f, 0.03f, 6, bark, false);
            }
            Reserve(p.x, p.y, len * 0.5f);
        }
        foreach (var p in Scatter(forest, 26, 8f, (x, z) => WF(x, z) > 0.4f && Mountain(x, z) < 0.6f && Free(x, z, 1f)))
        {
            Material bark = barks[R.Next(barks.Count)];
            float r = Rf(0.32f, 0.6f), h = Rf(0.35f, 0.9f);
            Vector3 g = G(p.x, p.y);
            k.Cylinder(g - Vector3.up * 0.3f, g + Vector3.up * h, r * 1.18f, r, 12, bark, false);
            k.Cylinder(g + Vector3.up * h, g + Vector3.up * (h + 0.02f), r, r * 0.97f, 12, cut);
            Reserve(p.x, p.y, r + 0.4f);
        }
        Bk(k, "bark_trunks_wood", Sub(0, "Nature"));
    }
}
