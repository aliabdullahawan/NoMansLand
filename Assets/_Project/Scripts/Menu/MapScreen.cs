using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The big map in a match ([M] / View button, or a tap on the mini-map). The game goes on behind it.
// Click or tap a place to put your mark there (only you see it); click the mark again, or CLEAR MARK, to remove it.
// After closing, the mark is on the mini-map and in the world with its distance. Mouse wheel / pinch-free +/- buttons zoom.
// Controller: the left stick moves a cursor, A marks, X clears, B closes.
public class MapScreen : MenuScreen
{
    RawImage _map;
    RectTransform _mapRt, _me, _area, _cursor;
    Image _mark;
    TextMeshProUGUI _info;
    readonly System.Collections.Generic.List<Image> _mates = new System.Collections.Generic.List<Image>();
    readonly System.Collections.Generic.List<Image> _kills = new System.Collections.Generic.List<Image>();
    readonly System.Collections.Generic.List<TextMeshProUGUI> _points = new System.Collections.Generic.List<TextMeshProUGUI>();
    Rect _full;             // the battle area on the photo (uv), as a square
    float _zoom = 1f;       // 1 = the battle area, smaller = closer
    Vector2 _centre;
    Vector2 _cur;           // controller cursor (map pixels from the middle)
    const float Size = 900f;

    public static void Open()
    {
        var root = MenuRoot.Ensure();
        if (root.Top != null) return;
        GameInput.MenuOpen = true;
        GameInput.ResetToggles();
        PlayerLook.LockCursor(false);
        root.Push<MapScreen>();
    }

    public override void Close()
    {
        base.Close();
        if (PauseMenu.IsOpen) return;
        GameInput.MenuOpen = false;
        var me = NetworkClient.localPlayer;
        var h = me != null ? me.GetComponent<Health>() : null;
        if (h != null && !h.IsDead && !DeployMenu.IsOpen) PlayerLook.LockCursor(true);
    }

    protected override Selectable First => null;      // the controller drives the cursor, not the buttons

