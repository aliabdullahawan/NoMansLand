using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Checks the battle plan (BattleMap) against the real map: how many places every spawn zone and every capture point
// has to appear at (at least ten wanted), and whether you can walk from both spawn zones to every point without leaving
// the sector's border. Writes battle_plan.txt and a picture (battle_plan.png) to Library/MansLandCmd.
public static class BattlePlanCheck
{
    [MenuItem("Tools/NoMansLand/Mans Land/Check Battle Plan")]
    public static void Run()
    {
        const string scenePath = "Assets/_Project/Scenes/Man's Land.unity";
        if (EditorSceneManager.GetActiveScene().path != scenePath) EditorSceneManager.OpenScene(scenePath);
        Physics.SyncTransforms();
        BattleMap.Forget();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        BattleMap.Prepare();
        long ms = watch.ElapsedMilliseconds;
        var sb = new StringBuilder();
        var tex = new Texture2D(2, 2);
        tex.LoadImage(File.ReadAllBytes(MapPhoto.Path));
        int bad = 0;

        for (int s = 0; s < 6; s++) foreach (var r in BattleMap.SectorZone(s)) Box(tex, r, new Color(1f, 0.5f, 0.1f));
        for (int i = 0; i < 7; i++)
        {
            var l = BattleMap.BaseSpots(i);
            if (l.Count < BattleMap.MinSpots) bad++;
            sb.AppendLine($"SP{i + 1}: {l.Count} places{(l.Count < BattleMap.MinSpots ? "   <-- TOO FEW" : "")}");
            Box(tex, BattleMap.SpawnBox[i], Color.green);
            foreach (var p in l) Dot(tex, p, Color.green, 5);
        }
        for (int s = 0; s < 6; s++) sb.AppendLine($"sector {s + 1} {MapSector.Names[s]}: {BattleMap.SectorSpots(s).Count} deathmatch places");
        for (int i = 0; i < BattleMap.Points.Length; i++)
        {
            var pt = BattleMap.Points[i];
            var l = BattleMap.PointSpots(i);
            float far = 0f;
            foreach (var p in l) { far = Mathf.Max(far, Vector2.Distance(new Vector2(p.x, p.z), pt.pos) - pt.radius); Dot(tex, p, Color.yellow, 4); }
            string line = $"point {i} (sector {pt.sector + 1} {(char)('A' + i - BattleMap.First[pt.sector])}): {l.Count} places, up to {far:0} m outside the circle";
            if (l.Count < BattleMap.MinSpots) { bad++; line += "   <-- TOO FEW"; }
            for (int k = 0; k < 64; k++)
            {
                float a = k / 64f * Mathf.PI * 2f;
                Dot(tex, new Vector3(pt.pos.x + Mathf.Cos(a) * pt.radius, 0f, pt.pos.y + Mathf.Sin(a) * pt.radius), Color.red, 2);
            }
            // how many really different ways there are from both spawn zones of its sector, and on the open full map
            for (int side = 0; side < 4; side++)
            {
                int sp = side < 2 ? pt.sector + side : side == 2 ? 0 : 6;
                int ways = Ways(tex, i, sp, side < 2 ? BattleMap.SectorZone(pt.sector) : null, side < 2 ? (side == 0 ? new Color(1f, 0.35f, 0.35f) : new Color(0.45f, 0.65f, 1f)) : Color.clear, out float min, out float max);
                line += $"\n      SP{sp + 1}{(side < 2 ? "" : " (full map)")}: {ways} different ways, {min:0} - {max:0} m";
                if (ways < 10) { bad++; line += "   <-- TOO FEW"; }
            }
            sb.AppendLine(line);
        }
        sb.AppendLine("problems: " + bad + ", places found in " + ms + " ms");
        tex.Apply();
        File.WriteAllBytes("Library/MansLandCmd/battle_plan.png", tex.EncodeToPNG());
        File.WriteAllText("Library/MansLandCmd/battle_plan.txt", sb.ToString());
        Object.DestroyImmediate(tex);
        Debug.Log("[MansLand] battle plan checked, problems: " + bad);
    }

    // Lanes that differ: a good part of the way is more than 5 m away from every other way already counted.
    static int Ways(Texture2D tex, int point, int sp, List<Rect> zone, Color c, out float min, out float max)
    {
        min = 9999f; max = 0f;
        var kept = new List<List<Vector3>>();
        var starts = BattleMap.BaseSpots(sp);
        var way = new List<Vector3>();
        for (int lane = 0; lane < BattleRoutes.Lanes; lane++)
        {
            Vector3 from = starts[lane * 5 % starts.Count];
            if (!BattleRoutes.Make(from, point, lane, way, zone)) continue;
            var line = BattleRoutes.Trace(from, way);
            float len = line.Count * 2f;
            bool same = false;
            foreach (var o in kept)
            {
                int away = 0;
                foreach (var p in line)
                {
                    bool near = false;
                    foreach (var q in o) if ((p - q).sqrMagnitude < 25f) { near = true; break; }
                    if (!near) away++;
                }
                if (away * 2f < Mathf.Min(20f, len * 0.2f)) { same = true; break; }
            }
            if (same) continue;
            kept.Add(line);
            min = Mathf.Min(min, len); max = Mathf.Max(max, len);
            if (c.a > 0f) foreach (var p in line) Dot(tex, p, c, 1);
        }
        return kept.Count;
    }

    static void Px(Texture2D t, float x, float z, out int px, out int py)
    {
        px = Mathf.RoundToInt((BattleMap.PhotoCenter.x + BattleMap.PhotoHalf - x) / (2f * BattleMap.PhotoHalf) * t.width);
        py = t.height - Mathf.RoundToInt((z - BattleMap.PhotoCenter.y + BattleMap.PhotoHalf) / (2f * BattleMap.PhotoHalf) * t.height);
    }

    static void Dot(Texture2D t, Vector3 p, Color c, int r)
    {
        Px(t, p.x, p.z, out int x, out int y);
        for (int a = -r; a <= r; a++) for (int b = -r; b <= r; b++)
                if (a * a + b * b <= r * r + 1 && x + a >= 0 && y + b >= 0 && x + a < t.width && y + b < t.height) t.SetPixel(x + a, y + b, c);
    }

    static void Box(Texture2D t, Rect r, Color c)
    {
        for (float x = r.xMin; x <= r.xMax; x += 0.2f) { Dot(t, new Vector3(x, 0f, r.yMin), c, 1); Dot(t, new Vector3(x, 0f, r.yMax), c, 1); }
        for (float z = r.yMin; z <= r.yMax; z += 0.2f) { Dot(t, new Vector3(r.xMin, 0f, z), c, 1); Dot(t, new Vector3(r.xMax, 0f, z), c, 1); }
    }
}
