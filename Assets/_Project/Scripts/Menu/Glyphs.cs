using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Button and key icons drawn in code: keyboard key caps, mouse buttons, and the face / shoulder / trigger / stick /
// d-pad buttons of Xbox and PlayStation controllers (shapes and colours of the real pads, no logos).
public static class Glyphs
{
    static readonly Color XboxA = new Color32(106, 176, 76, 255), XboxB = new Color32(206, 76, 62, 255),
                          XboxX = new Color32(66, 130, 206, 255), XboxY = new Color32(222, 180, 58, 255);
    static readonly Color PsCross = new Color32(124, 150, 222, 255), PsCircle = new Color32(222, 92, 92, 255),
                          PsSquare = new Color32(214, 136, 186, 255), PsTriangle = new Color32(70, 190, 160, 255);

    /// <summary>
    /// Builds an icon inside 'parent' at x (left, centred vertically) and returns its width.
    /// token: an input path ("&lt;Gamepad&gt;/buttonSouth", "&lt;Keyboard&gt;/escape", "&lt;Mouse&gt;/leftButton") or plain key text ("ESC").
    /// </summary>
    public static float Make(RectTransform parent, string token, float h, float x)
    {
        if (string.IsNullOrEmpty(token)) return 0f;
        if (token.StartsWith("<Gamepad>/"))
        {
            var kind = GameInput.ShownPad;
            return Pad(parent, token.Substring(10), kind, h, x);
        }
        string text = token.StartsWith("<") ? GameInput.PathName(token, PadKind.None) : token;
        return Key(parent, text, h, x);
    }

    /// <summary>The icon for whatever an action is bound to on the device in use.</summary>
    public static float ForAct(RectTransform parent, Act a, float h, float x, int part = -1)
    {
        bool pad = GameInput.UsingPad;
        int i = GameInput.BindingIndex(a, pad, part);
        string path = i >= 0 ? GameInput.Action(a).bindings[i].effectivePath : "";
        if (string.IsNullOrEmpty(path)) return Key(parent, "—", h, x);
        if (a == Act.NextWeapon && !pad && path.StartsWith("<Mouse>/scroll")) return Key(parent, "WHEEL", h, x);
        return Make(parent, path, h, x);
    }

