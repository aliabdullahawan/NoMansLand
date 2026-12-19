using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

// The look of every menu, taken from the reference screens (Game UI folder): dark blue-grey panels, warm off-white text,
// one beige-gold accent for focus and the chosen tab ("[ GRAPHICS ]"), thin 1-pixel frames, tall narrow capitals
// (Barlow Condensed). Built from code with uGUI so it runs the same on PC and phones.
public static class Ui
{
    // ---------------------------------------------------------------- colours
    public static readonly Color Shade = new Color32(9, 12, 15, 200);          // behind panels over pictures
    public static readonly Color Panel = new Color32(20, 25, 30, 228);
    public static readonly Color PanelHead = new Color32(29, 35, 41, 240);
    public static readonly Color Row = new Color32(31, 37, 43, 215);
    public static readonly Color RowAlt = new Color32(27, 33, 39, 215);
    public static readonly Color RowFocus = new Color32(45, 51, 54, 240);
    public static readonly Color Line = new Color32(74, 84, 93, 255);
    public static readonly Color LineSoft = new Color32(50, 58, 66, 255);
    public static readonly Color Gold = new Color32(208, 186, 128, 255);
    public static readonly Color GoldDim = new Color32(150, 133, 90, 255);
    public static readonly Color GoldFill = new Color32(208, 186, 128, 46);
    public static readonly Color Cream = new Color32(222, 208, 165, 255);       // the filled main button
    public static readonly Color Text = new Color32(228, 226, 219, 255);
    public static readonly Color Text2 = new Color32(160, 167, 172, 255);
    public static readonly Color Text3 = new Color32(106, 114, 120, 255);
    public static readonly Color Ink = new Color32(18, 20, 22, 255);           // text on the cream button
    public static readonly Color Good = new Color32(128, 196, 116, 255);
    public static readonly Color Warn = new Color32(226, 172, 78, 255);
    public static readonly Color Bad = new Color32(214, 98, 82, 255);
    public static readonly Color Red = new Color32(196, 74, 62, 255);
    public static readonly Color Blue = new Color32(78, 128, 196, 255);

    public static Color A(Color c, float a) { c.a = a; return c; }
    /// <summary>The release shown on the menus (the git tag).</summary>
    public const string Version = "0.8";

    // ---------------------------------------------------------------- fonts (runtime SDF atlases from the Barlow Condensed files)
    static TMP_FontAsset _reg, _med, _semi, _bold;
    public static TMP_FontAsset Regular => _reg ??= MakeFont("BarlowCondensed-Regular");
    public static TMP_FontAsset Medium => _med ??= MakeFont("BarlowCondensed-Medium");
    public static TMP_FontAsset Semi => _semi ??= MakeFont("BarlowCondensed-SemiBold");
    public static TMP_FontAsset Bold => _bold ??= MakeFont("BarlowCondensed-Bold");