    protected override void Build()
    {
        Ui.Backdrop(Full, 0.82f);
        R.SetAsLastSibling();
        Ui.Header(R, "MAP", Back);

        // the area to show: the battle area (or the whole island) as a square on the photo
        var box = MapSector.Active >= 0 && MapSector.Active < BattleMap.SectorBox.Length ? BattleMap.SectorBox[MapSector.Active] : Rect.MinMaxRect(-200f, -210f, 200f, 170f);
        Vector2 a = MiniMap.Uv(new Vector3(box.xMin, 0f, box.yMin)), b = MiniMap.Uv(new Vector3(box.xMax, 0f, box.yMax));
        var c = (a + b) * 0.5f;
        float side = Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y)) + 0.12f;
        _full = new Rect(c.x - side * 0.5f, c.y - side * 0.5f, side, side);
        _centre = c;

        var holder = Ui.At(Ui.Rect("Map", R), (1920f - Size) * 0.5f - 160f, 120f, Size, Size);
        Ui.Fill(Ui.Img(holder, new Color32(12, 15, 18, 255), null, "Bg").rectTransform);
        var clip = Ui.Fill(Ui.Rect("Clip", holder), 3, 3, 3, 3);
        clip.gameObject.AddComponent<RectMask2D>();
        _map = Ui.Fill(Ui.Rect("Photo", clip)).gameObject.AddComponent<RawImage>();
        _map.texture = MiniMap.Photo;
        _map.color = new Color(0.88f, 0.9f, 0.88f, 1f);
        _mapRt = _map.rectTransform;
        var click = _map.gameObject.AddComponent<MapClick>();
        click.onClick = OnClick;
        _map.gameObject.AddComponent<WheelZoom>().zoom = d => Zoom(d > 0 ? 0.8f : 1.25f);
        Ui.Frame(holder, Ui.A(Ui.Line, 0.9f));
        W.Brackets(holder, Ui.A(Ui.Gold, 0.6f), 18f, 2f);

        _area = Ui.Img(clip, Ui.A(Ui.Gold, 0.55f), Art.Frame2, "BattleArea").rectTransform;
        ((Image)_area.GetComponent<Image>()).type = Image.Type.Sliced;
        _area.GetComponent<Image>().raycastTarget = false;
        _mark = Ui.Img(clip, Ui.Gold, Art.Diamond, "Mark");
        _mark.rectTransform.sizeDelta = new Vector2(30f, 30f);
        _me = Ui.Img(clip, Color.white, Art.Arrow, "Me").rectTransform;
        _me.sizeDelta = new Vector2(28f, 34f);
        _cursor = Ui.Img(clip, Ui.A(Color.white, 0.9f), Art.Cross, "Cursor").rectTransform;
        _cursor.sizeDelta = new Vector2(40f, 40f);
        foreach (var rt in new[] { _area, _mark.rectTransform, _me, _cursor }) rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);

        // right: the legend and the buttons
        var side2 = Ui.Section(R, "MARK A PLACE", 1270f, 120f, 520f, 520f);
        _info = Ui.Label(side2, "", 22f, Ui.Medium, Ui.Text, TextAlignmentOptions.TopLeft);
        _info.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_info.rectTransform, 20, 66, 480, 300);
        var clear = W.Button(side2, "CLEAR MARK", () => { Waypoint.Clear(); UiSound.Click(); });
        Ui.At(clear.rt, 20, 380, 230, 50);
        var zin = W.Button(side2, "ZOOM +", () => Zoom(0.8f));
        Ui.At(zin.rt, 270, 380, 110, 50);
        var zout = W.Button(side2, "ZOOM −", () => Zoom(1.25f));
        Ui.At(zout.rt, 390, 380, 110, 50);

        var legend = Ui.Section(R, "LEGEND", 1270f, 660f, 520f, 360f);
        Row(legend, 0, Art.Arrow, Color.white, "YOU");
        Row(legend, 1, Art.Dot, MiniMap.MateColor, "YOUR TEAM");
        Row(legend, 2, Art.Diamond, Ui.Gold, "YOUR MARK");
        Row(legend, 3, Art.Frame2, Ui.A(Ui.Gold, 0.7f), "BATTLE AREA");
        Row(legend, 4, Art.Ring, Ui.Text, "CAPTURE POINT (LETTER)");
        Row(legend, 5, Art.Cross, KillMarks.Color, "YOUR KILL (WHILE THE BODY LIES)");
        Paint();
    }

    void Row(RectTransform parent, int i, Sprite s, Color c, string text)
    {
        var icon = Ui.Img(parent, c, s, "Icon");
        if (s == Art.Frame2) icon.type = Image.Type.Sliced;
        Ui.At(icon.rectTransform, 24, 26 + i * 50, 28, 28);
        var t = Ui.Label(parent, text, 20f, Ui.Medium, Ui.Text2);
        t.characterSpacing = 1.5f;
        Ui.At(t.rectTransform, 70, 26 + i * 50, 420, 28);
    }

    void Zoom(float k)
    {
        _zoom = Mathf.Clamp(_zoom * k, 0.35f, 2.2f);
        Paint();
    }

    Rect View()
    {
        float s = _full.width * _zoom;
        s = Mathf.Min(s, 1f);
        var c = _centre;
        c.x = Mathf.Clamp(c.x, s * 0.5f, 1f - s * 0.5f);
        c.y = Mathf.Clamp(c.y, s * 0.5f, 1f - s * 0.5f);
        return new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s);
    }

    float Px => _mapRt.rect.width;
    Vector2 ToLocal(Vector2 uv, Rect v) => new Vector2((uv.x - v.x) / v.width - 0.5f, (uv.y - v.y) / v.height - 0.5f) * Px;
    Vector2 ToUv(Vector2 local, Rect v) => new Vector2(v.x + (local.x / Px + 0.5f) * v.width, v.y + (local.y / Px + 0.5f) * v.height);

    void OnClick(Vector2 screen)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapRt, screen, null, out var local)) return;
        Mark(local);
    }

    void Mark(Vector2 local)
    {
        var v = View();
        if (Waypoint.On && Vector2.Distance(ToLocal(MiniMap.Uv(Waypoint.Pos), v), local) < 22f) { Waypoint.Clear(); UiSound.Back(); Paint(); return; }
        Waypoint.Set(MiniMap.World(ToUv(local, v)));
        UiSound.Click();
        Paint();
    }

    protected override void Update()
    {
        base.Update();
        if (Root.Top != this) return;
        if (Time.frameCount != OpenedFrame && GameInput.Pressed(Act.Map)) { Back(); return; }
        var gp = Gamepad.current;
        bool pad = GameInput.UsingPad && gp != null;
        _cursor.gameObject.SetActive(pad);
        if (pad)
        {
            Vector2 s = gp.leftStick.ReadValue();
            if (s.sqrMagnitude > 0.02f) _cur += s * 520f * Time.unscaledDeltaTime;
            float h = Px * 0.5f - 10f;
            _cur = new Vector2(Mathf.Clamp(_cur.x, -h, h), Mathf.Clamp(_cur.y, -h, h));
            _cursor.anchoredPosition = _cur;
            if (gp.buttonSouth.wasPressedThisFrame) Mark(_cur);
            if (gp.buttonWest.wasPressedThisFrame) { Waypoint.Clear(); Paint(); }
            if (gp.rightShoulder.wasPressedThisFrame) Zoom(0.8f);
            if (gp.leftShoulder.wasPressedThisFrame) Zoom(1.25f);
        }
        var kb = Keyboard.current;
        if (kb != null && kb.cKey.wasPressedThisFrame) { Waypoint.Clear(); Paint(); }
        Paint();
    }

    void Paint()
    {
        if (_map == null) return;
        var v = View();
        _map.uvRect = v;
        var me = NetworkClient.localPlayer;

        // the battle area
        int s = MapSector.Active;
        _area.gameObject.SetActive(s >= 0 && s < BattleMap.SectorBox.Length);
        if (_area.gameObject.activeSelf)
        {
            var box = BattleMap.SectorBox[s];
            Vector2 p0 = ToLocal(MiniMap.Uv(new Vector3(box.xMin, 0f, box.yMin)), v), p1 = ToLocal(MiniMap.Uv(new Vector3(box.xMax, 0f, box.yMax)), v);
            _area.anchoredPosition = (p0 + p1) * 0.5f;
            _area.sizeDelta = new Vector2(Mathf.Abs(p1.x - p0.x), Mathf.Abs(p1.y - p0.y));
        }

        // me
        _me.gameObject.SetActive(me != null);
        if (me != null)
        {
            _me.anchoredPosition = ToLocal(MiniMap.Uv(me.transform.position), v);
            var cam = Camera.main;
            Vector3 f = cam != null ? cam.transform.forward : me.transform.forward;
            _me.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg);
        }

        // team mates
        var mine = me != null ? me.GetComponent<PlayerScore>() : null;
        int n = 0;
        foreach (var p in PlayerScore.All)
        {
            if (p == null || p == mine || p.Dead || mine == null || Match.FFA || p.Team != mine.Team) continue;
            while (_mates.Count <= n)
            {
                var d = Ui.Img(_mapRt.parent, new Color(0.02f, 0.03f, 0.02f, 0.85f), Art.Dot, "Mate");   // a dark rim under the green
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                d.rectTransform.sizeDelta = new Vector2(20f, 20f);
                var g = Ui.Img(d.transform, MiniMap.MateColor, Art.Dot, "Green");
                Ui.Pin(g.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(15f, 15f));
                d.transform.SetSiblingIndex(_mark.transform.GetSiblingIndex());
                _mates.Add(d);
            }
            var dot = _mates[n++];
            dot.gameObject.SetActive(true);
            dot.rectTransform.anchoredPosition = ToLocal(MiniMap.Uv(p.transform.position), v);
        }
        for (int i = n; i < _mates.Count; i++) if (_mates[i].gameObject.activeSelf) _mates[i].gameObject.SetActive(false);

        // my kills: a cross where each body lies
        KillMarks.Tick();
        int kc = 0;
        foreach (var km in KillMarks.All)
        {
            while (_kills.Count <= kc)
            {
                var d = Ui.Img(_mapRt.parent, new Color(0f, 0f, 0f, 0.7f), Art.Cross, "Kill");
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                d.rectTransform.sizeDelta = new Vector2(46f, 46f);
                var c = Ui.Img(d.transform, KillMarks.Color, Art.Cross, "Cross");
                Ui.Pin(c.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
                d.transform.SetSiblingIndex(_mark.transform.GetSiblingIndex());
                _kills.Add(d);
            }
            var k = _kills[kc++];
            k.gameObject.SetActive(true);
            k.rectTransform.anchoredPosition = ToLocal(MiniMap.Uv(km.pos), v);
        }
        for (int i = kc; i < _kills.Count; i++) if (_kills[i].gameObject.activeSelf) _kills[i].gameObject.SetActive(false);

        // capture points
        int pc = 0;
        if (Match.HasPoints)
        {
            Match.ActivePoints(out int from, out int to);
            for (int i = from; i < to; i++)
            {
                while (_points.Count <= pc)
                {
                    var t = Ui.Shadow(Ui.Label(_mapRt.parent, "", 26f, Ui.Bold, Ui.Text, TextAlignmentOptions.Center, "Point"));
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    t.rectTransform.sizeDelta = new Vector2(44f, 44f);
                    var ring = Ui.Img(t.transform, Ui.A(Ui.Text, 0.8f), Art.Ring, "Ring");
                    Ui.Fill(ring.rectTransform);
                    t.transform.SetSiblingIndex(_mark.transform.GetSiblingIndex());
                    _points.Add(t);
                }
                var label = _points[pc++];
                label.enabled = true;
                label.gameObject.SetActive(true);
                label.text = Match.Letter(i);
                int own = Capture.Owner[i];
                label.color = own < 0 ? Ui.Text : own == 0 ? Color.Lerp(PlayerScore.RedColor, Color.white, 0.25f) : Color.Lerp(PlayerScore.BlueColor, Color.white, 0.25f);
                label.rectTransform.anchoredPosition = ToLocal(MiniMap.Uv(BattleMap.Center(i)), v);
            }
        }
        for (int i = pc; i < _points.Count; i++) _points[i].gameObject.SetActive(false);

        // my mark
        _mark.enabled = Waypoint.On;
        if (Waypoint.On) _mark.rectTransform.anchoredPosition = ToLocal(MiniMap.Uv(Waypoint.Pos), v);

        bool pad = GameInput.UsingPad;
        bool touch = TouchInput.Active && !pad;
        string how = pad ? "Move the cursor with the LEFT STICK and press A to mark a place. A on your mark removes it. X clears it, LB / RB zoom, B closes."
                   : touch ? "Tap a place on the map to mark it. Tap your mark again to remove it."
                   : "Click a place on the map to mark it. Click your mark again to remove it. Mouse wheel zooms, C clears, " + GameInput.Prompt(Act.Map).ToUpperInvariant() + " or ESC closes.";
        string where = Waypoint.On && me != null
            ? "<color=#D0BA80>YOUR MARK: " + Mathf.RoundToInt(Vector2.Distance(new Vector2(me.transform.position.x, me.transform.position.z), new Vector2(Waypoint.Pos.x, Waypoint.Pos.z))) + " M AWAY</color>\nIt shows on the mini-map and in the world until you get there."
            : "<color=#8A949A>NO MARK SET</color>";
        _info.text = how + "\n\n" + where + "\n\nThe game goes on while the map is open.";
    }
}

/// <summary>A click / tap on the map photo (screen position).</summary>
public class MapClick : MonoBehaviour, IPointerClickHandler
{
    public System.Action<Vector2> onClick;
    public void OnPointerClick(PointerEventData e) => onClick?.Invoke(e.position);
}
