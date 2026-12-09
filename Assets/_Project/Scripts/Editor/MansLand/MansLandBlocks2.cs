using System.Collections.Generic;
using UnityEngine;

// More procedural pieces for the island: towers, windmill, barn, fuel tanks, quay, cranes, barge,
// trench revetments, barbed wire, tank traps, shattered trees, hay bales, tents, log piles.
public static partial class MansLandBuilder
{
    // Scaffold tower with ramps winding up the outside (3.5 flights) to a railed platform at height H.
    static void ScaffoldTower(Transform parent, Bld b)
    {
        var k = new MeshKit();
        Material wood = M("RoughWood"), plank = M("WoodPlanks"), metal = M("RustyMetal");
        float H = b.floors, c = 2.5f, a = c + 0.65f, rw = 1.3f, rise = H / 3.5f;
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                k.Box(new Vector3(sx * (c - 0.12f), H * 0.5f - 0.3f, sz * (c - 0.12f)), new Vector3(0.24f, H + 0.6f, 0.24f), wood);
        for (float y = 2f; y < H - 0.5f; y += 2.6f)                                   // braces
        {
            k.Box(new Vector3(0f, y, -c + 0.12f), new Vector3(2f * c, 0.12f, 0.1f), wood);
            k.Box(new Vector3(0f, y, c - 0.12f), new Vector3(2f * c, 0.12f, 0.1f), wood);
            k.Box(new Vector3(-c + 0.12f, y, 0f), new Vector3(0.1f, 0.12f, 2f * c), wood);
            k.Box(new Vector3(c - 0.12f, y, 0f), new Vector3(0.1f, 0.12f, 2f * c), wood);
        }
        k.Box(new Vector3(0f, H - 0.1f, 0f), new Vector3(2f * c, 0.2f, 2f * c), plank);  // platform
        // platform rails (west side half open for the ramp)
        k.Box(new Vector3(0f, H + 0.55f, c - 0.05f), new Vector3(2f * c, 0.08f, 0.08f), wood);
        k.Box(new Vector3(0f, H + 0.55f, -c + 0.05f), new Vector3(2f * c, 0.08f, 0.08f), wood);
        k.Box(new Vector3(c - 0.05f, H + 0.55f, 0f), new Vector3(0.08f, 0.08f, 2f * c), wood);
        k.Box(new Vector3(-c + 0.05f, H + 0.55f, -c * 0.5f - 0.4f), new Vector3(0.08f, 0.08f, c - 0.8f), wood);
        k.Box(new Vector3(0f, H + 0.25f, c - 0.05f), new Vector3(2f * c, 0.5f, 0.04f), plank);
        k.Box(new Vector3(0f, H + 0.25f, -c + 0.05f), new Vector3(2f * c, 0.5f, 0.04f), plank);
        k.Box(new Vector3(c - 0.05f, H + 0.25f, 0f), new Vector3(0.04f, 0.5f, 2f * c), plank);

        Vector3[] corner = { new Vector3(-a, 0f, -a), new Vector3(a, 0f, -a), new Vector3(a, 0f, a), new Vector3(-a, 0f, a) };
        for (int f = 0; f < 4; f++)
        {
            Vector3 p0 = corner[f], p1 = f < 3 ? corner[f + 1] : new Vector3(-a, 0f, 0f);
            float y0 = f * rise, y1 = f < 3 ? (f + 1) * rise : H;
            Vector3 lo = p0 + Vector3.up * y0, hi = p1 + Vector3.up * y1;
            Vector3 dir = (hi - lo).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, new Vector3(dir.x, 0f, dir.z)).normalized;  // points away from the core
            // extend the flight across the landing so it starts / ends on a flat corner
            k.Box((lo + hi) * 0.5f - Vector3.up * 0.07f, new Vector3(rw, 0.14f, (hi - lo).magnitude), Quaternion.LookRotation(dir), plank);
            k.Box(lo + Vector3.up * -0.07f, new Vector3(rw, 0.14f, rw), plank);                  // landing
            if (y0 > 0.5f) k.Box(lo + Vector3.up * (y0 * -0.5f), new Vector3(0.2f, y0, 0.2f), wood);  // landing post
            Vector3 outer = side * (rw * 0.5f + 0.02f);
            if (Vector3.Dot(outer, new Vector3(p0.x + p1.x, 0f, p0.z + p1.z)) < 0f) outer = -outer;
            k.Box((lo + hi) * 0.5f + outer + Vector3.up * 0.55f, new Vector3(0.06f, 0.06f, (hi - lo).magnitude), Quaternion.LookRotation(dir), wood);
        }
        k.Box(new Vector3(0f, H + 1.75f, 0f), new Vector3(0.2f, 3.5f, 0.2f), metal);        // zip anchor mast
        BakeKit(k, $"tower_{b.x:0}_{b.z:0}", parent, b.x, b.z, b.yaw);
    }

    static void Windmill(Transform parent, Bld b)
    {
        var k = new MeshKit();
        bool ruin = b.ruin > 0f;
        Material stone = M("StoneWall"), wood = M("WoodPlanks"), roof = M("RoofTiles");
        float h = ruin ? 7f : 11f;
        k.Cylinder(new Vector3(0f, -1f, 0f), new Vector3(0f, h, 0f), 3.6f, ruin ? 3.1f : 2.6f, 20, stone);
        k.Box(new Vector3(0f, 1.1f, -3.35f), new Vector3(1.2f, 2.2f, 0.5f), M("RoughWood"));      // door
        if (!ruin)
        {
            k.Cylinder(new Vector3(0f, h, 0f), new Vector3(0f, h + 3.4f, 0f), 3.0f, 0.05f, 20, roof);
            Vector3 hub = new Vector3(0f, h - 0.6f, -3.1f);
            k.Cylinder(hub, hub + new Vector3(0f, 0f, -0.9f), 0.35f, 0.3f, 10, wood);
            for (int i = 0; i < 4; i++)
            {
                Quaternion r = Quaternion.Euler(0f, 0f, i * 90f + 20f);
                Vector3 c = hub + new Vector3(0f, 0f, -0.95f) + r * new Vector3(0f, 4.3f, 0f);
                k.Box(c, new Vector3(0.2f, 8.2f, 0.12f), r, wood);
                k.Box(c + r * new Vector3(0.65f, 0.4f, 0f), new Vector3(1.1f, 6.4f, 0.04f), r, M("Sandbag"));
            }
        }
        else
        {
            for (int i = 0; i < 9; i++)
                k.Box(new Vector3(Rf(-5f, 5f), 0.25f, Rf(-5f, 5f)), new Vector3(Rf(0.5f, 1.6f), Rf(0.3f, 0.8f), Rf(0.5f, 1.3f)),
                      Quaternion.Euler(Rf(-15f, 15f), Rf(0f, 360f), Rf(-15f, 15f)), stone);
            k.Box(new Vector3(4.5f, 0.3f, 2f), new Vector3(0.2f, 0.2f, 8f), Quaternion.Euler(0f, 30f, 4f), wood);   // fallen blade
        }
        BakeKit(k, $"windmill_{b.x:0}_{b.z:0}", parent, b.x, b.z, b.yaw);
    }

    static void Barn(Transform parent, Bld b)
    {
        var k = new MeshKit();
        Material wall = M(b.wall), plank = M("WoodPlanks"), conc = M("Concrete");
        float w = b.w, d = b.d, t = 0.25f, Hh = 5.5f, hx = w * 0.5f, hz = d * 0.5f, f0 = 0.15f;
        k.Box(new Vector3(0f, -0.6f, 0f), new Vector3(w + 0.3f, 1.5f, d + 0.3f), conc);
        HoleWall(k, new Vector3(-hx, 0f, -hz + t * 0.5f), new Vector3(hx, 0f, -hz + t * 0.5f), f0, Hh, t, wall, 0f, Door(hx, 4.5f, 4.2f));
        HoleWall(k, new Vector3(-hx, 0f, hz - t * 0.5f), new Vector3(hx, 0f, hz - t * 0.5f), f0, Hh, t, wall, 0f, Door(hx, 4.5f, 4.2f), Win(hx, 1.4f, 4.6f, 5.4f));
        float sl = d - 2f * t;
        HoleWall(k, new Vector3(-hx + t * 0.5f, 0f, -hz + t), new Vector3(-hx + t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f, Win(sl * 0.25f, 1.2f, 1.4f, 2.4f), Door(sl * 0.6f, 1.4f, 2.4f), Win(sl * 0.85f, 1.2f, 1.4f, 2.4f));
        HoleWall(k, new Vector3(hx - t * 0.5f, 0f, -hz + t), new Vector3(hx - t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f, Win(sl * 0.3f, 1.2f, 1.4f, 2.4f), Win(sl * 0.7f, 1.2f, 1.4f, 2.4f));
        GableRoof(k, w, d, f0 + Hh, 35f, 0.5f, M(b.roof), wall, false);
        // hay loft over the back half + ramp
        float ly = f0 + 3.1f;
        k.Box(new Vector3(0f, ly, hz * 0.5f - 0.1f), new Vector3(w - 2f * t, 0.18f, hz - t - 0.2f), plank);
        Vector3 lo = new Vector3(hx - t - 0.8f, f0, -hz * 0.55f), hi = new Vector3(hx - t - 0.8f, ly + 0.09f, 0.1f);
        k.Box((lo + hi) * 0.5f - Vector3.up * 0.07f, new Vector3(1.3f, 0.14f, (hi - lo).magnitude), Quaternion.LookRotation((hi - lo).normalized), plank);
        for (int i = 0; i < 6; i++)
            HayBale(k, new Vector3(Rf(-hx + 1.5f, hx - 2.5f), i < 3 ? ly + 0.09f : f0, Rf(i < 3 ? 1.5f : -hz + 1.5f, i < 3 ? hz - 1.5f : -1f)), Rf(0f, 180f), i % 2 == 0);
        BakeKit(k, $"barn_{b.x:0}_{b.z:0}", parent, b.x, b.z, b.yaw);
    }

    static void HayBale(MeshKit k, Vector3 p, float yaw, bool round)
    {
        Material hay = M("Hay");
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        if (round) k.Cylinder(p + r * new Vector3(-0.65f, 0.72f, 0f), p + r * new Vector3(0.65f, 0.72f, 0f), 0.72f, 0.72f, 14, hay);
        else k.Box(p + Vector3.up * 0.4f, new Vector3(1.1f, 0.8f, 0.55f), r, hay);
    }

    static void FuelTank(Transform parent, Bld b)
    {
        var k = new MeshKit();
        float r = b.w * 0.5f - 1f, h = 8f;
        k.Cylinder(new Vector3(0f, 0f, 0f), new Vector3(0f, h, 0f), r, r, 28, M("MetalPlate"));
        k.Cylinder(new Vector3(0f, h, 0f), new Vector3(0f, h + 0.8f, 0f), r, r * 0.2f, 28, M("MetalPlate"));
        for (int i = 0; i < 12; i++)                                                          // bund wall
        {
            float a0 = i / 12f * Mathf.PI * 2f, a1 = (i + 1) / 12f * Mathf.PI * 2f, R2 = r + 1.6f;
            Vector3 p0 = new Vector3(Mathf.Cos(a0) * R2, 0f, Mathf.Sin(a0) * R2), p1 = new Vector3(Mathf.Cos(a1) * R2, 0f, Mathf.Sin(a1) * R2);
            if (i == 9) continue;
            k.Box((p0 + p1) * 0.5f + Vector3.up * 0.45f, new Vector3(0.35f, 0.9f, (p1 - p0).magnitude + 0.05f), Quaternion.LookRotation(p1 - p0), M("Concrete"));
        }
        k.Box(new Vector3(r + 0.05f, h * 0.5f, 0f), new Vector3(0.1f, h, 0.5f), M("RustyMetal"));  // ladder strip
        BakeKit(k, $"tank_{b.x:0}_{b.z:0}", parent, b.x, b.z, 0f);
    }

    // Quay wall along x = QuayX, harbour side walls, bollards, fenders, kerb.
    static void Quay(Transform parent)
    {
        var k = new MeshKit();
        Material c = M("Concrete"), dark = M("Cont_Frame");
        float top = 2.45f, bot = -8.5f;
        foreach (var sp in QuaySpans(PortZ0 - 0.8f, PortZ1 + 0.8f))              // the quay wall, open where the port canal comes in
            k.Box(new Vector3(QuayX + 0.4f, (top + bot) * 0.5f, (sp.x + sp.y) * 0.5f), new Vector3(1.6f, top - bot, sp.y - sp.x), c);
        foreach (float z in new[] { PortZ0, PortZ1 })
        {
            float s = z < 0 ? -1f : 1f;
            k.Box(new Vector3((QuayX + HarbourEnd) * 0.5f, (top + bot) * 0.5f, z - s * 0.4f), new Vector3(HarbourEnd - QuayX, top - bot, 1.6f), c);
            for (float x = QuayX + 3f; x < HarbourEnd - 4f; x += 10f) k.Cylinder(new Vector3(x, top, z - s * 0.6f), new Vector3(x, top + 0.6f, z - s * 0.6f), 0.22f, 0.26f, 10, dark);
        }
        for (float z = PortZ0 + 4f; z < PortZ1 - 2f; z += 10f)
        {
            if (!InQuayGap(z, 0.3f)) k.Cylinder(new Vector3(QuayX - 0.5f, top, z), new Vector3(QuayX - 0.5f, top + 0.65f, z), 0.24f, 0.28f, 10, dark);  // bollard
            if (!InQuayGap(z + 5f, 0.8f)) k.Box(new Vector3(QuayX + 1.25f, 0.6f, z + 5f), new Vector3(0.35f, 2.4f, 1.2f), dark);                     // fender
        }
        foreach (var sp in QuaySpans(PortZ0, PortZ1))
            k.Box(new Vector3(QuayX + 0.95f, top + 0.12f, (sp.x + sp.y) * 0.5f), new Vector3(0.3f, 0.25f, sp.y - sp.x), dark);   // kerb
        k.Bake("quay", parent, Vector3.zero, Quaternion.identity, MeshDir);
    }

    static void QuayCrane(MeshKit k, float z)
    {
        Material yel = M("CraneYellow"), grey = M("Cont_Grey"), frame = M("Cont_Frame");
        float x0 = QuayX - 18f, x1 = QuayX - 2.5f, xb = QuayX + 36f, xc = QuayX + 8f, hgt = 26f, y0 = 2.4f;
        foreach (float x in new[] { x0, x1 })
            foreach (float dz in new[] { -6f, 6f })
            {
                k.Box(new Vector3(x, y0 + hgt * 0.5f, z + dz), new Vector3(1.2f, hgt, 1.2f), yel);
                k.Box(new Vector3(x, y0 + 0.5f, z + dz), new Vector3(2.2f, 1f, 3.4f), frame);
            }
        foreach (float dz in new[] { -6f, 6f })
        {
            k.Box(new Vector3((x0 + xb) * 0.5f, y0 + hgt + 0.7f, z + dz), new Vector3(xb - x0 + 10f, 1.4f, 1.2f), yel);   // boom over the water
            k.Box(new Vector3((x0 + x1) * 0.5f, y0 + 9f, z + dz), new Vector3(x1 - x0, 1f, 0.9f), yel);
        }
        foreach (float x in new[] { x0, x1, QuayX + 22f }) k.Box(new Vector3(x, y0 + hgt + 0.7f, z), new Vector3(1.2f, 1.4f, 12f), yel);
        k.Box(new Vector3(x0 - 3f, y0 + hgt + 2.5f, z), new Vector3(7f, 4f, 9f), grey);                                         // machine house
        k.Box(new Vector3(xc, y0 + hgt - 1.5f, z), new Vector3(3f, 2.6f, 3f), grey);                                          // trolley cabin
        k.Box(new Vector3(xc, y0 + 12f, z), new Vector3(2.6f, 0.4f, 6.4f), yel);                                              // spreader
        k.Beam(new Vector3(xc, y0 + hgt - 2.8f, z - 1f), new Vector3(xc, y0 + 12.2f, z - 1f), 0.05f, 0.05f, frame);
        k.Beam(new Vector3(xc, y0 + hgt - 2.8f, z + 1f), new Vector3(xc, y0 + 12.2f, z + 1f), 0.05f, 0.05f, frame);
    }

    static void Barge(Transform parent, float x0, float x1, float z0, float z1)
    {
        var k = new MeshKit();
        Material hull = M("Cont_Red"), deck = M("RustyMetal"), white = M("Plaster");
        float cx = (x0 + x1) * 0.5f, w = x1 - x0, len = z1 - z0, top = 1.6f;
        k.Box(new Vector3(cx, top - 2.6f, (z0 + z1) * 0.5f), new Vector3(w, 5.2f, len), hull);
        k.Box(new Vector3(cx, top - 2.2f, z1 + 3f), new Vector3(w * 0.75f, 4.4f, 6f), Quaternion.identity, hull);    // bow
        k.Box(new Vector3(cx, top + 0.6f, (z0 + z1) * 0.5f), new Vector3(w + 0.1f, 1.2f, len), Quaternion.identity, deck);
        // wheelhouse at the stern
        k.Box(new Vector3(cx, top + 4f, z0 + 4f), new Vector3(w - 2f, 6f, 6f), white);
        k.Box(new Vector3(cx, top + 7.6f, z0 + 4f), new Vector3(w, 1.2f, 7f), white);
        k.Cylinder(new Vector3(cx + 3f, top + 7f, z0 + 2f), new Vector3(cx + 3f, top + 11f, z0 + 2f), 0.6f, 0.6f, 12, M("Cont_Frame"));
        // containers on deck
        for (float z = z0 + 10f; z < z1 - 4f; z += 6.4f)
            for (int row = 0; row < 4; row++)
            {
                float x = x0 + 1.6f + row * 2.55f;
                int stack = Ri(1, 4);
                for (int s = 0; s < stack; s++) Container(k, new Vector3(x, top + 1.2f + s * 2.59f, z), 0f);
            }
        k.Bake("barge", parent, Vector3.zero, Quaternion.identity, MeshDir);
    }

    // Wooden revetments, posts, duckboards and sandbag parapets for every trench.
    static void TrenchDressing(Transform parent)
    {
        int idx = 0;
        foreach (var t in Trenches)
        {
            var k = new MeshKit();
            Material wood = M("RoughWood"), plank = M("WoodPlanks");
            for (float s = 0f; s < t.Length; s += 2f)
            {
                float s1 = Mathf.Min(t.Length, s + 2f), sm = (s + s1) * 0.5f;
                float taper = t.Taper(sm);
                Vector2 c = t.At(sm, out Vector2 tan);
                Vector2 nrm = new Vector2(-tan.y, tan.x);
                float floor = t.SurfAt(sm) - t.Depth * taper;
                Quaternion rot = Quaternion.LookRotation(new Vector3(tan.x, 0f, tan.y));
                float segLen = s1 - s + 0.05f;
                if (taper > 0.55f)
                    k.Box(new Vector3(c.x, floor + 0.06f, c.y), new Vector3(t.HalfWidth * 0.95f, 0.08f, segLen - 0.15f), rot, plank);   // duckboard
                if (taper < 0.4f) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector2 q = c + nrm * side * (t.HalfWidth + 0.06f);
                    if (InOtherTrench(t, q, 0.35f)) continue;
                    float top = Ground(c.x + nrm.x * side * (t.HalfWidth + 0.9f), c.y + nrm.y * side * (t.HalfWidth + 0.9f)) + 0.15f;
                    float hgt = Mathf.Max(0.4f, top - floor);
                    k.Box(new Vector3(q.x, floor + hgt * 0.5f - 0.05f, q.y), new Vector3(0.1f, hgt + 0.1f, segLen), rot, wood);
                    Vector2 pp = c + nrm * side * (t.HalfWidth - 0.02f);
                    k.Box(new Vector3(pp.x, floor + hgt * 0.5f, pp.y), new Vector3(0.14f, hgt + 0.25f, 0.14f), rot, wood);    // post
                }
            }
            if (t.Main)
            {
                // sandbag parapet on the enemy side, with gaps for the over-the-top ramps
                int frontSide = 0;
                Vector2 probe = t.At(t.Length * 0.5f, out Vector2 tn);
                Vector2 nn = new Vector2(-tn.y, tn.x);
                frontSide = Mathf.Sign(nn.y) == Mathf.Sign(t.Front) ? 1 : -1;
                for (float s = 1f; s < t.Length - 1f; s += 3f)
                {
                    Vector2 a = t.At(s, out Vector2 ta), b2 = t.At(Mathf.Min(t.Length, s + 3f), out _);
                    Vector2 na = new Vector2(-ta.y, ta.x) * frontSide * (t.HalfWidth + 0.9f);
                    if (InOtherTrench(t, a + na, 1.2f) || InOtherTrench(t, b2 + na, 1.2f)) continue;
                    SandbagWall(k, new Vector3(a.x + na.x, 0f, a.y + na.y), new Vector3(b2.x + na.x, 0f, b2.y + na.y), 3);
                }
            }
            k.Bake($"trench_{idx++:00}", parent, Vector3.zero, Quaternion.identity, MeshDir);
        }
    }

    static bool InOtherTrench(Line self, Vector2 p, float pad)
    {
        foreach (var o in Trenches)
        {
            if (o == self) continue;
            if (o.Dist(p, out float s) < o.HalfWidth + pad && o.Taper(s) > 0.15f) return true;
        }
        return false;
    }

    // WW1 "knife rest" barbed wire: X frames + wires, no collision (visual cover only).
    static void BarbedWire(MeshKit k, Vector2 a, Vector2 b)
    {
        Material m = M("RustyMetal");
        Vector2 dir = b - a; float L = dir.magnitude; if (L < 1f) return; dir /= L;
        Quaternion rot = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
        int n = Mathf.Max(1, Mathf.RoundToInt(L / 3f));
        var tops = new List<Vector3>();
        for (int i = 0; i <= n; i++)
        {
            Vector2 p = Vector2.Lerp(a, b, i / (float)n);
            float y = Ground(p.x, p.y);
            k.Box(new Vector3(p.x, y + 0.55f, p.y), new Vector3(0.05f, 1.4f, 0.05f), rot * Quaternion.Euler(0f, 0f, 35f), m);
            k.Box(new Vector3(p.x, y + 0.55f, p.y), new Vector3(0.05f, 1.4f, 0.05f), rot * Quaternion.Euler(0f, 0f, -35f), m);
            tops.Add(new Vector3(p.x, y, p.y));
        }
        for (int i = 0; i < n; i++)
            foreach (var off in new[] { new Vector3(0f, 1.0f, 0f), new Vector3(0f, 0.55f, 0f), new Vector3(0f, 0.2f, 0f) })
                foreach (float sd in new[] { -0.35f, 0.35f })
                {
                    Vector3 side = Vector3.Cross(Vector3.up, new Vector3(dir.x, 0f, dir.y)) * sd * (1.1f - off.y);
                    k.Beam(tops[i] + off + side, tops[i + 1] + off + side - Vector3.up * 0.05f, 0.012f, 0.012f, m);
                }
    }

    // Czech hedgehog tank trap.
    static void Hedgehog(MeshKit k, float x, float z, float yaw)
    {
        Material m = M("RustyMetal");
        Vector3 c = new Vector3(x, Ground(x, z) + 0.7f, z);
        for (int i = 0; i < 3; i++)
            k.Box(c, new Vector3(0.18f, 2.3f, 0.18f), Quaternion.Euler(0f, yaw + i * 120f, 55f), m);
    }

    static void ShatteredTree(MeshKit k, float x, float z)
    {
        Material m = M("BurntWood");
        float h = Rf(2.5f, 9f), r = Rf(0.18f, 0.32f), y = Ground(x, z) - 0.2f;
        Vector3 top = new Vector3(x + Rf(-0.4f, 0.4f), y + h, z + Rf(-0.4f, 0.4f));
        k.Cylinder(new Vector3(x, y, z), top, r, r * 0.6f, 8, m);
        k.Cylinder(top, top + new Vector3(Rf(-0.3f, 0.3f), Rf(0.4f, 1f), Rf(-0.3f, 0.3f)), r * 0.6f, 0.02f, 6, m);  // splintered tip
        int br = Ri(0, 3);
        for (int i = 0; i < br; i++)
        {
            Vector3 s = Vector3.Lerp(new Vector3(x, y, z), top, Rf(0.4f, 0.85f));
            Vector3 d = new Vector3(Rf(-1f, 1f), Rf(0.3f, 0.9f), Rf(-1f, 1f)).normalized * Rf(0.8f, 2f);
            k.Cylinder(s, s + d, r * 0.35f, 0.02f, 6, m, false);
        }
    }

    static void Tent(MeshKit k, Vector3 p, float yaw)
    {
        Material canvas = M("Canvas"), wood = M("RoughWood");
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        float w = 2.6f, L = 3.4f, h = 1.9f;
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 lo = new Vector3(s * w * 0.5f, 0.02f, 0f), hi = new Vector3(0f, h, 0f);
            Vector3 mid = (lo + hi) * 0.5f;
            Vector3 dir = hi - lo;
            k.Box(p + r * mid, new Vector3(0.04f, dir.magnitude, L), r * Quaternion.Euler(0f, 0f, -s * Mathf.Atan2(w * 0.5f, h) * Mathf.Rad2Deg), canvas);
        }
        k.Box(p + r * new Vector3(0f, h * 0.5f, L * 0.5f + 0.05f), new Vector3(0.06f, h, 0.06f), r, wood);
        k.Box(p + r * new Vector3(0f, h * 0.5f, -L * 0.5f - 0.05f), new Vector3(0.06f, h, 0.06f), r, wood);
    }

    static void LogPile(MeshKit k, Vector3 p, float yaw, int rows = 3)
    {
        Material bark = M("Bark");
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        for (int row = 0; row < rows; row++)
            for (int c = 0; c < rows * 2 - row * 2 + 1; c++)
            {
                float x = (c - (rows * 2 - row * 2) * 0.5f) * 0.46f, y = 0.22f + row * 0.4f;
                Vector3 a = p + r * new Vector3(x, y, -2.6f), b = p + r * new Vector3(x, y, 2.6f);
                a.y = b.y = Ground(p.x, p.z) + y;
                k.Cylinder(a, b, 0.22f, 0.21f, 10, bark);
            }
    }

    static void Pier(MeshKit k, Vector3 shore, Vector3 dir, float len, float deckY)
    {
        Material plank = M("WoodPlanks"), wood = M("RoughWood");
        dir.y = 0f; dir.Normalize();
        Quaternion r = Quaternion.LookRotation(dir);
        Vector3 c = shore + dir * len * 0.5f; c.y = deckY;
        k.Box(c, new Vector3(2.2f, 0.14f, len), r, plank);
        for (float s = 1f; s < len; s += 2.5f)
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 p = shore + dir * s + r * new Vector3(sd * 1.0f, 0f, 0f);
                k.Cylinder(new Vector3(p.x, deckY - 2.5f, p.z), new Vector3(p.x, deckY + 0.25f, p.z), 0.12f, 0.12f, 8, wood);
            }
    }
}
