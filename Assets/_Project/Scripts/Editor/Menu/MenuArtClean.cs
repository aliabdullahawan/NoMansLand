using System.IO;
using UnityEditor;
using UnityEngine;

// Takes the painted words out of the menu pictures (the boot picture says "LOADING SYSTEM KERNEL... 74%" etc.), so the
// screens can put their real text there. Inside each box it finds the thin light strokes (brighter than the picture
// around them: a grey "opening"), then fills them from the pixels around, ring by ring, and adds a little grain.
// Writes <name>Clean.jpg next to the original (the originals stay untouched).
public static class MenuArtClean
{
    const string Dir = "Assets/_Project/Resources/MenuArt/";

    // boxes in the 1344 x 756 picture, measured from the top left
    static readonly RectInt[] Boot =
    {
        new RectInt(540, 370, 262, 28),     // "VANGUARD STUDIOS PRESENTS"
        new RectInt(436, 516, 470, 62),     // the two subtitle lines
        new RectInt(552, 646, 240, 23),     // "LOADING SYSTEM KERNEL... 74%"
        new RectInt(452, 666, 440, 18),     // the painted loading bar (the real one is drawn there)
        new RectInt(570, 682, 210, 42),     // the three log lines
        new RectInt(36, 700, 300, 24),      // "BUILD ... | EARLY ACCESS SECTOR"
        new RectInt(1090, 700, 220, 24),    // "PRESS ANY KEY TO CONTINUE"
    };
    static readonly RectInt[] Notice =
    {
        new RectInt(2, 732, 140, 22),       // build id, bottom left
        new RectInt(1172, 732, 170, 22),    // client line, bottom right
    };

    [MenuItem("Tools/NoMansLand/UI/Clean Menu Pictures")]
    public static void Run()
    {
        Clean("BootBackground", "BootBackgroundClean", Boot);
        Clean("NoticeBackground", "NoticeBackgroundClean", Notice);
        AssetDatabase.Refresh();
        Debug.Log("[MenuArt] cleaned");
    }

    static void Clean(string src, string dst, RectInt[] boxes)
    {
        string path = Dir + src + ".jpg";
        if (!File.Exists(path)) { Debug.LogWarning("[MenuArt] missing " + path); return; }
        var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
        tex.LoadImage(File.ReadAllBytes(path));
        int W = tex.width, H = tex.height;
        var px = tex.GetPixels32();
        float sx = W / 1344f, sy = H / 756f;
        var rng = new System.Random(7);
        foreach (var b0 in boxes)
        {
            var b = new RectInt(Mathf.RoundToInt(b0.x * sx), Mathf.RoundToInt(b0.y * sy), Mathf.RoundToInt(b0.width * sx), Mathf.RoundToInt(b0.height * sy));
            Fill(px, W, H, b, rng);
        }
        tex.SetPixels32(px);
        File.WriteAllBytes(Dir + dst + ".jpg", tex.EncodeToJPG(93));
        Object.DestroyImmediate(tex);
    }

    static int Idx(int W, int H, int x, int yTop) => (H - 1 - yTop) * W + x;

    static void Fill(Color32[] px, int W, int H, RectInt box, System.Random rng)
    {
        const int R = 5, Pad = 12;
        int x0 = Mathf.Max(0, box.x - Pad), y0 = Mathf.Max(0, box.y - Pad);
        int x1 = Mathf.Min(W, box.xMax + Pad), y1 = Mathf.Min(H, box.yMax + Pad);
        int w = x1 - x0, h = y1 - y0;
        var L = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = px[Idx(W, H, x0 + x, y0 + y)];
                L[y * w + x] = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            }
        // grey opening: what the picture looks like without thin bright strokes
        var open = Filter(Filter(L, w, h, R, true), w, h, R, false);
        var mask = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int gx = x0 + x, gy = y0 + y;
                if (gx < box.x || gx >= box.xMax || gy < box.y || gy >= box.yMax) continue;
                mask[y * w + x] = L[y * w + x] - open[y * w + x] > 20f;
            }
        mask = Dilate(mask, w, h, 2);
        // fill ring by ring from the edge of each hole
        var col = new Vector3[w * h];
        var known = new bool[w * h];
        for (int i = 0; i < w * h; i++)
        {
            var c = px[Idx(W, H, x0 + i % w, y0 + i / w)];
            col[i] = new Vector3(c.r, c.g, c.b);
            known[i] = !mask[i];
        }
        var add = new System.Collections.Generic.List<(int, Vector3)>();
        for (int guard = 0; guard < 200; guard++)
        {
            add.Clear();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (known[i]) continue;
                    Vector3 s = Vector3.zero; float ws = 0f; int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            int j = yy * w + xx;
                            if (!known[j]) continue;
                            float k = dx == 0 || dy == 0 ? 1f : 0.7f;
                            s += col[j] * k; ws += k; n++;
                        }
                    if (n >= 2) add.Add((i, s / ws));
                }
            if (add.Count == 0) break;
            foreach (var (i, c) in add) { col[i] = c; known[i] = true; }
        }
        // soften the fill, then grain like the picture around it
        for (int pass = 0; pass < 2; pass++)
        {
            var copy = (Vector3[])col.Clone();
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    if (!mask[i]) continue;
                    Vector3 s = Vector3.zero;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) s += copy[(y + dy) * w + x + dx];
                    col[i] = s / 9f;
                }
        }
        for (int i = 0; i < w * h; i++)
        {
            if (!mask[i]) continue;
            float g = ((float)rng.NextDouble() + (float)rng.NextDouble() - 1f) * 7f;
            var c = col[i] + new Vector3(g, g, g);
            px[Idx(W, H, x0 + i % w, y0 + i / w)] = new Color32((byte)Mathf.Clamp(c.x, 0, 255), (byte)Mathf.Clamp(c.y, 0, 255), (byte)Mathf.Clamp(c.z, 0, 255), 255);
        }
    }

    // square min (erode) or max (dilate) filter, done as two 1-D passes
    static float[] Filter(float[] a, int w, int h, int r, bool min)
    {
        var t = new float[a.Length]; var o = new float[a.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = min ? float.MaxValue : float.MinValue;
                for (int k = Mathf.Max(0, x - r); k <= Mathf.Min(w - 1, x + r); k++) v = min ? Mathf.Min(v, a[y * w + k]) : Mathf.Max(v, a[y * w + k]);
                t[y * w + x] = v;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = min ? float.MaxValue : float.MinValue;
                for (int k = Mathf.Max(0, y - r); k <= Mathf.Min(h - 1, y + r); k++) v = min ? Mathf.Min(v, t[k * w + x]) : Mathf.Max(v, t[k * w + x]);
                o[y * w + x] = v;
            }
        return o;
    }

    static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var o = new bool[m.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!m[y * w + x]) continue;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < w && yy < h && dx * dx + dy * dy <= r * r + 1) o[yy * w + xx] = true;
                    }
            }
        return o;
    }
}