    static TMP_FontAsset MakeFont(string file)
    {
        var f = Resources.Load<Font>("Fonts/" + file);
        if (f == null) { Debug.LogWarning("[Ui] font missing: " + file); return TMP_Settings.defaultFontAsset; }
        var a = TMP_FontAsset.CreateFontAsset(f, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        a.name = file;
        a.TryAddCharacters("\u2026\u2022\u2014");      // "…" for cut text, "•" and "—" used in the menus
        if (TMP_Settings.defaultFontAsset != null) a.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
        return a;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _reg = _med = _semi = _bold = null; }

    // ---------------------------------------------------------------- building blocks
    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    /// <summary>Stretch to the parent with insets (left, top, right, bottom).</summary>
    public static RectTransform Fill(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        return rt;
    }

    /// <summary>Place by the parent's top-left corner: x right, y down, in reference pixels (1920 x 1080).</summary>
    public static RectTransform At(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    /// <summary>Place by another corner / point of the parent (anchor 0..1), offset in pixels, pivot = anchor.</summary>
    public static RectTransform Pin(RectTransform rt, Vector2 anchor, Vector2 offset, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor;
        rt.anchoredPosition = offset; rt.sizeDelta = size;
        return rt;
    }

    public static Image Img(Transform parent, Color c, Sprite s = null, string name = "Img")
    {
        var rt = Rect(name, parent);
        var im = rt.gameObject.AddComponent<Image>();
        im.sprite = s; im.color = c;
        im.type = s != null && s.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        im.raycastTarget = false;
        return im;
    }

    /// <summary>A 1-pixel frame around the parent.</summary>
    public static Image Frame(Transform parent, Color c, float inset = 0f)
    {
        var im = Img(parent, c, Art.Frame, "Frame");
        Fill(im.rectTransform, inset, inset, inset, inset);
        return im;
    }

    public static TextMeshProUGUI Label(Transform parent, string text, float size, TMP_FontAsset font, Color c,
                                        TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, string name = "Text")
    {
        var rt = Rect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font; t.fontSize = size; t.color = c; t.alignment = align;
        t.text = text; t.raycastTarget = false;
        // Overflow: TMP's Ellipsis / Truncate hide a whole line when the box is a little lower than the line (1.2 x size)
        t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
        t.characterSpacing = 1f;
        return t;
    }

    /// <summary>A soft dark shadow under the letters, for text straight on a picture.</summary>
    public static TextMeshProUGUI Shadow(TextMeshProUGUI t, float strength = 0.75f)
    {
        var m = t.fontMaterial;                  // an own copy for this label
        m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        m.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, strength));
        m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.35f);
        m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.45f);
        m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.25f);
        m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.5f);
        return t;
    }

    /// <summary>Panel with the reference's header strip ("VOLUME MIXER"): returns the body under the strip.</summary>
    public static RectTransform Section(RectTransform parent, string title, float x, float y, float w, float h, float head = 48f)
    {
        var box = At(Rect("Section " + title, parent), x, y, w, h);
        Fill(Img(box, Panel, null, "Bg").rectTransform);
        Frame(box, LineSoft);
        if (!string.IsNullOrEmpty(title))
        {
            var strip = At(Rect("Head", box), 1, 1, w - 2, head);
            Fill(Img(strip, PanelHead, null, "Bg").rectTransform);
            var t = Label(strip, title, 25f, Semi, Text);
            Fill(t.rectTransform, 22, 0, 12, 0);
            var line = Img(box, LineSoft, null, "Rule");
            At(line.rectTransform, 1, head + 1, w - 2, 1);
        }
        var body = At(Rect("Body", box), 0, string.IsNullOrEmpty(title) ? 0 : head + 2, w, h - (string.IsNullOrEmpty(title) ? 0 : head + 2));
        return body;
    }

    /// <summary>Vertical scrolling list (rows stack from the top). Returns the content to add rows to.</summary>
    public static RectTransform List(RectTransform parent, float pad = 12f, float gap = 4f)
    {
        var view = Fill(Rect("List", parent), pad, pad, pad, pad);
        var sr = view.gameObject.AddComponent<ScrollRect>();
        sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40f;
        view.gameObject.AddComponent<RectMask2D>();
        var bg = view.gameObject.AddComponent<Image>(); bg.color = new Color(0, 0, 0, 0);      // catches the wheel
        var content = Rect("Content", view);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = gap; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
        var fit = content.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.content = content; sr.viewport = view;
        return content;
    }

    public static LayoutElement Height(Component c, float h)
    {
        if (!c.TryGetComponent(out LayoutElement le)) le = c.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = h;
        return le;
    }

    /// <summary>A straight thin line between two points of the parent (top-left based, pixels).</summary>
    public static Image Wire(RectTransform parent, Vector2 a, Vector2 b, Color c, float width = 1.5f)
    {
        var im = Img(parent, c, null, "Wire");
        var rt = im.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0f, 0.5f);
        Vector2 pa = new Vector2(a.x, -a.y), pb = new Vector2(b.x, -b.y);
        rt.anchoredPosition = pa;
        rt.sizeDelta = new Vector2((pb - pa).magnitude, width);
        rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(pb.y - pa.y, pb.x - pa.x) * Mathf.Rad2Deg);
        return im;
    }

    public static string Pct(float v) => "[ " + Mathf.RoundToInt(v * 100f) + "% ]";

    /// <summary>
    /// The slate-blue background of the menu pages: a dark wash (alpha lets the 3D scene show through a little), a soft
    /// top light, the faint grid, the vignette and small "+" marks near the corners. Lighter at the lowest graphics levels.
    /// </summary>
    public static RectTransform Backdrop(RectTransform parent, float alpha = 0.93f)
    {
        var root = Fill(Rect("Backdrop", parent));
        var bg = Img(root, new Color(0.058f, 0.078f, 0.098f, alpha), null, "Wash"); Fill(bg.rectTransform);
        bg.raycastTarget = true;                                     // the page takes the clicks, not the world behind
        var top = Img(root, new Color(0.30f, 0.38f, 0.46f, 0.10f), Art.FadeUp, "TopLight");
        top.rectTransform.anchorMin = new Vector2(0, 0.35f); top.rectTransform.anchorMax = Vector2.one;
        top.rectTransform.offsetMin = top.rectTransform.offsetMax = Vector2.zero;
        top.rectTransform.localScale = new Vector3(1, -1, 1);
        if (SettingsApply.MenuRich)
        {
            var grid = Img(root, new Color(0.55f, 0.66f, 0.76f, 0.035f), Art.Grid, "Grid");
            grid.type = Image.Type.Tiled; grid.pixelsPerUnitMultiplier = 1f;
            Fill(grid.rectTransform);
            var vig = Img(root, new Color(0.01f, 0.015f, 0.02f, 0.75f), Art.Vignette, "Vignette"); Fill(vig.rectTransform);
        }
        foreach (var p in new[] { new Vector2(22, 22), new Vector2(1898, 22), new Vector2(22, 1058), new Vector2(1898, 1058) })
        {
            var c = Img(root, new Color(0.6f, 0.68f, 0.74f, 0.35f), Art.Corner, "Plus");
            c.rectTransform.anchorMin = c.rectTransform.anchorMax = new Vector2(p.x / 1920f, 1f - p.y / 1080f);
            c.rectTransform.sizeDelta = new Vector2(24, 24);
        }
        return root;
    }

    /// <summary>Page title row: "&lt; SETTINGS | NO MAN'S LAND v0.5". Returns the back button.</summary>
    public static UiSel Header(RectTransform parent, string title, System.Action back)
    {
        var row = At(Rect("Header", parent), 44, 26, 1200, 60);
        var arrow = Img(row, Text, Art.ChevronLeft, "Back");
        At(arrow.rectTransform, 0, 6, 48, 48);
        var t = Label(row, title, 44f, Semi, Text);
        At(t.rectTransform, 56, 0, 600, 60);
        t.characterSpacing = 2f;
        t.ForceMeshUpdate();
        float x = 56 + t.preferredWidth + 22;
        At(Img(row, LineSoft, null, "Div").rectTransform, x, 12, 2, 36);
        var g = Label(row, "NO MAN'S LAND", 40f, Semi, new Color32(170, 160, 128, 255));
        At(g.rectTransform, x + 22, 2, 420, 58);
        g.ForceMeshUpdate();
        var v = Label(row, "v" + Version + " // EARLY ACCESS", 13f, Medium, Text3);
        v.characterSpacing = 2f;
        At(v.rectTransform, x + 22 + g.preferredWidth + 14, 26, 240, 20);
        var hit = Img(row, new Color(0, 0, 0, 0), null, "Hit"); At(hit.rectTransform, 0, 0, x, 60);
        hit.raycastTarget = true;
        var s = hit.gameObject.AddComponent<UiSel>();
        s.targetGraphic = hit; s.silent = true;
        var n = s.navigation; n.mode = Navigation.Mode.None; s.navigation = n;
        s.onFocus = f => { arrow.color = f ? Gold : Text; };
        s.onClick = back;
        return s;
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// Sprites drawn in code (crisp at any size, nothing to import): frames, chevrons, check mark, controller glyphs,
// the faint blueprint grid behind menus and the line drawing of a controller.
public static class Art
{
    static Sprite _white, _frame, _frame2, _chevL, _chevR, _chevD, _check, _ring, _disc, _cross, _square, _tri, _circleSym, _pill, _key, _grid, _fadeUp, _fadeRight, _vignette, _pad, _corner, _dot;

    public static Sprite White => _white ??= Make(4, 4, (x, y) => 1f, Vector4.zero, "White");
    public static Sprite Frame => _frame ??= Make(16, 16, (x, y) => x < 1 || y < 1 || x >= 15 || y >= 15 ? 1f : 0f, new Vector4(2, 2, 2, 2), "Frame", FilterMode.Point);
    /// <summary>Two-pixel frame (focused key box, chosen tab).</summary>
    public static Sprite Frame2 => _frame2 ??= Make(16, 16, (x, y) => x < 2 || y < 2 || x >= 14 || y >= 14 ? 1f : 0f, new Vector4(3, 3, 3, 3), "Frame2", FilterMode.Point);
    public static Sprite ChevronLeft => _chevL ??= Sdf(48, 48, (x, y) => Stroke(Poly(x, y, new[] { new Vector2(0.62f, 0.2f), new Vector2(0.36f, 0.5f), new Vector2(0.62f, 0.8f) }), 0.045f), "ChevL");
    public static Sprite ChevronRight => _chevR ??= Sdf(48, 48, (x, y) => Stroke(Poly(x, y, new[] { new Vector2(0.38f, 0.2f), new Vector2(0.64f, 0.5f), new Vector2(0.38f, 0.8f) }), 0.045f), "ChevR");
    public static Sprite ChevronDown => _chevD ??= Sdf(48, 48, (x, y) => Stroke(Poly(x, y, new[] { new Vector2(0.22f, 0.62f), new Vector2(0.5f, 0.36f), new Vector2(0.78f, 0.62f) }), 0.045f), "ChevD");
    public static Sprite Check => _check ??= Sdf(48, 48, (x, y) => Mathf.Min(Stroke(Seg(x, y, new Vector2(0.24f, 0.24f), new Vector2(0.76f, 0.76f)), 0.05f), Stroke(Seg(x, y, new Vector2(0.24f, 0.76f), new Vector2(0.76f, 0.24f)), 0.05f)), "Check");
    public static Sprite Ring => _ring ??= Sdf(64, 64, (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.44f) - 0.035f, "Ring");
    public static Sprite Disc => _disc ??= Sdf(64, 64, (x, y) => Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.46f, "Disc");
    // map marks: a filled diamond (your mark) and an arrow pointing up (you)
    static Sprite _diamond, _arrow;
    public static Sprite Diamond => _diamond ??= Sdf(48, 48, (x, y) => (Mathf.Abs(x - 0.5f) + Mathf.Abs(y - 0.5f)) * 0.7071f - 0.3f, "Diamond");
    public static Sprite Arrow => _arrow ??= Sdf(48, 48, (x, y) => Mathf.Min(
        Convex(x, y, new[] { new Vector2(0.5f, 0.94f), new Vector2(0.14f, 0.08f), new Vector2(0.5f, 0.3f) }),
        Convex(x, y, new[] { new Vector2(0.5f, 0.94f), new Vector2(0.5f, 0.3f), new Vector2(0.86f, 0.08f) })), "Arrow");
    // signed distance (about) to a convex polygon: negative inside
    static float Convex(float x, float y, Vector2[] p)
    {
        Vector2 c = Vector2.zero; foreach (var v in p) c += v; c /= p.Length;
        float d = -9f;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Length];
            Vector2 n = new Vector2(b.y - a.y, a.x - b.x).normalized;
            if (Vector2.Dot(n, c - a) > 0f) n = -n;                // outward
            d = Mathf.Max(d, Vector2.Dot(n, new Vector2(x, y) - a));
        }
        return d;
    }
    // scoreboard team marks: a shield outline with two rank chevrons (BLUE) or a spearhead (RED)
    static Sprite _blueMark, _redMark;
    static readonly Vector2[] ShieldPts = { new Vector2(0.2f, 0.88f), new Vector2(0.8f, 0.88f), new Vector2(0.8f, 0.5f), new Vector2(0.5f, 0.1f), new Vector2(0.2f, 0.5f), new Vector2(0.2f, 0.88f) };
    public static Sprite BlueMark => _blueMark ??= Sdf(96, 96, (x, y) => Mathf.Min(Stroke(Poly(x, y, ShieldPts), 0.028f), Mathf.Min(
        Stroke(Poly(x, y, new[] { new Vector2(0.34f, 0.71f), new Vector2(0.5f, 0.58f), new Vector2(0.66f, 0.71f) }), 0.04f),
        Stroke(Poly(x, y, new[] { new Vector2(0.34f, 0.52f), new Vector2(0.5f, 0.39f), new Vector2(0.66f, 0.52f) }), 0.04f))), "BlueMark");
    public static Sprite RedMark => _redMark ??= Sdf(96, 96, (x, y) => Mathf.Min(Stroke(Poly(x, y, ShieldPts), 0.028f), Mathf.Min(
        Convex(x, y, new[] { new Vector2(0.5f, 0.76f), new Vector2(0.37f, 0.33f), new Vector2(0.5f, 0.44f) }),
        Convex(x, y, new[] { new Vector2(0.5f, 0.76f), new Vector2(0.5f, 0.44f), new Vector2(0.63f, 0.33f) }))), "RedMark");
    public static Sprite Dot => _dot ??= Sdf(32, 32, (x, y) => Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.3f, "Dot");
    // large and sharp, for the touch buttons (up to ~300 px on a phone)
    static Sprite _bigDisc, _bigRing, _bigRingThin;
    public static Sprite BigDisc => _bigDisc ??= Sdf(192, 192, (x, y) => Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.48f, "BigDisc");
    public static Sprite BigRing => _bigRing ??= Sdf(192, 192, (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.47f) - 0.012f, "BigRing");
    public static Sprite BigRingThin => _bigRingThin ??= Sdf(192, 192, (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.48f) - 0.006f, "BigRingThin");
    // PlayStation face-button symbols
    public static Sprite Cross => _cross ??= Sdf(64, 64, (x, y) => Mathf.Min(Stroke(Seg(x, y, new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f)), 0.045f), Stroke(Seg(x, y, new Vector2(0.3f, 0.7f), new Vector2(0.7f, 0.3f)), 0.045f)), "Cross");
    public static Sprite Square => _square ??= Sdf(64, 64, (x, y) => Mathf.Abs(Box(x - 0.5f, y - 0.5f, 0.2f, 0.2f)) - 0.035f, "Square");
    public static Sprite Triangle => _tri ??= Sdf(64, 64, (x, y) => Stroke(Poly(x, y, new[] { new Vector2(0.27f, 0.33f), new Vector2(0.5f, 0.74f), new Vector2(0.73f, 0.33f), new Vector2(0.27f, 0.33f) }), 0.035f), "Tri");
    public static Sprite CircleSymbol => _circleSym ??= Sdf(64, 64, (x, y) => Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) - 0.21f) - 0.035f, "CircleSym");
    /// <summary>Rounded outline for shoulder / trigger / menu buttons (sliced).</summary>
    public static Sprite Pill => _pill ??= Sdf(64, 40, (x, y) => Mathf.Abs(RoundBox(x * 64f - 32f, y * 40f - 20f, 29f, 17f, 10f)) - 1.6f, "Pill", new Vector4(16, 16, 16, 16), 40f);
    /// <summary>Keyboard key cap outline (sliced).</summary>
    public static Sprite Key => _key ??= Sdf(48, 48, (x, y) => Mathf.Abs(RoundBox(x * 48f - 24f, y * 48f - 24f, 21f, 21f, 4f)) - 1.4f, "Key", new Vector4(10, 10, 10, 10), 48f);
    /// <summary>Little "+" marks in the corners, as on the reference screens.</summary>
    public static Sprite Corner => _corner ??= Make(24, 24, (x, y) => (x == 11 || x == 12) && y > 4 && y < 19 || (y == 11 || y == 12) && x > 4 && x < 19 ? 1f : 0f, Vector4.zero, "Corner", FilterMode.Point);

    /// <summary>Faint blueprint grid (tiled).</summary>
    public static Sprite Grid => _grid ??= Make(128, 128, (x, y) => x == 0 || y == 0 ? 0.55f : (x % 32 == 0 && y % 32 == 0) ? 0.35f : 0f, Vector4.zero, "Grid", FilterMode.Bilinear, TextureWrapMode.Repeat);
    /// <summary>Opaque in the middle, soft edges (sliced: the 24-pixel fade keeps its size). Covers text painted into the
    /// menu pictures so live text can go on top without a hard box.</summary>
    public static Sprite SoftBox => _softBox ??= Make(64, 64, (x, y) =>
    {
        float d = Mathf.Min(Mathf.Min(x, 63 - x), Mathf.Min(y, 63 - y)) / 24f;
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d));
    }, new Vector4(25, 25, 25, 25), "SoftBox");
    static Sprite _softBox;
    /// <summary>Transparent at the top to opaque at the bottom.</summary>
    public static Sprite FadeUp => _fadeUp ??= Make(4, 256, (x, y) => Mathf.SmoothStep(1f, 0f, y / 255f), Vector4.zero, "FadeUp");
    /// <summary>Opaque at the left to transparent at the right.</summary>
    public static Sprite FadeRight => _fadeRight ??= Make(256, 4, (x, y) => Mathf.SmoothStep(1f, 0f, x / 255f), Vector4.zero, "FadeRight");
    public static Sprite Vignette => _vignette ??= Make(256, 144, (x, y) =>
    {
        float dx = (x / 255f - 0.5f) * 2f, dy = (y / 143f - 0.5f) * 2f;
        return Mathf.Clamp01(Mathf.Pow(Mathf.Sqrt(dx * dx * 0.8f + dy * dy) / 1.2f, 2.2f));
    }, Vector4.zero, "Vignette");

    /// <summary>Line drawings of a controller (white strokes on clear), 1000 x 560: PlayStation and Xbox layouts.</summary>
    public static Sprite PadPs => _pad ??= Sdf(1000, 560, (u, v) => PadShape(u, v, false), "PadPs", default, 100f, 2.2f, 500f);
    public static Sprite PadXbox => _padX ??= Sdf(1000, 560, (u, v) => PadShape(u, v, true), "PadXbox", default, 100f, 2.2f, 500f);
    static Sprite _padX;

    // where the controls sit on the drawing (x -1..1 across, y -0.56..0.56 up)
    public static Vector2 PadDpad(bool xbox) => xbox ? new Vector2(-0.2f, -0.1f) : new Vector2(-0.4f, 0.08f);
    public static Vector2 PadLeftStick(bool xbox) => xbox ? new Vector2(-0.4f, 0.08f) : new Vector2(-0.2f, -0.1f);
    public static Vector2 PadRightStick => new Vector2(0.2f, -0.1f);
    public static Vector2 PadFace => new Vector2(0.4f, 0.08f);
    public static Vector2 PadMenu(bool xbox, bool start) => xbox ? new Vector2(start ? 0.11f : -0.11f, 0.1f) : new Vector2(start ? 0.23f : -0.23f, 0.2f);

    static float PadShape(float u, float v, bool xbox)
    {
        // coordinates: x -1..1 across, y -0.56..0.56 up
        float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 1.12f;
        float body = RoundBox(x, y - 0.1f, 0.5f, 0.2f, 0.17f);
        float gl = Capsule(x, y, new Vector2(-0.42f, 0.02f), new Vector2(-0.58f, -0.36f), 0.15f);
        float gr = Capsule(x, y, new Vector2(0.42f, 0.02f), new Vector2(0.58f, -0.36f), 0.15f);
        float shape = SMin(SMin(body, gl, 0.09f), gr, 0.09f);
        float d = Mathf.Abs(shape) - 0.006f;
        // touch pad (PlayStation) or guide button (Xbox), sticks, d-pad, face buttons, shoulders, triggers, centre buttons
        if (!xbox) d = Mathf.Min(d, Mathf.Abs(RoundBox(x, y - 0.16f, 0.17f, 0.1f, 0.035f)) - 0.005f);
        else d = Mathf.Min(d, Mathf.Abs(Vector2.Distance(new Vector2(x, y), new Vector2(0f, 0.2f)) - 0.045f) - 0.005f);
        foreach (var sc in new[] { PadLeftStick(xbox), PadRightStick })
        {
            float r = Vector2.Distance(new Vector2(x, y), sc);
            d = Mathf.Min(d, Mathf.Abs(r - 0.085f) - 0.005f, Mathf.Abs(r - 0.055f) - 0.004f);
        }
        var dp = PadDpad(xbox);
        float px = x - dp.x, py = y - dp.y;
        d = Mathf.Min(d, Mathf.Abs(Mathf.Min(Box(px, py, 0.075f, 0.024f), Box(px, py, 0.024f, 0.075f))) - 0.004f);
        foreach (var o in new[] { new Vector2(0f, 0.07f), new Vector2(0.07f, 0f), new Vector2(0f, -0.07f), new Vector2(-0.07f, 0f) })
            d = Mathf.Min(d, Mathf.Abs(Vector2.Distance(new Vector2(x, y), PadFace + o) - 0.032f) - 0.004f);
        foreach (float sx in new[] { -1f, 1f })
        {
            d = Mathf.Min(d, Mathf.Abs(RoundBox(x - sx * 0.39f, y - 0.335f, 0.12f, 0.026f, 0.02f)) - 0.005f);
            d = Mathf.Min(d, Mathf.Abs(RoundBox(x - sx * 0.39f, y - 0.42f, 0.085f, 0.05f, 0.035f)) - 0.005f);
            var m = PadMenu(xbox, sx > 0);
            d = Mathf.Min(d, xbox ? Mathf.Abs(Vector2.Distance(new Vector2(x, y), m) - 0.022f) - 0.004f
                                 : Mathf.Abs(RoundBox(x - m.x, y - m.y, 0.018f, 0.03f, 0.012f)) - 0.004f);
        }
        return d;
    }

    // ---------------------------------------------------------------- drawing helpers (signed distances in texture units 0..1)
    static float Box(float x, float y, float hx, float hy)
    {
        float dx = Mathf.Abs(x) - hx, dy = Mathf.Abs(y) - hy;
        return new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f);
    }
    static float RoundBox(float x, float y, float hx, float hy, float r) => Box(x, y, hx - r, hy - r) - r;
    static float Capsule(float x, float y, Vector2 a, Vector2 b, float r) => Seg(x, y, a, b) - r;
    static float SMin(float a, float b, float k) { float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k); return Mathf.Lerp(b, a, h) - k * h * (1f - h); }
    static float Seg(float x, float y, Vector2 a, Vector2 b)
    {
        Vector2 p = new Vector2(x, y), pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
        return (pa - ba * h).magnitude;
    }
    static float Poly(float x, float y, Vector2[] pts)
    {
        float d = 9f;
        for (int i = 0; i < pts.Length - 1; i++) d = Mathf.Min(d, Seg(x, y, pts[i], pts[i + 1]));
        return d;
    }
    static float Stroke(float d, float half) => d - half;

    // distance field -> anti-aliased white sprite (soft = edge width in pixels)
    static Sprite Sdf(int w, int h, Func<float, float, float> dist, string name, Vector4 border = default, float ppu = 100f, float soft = 1.2f, float pxScale = 0f)
    {
        float scale = pxScale > 0f ? pxScale : Mathf.Max(w, h);
        return Make(w, h, (x, y) =>
        {
            float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
            float d = dist(u, v);
            float px = d * scale;
            return Mathf.Clamp01(0.5f - px / soft);
        }, border, name, FilterMode.Bilinear, TextureWrapMode.Clamp, ppu);
    }

    static Sprite Make(int w, int h, Func<int, int, float> alpha, Vector4 border, string name,
                       FilterMode filter = FilterMode.Bilinear, TextureWrapMode wrap = TextureWrapMode.Clamp, float ppu = 100f)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, filterMode = filter, wrapMode = wrap };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x, y)) * 255f));
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect, border);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _white = _frame = _frame2 = _chevL = _chevR = _chevD = _check = _ring = _disc = _cross = _square = _tri = _circleSym = _pill = _key = _grid = _fadeUp = _fadeRight = _vignette = _pad = _corner = _dot = _padX = null;
    }
}
