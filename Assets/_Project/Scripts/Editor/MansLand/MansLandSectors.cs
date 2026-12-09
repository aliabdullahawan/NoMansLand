using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Dresses the map: buildings, forest + Viking camps, old town, port, trench battlefield, desert oasis, snow pass, coast.
// Layout data (buildings, roads, trenches, craters, ponds, fields, zip plans) comes from MansLandIsland.cs.
public static partial class MansLandBuilder
{
    // ================================================================== helpers
    static readonly Dictionary<int, Transform> SectorGroups = new Dictionary<int, Transform>();
    static readonly string[] SectorGroupNames = { "Sector_1_Forest", "Sector_2_OldTown", "Sector_3_Port", "Sector_4_Trenches", "Sector_5_SnowPass" };

    static Transform SG(int i)
    {
        if (!SectorGroups.TryGetValue(i, out var t) || t == null)
            SectorGroups[i] = t = Group(i >= 0 && i < SectorGroupNames.Length ? SectorGroupNames[i] : "Outskirts");
        return t;
    }

    static Transform Sub(int sector, string name)
    {
        var p = SG(sector);
        var c = p.Find(name);
        return c != null ? c : Group(name, p);
    }

    static int SectorOf(float x, float z)
    {
        for (int i = 0; i < SectorRect.Length; i++) if (SectorRect[i].Contains(new Vector2(x, z))) return i;
        return -1;
    }

    static GameObject Bk(MeshKit k, string name, Transform parent, bool collider = true, ShadowCastingMode sh = ShadowCastingMode.On) =>
        k.Bake(Unique(name), parent, Vector3.zero, Quaternion.identity, MeshDir, collider, sh);

    static Vector3 G(float x, float z) => new Vector3(x, Ground(x, z), z);

    static float LineDist(List<Line> ls, float x, float z)
    {
        float best = 1e9f; var p = new Vector2(x, z);
        foreach (var l in ls)
        {
            var b = l.Bounds(l.HalfWidth + 12f);
            if (!b.Contains(p)) continue;
            float d = l.Dist(p, out _) - l.HalfWidth;
            if (d < best) best = d;
        }
        return best;
    }

    static bool InPond(float x, float z, float pad)
    {
        foreach (var p in Ponds) if ((new Vector2(x, z) - p.C).magnitude < p.R * 1.25f + pad) return true;
        return false;
    }

    static bool KeepFree(float x, float z, float r)
    {
        foreach (var k in Keep)
        {
            float dx = x - k.x, dz = z - k.y, rr = r + k.z;
            if (dx * dx + dz * dz < rr * rr) return false;
        }
        return true;
    }

    static float WF(float x, float z) => Zones(x, z).F;
    static float WT(float x, float z) => Zones(x, z).T;
    static float WP(float x, float z) => Zones(x, z).P;
    static float WS(float x, float z) => Zones(x, z).S;
    static float WD(float x, float z) => Zones(x, z).D;
    static float WN(float x, float z) => Zones(x, z).N;

    static float Slope(float x, float z)
    {
        float h = Ground(x, z), dx = Ground(x + 1f, z) - h, dz = Ground(x, z + 1f) - h;
        return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
    }

    // walking out from the map centre: first point where the ground drops below `level` near the coast (false: mountains)
    static bool CoastAt(float angDeg, float level, out Vector2 p)
    {
        var d = new Vector2(Mathf.Cos(angDeg * Mathf.Deg2Rad), Mathf.Sin(angDeg * Mathf.Deg2Rad));
        for (float r = 40f; r < 330f; r += 0.5f)
        {
            p = d * r;
            if (Mountain(p.x, p.y) > 0.3f || Mathf.Abs(p.x) > 250f || Mathf.Abs(p.y) > 250f) break;
            if (IslandD(p.x, p.y) > 0.78f && Raw(p.x, p.y) < level) return true;
        }
        p = Vector2.zero;
        return false;
    }

    // playable edge of the full map: knee-deep water or the mountain wall
    static Vector2 BoundaryPoint(float angDeg)
    {
        var d = new Vector2(Mathf.Cos(angDeg * Mathf.Deg2Rad), Mathf.Sin(angDeg * Mathf.Deg2Rad));
        Vector2 o = new Vector2(0f, -10f);
        for (float r = 20f; r < 330f; r += 0.5f)
        {
            var p = o + d * r;
            if (Mathf.Abs(p.x) > 246f || Mathf.Abs(p.y) > 246f) return p;
            float h = Raw(p.x, p.y);
            if (h < -0.9f || InHarbour(p.x, p.y)) return p;
            if (Mountain(p.x, p.y) > 0.2f && h > 46f) return p;
        }
        return o + d * 240f;
    }

    static GameObject PutAt(string model, Vector3 pos, Quaternion rot, float scale, Transform parent, bool collide = false)
    {
        var go = Put(model, pos.x, pos.z, 0f, scale, parent);
        if (go == null) return null;
        go.transform.SetPositionAndRotation(pos, rot);
        if (collide)
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        return go;
    }

    static Vector3 Local(Bld b, float lx, float ly, float lz)
    {
        Vector3 p = Quaternion.Euler(0f, b.yaw, 0f) * new Vector3(lx, 0f, lz);
        return new Vector3(b.x + p.x, Ground(b.x, b.z) + ly, b.z + p.z);
    }

    static Vector2 Dir(float yawDeg) => new Vector2(Mathf.Sin(yawDeg * Mathf.Deg2Rad), Mathf.Cos(yawDeg * Mathf.Deg2Rad));

    // ================================================================== buildings
    static void BuildBuildings()
    {
        int idx = 0;
        foreach (var b in Buildings)
        {
            var p = Sub(SectorOf(b.x, b.z), "Buildings");
            switch (b.kind)
            {
                case "house": case "cabin": case "office": case "hq": House(p, b, idx++, b.ruin); break;
                case "ruin": House(p, b, idx++, b.ruin > 0f ? b.ruin : 0.6f); break;
                case "church": Church(p, b); break;
                case "warehouse": Warehouse(p, b); break;
                case "bunker": Bunker(p, b); break;
                case "barn": Barn(p, b); break;
                case "windmill": Windmill(p, b); break;
                case "tower": ScaffoldTower(p, b); break;
                case "tank": FuelTank(p, b); break;
                default: Debug.LogWarning("[MansLand] unknown building kind " + b.kind); break;
            }
        }
        BuildStoreBuildings();
    }

