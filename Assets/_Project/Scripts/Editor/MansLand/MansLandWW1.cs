using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// The WW1 battlefield between the two trench lines (south):
//   * the shelled old front line across the middle of no man's land (zigzag pieces with collapsed ends),
//   * three zigzag communication trenches that link the north line to the south line through it,
//   * T-head listening saps from both lines, many more shell holes (some flooded, some smouldering),
//   * dressing: field gun and mortar emplacements, tank and biplane wrecks, concertina wire, chevaux de frise, supply
//     dumps, dugout entrances, telegraph poles, corrugated iron, grave markers, clutter along the trench floors.
public static partial class MansLandBuilder
{
    static readonly List<Line> MidTrenches = new List<Line>();
    static float MidZ(float x) => -125f + 2.5f * Mathf.Sin(x / 19f + 0.7f);

    static Vector2 JoinPoint(Line main, int line, float x0)
    {
        var p = new Vector2(x0, TrenchZ(line, x0));
        if (main == null) return p;
        main.Dist(p, out float s);
        return main.At(s, out _);
    }

    // called by PlanTrenches before the shell holes are scattered (they keep clear of every trench)
    static void PlanNoMansLandTrenches()
    {
        MidTrenches.Clear();
        Line l0 = Trenches.Find(t => t.Main && t.Front < 0), l1 = Trenches.Find(t => t.Main && t.Front > 0);

        // the old front line, shelled to pieces: zigzag segments with collapsed (shallow) ends; the gaps leave room for
        // the ruins and the burning wrecks
        foreach (var span in new[] { new Vector2(-128f, -76f), new Vector2(-48f, -25f), new Vector2(-6f, 41f), new Vector2(96f, 114f) })
        {
            var pts = new List<Vector2>();
            int n = Mathf.Max(2, Mathf.RoundToInt((span.y - span.x) / 8f));
            for (int j = 0; j <= n; j++)
            {
                float x = Mathf.Lerp(span.x, span.y, j / (float)n);
                pts.Add(new Vector2(x, MidZ(x) + ((j & 1) == 0 ? -2.4f : 2.4f)));
            }
            MidTrenches.Add(AddTrench(pts, 1.0f, 1.9f, true, true, false, 0));
        }

        // communication trenches through no man's land, north line -> south line
        foreach (float x0 in new[] { -106f, -50f, 4f })
        {
            Vector2 a = JoinPoint(l0, 0, x0), b = JoinPoint(l1, 1, x0);
            var pts = new List<Vector2> { a };
            int n = Mathf.Max(3, Mathf.RoundToInt((a.y - b.y) / 7f));
            for (int j = 1; j < n; j++)
                pts.Add(new Vector2(x0 + ((j & 1) == 0 ? -2.6f : 2.6f) + Rf(-0.8f, 0.8f), Mathf.Lerp(a.y, b.y, j / (float)n)));
            pts.Add(b);
            AddTrench(pts, 1.0f, 1.9f, false, false, false, 0);
        }

        // T-head listening saps
        void Sap(Line main, int line, float x0, float len)
        {
            int front = line == 0 ? -1 : 1;                     // towards the enemy
            Vector2 a = JoinPoint(main, line, x0);
            Vector2 m = a + new Vector2(Rf(-2.5f, 2.5f), front * len * 0.55f), e = a + new Vector2(Rf(-2f, 2f), front * len);
            AddTrench(new List<Vector2> { a, m, e }, 1.0f, 1.8f, false, false, false, front);
            AddTrench(new List<Vector2> { e + new Vector2(-3.8f, front * 0.6f), e + new Vector2(3.8f, -front * 0.6f) }, 1.0f, 1.8f, true, true, false, front);
        }
        Sap(l0, 0, -118f, 11f); Sap(l0, 0, 70f, 11f);
        Sap(l1, 1, -92f, 11f); Sap(l1, 1, 56f, 11f);
    }

    // more shell holes: dense in no man's land, some behind both lines (after the ruins / bunkers / HQ are planned)
    static void PlanExtraCraters()
    {
        var spawns = SpawnPoints();
        bool Clear(float x, float z, float r)
        {
            var q = new Vector2(x, z);
            foreach (var t in Trenches) if (t.Dist(q, out _) < t.HalfWidth + r + 2.2f) return false;
            foreach (var c in Craters) { float dx = x - c.x, dz = z - c.y, rr = c.z + r + 0.8f; if (dx * dx + dz * dz < rr * rr) return false; }
            foreach (var sp in spawns) if ((new Vector2(sp.x, sp.z) - q).sqrMagnitude < (r + 6f) * (r + 6f)) return false;
            if (InsideBuilding(x, z, -r - 3f)) return false;
            return OnLand(x, z, 1.2f) && KeepFree(x, z, r);
        }
        int before = Craters.Count;
        foreach (var p in Scatter(new Rect(TrenchX0 + 4f, -150f, TrenchX1 - TrenchX0 - 8f, 52f), 55, 5f, (x, z) => Clear(x, z, 2.6f)))
        { float r = Rf(1.4f, 3.4f); Craters.Add(new Vector4(p.x, p.y, r, r * Rf(0.22f, 0.32f))); }
        foreach (var p in Scatter(new Rect(TrenchX0, -88f, TrenchX1 - TrenchX0, 18f), 14, 9f, (x, z) => z > TrenchZ(0, x) + 6f && Clear(x, z, 3f)))
        { float r = Rf(1.8f, 3.6f); Craters.Add(new Vector4(p.x, p.y, r, r * Rf(0.2f, 0.3f))); }
        foreach (var p in Scatter(new Rect(TrenchX0, -180f, TrenchX1 - TrenchX0, 16f), 12, 9f, (x, z) => z < TrenchZ(1, x) - 6f && Clear(x, z, 3f)))
        { float r = Rf(1.8f, 3.6f); Craters.Add(new Vector4(p.x, p.y, r, r * Rf(0.2f, 0.3f))); }
        Debug.Log($"[MansLand] WW1: {Trenches.Count} trench lines, {Craters.Count} shell holes ({Craters.Count - before} extra)");
    }

