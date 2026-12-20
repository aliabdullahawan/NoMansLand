using System;
using UnityEngine;
using UnityEngine.UI;

// Live picture of the crosshair on the Settings > CROSSHAIR page. It paints the settings being edited into a small
// texture (1 texel = 1 screen pixel at 1080p, shown 2x): the dynamic style breathes open and closed, and a hit
// flashes every two seconds so the hit colour and hit marker can be seen.
public class CrosshairPreview : MonoBehaviour
{
    const int Size = 120;
    Func<SettingsData> _data;
    bool _shotgun;
    Texture2D _tex;
    Color32[] _px;
    static readonly Color32 Bg = new Color32(52, 60, 58, 255), Bg2 = new Color32(70, 78, 72, 255);

    public static void Make(RectTransform parent, float x, float y, string title, bool shotgun, Func<SettingsData> data)
    {
        var box = Ui.At(Ui.Rect("Preview " + title, parent), x, y, Size * 2, Size * 2 + 30);
        var img = Ui.At(Ui.Rect("Image", box), 0, 0, Size * 2, Size * 2).gameObject.AddComponent<RawImage>();
        var p = img.gameObject.AddComponent<CrosshairPreview>();
        p._data = data; p._shotgun = shotgun;
        p._tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        p._px = new Color32[Size * Size];
        img.texture = p._tex;
        var t = Ui.Label(box, title, 18f, Ui.Semi, Ui.Text);
        Ui.At(t.rectTransform, 0, Size * 2 + 4, Size * 2, 26);
        t.alignment = TMPro.TextAlignmentOptions.Center;
        p.Paint();
    }

    void OnDestroy() { if (_tex != null) Destroy(_tex); }

    void Update() => Paint();

    void Paint()
    {
        var d = _data?.Invoke();
        if (d == null) return;
        // background: a soft two-tone ground so light and dark colours both read
        for (int y = 0; y < Size; y++) { var c = y < Size / 2 ? Bg : Bg2; for (int x = 0; x < Size; x++) _px[y * Size + x] = c; }

        var cols = SettingsApply.CrossColors;
        Color col = cols[Mathf.Clamp(d.crosshairColor, 0, cols.Length - 1)];
        col.a = 0.95f * Mathf.Clamp01(d.crosshairOpacity);
        float tm = Time.unscaledTime;
        float hit = Mathf.Clamp01(1f - (tm % 2f) / 0.22f);                     // a hit every 2 s
        if (d.hitColorOn && hit > 0f) { var h = cols[Mathf.Clamp(d.hitColor, 0, cols.Length - 1)]; col = new Color(h.r, h.g, h.b, col.a); }

        float c0 = Size * 0.5f;
        float t = Mathf.Max(1f, Mathf.Round(d.crossThickness)), len = Mathf.Round(d.crossLength);
        float gap = d.crossGap;
        if (d.crossDynamic) gap += (Mathf.Sin(tm * 2.2f) * 0.5f + 0.5f) * 9f;            // moving / spraying
        gap = Mathf.Round(gap);

        for (int pass = d.crossOutline ? 0 : 1; pass < 2; pass++)
        {
            float o = pass == 0 ? 1f : 0f;
            Color pc = pass == 0 ? new Color(0f, 0f, 0f, 0.6f) : col;
            if (_shotgun && d.shotgunCircle)
            {
                float r = Mathf.Max(gap + len * 0.5f, 6f);
                int seg = Mathf.Clamp(Mathf.RoundToInt(r * 0.8f), 24, 96);
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    Box(c0 + Mathf.Cos(a) * r - t * 0.5f - o, c0 + Mathf.Sin(a) * r - t * 0.5f - o, t + 2 * o, t + 2 * o, pc);
                }
                Box(c0 - t * 0.5f - o, c0 - t * 0.5f - o, t + 2 * o, t + 2 * o, pc);
            }
            else
            {
                Box(c0 - t * 0.5f - o, c0 - gap - len - o, t + 2 * o, len + 2 * o, pc);
                Box(c0 - t * 0.5f - o, c0 + gap - o, t + 2 * o, len + 2 * o, pc);
                Box(c0 - gap - len - o, c0 - t * 0.5f - o, len + 2 * o, t + 2 * o, pc);
                Box(c0 + gap - o, c0 - t * 0.5f - o, len + 2 * o, t + 2 * o, pc);
                if (d.crossDot) Box(c0 - t * 0.5f - o, c0 - t * 0.5f - o, t + 2 * o, t + 2 * o, pc);
            }
        }

        // hit marker: the same four diagonal strokes as in the match
        if (d.hitMarker && hit > 0f)
        {
            float inner = Mathf.Max(gap, d.crossGap) + t * 2f + (1f - hit) * 4f;
            float mlen = Mathf.Round(d.crossLength * 2.4f + 8f), mt = Mathf.Max(2f, Mathf.Round(d.crossThickness * 1.3f));
            var mc = new Color(col.r, col.g, col.b, col.a * Mathf.Sqrt(hit));
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                for (float s = inner; s < inner + mlen; s += 0.5f)
                    Box(c0 + dir.x * s - mt * 0.5f, c0 + dir.y * s - mt * 0.5f, mt, mt, mc);
            }
        }
        _tex.SetPixels32(_px);
        _tex.Apply(false);
    }

    // fill a rectangle given in top-down pixels, blending over the background
    void Box(float x, float y, float w, float h, Color c)
    {
        int x0 = Mathf.Max(0, Mathf.RoundToInt(x)), x1 = Mathf.Min(Size, Mathf.RoundToInt(x + w));
        int y0 = Mathf.Max(0, Mathf.RoundToInt(y)), y1 = Mathf.Min(Size, Mathf.RoundToInt(y + h));
        for (int yy = y0; yy < y1; yy++)
        {
            int row = (Size - 1 - yy) * Size;                 // texture rows go bottom-up
            for (int xx = x0; xx < x1; xx++)
            {
                Color b = _px[row + xx];
                _px[row + xx] = Color.Lerp(b, new Color(c.r, c.g, c.b, 1f), c.a);
            }
        }
    }
}