    static RectTransform Holder(RectTransform parent, float x, float w, float h)
    {
        var rt = Ui.Rect("Glyph", parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f); rt.pivot = new Vector2(0, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0); rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    static TextMeshProUGUI Text(RectTransform rt, string s, float size, Color c)
    {
        var t = Ui.Label(rt, s, size, Ui.Bold, c, TextAlignmentOptions.Center);
        Ui.Fill(t.rectTransform);
        t.characterSpacing = 0.5f;
        t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    /// <summary>A keyboard key cap with its name ("ESC", "SPACE", "MOUSE 1").</summary>
    public static float Key(RectTransform parent, string text, float h, float x)
    {
        float size = h * 0.56f;
        var probe = Ui.Label(parent, text, size, Ui.Bold, Color.white);
        probe.ForceMeshUpdate();
        float w = Mathf.Max(h, probe.preferredWidth + h * 0.62f);
        Object.Destroy(probe.gameObject);
        var rt = Holder(parent, x, w, h);
        var cap = Ui.Img(rt, new Color32(222, 220, 212, 255), Art.Key, "Cap"); Ui.Fill(cap.rectTransform);
        cap.pixelsPerUnitMultiplier = 48f / h * 0.9f;
        var fill = Ui.Img(rt, new Color32(26, 30, 34, 230), null, "Fill"); Ui.Fill(fill.rectTransform, 2, 2, 2, 2);
        fill.transform.SetAsFirstSibling();
        Text(rt, text, size, new Color32(232, 230, 222, 255));
        return w;
    }

    static float Pad(RectTransform parent, string c, PadKind kind, float h, float x)
    {
        bool ps = kind == PadKind.PlayStation;
        switch (c)
        {
            case "buttonSouth": return Face(parent, ps ? Art.Cross : null, ps ? "" : "A", ps ? PsCross : XboxA, h, x);
            case "buttonEast": return Face(parent, ps ? Art.CircleSymbol : null, ps ? "" : "B", ps ? PsCircle : XboxB, h, x);
            case "buttonWest": return Face(parent, ps ? Art.Square : null, ps ? "" : "X", ps ? PsSquare : XboxX, h, x);
            case "buttonNorth": return Face(parent, ps ? Art.Triangle : null, ps ? "" : "Y", ps ? PsTriangle : XboxY, h, x);
            case "leftShoulder": return Shoulder(parent, ps ? "L1" : "LB", h, x, false);
            case "rightShoulder": return Shoulder(parent, ps ? "R1" : "RB", h, x, false);
            case "leftTrigger": return Shoulder(parent, ps ? "L2" : "LT", h, x, true);
            case "rightTrigger": return Shoulder(parent, ps ? "R2" : "RT", h, x, true);
            case "leftStickPress": return Stick(parent, ps ? "L3" : "LS", h, x);
            case "rightStickPress": return Stick(parent, ps ? "R3" : "RS", h, x);
            case "leftStick": return Stick(parent, "L", h, x);
            case "rightStick": return Stick(parent, "R", h, x);
            case "start": return Shoulder(parent, ps ? "OPTIONS" : "MENU", h, x, false);
            case "select": return Shoulder(parent, ps ? "CREATE" : "VIEW", h, x, false);
            case "dpad/up": return Dpad(parent, 0, h, x);
            case "dpad/right": return Dpad(parent, 1, h, x);
            case "dpad/down": return Dpad(parent, 2, h, x);
            case "dpad/left": return Dpad(parent, 3, h, x);
            case "dpad": return Dpad(parent, -1, h, x);
        }
        return Key(parent, c.ToUpperInvariant(), h, x);
    }

    static float Face(RectTransform parent, Sprite symbol, string letter, Color col, float h, float x)
    {
        var rt = Holder(parent, x, h, h);
        var disc = Ui.Img(rt, new Color32(24, 27, 30, 240), Art.Disc, "Disc"); Ui.Fill(disc.rectTransform);
        var ring = Ui.Img(rt, new Color32(200, 200, 196, 255), Art.Ring, "Ring"); Ui.Fill(ring.rectTransform);
        if (symbol != null) { var s = Ui.Img(rt, col, symbol, "Sym"); Ui.Fill(s.rectTransform); }
        else Text(rt, letter, h * 0.6f, col);
        return h;
    }

    static float Shoulder(RectTransform parent, string label, float h, float x, bool trigger)
    {
        float size = h * (label.Length > 2 ? 0.44f : 0.52f);
        float w = Mathf.Max(h * 1.45f, label.Length * size * 0.62f + h * 0.7f);
        var rt = Holder(parent, x, w, h * (trigger ? 1f : 0.82f));
        var fill = Ui.Img(rt, new Color32(24, 27, 30, 240), null, "Fill"); Ui.Fill(fill.rectTransform, 2, 2, 2, 2);
        var pill = Ui.Img(rt, new Color32(200, 200, 196, 255), Art.Pill, "Pill"); Ui.Fill(pill.rectTransform);
        pill.pixelsPerUnitMultiplier = 40f / (h * 0.82f);
        if (trigger)
        {
            // triggers: a taller cap with the top rounded more (drawn as a darker band at the bottom)
            var band = Ui.Img(rt, new Color32(200, 200, 196, 90), null, "Band");
            var br = band.rectTransform; br.anchorMin = new Vector2(0.18f, 0.1f); br.anchorMax = new Vector2(0.82f, 0.1f); br.sizeDelta = new Vector2(0, 1.5f);
        }
        Text(rt, label, size, new Color32(232, 230, 222, 255));
        return w;
    }

    static float Stick(RectTransform parent, string label, float h, float x)
    {
        var rt = Holder(parent, x, h, h);
        var disc = Ui.Img(rt, new Color32(24, 27, 30, 240), Art.Disc, "Disc"); Ui.Fill(disc.rectTransform);
        var ring = Ui.Img(rt, new Color32(200, 200, 196, 255), Art.Ring, "Ring"); Ui.Fill(ring.rectTransform);
        var inner = Ui.Img(rt, new Color32(200, 200, 196, 120), Art.Ring, "Inner"); Ui.Fill(inner.rectTransform, h * 0.2f, h * 0.2f, h * 0.2f, h * 0.2f);
        Text(rt, label, h * 0.4f, new Color32(232, 230, 222, 255));
        return h;
    }

    // d-pad: a plus with the pressed direction lit (dir -1 = the whole pad)
    static float Dpad(RectTransform parent, int dir, float h, float x)
    {
        var rt = Holder(parent, x, h, h);
        float a = h * 0.34f, l = h * 0.5f;
        Color dim = new Color32(110, 112, 112, 255), lit = new Color32(236, 234, 226, 255);
        for (int i = 0; i < 4; i++)
        {
            var arm = Ui.Img(rt, i == dir || dir < 0 ? lit : dim, null, "Arm");
            var ar = arm.rectTransform; ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
            bool vert = i == 0 || i == 2;
            ar.sizeDelta = vert ? new Vector2(a, l * 0.92f) : new Vector2(l * 0.92f, a);
            float off = l * 0.5f;
            ar.anchoredPosition = i == 0 ? new Vector2(0, off) : i == 1 ? new Vector2(off, 0) : i == 2 ? new Vector2(0, -off) : new Vector2(-off, 0);
        }
        var mid = Ui.Img(rt, dim, null, "Mid"); var mr = mid.rectTransform; mr.anchorMin = mr.anchorMax = new Vector2(0.5f, 0.5f); mr.sizeDelta = new Vector2(a, a);
        return h;
    }
}
