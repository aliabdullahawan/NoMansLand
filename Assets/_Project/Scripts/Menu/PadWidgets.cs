using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Controller pieces of the Settings screen: the connection line, the live stick test and the button diagram.

// "● DUALSENSE CONTROLLER CONNECTED" / "NO CONTROLLER DETECTED" at the top right.
public class PadStatusLine : MonoBehaviour
{
    TextMeshProUGUI _t; Image _dot; string _last;
    void Start()
    {
        var rt = (RectTransform)transform;
        Ui.At(rt, 1170, 40, 700, 40);
        _dot = Ui.Img(rt, Ui.Good, Art.Dot, "Dot");
        Ui.Pin(_dot.rectTransform, new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(22, 22));
        _t = Ui.Label(rt, "", 18f, Ui.Semi, Ui.Text2, TextAlignmentOptions.MidlineRight);
        Ui.Fill(_t.rectTransform, 0, 0, 30, 0);
        _t.characterSpacing = 1.5f;
    }
    void Update()
    {
        var g = Gamepad.current;
        string s = g == null ? "NO CONTROLLER DETECTED — CONNECT ONE BY USB OR BLUETOOTH"
                 : !GameSettings.Data.controller ? GameInput.PadName(g).ToUpperInvariant() + " CONNECTED — SWITCHED OFF IN SETTINGS"
                 : GameInput.PadName(g).ToUpperInvariant() + " CONNECTED";
        if (s == _last) return;
        _last = s;
        _t.text = s;
        _dot.color = g == null ? Ui.Text3 : GameSettings.Data.controller ? Ui.Good : Ui.Warn;
    }
}

// Two stick circles with the dead zone drawn in, the raw position (grey) and what the game uses (gold); trigger bars.
public class StickTest : MonoBehaviour
{
    Func<SettingsData> _get;
    RectTransform[] _raw = new RectTransform[2], _used = new RectTransform[2], _dead = new RectTransform[2];
    RectTransform[] _trig = new RectTransform[2];
    TextMeshProUGUI[] _val = new TextMeshProUGUI[2];
    TextMeshProUGUI _none;
    const float R = 100f;

    public void Init(Func<SettingsData> get)
    {
        _get = get;
        var rt = (RectTransform)transform;
        var head = Ui.Label(rt, "STICK TEST", 19f, Ui.Semi, Ui.Text2); Ui.At(head.rectTransform, 8, 6, 400, 26);
        head.characterSpacing = 2f;
        for (int i = 0; i < 2; i++)
        {
            float cx = 210 + i * 440, cy = 150;
            var ring = Ui.Img(rt, Ui.Line, Art.Ring, "Ring"); Ui.At(ring.rectTransform, cx - R - 8, cy - R - 8, 2 * R + 16, 2 * R + 16);
            var cross1 = Ui.Img(rt, Ui.LineSoft, null, "H"); Ui.At(cross1.rectTransform, cx - R, cy, 2 * R, 1);
            var cross2 = Ui.Img(rt, Ui.LineSoft, null, "V"); Ui.At(cross2.rectTransform, cx, cy - R, 1, 2 * R);
            var dz = Ui.Img(rt, Ui.A(Ui.Warn, 0.22f), Art.Disc, "Dead"); _dead[i] = dz.rectTransform;
            _dead[i].anchorMin = _dead[i].anchorMax = new Vector2(0, 1); _dead[i].pivot = new Vector2(0.5f, 0.5f); _dead[i].anchoredPosition = new Vector2(cx, -cy);
            var raw = Ui.Img(rt, Ui.Text3, Art.Disc, "Raw"); _raw[i] = raw.rectTransform;
            _raw[i].anchorMin = _raw[i].anchorMax = new Vector2(0, 1); _raw[i].sizeDelta = new Vector2(14, 14);
            var used = Ui.Img(rt, Ui.Gold, Art.Disc, "Used"); _used[i] = used.rectTransform;
            _used[i].anchorMin = _used[i].anchorMax = new Vector2(0, 1); _used[i].sizeDelta = new Vector2(18, 18);
            var name = Ui.Label(rt, i == 0 ? "LEFT STICK — MOVE" : "RIGHT STICK — LOOK", 17f, Ui.Medium, Ui.Text2, TextAlignmentOptions.Center);
            Ui.At(name.rectTransform, cx - 160, cy + R + 14, 320, 24);
            _val[i] = Ui.Label(rt, "", 16f, Ui.Regular, Ui.Text3, TextAlignmentOptions.Center);
            Ui.At(_val[i].rectTransform, cx - 160, cy + R + 38, 320, 22);
            // trigger bar beside the circle
            float bx = i == 0 ? cx - R - 50 : cx + R + 36;
            var tb = Ui.At(Ui.Rect("Trigger", rt), bx, cy - R, 14, 2 * R);
            Ui.Fill(Ui.Img(tb, new Color32(14, 17, 20, 255), null, "Bg").rectTransform);
            Ui.Frame(tb, Ui.LineSoft);
            var tf = Ui.Img(tb, Ui.GoldDim, null, "Fill").rectTransform;
            tf.anchorMin = new Vector2(0, 0); tf.anchorMax = new Vector2(1, 0); tf.pivot = new Vector2(0.5f, 0); tf.offsetMin = new Vector2(1, 1); tf.offsetMax = new Vector2(-1, 1);
            _trig[i] = tf;
            var tl = Ui.Label(rt, i == 0 ? "L2" : "R2", 14f, Ui.Semi, Ui.Text3, TextAlignmentOptions.Center);
            Ui.At(tl.rectTransform, bx - 10, cy + R + 4, 34, 18);
            int side = i;
            tl.gameObject.AddComponent<Ticker>().tick = () => tl.text = GameInput.ShownPad == PadKind.PlayStation ? (side == 0 ? "L2" : "R2") : (side == 0 ? "LT" : "RT");
        }
        _none = Ui.Label(rt, "CONNECT A CONTROLLER TO TEST IT", 18f, Ui.Medium, Ui.Text3, TextAlignmentOptions.Center);
        Ui.At(_none.rectTransform, 0, 300, 870, 26);
    }

