using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// The battle plan of "Man's Land", measured from the planning picture (Data/Blender/Map Data/MAP.png):
// 6 sectors, 19 capture points (centre + activation radius) and 7 spawn zones SP1..SP7.
// In sector n (1..6) RED comes from SP n and BLUE from SP n+1. All numbers are world metres (x, z).
public static class BattleMap
{
    public struct Point { public int sector; public Vector2 pos; public float radius; }

    public static readonly string[] SectorNames = { "Trenches", "Oasis", "Port", "Old Town", "Forest", "Snow Pass" };

    // sector (0-based), x, z, activation radius
    static readonly float[] Raw =
    {
        0,    1.5f, -179.0f, 20.7f,     0,  -72.1f, -174.7f, 14.3f,    0,  -17.3f, -126.6f, 23.5f,
        0,  -73.0f, -125.9f, 21.3f,     0, -138.6f, -126.0f, 12.3f,
        1,   66.7f, -176.4f, 12.6f,     1,   69.8f, -116.5f, 28.4f,    1,  155.2f, -132.7f, 23.9f,
        2,  126.6f,  -20.0f, 25.5f,     2,   45.1f,  -26.3f, 12.3f,    2,   28.1f,   13.0f, 17.2f,    2,  92.5f, 49.6f, 21.4f,
        3,  -49.8f,  -36.3f, 19.7f,     3,  -94.8f,    4.8f, 23.1f,    3, -162.7f,  -10.8f, 27.0f,
        4,  -50.3f,   62.6f, 19.7f,     4, -105.8f,  105.7f, 29.7f,    4, -162.2f,   71.2f, 18.9f,
        5,   86.0f,  125.5f, 26.8f,
    };
    public static readonly Point[] Points = BuildPoints();
    public static readonly int[] First = new int[7];        // Points[First[s] .. First[s + 1] - 1] belong to sector s

    static Rect R(float x0, float x1, float z0, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);

    public static readonly Rect[] SectorBox =
    {
        R(-168.5f, 21.4f, -204.5f, -78.6f), R(32.9f, 195.4f, -196.1f, -73.2f), R(-0.7f, 188.3f, -48.7f, 73.8f),
        R(-196.3f, -15.1f, -66.3f, 36.4f),  R(-192.9f, -20.8f, 39.4f, 143.6f), R(2.1f, 170.5f, 87.0f, 164.9f),
    };
    // SP1 .. SP7
    public static readonly Rect[] SpawnBox =
    {
        R(-157.5f, -120.2f, -187.2f, -155.9f), R(22.2f, 40.6f, -165.5f, -130.9f), R(82.2f, 161.3f, -79.1f, -59.4f),
        R(-15.4f, 1.7f, 1.6f, 66.4f), R(-199.9f, -131.1f, 27.3f, 44.8f), R(-33.5f, 1.7f, 100.0f, 150.9f), R(155.2f, 173.9f, 105.9f, 159.6f),
    };
    // Ground between a sector's blue box and its spawn zones that has to be open too, so nobody is locked in.
    static readonly Rect[][] Link =
    {
        new[] { R(19f, 29f, -132f, -80f) },             // SP2 to the north trench
        new Rect[0],
        new[] { R(70f, 161.3f, -79.1f, -46f) },         // SP3 down to the port
        new Rect[0], new Rect[0],
        new[] { R(-33.5f, 75f, 70f, 102f) },            // SP6 round to the road up into the snow pass
    };
    // The whole island cut into six, for the sector-by-sector attack (everything behind the front stays open).
    static readonly Rect[] Land =
    {
        R(-300f, 27f, -300f, -70f), R(27f, 300f, -300f, -61f), R(-7f, 300f, -70f, 80f),
        R(-300f, -7f, -70f, 38f),   R(-300f, 2f, 38f, 300f),   R(2f, 300f, 78f, 300f),
    };

    // the photograph used by the deploy map (MapPhoto): south is up, like the planning picture
    public static readonly Vector2 PhotoCenter = new Vector2(0f, -10f);
    public const float PhotoHalf = 240f;

    static Point[] BuildPoints()
    {
        var l = new Point[Raw.Length / 4];
        for (int i = 0; i < l.Length; i++)
            l[i] = new Point { sector = (int)Raw[i * 4], pos = new Vector2(Raw[i * 4 + 1], Raw[i * 4 + 2]), radius = Raw[i * 4 + 3] };
        return l;
    }

    static BattleMap()
    {
        for (int s = 0; s <= 6; s++)
        {
            First[s] = Points.Length;
            for (int i = 0; i < Points.Length; i++) if (Points[i].sector >= s) { First[s] = i; break; }
        }
    }

    /// <summary>The plan only fits the real map (the greybox test map plays plain TDM / DM).</summary>
    public static bool Available => SceneManager.GetActiveScene().name == "Man's Land";

    static Rect Grow(Rect r, float m) => Rect.MinMaxRect(r.xMin - m, r.yMin - m, r.xMax + m, r.yMax + m);

