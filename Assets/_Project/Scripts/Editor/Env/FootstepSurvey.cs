using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// "Tools > NoMansLand > Audio > Footstep Survey": what the feet hear, as numbers (Library/MansLandCmd/steps_survey.txt).
//  * the map's terrain paint layers: share of the map, and the footstep surface each one plays;
//  * every footstep clip per surface: length, how long it rings on after the hit (t20: ms until 20 dB under the peak),
//    its tail (share of the energy later than 120 ms after the peak) and its hiss (brightness) - water and mud slosh
//    on long and hissy, a dry step is a short thud - and how close it is to the water steps (wet: 0 dry .. 1 like water);
//  * the new recordings in Audio/BackGroundSounds (breaths, jumps): length and where their separate sounds start.
public static class FootstepSurvey
{
    const string TerrainPath = "Assets/_Project/Scenes/Man's Land/MansLand_Terrain.asset";
    const string Bg = "Assets/ThirdParty/AssetsFromThirdpartySites/Audio/BackGroundSounds";

    public struct Feat { public float len, t20, tail, hiss; }

    [MenuItem("Tools/NoMansLand/Audio/Footstep Survey")]
    public static void Run()
    {
        var sb = new StringBuilder();
        var cat = EnvCatalog.I;
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
        if (td != null)
        {
            var layers = td.terrainLayers;
            int w = td.alphamapWidth, h = td.alphamapHeight, L = td.alphamapLayers;
            var a = td.GetAlphamaps(0, 0, w, h);
            var share = new double[L]; double tot = 0;
            for (int z = 0; z < h; z += 2)
                for (int x = 0; x < w; x += 2)
                {
                    int best = 0; float bw = -1f;
                    for (int i = 0; i < L; i++) if (a[z, x, i] > bw) { bw = a[z, x, i]; best = i; }
                    share[best]++; tot++;
                }
            sb.AppendLine($"terrain {td.size} alphamap {w}x{h}, {L} layers (share = where it is the strongest paint):");
            for (int i = 0; i < L; i++)
            {
                var ly = layers[i];
                sb.AppendLine($"  {i,2} {(ly != null ? ly.name : "-"),-34} tex {(ly != null && ly.diffuseTexture != null ? ly.diffuseTexture.name : "-"),-34} {share[i] / tot * 100,5:0.0}%  -> {Footsteps.LayerSurface(ly)}");
            }
        }
        else sb.AppendLine("terrain data not found at " + TerrainPath);

        if (cat != null)
        {
            var water = Footsteps.ClipsFor(cat, Footsteps.Surface.Water).Select(Measure).Where(f => f.len > 0f).ToList();
            Feat wm = Mean(water);
            var dry = new List<Feat>();
            foreach (var s in new[] { Footsteps.Surface.Concrete, Footsteps.Surface.Wood, Footsteps.Surface.Stone })
                dry.AddRange(Footsteps.ClipsFor(cat, s).Select(Measure).Where(f => f.len > 0f));
            Feat dm = Mean(dry);
            sb.AppendLine();
            sb.AppendLine($"water steps mean: t20 {wm.t20 * 1000:0} ms tail {wm.tail:0.00} hiss {wm.hiss:0.00};  dry (concrete/wood/stone) mean: t20 {dm.t20 * 1000:0} ms tail {dm.tail:0.00} hiss {dm.hiss:0.00}");
            foreach (Footsteps.Surface s in System.Enum.GetValues(typeof(Footsteps.Surface)))
            {
                var list = Footsteps.ClipsFor(cat, s);
                sb.AppendLine();
                sb.AppendLine($"== {s}: {(list != null ? list.Length : 0)} clips");
                if (list == null) continue;
                foreach (var c in list)
                {
                    var f = Measure(c);
                    sb.AppendLine($"   wet {Wet(f, wm, dm):0.00}  len {f.len * 1000,5:0} ms  t20 {f.t20 * 1000,4:0} ms  tail {f.tail:0.00}  hiss {f.hiss:0.00}  {Path.GetFileName(AssetDatabase.GetAssetPath(c))}");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine("BackGroundSounds (breath / jump / pain):");
        foreach (var p in Directory.GetFiles(Bg, "*.wav").Select(x => x.Replace('\\', '/')).Where(x => Has(x, "breath", "jump", "pain", "landing")).OrderBy(x => x))
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            if (c == null) continue;
            var imp = (AudioImporter)AssetImporter.GetAtPath(p);
            sb.AppendLine($"  {Path.GetFileName(p)}: {c.length:0.00} s, {c.channels} ch, {c.frequency} Hz, load {imp.defaultSampleSettings.loadType}; sounds start at {Onsets(c)}");
        }

        Directory.CreateDirectory("Library/MansLandCmd");
        File.WriteAllText("Library/MansLandCmd/steps_survey.txt", sb.ToString());
        Debug.Log("[StepSurvey] written: Library/MansLandCmd/steps_survey.txt");
    }

    static bool Has(string s, params string[] k) { s = s.ToLowerInvariant(); return k.Any(s.Contains); }

    // 0 = like the dry steps, 1 = like the water steps (each feature scaled between the two means)
    static float Wet(Feat f, Feat w, Feat d)
    {
        float P(float v, float dv, float wv) => Mathf.Abs(wv - dv) < 1e-4f ? 0f : Mathf.Clamp01((v - dv) / (wv - dv));
        return (P(f.t20, d.t20, w.t20) + P(f.tail, d.tail, w.tail) + P(f.hiss, d.hiss, w.hiss)) / 3f;
    }

    static Feat Mean(List<Feat> l)
    {
        if (l.Count == 0) return default;
        return new Feat { len = l.Average(x => x.len), t20 = l.Average(x => x.t20), tail = l.Average(x => x.tail), hiss = l.Average(x => x.hiss) };
    }

    public static float[] Mono(AudioClip c)
    {
        if (c == null) return null;
        if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData();
        var d = new float[c.samples * c.channels];
        if (!c.GetData(d, 0)) return null;
        if (c.channels == 1) return d;
        var m = new float[c.samples];
        for (int i = 0; i < m.Length; i++) { float s = 0f; for (int k = 0; k < c.channels; k++) s += d[i * c.channels + k]; m[i] = s / c.channels; }
        return m;
    }

    public static Feat Measure(AudioClip c)
    {
        var m = Mono(c);
        if (m == null || m.Length < 64) return default;
        int rate = c.frequency, win = Mathf.Max(16, rate / 100);
        int frames = m.Length / win;
        if (frames < 2) return default;
        var e = new float[frames];
        double total = 0, diff = 0, abs = 0;
        for (int k = 0; k < frames; k++)
        {
            double s = 0;
            for (int j = 0; j < win; j++) { float v = m[k * win + j]; s += v * v; }
            e[k] = (float)s; total += s;
        }
        for (int i = 1; i < m.Length; i++) { diff += Mathf.Abs(m[i] - m[i - 1]); abs += Mathf.Abs(m[i]); }
        int pk = 0; for (int k = 1; k < frames; k++) if (e[k] > e[pk]) pk = k;
        int end = pk; for (int k = pk; k < frames; k++) if (e[k] > e[pk] * 0.01f) end = k;     // last frame above -20 dB
        double after = 0; for (int k = pk + 12; k < frames; k++) after += e[k];
        return new Feat { len = c.length, t20 = (end - pk + 1) * win / (float)rate, tail = (float)(after / (total + 1e-9)), hiss = (float)(diff / (abs + 1e-9)) };
    }

    // where separate sounds begin (seconds): 10 ms energy rising well above the 300 ms before it
    public static string Onsets(AudioClip c)
    {
        var m = Mono(c);
        if (m == null) return "(no data)";
        int rate = c.frequency, win = rate / 100, frames = m.Length / Mathf.Max(1, win);
        var e = new float[frames];
        for (int k = 0; k < frames; k++) { double s = 0; for (int j = 0; j < win; j++) { float v = m[k * win + j]; s += v * v; } e[k] = Mathf.Sqrt((float)(s / win)); }
        float peak = e.Length > 0 ? e.Max() : 0f;
        var on = new List<string>(); int last = -999;
        for (int k = 30; k < frames; k++)
        {
            float bg = 0f; for (int j = k - 30; j < k; j++) bg += e[j]; bg = bg / 30f + 1e-5f;
            if (e[k] > 0.15f * peak && e[k] / bg > 2.5f && k - last > 25) { on.Add($"{k / 100f:0.00}({e[k] / peak:0.0})"); last = k; }
        }
        return on.Count == 0 ? "-" : string.Join(" ", on.Take(24));
    }
}
