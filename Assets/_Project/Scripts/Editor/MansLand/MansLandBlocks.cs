using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Reusable procedural building pieces (walls with openings, houses, church, warehouse, bunker, containers, sandbags).
public static partial class MansLandBuilder
{
    // ==================================================================
    // Wall from a to b (kit space, y = 0 at floor), height H above y0, thickness t (centred on the line).
    // holes: (distance from a to centre, width, bottom, top). ruin > 0 breaks the top edge.
    static void HoleWall(MeshKit k, Vector3 a, Vector3 b, float y0, float Hh, float t, Material m,
                         float ruin = 0f, params Vector4[] holes)
    {
        Vector3 dir = b - a; dir.y = 0f;
        float L = dir.magnitude; dir /= L;
        Quaternion rot = Quaternion.LookRotation(dir);
        var list = new List<Vector4>(holes);
        list.Sort((p, q) => p.x.CompareTo(q.x));

        void Seg(float s0, float s1, float lo, float hi)
        {
            if (s1 - s0 < 0.02f || hi - lo < 0.02f) return;
            if (ruin > 0f && hi >= Hh - 0.01f)
            {
                // jagged broken top: pieces of 0.6-1.4 m with random heights
                float s = s0;
                while (s < s1 - 0.01f)
                {
                    float e = Mathf.Min(s1, s + Rf(0.6f, 1.4f));
                    if (!Chance(ruin * 0.25f))
                    {
                        float top = Mathf.Lerp(hi, lo + (hi - lo) * Rf(0.15f, 1f), ruin);
                        Piece(s, e, lo, Mathf.Max(lo + 0.3f, top));
                    }
                    else if (lo < 0.5f) Piece(s, e, lo, lo + Rf(0.2f, 0.6f));
                    s = e;
                }
            }
            else Piece(s0, s1, lo, hi);
        }

        void Piece(float s0, float s1, float lo, float hi)
        {
            Vector3 c = a + dir * ((s0 + s1) * 0.5f) + Vector3.up * (y0 + (lo + hi) * 0.5f);
            k.Box(c, new Vector3(t, hi - lo, s1 - s0), rot, m);
        }

        float cur = 0f;
        foreach (var h in list)
        {
            float h0 = Mathf.Clamp(h.x - h.y * 0.5f, 0f, L), h1 = Mathf.Clamp(h.x + h.y * 0.5f, 0f, L);
            if (h0 > cur) Seg(cur, h0, 0f, Hh);
            if (h.z > 0f) Seg(h0, h1, 0f, h.z);
            if (h.w < Hh) Seg(h0, h1, h.w, Hh);
            cur = Mathf.Max(cur, h1);
        }
        if (cur < L) Seg(cur, L, 0f, Hh);
    }

    static Vector4 Door(float at, float w = 1.3f, float h = 2.25f) => new Vector4(at, w, 0f, h);
    static Vector4 Win(float at, float w = 1.2f, float b = 0.95f, float top = 2.1f) => new Vector4(at, w, b, top);