    /// <summary>Where players may walk when one sector is played: its box, both spawn zones and the ground between.</summary>
    public static List<Rect> SectorZone(int s)
    {
        var l = new List<Rect> { Grow(SectorBox[s], 2f), Grow(SpawnBox[s], 2f), Grow(SpawnBox[s + 1], 2f) };
        foreach (var r in Link[s]) l.Add(Grow(r, 2f));
        return l;
    }

    /// <summary>Sector-by-sector attack: all the land up to this sector, plus the defenders' spawn zone.</summary>
    public static List<Rect> FrontZone(int s)
    {
        var l = new List<Rect>();
        for (int i = 0; i <= s; i++) l.Add(Land[i]);
        if (s < 5) l.Add(Grow(SpawnBox[s + 1], 2f));
        return l;
    }

    public static int SectorAt(Vector3 p)
    {
        var q = new Vector2(p.x, p.z);
        for (int s = 0; s < 6; s++) if (SectorBox[s].Contains(q)) return s;
        for (int s = 0; s < 6; s++) if (Land[s].Contains(q)) return s;
        return -1;
    }

    public static Vector3 Center(int point) => Ground(Points[point].pos.x, Points[point].pos.y);
    public static bool Inside(int point, Vector3 p)
    {
        var c = Points[point];
        float dx = p.x - c.pos.x, dz = p.z - c.pos.y;
        return dx * dx + dz * dz <= c.radius * c.radius;
    }

    public static Vector3 Ground(float x, float z)
    {
        var t = Terrain.activeTerrain;
        var p = new Vector3(x, 0f, z);
        if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
        return p;
    }

    // ------------------------------------------------------------------ places to appear (server)
    static readonly Dictionary<int, List<Vector3>> _spots = new Dictionary<int, List<Vector3>>();
    static NavMeshPath _path;       // made on first use (Unity does not allow it in a static initializer)
    static Vector3 _hub; static bool _hubOk;
    public const int MinSpots = 10;

    static List<Vector3> Cached(int key, System.Func<List<Vector3>> make)
    {
        if (_path == null)
        {
            _path = new NavMeshPath();
            // everything a player can walk to is connected to the village street
            _hubOk = NavMesh.SamplePosition(Ground(-60f, -12f), out NavMeshHit h, 6f, NavMesh.AllAreas);
            _hub = h.position;
        }
        if (!_spots.TryGetValue(key, out var l)) _spots[key] = l = make();
        return l;
    }

    /// <summary>Finds every place once, while the whole map is still open (the borders cut the walking map).</summary>
    public static void Prepare()
    {
        if (!Available || _spots.Count > 0) return;
        for (int i = 0; i < 7; i++) BaseSpots(i);
        for (int s = 0; s < 6; s++) SectorSpots(s);
        for (int i = 0; i < Points.Length; i++) PointSpots(i);
    }
    /// <summary>Editor check: look at the map again.</summary>
    public static void Forget() { _spots.Clear(); _used.Clear(); _path = null; }

    /// <summary>A place inside a point's circle that can be walked to from here.</summary>
    public static bool Reachable(int point, Vector3 from, float spread, out Vector3 goal)
    {
        goal = default;
        if (_path == null) _path = new NavMeshPath();
        var pt = Points[point];
        for (int k = 0; k < 16; k++)
        {
            Vector2 r = pt.pos + Random.insideUnitCircle * pt.radius * spread;
            if (!NavMesh.SamplePosition(Ground(r.x, r.y), out NavMeshHit hit, 3f, NavMesh.AllAreas) || !Inside(point, hit.position)) continue;
            if (!NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete) continue;
            goal = hit.position;
            return true;
        }
        return false;
    }

    /// <summary>The standing places of spawn zone SP i+1.</summary>
    public static List<Vector3> BaseSpots(int i) => Cached(1000 + i, () => Scatter(SpawnBox[i], 24, 4f));
    /// <summary>Places spread over a whole sector (deathmatch).</summary>
    public static List<Vector3> SectorSpots(int s) => Cached(2000 + s, () => Scatter(Grow(SectorBox[s], -4f), 48, 12f));
    /// <summary>Places for a team in TDM: all over the sector and in its spawn zone.</summary>
    public static List<Vector3> TeamSpots(int s, int spawn) => Cached(3000 + s * 10 + spawn, () => { var l = new List<Vector3>(SectorSpots(s)); l.AddRange(BaseSpots(spawn)); return l; });
    /// <summary>At least ten places in a ring just outside a point's activation circle.</summary>
    public static List<Vector3> PointSpots(int i) => Cached(i, () =>
    {
        var l = new List<Vector3>();
        var c = Points[i];
        float[] ring = { 5f, 9f, 13f, 17f, 22f };
        for (int k = 0; k < ring.Length && l.Count < 18; k++)
            for (int a = 0; a < 18 && l.Count < 18; a++)
            {
                float ang = (a + k * 0.5f) * 20f * Mathf.Deg2Rad, d = c.radius + ring[k];
                TryAdd(l, c.pos.x + Mathf.Cos(ang) * d, c.pos.y + Mathf.Sin(ang) * d, 4.5f, c.sector);
            }
        return l;
    });

