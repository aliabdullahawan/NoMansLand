using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// "Man's Land" master map (512 m terrain, ~400 x 400 m playable):
//   north: snow mountains (StampIT "Tundra 11") with the Snow Pass outpost on the foothills ("Highlands 09")
//   north-west: pine forest with Viking hut camps, homesteads and a lake ("Meadows 12" + "Rolling Hills 06")
//   west: Old Town (Country House streets, market square, church, farms) above the west sea cliffs
//   east: Port (quay, harbour basin, container yard, cranes)
//   south: WW1 trenches across a cratered no man's land ("Craters 01"), desert + oasis village to the south-east
//   ("Tuscany Rolling Hills 05" dunes, "Dunes 11" ripples), sandy beach along the south coast.
// Five sectors (TDM / DM arenas) + the full map.
public static partial class MansLandBuilder
{
    // ================================================================== constants
    const float TerrainSize = 512f, TerrainHeight = 140f, TerrainBase = -20f;
    const int HeightRes = 2049, AlphaRes = 1024, DetailRes = 512;
    public const float QuayX = 165f, PortZ0 = -30f, PortZ1 = 58f, HarbourEnd = 226f;

    // xMin, zMin, width, depth: Forest, Old Town, Port, Trenches, Snow Pass
    public static readonly Rect[] SectorRect =
    {
        new Rect(-188f, 40f, 190f, 98f),
        new Rect(-188f, -62f, 180f, 100f),
        new Rect(8f, -48f, 159f, 122f),
        new Rect(-172f, -200f, 362f, 128f),
        new Rect(12f, 80f, 170f, 80f),
    };

    static readonly string[] AreaNames = { "Forest", "Old Town", "Port", "Trenches", "Snow Pass" };   // SectorRect order

    // x, z, radius, height: zip-line hills and landmarks
    static readonly Vector4[] Hills =
    {
        new Vector4(-152f, 126f, 24f, 14f),   // forest hill (zip down to the lake)
        new Vector4(-140f, -122f, 24f, 9f),   // west hill above the trenches (shelled windmill)
        new Vector4(178f, -74f, 22f, 10f),    // desert ridge (zip into the oasis village)
        new Vector4(-20f, 122f, 18f, 6f),     // forest knoll (hunting tower)
    };

    // ================================================================== layout data
    class Line
    {
        public List<Vector2> P = new List<Vector2>();
        public float[] Cum;           // length along the line at each point
        public float[] Surf;          // smoothed ground height every metre (roads / trenches)
        public float HalfWidth, Depth;
        public bool TaperA, TaperB, Main, Asphalt;
        public int Front;             // trenches: +1 enemy to the north, -1 enemy to the south
        public float Length => Cum[Cum.Length - 1];

        public void Finish()
        {
            Cum = new float[P.Count];
            for (int i = 1; i < P.Count; i++) Cum[i] = Cum[i - 1] + Vector2.Distance(P[i - 1], P[i]);
        }

        public Vector2 At(float s, out Vector2 tangent)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = 1;
            while (i < P.Count - 1 && Cum[i] < s) i++;
            float seg = Cum[i] - Cum[i - 1];
            float t = seg > 0.0001f ? (s - Cum[i - 1]) / seg : 0f;
            tangent = (P[i] - P[i - 1]).normalized;
            return Vector2.Lerp(P[i - 1], P[i], t);
        }