    // ================================================================== dressing (after BuildTrenchesSector)
    static void BuildWW1Battlefield()
    {
        var obst = Sub(3, "Obstacles"); var debris = Sub(3, "Debris"); var ww = Sub(3, "WW1");
        Rect nml = new Rect(TrenchX0 + 4f, -150f, TrenchX1 - TrenchX0 - 8f, 52f);
        Rect field = new Rect(-172f, -200f, 300f, 130f);
        int count = 0;

        // old front line: broken sandbag parapets on both sides, clutter on the floor
        var kp = new MeshKit();
        foreach (var t in MidTrenches)
            for (float s = 2f; s < t.Length - 2f; s += 3f)
            {
                if (Chance(0.3f)) continue;                                                     // shelled gaps
                Vector2 a = t.At(s, out Vector2 ta), b = t.At(Mathf.Min(t.Length, s + 2.6f), out _);
                Vector2 n = new Vector2(-ta.y, ta.x) * (t.HalfWidth + 0.85f);
                foreach (int side in new[] { -1, 1 })
                {
                    if (Chance(0.25f)) continue;
                    Vector2 pa = a + n * side, pb = b + n * side;
                    if (InOtherTrench(t, pa, 1.2f) || InOtherTrench(t, pb, 1.2f)) continue;
                    SandbagWall(kp, new Vector3(pa.x, 0f, pa.y), new Vector3(pb.x, 0f, pb.y), Ri(1, 4));
                }
            }
        Bk(kp, "oldfront_parapets", obst);
        foreach (var t in MidTrenches)
            for (float s = 5f; s < t.Length - 5f; s += Rf(7f, 12f))
            {
                if (!Chance(0.55f)) continue;
                Vector2 c = t.At(s, out Vector2 tg), w = c + new Vector2(-tg.y, tg.x) * (Chance(0.5f) ? 1f : -1f) * (t.HalfWidth - 0.4f);
                if (InOtherTrench(t, w, 0.4f)) continue;
                Put(Pick("ammo_box", "old_military_crate", "Barrel_01", "old_tyre", "wooden_crate_02"), w.x, w.y, Rf(0f, 360f), 0.95f, debris, 0.05f, 14f);
            }

        // concertina wire: loose coils across no man's land and in front of the old front line
        var kc = new MeshKit();
        foreach (var p in Scatter(nml, 24, 11f, (x, z) => Free(x, z, 1.2f) && LineDist(Trenches, x, z) > 2.5f))
        {
            Vector2 d = Dir(90f + Rf(-35f, 35f)) * Rf(3f, 6f);
            Vector2 a = p - d, b = p + d;
            if (!WireOk(a) || !WireOk(b)) continue;
            Concertina(kc, a, b); count++;
        }
        foreach (var t in MidTrenches)
            for (float s = 4f; s < t.Length - 4f; s += Rf(10f, 16f))
            {
                Vector2 c = t.At(s, out Vector2 tg), n = new Vector2(-tg.y, tg.x) * (Chance(0.5f) ? 1f : -1f);
                Vector2 a = c + n * 6.5f - tg * 3f, b = c + n * 6.5f + tg * 3.5f;
                if (WireOk(a) && WireOk(b) && WireOk((a + b) * 0.5f)) { Concertina(kc, a, b); count++; }
            }
        Bk(kc, "concertina_wire", obst, false, ShadowCastingMode.Off);

        // chevaux de frise
        var kf = new MeshKit();
        foreach (var p in Scatter(nml, 14, 12f, (x, z) => Free(x, z, 2f) && LineDist(Trenches, x, z) > 3f))
        { ChevalDeFrise(kf, p.x, p.y, Rf(0f, 180f)); Reserve(p.x, p.y, 2f); count++; }
        Bk(kf, "chevaux_de_frise_wood", obst);

        // artillery behind both lines: field guns in sandbag horseshoes, mortar pits
        int guns = 0;
        foreach (float x in new[] { -145f, -122f, -86f, -48f, -8f, 28f, 88f, 106f })
        {
            if (guns >= 4) break;
            float z = TrenchZ(0, x) + 17f;
            if (!Free(x, z, 4.5f) || LineDist(Trenches, x, z) < 4.5f) continue;
            GunPit(ww, x, z, 180f); guns++;
        }
        int guns1 = 0;
        foreach (float x in new[] { -150f, -128f, -92f, -58f, 44f, 76f, 100f })
        {
            if (guns1 >= 4) break;
            float z = TrenchZ(1, x) - 15f;
            if (!Free(x, z, 4.5f) || LineDist(Trenches, x, z) < 4.5f) continue;
            GunPit(ww, x, z, 0f); guns1++;
        }
        int mortars = 0;
        foreach (var p in Scatter(new Rect(TrenchX0, -88f, TrenchX1 - TrenchX0, 16f), 8, 25f, (x, z) => z > TrenchZ(0, x) + 8f && Free(x, z, 2.4f) && LineDist(Trenches, x, z) > 2f))
            if (mortars < 3) { MortarPit(ww, p.x, p.y, 180f); mortars++; }
        foreach (var p in Scatter(new Rect(TrenchX0, -178f, TrenchX1 - TrenchX0, 14f), 8, 25f, (x, z) => z < TrenchZ(1, x) - 8f && Free(x, z, 2.4f) && LineDist(Trenches, x, z) > 2f))
            if (mortars < 6) { MortarPit(ww, p.x, p.y, 0f); mortars++; }

        // wrecks in no man's land: two rhomboid tanks and a crashed biplane
        var wrecks = Sub(3, "Wrecks");
        int tanks = 0;
        foreach (var p in Scatter(nml, 6, 40f, (x, z) => Free(x, z, 5.5f) && LineDist(Trenches, x, z) > 4.5f))
        {
            if (tanks >= 2) break;
            TankWreck(wrecks, p.x, p.y, Rf(0f, 360f)); Reserve(p.x, p.y, 5.5f); tanks++;
        }
        foreach (var p in Scatter(nml, 1, 1f, (x, z) => Free(x, z, 5f) && LineDist(Trenches, x, z) > 4f))
        { BiplaneWreck(wrecks, p.x, p.y, Rf(0f, 360f)); Reserve(p.x, p.y, 5f); }

        // supply dumps behind both lines
        int dumps = 0;
        foreach (var dc in new[] { new Vector2(-135f, -80f), new Vector2(-12f, -82f), new Vector2(78f, -80f), new Vector2(-128f, -172f), new Vector2(-70f, -173f), new Vector2(84f, -171f) })
            if (FindFree(dc, 8f, 4.5f, out Vector2 p)) { SupplyDump(ww, p.x, p.y, p.y > -125f ? 0f : 180f); dumps++; }

        // dugout entrances in the rear walls of the fire trenches, corrugated iron, crates along the floors
        var kd = new MeshKit(); var ki = new MeshKit();
        foreach (var t in Trenches)
        {
            if (!t.Main) continue;
            t.At(t.Length * 0.5f, out Vector2 tn);
            int frontSide = Mathf.Sign(tn.x) == Mathf.Sign(t.Front) ? 1 : -1;
            for (float s = 30f; s < t.Length - 20f; s += Rf(46f, 60f))
            {
                Vector2 c = t.At(s, out Vector2 tg), rear = new Vector2(-tg.y, tg.x) * -frontSide;
                Vector2 w = c + rear * (t.HalfWidth - 0.08f);
                if (InOtherTrench(t, w, 0.8f)) continue;
                float floor = t.SurfAt(s) - t.Depth * t.Taper(s);
                Dugout(kd, new Vector3(w.x, floor, w.y), tg, rear);
            }
            for (float s = 18f; s < t.Length - 10f; s += Rf(30f, 42f))
            {
                Vector2 c = t.At(s, out Vector2 tg), rear = new Vector2(-tg.y, tg.x) * -frontSide;
                Vector2 w = c + rear * (t.HalfWidth - 0.3f);
                if (InOtherTrench(t, w, 0.8f)) continue;
                float floor = t.SurfAt(s) - t.Depth * t.Taper(s);
                Quaternion r = Quaternion.LookRotation(new Vector3(rear.x, 0f, rear.y)) * Quaternion.Euler(-72f, 90f, 0f);
                CorrugatedSheet(ki, new Vector3(w.x, floor + 0.85f, w.y), r);
            }
            for (float s = 8f; s < t.Length - 6f; s += Rf(13f, 19f))
            {
                Vector2 c = t.At(s, out Vector2 tg), rear = new Vector2(-tg.y, tg.x) * -frontSide;
                Vector2 w = c + rear * (t.HalfWidth - 0.38f);
                if (InOtherTrench(t, w, 0.5f)) continue;
                Put(Pick("ammo_box", "old_military_crate", "Barrel_01", "ammo_box"), w.x, w.y, Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg + Rf(-10f, 10f), 0.9f, debris, 0f, 4f);
            }
        }
        Bk(kd, "dugout_entrances_wood", Sub(3, "TrenchWorks"));
        foreach (var p in Scatter(field, 40, 6f, (x, z) => WS(x, z) > 0.5f && Free(x, z, 1f)))
            CorrugatedSheet(ki, G(p.x, p.y) + Vector3.up * 0.06f, Quaternion.Euler(Rf(-10f, 10f), Rf(0f, 360f), Rf(-12f, 12f)));
        Bk(ki, "corrugated_iron_metal", debris, false);

        // telegraph poles behind both lines (clear of the zip lines; the wires don't collide)
        var kt = new MeshKit(); var kwr = new MeshKit();
        foreach (int line in new[] { 0, 1 })
        {
            Vector3? prev = null;
            for (float x = TrenchX0 + 6f; x < TrenchX1; x += 18f)
            {
                float z = line == 0 ? TrenchZ(0, x) + 25f : TrenchZ(1, x) - 21f;
                if (!Free(x, z, 0.8f) || LineDist(Trenches, x, z) < 1.5f || NearZip(new Vector2(x, z), 8f)) { prev = null; continue; }
                Vector3 top = TelegraphPole(kt, x, z);
                if (prev.HasValue && (top - prev.Value).magnitude < 26f && !ZipCrosses(new Vector2(prev.Value.x, prev.Value.z), new Vector2(x, z)))
                    Wires(kwr, prev.Value, top);
                prev = top;
                Reserve(x, z, 0.8f);
            }
        }
        Bk(kt, "telegraph_poles_wood", ww);
        Bk(kwr, "telegraph_wires", ww, false, ShadowCastingMode.Off);

        // grave markers
        foreach (var gc in new[] { new Vector2(-150f, -76f), new Vector2(96f, -72f), new Vector2(-150f, -176f), new Vector2(110f, -174f) })
            if (FindFree(gc, 10f, 5f, out Vector2 p)) Graves(ww, p.x, p.y);

        // more shattered trees and stumps
        var ks = new MeshKit();
        foreach (var p in Scatter(field, 24, 7f, (x, z) => WS(x, z) > 0.55f && Free(x, z, 1f) && LineDist(Trenches, x, z) > 2f))
        { ShatteredTree(ks, p.x, p.y); Reserve(p.x, p.y, 1f); }
        Bk(ks, "shattered_trees_2", Sub(3, "Nature"));
        foreach (var p in Scatter(field, 26, 8f, (x, z) => WS(x, z) > 0.5f && Free(x, z, 1f)))
        { Put(Pick("tree_stump_01", "tree_stump_02"), p.x, p.y, Rf(0f, 360f), Rf(0.9f, 1.3f), Sub(3, "Nature"), 0.1f, 8f); Reserve(p.x, p.y, 1f); }

        // shell holes: some flooded, some still smouldering
        var order = new List<int>();
        for (int i = 0; i < Craters.Count; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--) { int j = R.Next(i + 1); int tmp = order[i]; order[i] = order[j]; order[j] = tmp; }
        int pools = 0, fires = 0;
        var water = Sub(3, "Water"); var fx = Sub(3, "Fires");
        foreach (int i in order)
        {
            var c = Craters[i];
            if (c.y > -98f || c.y < -152f || !KeepFree(c.x, c.y, 0.5f)) continue;
            if (pools < 10 && c.z >= 2.6f && CraterPool(water, c)) { pools++; Reserve(c.x, c.y, c.z * 0.7f); continue; }
            if (fires < 7 && c.z < 3.2f) { CraterFire(fx, c); fires++; Reserve(c.x, c.y, 1.2f); }
        }
        Debug.Log($"[MansLand] WW1 dressing: {count} wire / obstacles, {guns + guns1} field guns, {mortars} mortars, {tanks} tanks, {dumps} dumps, {pools} flooded + {fires} burning shell holes");
    }