    void Update()
    {
        var g = Gamepad.current; var s = _get();
        _none.enabled = g == null;
        for (int i = 0; i < 2; i++)
        {
            float cx = 210 + i * 440, cy = 150;
            float dead = i == 0 ? s.deadLeft : s.deadRight;
            _dead[i].sizeDelta = Vector2.one * Mathf.Max(2f, dead * 2f * R);
            Vector2 raw = g == null ? Vector2.zero : (i == 0 ? g.leftStick.ReadValue() : g.rightStick.ReadValue());
            float m = raw.magnitude;
            Vector2 used = m <= dead ? Vector2.zero : raw / m * Mathf.Clamp01((m - dead) / Mathf.Max(0.01f, 1f - dead));
            if (i == 1) used = used.normalized * GameInput.Curve(used.magnitude, s.padCurve);
            _raw[i].anchoredPosition = new Vector2(cx + raw.x * R, -cy + raw.y * R);
            _used[i].anchoredPosition = new Vector2(cx + used.x * R, -cy + used.y * R);
            _used[i].gameObject.SetActive(g != null);
            _raw[i].gameObject.SetActive(g != null);
            _val[i].text = g == null ? "" : "RAW " + m.ToString("0.00") + "   IN GAME " + used.magnitude.ToString("0.00");
            float t = g == null ? 0f : (i == 0 ? g.leftTrigger.ReadValue() : g.rightTrigger.ReadValue());
            _trig[i].sizeDelta = new Vector2(0, (2 * R - 2) * t);
        }
    }

    public static void Buzz(float strength) => GameInput.RumbleTest(Mathf.Max(0.15f, strength));

    public static void TestSound()
    {
        UiSound.Click();
        CombatFX.DryFire();
    }
}

// The controller drawing with a callout for every button: icon + what it does now (follows rebinding live).
public class PadDiagram : MonoBehaviour
{
    string _sig;
    float _next;

    static readonly string[] LeftSide = { "leftTrigger", "leftShoulder", "select", "dpad/up", "dpad/left", "dpad/right", "dpad/down", "leftStickPress" };
    static readonly string[] RightSide = { "rightTrigger", "rightShoulder", "start", "buttonNorth", "buttonEast", "buttonWest", "buttonSouth", "rightStickPress" };