        public float Dist(Vector2 p, out float s)
        {
            float best = float.MaxValue; s = 0f;
            for (int i = 1; i < P.Count; i++)
            {
                Vector2 a = P[i - 1], b = P[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                float d = (a + ab * t - p).sqrMagnitude;
                if (d < best) { best = d; s = Cum[i - 1] + t * ab.magnitude; }
            }
            return Mathf.Sqrt(best);
        }

        public float SurfAt(float s)
        {
            if (Surf == null || Surf.Length == 0) return 0f;
            float f = Mathf.Clamp(s, 0f, Surf.Length - 1.001f);
            int i = (int)f;
            return Mathf.Lerp(Surf[i], Surf[Mathf.Min(i + 1, Surf.Length - 1)], f - i);
        }

        public float Taper(float s, float len = 6f)
        {
            float k = 1f;
            if (TaperA) k = Mathf.Min(k, s / len);
            if (TaperB) k = Mathf.Min(k, (Length - s) / len);
            return Mathf.Clamp01(k);
        }

        public Rect Bounds(float margin)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var p in P) { x0 = Mathf.Min(x0, p.x); z0 = Mathf.Min(z0, p.y); x1 = Mathf.Max(x1, p.x); z1 = Mathf.Max(z1, p.y); }
            return Rect.MinMaxRect(x0 - margin, z0 - margin, x1 + margin, z1 + margin);
        }
    }

    struct Pond { public Vector2 C; public float R, Level, Depth; public string Name; }
    struct Zip { public Vector2 A, B; public float TowerA; public string Name; }

    static readonly List<Line> Roads = new List<Line>();
    static readonly List<Line> Trenches = new List<Line>();
    static readonly List<Vector4> Craters = new List<Vector4>();   // x, z, r, depth
    static readonly List<Pond> Ponds = new List<Pond>();
    static readonly List<Zip> Zips = new List<Zip>();
    static readonly List<Rect> Fields = new List<Rect>();
    static readonly List<float> FieldKind = new List<float>();

    // ================================================================== StampIT heightmaps
    static readonly Dictionary<string, Texture2D> StampCache = new Dictionary<string, Texture2D>();

    // stamp height (centred on 0, -0.5 .. 0.5) of a heightmap laid over the world square (x0, z0, size)
    static float St(string name, float x, float z, float x0, float z0, float size)
    {
        if (!StampCache.TryGetValue(name, out var t) || t == null) StampCache[name] = t = MansLandAssets.Stamp(name);
        if (t == null) return 0f;
        return t.GetPixelBilinear(Mathf.Clamp01((x - x0) / size), Mathf.Clamp01((z - z0) / size)).r - 0.5f;
    }

    // ================================================================== shape
    static float Noise(float x, float z, float f, float o) => Mathf.PerlinNoise(x * f + o, z * f + o) - 0.5f;

    // 0 inland, 1 on the coastline, > 1 at sea. No coast to the north: the mountains close the map.
    static float IslandD(float x, float z)
    {
        float n = Noise(x, z, 0.011f, 20f) * 0.10f + Noise(x, z, 0.035f, 50f) * 0.04f;
        float px = Mathf.Abs(x) / (x < 0f ? 212f : 216f), pz = Mathf.Max(0f, -z) / 214f;
        return Mathf.Pow(px * px * px + pz * pz * pz, 1f / 3f) * (1f - n);
    }

    struct Zone { public float F, T, P, S, D, N; }   // forest, old town, port, south (trenches), desert, snow

    static Zone Zones(float x, float z)
    {
        float wx = x + Noise(x, z, 0.008f, 5f) * 40f, wz = z + Noise(x, z, 0.008f, 9f) * 32f;
        float snow = Sm(60f, 112f, wz) * Sm(-6f, 24f, wx);
        float south = 1f - Sm(-80f, -54f, wz);
        float desert = south * Sm(35f, 95f, wx - (wz + 120f) * 0.6f);
        float forest = Sm(26f, 50f, wz) * (1f - snow);
        float port = Sm(-4f, 20f, wx) * (1f - Sm(56f, 84f, wz)) * (1f - south) * (1f - snow);
        float town = Mathf.Max(0f, 1f - forest - snow - south - port);
        var zn = new Zone { F = forest, T = town, P = port, S = south - desert, D = desert, N = snow };
        float sum = zn.F + zn.T + zn.P + zn.S + zn.D + zn.N;
        if (sum > 1e-4f) { zn.F /= sum; zn.T /= sum; zn.P /= sum; zn.S /= sum; zn.D /= sum; zn.N /= sum; }
        return zn;
    }

    // 0 .. 1: the mountain range to the north
    static float Mountain(float x, float z) => Sm(146f, 205f, z + Noise(x, z, 0.012f, 33f) * 26f);

    static float PortCore(float x, float z) =>
        Sm(18f, 32f, x) * Sm(PortZ0 - 14f, PortZ0, z) * (1f - Sm(PortZ1, PortZ1 + 14f, z));

    static bool InHarbour(float x, float z) => x > QuayX && z > PortZ0 && z < PortZ1;

    // Ground height before roads / buildings / trenches.
    static float Raw(float x, float z)
    {
        float d = IslandD(x, z);
        var w = Zones(x, z);
        float n1 = Noise(x, z, 0.012f, 100f), n2 = Noise(x, z, 0.045f, 300f), n3 = Noise(x, z, 0.12f, 500f);
        float meadow = St("Meadows 12", x, z, -270f, -110f, 300f);
        float forest = 7f + meadow * 13f + St("Rolling Hills 06", x, z, -200f, 20f, 150f) * 4.5f + n3 * 0.5f;
        float town = 4.2f + meadow * 3f + n2 * 0.5f;
        float south = 3.2f + n1 * 3f + n2 * 1.1f + St("Craters 01", x, z, -175f, -185f, 210f) * 2.6f + SouthCover(x, z);
        float desert = 3.4f + St("Tuscany Rolling Hills 05", x, z, -30f, -250f, 270f) * 8f + St("Dunes 11", x, z, 0f, -250f, 110f) * 1.3f + n1 * 1.5f;
        float snow = 20f + St("Highlands 09", x, z, -20f, 40f, 240f) * 18f + n1 * 6f;
        float land = forest * w.F + town * w.T + 2.4f * w.P + south * w.S + desert * w.D + snow * w.N;
        foreach (var hl in Hills)
        {
            float dx = x - hl.x, dz = z - hl.y;
            land += hl.w * Mathf.Exp(-(dx * dx + dz * dz) / (hl.z * hl.z) * 2.5f);
        }
        float m = Mountain(x, z);
        land += m * (18f + (St("Tundra 11", x, z, -300f, 95f, 600f) + 0.5f) * 82f);
        land = Mathf.Lerp(land, 2.4f, PortCore(x, z));

        float inland = Sm(1.0f, 0.87f, d);
        float cliff = Sm(0.3f, 0.6f, -x / 212f) * Sm(-75f, -35f, z);
        float prof = Mathf.Lerp(inland, Sm(1.0f, 0.965f, d), cliff);
        float sea = -1.5f - 12f * Sm(1.0f, 1.3f, d);
        float h = Mathf.Lerp(sea, land, prof);
        if (InHarbour(x, z)) h = -8f;
        return h;
    }

    // Trench sector relief: rolling mounds and low ridges everywhere, so there is cover to move between
    // (walkable slopes, roughly chest to head high), plus small hummocks. Trenches follow the ground over it.
    static float SouthCover(float x, float z)
    {
        float a = Mathf.PerlinNoise(x * 0.032f + 410f, z * 0.032f + 410f);
        float mounds = Sm(0.42f, 0.8f, a) * 4.2f;
        float r = Mathf.Clamp01(1f - Mathf.Abs(Noise(x, z, 0.017f, 720f) * 2f));
        float ridges = r * r * r * 2.6f;
        float bumps = Noise(x, z, 0.11f, 910f) * 1.1f;
        float coast = Sm(0.93f, 0.84f, IslandD(x, z));           // calm down near the beach
        return (mounds + ridges + bumps) * coast;
    }

    static bool OnLand(float x, float z, float minH = 0.9f) => Raw(x, z) > minH && IslandD(x, z) < 0.985f && !InHarbour(x, z);

    // ================================================================== layout plan
    struct Bld
    {
        public string kind;        // house, church, cabin, warehouse, bunker, ruin, hq, office, barn, windmill, tower, tank
        public float x, z, yaw, w, d;
        public int floors;
        public string wall, roof;
        public bool flat;
        public float ruin;
    }

    static readonly List<Bld> Buildings = new List<Bld>();

    // store-asset buildings (Country House, Viking Village ...) placed by key (see MansLandStore.cs)
    struct StoreB { public string key; public float x, z, yaw, scale; public int tint; public string group; public bool face; }
    static readonly List<StoreB> StoreBuildings = new List<StoreB>();

    static void AddB(string kind, float x, float z, float yaw, float w, float d, int floors = 1,
                     string wall = "Plaster", string roof = "RoofTiles", bool flat = false, float ruin = 0f)
    {
        Buildings.Add(new Bld { kind = kind, x = x, z = z, yaw = yaw, w = w, d = d, floors = floors, wall = wall, roof = roof, flat = flat, ruin = ruin });
        float r = 0.5f * Mathf.Sqrt(w * w + d * d);
        Flat.Add(new Vector4(x, z, r + 3f, Raw(x, z)));
        Reserve(x, z, r + 2.5f);
    }

    // face = true: yaw is the direction the front door should face (Country House), else the prefab yaw
    static void AddS(string key, float x, float z, float yaw, float scale = 1f, int tint = 0, string group = "Buildings", bool face = false, bool pad = true)
    {
        StoreBuildings.Add(new StoreB { key = key, x = x, z = z, yaw = yaw, scale = scale, tint = tint, group = group, face = face });
        Vector2 fp = StoreFootprint(key) * scale;
        float r = 0.5f * Mathf.Sqrt(fp.x * fp.x + fp.y * fp.y);
        if (pad) Flat.Add(new Vector4(x, z, r * 0.85f + 2f, Raw(x, z)));
        Reserve(x, z, r * 0.8f + 1.5f);
    }

    static Line AddRoad(float hw, bool asphalt, params float[] xz)
    {
        var l = new Line { HalfWidth = hw, Asphalt = asphalt };
        for (int i = 0; i + 1 < xz.Length; i += 2) l.P.Add(new Vector2(xz[i], xz[i + 1]));
        l.Finish();
        Roads.Add(l);
        return l;
    }

    static Line AddTrench(List<Vector2> pts, float hw, float depth, bool taperA, bool taperB, bool main, int front)
    {
        var l = new Line { HalfWidth = hw, Depth = depth, TaperA = taperA, TaperB = taperB, Main = main, Front = front };
        l.P.AddRange(pts);
        l.Finish();
        Trenches.Add(l);
        return l;
    }

    // line 0 = north line (RED, faces south), line 1 = south line (BLUE, faces north)
    static float TrenchZ(int line, float x) => line == 0 ? -90f + 3f * Mathf.Sin(x / 23f) : -160f + 4f * Mathf.Sin(x / 29f + 1f);
    const float TrenchX0 = -160f, TrenchX1 = 118f;

    // Old Town grid
    const float MainStZ = -12f, BackStZ = 34f, CrossStX = -95f;

    static void PlanLayout()
    {
        Buildings.Clear(); StoreBuildings.Clear(); Roads.Clear(); Trenches.Clear(); Craters.Clear(); Ponds.Clear(); Zips.Clear();
        Fields.Clear(); FieldKind.Clear(); Camps.Clear();

        // ---------------------------------------------------------- water
        Ponds.Add(MakePond("Lake", -95f, 86f, 20f, 1.4f));
        Ponds.Add(MakePond("TownPond", -160f, -30f, 7f, 0.8f));
        Ponds.Add(MakePond("Oasis", 152f, -128f, 9f, 1f));
        PlanCanals();                                                               // port canal + mill stream (adds the mill pond)
        foreach (var p in Ponds) Reserve(p.C.x, p.C.y, p.R * 1.2f);

        // ---------------------------------------------------------- roads
        AddRoad(3.4f, false, -192f, MainStZ, -150f, MainStZ - 1f, -110f, MainStZ, -60f, MainStZ + 1f, -20f, MainStZ, 12f, -9f, 50f, -6f, 100f, -8f, 150f, -6f);   // main street -> port
        AddRoad(2.8f, false, -182f, BackStZ, -140f, BackStZ - 1f, -95f, BackStZ, -50f, BackStZ - 1f, -20f, BackStZ - 3f, 2f, 42f);                          // back street
        AddRoad(3f, false, CrossStX, -24f, CrossStX, 10f, CrossStX + 1f, BackStZ, -90f, 55f, -78f, 62f);                                              // cross street -> lake
        AddRoad(2.8f, false, 2f, 42f, -12f, 70f, -30f, 98f, -50f, 118f, -80f, 132f);                                                                   // forest road
        AddRoad(3f, false, 50f, -6f, 60f, 40f, 58f, 70f, 52f, 92f, 66f, 104f, 92f, 108f);                                                              // port -> snow pass
        AddRoad(3f, false, 100f, -8f, 106f, -40f, 100f, -66f);                                                                                         // port -> trenches rear
        AddRoad(2.6f, false, 106f, -40f, 132f, -70f, 146f, -100f, 150f, -112f);                                                                        // desert track
        AddRoad(2.8f, false, 6f, -200f, 4f, -186f);                                                                                                    // HQ beach track

        // ---------------------------------------------------------- old town (Country House streets)
        int hi = 0;
        float Off(float st, int side) => st + side * 14.5f;
        foreach (float x in new[] { -176f, -156f, -136f, -116f, -70f, -50f, -30f })
            AddS(Pick("House", "House", "HouseGreen"), x + Rf(-1.5f, 1.5f), Off(MainStZ, 1), 180f + Rf(-4f, 4f), Rf(0.96f, 1.04f), hi++ % 4, "OldTown", true);
        foreach (float x in new[] { -172f, -150f, -128f, -64f, -42f })
            AddS(Pick("House", "HouseGreen"), x + Rf(-1.5f, 1.5f), Off(MainStZ, -1), Rf(-4f, 4f), Rf(0.96f, 1.04f), hi++ % 4, "OldTown", true);
        foreach (float x in new[] { -168f, -146f, -122f, -66f, -44f })
            AddS(Pick("House", "House", "HouseGreen"), x + Rf(-1.5f, 1.5f), Off(BackStZ, -1), Rf(-4f, 4f), Rf(0.96f, 1.04f), hi++ % 4, "OldTown", true);
        AddB("church", CrossStX, -40f, 0f, 12f, 24f, 1, "StoneWall");
        Reserve(CrossStX - 9f, -2f, 3f);                                            // well on the square
        Reserve(CrossStX + 10f, -2f, 3f);                                           // market
        AddS("V_BigStorage", -150f, -48f, 90f, 0.8f, 0, "OldTown");                 // the big barn of the farm
        AddS("V_Storage", -122f, -50f, 0f, 1f, 0, "OldTown");
        AddB("windmill", -178f, -48f, 30f, 7f, 7f);
        for (int i = 0; i < 3; i++)                                                 // fields south-east of the farm
        {
            var f = new Rect(-75f + i * 17f, -60f, 14f, 18f);
            Fields.Add(f); FieldKind.Add(i % 2);
        }
        AddB("tower", -24f, -48f, 0f, 5f, 5f, 7);                                  // town watch tower (zip start)

        // ---------------------------------------------------------- forest: Viking camps, homesteads, tower
        PlanCamp("CampWest", -158f, 70f, 3, 8);
        PlanCamp("CampNorth", -44f, 112f, 2, 21);
        PlanCamp("CampCliff", -170f, 108f, 2, 35);
        AddS("HouseGreen", -60f, 66f, 200f, 1f, 3, "Forest", true);                 // homestead by the lake road
        AddS("House", -128f, 128f, 160f, 0.98f, 2, "Forest", true);                 // old farmhouse under the forest hill
        AddS("V_Tower", -20f, 122f, Rf(0f, 90f), 1f, 0, "Forest");                  // hunting tower on the knoll

        // ---------------------------------------------------------- snow pass outpost
        const float ox = 96f, oz = 124f;
        AddS("V_Barracks", ox + 2f, oz + 10f, 180f, 1f, 0, "SnowPass");
        AddS("V_Big1", ox - 20f, oz + 2f, 90f, 1f, 0, "SnowPass");
        AddS("V_Tall", ox + 24f, oz, 270f, 0.9f, 0, "SnowPass");
        AddS("V_Storage", ox - 4f, oz - 8f, 90f, 1f, 0, "SnowPass");
        AddS("V_Tower", ox - 30f, oz - 18f, 0f, 1f, 0, "SnowPass");
        AddS("V_Tower", ox + 32f, oz + 18f, 0f, 1f, 0, "SnowPass");
        AddS("V_Small", 36f, 98f, 120f, 1f, 0, "SnowPass");
        AddS("V_Straw", 160f, 100f, 250f, 1f, 0, "SnowPass");
        AddS("V_Smith", 140f, 140f, 180f, 0.8f, 0, "SnowPass");
        AddS("V_Crane", 58f, 140f, 30f, 1f, 0, "SnowPass", false, false);
        Reserve(ox, oz - 22f, 4f);                                                  // gate
        AddB("tower", 34f, 82f, 0f, 5f, 5f, 6);                                    // zip start over the port road

        // ---------------------------------------------------------- port
        AddB("warehouse", 44f, 46f, 0f, 30f, 20f, 1, "Factory", "MetalPlate");
        AddB("warehouse", 44f, -26f, 0f, 26f, 18f, 1, "Factory", "MetalPlate");
        AddB("office", 138f, 66f, 90f, 8f, 6f, 2, "Concrete", "MetalPlate", true);
        AddB("tower", 86f, 50f, 0f, 5f, 5f, 9);                                    // scaffold tower (zip start)
        AddB("tank", 128f, -42f, 0f, 11f, 11f);
        AddB("tank", 144f, -42f, 0f, 9f, 9f);
        foreach (float z in new[] { 0f, 36f }) Reserve(QuayX - 8f, z, 9f);         // quay cranes
        Reserve(140f, 20f, 6f);

        // ---------------------------------------------------------- trenches + battlefield
        PlanTrenches();
        AddB("hq", 10f, -184f, 0f, 10f, 6f, 1, "Concrete", "Concrete", true);
        Flat.Add(new Vector4(0f, -178f, 26f, Mathf.Max(2.2f, Raw(0f, -178f)))); Reserve(0f, -178f, 24f);
        AddB("tower", 30f, -182f, 0f, 5f, 5f, 8);                                  // HQ watch tower (zip start)
        foreach (var x in new[] { -110f, -40f, 60f }) AddB("bunker", x, TrenchZ(1, x) - 9f, 0f, 10f, 7f, 1, "Concrete", "Concrete", true);
        AddB("ruin", 70f, -118f, 15f, 9f, 8f, 1, "Brick", ruin: 0.75f);
        AddB("ruin", 84f, -132f, -10f, 8f, 7f, 1, "PlasterWarm", ruin: 0.8f);
        AddB("windmill", -140f, -122f, 0f, 7f, 7f, 1, "StoneWall", ruin: 0.7f);   // shelled windmill on the west hill
        AddB("ruin", 20f, -112f, 30f, 7f, 6f, 1, "StoneWall", ruin: 0.85f);
        AddB("ruin", -62f, -128f, -20f, 6f, 6f, 1, "Brick", ruin: 0.9f);

        // ---------------------------------------------------------- desert oasis village
        PlanDesertVillage();

        // ---------------------------------------------------------- zip lines (start = high end)
        Zips.Add(new Zip { Name = "Zip_ForestHill", A = new Vector2(-152f, 126f), B = new Vector2(-114f, 102f) });
        Zips.Add(new Zip { Name = "Zip_SnowPass", A = new Vector2(34f, 82f), B = new Vector2(8f, 40f), TowerA = 6f });
        Zips.Add(new Zip { Name = "Zip_PortTower", A = new Vector2(86f, 50f), B = new Vector2(134f, -4f), TowerA = 9f });
        Zips.Add(new Zip { Name = "Zip_TownTower", A = new Vector2(-24f, -48f), B = new Vector2(10f, -74f), TowerA = 7f });
        Zips.Add(new Zip { Name = "Zip_WestHill", A = new Vector2(-140f, -114f), B = new Vector2(-112f, -70f) });
        Zips.Add(new Zip { Name = "Zip_HQTower", A = new Vector2(30f, -182f), B = new Vector2(74f, -134f), TowerA = 8f });
        Zips.Add(new Zip { Name = "Zip_DesertRidge", A = new Vector2(178f, -74f), B = new Vector2(160f, -104f) });
        foreach (var z in Zips)
            for (float t = 0.1f; t < 0.95f; t += 0.06f)
            {
                var p = Vector2.Lerp(z.A, z.B, t);
                Reserve(p.x, p.y, 2.5f);
            }

        // ---------------------------------------------------------- more shell holes (clear of the ruins, bunkers, HQ, spawns)
        PlanExtraCraters();

        // ---------------------------------------------------------- spawns stay clear
        foreach (var sp in SpawnPoints()) Reserve(sp.x, sp.z, 5f);
    }

    // a ring of Viking huts around a camp fire
    static readonly List<Vector3> Camps = new List<Vector3>();   // x, z, radius

    static void PlanCamp(string name, float cx, float cz, int huts, float seedYaw)
    {
        string[] kinds = { "V_Small", "V_Straw", "V_Storage", "V_BarracksS", "V_Big2" };
        float r = 13f;
        for (int i = 0; i < huts; i++)
        {
            float a = (seedYaw + i * 360f / huts + Rf(-15f, 15f)) * Mathf.Deg2Rad;
            float x = cx + Mathf.Cos(a) * r, z = cz + Mathf.Sin(a) * r;
            float yaw = Mathf.Atan2(cx - x, cz - z) * Mathf.Rad2Deg + 90f;   // long side towards the fire
            AddS(kinds[(i + (int)seedYaw) % kinds.Length], x, z, yaw, Rf(0.92f, 1.05f), 0, "Forest");
        }
        Flat.Add(new Vector4(cx, cz, 8f, Raw(cx, cz)));
        Reserve(cx, cz, 4f);
        Camps.Add(new Vector3(cx, cz, r));
    }

    static readonly Vector2 OasisC = new Vector2(152f, -128f);

    static void PlanDesertVillage()
    {
        string[] kinds = { "V_Straw", "V_Small", "V_Straw", "V_Storage", "V_Straw", "V_BarracksS" };
        float[] ang = { 10f, 62f, 115f, 160f, 215f, 300f };
        for (int i = 0; i < ang.Length; i++)
        {
            float a = ang[i] * Mathf.Deg2Rad, r = i % 2 == 0 ? 24f : 27f;
            float x = OasisC.x + Mathf.Cos(a) * r, z = OasisC.y + Mathf.Sin(a) * r;
            if (x > 192f) continue;
            float yaw = Mathf.Atan2(OasisC.x - x, OasisC.y - z) * Mathf.Rad2Deg + 90f;
            AddS(kinds[i], x, z, yaw, Rf(0.92f, 1.04f), 1, "Desert");
        }
        Reserve(OasisC.x - 14f, OasisC.y + 2f, 3f);   // well
    }

    static Pond MakePond(string name, float x, float z, float r, float depth)
    {
        float lvl = 0f; int n = 0;
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2f;
            lvl += Raw(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r); n++;
        }
        lvl = Mathf.Min(lvl / n, Raw(x, z) + 0.6f) - 0.35f;
        return new Pond { Name = name, C = new Vector2(x, z), R = r, Level = lvl, Depth = depth };
    }

    static float PondShape(Pond p, float ang) => p.R * (1f + 0.18f * Noise(Mathf.Cos(ang) * 30f, Mathf.Sin(ang) * 30f, 0.05f, p.R));

    static void PlanTrenches()
    {
        for (int line = 0; line < 2; line++)
        {
            var pts = new List<Vector2>();
            int i = 0;
            for (float x = TrenchX0; x <= TrenchX1 + 0.1f; x += 9f, i++)
                pts.Add(new Vector2(x, TrenchZ(line, x) + ((i & 1) == 0 ? -3.2f : 3.2f)));
            int front = line == 0 ? -1 : 1;
            AddTrench(pts, 1.1f, 2.0f, true, true, true, front);

            for (int k = 2; k < pts.Count - 1; k++)
            {
                var p = pts[k];
                if (k % 4 == 2) AddTrench(new List<Vector2> { p, p + new Vector2(Rf(-2f, 2f), -front * 8f) }, 1.0f, 2.0f, false, true, false, 0);
                if (k % 6 == 3) AddTrench(new List<Vector2> { p, p + new Vector2(Rf(-2f, 2f), front * 7f) }, 1.0f, 2.0f, false, true, false, 0);
            }
            float[] cx = line == 0 ? new[] { -100f, -20f, 60f } : new[] { -70f, 30f };
            foreach (var x0 in cx)
            {
                var c = new List<Vector2>();
                float z0 = TrenchZ(line, x0), z1 = line == 0 ? -70f : -180f;
                int n = 5;
                for (int j = 0; j <= n; j++)
                {
                    float t = j / (float)n;
                    c.Add(new Vector2(x0 + (j == 0 || j == n ? 0f : Rf(-4f, 4f)), Mathf.Lerp(z0, z1, t)));
                }
                AddTrench(c, 1.0f, 1.8f, false, true, false, 0);
            }
            float[] sx = line == 0 ? new[] { -60f, 40f } : new[] { -20f, 85f };
            foreach (var x0 in sx)
            {
                float z0 = TrenchZ(line, x0);
                var e = new Vector2(x0 - 2f, z0 + front * 16f);
                AddTrench(new List<Vector2> { new Vector2(x0, z0), new Vector2(x0 + 3f, z0 + front * 9f), e }, 1.0f, 1.8f, false, false, false, front);
                AddTrench(new List<Vector2> { e + new Vector2(-4f, front * 0.6f), e + new Vector2(4f, -front * 0.6f) }, 1.0f, 1.8f, true, true, false, front);   // T-head
            }
        }
        PlanNoMansLandTrenches();       // the old front line in the middle + communication trenches between the lines

        foreach (var p in Scatter(new Rect(TrenchX0 + 4f, -146f, TrenchX1 - TrenchX0 - 8f, 44f), 40, 8.5f, (x, z) =>
                 {
                     foreach (var t in Trenches) if (t.Dist(new Vector2(x, z), out _) < 7f) return false;
                     return OnLand(x, z, 1.2f);
                 }))
        {
            float r = Rf(2.5f, 5.5f);
            Craters.Add(new Vector4(p.x, p.y, r, r * Rf(0.22f, 0.32f)));
        }
    }

    // ================================================================== heightmap
    static float[,] HM;
    static float HMStep;

    static float HmGet(float x, float z)
    {
        float fx = (x + TerrainSize * 0.5f) / HMStep, fz = (z + TerrainSize * 0.5f) / HMStep;
        int n = HM.GetLength(0) - 1;
        int ix = Mathf.Clamp((int)fx, 0, n - 1), iz = Mathf.Clamp((int)fz, 0, n - 1);
        float tx = Mathf.Clamp01(fx - ix), tz = Mathf.Clamp01(fz - iz);
        float a = Mathf.Lerp(HM[iz, ix], HM[iz, ix + 1], tx), b = Mathf.Lerp(HM[iz + 1, ix], HM[iz + 1, ix + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    static void ForBox(Rect r, System.Action<int, int, float, float> f)
    {
        int n = HM.GetLength(0);
        float half = TerrainSize * 0.5f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((r.xMin + half) / HMStep)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((r.xMax + half) / HMStep));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((r.yMin + half) / HMStep)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((r.yMax + half) / HMStep));
        for (int iz = z0; iz <= z1; iz++)
            for (int ix = x0; ix <= x1; ix++)
                f(ix, iz, -half + ix * HMStep, -half + iz * HMStep);
    }

    static void SampleSurface(Line l, int smooth)
    {
        int n = Mathf.Max(2, Mathf.CeilToInt(l.Length) + 1);
        var raw = new float[n];
        for (int i = 0; i < n; i++) { var p = l.At(i, out _); raw[i] = HmGet(p.x, p.y); }
        l.Surf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float s = 0f; int c = 0;
            for (int j = Mathf.Max(0, i - smooth); j <= Mathf.Min(n - 1, i + smooth); j++) { s += raw[j]; c++; }
            l.Surf[i] = s / c;
        }
    }

    static void BuildTerrain()
    {
        int res = HeightRes;
        HMStep = TerrainSize / (res - 1);
        HM = new float[res, res];
        float half = TerrainSize * 0.5f;
        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
                HM[iz, ix] = Raw(-half + ix * HMStep, -half + iz * HMStep);

        // ponds: shallow bowl + raised rim so the water never spills
        foreach (var p in Ponds)
        {
            var pp = p;
            ForBox(new Rect(p.C.x - p.R * 1.8f, p.C.y - p.R * 1.8f, p.R * 3.6f, p.R * 3.6f), (ix, iz, x, z) =>
            {
                Vector2 d = new Vector2(x, z) - pp.C;
                float rel = d.magnitude / PondShape(pp, Mathf.Atan2(d.y, d.x));
                float h = HM[iz, ix];
                if (rel < 1f) h = pp.Level - 0.15f - pp.Depth * Sm(1f, 0.55f, rel);
                else if (rel < 1.6f) h = Mathf.Lerp(pp.Level + 0.25f, h, Sm(1f, 1.6f, rel));
                HM[iz, ix] = h;
            });
        }

        // roads: follow a smoothed centre line
        foreach (var r in Roads) SampleSurface(r, 8);
        foreach (var r in Roads)
        {
            var rr = r;
            float m = r.HalfWidth + 5f;
            ForBox(r.Bounds(m), (ix, iz, x, z) =>
            {
                float d = rr.Dist(new Vector2(x, z), out float s);
                if (d > m) return;
                float w = 1f - Sm(rr.HalfWidth, rr.HalfWidth + 5f, d);
                float target = rr.SurfAt(s) - (d < rr.HalfWidth ? 0.05f : 0f);
                HM[iz, ix] = Mathf.Lerp(HM[iz, ix], target, w);
            });
        }

        // building pads
        foreach (var f in Flat)
        {
            var ff = f;
            ForBox(new Rect(f.x - f.z - 7f, f.y - f.z - 7f, (f.z + 7f) * 2f, (f.z + 7f) * 2f), (ix, iz, x, z) =>
            {
                float d = Mathf.Sqrt((x - ff.x) * (x - ff.x) + (z - ff.y) * (z - ff.y));
                float w = 1f - Sm(ff.z, ff.z + 7f, d);
                if (w > 0f) HM[iz, ix] = Mathf.Lerp(HM[iz, ix], ff.w, w);
            });
        }

        // trenches: surfaces first (so crossing trenches agree), then carve
        foreach (var t in Trenches) SampleSurface(t, 5);
        // parapets: thrown-up earth along both sides of the main fire trenches
        foreach (var t in Trenches)
        {
            if (t.HalfWidth < 1.05f) continue;
            var tt = t;
            float m = t.HalfWidth + 4.5f;
            ForBox(t.Bounds(m), (ix, iz, x, z) =>
            {
                float d = tt.Dist(new Vector2(x, z), out _) - tt.HalfWidth;
                if (d < 0.3f || d > 4.5f) return;
                HM[iz, ix] += 0.95f * Mathf.Sin((d - 0.3f) / 4.2f * Mathf.PI);
            });
        }
        foreach (var t in Trenches)
        {
            var tt = t;
            float m = t.HalfWidth + 0.7f;
            ForBox(t.Bounds(m), (ix, iz, x, z) =>
            {
                float d = tt.Dist(new Vector2(x, z), out float s);
                if (d > m) return;
                float floor = tt.SurfAt(s) - tt.Depth * tt.Taper(s);
                float h = HM[iz, ix];
                float target = d < tt.HalfWidth ? floor : Mathf.Lerp(floor, h, (d - tt.HalfWidth) / 0.7f);
                HM[iz, ix] = Mathf.Min(h, target);
            });
        }

        // shell craters
        foreach (var c in Craters)
        {
            var cc = c;
            ForBox(new Rect(c.x - c.z * 1.4f, c.y - c.z * 1.4f, c.z * 2.8f, c.z * 2.8f), (ix, iz, x, z) =>
            {
                float d = Mathf.Sqrt((x - cc.x) * (x - cc.x) + (z - cc.y) * (z - cc.y)) / cc.z;
                if (d < 1f) HM[iz, ix] -= cc.w * (1f - d * d);
                else if (d < 1.35f) HM[iz, ix] += cc.w * 0.3f * Mathf.Sin((d - 1f) / 0.35f * Mathf.PI);
            });
        }

        CarveCanals();
        CarveRamps();

        // ---- terrain asset
        string tdPath = DataDir + "/MansLand_Terrain.asset";
        if (AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath) != null) AssetDatabase.DeleteAsset(tdPath);
        var td = new TerrainData { heightmapResolution = res };
        td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
        td.alphamapResolution = AlphaRes;
        td.baseMapResolution = 1024;
        td.SetDetailResolution(DetailRes, 32);
        td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        AssetDatabase.CreateAsset(td, tdPath);

        var hm = new float[res, res];
        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
                hm[iz, ix] = Mathf.Clamp01((HM[iz, ix] - TerrainBase) / TerrainHeight);
        td.SetHeights(0, 0, hm);

        td.terrainLayers = TerrainLayers();

        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.SetParent(Root, false);
        go.transform.position = new Vector3(-half, TerrainBase, -half);
        T = go.GetComponent<Terrain>();
        T.heightmapPixelError = 2f;
        T.basemapDistance = 180f;
        T.drawInstanced = true;
        T.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
        T.detailObjectDistance = 80f;
        T.detailObjectDensity = 1f;
        T.treeDistance = 700f;
        T.treeBillboardDistance = 160f;
        T.treeCrossFadeLength = 20f;
        T.treeMaximumFullLODCount = 400;
        string tm = DataDir + "/MansLand_TerrainMat.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(tm) != null) AssetDatabase.DeleteAsset(tm);
        var tmat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
        tmat.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
        tmat.SetFloat("_EnableHeightBlend", 1f);
        tmat.SetFloat("_HeightTransition", 0.3f);
        tmat.EnableKeyword("_MASKMAP");
        tmat.EnableKeyword("_NORMALMAP");
        AssetDatabase.CreateAsset(tmat, tm);
        T.materialTemplate = tmat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

        PaintTerrain(td);
        PlantDetails(td);
        PlantTrees(td);
    }

    // ================================================================== terrain layers (store textures)
    const string RTT = MansLandAssets.Store + "/ObjectiveEnvironment_Assets/Realistic Terrain Textures Lite/Terrain Layers/";
    const string TDL = MansLandAssets.Store + "/TerrainDemoScene_URP/Terrain/Layers/";
    const string ERL = MansLandAssets.Store + "/Erbeilo3D/terrainTexture/Terrainlayer/";

    // 0 meadow, 1 forest floor, 2 soil / mud, 3 gravel, 4 rock, 5 sand, 6 snow, 7 dry grass
    const int L_Grass = 0, L_Forest = 1, L_Soil = 2, L_Gravel = 3, L_Rock = 4, L_Sand = 5, L_Snow = 6, L_Dry = 7;

    static TerrainLayer[] TerrainLayers()
    {
        TerrainLayer Ld(string path, string fallbackName, string fallbackSet, float tile)
        {
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l != null) return l;
            Debug.LogWarning("[MansLand] terrain layer missing: " + path);
            return Layer(fallbackName, fallbackSet, tile);
        }
        return new[]
        {
            Ld(RTT + "Ground006.terrainlayer", "Grass", "sparse_grass", 5f),
            Ld(TDL + "Grass_Moss_A.terrainlayer", "ForestFloor", "forrest_ground_01", 4f),
            Ld(RTT + "Ground004.terrainlayer", "Mud", "brown_mud_dry", 5f),
            Ld(RTT + "Ground002.terrainlayer", "Gravel", "aerial_ground_rock", 6f),
            Ld(TDL + "Cliff_Mossy_E.terrainlayer", "Rock", "aerial_rocks_02", 16f),
            Layer("Sand", "coast_sand_01", 7f, new Color(1.06f, 0.96f, 0.82f)),   // (Erbeilo's Icelandic sand is black volcanic)
            SnowLayer(),
            Ld(RTT + "Ground001.terrainlayer", "DryGrass", "sparse_grass", 5.5f),
        };
    }

    static TerrainLayer Layer(string name, string set, float tile, Color? tint = null)
    {
        string p = DataDir + "/TL_" + name + ".terrainlayer";
        var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(p);
        if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, p); }
        l.diffuseTexture = Tex(set, "diff");
        l.normalMapTexture = Tex(set, "nor_gl");
        l.normalScale = 1f;
        l.tileSize = new Vector2(tile, tile);
        l.smoothness = 0.06f;
        l.metallic = 0f;
        Color c = tint ?? Color.white;
        l.diffuseRemapMin = Vector4.zero;
        l.diffuseRemapMax = new Vector4(c.r, c.g, c.b, 1f);
        EditorUtility.SetDirty(l);
        return l;
    }

    // Snow: albedo + normal generated from the Alvios "Simple_4" (grain) and "Waves_3" (wind drifts) noise textures.
    static TerrainLayer SnowLayer()
    {
        string dir = ArtDir + "/Textures/Generated";
        System.IO.Directory.CreateDirectory(dir);
        string albP = dir + "/snow_albedo.png", norP = dir + "/snow_normal.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(albP) == null || AssetDatabase.LoadAssetAtPath<Texture2D>(norP) == null)
        {
            const int N = 1024;
            var grain = MansLandAssets.ReadTexture(MansLandAssets.Store + "/Alvios/101ArtisticNoise/Textures/Simple_4.png", N);
            var drift = MansLandAssets.ReadTexture(MansLandAssets.Store + "/Alvios/101ArtisticNoise/Textures/Waves_3.png", N);
            var h = new float[N * N];
            for (int i = 0; i < h.Length; i++)
            {
                float g = grain != null ? grain[i].grayscale : 0.5f, d = drift != null ? drift[i].grayscale : 0.5f;
                h[i] = g * 0.35f + d * 0.65f;
            }
            var alb = new Color[N * N]; var nor = new Color[N * N];
            Color lo = new Color(0.78f, 0.82f, 0.90f), hiC = new Color(0.96f, 0.97f, 1f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = y * N + x;
                    float v = h[i];
                    var c = Color.Lerp(lo, hiC, Mathf.SmoothStep(0.15f, 0.85f, v));
                    c.a = 0.35f;                                                   // smoothness in alpha (terrain layer convention)
                    alb[i] = c;
                    float dx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
                    float dy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx * 3.5f, -dy * 3.5f, 1f).normalized;
                    nor[i] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            SaveGen(albP, alb, N, false);
            SaveGen(norP, nor, N, true);
        }
        string p = DataDir + "/TL_Snow.terrainlayer";
        var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(p);
        if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, p); }
        l.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(albP);
        l.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(norP);
        l.normalScale = 0.8f;
        l.tileSize = new Vector2(9f, 9f);
        l.smoothness = 0.35f;
        l.metallic = 0f;
        EditorUtility.SetDirty(l);
        return l;
    }

    static void SaveGen(string path, Color[] px, int n, bool normal)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false, normal);
        t.SetPixels(px); t.Apply();
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !normal;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.mipmapEnabled = true;
        ti.SaveAndReimport();
    }

    static float[,,] Weights;   // kept for details / trees

    static void PaintTerrain(TerrainData td)
    {
        int res = td.alphamapResolution, L = td.terrainLayers.Length;
        var map = new float[res, res, L];
        float half = TerrainSize * 0.5f;
        var w = new float[L];

        var roadW = new float[res, res];
        var mudW = new float[res, res];
        float cell = TerrainSize / res;
        void StampLine(Line l, float inner, float outer, float[,] dst)
        {
            var b = l.Bounds(outer);
            int x0 = Mathf.Max(0, (int)((b.xMin + half) / cell)), x1 = Mathf.Min(res - 1, (int)((b.xMax + half) / cell));
            int z0 = Mathf.Max(0, (int)((b.yMin + half) / cell)), z1 = Mathf.Min(res - 1, (int)((b.yMax + half) / cell));
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    float x = -half + (ix + 0.5f) * cell, z = -half + (iz + 0.5f) * cell;
                    float d = l.Dist(new Vector2(x, z), out _);
                    float v = 1f - Sm(inner, outer, d + Noise(x, z, 0.3f, 7f) * 1.2f);
                    if (v > dst[iz, ix]) dst[iz, ix] = v;
                }
        }
        foreach (var r in Roads) StampLine(r, r.HalfWidth - 0.6f, r.HalfWidth + 1.3f, roadW);
        foreach (var t in Trenches) StampLine(t, t.HalfWidth + 0.5f, t.HalfWidth + 4.5f, mudW);

        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float u = (ix + 0.5f) / res, v = (iz + 0.5f) / res;
                float x = -half + u * TerrainSize, z = -half + v * TerrainSize;
                float h = HmGet(x, z);
                float steep = td.GetSteepness(u, v);
                float n = Mathf.PerlinNoise(x * 0.045f + 50f, z * 0.045f + 50f);
                float n2 = Mathf.PerlinNoise(x * 0.11f + 90f, z * 0.11f + 90f);
                var zn = Zones(x, z);
                float mt = Mountain(x, z);
                for (int i = 0; i < L; i++) w[i] = 0f;

                w[L_Grass] = zn.T * (0.8f + 0.2f * n) + zn.F * 0.3f * n + zn.S * 0.45f * n2 + zn.P * 0.12f;
                w[L_Forest] = zn.F * (1f - 0.3f * n);
                w[L_Dry] = zn.T * 0.22f * Sm(0.6f, 0.8f, n2) + zn.S * (0.55f + 0.3f * n) + zn.D * 0.35f * Sm(0.45f, 0.75f, n2);
                w[L_Soil] = zn.T * 0.12f * Sm(0.65f, 0.85f, n) + zn.F * 0.12f * Sm(0.6f, 0.8f, n2) + zn.S * 0.15f * n2;
                w[L_Gravel] = PortCore(x, z) + zn.P * 0.35f + zn.N * 0.08f * n2;
                w[L_Sand] = zn.D * (0.9f + 0.2f * n);

                // snow: the pass foothills and everything high on the mountains
                float snow = Mathf.Max(zn.N * Sm(9f, 15f, h), Sm(30f, 44f, h + n * 8f) * Mathf.Max(mt, zn.N));
                for (int i = 0; i < L; i++) w[i] *= 1f - snow;
                w[L_Snow] += snow * (1f + 0.3f * n2);

                // no man's land: churned mud between the trench lines
                float nml = Sm(-98f, -104f, z) * Sm(-154f, -148f, z) * (1f - Sm(TrenchX1 + 4f, TrenchX1 + 14f, x)) * Sm(TrenchX0 - 10f, TrenchX0, x);
                w[L_Soil] += nml * (0.6f + 0.5f * n2);
                for (int f = 0; f < Fields.Count; f++)
                    if (Fields[f].Contains(new Vector2(x, z)))
                    {
                        bool plough = FieldKind[f] < 0.5f;
                        float stripe = Mathf.Sin(x * 2.2f) * 0.5f + 0.5f;
                        for (int i = 0; i < L; i++) w[i] *= 0.15f;
                        if (plough) w[L_Soil] += 0.8f + stripe * 0.4f; else w[L_Dry] += 1.2f;
                    }

                float mud = mudW[iz, ix];
                for (int i = 0; i < L; i++) w[i] *= 1f - mud * 0.85f;
                w[L_Soil] += mud;
                foreach (var c in Craters)
                {
                    float d = Mathf.Sqrt((x - c.x) * (x - c.x) + (z - c.y) * (z - c.y));
                    if (d < c.z * 1.5f) { float k = 1f - Sm(c.z * 0.8f, c.z * 1.5f, d); for (int i = 0; i < L; i++) w[i] *= 1f - k; w[L_Soil] += k; }
                }

                // roads: gravel in the port / desert / snow, packed soil elsewhere (cobbles get the gravel too in the old town)
                float road = roadW[iz, ix];
                if (road > 0f)
                {
                    for (int i = 0; i < L; i++) w[i] *= 1f - road;
                    float g = Mathf.Clamp01(zn.P + zn.D + zn.N + zn.T * 0.6f);
                    w[L_Gravel] += road * g; w[L_Soil] += road * (1f - g);
                }

                // beaches + sea floor, pond shores
                float beach = 1f - Sm(1.2f, 2.6f + 1.5f * n, h);
                beach *= Sm(0.8f, 0.92f, IslandD(x, z)) + (h < 0.2f ? 1f : 0f);
                beach = Mathf.Clamp01(beach) * (1f - mt);
                for (int i = 0; i < L; i++) w[i] *= 1f - beach;
                w[L_Sand] += beach;
                foreach (var p in Ponds)
                {
                    float d = Vector2.Distance(new Vector2(x, z), p.C) / p.R;
                    if (d < 1.45f)
                    {
                        float k = 1f - Sm(1.0f, 1.45f, d);
                        for (int i = 0; i < L; i++) w[i] *= 1f - k;
                        if (p.Name == "Oasis") w[L_Sand] += k * 0.6f; else w[L_Soil] += k * 0.6f;
                        w[L_Gravel] += k * 0.4f;
                    }
                }

                // canals: muddy stream bed + banks, gravel along the stone quays
                if (Canals.Count > 0)
                {
                    Vector2 cpw = CanalPaint(x, z);
                    float ck = Mathf.Clamp01(cpw.x + cpw.y);
                    if (ck > 0f)
                    {
                        for (int i = 0; i < L; i++) w[i] *= 1f - ck;
                        w[L_Soil] += cpw.x * 0.7f; w[L_Grass] += cpw.x * 0.3f; w[L_Gravel] += cpw.y;
                    }
                }

                // cliffs + steep slopes are rock (snow sticks to the gentler mountain faces)
                float rock = Sm(30f, 42f, steep);
                for (int i = 0; i < L; i++) w[i] *= 1f - rock;
                w[L_Rock] += rock;

                float sum = 0f;
                for (int i = 0; i < L; i++) sum += w[i];
                if (sum < 1e-4f) { w[L_Grass] = 1f; sum = 1f; }
                for (int i = 0; i < L; i++) map[iz, ix, i] = w[i] / sum;
            }
        td.SetAlphamaps(0, 0, map);
        Weights = map;
    }

    // ================================================================== wind grass, ferns, heather, bushes (Terrain Sample details)
    const string TDD = MansLandAssets.Store + "/TerrainDemoScene_URP/Prefabs/Details/";

    static DetailPrototype MeshDetail(string name, float w0, float w1, float h0, float h1, float noise = 0.1f)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(TDD + name + ".prefab");
        if (pf == null) { Debug.LogWarning("[MansLand] detail prefab missing " + name); return null; }
        return new DetailPrototype
        {
            prototype = pf, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
            minWidth = w0, maxWidth = w1, minHeight = h0, maxHeight = h1, noiseSpread = noise, density = 1f,
            positionJitter = 0.33f, alignToGround = 0f, useDensityScaling = true,
            healthyColor = new Color(0.263f, 0.976f, 0.165f), dryColor = new Color(0.804f, 0.737f, 0.102f),
        };
    }

    static bool InsideBuilding(float x, float z, float pad)
    {
        foreach (var f in Flat)
        {
            float dx = x - f.x, dz = z - f.y, r = f.z - pad;
            if (r > 0f && dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    static void PlantDetails(TerrainData td)
    {
        // 0 grass A, 1 grass B, 2 grass C, 3 dry A, 4 dry B, 5 fern, 6 heather, 7 bush, 8 dry bush, 9 shrub
        var protos = new List<DetailPrototype>
        {
            MeshDetail("Grass_A", 1f, 2f, 1f, 2f), MeshDetail("Grass_B", 1f, 2f, 0.6f, 1.6f, 0.4f), MeshDetail("Grass_C", 1f, 1.8f, 1f, 1.8f),
            MeshDetail("GrassDry_A", 1f, 2f, 1f, 2f), MeshDetail("GrassDry_B", 1f, 2f, 1f, 2f),
            MeshDetail("Fern_A", 1.5f, 3f, 1.5f, 3f, 0.8f), MeshDetail("Heather_B", 1f, 2.5f, 0.6f, 2f), MeshDetail("Bush_A", 1f, 2f, 1f, 2f),
            MeshDetail("BushDry_B", 1f, 1.8f, 1f, 1.8f), MeshDetail("Shrub", 1f, 2f, 1f, 2f),
        };
        protos.RemoveAll(p => p == null);
        if (protos.Count < 10) { Debug.LogWarning("[MansLand] some detail prefabs are missing - grass skipped."); return; }
        // 10+: Toby Foliage Engine meadow grass, reeds, flowers and tufts (role per layer)
        var roles = new List<int>();
        var perRole = new int[4];
        foreach (var e in TobyPlantList)
        {
            var dp = TobyDetail(e.rel, e.w0, e.w1, e.h0, e.h1);
            if (dp == null) continue;
            protos.Add(dp); roles.Add(e.role); perRole[e.role]++;
        }
        td.detailPrototypes = protos.ToArray();
        td.wavingGrassAmount = 0.5f;
        td.wavingGrassSpeed = 0.5f;
        td.wavingGrassStrength = 0.5f;
        td.wavingGrassTint = new Color(0.7f, 0.6f, 0.5f);

        int res = td.detailResolution, nl = protos.Count;
        var layers = new int[nl][,];
        for (int i = 0; i < nl; i++) layers[i] = new int[res, res];
        int ares = Weights.GetLength(0);
        float half = TerrainSize * 0.5f, cell = TerrainSize / res;
        var rnd = new System.Random(Seed + 7);
        int Cnt(float v) => (int)(v + rnd.NextDouble());
        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float x = -half + (ix + 0.5f) * cell, z = -half + (iz + 0.5f) * cell;
                if (HmGet(x, z) < 0.6f || InsideBuilding(x, z, 1.5f) || UnderInlandWater(x, z, 0.02f)) continue;
                int ax = Mathf.Min(ares - 1, ix * ares / res), az = Mathf.Min(ares - 1, iz * ares / res);
                float gw = Weights[az, ax, L_Grass], fw = Weights[az, ax, L_Forest], dw = Weights[az, ax, L_Dry], sw = Weights[az, ax, L_Sand];
                float patch = Mathf.PerlinNoise(x * 0.07f + 3f, z * 0.07f + 3f), patch2 = Mathf.PerlinNoise(x * 0.13f + 40f, z * 0.13f + 40f);
                // instances per 1 m cell
                layers[0][iz, ix] = Cnt(gw * (0.6f + patch * 1.1f) + fw * 0.2f * patch);
                layers[1][iz, ix] = Cnt(gw * 0.45f * patch2 + fw * 0.12f);
                layers[2][iz, ix] = Cnt(gw * 0.3f * Sm(0.5f, 0.8f, patch) + dw * 0.15f);
                layers[3][iz, ix] = Cnt(dw * (0.5f + patch * 0.8f) + sw * 0.06f * patch2);
                layers[4][iz, ix] = Cnt(dw * 0.35f * patch2 + gw * 0.08f * patch);
                layers[5][iz, ix] = Cnt(fw * (0.15f + 0.3f * Sm(0.4f, 0.75f, patch2)));
                layers[6][iz, ix] = Cnt(fw * 0.3f * Sm(0.55f, 0.85f, patch) + gw * 0.06f * patch2);
                layers[7][iz, ix] = Cnt(fw * 0.06f + gw * 0.025f * Sm(0.6f, 0.9f, patch2));
                layers[8][iz, ix] = Cnt(sw * 0.05f * Sm(0.5f, 0.9f, patch) + dw * 0.05f);
                layers[9][iz, ix] = Cnt(fw * 0.08f * patch + gw * 0.04f * patch2 + dw * 0.04f);
                if (nl > 10)
                {
                    float meadow = Sm(0.48f, 0.72f, Mathf.PerlinNoise(x * 0.025f + 71f, z * 0.025f + 71f));
                    float bloom = Sm(0.55f, 0.8f, Mathf.PerlinNoise(x * 0.045f + 133f, z * 0.045f + 133f));
                    float wet = WetNear(x, z);
                    float[] want =
                    {
                        gw * (0.15f + 0.85f * meadow) + fw * 0.12f * patch,                   // short meadow grass
                        wet * 1.3f + gw * 0.12f * meadow * patch2,                            // tall grass + reeds by the water
                        gw * (0.06f + 0.55f * meadow * bloom) + dw * 0.02f * bloom,           // flowers
                        gw * 0.12f + dw * 0.12f + sw * 0.04f,                                 // single tufts
                    };
                    for (int i = 10; i < nl; i++) { int ro = roles[i - 10]; layers[i][iz, ix] = Cnt(want[ro] / perRole[ro]); }
                }
            }
        for (int i = 0; i < nl; i++) td.SetDetailLayer(0, 0, i, layers[i]);
    }

    // ================================================================== forest: Terrain Sample pines as terrain trees (wind + LOD + billboards)
    const string TDT = MansLandAssets.Store + "/TerrainDemoScene_URP/Prefabs/Trees/";

    static void PlantTrees(TerrainData td)
    {
        string[] paths =
        {
            TDT + "Pines/Pine_A/Pine_A.prefab", TDT + "Pines/Pine_B/Pine_B.prefab", TDT + "Pines/Pine_C/Pine_C.prefab",
            TDT + "Pines/Pine_D/Pine_D.prefab", TDT + "Conifer/Conifer.prefab", TDT + "Cypress/Cypress_Forest_Desktop.prefab",
        };
        var protos = new List<TreePrototype>();
        foreach (var p in paths)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (pf == null) { Debug.LogWarning("[MansLand] tree prefab missing " + p); return; }
            protos.Add(new TreePrototype { prefab = pf, bendFactor = 0.4f });
        }
        // 6..10: snow-laden copies of the pines + conifer (used wherever the ground is snowy)
        const int SnowBase = 6;
        bool haveSnow = true;
        for (int i = 0; i < 5; i++)
        {
            var sp = SnowTree(paths[i]);
            if (sp == null) { haveSnow = false; break; }
            protos.Add(new TreePrototype { prefab = sp, bendFactor = 0.3f });
        }
        if (!haveSnow) protos.RemoveRange(paths.Length, protos.Count - paths.Length);
        td.treePrototypes = protos.ToArray();

        var trees = new List<TreeInstance>();
        float half = TerrainSize * 0.5f;
        void Add(int proto, float x, float z, float s0, float s1)
        {
            float s = Rf(s0, s1);
            if (haveSnow && proto < 5 && Snowiness(x, z) > 0.15f) proto += SnowBase;
            trees.Add(new TreeInstance
            {
                prototypeIndex = proto,
                position = new Vector3((x + half) / TerrainSize, 0f, (z + half) / TerrainSize),
                widthScale = s * Rf(0.9f, 1.1f), heightScale = s, rotation = Rf(0f, Mathf.PI * 2f),
                color = Color.Lerp(new Color(0.82f, 0.86f, 0.8f), Color.white, Rf(0f, 1f)), lightmapColor = Color.white,
            });
            Reserve(x, z, 1.2f);
        }
        bool TreeOk(float x, float z, float r)
        {
            if (!Free(x, z, r) || InsideBuilding(x, z, -2f)) return false;
            return Slope(x, z) < 34f;
        }

        // dense forest with clearings and a ragged edge
        foreach (var p in Scatter(new Rect(-210f, 30f, 225f, 175f), 900, 5.2f, (x, z) =>
        {
            var zn = Zones(x, z);
            if (zn.F < 0.3f || Mountain(x, z) > 0.75f) return false;
            if (zn.F < 0.65f && Mathf.PerlinNoise(x * 0.05f + 3f, z * 0.05f + 3f) < 0.5f) return false;
            if (Mathf.PerlinNoise(x * 0.022f + 11f, z * 0.022f + 11f) < 0.3f) return false;
            return TreeOk(x, z, 1.6f);
        }, 14))
        {
            int k = Ri(0, 10);
            Add(k < 3 ? 0 : k < 5 ? 1 : k < 7 ? 2 : k < 9 ? 3 : 4, p.x, p.y, 0.65f, 1.05f);
        }
        // snow pass + mountain foot: sparse pines
        foreach (var p in Scatter(new Rect(-210f, 60f, 420f, 170f), 480, 7f, (x, z) =>
        {
            var zn = Zones(x, z);
            float m = Mountain(x, z);
            if (zn.N < 0.45f && m < 0.25f) return false;
            if (m > 0.8f || Raw(x, z) > 60f) return false;
            if (Mathf.PerlinNoise(x * 0.03f + 70f, z * 0.03f + 70f) < 0.36f) return false;
            return TreeOk(x, z, 2f);
        }, 14))
            Add(Pick(2, 3, 3, 4), p.x, p.y, 0.55f, 0.9f);
        // old town gardens and the oasis: cypresses
        foreach (var p in Scatter(new Rect(-190f, -62f, 185f, 100f), 26, 12f, (x, z) => Zones(x, z).T > 0.6f && TreeOk(x, z, 2.5f) && LineDist(Roads, x, z) > 4f))
            Add(5, p.x, p.y, 0.8f, 1.1f);
        foreach (var p in Scatter(new Rect(OasisC.x - 22f, OasisC.y - 22f, 44f, 44f), 14, 4.5f, (x, z) =>
                 { float d = Vector2.Distance(new Vector2(x, z), OasisC); return d > 10.5f && d < 20f && TreeOk(x, z, 1.5f); }))
            Add(5, p.x, p.y, 0.7f, 1f);

        td.SetTreeInstances(trees.ToArray(), true);
        Debug.Log($"[MansLand] {trees.Count} terrain trees planted.");
    }
}