    // ------------------------------------------------------------------ zip line clearance
    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    static bool NearZip(Vector2 p, float r)
    {
        foreach (var z in Zips) if (SegDist(p, z.A, z.B) < r) return true;
        return false;
    }

    static bool ZipCrosses(Vector2 a, Vector2 b)
    {
        float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
        foreach (var z in Zips)
        {
            Vector2 r = b - a, s = z.B - z.A;
            float d = Cross(r, s);
            if (Mathf.Abs(d) < 1e-5f) continue;
            float t = Cross(z.A - a, s) / d, u = Cross(z.A - a, r) / d;
            if (t >= -0.05f && t <= 1.05f && u >= -0.05f && u <= 1.05f) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ pieces
    // coiled barbed wire on screw pickets (no collision: visual cover)
    static void Concertina(MeshKit k, Vector2 a, Vector2 b)
    {
        Material m = M("RustyMetal");
        Vector2 dir2 = b - a; float L = dir2.magnitude; if (L < 1f) return; dir2 /= L;
        Vector3 side = Vector3.Cross(Vector3.up, new Vector3(dir2.x, 0f, dir2.y));
        const float rad = 0.42f, pitch = 0.45f; const int seg = 7;
        Vector3 prev = Vector3.zero; bool has = false;
        for (float s = 0f; s <= L; s += pitch / seg)
        {
            float ang = s / pitch * Mathf.PI * 2f;
            Vector2 q = a + dir2 * s;
            Vector3 p = new Vector3(q.x, Ground(q.x, q.y) + rad * 0.95f, q.y) + Vector3.up * (Mathf.Sin(ang) * rad) + side * (Mathf.Cos(ang) * rad * 1.05f);
            if (has) k.Beam(prev, p, 0.013f, 0.013f, m);
            prev = p; has = true;
        }
        for (float s = 0.4f; s < L; s += 3f)
        {
            Vector2 q = a + dir2 * s;
            float g = Ground(q.x, q.y);
            foreach (float sd in new[] { -0.55f, 0.55f })
                k.Box(new Vector3(q.x, g + 0.5f, q.y) + side * sd, new Vector3(0.035f, 1.25f, 0.035f), Quaternion.Euler(Rf(-6f, 6f), 0f, Rf(-6f, 6f)), m);
        }
    }

    static void ChevalDeFrise(MeshKit k, float x, float z, float yaw)
    {
        Material wood = M("Bark"), wire = M("RustyMetal");
        Vector3 ax = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 c = G(x, z) + Vector3.up * 0.62f;
        k.Cylinder(c - ax * 1.7f, c + ax * 1.7f, 0.11f, 0.11f, 8, wood);
        var tips = new List<Vector3>();
        for (int i = 0; i < 5; i++)
        {
            Vector3 p = c + ax * (-1.4f + i * 0.7f);
            foreach (float ang in new[] { 45f, -45f })
            {
                Vector3 d = Quaternion.AngleAxis(ang, ax) * Vector3.up;
                k.Cylinder(p - d * 0.85f, p + d * 0.85f, 0.045f, 0.03f, 6, wood);
                tips.Add(p + d * 0.85f);
            }
        }
        for (int i = 0; i + 2 < tips.Count; i++) k.Beam(tips[i], tips[i + 2], 0.012f, 0.012f, wire);
    }

    static void GunPit(Transform parent, float x, float z, float yaw)
    {
        var k = new MeshKit();
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Vector3 c = G(x, z);
        FieldGun(k, c, yaw + Rf(-12f, 12f));
        for (int i = 0; i < 7; i++)                                      // sandbag horseshoe, open at the back
        {
            float a0 = -110f + i * 31.4f, a1 = a0 + 31.4f;
            Vector3 p0 = c + Quaternion.Euler(0f, yaw + a0, 0f) * Vector3.forward * 3.9f;
            Vector3 p1 = c + Quaternion.Euler(0f, yaw + a1, 0f) * Vector3.forward * 3.9f;
            SandbagWall(k, p0, p1, i == 3 ? 3 : 5);
        }
        ShellPile(k, c + r * new Vector3(1.8f, 0f, -2.6f), yaw + 90f, 3);
        Bk(k, "field_gun_pit", parent);
        Vector3 cp = c + r * new Vector3(-1.9f, 0f, -2.4f);
        Put(Pick("ammo_box", "wooden_military_crate", "old_military_crate"), cp.x, cp.z, yaw + Rf(-20f, 20f), 1.2f, parent);
        Reserve(x, z, 4.5f);
    }

    static void FieldGun(MeshKit k, Vector3 c, float yaw)
    {
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Material steel = M("Cont_Frame"), wood = M("RoughWood"), rust = M("RustyMetal");
        Vector3 W(float lx, float ly, float lz) => c + r * new Vector3(lx, ly, lz);
        const float wr = 0.68f;
        Vector3 axis = r * Vector3.right, fwd = r * Vector3.forward;
        foreach (float sx in new[] { -0.82f, 0.82f })                     // spoked wheels
        {
            Vector3 hub = W(sx, wr, 0f);
            k.Cylinder(hub - axis * 0.12f, hub + axis * 0.12f, 0.11f, 0.11f, 10, steel);
            for (int i = 0; i < 14; i++)
            {
                float a0 = i / 14f * Mathf.PI * 2f, a1 = (i + 1) / 14f * Mathf.PI * 2f;
                k.Beam(hub + (Vector3.up * Mathf.Cos(a0) + fwd * Mathf.Sin(a0)) * wr, hub + (Vector3.up * Mathf.Cos(a1) + fwd * Mathf.Sin(a1)) * wr, 0.09f, 0.08f, wood);
            }
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f;
                k.Beam(hub, hub + (Vector3.up * Mathf.Cos(a) + fwd * Mathf.Sin(a)) * (wr - 0.04f), 0.035f, 0.035f, wood);
            }
        }
        k.Cylinder(W(-0.95f, wr, 0f), W(0.95f, wr, 0f), 0.06f, 0.06f, 8, steel);                    // axle
        Vector3 tA = W(0f, wr + 0.05f, 0.1f), tB = W(0f, 0f, -3.1f);
        tB.y = Ground(tB.x, tB.z) + 0.12f;
        k.Beam(tA, tB, 0.26f, 0.22f, steel);                                                         // trail
        k.Box(tB - Vector3.up * 0.1f, new Vector3(0.6f, 0.4f, 0.08f), r, steel);                     // spade
        k.Box(W(0f, wr + 0.55f, 0.35f), new Vector3(1.75f, 1.05f, 0.04f), r * Quaternion.Euler(-8f, 0f, 0f), steel);   // shield
        Quaternion el = r * Quaternion.Euler(-9f, 0f, 0f);
        Vector3 breech = W(0f, wr + 0.42f, -0.55f), muzzle = breech + el * Vector3.forward * 2.9f;
        k.Cylinder(breech, muzzle, 0.1f, 0.075f, 12, steel);                                          // barrel
        Vector3 rc = breech + el * Vector3.down * 0.17f;
        k.Cylinder(rc, rc + el * Vector3.forward * 1.5f, 0.09f, 0.09f, 10, rust);                     // recoil cylinder
        k.Box(breech - el * Vector3.forward * 0.15f, new Vector3(0.3f, 0.3f, 0.4f), el, steel);       // breech block
    }

    // shells lying in a small pyramid
    static void ShellPile(MeshKit k, Vector3 p, float yaw, int rows)
    {
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Material brass = M("CraneYellow"), steel = M("Cont_Frame");
        float g = Ground(p.x, p.z);
        for (int row = 0; row < rows; row++)
        {
            int count = rows + 2 - row;
            for (int i = 0; i < count; i++)
            {
                float lx = (i - (count - 1) * 0.5f) * 0.13f, ly = 0.065f + row * 0.11f;
                Vector3 a = p + r * new Vector3(lx, 0f, -0.22f), b = p + r * new Vector3(lx, 0f, 0.14f);
                a.y = b.y = g + ly;
                k.Cylinder(a, b, 0.062f, 0.062f, 8, brass);
                k.Cylinder(b, b + r * Vector3.forward * 0.16f, 0.058f, 0.012f, 8, steel);
            }
        }
    }

    static void MortarPit(Transform parent, float x, float z, float yaw)
    {
        var k = new MeshKit();
        Vector3 c = G(x, z);
        Quaternion ry = Quaternion.Euler(0f, yaw, 0f);
        for (int i = 0; i < 8; i++)
        {
            if (i == 4) continue;                                                         // the way in, at the back
            float a0 = yaw + i * 45f, a1 = a0 + 45f;
            SandbagWall(k, c + Quaternion.Euler(0f, a0, 0f) * Vector3.forward * 1.9f, c + Quaternion.Euler(0f, a1, 0f) * Vector3.forward * 1.9f, 3);
        }
        Material steel = M("Cont_Frame");
        Quaternion aim = Quaternion.Euler(-50f, yaw + Rf(-10f, 10f), 0f);
        k.Box(c + Vector3.up * 0.05f, new Vector3(0.6f, 0.08f, 0.6f), ry, steel);                    // base plate
        Vector3 b = c + Vector3.up * 0.12f, m = b + aim * Vector3.forward * 1.15f;
        k.Cylinder(b, m, 0.065f, 0.06f, 10, steel);                                                   // tube
        Vector3 mid = Vector3.Lerp(b, m, 0.62f);
        foreach (float s in new[] { -0.35f, 0.35f }) k.Beam(mid, c + ry * new Vector3(s, 0.02f, 0.55f), 0.03f, 0.03f, steel);   // bipod
        ShellPile(k, c + ry * new Vector3(0.9f, 0f, -0.9f), yaw + 90f, 2);
        Bk(k, "mortar_pit", parent);
        Reserve(x, z, 2.4f);
    }

    // a flat face (3 or 4 points) facing away from `inside`
    static void Face(MeshKit k, Vector3 inside, Material m, params Vector3[] p)
    {
        Vector3 c = Vector3.zero;
        foreach (var v in p) c += v;
        c /= p.Length;
        bool flip = Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), c - inside) < 0f;
        if (p.Length == 3) { if (flip) k.Tri(p[0], p[2], p[1], m); else k.Tri(p[0], p[1], p[2], m); }
        else { if (flip) k.Quad(p[0], p[3], p[2], p[1], m); else k.Quad(p[0], p[1], p[2], p[3], m); }
    }

    // a convex side outline (z, y) extruded across x0..x1, placed by W
    static void Prism(MeshKit k, Vector2[] poly, float x0, float x1, System.Func<Vector3, Vector3> W, Material m)
    {
        int n = poly.Length;
        Vector2 cen = Vector2.zero;
        foreach (var p in poly) cen += p;
        cen /= n;
        Vector3 mid = W(new Vector3((x0 + x1) * 0.5f, cen.y, cen.x));
        Vector3 Pt(float x, Vector2 p) => W(new Vector3(x, p.y, p.x));
        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % n];
            Face(k, mid, m, Pt(x0, a), Pt(x0, b), Pt(x1, b), Pt(x1, a));
        }
        for (int i = 1; i < n - 1; i++)
        {
            Face(k, mid, m, Pt(x0, poly[0]), Pt(x0, poly[i]), Pt(x0, poly[i + 1]));
            Face(k, mid, m, Pt(x1, poly[0]), Pt(x1, poly[i]), Pt(x1, poly[i + 1]));
        }
    }

    // a WW1 rhomboid tank, knocked out and half sunk into the mud
    static void TankWreck(Transform parent, float x, float z, float yaw)
    {
        var k = new MeshKit();
        Material hull = M("RustyMetal"), dark = M("Cont_Frame"), plate = M("MetalPlate");
        Quaternion r = Quaternion.Euler(Rf(-8f, 5f), yaw, Rf(-6f, 6f));
        Vector3 c = G(x, z) - Vector3.up * 0.45f;
        Vector3 W(Vector3 v) => c + r * v;
        Vector2[] side = { new Vector2(3.0f, 0.0f), new Vector2(4.1f, 1.2f), new Vector2(3.2f, 2.4f), new Vector2(-3.2f, 2.3f), new Vector2(-4.0f, 1.1f), new Vector2(-2.9f, 0.05f) };
        Prism(k, side, -2.0f, -1.4f, W, hull);
        Prism(k, side, 1.4f, 2.0f, W, hull);
        k.Box(W(new Vector3(0f, 1.35f, -0.2f)), new Vector3(2.8f, 1.8f, 5.6f), r, plate);                  // hull
        k.Box(W(new Vector3(0f, 2.55f, 1.9f)), new Vector3(1.5f, 0.55f, 1.2f), r, plate);                  // cab
        k.Cylinder(W(new Vector3(0.6f, 2.25f, -1.5f)), W(new Vector3(0.6f, 2.95f, -1.6f)), 0.12f, 0.12f, 8, dark);   // exhaust
        foreach (int s in new[] { -1, 1 })                                                                  // sponsons
        {
            k.Box(W(new Vector3(s * 2.3f, 1.4f, 0.2f)), new Vector3(0.7f, 1.0f, 1.6f), r, plate);
            k.Cylinder(W(new Vector3(s * 2.6f, 1.5f, 0.6f)), W(new Vector3(s * 2.9f, 1.55f, 1.8f)), 0.07f, 0.06f, 8, dark);
        }
        foreach (float sx in new[] { -1.7f, 1.7f })                                                         // track shoes
            for (int i = 0; i < side.Length; i++)
            {
                Vector2 a = side[i], b = side[(i + 1) % side.Length];
                float len = Vector2.Distance(a, b);
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.42f));
                Vector2 dir = (b - a) / len, nrm = new Vector2(dir.y, -dir.x);
                Quaternion lr = Quaternion.LookRotation(new Vector3(0f, dir.y, dir.x));
                for (int j = 0; j < n; j++)
                {
                    Vector2 q = Vector2.Lerp(a, b, (j + 0.5f) / n) + nrm * 0.05f;
                    k.Box(W(new Vector3(sx, q.y, q.x)), new Vector3(0.66f, 0.09f, 0.3f), r * lr, dark);
                }
            }
        Bk(k, "tank_wreck_metal", parent);
        if (Chance(0.65f))
        {
            var root = new GameObject("TankFire").transform;
            root.SetParent(parent, false);
            Vector3 p = W(new Vector3(0f, 2.3f, -1.2f));
            root.position = p;
            var fx = new List<ParticleSystem>();
            var pack = PackFire(root, p, FirePool(false), 0.6f);
            if (pack != null) fx.AddRange(pack); else fx.Add(Flames(root, p, 0.7f));
            fx.Add(Smoke(root, p + Vector3.up * 1.2f, 1.6f, 0.12f));
            AddLight(root, "FireLight", p + Vector3.up * 0.6f, LightType.Point, FireColor, 4f, 11f, MapLight.Kind.Fire, null, 0f, null, fx.ToArray());
        }
    }

    static void BiplaneWreck(Transform parent, float x, float z, float yaw)
    {
        var k = new MeshKit();
        Material fabric = M("Canvas"), wood = M("RoughWood"), metal = M("Cont_Frame");
        Quaternion r = Quaternion.Euler(Rf(18f, 28f), yaw, Rf(-14f, 14f));                   // nose down in the mud
        Vector3 c = G(x, z) + Vector3.up * 0.9f;
        Vector3 W(float lx, float ly, float lz) => c + r * new Vector3(lx, ly, lz);
        k.Cylinder(W(0f, 0f, 2.2f), W(0f, 0.15f, -3.6f), 0.5f, 0.16f, 10, fabric);               // fuselage
        k.Cylinder(W(0f, 0f, 2.2f), W(0f, 0f, 2.55f), 0.42f, 0.36f, 10, metal);                    // engine cowling
        k.Box(W(0f, 0f, 2.62f), new Vector3(0.12f, 1.9f, 0.08f), r * Quaternion.Euler(0f, 0f, Rf(20f, 70f)), wood);         // broken propeller
        k.Box(W(0f, -0.45f, 1.1f), new Vector3(7.6f, 0.06f, 1.25f), r * Quaternion.Euler(0f, 0f, Rf(-4f, 4f)), fabric);     // lower wing
        k.Box(W(-1.8f, 0.95f, 1.2f), new Vector3(3.8f, 0.06f, 1.25f), r * Quaternion.Euler(0f, 0f, Rf(8f, 25f)), fabric);   // half an upper wing
        foreach (float sx in new[] { -2.6f, -1.0f, 1.0f, 2.6f })
            if (sx < 0f || Chance(0.5f)) k.Box(W(sx, 0.25f, 1.2f), new Vector3(0.05f, 1.35f, 0.05f), r, wood);                 // struts
        k.Box(W(0f, 0.15f, -3.5f), new Vector3(2.4f, 0.05f, 0.8f), r, fabric);                     // tailplane
        k.Box(W(0f, 0.55f, -3.6f), new Vector3(0.05f, 0.8f, 0.7f), r, fabric);                     // fin
        Vector3 torn = G(x + Rf(-5f, 5f), z + Rf(-5f, 5f)) + Vector3.up * 0.05f;                   // the other half of the upper wing
        k.Box(torn, new Vector3(3.6f, 0.06f, 1.25f), Quaternion.Euler(Rf(-8f, 8f), Rf(0f, 360f), Rf(-8f, 8f)), fabric);
        Bk(k, "biplane_wreck_wood", parent);
    }

    static void SupplyDump(Transform parent, float x, float z, float yaw)
    {
        var k = new MeshKit();
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Vector3 c = G(x, z);
        Tent(k, c + r * new Vector3(0f, 0f, -0.5f), yaw + 90f);
        ShellPile(k, c + r * new Vector3(2.4f, 0f, 1.6f), yaw, 4);
        ShellPile(k, c + r * new Vector3(-2.4f, 0f, 1.8f), yaw + 15f, 3);
        Bk(k, "supply_dump", parent);
        for (int i = 0; i < 9; i++)
        {
            Vector3 p = c + r * new Vector3(Rf(-3.4f, 3.4f), 0f, Rf(2.6f, 4.2f) * (Chance(0.5f) ? 1f : -1f));
            Put(Pick("ammo_box", "wooden_military_crate", "old_military_crate", "ammo_box", "Barrel_01", "wooden_crate_01"), p.x, p.z, yaw + Pick(0f, 90f) + Rf(-8f, 8f), Rf(1.0f, 1.3f), parent);
        }
        Reserve(x, z, 5f);
        Vector3 hint = c + r * new Vector3(0f, 0f, 6.2f);     // an ammo supply crate in front of the dump
        SupplyHints.Add(new Vector2(hint.x, hint.z));
    }

    // timber door frame against the trench wall, a gas curtain and sandbags over the lintel
    static void Dugout(MeshKit k, Vector3 b, Vector2 along2, Vector2 into2)
    {
        Material wood = M("RoughWood"), cloth = M("Canvas"), bags = M("Sandbag");
        Vector3 along = new Vector3(along2.x, 0f, along2.y), into = new Vector3(into2.x, 0f, into2.y);
        Quaternion r = Quaternion.LookRotation(-into);
        const float h = 1.8f;
        foreach (float s in new[] { -0.62f, 0.62f })
            k.Box(b + along * s + Vector3.up * (h * 0.5f), new Vector3(0.16f, h, 0.16f), r, wood);
        k.Box(b + Vector3.up * (h + 0.08f), new Vector3(1.6f, 0.16f, 0.22f), r, wood);
        k.Box(b + into * 0.06f + Vector3.up * (h * 0.47f), new Vector3(1.1f, h * 0.94f, 0.03f), r, cloth);
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 3; i++)
                k.Box(b + along * ((i - 1) * 0.55f + (row & 1) * 0.27f) + into * 0.1f + Vector3.up * (h + 0.25f + row * 0.17f), new Vector3(0.58f, 0.17f, 0.36f), r, bags);
    }

    static void CorrugatedSheet(MeshKit k, Vector3 c, Quaternion r)
    {
        Material m = M("RustyMetal");
        for (int i = 0; i < 8; i++)
            k.Box(c + r * new Vector3((i - 3.5f) * 0.1f, (i & 1) * 0.025f, 0f), new Vector3(0.105f, 0.008f, 1.8f), r * Quaternion.Euler(0f, 0f, (i & 1) == 0 ? 22f : -22f), m);
    }

    // returns where the wires hang (top of the cross bar)
    static Vector3 TelegraphPole(MeshKit k, float x, float z)
    {
        Material wood = M("RoughWood"), white = M("Plaster");
        Vector3 g = G(x, z);
        float lean = Chance(0.18f) ? 0.25f : 0.05f;                                     // some shelled, leaning
        Vector3 up = new Vector3(Rf(-lean, lean), 1f, Rf(-lean, lean)).normalized;
        float h = Rf(5.8f, 6.6f);
        k.Cylinder(g - Vector3.up * 0.5f, g + up * h, 0.13f, 0.09f, 8, wood);
        Quaternion q = Quaternion.FromToRotation(Vector3.up, up);
        Vector3 bar = g + up * (h - 0.35f);
        k.Box(bar, new Vector3(0.1f, 0.1f, 1.5f), q, wood);                             // cross bar (north-south: the line runs east-west)
        foreach (float sz in new[] { -0.6f, -0.2f, 0.2f, 0.6f })
        {
            Vector3 ins = bar + q * new Vector3(0f, 0.05f, sz);
            k.Cylinder(ins, ins + up * 0.14f, 0.035f, 0.03f, 6, white);
        }
        return bar + up * 0.16f;
    }

    static void Wires(MeshKit k, Vector3 a, Vector3 b)
    {
        Material m = M("Cont_Frame");
        foreach (float sz in new[] { -0.4f, 0.4f })
        {
            Vector3 o = new Vector3(0f, 0f, sz), prev = a + o;
            for (int i = 1; i <= 6; i++)
            {
                float t = i / 6f;
                Vector3 p = Vector3.Lerp(a, b, t) + o - Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.45f);
                k.Beam(prev, p, 0.012f, 0.012f, m);
                prev = p;
            }
        }
    }

    static void Graves(Transform parent, float x, float z)
    {
        var k = new MeshKit();
        Material wood = M("RoughWood"), earth = M("Sandbag");
        Quaternion r = Quaternion.Euler(0f, Rf(0f, 360f), 0f);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 5; i++)
            {
                if (Chance(0.12f)) continue;
                Vector3 p = new Vector3(x, 0f, z) + r * new Vector3((i - 2) * 1.5f, 0f, (row - 1) * 2.6f);
                p.y = Ground(p.x, p.z);
                Quaternion t = r * Quaternion.Euler(Rf(-7f, 7f), Rf(-8f, 8f), Rf(-7f, 7f));
                k.Box(p + t * new Vector3(0f, 0.5f, 0f), new Vector3(0.07f, 1.1f, 0.05f), t, wood);
                k.Box(p + t * new Vector3(0f, 0.78f, 0f), new Vector3(0.5f, 0.065f, 0.05f), t, wood);
                k.Box(p + r * new Vector3(0f, 0.02f, -0.95f), new Vector3(0.65f, 0.16f, 1.7f), r, earth);
            }
        Bk(k, "graves_wood", parent, false);
        Reserve(x, z, 5f);
    }

    // a flooded shell hole: a muddy water disc where the crater holds water
    static bool CraterPool(Transform parent, Vector4 c)
    {
        float bottom = Ground(c.x, c.y), level = bottom + Mathf.Min(0.45f, c.w * 0.45f);
        float rad = c.z;
        for (int i = 0; i < 16; i++)
        {
            float a = i / 16f * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float r = 0.2f;
            while (r < c.z * 1.4f && Ground(c.x + d.x * r, c.y + d.y * r) < level) r += 0.1f;
            rad = Mathf.Min(rad, r);
        }
        if (rad < 0.7f) return false;
        var pack = PackWater("M_Water_Canal");
        var mat = pack != null ? pack : AssetDatabase.LoadAssetAtPath<Material>(GenMatDir + "/M_Lake.mat");
        if (mat == null) return false;
        float us = pack != null ? WaterUV : 1f;
        const int seg = 24;
        var v = new List<Vector3> { new Vector3(c.x, level, c.y) };
        var uv = new List<Vector2> { new Vector2(c.x, c.y) * us };
        var tri = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            var w = new Vector3(c.x + Mathf.Cos(a) * (rad + 0.15f), level, c.y + Mathf.Sin(a) * (rad + 0.15f));
            v.Add(w); uv.Add(new Vector2(w.x, w.z) * us);
            if (i > 0) { tri.Add(0); tri.Add(i + 1); tri.Add(i); }
        }
        var mesh = new Mesh { name = "shellhole_water" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        var nrm = new Vector3[v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
        mesh.normals = nrm; mesh.RecalculateBounds(); mesh.RecalculateTangents();
        var go = MeshObject(Unique("shellhole_water"), parent, mesh, mat);
        var wb = go.AddComponent<WaterBody>();
        wb.kind = WaterBody.Kind.Pond; wb.center = new Vector2(c.x, c.y); wb.radius = rad; wb.level = level;
        return true;
    }

    static void CraterFire(Transform parent, Vector4 c)
    {
        var root = new GameObject("ShellholeFire").transform;
        root.SetParent(parent, false);
        Vector3 p = G(c.x + Rf(-0.5f, 0.5f), c.y + Rf(-0.5f, 0.5f)) + Vector3.up * 0.05f;
        root.position = p;
        var fx = new List<ParticleSystem>();
        var pack = PackFire(root, p, Chance(0.5f) ? FirePool(false, true) : FirePool(false), Rf(0.55f, 0.8f));
        if (pack != null) fx.AddRange(pack); else fx.Add(Flames(root, p, 0.7f));
        fx.Add(Smoke(root, p + Vector3.up * 0.8f, Rf(0.9f, 1.4f), 0.18f));
        AddLight(root, "FireLight", p + Vector3.up * 0.6f, LightType.Point, FireColor, 3.5f, 10f, MapLight.Kind.Fire, null, 0f, null, fx.ToArray());
        Put(Pick("old_tyre", "rusted_wheel_rim_01", "Barrel_02", "old_military_crate"), c.x + Rf(-1f, 1f), c.y + Rf(-1f, 1f), Rf(0f, 360f), 1f, parent, 0.1f, 30f);
    }
}