    void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.25f;
        string sig = GameInput.Pad + "|" + GameSettings.Data.padGlyphs;
        foreach (var p in LeftSide) sig += GameInput.ActionsOn("<Gamepad>/" + p);
        foreach (var p in RightSide) sig += GameInput.ActionsOn("<Gamepad>/" + p);
        if (sig == _sig) return;
        _sig = sig;
        Build();
    }

    static Vector2 Where(string c, bool xbox)
    {
        var dp = Art.PadDpad(xbox); var f = Art.PadFace;
        switch (c)
        {
            case "leftTrigger": return new Vector2(-0.39f, 0.45f);
            case "rightTrigger": return new Vector2(0.39f, 0.45f);
            case "leftShoulder": return new Vector2(-0.47f, 0.335f);
            case "rightShoulder": return new Vector2(0.47f, 0.335f);
            case "select": return Art.PadMenu(xbox, false);
            case "start": return Art.PadMenu(xbox, true);
            case "dpad/up": return dp + new Vector2(0, 0.05f);
            case "dpad/down": return dp + new Vector2(0, -0.05f);
            case "dpad/left": return dp + new Vector2(-0.05f, 0);
            case "dpad/right": return dp + new Vector2(0.05f, 0);
            case "leftStickPress": return Art.PadLeftStick(xbox);
            case "rightStickPress": return Art.PadRightStick;
            case "buttonNorth": return f + new Vector2(0, 0.07f);
            case "buttonSouth": return f + new Vector2(0, -0.07f);
            case "buttonWest": return f + new Vector2(-0.07f, 0);
            case "buttonEast": return f + new Vector2(0.07f, 0);
        }
        return Vector2.zero;
    }

    // (control, row, route)
    static readonly (string, float, char)[] XboxLeft =
    {
        ("leftTrigger", -10f, 'V'), ("leftShoulder", 50f, 'V'), ("dpad/up", 95f, 'V'), ("leftStickPress", 140f, 'S'),
        ("dpad/left", 185f, 'S'), ("dpad/down", 235f, 'V'), ("dpad/right", 285f, 'V'),
    };
    static readonly (string, float, char)[] PsLeft =
    {
        ("leftTrigger", -10f, 'V'), ("leftShoulder", 50f, 'V'), ("dpad/up", 95f, 'V'), ("dpad/left", 140f, 'S'),
        ("dpad/down", 185f, 'V'), ("dpad/right", 235f, 'V'), ("leftStickPress", 285f, 'V'),
    };
    static readonly (string, float, char)[] RightRows =
    {
        ("rightTrigger", -10f, 'V'), ("rightShoulder", 50f, 'V'), ("buttonNorth", 95f, 'V'), ("buttonEast", 140f, 'S'),
        ("buttonSouth", 185f, 'V'), ("buttonWest", 235f, 'V'), ("rightStickPress", 285f, 'V'),
    };

    // where a line ends: the edge of a stick ring, the tip of a d-pad arm, the centre of a button
    static Vector2 Tip(string c, bool xbox, System.Func<Vector2, Vector2> toPx)
    {
        Vector2 p = toPx(Where(c, xbox));
        switch (c)
        {
            case "dpad/up": return toPx(Art.PadDpad(xbox)) + new Vector2(0, -20f);
            case "dpad/down": return toPx(Art.PadDpad(xbox)) + new Vector2(0, 20f);
            case "dpad/left": return toPx(Art.PadDpad(xbox)) + new Vector2(-20f, 0);
            case "dpad/right": return toPx(Art.PadDpad(xbox)) + new Vector2(20f, 0);
            case "leftStickPress": return xbox ? p : p + new Vector2(0, 24f);
            case "rightStickPress": return p + new Vector2(0, 24f);
        }
        return p;
    }

    static Color Colour(string c) => Ui.A(Ui.Text2, GameInput.ActionsOn("<Gamepad>/" + c) == null && c != "start" ? 0.25f : 0.6f);

    static void Dot(RectTransform holder, Vector2 p, Color col)
    {
        var dot = Ui.Img(holder, col, Art.Dot, "D_Dot");
        dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0, 1);
        dot.rectTransform.sizeDelta = new Vector2(10, 10);
        dot.rectTransform.anchoredPosition = new Vector2(p.x, -p.y);
    }

    // glyph + what it does; labels on the left side end with the glyph, on the right side start with it
    static RectTransform Callout(RectTransform holder, string c, float x, float y, bool glyphRight)
    {
        string acts = GameInput.ActionsOn("<Gamepad>/" + c);
        if (c == "start") acts = acts ?? "Pause Menu";
        var row = Ui.At(Ui.Rect("Callout", holder), x, y - 22, 220, 44);
        float gw = Glyphs.Make(row, "<Gamepad>/" + c, 30f, 0f);
        var gl = row.GetChild(row.childCount - 1) as RectTransform;
        var t = Ui.Label(row, acts ?? "—", 18f, Ui.Medium, acts == null ? Ui.Text3 : Ui.Text, glyphRight ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
        t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Ellipsis;
        var tr = t.rectTransform; tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(1, 1);
        if (glyphRight) { gl.anchorMin = gl.anchorMax = new Vector2(1, 0.5f); gl.pivot = new Vector2(1, 0.5f); gl.anchoredPosition = Vector2.zero; tr.offsetMin = Vector2.zero; tr.offsetMax = new Vector2(-gw - 10, 0); }
        else { tr.offsetMin = new Vector2(gw + 10, 0); tr.offsetMax = Vector2.zero; }
        return row;
    }

    void Build()
    {
        var rt = (RectTransform)transform;
        foreach (Transform c in rt) if (c.name.StartsWith("D_")) Destroy(c.gameObject);
        bool xbox = GameInput.ShownPad != PadKind.PlayStation;
        var holder = Ui.Fill(Ui.Rect("D_Holder", rt));
        float W = rt.rect.width > 10 ? rt.rect.width : 1040f;
        var title = Ui.Label(holder, (xbox ? "XBOX CONTROLLER" : "PLAYSTATION CONTROLLER") + "  —  ON FOOT", 21f, Ui.Semi, Ui.Text);
        title.characterSpacing = 2f; title.alignment = TextAlignmentOptions.Center;
        Ui.At(title.rectTransform, 0, 22, W, 30);

        float pw = 560f, ph = pw * 0.56f, px0 = (W - pw) * 0.5f, py0 = 220f;
        var pad = Ui.Img(holder, new Color32(196, 198, 196, 255), xbox ? Art.PadXbox : Art.PadPs, "Pad");
        Ui.At(pad.rectTransform, px0, py0, pw, ph);
        Vector2 ToPx(Vector2 p) => new Vector2(px0 + (p.x + 1f) * 0.5f * pw, py0 + (1f - (p.y / 1.12f + 0.5f)) * ph);

        // Every callout has a fixed row and a route: S = straight in, V = along the row to above / below the control,
        // then straight up or down. Rows and order are picked so that no line crosses another (inner controls take the
        // outer rows). Rows are in pixels from the top of the pad picture.
        for (int side = 0; side < 2; side++)
        {
            var table = side == 0 ? (xbox ? XboxLeft : PsLeft) : RightRows;
            foreach (var (c, rowY, route) in table)
            {
                Vector2 p = Tip(c, xbox, ToPx);
                float y = py0 + rowY;
                Callout(holder, c, side == 0 ? 10f : W - 230f, y, side == 0);
                float sx = side == 0 ? 236f : W - 236f;
                var col = Colour(c);
                if (route == 'S') Ui.Wire(holder, new Vector2(sx, y), p, col, 1.5f).name = "D_W";
                else
                {
                    Ui.Wire(holder, new Vector2(sx, y), new Vector2(p.x, y), col, 1.5f).name = "D_W";
                    Ui.Wire(holder, new Vector2(p.x, y), p, col, 1.5f).name = "D_W";
                }
                Dot(holder, p, col);
            }
        }
        // VIEW / MENU (Select / Options): labels above the pad, straight lines down
        for (int k = 0; k < 2; k++)
        {
            string c = k == 0 ? "select" : "start";
            Vector2 p = ToPx(Art.PadMenu(xbox, k == 1));
            float y = py0 - 62f;
            Callout(holder, c, k == 0 ? p.x + 18f - 220f : p.x - 18f, y, k == 0);
            var col = Colour(c);
            Ui.Wire(holder, new Vector2(p.x, y + 20f), p, col, 1.5f).name = "D_W";
            Dot(holder, p, col);
        }
        var foot = Ui.Label(holder, "The left stick moves, the right stick looks. Change a button in the list on the left.", 17f, Ui.Regular, Ui.Text3, TextAlignmentOptions.Center);
        Ui.At(foot.rectTransform, 0, 680, W, 26);
        holder.name = "D_Holder";
    }
}