    static void GableRoof(MeshKit k, float w, float d, float top, float pitch, float ov, Material roof, Material gable, bool ridgeAlongX)
    {
        float span = (ridgeAlongX ? d : w) * 0.5f, len = (ridgeAlongX ? w : d) * 0.5f + ov;
        float tan = Mathf.Tan(pitch * Mathf.Deg2Rad), rise = span * tan;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 eave = ridgeAlongX ? new Vector3(0f, top - ov * tan, side * (span + ov)) : new Vector3(side * (span + ov), top - ov * tan, 0f);
            Vector3 ridge = new Vector3(0f, top + rise, 0f);
            Vector3 dir = ridge - eave;
            Vector3 n = Vector3.Cross(dir, ridgeAlongX ? Vector3.right : Vector3.forward).normalized;
            if (n.y < 0f) n = -n;
            k.Box((eave + ridge) * 0.5f + n * 0.08f, new Vector3(len * 2f, 0.16f, dir.magnitude),
                  Quaternion.LookRotation(dir.normalized, n), roof);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            if (ridgeAlongX)
            {
                float x = side * w * 0.5f;
                k.Tri2(new Vector3(x, top, -span), new Vector3(x, top, span), new Vector3(x, top + rise, 0f), gable);
            }
            else
            {
                float z = side * d * 0.5f;
                k.Tri2(new Vector3(-span, top, z), new Vector3(span, top, z), new Vector3(0f, top + rise, z), gable);
            }
        }
    }

    // mesh assets are saved by name, so every baked kit needs its own
    static readonly HashSet<string> UsedNames = new HashSet<string>();
    static string Unique(string n)
    {
        string u = n; int i = 1;
        while (!UsedNames.Add(u)) u = n + "_" + (i++);
        return u;
    }

    static GameObject BakeKit(MeshKit k, string name, Transform parent, float x, float z, float yaw, float yOff = 0f)
    {
        float y = Ground(x, z) + yOff;
        return k.Bake(Unique(name), parent, new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), MeshDir);
    }

    // A house: 1-2 floors, real doors/windows, ramp stairs, gable or flat roof, optional ruin.
    static void House(Transform parent, Bld b, int idx, float ruin = 0f)
    {
        var k = new MeshKit();
        Material wall = M(b.wall), floorM = M("WoodPlanks"), conc = M("Concrete");
        float w = b.w, d = b.d, t = 0.25f, f0 = 0.25f, fh = 3.0f;
        float hx = w * 0.5f, hz = d * 0.5f;
        int floors = ruin > 0f ? 1 : b.floors;

        k.Box(new Vector3(0f, -0.7f, 0f), new Vector3(w + 0.3f, 1.9f, d + 0.3f), conc); // foundation, top at 0.25
        k.Box(new Vector3(0f, f0 + 0.02f, 0f), new Vector3(w - 2f * t, 0.04f, d - 2f * t), floorM);

        for (int f = 0; f < floors; f++)
        {
            float y0 = f0 + f * fh;
            bool g = f == 0;
            // front (-z): door in the middle on the ground floor
            var front = new List<Vector4>();
            if (g) front.Add(Door(hx)); else front.Add(Win(hx, 1.2f));
            front.Add(Win(w * 0.2f)); front.Add(Win(w * 0.8f));
            HoleWall(k, new Vector3(-hx, 0f, -hz + t * 0.5f), new Vector3(hx, 0f, -hz + t * 0.5f), y0, fh, t, wall, ruin, front.ToArray());
            // back (+z)
            var back = new List<Vector4> { g ? Door(w * 0.72f, 1.1f) : Win(w * 0.72f), Win(w * 0.28f) };
            HoleWall(k, new Vector3(-hx, 0f, hz - t * 0.5f), new Vector3(hx, 0f, hz - t * 0.5f), y0, fh, t, wall, ruin, back.ToArray());
            // sides
            float sl = d - 2f * t;
            var side = d > 8.5f ? new[] { Win(sl * 0.3f), Win(sl * 0.72f) } : new[] { Win(sl * 0.5f) };
            HoleWall(k, new Vector3(-hx + t * 0.5f, 0f, -hz + t), new Vector3(-hx + t * 0.5f, 0f, hz - t), y0, fh, t, wall, ruin, side);
            var side2 = ruin > 0f && Chance(0.5f) ? new[] { Door(sl * 0.5f, 2.2f, 2.4f) } : side;
            HoleWall(k, new Vector3(hx - t * 0.5f, 0f, -hz + t), new Vector3(hx - t * 0.5f, 0f, hz - t), y0, fh, t, wall, ruin, side2);
        }

        float top = f0 + floors * fh;
        if (floors >= 2)
        {
            // upper floor with a stair hole along the +x wall, ramp from the front up to the back
            float rw = 1.15f, rx = hx - t - rw * 0.5f, z0 = -hz + t + 0.15f, run = 4.8f, z1 = z0 + run;
            float slabY = f0 + fh;
            k.Box(new Vector3((-hx + t + (hx - t - rw)) * 0.5f, slabY, 0f), new Vector3((hx - t - rw) - (-hx + t), 0.22f, d - 2f * t), floorM);
            k.Box(new Vector3(rx, slabY, (z1 + hz - t) * 0.5f), new Vector3(rw, 0.22f, (hz - t) - z1), floorM);
            Vector3 lo = new Vector3(rx, f0, z0), hi = new Vector3(rx, slabY + 0.11f, z1);
            Vector3 dir = hi - lo;
            k.Box((lo + hi) * 0.5f - Vector3.up * 0.07f, new Vector3(rw, 0.14f, dir.magnitude), Quaternion.LookRotation(dir.normalized), floorM);
            // little rail at the hole edge
            k.Box(new Vector3(rx - rw * 0.5f - 0.04f, slabY + 0.55f, (z0 + z1) * 0.5f + 0.6f), new Vector3(0.06f, 0.9f, run - 1.2f), floorM);
        }

        if (ruin <= 0f)
        {
            if (b.flat)
            {
                k.Box(new Vector3(0f, top + 0.1f, 0f), new Vector3(w, 0.2f, d), conc);
                HoleWall(k, new Vector3(-hx, 0f, -hz + 0.1f), new Vector3(hx, 0f, -hz + 0.1f), top + 0.2f, 0.5f, 0.2f, wall);
                HoleWall(k, new Vector3(-hx, 0f, hz - 0.1f), new Vector3(hx, 0f, hz - 0.1f), top + 0.2f, 0.5f, 0.2f, wall);
                HoleWall(k, new Vector3(-hx + 0.1f, 0f, -hz + 0.2f), new Vector3(-hx + 0.1f, 0f, hz - 0.2f), top + 0.2f, 0.5f, 0.2f, wall);
                HoleWall(k, new Vector3(hx - 0.1f, 0f, -hz + 0.2f), new Vector3(hx - 0.1f, 0f, hz - 0.2f), top + 0.2f, 0.5f, 0.2f, wall);
            }
            else
            {
                k.Box(new Vector3(0f, top - 0.05f, 0f), new Vector3(w - 2f * t, 0.1f, d - 2f * t), floorM); // ceiling
                GableRoof(k, w, d, top, 32f, 0.45f, M(b.roof), wall, true);
            }
        }
        else
        {
            // rubble piles inside ruins
            for (int i = 0; i < 5; i++)
                k.Box(new Vector3(Rf(-hx + 1f, hx - 1f), f0 + 0.15f, Rf(-hz + 1f, hz - 1f)), new Vector3(Rf(0.4f, 1.4f), Rf(0.2f, 0.6f), Rf(0.4f, 1.2f)),
                      Quaternion.Euler(Rf(-10f, 10f), Rf(0f, 360f), Rf(-10f, 10f)), wall);
        }

        // garden: low stone wall in front with a gate gap (village houses)
        if (b.kind == "house")
        {
            float gz = -hz - 3.2f;
            k.Box(new Vector3((-hx - 1f + -1.1f) * 0.5f, 0.2f, gz), new Vector3(hx + 1f - 1.1f, 1.6f, 0.45f), M("StoneWall"));
            k.Box(new Vector3((hx + 1f + 1.1f) * 0.5f, 0.2f, gz), new Vector3(hx + 1f - 1.1f, 1.6f, 0.45f), M("StoneWall"));
        }

        BakeKit(k, $"{b.kind}_{idx:00}", parent, b.x, b.z, b.yaw);
    }

    static void Church(Transform parent, Bld b)
    {
        var k = new MeshKit();
        Material wall = M("Brick"), conc = M("Concrete"), wood = M("WoodPlanks");
        float w = b.w, d = b.d, t = 0.5f, Hh = 7.5f, hx = w * 0.5f, hz = d * 0.5f, f0 = 0.3f;
        k.Box(new Vector3(0f, -0.7f, 0f), new Vector3(w + 0.4f, 2f, d + 0.4f), conc);
        k.Box(new Vector3(0f, f0 + 0.02f, 0f), new Vector3(w - 2f * t, 0.04f, d - 2f * t), wood);
        HoleWall(k, new Vector3(-hx, 0f, -hz + t * 0.5f), new Vector3(hx, 0f, -hz + t * 0.5f), f0, Hh, t, wall, 0f, Door(hx, 2.4f, 3.6f), Win(hx, 1.6f, 4.6f, 6.4f));
        HoleWall(k, new Vector3(-hx, 0f, hz - t * 0.5f), new Vector3(hx, 0f, hz - t * 0.5f), f0, Hh, t, wall, 0f, Door(hx, 1.4f, 2.6f));
        float sl = d - 2f * t;
        var wins = new[] { Win(sl * 0.2f, 1.2f, 2.6f, 5.6f), Win(sl * 0.5f, 1.2f, 2.6f, 5.6f), Win(sl * 0.8f, 1.2f, 2.6f, 5.6f), Door(sl * 0.65f, 1.3f, 2.4f) };
        HoleWall(k, new Vector3(-hx + t * 0.5f, 0f, -hz + t), new Vector3(-hx + t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f, wins);
        HoleWall(k, new Vector3(hx - t * 0.5f, 0f, -hz + t), new Vector3(hx - t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f,
                 Win(sl * 0.2f, 1.2f, 2.6f, 5.6f), Win(sl * 0.5f, 1.2f, 2.6f, 5.6f), Win(sl * 0.8f, 1.2f, 2.6f, 5.6f));
        GableRoof(k, w, d, f0 + Hh, 38f, 0.5f, M("RoofTiles"), wall, false);
        // pews = low cover rows
        for (float z = -hz + 4f; z < hz - 4f; z += 2f)
        {
            k.Box(new Vector3(-2.6f, f0 + 0.45f, z), new Vector3(3.4f, 0.9f, 0.45f), wood);
            k.Box(new Vector3(2.6f, f0 + 0.45f, z), new Vector3(3.4f, 0.9f, 0.45f), wood);
        }
        // altar
        k.Box(new Vector3(0f, f0 + 0.5f, hz - 2.2f), new Vector3(3f, 1f, 1.2f), conc);
        // bell tower behind the back wall
        float tz = hz + 2f, th = 17f;
        HoleWall(k, new Vector3(-2f, 0f, tz - 2f + 0.25f), new Vector3(2f, 0f, tz - 2f + 0.25f), f0, th, 0.5f, wall, 0f, Door(2f, 1.2f, 2.4f), Win(2f, 1.2f, 13.5f, 15.5f));
        HoleWall(k, new Vector3(-2f, 0f, tz + 2f - 0.25f), new Vector3(2f, 0f, tz + 2f - 0.25f), f0, th, 0.5f, wall, 0f, Win(2f, 1.2f, 13.5f, 15.5f));
        HoleWall(k, new Vector3(-2f + 0.25f, 0f, tz - 1.5f), new Vector3(-2f + 0.25f, 0f, tz + 1.5f), f0, th, 0.5f, wall, 0f, Win(1.5f, 1.2f, 13.5f, 15.5f));
        HoleWall(k, new Vector3(2f - 0.25f, 0f, tz - 1.5f), new Vector3(2f - 0.25f, 0f, tz + 1.5f), f0, th, 0.5f, wall, 0f, Win(1.5f, 1.2f, 13.5f, 15.5f));
        Vector3 apex = new Vector3(0f, f0 + th + 4f, tz);
        Vector3[] c = { new Vector3(-2.3f, f0 + th, tz - 2.3f), new Vector3(2.3f, f0 + th, tz - 2.3f), new Vector3(2.3f, f0 + th, tz + 2.3f), new Vector3(-2.3f, f0 + th, tz + 2.3f) };
        for (int i = 0; i < 4; i++) k.Tri2(c[i], c[(i + 1) % 4], apex, M("RoofTiles"));
        k.Box(new Vector3(0f, f0 + th - 0.1f, tz), new Vector3(4.6f, 0.2f, 4.6f), conc);
        BakeKit(k, "church", parent, b.x, b.z, b.yaw);
    }

    static void Warehouse(Transform parent, Bld b)
    {
        var k = new MeshKit();
        Material wall = M("Factory"), conc = M("Concrete"), metal = M("MetalPlate");
        float w = b.w, d = b.d, t = 0.3f, Hh = 8f, hx = w * 0.5f, hz = d * 0.5f, f0 = 0.15f, cy = 3.4f;
        k.Box(new Vector3(0f, -0.5f, 0f), new Vector3(w + 0.4f, 1.3f, d + 0.4f), conc);
        HoleWall(k, new Vector3(-hx, 0f, -hz + t * 0.5f), new Vector3(hx, 0f, -hz + t * 0.5f), f0, Hh, t, wall, 0f, Door(hx * 0.6f, 5f, 3.1f), Door(hx * 1.5f, 1.2f, 2.2f));
        HoleWall(k, new Vector3(-hx, 0f, hz - t * 0.5f), new Vector3(hx, 0f, hz - t * 0.5f), f0, Hh, t, wall, 0f, Door(hx * 1.3f, 5f, 3.1f), Door(hx * 0.4f, 1.2f, 2.2f));
        HoleWall(k, new Vector3(-hx + t * 0.5f, 0f, -hz + t), new Vector3(-hx + t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f, Door(hz, 4.5f, 3.1f), Win(hz * 0.4f, 3f, 5.2f, 6.6f), Win(hz * 1.6f, 3f, 5.2f, 6.6f));
        HoleWall(k, new Vector3(hx - t * 0.5f, 0f, -hz + t), new Vector3(hx - t * 0.5f, 0f, hz - t), f0, Hh, t, wall, 0f, Door(hz, 4.5f, 3.1f), Win(hz * 0.4f, 3f, 5.2f, 6.6f), Win(hz * 1.6f, 3f, 5.2f, 6.6f));
        k.Box(new Vector3(0f, f0 + Hh + 0.1f, 0f), new Vector3(w + 0.6f, 0.2f, d + 0.6f), metal); // roof
        // catwalks along front and back walls + one along the west wall
        float cw = 2.2f;
        foreach (int s in new[] { -1, 1 })
        {
            float z = s * (hz - t - cw * 0.5f);
            k.Box(new Vector3(0f, f0 + cy, z), new Vector3(w - 2f * t, 0.12f, cw), metal);
            for (float x = -hx + 1f; x < hx - 1f; x += 3f)
                k.Box(new Vector3(x, f0 + cy * 0.5f, z - s * (cw * 0.5f - 0.1f)), new Vector3(0.18f, cy, 0.18f), metal); // supports
            k.Box(new Vector3(-hx * 0.25f, f0 + cy + 0.55f, z - s * cw * 0.5f), new Vector3(w * 0.7f, 0.06f, 0.05f), metal); // rail
        }
        k.Box(new Vector3(-hx + t + cw * 0.5f, f0 + cy, 0f), new Vector3(cw, 0.12f, d - 2f * t - 2f * cw), metal);
        // ramps up to the catwalks (front east, back east)
        foreach (int s in new[] { -1, 1 })
        {
            float z = s * (hz - t - cw - 0.75f);
            Vector3 lo = new Vector3(hx - 3f, f0, z), hi = new Vector3(hx - 3f - 6.8f, f0 + cy + 0.06f, z);
            Vector3 dir = hi - lo;
            k.Box((lo + hi) * 0.5f, new Vector3(1.4f, 0.12f, dir.magnitude), Quaternion.LookRotation(dir.normalized), metal);
        }
        // interior cover: crate stacks
        for (int i = 0; i < 9; i++)
        {
            float x = Rf(-hx + 5f, hx - 8f), z = Rf(-hz + 4.5f, hz - 4.5f);
            float hgt = Pick(1.2f, 1.2f, 2.4f);
            k.Box(new Vector3(x, f0 + hgt * 0.5f, z), new Vector3(Rf(1.4f, 2.6f), hgt, Rf(1.2f, 2f)), Quaternion.Euler(0f, Pick(0f, 90f, Rf(-15f, 15f)), 0f), M("RoughWood"));
        }
        BakeKit(k, "warehouse", parent, b.x, b.z, b.yaw);
    }

    static void Bunker(Transform parent, Bld b)
    {
        var k = new MeshKit();
        Material c = M("Concrete");
        float w = b.w, d = b.d, t = 0.6f, Hh = 2.8f, hx = w * 0.5f, hz = d * 0.5f;
        k.Box(new Vector3(0f, -0.4f, 0f), new Vector3(w + 0.4f, 0.9f, d + 0.4f), c);
        var slits = new[] { Win(w * 0.25f, 2.2f, 1.3f, 1.7f), Win(w * 0.75f, 2.2f, 1.3f, 1.7f) };
        HoleWall(k, new Vector3(-hx, 0f, -hz + t * 0.5f), new Vector3(hx, 0f, -hz + t * 0.5f), 0.05f, Hh, t, c, 0f, Door(hx, 1.4f, 2.2f), slits[0], slits[1]);
        HoleWall(k, new Vector3(-hx, 0f, hz - t * 0.5f), new Vector3(hx, 0f, hz - t * 0.5f), 0.05f, Hh, t, c, 0f, Door(hx, 1.4f, 2.2f), slits[0], slits[1]);
        HoleWall(k, new Vector3(-hx + t * 0.5f, 0f, -hz + t), new Vector3(-hx + t * 0.5f, 0f, hz - t), 0.05f, Hh, t, c, 0f, Win((d - 2f * t) * 0.5f, 2.2f, 1.3f, 1.7f));
        HoleWall(k, new Vector3(hx - t * 0.5f, 0f, -hz + t), new Vector3(hx - t * 0.5f, 0f, hz - t), 0.05f, Hh, t, c, 0f, Win((d - 2f * t) * 0.5f, 2.2f, 1.3f, 1.7f));
        k.Box(new Vector3(0f, Hh + 0.3f, 0f), new Vector3(w + 1.2f, 0.5f, d + 1.2f), c);
        // blast walls in front of the doors
        k.Box(new Vector3(0f, 0.9f, -hz - 2.2f), new Vector3(3.2f, 2f, 0.5f), c);
        k.Box(new Vector3(0f, 0.9f, hz + 2.2f), new Vector3(3.2f, 2f, 0.5f), c);
        BakeKit(k, "bunker", parent, b.x, b.z, b.yaw);
    }

    // Shipping container (6.06 x 2.59 x 2.44), bottom centre at p (kit space).
    static readonly string[] ContMats = { "Cont_Red", "Cont_Blue", "Cont_Green", "Cont_Orange", "Cont_Grey" };

    static void Container(MeshKit k, Vector3 p, float yaw, bool open = false, string mat = null)
    {
        const float L = 6.06f, Hh = 2.59f, W = 2.44f;
        Material body = M(mat ?? Pick(ContMats)), frame = M("Cont_Frame");
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Vector3 X = r * Vector3.right, Z = r * Vector3.forward;
        if (!open) k.Box(p + Vector3.up * Hh * 0.5f, new Vector3(W - 0.06f, Hh - 0.06f, L - 0.06f), r, body);
        else
        {
            k.Box(p + Vector3.up * 0.05f, new Vector3(W, 0.1f, L), r, frame);
            k.Box(p + Vector3.up * (Hh - 0.05f), new Vector3(W, 0.1f, L), r, body);
            k.Box(p + X * (W * 0.5f - 0.04f) + Vector3.up * Hh * 0.5f, new Vector3(0.08f, Hh, L), r, body);
            k.Box(p - X * (W * 0.5f - 0.04f) + Vector3.up * Hh * 0.5f, new Vector3(0.08f, Hh, L), r, body);
            k.Box(p - Z * (L * 0.5f - 0.04f) + Vector3.up * Hh * 0.5f, new Vector3(W, Hh, 0.08f), r, body);
            // swung-open doors
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 hinge = p + Z * (L * 0.5f) + X * (s * W * 0.5f);
                Quaternion dr = Quaternion.Euler(0f, yaw + s * 100f, 0f);
                k.Box(hinge + dr * Vector3.right * (-s * W * 0.25f) + Vector3.up * Hh * 0.5f, new Vector3(W * 0.5f, Hh - 0.1f, 0.05f), dr, body);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
            k.Box(p + X * sx * (W * 0.5f - 0.07f) + Z * sz * (L * 0.5f - 0.07f) + Vector3.up * Hh * 0.5f, new Vector3(0.16f, Hh, 0.16f), r, frame);
        }
        k.Box(p + Vector3.up * (Hh - 0.06f), new Vector3(W, 0.12f, L), r, frame);
    }

    static void SandbagWall(MeshKit k, Vector3 a, Vector3 b, int rows)
    {
        Vector3 dir = b - a; dir.y = 0f;
        float L = dir.magnitude; if (L < 0.3f) return;
        dir /= L;
        Material m = M("Sandbag");
        for (int r = 0; r < rows; r++)
        {
            float off = (r & 1) * 0.3f;
            for (float s = off; s < L - 0.2f; s += 0.6f)
            {
                Vector3 p = a + dir * (s + 0.3f);
                float y = Ground(p.x, p.z) + 0.08f + r * 0.16f;
                k.Box(new Vector3(p.x, y, p.z), new Vector3(0.36f, 0.17f, 0.58f), Quaternion.LookRotation(dir) * Quaternion.Euler(0f, Rf(-4f, 4f), 0f), m);
            }
        }
    }

    static void LowWall(MeshKit k, Vector3 a, Vector3 b, float height, float thick, Material m)
    {
        // follows the ground in short pieces
        Vector3 dir = b - a; dir.y = 0f;
        float L = dir.magnitude; dir /= L;
        for (float s = 0f; s < L; s += 2f)
        {
            float e = Mathf.Min(L, s + 2f);
            Vector3 c = a + dir * ((s + e) * 0.5f);
            float y = Ground(c.x, c.z);
            k.Box(new Vector3(c.x, y + height * 0.5f - 0.4f, c.z), new Vector3(thick, height + 0.8f, e - s + 0.02f), Quaternion.LookRotation(dir), m);
        }
    }
}
