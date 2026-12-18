using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Your own mark on the map (only you see it). Set on the big map (MapScreen); shown on the mini-map and in the world.</summary>
public static class Waypoint
{
    public static bool On;
    public static Vector3 Pos;
    public static void Set(Vector3 p) { On = true; Pos = BattleMap.Ground(p.x, p.z); }
    public static void Clear() { On = false; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { On = false; }
}

// The mini-map, top right: the island photo turning with you (your view always points up), your team mates, the capture
// points and your mark (held on the rim when it is further away). [M] / Back-View, or a tap on it, opens the big map.
// Also draws your mark in the world: a small pin with the distance, held at the screen edge when it is behind you.
public class MiniMap : MonoBehaviour
{
    static MiniMap _i;
    /// <summary>Where it is on the screen (pixels): a touch starting here opens the big map instead of turning the view.</summary>
    public static Rect ScreenRect;
    public static bool TapRequested;
    /// <summary>Its size in 1080-high pixels (MatchHUD puts the kill feed under it).</summary>
    public static float Size => TouchInput.On ? 220f : 250f;
    public const float Margin = 22f;
    public static bool Shown { get; private set; }

    const float Metres = 150f;                 // across the mini-map
    Canvas _canvas;
    RectTransform _frame, _mapRot, _me, _north, _worldPin;
    RawImage _map;
    Image _pin;
    TextMeshProUGUI _pinText, _northText;
    readonly System.Collections.Generic.List<Image> _dots = new System.Collections.Generic.List<Image>();
    readonly System.Collections.Generic.List<TextMeshProUGUI> _points = new System.Collections.Generic.List<TextMeshProUGUI>();
    Image _mark;
    TextMeshProUGUI _markText;
    static Texture2D _photo;
    float _s;                                  // photo size in mini-map pixels

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; ScreenRect = default; TapRequested = false; Shown = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("MiniMap");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<MiniMap>();
    }

    public static Texture2D Photo => _photo != null ? _photo : (_photo = Resources.Load<Texture2D>("MapTop"));

    /// <summary>World (x, z) -> uv on the map photo (Unity uv: y up). The photo has south at the top, like the planning map.</summary>
    public static Vector2 Uv(Vector3 w) => new Vector2(
        (BattleMap.PhotoCenter.x + BattleMap.PhotoHalf - w.x) / (2f * BattleMap.PhotoHalf),
        1f - (w.z - BattleMap.PhotoCenter.y + BattleMap.PhotoHalf) / (2f * BattleMap.PhotoHalf));
    /// <summary>uv on the photo -> world point on the ground.</summary>
    public static Vector3 World(Vector2 uv) => BattleMap.Ground(
        BattleMap.PhotoCenter.x + BattleMap.PhotoHalf - uv.x * 2f * BattleMap.PhotoHalf,
        (1f - uv.y) * 2f * BattleMap.PhotoHalf + BattleMap.PhotoCenter.y - BattleMap.PhotoHalf);

    void Awake()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 6;                       // with the HUD, under the touch buttons and menus
        var sc = gameObject.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;
        var root = (RectTransform)transform;