    // ================================================================== forest (north-west)
    static void BuildForest()
    {
        var area = new Rect(-210f, 35f, 225f, 150f);
        bool ForestOk(float x, float z, float r) => WF(x, z) > 0.45f && Mountain(x, z) < 0.6f && Free(x, z, r);

        // Terrain Sample rocks: big overgrown boulders as cover, smaller ones around
        var rocks = Sub(0, "Rocks");
        foreach (var p in Scatter(area, 14, 26f, (x, z) => ForestOk(x, z, 7f)))
        { SP(Pick("R_OverA", "R_OverB", "R_OverB"), p.x, p.y, Rf(0f, 360f), Rf(0.45f, 0.7f), rocks, 0.12f); Reserve(p.x, p.y, 7f); }
        foreach (var p in Scatter(area, 34, 12f, (x, z) => ForestOk(x, z, 4f)))
        { SP(Pick("R_OverC", "R_OverD", "R_A2", "R_C2", "R_D"), p.x, p.y, Rf(0f, 360f), Rf(0.6f, 1f), rocks, 0.1f); Reserve(p.x, p.y, 4.5f); }
        foreach (var p in Scatter(area, 30, 9f, (x, z) => ForestOk(x, z, 2f)))
        { SP(Pick("V_Boulder", "V_BoulderS", "V_BoulderL"), p.x, p.y, Rf(0f, 360f), Rf(0.8f, 1.2f), rocks, 0.1f); Reserve(p.x, p.y, 2.5f); }
        foreach (var p in Scatter(area, 10, 14f, (x, z) => WF(x, z) > 0.4f && Free(x, z, 4f) && Slope(x, z) > 16f))
        { SP("E_Rock", p.x, p.y, Rf(0f, 360f), Rf(0.35f, 0.55f), rocks, 0.2f); Reserve(p.x, p.y, 5f); }

        // dead wood
        var cover = Sub(0, "Cover");
        foreach (var p in Scatter(area, 30, 12f, (x, z) => ForestOk(x, z, 2.5f)))
        { Put("dead_tree_trunk_02", p.x, p.y, Rf(0f, 360f), Rf(1f, 1.35f), cover, 0.15f); Reserve(p.x, p.y, 2.5f); }
        foreach (var p in Scatter(area, 36, 9f, (x, z) => ForestOk(x, z, 1.2f)))
            Put(Pick("tree_stump_01", "tree_stump_02"), p.x, p.y, Rf(0f, 360f), Rf(0.9f, 1.3f), cover, 0.1f);
        foreach (var p in Scatter(area, 18, 10f, (x, z) => ForestOk(x, z, 1.2f)))
            Put("dead_tree_trunk", p.x, p.y, Rf(0f, 360f), Rf(1f, 1.4f), cover, 0.05f);
        foreach (var p in Scatter(area, 50, 6f, (x, z) => ForestOk(x, z, 1f)))
            Put("dry_branches_medium_01", p.x, p.y, Rf(0f, 360f), Rf(1f, 1.6f), cover, 0.05f);

        // Viking hut camps: fire in the middle, torches, log piles, fences, barrels
        int ci = 0;
        foreach (var c in Camps)
        {
            var par = Sub(SectorOf(c.x, c.y), "Camp_" + ci++);
            Campfire(par, c.x, c.y);
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f + 45f + Rf(-15f, 15f)) * Mathf.Deg2Rad;
                float x = c.x + Mathf.Cos(a) * 7.5f, z = c.y + Mathf.Sin(a) * 7.5f;
                if (KeepFree(x, z, 0.5f)) { TorchStick(par, x, z); Reserve(x, z, 0.8f); }
            }
            for (int i = 0; i < 6; i++)
            {
                float a = Rf(0f, 360f) * Mathf.Deg2Rad, r = Rf(5f, 10f);
                float x = c.x + Mathf.Cos(a) * r, z = c.y + Mathf.Sin(a) * r;
                if (!KeepFree(x, z, 1.2f)) continue;
                string k = Pick("V_LogPile", "V_Barrels1", "V_Barrel", "V_Buckets", "V_PlankPile1", "V_Shed1", "V_FishStick", "V_LogPile");
                SP(k, x, z, Rf(0f, 360f), 1f, par, k == "V_FishStick" ? -2.9f : 0f, 0f, false, k != "V_FishStick");
                Reserve(x, z, 1.4f);
            }
            // a fence arc on the open side
            float fa = Rf(0f, 360f);
            for (int i = 0; i < 3; i++)
            {
                float a = (fa + i * 22f) * Mathf.Deg2Rad, r = c.z + 7f;
                float x = c.x + Mathf.Cos(a) * r, z = c.y + Mathf.Sin(a) * r;
                if (!KeepFree(x, z, 1f)) continue;
                SP("V_Fence2D", x, z, (fa + i * 22f) * -1f + 90f - 90f, 1f, par, 0f, 2f, false, true);
            }
        }
        // logging scaffold + menhirs
        if (Camps.Count > 1) { var c = Camps[1]; float x = c.x + 18f, z = c.y + 4f; if (Free(x, z, 3f)) { SP("V_Scaffold", x, z, 20f, 1f, Sub(0, "Props"), 0f, 0f, true, true); Reserve(x, z, 4f); } }
        if (Camps.Count > 2)
        {
            var c = Camps[2];
            for (int i = 0; i < 5; i++)
            {
                float a = (i * 72f + 15f) * Mathf.Deg2Rad, x = c.x + 5f + Mathf.Cos(a) * 24f, z = c.y + Mathf.Sin(a) * 6f - 18f;
                if (Free(x, z, 1.5f)) { SP(i % 2 == 0 ? "V_Menhir1" : "V_Menhir2", x, z, Rf(0f, 360f), Rf(0.9f, 1.2f), Sub(0, "Props"), 0.05f, 4f, false, true); Reserve(x, z, 1.8f); }
            }
        }

        // homesteads: lamp post at the door side, wood pile, fence
        foreach (var hb in StoreBuildings)
        {
            if (!hb.key.StartsWith("House") || hb.group != "Forest") continue;
            var par = Sub(SectorOf(hb.x, hb.z), "Props");
            Vector2 f = Dir(hb.yaw), r = new Vector2(f.y, -f.x);
            Vector2 lp = new Vector2(hb.x, hb.z) + f * 9.5f + r * 4.5f;
            if (KeepFree(lp.x, lp.y, 0.4f)) { WoodLamp(par, lp.x, lp.y, hb.yaw); Reserve(lp.x, lp.y, 0.8f); }
            Vector2 wp = new Vector2(hb.x, hb.z) - r * 10f;
            if (Free(wp.x, wp.y, 1.5f)) { SP("V_LogPile", wp.x, wp.y, hb.yaw, 1.2f, par, 0f, 0f, false, true); Reserve(wp.x, wp.y, 1.6f); }
            Vector2 fp = new Vector2(hb.x, hb.z) - f * 10.5f;
            if (Free(fp.x, fp.y, 2f)) SP("V_Fence2Q", fp.x, fp.y, hb.yaw, 1f, par, 0f, 2f, false, true);
        }
        // hunting tower: torches at its feet
        foreach (var hb in StoreBuildings)
            if (hb.key == "V_Tower" && hb.group == "Forest")
                foreach (float a in new[] { 40f, 220f })
                {
                    Vector2 p = new Vector2(hb.x, hb.z) + Dir(a) * 4.5f;
                    if (KeepFree(p.x, p.y, 0.4f)) TorchStick(Sub(0, "Props"), p.x, p.y);
                }

        // pier + boat on the lake, pier at the town pond
        foreach (var pd in Ponds)
        {
            if (pd.Name == "Oasis") continue;
            var pk = new MeshKit();
            float ang = -Mathf.PI * 0.5f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector2 shore = pd.C + dir * (PondShape(pd, ang) + 2f);
            float len = pd.Name == "Lake" ? 12f : 5f, deck = pd.Level + 0.45f;
            Pier(pk, new Vector3(shore.x, 0f, shore.y), new Vector3(-dir.x, 0f, -dir.y), len, deck);
            var par = Sub(SectorOf(pd.C.x, pd.C.y), "Props");
            Bk(pk, "pier_" + pd.Name, par);
            Vector2 end = shore - dir * (len - 0.6f);
            StoreLantern(par, new Vector3(end.x + 0.9f, deck + 1.4f, end.y));
            Reserve(shore.x, shore.y, 2f);
            if (pd.Name == "Lake")
            {
                var boat = SP("V_Boat1", end.x + 3.2f, end.y + 1f, 75f, 1f, par);
                if (boat != null) boat.transform.position = new Vector3(end.x + 3.2f, pd.Level - 0.35f, end.y + 1f);
            }
        }
    }

    // ================================================================== old town (west)
    static readonly List<(StoreB b, GameObject go)> Placed = new List<(StoreB, GameObject)>();

    static void BuildOldTown()
    {
        var props = Sub(1, "Props");
        var k = new MeshKit();
        Material stone = M("StoneWall"), wood = M("RoughWood");

        // square: Erbeilo well, market sheds, torches
        SP("E_Well", CrossStX - 9f, -2f, 15f, 1.15f, props, 0f, 0f, false, true);
        SP("V_Shed2", CrossStX + 10f, 1.5f, 180f, 1f, props, 0f, 0f, false, true);
        SP("V_Shed1", CrossStX + 15f, -4f, 270f, 1f, props, 0f, 0f, false, true);
        foreach (var (key, dx, dz) in new[] { ("V_Barrels1", 6f, -4f), ("V_Buckets", 12f, -5.5f), ("V_BarrelFish", 7.5f, 2f), ("V_PlankPile3", 16f, 2.5f), ("V_Barrel", -13f, 1f) })
            SP(key, CrossStX + dx, -2f + dz, Rf(0f, 360f), 1f, props, 0f, 0f, false, true);
        foreach (var t in new[] { new Vector2(CrossStX - 6f, -6.5f), new Vector2(CrossStX + 6f, 4.5f), new Vector2(CrossStX - 14f, 4f) })
            if (KeepFree(t.x, t.y, 0.3f)) TorchStick(props, t.x, t.y);

        // graveyard east of the church
        var church = Buildings.Find(b => b.kind == "church");
        float gx0 = church.x + 9f, gx1 = church.x + 19f, gz0 = church.z - 12f, gz1 = church.z + 6f;
        LowWall(k, new Vector3(gx0, 0f, gz0), new Vector3(gx1, 0f, gz0), 0.9f, 0.4f, stone);
        LowWall(k, new Vector3(gx1, 0f, gz0), new Vector3(gx1, 0f, gz1), 0.9f, 0.4f, stone);
        LowWall(k, new Vector3(gx1, 0f, gz1), new Vector3(gx0 + 4f, 0f, gz1), 0.9f, 0.4f, stone);
        LowWall(k, new Vector3(gx0, 0f, gz1), new Vector3(gx0, 0f, gz0), 0.9f, 0.4f, stone);
        for (float x = gx0 + 2f; x < gx1 - 0.8f; x += 2.2f)
            for (float z = gz0 + 1.6f; z < gz1 - 1f; z += 2.4f)
            {
                if (!Chance(0.8f)) continue;
                Vector3 p = G(x, z);
                Quaternion r = Quaternion.Euler(Rf(-7f, 7f), 90f + Rf(-6f, 6f), Rf(-6f, 6f));
                if (Chance(0.3f))
                {
                    k.Box(p + Vector3.up * 0.55f, new Vector3(0.12f, 1.4f, 0.12f), r, stone);
                    k.Box(p + Vector3.up * 0.95f, new Vector3(0.12f, 0.12f, 0.6f), r, stone);
                }
                else k.Box(p + Vector3.up * 0.3f, new Vector3(0.16f, 0.9f + Rf(0f, 0.3f), 0.62f), r, stone);
            }
        Reserve((gx0 + gx1) * 0.5f, (gz0 + gz1) * 0.5f, 9f);
        StoreLantern(props, Local(church, 1.2f, 2.8f, 12.4f));

        // fields: fences with gates, hay bales
        for (int i = 0; i < Fields.Count; i++)
        {
            Rect f = Fields[i];
            var corners = new[] { new Vector2(f.xMin, f.yMin), new Vector2(f.xMax, f.yMin), new Vector2(f.xMax, f.yMax), new Vector2(f.xMin, f.yMax) };
            for (int e = 0; e < 4; e++)
            {
                Vector2 a = corners[e], b = corners[(e + 1) % 4];
                float L = (b - a).magnitude, gate = Chance(0.6f) ? Rf(2f, L - 5f) : -10f;
                Vector2 d = (b - a) / L;
                for (float s = 0f; s < L - 0.1f; s += 2.4f)
                {
                    if (s + 2.4f > gate && s < gate + 3.5f) continue;
                    Vector2 p = a + d * s, q = a + d * Mathf.Min(L, s + 2.4f);
                    if (LineDist(Roads, p.x, p.y) < 0.8f) continue;
                    float y = Ground(p.x, p.y), y2 = Ground((p.x + q.x) * 0.5f, (p.y + q.y) * 0.5f);
                    k.Box(new Vector3(p.x, y + 0.5f, p.y), new Vector3(0.13f, 1.3f, 0.13f), wood);
                    Quaternion r = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
                    Vector3 m = new Vector3((p.x + q.x) * 0.5f, 0f, (p.y + q.y) * 0.5f);
                    k.Box(m + Vector3.up * (y2 + 0.5f), new Vector3(0.05f, 0.11f, (q - p).magnitude), r, wood);
                    k.Box(m + Vector3.up * (y2 + 0.92f), new Vector3(0.05f, 0.11f, (q - p).magnitude), r, wood);
                }
            }
            int bales = Ri(3, 7);
            for (int j = 0; j < bales; j++)
            {
                float x = Rf(f.xMin + 2f, f.xMax - 2f), z = Rf(f.yMin + 2f, f.yMax - 2f);
                if (!KeepFree(x, z, 1f)) continue;
                if (FieldKind[i] == 0) HayBale(k, G(x, z), Rf(0f, 180f), true);
                else { float yaw = Rf(0f, 180f); HayBale(k, G(x, z), yaw, false); if (Chance(0.5f)) HayBale(k, G(x, z) + Vector3.up * 0.8f, yaw + Rf(-10f, 10f), false); }
                Reserve(x, z, 1.2f);
            }
        }
        // hay + fire barrel at the big barn
        foreach (var sb in StoreBuildings)
        {
            if (sb.key != "V_BigStorage") continue;
            for (int j = 0; j < 8; j++)
            {
                float x = sb.x + Rf(-14f, 14f), z = sb.z + Rf(12f, 17f);
                if (!Free(x, z, 1f)) continue;
                HayBale(k, G(x, z), Rf(0f, 180f), Chance(0.5f));
                Reserve(x, z, 1.2f);
            }
            if (Free(sb.x + 14f, sb.z + 12f, 1f)) FireBarrel(props, sb.x + 14f, sb.z + 12f);
        }

        // houses: lantern by the front, garden fence + clutter behind
        foreach (var (b, go) in Placed)
        {
            if (!b.key.StartsWith("House") || b.group != "OldTown" || go == null) continue;
            var bb = WorldBounds(go);
            Vector2 f = Dir(b.yaw), r = new Vector2(f.y, -f.x);
            float halfD = Mathf.Abs(f.x) * bb.extents.x + Mathf.Abs(f.y) * bb.extents.z;
            Vector2 c = new Vector2(bb.center.x, bb.center.z);
            Vector2 lp = c + f * (halfD + 0.35f) + r * Rf(2.5f, 4f) * (Chance(0.5f) ? 1f : -1f);
            StoreLantern(props, new Vector3(lp.x, Ground(lp.x, lp.y) + 2.5f, lp.y));
            Vector2 fp = c - f * (halfD + 2.2f);
            if (KeepFree(fp.x, fp.y, 0.5f) && LineDist(Roads, fp.x, fp.y) > 1.5f)
                SP(Chance(0.5f) ? "V_Fence2Q" : "V_Fence2D", fp.x, fp.y, b.yaw + Rf(-4f, 4f), 1f, Sub(1, "Gardens"), 0f, 2f, false, true);
            for (int j = 0; j < 2; j++)
            {
                Vector2 p = c + r * (Rf(0.7f, 1.1f) * (Chance(0.5f) ? 1f : -1f) * (Mathf.Abs(f.y) * bb.extents.x + Mathf.Abs(f.x) * bb.extents.z + 1.2f)) + f * Rf(-3f, 3f);
                if (!Free(p.x, p.y, 0.8f)) continue;
                SP(Pick("V_Barrel", "V_Barrels1", "V_Buckets", "V_LogPile", "V_PlankPile1", "V_Barrels2"), p.x, p.y, Rf(0f, 360f), 1f, props, 0f, 0f, false, true);
                Reserve(p.x, p.y, 1f);
            }
        }

        // dry-stone walls between the gardens (cover for the street fights)
        foreach (var p in Scatter(new Rect(-190f, -62f, 185f, 100f), 24, 13f, (x, z) => WT(x, z) > 0.5f && Free(x, z, 3.5f)))
        {
            Quaternion r = Quaternion.Euler(0f, Pick(0f, 90f) + Rf(-10f, 10f), 0f);
            Vector3 c = new Vector3(p.x, 0f, p.y), d = r * Vector3.forward * Rf(2.5f, 4.5f);
            if (!Free(c.x - d.x, c.z - d.z, 0.5f) || !Free(c.x + d.x, c.z + d.z, 0.5f)) continue;
            LowWall(k, c - d, c + d, Rf(0.95f, 1.2f), 0.45f, stone);
            Reserve(p.x, p.y, 4f);
        }
        Bk(k, "oldtown_kit", props);

        // street clutter: carts' loads, crates, barrels
        foreach (var p in Scatter(new Rect(-190f, -62f, 185f, 100f), 70, 5f, (x, z) => WT(x, z) > 0.5f && Free(x, z, 1.4f)))
        {
            int kind = Ri(0, 12);
            if (kind < 3) SP(Pick("V_Barrel", "V_Barrels1", "V_Barrels2", "V_BarrelFish"), p.x, p.y, Rf(0f, 360f), 1f, props, 0f, 0f, false, true);
            else if (kind < 6) Put(Pick("wooden_crate_01", "wooden_crate_02", "wooden_military_crate"), p.x, p.y, Rf(0f, 360f), Rf(1f, 1.4f), props);
            else if (kind < 8) SP(Pick("V_PlankPile1", "V_PlankPile3", "V_LogPile"), p.x, p.y, Rf(0f, 360f), 1f, props, 0f, 0f, false, true);
            else if (kind < 9) { Put("wooden_picnic_table", p.x, p.y, Rf(0f, 360f), 1f, props); Reserve(p.x, p.y, 2f); }
            else if (kind < 10) SP("V_Buckets", p.x, p.y, Rf(0f, 360f), 1f, props);
            else if (kind < 11) Put("old_tyre", p.x, p.y, Rf(0f, 360f), 1f, props);
            else Put("dry_branches_medium_01", p.x, p.y, Rf(0f, 360f), Rf(0.9f, 1.3f), props, 0.05f);
            Reserve(p.x, p.y, 1f);
        }
        // a fire barrel on each end of the main street
        foreach (var c in new[] { new Vector2(-186f, MainStZ + 6f), new Vector2(-14f, MainStZ - 6f), new Vector2(CrossStX + 4f, BackStZ + 5f) })
            if (Free(c.x, c.y, 1f)) { FireBarrel(props, c.x, c.y); Reserve(c.x, c.y, 1.5f); }
    }

    // ================================================================== port (east)
    static void BuildPort()
    {
        var g = SG(2);
        Quay(g);
        var kc = new MeshKit();
        QuayCrane(kc, 0f); QuayCrane(kc, 36f);
        Bk(kc, "quay_cranes", g);
        foreach (float z in new[] { 0f, 36f })
            foreach (float dz in new[] { -6f, 6f }) { Reserve(QuayX - 18f, z + dz, 2f); Reserve(QuayX - 2.5f, z + dz, 2f); }
        Barge(g, QuayX + 16f, QuayX + 28f, -18f, 42f);

        var yard = Sub(2, "Containers");
        var ky = new MeshKit(); var kr = new MeshKit();
        Material metal = M("MetalPlate");
        var slots = new List<Vector2>();
        for (float z = -24f; z < 72f; z += 6.6f)
        {
            float x = 66f + Rf(0f, 4f);
            while (x < QuayX - 12f)
            {
                int run = Ri(2, 5);
                for (int r = 0; r < run && x < QuayX - 12f; r++, x += 6.3f) slots.Add(new Vector2(x, z));
                x += Rf(5f, 8f);
            }
        }
        foreach (var slot in slots)
        {
            if (Chance(0.14f)) continue;
            float cx = slot.x, cz = slot.y;
            if (!Free(cx - 2.2f, cz, 1.0f) || !Free(cx + 2.2f, cz, 1.0f) || !Free(cx, cz, 1.2f)) continue;
            int stack = Chance(0.4f) ? 1 : Chance(0.65f) ? 2 : 3;
            bool open = stack == 1 && Chance(0.15f);
            float y = Mathf.Min(Ground(cx - 3f, cz), Ground(cx + 3f, cz)) - 0.05f;
            for (int s = 0; s < stack; s++)
                Container(ky, new Vector3(cx, y + s * 2.59f, cz), 90f + (s > 0 ? Rf(-3f, 3f) : 0f), open && s == 0);
            Reserve(cx, cz, 2.9f);
            if (stack == 1 && !open && Chance(0.4f))
            {
                float side = Chance(0.5f) ? 1f : -1f;
                if (!Free(cx + side * 6f, cz, 1f)) continue;
                Vector3 hi = new Vector3(cx + side * 3f, y + 2.62f, cz), lo = new Vector3(cx + side * 7.8f, Ground(cx + side * 7.8f, cz) - 0.05f, cz);
                Vector3 d = hi - lo;
                kr.Box((lo + hi) * 0.5f, new Vector3(1.4f, 0.12f, d.magnitude), Quaternion.LookRotation(d.normalized), metal);
                Reserve(cx + side * 6f, cz, 1.6f);
            }
        }
        Rect portArea = new Rect(14f, -46f, QuayX - 16f, 118f);
        foreach (var p in Scatter(portArea, 12, 9f, (x, z) => WP(x, z) > 0.6f && Free(x, z, 3.6f)))
        {
            float yaw = Pick(0f, 90f, Rf(-25f, 25f), 90f + Rf(-20f, 20f));
            int stack = Chance(0.6f) ? 1 : 2;
            Vector3 b = G(p.x, p.y) - Vector3.up * 0.05f;
            for (int s = 0; s < stack; s++) Container(ky, b + Vector3.up * (s * 2.59f), yaw + (s > 0 ? Rf(-4f, 4f) : 0f), stack == 1 && Chance(0.3f));
            Reserve(p.x, p.y, 3.6f);
        }
        Bk(ky, "container_yard", yard);
        Bk(kr, "container_ramps", yard);

        var props = Sub(2, "Props");
        foreach (var p in Scatter(portArea, 100, 3.5f, (x, z) => WP(x, z) > 0.55f && Free(x, z, 1f)))
        {
            int kind = Ri(0, 20);
            if (kind < 3) Put(Pick("concrete_road_barrier", "concrete_road_barrier_02"), p.x, p.y, Pick(0f, 90f) + Rf(-15f, 15f), 1f, props);
            else if (kind < 7) Put(Pick("Barrel_01", "Barrel_02", "barrel_03"), p.x, p.y, Rf(0f, 360f), 1f, props);
            else if (kind < 10) Put(Pick("wooden_military_crate", "old_military_crate", "wooden_crate_01", "wooden_crate_02", "plastic_crate_01"), p.x, p.y, Rf(0f, 360f), Rf(1.1f, 1.5f), props);
            else if (kind < 12) Put(Pick("utility_box_01", "utility_box_02"), p.x, p.y, Rf(0f, 360f), 1f, props);
            else if (kind < 13) Put("old_tyre", p.x, p.y, Rf(0f, 360f), 1.1f, props);
            else if (kind < 14) Put("propane_tank", p.x, p.y, Rf(0f, 360f), 1f, props);
            else if (kind < 15) { Put("old_military_compressor", p.x, p.y, Rf(0f, 360f), 1f, props); Reserve(p.x, p.y, 2f); }
            else if (kind < 16) Put("fire_hydrant", p.x, p.y, Rf(0f, 360f), 1f, props);
            else if (kind < 17) Put("rusted_wheel_rim_01", p.x, p.y, Rf(0f, 360f), 1f, props, 0f, 70f);
            else if (kind < 18) { Put("covered_car", p.x, p.y, Pick(0f, 90f) + Rf(-12f, 12f), 1f, props); Reserve(p.x, p.y, 3f); }
            else Put("cardboard_box_01", p.x, p.y, Rf(0f, 360f), 1.2f, props);
            Reserve(p.x, p.y, 0.9f);
        }
        var kp = new MeshKit();
        foreach (var p in Scatter(portArea, 20, 7f, (x, z) => WP(x, z) > 0.6f && Free(x, z, 1.2f)))
        {
            int n = Ri(2, 8);
            float yaw = Rf(0f, 360f), y = Ground(p.x, p.y);
            for (int j = 0; j < n; j++)
                kp.Box(new Vector3(p.x, y + 0.07f + j * 0.15f, p.y), new Vector3(1.2f, 0.14f, 1f), Quaternion.Euler(0f, yaw + Rf(-6f, 6f), 0f), M("RoughWood"));
            Reserve(p.x, p.y, 1f);
        }
        Bk(kp, "pallets", props);

        var lights = Sub(2, "Lights");
        foreach (float z0 in new[] { -24f, 18f, 52f })
        {
            float z = InQuayGap(z0, 2f) ? 10f : z0;                                 // not in the canal mouth
            if (KeepFree(QuayX - 2.5f, z, 0.5f)) Floodlight(lights, QuayX - 2.5f, z, 270f);
        }
        foreach (var f in new[] { new Vector3(66f, 20f, 90f), new Vector3(130f, 30f, 270f), new Vector3(100f, -30f, 0f), new Vector3(80f, 72f, 180f), new Vector3(150f, 62f, 225f) })
            if (Free(f.x, f.y, 0.8f)) { Floodlight(lights, f.x, f.y, f.z); Reserve(f.x, f.y, 1f); }
        foreach (var p in Scatter(portArea, 4, 30f, (x, z) => WP(x, z) > 0.6f && Free(x, z, 1.5f)))
        { FireBarrel(lights, p.x, p.y); Reserve(p.x, p.y, 1.5f); }
        foreach (var b in Buildings)
            if (b.kind == "office" || b.kind == "warehouse")
                Lantern(lights, Local(b, b.w * 0.3f, 2.8f, -b.d * 0.5f - 0.35f));
    }

    // ================================================================== trenches (south)
    static bool WireOk(Vector2 p) => LineDist(Trenches, p.x, p.y) > 1.3f && OnLand(p.x, p.y, 0.8f) && KeepFree(p.x, p.y, 0.4f);

    static void BuildTrenchesSector()
    {
        TrenchDressing(Sub(3, "TrenchWorks"));

        var kw = new MeshKit();
        for (int line = 0; line < 2; line++)
        {
            int f = line == 0 ? -1 : 1;
            for (int row = 0; row < 2; row++)
            {
                float x = TrenchX0 + 4f + Rf(0f, 6f);
                while (x < TrenchX1 - 2f)
                {
                    float len = Rf(6f, 12f), off = (row == 0 ? 9.5f : 15f) + Rf(-1.2f, 1.2f);
                    Vector2 a = new Vector2(x, TrenchZ(line, x) + f * off);
                    float xe = x + len;
                    Vector2 b = new Vector2(xe, TrenchZ(line, xe) + f * (off + Rf(-1.5f, 1.5f)));
                    x = xe + Rf(3f, 8f) * (row == 0 ? 1f : 1.8f);
                    if (!WireOk(a) || !WireOk(b) || !WireOk((a + b) * 0.5f)) continue;
                    BarbedWire(kw, a, b);
                }
            }
        }
        for (float ang = -128f; ang < -52f; ang += 3.5f)
        {
            if (Chance(0.3f)) continue;
            if (!CoastAt(ang, 1.4f, out var a) || !CoastAt(ang + 3.5f, 1.4f, out var b)) continue;
            if ((a - b).sqrMagnitude > 250f || !KeepFree(a.x, a.y, 0.5f) || !KeepFree(b.x, b.y, 0.5f)) continue;
            BarbedWire(kw, a, b);
        }
        var obst = Sub(3, "Obstacles");
        Bk(kw, "barbed_wire", obst, false, ShadowCastingMode.Off);

        var kh = new MeshKit();
        Rect nml = new Rect(TrenchX0 + 4f, -150f, TrenchX1 - TrenchX0 - 8f, 52f);
        foreach (var p in Scatter(nml, 26, 9f, (x, z) => Free(x, z, 1.5f) && LineDist(Trenches, x, z) > 3f))
        { Hedgehog(kh, p.x, p.y, Rf(0f, 120f)); Reserve(p.x, p.y, 1.5f); }
        foreach (var p in Scatter(new Rect(-170f, -240f, 340f, 60f), 22, 7f, (x, z) =>
                 { float h = Raw(x, z); return z < -180f && h > 0.2f && h < 1.7f && KeepFree(x, z, 1.5f); }))
        { Hedgehog(kh, p.x, p.y, Rf(0f, 120f)); Reserve(p.x, p.y, 1.5f); }
        Bk(kh, "hedgehogs", obst);

        Rect field = new Rect(-172f, -200f, 300f, 130f);
        var kt = new MeshKit();
        foreach (var p in Scatter(field, 45, 6f, (x, z) => WS(x, z) > 0.55f && Free(x, z, 1f) && LineDist(Trenches, x, z) > 2f))
        { ShatteredTree(kt, p.x, p.y); Reserve(p.x, p.y, 1f); }
        Bk(kt, "shattered_trees", Sub(3, "Nature"));
        foreach (var p in Scatter(field, 14, 14f, (x, z) => WS(x, z) > 0.55f && Free(x, z, 2f)))
        { Put(Pick("dead_tree_trunk", "dead_quiver_trunk", "dead_tree_trunk_02"), p.x, p.y, Rf(0f, 360f), Rf(1f, 1.4f), Sub(3, "Nature"), 0.1f); Reserve(p.x, p.y, 2f); }
        foreach (var p in Scatter(field, 40, 10f, (x, z) => (WS(x, z) + WD(x, z)) > 0.6f && Free(x, z, 2.5f) && LineDist(Trenches, x, z) > 3f))
        { SP(Pick("R_A2", "R_C2", "V_Boulder", "V_BoulderL"), p.x, p.y, Rf(0f, 360f), Rf(0.7f, 1.15f), Sub(3, "Nature"), 0.15f); Reserve(p.x, p.y, 2.5f); }

        // extra cover across the field: sandbag fighting positions facing the other line, and log piles
        var kn = new MeshKit();
        foreach (var p in Scatter(field, 22, 13f, (x, z) => WS(x, z) > 0.55f && Free(x, z, 2.2f) && LineDist(Trenches, x, z) > 4f))
        {
            float face = p.y > -125f ? -90f : 90f;                // degrees: towards the enemy line
            float a0 = face - 65f + Rf(-15f, 15f);
            for (int s = 0; s < 3; s++)
            {
                float aa = (a0 + s * 43f) * Mathf.Deg2Rad, ab = (a0 + (s + 1) * 43f) * Mathf.Deg2Rad;
                const float r = 1.9f;
                SandbagWall(kn, new Vector3(p.x + Mathf.Cos(aa) * r, 0f, p.y + Mathf.Sin(aa) * r),
                                new Vector3(p.x + Mathf.Cos(ab) * r, 0f, p.y + Mathf.Sin(ab) * r), 6);
            }
            Reserve(p.x, p.y, 2.2f);
        }
        Bk(kn, "sandbag_nests", obst);
        foreach (var p in Scatter(field, 10, 18f, (x, z) => WS(x, z) > 0.55f && Free(x, z, 2.5f) && LineDist(Trenches, x, z) > 4f))
        { SP("V_LogPile", p.x, p.y, Rf(0f, 360f), Rf(0.9f, 1.1f), Sub(3, "Obstacles"), 0.05f, 0f, false, true); Reserve(p.x, p.y, 2.5f); }

        var debris = Sub(3, "Debris");
        var ks = new MeshKit();
        foreach (var c in Craters)
        {
            if (Chance(0.35f))
                Put(Pick("old_military_crate", "Barrel_01", "old_tyre", "rusted_wheel_rim_01", "ammo_box", "wooden_crate_02"), c.x + Rf(-1f, 1f), c.y + Rf(-1f, 1f), Rf(0f, 360f), 1f, debris, 0.1f, 35f);
            if (Chance(0.22f))
            {
                float a0 = Rf(0f, 360f);
                for (int s = 0; s < 3; s++)
                {
                    float aa = (a0 + s * 35f) * Mathf.Deg2Rad, ab = (a0 + (s + 1) * 35f) * Mathf.Deg2Rad;
                    float r = c.z * 1.05f;
                    SandbagWall(ks, new Vector3(c.x + Mathf.Cos(aa) * r, 0f, c.y + Mathf.Sin(aa) * r), new Vector3(c.x + Mathf.Cos(ab) * r, 0f, c.y + Mathf.Sin(ab) * r), 3);
                }
            }
        }

        // defenders' HQ compound
        float h0 = Ground(0f, -178f);
        var kq = new MeshKit();
        Material conc = M("Concrete");
        float x0 = -22f, x1 = 22f, z0 = -190f, z1 = -166f, y0 = h0 - 0.6f, Hh = 4f, t = 0.5f;
        HoleWall(kq, new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), y0, Hh, t, conc, 0f, new Vector4(8f - x0, 6f, 0f, Hh));
        HoleWall(kq, new Vector3(x0, 0f, z0), new Vector3(x1, 0f, z0), y0, Hh, t, conc, 0f, new Vector4(4.5f - x0, 6f, 0f, Hh));
        HoleWall(kq, new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), y0, Hh, t, conc, 0f, new Vector4(-178f - z0, 5f, 0f, Hh));
        HoleWall(kq, new Vector3(x1, 0f, z0), new Vector3(x1, 0f, z1), y0, Hh, t, conc, 0f, new Vector4(-180f - z0, 5f, 0f, Hh));
        SandbagWall(kq, new Vector3(4f, 0f, -163f), new Vector3(12f, 0f, -162.5f), 5);
        SandbagWall(kq, new Vector3(-0.5f, 0f, -194f), new Vector3(9.5f, 0f, -194.5f), 5);
        Vector3 fp = G(-2f, -180f);
        kq.Cylinder(fp, fp + Vector3.up * 9f, 0.08f, 0.06f, 8, M("MetalPlate"));
        kq.Box(fp + new Vector3(0.9f, 8.2f, 0f), new Vector3(1.8f, 1.1f, 0.03f), M("Cont_Blue"));
        var hq = Sub(3, "HQ");
        foreach (var c in new[] { new Vector3(-17f, -187f, 0f), new Vector3(-17f, -170f, 180f), new Vector3(17f, -169f, 180f), new Vector3(-8f, -187f, 0f) })
            if (KeepFree(c.x, c.y, 2f)) { Tent(kq, G(c.x, c.y), c.z); Reserve(c.x, c.y, 2.5f); }
        Bk(kq, "hq_compound", hq);
        foreach (var c in new[] { new Vector2(-12f, -178f), new Vector2(14f, -174f), new Vector2(-19f, -180f) })
            if (KeepFree(c.x, c.y, 1f)) { Put(Pick("ammo_box", "wooden_military_crate", "old_military_crate"), c.x, c.y, Rf(0f, 360f), 1.2f, hq); Reserve(c.x, c.y, 1f); }
        if (KeepFree(-6f, -178f, 1.5f)) { Campfire(hq, -6f, -178f); Reserve(-6f, -178f, 2f); }
        foreach (var c in new[] { new Vector2(19f, -188f), new Vector2(-19f, -168f) }) Floodlight(hq, c.x, c.y, c.x > 0 ? 315f : 135f);

        var tl = Sub(3, "TrenchLights");
        foreach (var tr in Trenches)
        {
            if (!tr.Main) continue;
            Vector2 tm = tr.At(tr.Length * 0.5f, out Vector2 tgm);
            int frontSide = Mathf.Sign(tgm.x) == Mathf.Sign(tr.Front) ? 1 : -1;
            for (float s = 14f; s < tr.Length - 8f; s += 26f)
            {
                Vector2 c = tr.At(s, out Vector2 tg);
                Vector2 n = new Vector2(-tg.y, tg.x);
                float floor = tr.SurfAt(s) - tr.Depth * tr.Taper(s);
                Vector2 w = c - n * frontSide * (tr.HalfWidth - 0.18f);
                if (!InOtherTrench(tr, w, 0.3f)) Lantern(tl, new Vector3(w.x, floor + 1.95f, w.y));
            }
            for (float s = 40f; s < tr.Length - 20f; s += 55f)
            {
                Vector2 c = tr.At(s, out Vector2 tg);
                Vector2 n = new Vector2(-tg.y, tg.x);
                Vector2 w = c - n * frontSide * (tr.HalfWidth - 0.45f);
                FireBarrel(tl, w.x, w.y);
            }
            for (float s = 25f; s < tr.Length - 15f; s += 45f)
            {
                Vector2 c = tr.At(s, out Vector2 tg);
                Vector2 n = new Vector2(-tg.y, tg.x) * frontSide;
                Vector2 m = c + n * (tr.HalfWidth + 1.6f);
                if (InOtherTrench(tr, m, 1.5f)) continue;
                Vector2 side = tg * 1.6f;
                SandbagWall(ks, new Vector3(m.x - side.x, 0f, m.y - side.y), new Vector3(m.x + side.x, 0f, m.y + side.y), 5);
                SandbagWall(ks, new Vector3(m.x - side.x, 0f, m.y - side.y), new Vector3(m.x - side.x - n.x * 1.4f, 0f, m.y - side.y - n.y * 1.4f), 4);
                SandbagWall(ks, new Vector3(m.x + side.x, 0f, m.y + side.y), new Vector3(m.x + side.x - n.x * 1.4f, 0f, m.y + side.y - n.y * 1.4f), 4);
                Put("ammo_box", c.x, c.y, Rf(0f, 360f), 1f, debris);
            }
        }
        Bk(ks, "sandbag_positions", obst);

        foreach (var c in new[] { new Vector2(-15f, -126f), new Vector2(50f, -130f) })
            if (Free(c.x, c.y, 3f)) { BurningWreck(debris, c.x, c.y, Rf(0f, 360f)); Reserve(c.x, c.y, 3.5f); }

        BuildWW1Battlefield();
    }

    // ================================================================== desert + oasis village (south-east)
    static void BuildDesert()
    {
        var vill = Sub(SectorOf(OasisC.x, OasisC.y), "OasisVillage");
        SP("E_WellStone", OasisC.x - 14f, OasisC.y + 2f, 30f, 1f, vill, 0f, 0f, false, true);
        Campfire(vill, OasisC.x + 2f, OasisC.y - 16f);
        Reserve(OasisC.x + 2f, OasisC.y - 16f, 2.5f);
        for (int i = 0; i < 7; i++)
        {
            float a = (i * 51f + 20f) * Mathf.Deg2Rad;
            float x = OasisC.x + Mathf.Cos(a) * 15.5f, z = OasisC.y + Mathf.Sin(a) * 15.5f;
            if (KeepFree(x, z, 0.4f) && !InPond(x, z, 0f)) { TorchStick(vill, x, z); Reserve(x, z, 0.8f); }
        }
        // street lamps around the square (also addable to a saved map: Mans Land/Add Village Street Lights)
        var lamps = new GameObject("VillageLamps").transform; lamps.SetParent(vill, false);
        foreach (var s in VillageLampSpots())
            if (Free(s.x, s.y, 1f)) { StreetLamp(lamps, s.x, s.y, s.z); Reserve(s.x, s.y, 1f); }
        foreach (var p in Scatter(new Rect(OasisC.x - 36f, OasisC.y - 36f, 72f, 72f), 22, 4f, (x, z) =>
                 { float d = Vector2.Distance(new Vector2(x, z), OasisC); return d > 12f && d < 34f && Free(x, z, 1.2f); }))
        {
            string k = Pick("V_Barrels1", "V_Barrel", "V_Buckets", "V_Shed1", "V_Shed2", "V_FishStick", "V_PlankPile1", "V_Fence2D", "V_Fence2", "V_SkullStick");
            float sink = k == "V_FishStick" ? -2.9f : k == "V_SkullStick" ? -1.6f : 0f;
            var go = SP(k, p.x, p.y, Rf(0f, 360f), 1f, vill, sink, 0f, false, k != "V_FishStick" && k != "V_SkullStick");
            if (go != null) AgeVariant(go, 4);
            Reserve(p.x, p.y, 1.6f);
        }
        if (Free(OasisC.x - 3f, OasisC.y + 9.5f, 1f)) SP("V_Boat1", OasisC.x - 3f, OasisC.y + 9.5f, 20f, 0.8f, vill, 0.3f, 4f);

        // menhir ring on the ridge (the zip starts in its middle)
        foreach (var hl in Hills)
        {
            if (hl.x < 150f) continue;
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f, x = hl.x + Mathf.Cos(a) * 9f, z = hl.y + Mathf.Sin(a) * 9f;
                if (KeepFree(x, z, 0.8f)) { SP(i % 2 == 0 ? "V_Menhir1" : "V_Menhir2", x, z, Rf(0f, 360f), Rf(0.9f, 1.3f), vill, 0.05f, 5f, false, true); Reserve(x, z, 1.2f); }
            }
        }

        var nat = Sub(3, "Desert");
        Rect desert = new Rect(-40f, -245f, 290f, 200f);
        foreach (var p in Scatter(desert, 40, 11f, (x, z) => WD(x, z) > 0.55f && Free(x, z, 1.5f)))
        { Put(Pick("quiver_tree_01", "quiver_tree_02", "quiver_tree_01"), p.x, p.y, Rf(0f, 360f), Rf(0.8f, 1.25f), nat, 0.1f); Reserve(p.x, p.y, 1.5f); }
        foreach (var p in Scatter(desert, 30, 12f, (x, z) => WD(x, z) > 0.5f && Free(x, z, 2.5f)))
        { Put(Pick("namaqualand_boulder_02", "namaqualand_boulder_04", "namaqualand_boulder_05", "namaqualand_boulder_03"), p.x, p.y, Rf(0f, 360f), Rf(1.1f, 2f), nat, 0.3f, 8f); Reserve(p.x, p.y, 2.5f); }
        foreach (var p in Scatter(desert, 10, 18f, (x, z) => WD(x, z) > 0.6f && Free(x, z, 4f)))
        { SP(Pick("R_OverC", "R_OverD", "R_D"), p.x, p.y, Rf(0f, 360f), Rf(0.6f, 0.9f), nat, 0.2f); Reserve(p.x, p.y, 5f); }
        foreach (var p in Scatter(desert, 14, 14f, (x, z) => WD(x, z) > 0.55f && Free(x, z, 2f)))
        { Put(Pick("dead_quiver_trunk", "dead_tree_trunk"), p.x, p.y, Rf(0f, 360f), Rf(1f, 1.3f), nat, 0.1f); Reserve(p.x, p.y, 2f); }
    }

    // ================================================================== snow pass outpost (north-east)
    static void BuildSnowPass()
    {
        const float ox = 96f, oz = 124f, hx = 34f, hz = 24f;
        var g = Sub(4, "Outpost");
        // palisade: Viking wall panels around the outpost, a gate to the south
        float panel = 4.2f;
        void Side(Vector2 a, Vector2 b, bool gate)
        {
            Vector2 d = b - a; float L = d.magnitude; d /= L;
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg - 90f;     // panel's local x along the side
            int n = Mathf.FloorToInt(L / panel);
            for (int i = 0; i < n; i++)
            {
                float s = (i + 0.5f) * L / n;
                Vector2 p = a + d * s;
                if (gate && Mathf.Abs(s - L * 0.5f) < 5f) continue;
                if (!KeepFree(p.x, p.y, 0.2f) && Keep.Exists(k => (new Vector2(k.x, k.y) - p).magnitude < k.z * 0.6f)) continue;
                SP("V_WallPanel", p.x, p.y, yaw, 1f, g, 0.3f, 0f, false, true);
            }
            if (gate)
            {
                Vector2 m = a + d * (L * 0.5f);
                SP("V_Gate", m.x, m.y, yaw + 90f, 1f, g, -3.6f, 0f, false, true);
                foreach (float o in new[] { -5.2f, 5.2f }) { Vector2 t = m + d * o + new Vector2(d.y, -d.x) * 1.5f; TorchStick(g, t.x, t.y); }
            }
        }
        Vector2 sw = new Vector2(ox - hx, oz - hz), se = new Vector2(ox + hx, oz - hz), ne = new Vector2(ox + hx, oz + hz), nw = new Vector2(ox - hx, oz + hz);
        Side(sw, se, true); Side(se, ne, false); Side(ne, nw, false); Side(nw, sw, false);
        foreach (var c in new[] { se, nw }) SP("V_WallCorner", c.x, c.y, 0f, 0.8f, g, 0.4f, 0f, false, true);

        Campfire(g, ox + 4f, oz - 4f);
        foreach (var p in Scatter(new Rect(ox - hx + 3f, oz - hz + 3f, hx * 2f - 6f, hz * 2f - 6f), 16, 4f, (x, z) => KeepFree(x, z, 1.2f)))
        {
            string k = Pick("V_LogPile", "V_Barrels1", "V_Barrel", "V_PlankPile1", "V_PlankPile3", "V_Shed1", "V_WallLogs");
            SP(k, p.x, p.y, Rf(0f, 360f), 1f, g, 0f, 0f, false, true);
            Reserve(p.x, p.y, 1.4f);
        }
        for (int i = 0; i < 6; i++)
        {
            float x = ox + Rf(-hx + 4f, hx - 4f), z = oz + Rf(-hz + 4f, hz - 4f);
            if (KeepFree(x, z, 0.5f)) { TorchStick(g, x, z); Reserve(x, z, 0.8f); }
        }
        if (Free(ox - hx + 7f, oz + hz - 8f, 3f)) SP("V_Scaffold", ox - hx + 7f, oz + hz - 8f, 90f, 1f, g, 0f, 0f, true, true);

        // boulders and big rocks on the snowy slopes, a few huts' torches
        var nat = Sub(4, "Nature");
        var area = new Rect(10f, 78f, 175f, 90f);
        foreach (var p in Scatter(area, 26, 11f, (x, z) => WN(x, z) > 0.5f && Free(x, z, 2.5f)))
        { SP(Pick("V_Boulder", "V_BoulderL", "R_A2", "R_C2", "R_OverC"), p.x, p.y, Rf(0f, 360f), Rf(0.7f, 1.2f), nat, 0.15f); Reserve(p.x, p.y, 3f); }
        foreach (var p in Scatter(area, 8, 20f, (x, z) => WN(x, z) > 0.4f && Free(x, z, 5f) && Slope(x, z) > 14f))
        { SP("E_Rock", p.x, p.y, Rf(0f, 360f), Rf(0.4f, 0.6f), nat, 0.25f); Reserve(p.x, p.y, 6f); }
        foreach (var sb in StoreBuildings)
        {
            if (sb.group != "SnowPass" || sb.key == "V_Tower" || sb.key == "V_Crane") continue;
            Vector2 p = new Vector2(sb.x, sb.z) + Dir(sb.yaw + 90f) * 7.5f;
            if (KeepFree(p.x, p.y, 0.4f)) { TorchStick(Sub(4, "Lights"), p.x, p.y); Reserve(p.x, p.y, 0.8f); }
        }
    }

    // ================================================================== coast
    static void BuildCoast()
    {
        var coast = Group("Coast");
        if (CoastAt(-100f, -0.9f, out var sp))
        {
            Vector2 rad = sp.normalized;
            PutAt("dutch_ship_medium", new Vector3(sp.x, -1.4f, sp.y),
                  Quaternion.LookRotation(new Vector3(rad.x, 0f, rad.y)) * Quaternion.Euler(3f, 0f, 21f), 1f, coast, true);
            Reserve(sp.x, sp.y, 14f);
        }
        if (CoastAt(-128f, 0.6f, out var vb)) { SP("V_Boat2", vb.x, vb.y, Rf(0f, 360f), 1f, coast, 0.4f, 6f, false, true); Reserve(vb.x, vb.y, 6f); }
        PutAt("ship_pinnace", new Vector3(150f, -1.3f, -262f), Quaternion.Euler(0f, 38f, 0f), 1f, coast);

        for (float ang = 0f; ang < 360f; ang += 2.2f)
        {
            float a = ang + Rf(-0.8f, 0.8f);
            if (!CoastAt(a, 1.0f, out var p)) continue;
            if (p.x > 150f && p.y > -45f && p.y < 75f) continue;             // port waterfront = quay
            Vector2 dir = p.normalized;
            Quaternion face = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
            float cliff = Sm(0.3f, 0.6f, -p.x / 212f) * Sm(-75f, -35f, p.y);
            bool beach = p.y < -150f && cliff < 0.2f;
            if (cliff > 0.35f)
            {
                if (CoastAt(a, 3f, out var c0))
                {
                    Vector2 c = c0 - dir * Rf(0f, 2f);
                    if (KeepFree(c.x, c.y, 2f))
                    {
                        if (Chance(0.5f)) SP("E_Cliff", c.x, c.y, face.eulerAngles.y + Rf(-25f, 25f), Rf(1.4f, 2f), coast, 0.6f, 0f, false, true);
                        else Put(Pick("namaqualand_cliff_01", "rock_face_01", "rock_face_02"), c.x, c.y, face.eulerAngles.y + Rf(-25f, 25f), Rf(1.6f, 2.6f), coast, 1.2f);
                        Reserve(c.x, c.y, 3f);
                    }
                }
                if (CoastAt(a, -0.6f, out var w0) && Chance(0.6f))
                {
                    Vector2 w = w0 + dir * Rf(1f, 5f);
                    SP(Pick("V_BoulderL", "R_OverC", "R_A2"), w.x, w.y, Rf(0f, 360f), Rf(1f, 1.6f), coast, 0.3f, 12f);
                }
            }
            else if (!beach)
            {
                if (Chance(0.5f) && CoastAt(a, 0.4f, out var c) && KeepFree(c.x, c.y, 1.5f))
                    SP(Pick("V_Boulder", "V_BoulderS", "R_C2", "R_A2", "V_BoulderL"), c.x, c.y, Rf(0f, 360f), Rf(0.8f, 1.4f), coast, 0.2f, 10f);
            }
            else if (Chance(0.14f) && CoastAt(a, 0.7f, out var c) && KeepFree(c.x, c.y, 1.5f))
                Put(Pick("dead_tree_trunk", "dead_tree_trunk_02"), c.x, c.y, Rf(0f, 360f), Rf(0.9f, 1.3f), coast, 0.15f, 8f);
        }
        // west hill above the trenches: rocks
        foreach (var p in Scatter(new Rect(-170f, -150f, 70f, 60f), 12, 8f, (x, z) => Free(x, z, 2f) && Slope(x, z) > 8f))
        { SP(Pick("R_A2", "R_C2", "V_Boulder"), p.x, p.y, Rf(0f, 360f), Rf(0.8f, 1.2f), coast, 0.2f, 8f); Reserve(p.x, p.y, 2.5f); }
    }

    // ================================================================== street lamps: Erbeilo lamp posts in the old town, steel lamps in the port
    static void RoadLamps()
    {
        foreach (var rd in Roads)
        {
            int side = 1;
            for (float s = 6f; s < rd.Length - 4f; s += 17f, side = -side)
            {
                Vector2 c = rd.At(s, out Vector2 tg);
                Vector2 nn = new Vector2(-tg.y, tg.x) * side;
                Vector2 p = c + nn * (rd.HalfWidth + 1.3f);
                var zn = Zones(p.x, p.y);
                if (zn.T < 0.45f && zn.P < 0.45f) continue;
                if (!OnLand(p.x, p.y, 1f) || !KeepFree(p.x, p.y, 0.6f) || InPond(p.x, p.y, 0.5f)) continue;
                float yaw = Mathf.Atan2(-nn.x, -nn.y) * Mathf.Rad2Deg;
                var par = Sub(SectorOf(p.x, p.y), "Lights");
                if (zn.T >= zn.P) WoodLamp(par, p.x, p.y, yaw); else StreetLamp(par, p.x, p.y, yaw);
                Reserve(p.x, p.y, 0.8f);
            }
        }
    }
}