    static List<Vector3> Scatter(Rect r, int want, float gap)
    {
        var l = new List<Vector3>();
        var rng = new System.Random((int)(r.x * 31f + r.y * 17f));
        for (int i = 0; i < want * 40 && l.Count < want; i++)
            TryAdd(l, r.xMin + (float)rng.NextDouble() * r.width, r.yMin + (float)rng.NextDouble() * r.height, gap, -1);
        return l;
    }

    static void TryAdd(List<Vector3> l, float x, float z, float gap, int sector)
    {
        if (!Stand(x, z, out Vector3 p)) return;
        foreach (var q in l) if ((q - p).sqrMagnitude < gap * gap) return;
        // a point near the edge of its sector: never put a player on the wrong side of the border
        if (sector >= 0)
        {
            bool ok = false;
            foreach (var r in SectorZone(sector)) if (Grow(r, -2.5f).Contains(new Vector2(p.x, p.z))) { ok = true; break; }
            if (!ok) return;
        }
        l.Add(p);
    }

    // Open, dry, level ground that is connected to the rest of the map.
    static bool Stand(float x, float z, out Vector3 p)
    {
        p = Ground(x, z);
        if (!NavMesh.SamplePosition(p + Vector3.up * 0.2f, out NavMeshHit hit, 1.6f, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(hit.position.y - p.y) > 1.3f) return false;
        p = hit.position;
        if (WaterBody.SurfaceAt(p, out float surf) && p.y < surf - 0.25f) return false;
        const int mask = ~(1 << 2);
        if (Physics.Raycast(p + Vector3.up * 0.4f, Vector3.up, 14f, mask, QueryTriggerInteraction.Ignore)) return false;   // roof
        if (Physics.CheckCapsule(p + Vector3.up * 0.75f, p + Vector3.up * 1.7f, 0.45f, mask, QueryTriggerInteraction.Ignore)) return false;
        return !_hubOk || (NavMesh.CalculatePath(p, _hub, NavMesh.AllAreas, _path) && _path.status == NavMeshPathStatus.PathComplete);
    }

    static readonly Dictionary<Vector3, float> _used = new Dictionary<Vector3, float>();      // when a place was taken last
    static readonly List<(float score, Vector3 at)> _rank = new List<(float, Vector3)>();

    // The safest of these places: no enemy near, nobody standing there, not the one used a moment ago, and a bit of luck
    // so it is not always the same. spread = spawns all over a sector: also near a friend and out of the enemies' sight.
    public static bool PickSafe(List<Vector3> spots, PlayerScore who, int team, Vector3 lookAt, float danger, out Vector3 pos, out Quaternion rot, bool spread = false)
    {
        pos = default; rot = Quaternion.identity;
        if (spots == null || spots.Count == 0) return false;
        _rank.Clear();
        foreach (var s in spots)
        {
            float score = Random.Range(0f, spread ? 30f : 10f), friend = 999f;
            if (_used.TryGetValue(s, out float t) && Time.time >= t && Time.time - t < (spread ? 60f : 12f)) score += spread ? 70f * (1f - (Time.time - t) / 60f) + 20f : 6f;
            foreach (var p in PlayerScore.All)
            {
                if (p == null || p == who || p.Dead) continue;
                float d = Vector3.Distance(p.transform.position, s);
                bool enemy = Match.FFA || p.Team != team;
                if (enemy && d < danger) score += (danger - d) * (spread ? 2.5f : 2f) + (spread && d < 15f ? 60f : 0f);
                if (d < 2.5f) score += 25f;
                if (!enemy) friend = Mathf.Min(friend, d);
            }
            if (spread && !Match.FFA) score += Mathf.Clamp(friend - 40f, 0f, 60f) * 0.4f;
            _rank.Add((score, s));
        }
        _rank.Sort((a, b) => a.score.CompareTo(b.score));
        pos = _rank[0].at;
        for (int i = 0; spread && i < _rank.Count && i < 10; i++)
            if (!Watched(_rank[i].at, who, team)) { pos = _rank[i].at; break; }
        _used[pos] = Time.time;
        Vector3 f = lookAt - pos; f.y = 0f;
        rot = Quaternion.LookRotation(f.sqrMagnitude > 1f ? f : Vector3.forward);
        return true;
    }

    // can an enemy within 90 m see somebody who stands here?
    static bool Watched(Vector3 s, PlayerScore who, int team)
    {
        foreach (var p in PlayerScore.All)
        {
            if (p == null || p == who || p.Dead || (!Match.FFA && p.Team == team)) continue;
            Vector3 eye = p.transform.position + Vector3.up * (p.IsBot ? 0.7f : 1.7f);
            if ((eye - s).sqrMagnitude > 90f * 90f) continue;
            if (!Physics.Linecast(eye, s + Vector3.up * 1.4f, out RaycastHit h, ~(1 << 2), QueryTriggerInteraction.Ignore) || h.collider.GetComponentInParent<PlayerScore>() != null) return true;
        }
        return false;
    }
}