        // ---- the world pin (under the mini-map)
        _worldPin = Ui.Rect("WorldPin", root);
        _worldPin.anchorMin = _worldPin.anchorMax = Vector2.zero; _worldPin.pivot = new Vector2(0.5f, 0f);
        _worldPin.sizeDelta = new Vector2(40f, 40f);
        var pinBack = Ui.Img(_worldPin, new Color(0f, 0f, 0f, 0.55f), Art.Diamond, "PinShadow");
        Ui.Pin(pinBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -3f), new Vector2(44f, 44f));
        _pin = Ui.Img(_worldPin, Ui.Gold, Art.Diamond, "Pin");
        Ui.Pin(_pin.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(34f, 34f));
        _pinText = Ui.Shadow(Ui.Label(_worldPin, "", 22f, Ui.Bold, Ui.Gold, TextAlignmentOptions.Top, "Dist"), 0.9f);
        Ui.Pin(_pinText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -30f), new Vector2(200f, 28f));
        _pinText.rectTransform.pivot = new Vector2(0.5f, 1f);
        _pinText.characterSpacing = 1.5f;

        // ---- the mini-map frame
        float S = Size;
        _frame = Ui.Rect("MiniMap", root);
        Ui.Pin(_frame, new Vector2(1f, 1f), new Vector2(-Margin, -Margin), new Vector2(S, S));
        var bg = Ui.Img(_frame, new Color32(12, 15, 18, 235), null, "Bg");
        Ui.Fill(bg.rectTransform);
        var clip = Ui.Fill(Ui.Rect("Clip", _frame), 3, 3, 3, 3);
        clip.gameObject.AddComponent<RectMask2D>();
        _mapRot = Ui.Rect("Turn", clip);
        _mapRot.anchorMin = _mapRot.anchorMax = _mapRot.pivot = new Vector2(0.5f, 0.5f);
        _mapRot.sizeDelta = Vector2.zero;
        _map = Ui.Rect("Photo", _mapRot).gameObject.AddComponent<RawImage>();
        _map.raycastTarget = false;
        _map.color = new Color(0.82f, 0.84f, 0.82f, 1f);
        _s = (S - 6f) * (2f * BattleMap.PhotoHalf) / Metres;
        _map.rectTransform.anchorMin = _map.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        _map.rectTransform.sizeDelta = new Vector2(_s, _s);
        // a soft dark edge inside the frame
        var vig = Ui.Img(clip, new Color(0f, 0f, 0f, 0.55f), Art.Vignette, "Edge");
        Ui.Fill(vig.rectTransform);
        Ui.Frame(_frame, Ui.A(Ui.Line, 0.9f));
        W.Brackets(_frame, Ui.A(Ui.Gold, 0.6f), 10f, 2f);

        // markers (not turned: placed each frame)
        _mark = Ui.Img(clip, Ui.Gold, Art.Diamond, "Mark");
        _mark.rectTransform.sizeDelta = new Vector2(16f, 16f);
        _markText = Ui.Shadow(Ui.Label(clip, "", 14f, Ui.Semi, Ui.Gold, TextAlignmentOptions.Center, "MarkDist"));
        _markText.rectTransform.sizeDelta = new Vector2(70f, 18f);
        _me = Ui.Img(clip, Color.white, Art.Arrow, "Me").rectTransform;
        _me.anchorMin = _me.anchorMax = _me.pivot = new Vector2(0.5f, 0.5f);
        _me.sizeDelta = new Vector2(18f, 22f);
        _north = Ui.Rect("North", clip);
        _north.sizeDelta = new Vector2(20f, 20f);
        _northText = Ui.Shadow(Ui.Label(_north, "N", 15f, Ui.Bold, Ui.Text2, TextAlignmentOptions.Center, "N"));
        Ui.Fill(_northText.rectTransform);

        var key = Ui.Label(_frame, "", 13f, Ui.Medium, Ui.Text3, TextAlignmentOptions.BottomRight, "Key");
        Ui.Pin(key.rectTransform, new Vector2(1f, 0f), new Vector2(-6f, 4f), new Vector2(120f, 16f));
        key.characterSpacing = 1.5f;
        key.gameObject.AddComponent<Ticker>().tick = () => key.text = TouchInput.Active && !GameInput.UsingPad ? "TAP: MAP" : GameInput.Prompt(Act.Map).ToUpperInvariant() + "  MAP";
        _canvas.enabled = false;
    }

    Image Dot(int i)
    {
        while (_dots.Count <= i)
        {
            var d = Ui.Img(_mark.transform.parent, Ui.Text, Art.Dot, "Mate");
            d.rectTransform.sizeDelta = new Vector2(9f, 9f);
            d.transform.SetSiblingIndex(_mark.transform.GetSiblingIndex());
            _dots.Add(d);
        }
        return _dots[i];
    }

    TextMeshProUGUI Point(int i)
    {
        while (_points.Count <= i)
        {
            var t = Ui.Shadow(Ui.Label(_mark.transform.parent, "", 16f, Ui.Bold, Ui.Text, TextAlignmentOptions.Center, "Point"));
            t.rectTransform.sizeDelta = new Vector2(22f, 22f);
            t.transform.SetSiblingIndex(_mark.transform.GetSiblingIndex());
            _points.Add(t);
        }
        return _points[i];
    }

    void Update()
    {
        var me = NetworkClient.localPlayer;
        bool inMatch = NetworkClient.isConnected && me != null && BattleMap.Available && Photo != null;
        if (!inMatch) { Waypoint.On = Waypoint.On && NetworkClient.isConnected; }
        bool show = inMatch && !MatchIntro.Cinematic && !MenuRoot.Covers && !DeployMenu.IsOpen;
        Shown = show;
        if (_canvas.enabled != show) _canvas.enabled = show;
        ScreenRect = default;
        if (!show) return;
        if (_map.texture != Photo) _map.texture = Photo;

        // pixels on screen (for touch)
        float k = Screen.height / 1080f;
        var safe = Screen.safeArea;
        float S = Size * k, m = Margin * k;
        ScreenRect = new Rect(safe.xMax - m - S, safe.yMax - m - S, S, S);
        _frame.anchoredPosition = new Vector2(-Margin - (Screen.width - safe.xMax) / k, -Margin - (Screen.height - safe.yMax) / k);

        // open the big map: M / View button, or a tap
        bool open = TapRequested || (GameInput.Pressed(Act.Map) && GameInput.Live);
        TapRequested = false;
        if (open && !MenuRoot.Covers) { MapScreen.Open(); return; }

        Vector3 pos = me.transform.position;
        var cam = Camera.main;
        Vector3 fwd = cam != null ? cam.transform.forward : me.transform.forward;
        // the photo is turned half round (south up, west right): a world step (dx, dz) is (-dx, -dz) on it
        float heading = Mathf.Atan2(-fwd.x, -fwd.z) * Mathf.Rad2Deg;         // clockwise from the photo's up
        _mapRot.localEulerAngles = new Vector3(0f, 0f, heading);
        Vector2 uv = Uv(pos);
        _map.rectTransform.anchoredPosition = new Vector2((0.5f - uv.x) * _s, (0.5f - uv.y) * _s);
        float half = (Size - 6f) * 0.5f;

        // north: world +z is down on the photo
        _north.anchoredPosition = Rim(Turn(new Vector2(0f, -1f) * 1000f, heading), half - 11f);

        // team mates
        var mine = me.GetComponent<PlayerScore>();
        int n = 0;
        foreach (var p in PlayerScore.All)
        {
            if (p == null || p == mine || p.Dead || mine == null || Match.FFA || p.Team != mine.Team) continue;
            Vector2 v = Turn(Rel(p.transform.position, uv), heading);
            if (v.magnitude > half - 4f) continue;
            var d = Dot(n++);
            d.enabled = true;
            d.color = mine.Team == 0 ? PlayerScore.RedColor : PlayerScore.BlueColor;
            d.rectTransform.anchoredPosition = v;
        }
        for (int i = n; i < _dots.Count; i++) _dots[i].enabled = false;

        // capture points of the battle area
        int pc = 0;
        if (Match.HasPoints)
        {
            Match.ActivePoints(out int from, out int to);
            for (int i = from; i < to; i++)
            {
                var t = Point(pc++);
                t.enabled = true;
                t.text = Match.Letter(i);
                int own = Capture.Owner[i];
                t.color = own < 0 ? Ui.Text : own == 0 ? (Color)PlayerScore.RedColor * 1.3f : (Color)PlayerScore.BlueColor * 1.3f;
                t.rectTransform.anchoredPosition = Rim(Turn(Rel(BattleMap.Center(i), uv), heading), half - 10f);
            }
        }
        for (int i = pc; i < _points.Count; i++) _points[i].enabled = false;

        // my mark: on the rim when it is outside
        _mark.enabled = _markText.enabled = Waypoint.On;
        if (Waypoint.On)
        {
            Vector2 v = Turn(Rel(Waypoint.Pos, uv), heading);
            bool outside = v.magnitude > half - 9f;
            _mark.rectTransform.anchoredPosition = Rim(v, half - 9f);
            _markText.enabled = outside;
            if (outside) { _markText.text = Dist(pos, Waypoint.Pos); _markText.rectTransform.anchoredPosition = Rim(v, half - 26f); }
        }
    }

    void LateUpdate() => WorldPin();

    // the mark in the world: a pin over the spot with the distance, on the screen edge when out of view
    void WorldPin()
    {
        var me = NetworkClient.localPlayer;
        var cam = Camera.main;
        bool on = Waypoint.On && me != null && cam != null && !MatchIntro.Cinematic && !MenuRoot.Covers;
        if (on)
        {
            var h = me.GetComponent<Health>();
            if (h != null && h.IsDead) on = false;
        }
        if (on && Vector3.Distance(me.transform.position, Waypoint.Pos) < 4f) { Waypoint.Clear(); on = false; }     // there
        _worldPin.gameObject.SetActive(on);
        if (!on) return;
        if (!_canvas.enabled) _canvas.enabled = true;
        Vector3 sp = cam.WorldToScreenPoint(Waypoint.Pos + Vector3.up * 1.6f);
        float k = Screen.height / 1080f;
        float w = Screen.width / k, hgt = 1080f;
        Vector2 p = new Vector2(sp.x, sp.y) / k;
        bool behind = sp.z < 0f;
        if (behind)
        {
            // behind you: on the left or right edge, half way up (the side you would turn to)
            float side = cam.transform.InverseTransformPoint(Waypoint.Pos).x;
            p = new Vector2(side < 0f ? 0f : w, hgt * 0.5f);
        }
        bool edge = behind || p.x < 40f || p.x > w - 40f || p.y < 60f || p.y > hgt - 90f;
        p.x = Mathf.Clamp(p.x, 40f, w - 40f);
        p.y = Mathf.Clamp(p.y, 60f, hgt - 90f);
        _worldPin.anchoredPosition = p;
        _pinText.text = Dist(me.transform.position, Waypoint.Pos);
        float a = edge ? 0.75f : 1f;
        _pin.color = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, a);
        _pinText.color = _pin.color;
    }

    static string Dist(Vector3 a, Vector3 b)
    {
        float d = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        return Mathf.RoundToInt(d) + " M";
    }

    Vector2 Rel(Vector3 w, Vector2 meUv) { var u = Uv(w); return new Vector2((u.x - meUv.x) * _s, (u.y - meUv.y) * _s); }
    static Vector2 Turn(Vector2 v, float deg)
    {
        float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
    // keep inside the square frame
    static Vector2 Rim(Vector2 v, float half)
    {
        float m = Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
        return m <= half ? v : v * (half / m);
    }
}
