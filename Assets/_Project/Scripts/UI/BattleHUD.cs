using System.Collections.Generic;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The top of the screen in a match (built at runtime with GameHUD's helpers):
//  * the RED bar and the BLUE bar with both scores, the clock between them, the mode and the limit under it;
//    in deathmatch the bars are you and the best other player;
//  * one small box per capture point with its letter, filled with green (our team) or red (enemy team);
//  * inside a point's circle: a big panel with the letter, how much is captured, who takes it and how fast;
//  * letters floating over the points in the world, and a ring on the ground round the circle you are near;
//  * news ("RED captured B"), the warning at the border of the sector, and the result when the match is over.
public class BattleHUD : MonoBehaviour
{
    public static readonly Color Ours = new Color(0.33f, 0.86f, 0.4f), Theirs = new Color(0.95f, 0.27f, 0.22f), Empty = new Color(0.78f, 0.8f, 0.82f);
    static readonly Color RedBar = new Color(0.86f, 0.2f, 0.17f), BlueBar = new Color(0.2f, 0.45f, 0.95f);
    static readonly Color PanelCol = new Color(0.03f, 0.04f, 0.05f, 0.62f), TextCol = new Color(0.93f, 0.94f, 0.95f), Dim = new Color(0.72f, 0.75f, 0.78f);

    static BattleHUD _i;
    /// <summary>Play tests: what the panel and the score bar say right now.</summary>
    /// <summary>The score bar at the top, in screen pixels (a tap on it opens the scoreboard on phones). Empty when hidden.</summary>
    public static Rect TopRect;
    static readonly Vector3[] _corners = new Vector3[4];
    public static string PanelText => _i != null && _i._panel != null && _i._panel.gameObject.activeSelf ? _i._pLetter.text + " | " + _i._pState.text + " | " + _i._pPercent.text + " | " + _i._pCount.text : "-";
    public static string TopText => _i != null && _i._scoreL != null ? _i._nameL.text + " " + _i._scoreL.text + " | " + _i._clock.text + " | " + _i._scoreR.text + " " + _i._nameR.text + " | " + _i._info.text : "-";

    Canvas _canvas;
    RectTransform _root, _top, _row, _panel, _clockBox;
    Image _fillL, _fillR, _pFill, _pBack;
    TMP_Text _scoreL, _scoreR, _nameL, _nameR, _clock, _info, _news, _edge, _pLetter, _pState, _pPercent, _pCount, _end, _endSub;
    sealed class Box { public RectTransform rt; public Image bg, fill, line; public TMP_Text letter; }
    sealed class Marker { public RectTransform rt; public Image bg, fill; public TMP_Text letter, dist; }
    readonly List<Box> _boxes = new List<Box>();
    readonly List<Marker> _markers = new List<Marker>();
    LineRenderer _ring; int _ringFor = -1;
    readonly float[] _shown = new float[Capture.Count];     // the hold values, moving smoothly

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null || Application.isBatchMode) return;
        var go = new GameObject("BattleHUD");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<BattleHUD>();
    }

    void Start()
    {
        _canvas = GameHUD.MakeCanvas(transform, "BattleCanvas", 2);
        _root = GameHUD.Stretch("Root", (RectTransform)_canvas.transform);
        Vector2 tc = new Vector2(0.5f, 1f), c = new Vector2(0.5f, 0.5f);

        // the score: small, top left - a row per side (name, how far to the limit, kills / points); the clock sits
        // under the mini-map (top right). A tap on the score opens the scoreboard on phones.
        Vector2 tl = new Vector2(0f, 1f);
        _top = GameHUD.Panel("ScoreBar", _root, tl, new Vector2(16f, -40f), new Vector2(300f, 70f), PanelCol);
        var accent = GameHUD.Img("Accent", _top, tl, tl, new Vector2(0f, -10f), new Vector2(3f, 50f), Ui.Gold); accent.sprite = null;
        _nameL = GameHUD.Text("NameLeft", _top, 16f, TextAlignmentOptions.MidlineLeft, tl, tl, new Vector2(14f, -5f), new Vector2(200f, 22f), true);
        _nameR = GameHUD.Text("NameRight", _top, 16f, TextAlignmentOptions.MidlineLeft, tl, tl, new Vector2(14f, -38f), new Vector2(200f, 22f), true);
        var bl = GameHUD.Img("BackLeft", _top, tl, tl, new Vector2(14f, -28f), new Vector2(206f, 4f), new Color(0f, 0f, 0f, 0.55f));
        var br = GameHUD.Img("BackRight", _top, tl, tl, new Vector2(14f, -61f), new Vector2(206f, 4f), new Color(0f, 0f, 0f, 0.55f));
        _fillL = GameHUD.Bar("FillLeft", bl.rectTransform, RedBar);
        _fillR = GameHUD.Bar("FillRight", br.rectTransform, BlueBar);
        var trc = new Vector2(1f, 1f);
        _scoreL = GameHUD.Text("ScoreLeft", _top, 28f, TextAlignmentOptions.MidlineRight, trc, trc, new Vector2(-12f, -2f), new Vector2(70f, 32f), true);
        _scoreR = GameHUD.Text("ScoreRight", _top, 28f, TextAlignmentOptions.MidlineRight, trc, trc, new Vector2(-12f, -35f), new Vector2(70f, 32f), true);
        _clockBox = GameHUD.Panel("ClockBox", _root, c, Vector2.zero, new Vector2(128f, 38f), PanelCol);
        _clockBox.pivot = new Vector2(0.5f, 1f);
        _clock = GameHUD.Text("Clock", _clockBox, 28f, TextAlignmentOptions.Center, c, c, Vector2.zero, new Vector2(128f, 38f), true);
        BuildCompass(tc);
        _info = GameHUD.Text("Info", _root, 18f, TextAlignmentOptions.Top, tc, tc, new Vector2(0f, -64f), new Vector2(900f, 24f), true);
        _info.color = TextCol;

        _row = new GameObject("Points", typeof(RectTransform)).GetComponent<RectTransform>();
        _row.SetParent(_root, false);
        _row.anchorMin = _row.anchorMax = _row.pivot = tc;
        _row.anchoredPosition = new Vector2(0f, -90f); _row.sizeDelta = new Vector2(900f, 40f);

        _panel = GameHUD.Panel("CapturePanel", _root, tc, new Vector2(0f, -142f), new Vector2(430f, 92f), PanelCol);
        _pBack = GameHUD.Img("LetterBack", _panel, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(70f, 70f), Empty);
        _pBack.sprite = GameHUD.Round(); _pBack.type = Image.Type.Sliced;
        _pLetter = GameHUD.Text("Letter", _pBack.rectTransform, 54f, TextAlignmentOptions.Center, c, c, Vector2.zero, new Vector2(70f, 70f), true);
        _pState = GameHUD.Text("State", _panel, 25f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(96f, -8f), new Vector2(250f, 30f), true);
        _pPercent = GameHUD.Text("Percent", _panel, 28f, TextAlignmentOptions.TopRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -6f), new Vector2(100f, 32f), true);
        var pb = GameHUD.Img("Back", _panel, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(96f, 32f), new Vector2(320f, 14f), new Color(0f, 0f, 0f, 0.6f));
        _pFill = GameHUD.Bar("Fill", pb.rectTransform, Ours);
        _pCount = GameHUD.Text("Count", _panel, 18f, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(96f, 6f), new Vector2(320f, 24f), true);
        _pCount.color = Dim;

        _news = GameHUD.Text("News", _root, 34f, TextAlignmentOptions.Center, tc, tc, new Vector2(0f, -250f), new Vector2(1400f, 44f), true);
        _edge = GameHUD.Text("Edge", _root, 28f, TextAlignmentOptions.Center, c, c, new Vector2(0f, -170f), new Vector2(1000f, 40f), true);
        _edge.text = "END OF THE BATTLE AREA"; _edge.color = new Color(1f, 0.55f, 0.2f, 0f);
        _end = GameHUD.Text("End", _root, 92f, TextAlignmentOptions.Center, tc, tc, new Vector2(0f, -190f), new Vector2(1600f, 110f), true);
        _endSub = GameHUD.Text("EndSub", _root, 30f, TextAlignmentOptions.Center, tc, tc, new Vector2(0f, -300f), new Vector2(1600f, 40f), true);
        _canvas.enabled = false;
    }

    // ------------------------------------------------------------------ compass (under the score bar)
    // A strip of bearings: N NE E SE S SW W NW in letters, every 15 degrees a number, every 5 a tick; the bearing you
    // face sits under the gold mark in the middle. North is world +z (the map's N). For calling out "enemy at 240".
    const float CompassW = 560f, DegPx = 4.2f;
    RectTransform _compass, _cStrip;
    readonly List<RectTransform> _cMarks = new List<RectTransform>();
    readonly List<float> _cBearing = new List<float>();
    TMPro.TMP_Text _cNow;
    int _cShown = -1;

    void BuildCompass(Vector2 tc)
    {
        _compass = GameHUD.Panel("Compass", _root, tc, new Vector2(0f, -10f), new Vector2(CompassW, 30f), Ui.A(Ui.Panel, 0.55f));
        var m = _compass.gameObject.AddComponent<RectMask2D>();
        m.softness = new Vector2Int(90, 0);                      // the ends fade out
        _cStrip = GameHUD.Stretch("Strip", _compass);
        string[] letters = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        for (int b = 0; b < 360; b += 5)
        {
            RectTransform rt;
            if (b % 45 == 0)
            {
                var t = GameHUD.Text("C" + b, _cStrip, b % 90 == 0 ? 22f : 18f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 28f), true);
                t.text = letters[b / 45]; t.color = b == 0 ? Ui.Gold : Ui.Text;
                rt = t.rectTransform;
            }
            else if (b % 15 == 0)
            {
                var t = GameHUD.Text("C" + b, _cStrip, 14f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 1f), new Vector2(40f, 20f), true);
                t.text = b.ToString(); t.color = Ui.Text2;
                rt = t.rectTransform;
            }
            else
            {
                var i = GameHUD.Img("C" + b, _cStrip, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -7f), new Vector2(2f, 8f), Ui.A(Ui.Text2, 0.7f));
                i.sprite = GameHUD.White();
                rt = i.rectTransform;
            }
            _cMarks.Add(rt); _cBearing.Add(b);
        }
        var mark = GameHUD.Img("Mark", _compass, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(2f, 30f), Ui.Gold);
        mark.sprite = GameHUD.White();
        _cNow = GameHUD.Text("Bearing", _root, 16f, TextAlignmentOptions.Top, tc, tc, new Vector2(0f, -40f), new Vector2(80f, 18f), true);
        _cNow.color = Ui.Gold;
    }

    void Compass(PlayerScore me, bool map)
    {
        bool on = !me.Dead && !map && !Match.Over;
        if (_compass.gameObject.activeSelf != on) { _compass.gameObject.SetActive(on); _cNow.gameObject.SetActive(on); }
        if (!on) return;
        var cam = Camera.main;
        Vector3 f = cam != null ? cam.transform.forward : me.transform.forward;
        float head = Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f);
        float half = CompassW * 0.5f + 30f;
        for (int i = 0; i < _cMarks.Count; i++)
        {
            float x = Mathf.DeltaAngle(head, _cBearing[i]) * DegPx;
            bool vis = Mathf.Abs(x) < half;
            var rt = _cMarks[i];
            if (rt.gameObject.activeSelf != vis) rt.gameObject.SetActive(vis);
            if (vis) rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);
        }
        int h = Mathf.RoundToInt(head) % 360;
        if (h != _cShown) { _cShown = h; _cNow.text = h.ToString("000"); }
    }

    // the score top left, under the FPS number; the clock under the mini-map
    void Place()
    {
        var safe = Screen.safeArea;
        float y = safe.yMax - 30f * Screen.height / 1080f;      // under the FPS number (the phone's menu buttons are by the mini-map)
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, new Vector2(safe.xMin + 16f * Screen.height / 1080f, y - 10f * Screen.height / 1080f), null, out var p))
        {
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 0.5f);
            _top.anchoredPosition = p;
        }
        var mr = MiniMap.ScreenRect;
        Vector2 at = mr.width > 0f ? new Vector2(mr.center.x, mr.yMin - 8f * Screen.height / 1080f)
                                   : new Vector2(safe.xMax - 90f * Screen.height / 1080f, safe.yMax - 22f * Screen.height / 1080f);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, at, null, out var q)) _clockBox.anchoredPosition = q;
    }

    static Color Side(int team, int mine) => team < 0 ? Empty : team == mine ? Ours : Theirs;

    void LateUpdate()
    {
        if (_canvas == null) return;
        var lp = NetworkClient.active ? NetworkClient.localPlayer : null;
        var me = lp != null ? lp.GetComponent<PlayerScore>() : null;
        bool show = me != null && NetworkClient.isConnected && !MatchIntro.Cinematic;
        bool vis = show && !ScoreBoard.Shown;                  // under the scoreboard: hidden, but the clock keeps running
        if (_canvas.enabled != vis) _canvas.enabled = vis;
        TopRect = default;
        if (vis && _top != null)
        {
            _top.GetWorldCorners(_corners);                     // screen-space overlay: world corners are screen pixels
            TopRect = Rect.MinMaxRect(_corners[0].x, _corners[0].y, _corners[2].x, _corners[2].y);
        }
        if (!show) { if (_ring != null) _ring.enabled = false; return; }

        // clients get the time once a second from the server: let the clock run on between two messages
        if (!NetworkServer.active && !Match.Over && !Match.Live) Match.PhaseLeft = Mathf.Max(0f, Match.PhaseLeft - Time.deltaTime);
        if (!NetworkServer.active && !Match.Over && Match.Live)
        {
            Match.Elapsed += Time.deltaTime;
            if (Match.Timed) Match.Remaining = System.Math.Max(0.0, Match.Remaining - Time.deltaTime);
        }
        for (int i = 0; i < Capture.Count; i++)
            _shown[i] = NetworkServer.active ? Capture.Hold[i] : Mathf.MoveTowards(_shown[i], Capture.Hold[i], Mathf.Max(0.05f, Mathf.Abs(Capture.Hold[i] - _shown[i]) * 5f) * Time.deltaTime);

        bool map = DeployMenu.IsOpen;
        Top(me);
        Points(me.Team, map);
        Panel(me, map);
        Markers(me, map);
        Ring(me, map);
        Compass(me, map);

        float n = Time.time - MatchHUD.NewsAt;
        bool news = n < 4f && !Match.Over && !map;
        _news.gameObject.SetActive(news);
        if (news) { Set(_news, MatchHUD.News); _news.alpha = Mathf.Clamp01(Mathf.Min(n * 5f, (4f - n) * 1.5f)); }

        _edge.alpha = me.Dead || map ? 0f : Mathf.Clamp01((5f - BattleZone.Distance(me.transform.position)) / 2f);

        _end.gameObject.SetActive(Match.Over); _endSub.gameObject.SetActive(Match.Over);
        if (Match.Over) End(me);
    }

    static void Set(TMP_Text t, string s) { if (t.text != s) t.text = s; }

    static string Clock(double s)
    {
        int t = Mathf.Max(0, Mathf.CeilToInt((float)s));
        return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
    }

    void Top(PlayerScore me)
    {
        int l, r; string nl, nr; float lim = Match.Limit;
        if (Match.FFA)
        {
            PlayerScore best = null;
            foreach (var p in PlayerScore.All) if (p != null && p != me && (best == null || p.Kills > best.Kills)) best = p;
            l = me.Kills; r = best != null ? best.Kills : 0;
            nl = "YOU"; nr = best != null ? RoomSettings.CleanName(best.DisplayName).ToUpperInvariant() : "-";
            _fillL.color = Ours; _fillR.color = Theirs;
        }
        else
        {
            l = Match.Score[0]; r = Match.Score[1];
            nl = me.Team == 0 ? "RED  (YOU)" : "RED"; nr = me.Team == 1 ? "BLUE  (YOU)" : "BLUE";
            _fillL.color = RedBar; _fillR.color = BlueBar;
        }
        if (Match.Warfare)
        {
            // the bars show how much of this sector each side holds
            Match.ActivePoints(out int from, out int to);
            float a = 0f, d = 0f;
            for (int i = from; i < to; i++) { a += Mathf.Max(0f, _shown[i]); d += Mathf.Max(0f, -_shown[i]); }
            int n = Mathf.Max(1, to - from);
            _fillL.fillAmount = a / n; _fillR.fillAmount = d / n;
            nl = "RED ATTACKS" + (me.Team == 0 ? "  (YOU)" : ""); nr = "BLUE DEFENDS" + (me.Team == 1 ? "  (YOU)" : "");
        }
        else
        {
            if (lim <= 0f) lim = Mathf.Max(1, Mathf.Max(l, r));
            _fillL.fillAmount = Mathf.Clamp01(l / lim); _fillR.fillAmount = Mathf.Clamp01(r / lim);
        }
        Set(_scoreL, l.ToString()); Set(_scoreR, r.ToString());
        Place();
        Set(_nameL, nl); Set(_nameR, nr);
        Set(_clock, Clock(Match.Timed ? Match.Remaining : System.Math.Floor(Match.Elapsed)));
        _clock.color = Match.Timed && Match.Remaining < 30 && !Match.Over ? Theirs : TextCol;
        string where = "";
        if (BattleMap.Available)
        {
            int s = Match.Warfare ? Match.Stage : MapSector.Active;
            where = s < 0 ? "FULL MAP   -   " : "SECTOR " + (s + 1) + (Match.Warfare ? " OF 6" : "") + "  " + MapSector.Names[s].ToUpperInvariant() + "   -   ";
        }
        string goal = Match.Warfare ? (me.Team == Match.Attackers ? "CAPTURE EVERY POINT BEFORE THE TIME IS UP" : "HOLD THE SECTOR UNTIL THE TIME IS UP")
                    : Match.Mode == MatchMode.Capture ? "FIRST TO " + Match.Limit + " POINTS" : "FIRST TO " + Match.Limit + " KILLS";
        Set(_info, where + goal + (Match.Timed ? "" : "   -   NO TIME LIMIT"));
    }

    void Points(int mine, bool map)
    {
        bool on = Match.HasPoints && !map;
        if (_row.gameObject.activeSelf != on) _row.gameObject.SetActive(on);
        if (!on) return;
        Match.ActivePoints(out int from, out int to);
        int n = to - from;
        const float W = 36f, Gap = 6f;
        Vector2 mid = new Vector2(0.5f, 0.5f);
        while (_boxes.Count < n)
        {
            var b = new Box();
            b.bg = GameHUD.Img("Point", _row, new Vector2(0.5f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(W, W), PanelCol);
            b.rt = b.bg.rectTransform;
            b.fill = GameHUD.Bar("Fill", b.rt, Ours); b.fill.fillMethod = Image.FillMethod.Vertical; b.fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            b.line = GameHUD.Img("Owner", b.rt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -5f), new Vector2(W, 3f), Ours);
            b.letter = GameHUD.Text("Letter", b.rt, 26f, TextAlignmentOptions.Center, mid, mid, Vector2.zero, new Vector2(W, W), true);
            _boxes.Add(b);
        }
        float x = -(n * W + (n - 1) * Gap) * 0.5f;
        for (int k = 0; k < _boxes.Count; k++)
        {
            var b = _boxes[k];
            if (b.rt.gameObject.activeSelf != k < n) b.rt.gameObject.SetActive(k < n);
            if (k >= n) continue;
            int i = from + k;
            b.rt.anchoredPosition = new Vector2(x + k * (W + Gap), 0f);
            Set(b.letter, Match.Letter(i));
            float h = _shown[i];
            var c = Side(h > 0f ? 0 : h < 0f ? 1 : -1, mine);
            b.fill.fillAmount = Mathf.Abs(h);
            c.a = 0.85f; b.fill.color = c;
            b.line.enabled = Capture.Owner[i] >= 0;
            b.line.color = Side(Capture.Owner[i], mine);
            bool fight = Capture.Red[i] > 0 && Capture.Blue[i] > 0;
            b.letter.color = fight && Mathf.Repeat(Time.time, 0.6f) < 0.3f ? new Color(1f, 0.8f, 0.2f) : Color.white;
        }
    }

    void Panel(PlayerScore me, bool map)
    {
        int i = me.Dead || map || Match.Over ? -1 : Capture.At(me.transform.position);
        if (_panel.gameObject.activeSelf != i >= 0) _panel.gameObject.SetActive(i >= 0);
        if (i < 0) return;
        int mine = me.Team, owner = Capture.Owner[i];
        int us = mine == 0 ? Capture.Red[i] : Capture.Blue[i], them = mine == 0 ? Capture.Blue[i] : Capture.Red[i];
        float h = mine == 0 ? _shown[i] : -_shown[i];       // + = ours
        float speed = Capture.Speed(us, them);
        string state; Color col;
        if (us == them && us > 0) { state = "STOPPED - EQUAL TEAMS"; col = new Color(1f, 0.8f, 0.25f); }
        else if (us > them)
        {
            col = Ours;
            state = owner == mine && h >= 0.999f ? "SECURED" : h < 0f ? "TAKING FROM ENEMY" : owner == mine ? "RECOVERING" : "CAPTURING";
        }
        else { col = Theirs; state = h > 0f ? "LOSING" : h <= -0.999f ? "ENEMY POINT" : "ENEMY CAPTURING"; }
        Set(_pLetter, Match.Letter(i));
        Set(_pState, state); _pState.color = col;
        Set(_pPercent, Mathf.RoundToInt(Mathf.Abs(h) * 100f) + "%");
        _pFill.fillAmount = Mathf.Abs(h);
        _pFill.color = h >= 0f ? Ours : Theirs;
        _pPercent.color = Mathf.Abs(h) < 0.005f ? TextCol : _pFill.color;
        _pBack.color = Color.Lerp(Color.black, Side(owner, mine), 0.62f);
        string v = us + " OF US   " + them + (them == 1 ? " ENEMY" : " ENEMIES");
        if (us != them && speed < 0.999f) v += "   SPEED " + Mathf.RoundToInt(speed * 100f) + "%";
        Set(_pCount, v);
    }

    void Markers(PlayerScore me, bool map)
    {
        int from = 0, n = 0;
        var cam = Camera.main;
        var wc = me.GetComponent<WeaponController>();
        if (Match.HasPoints && !map && !me.Dead && !Match.Over && cam != null) { Match.ActivePoints(out from, out int to); n = to - from; }
        Vector2 mid = new Vector2(0.5f, 0.5f);
        while (_markers.Count < n)
        {
            var m = new Marker();
            m.bg = GameHUD.Img("Marker", _root, Vector2.zero, mid, Vector2.zero, new Vector2(34f, 34f), PanelCol);
            m.rt = m.bg.rectTransform; m.rt.SetAsFirstSibling();
            m.bg.sprite = GameHUD.Round(); m.bg.type = Image.Type.Sliced;
            m.fill = GameHUD.Bar("Fill", m.rt, Ours); m.fill.fillMethod = Image.FillMethod.Vertical; m.fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            m.letter = GameHUD.Text("Letter", m.rt, 25f, TextAlignmentOptions.Center, mid, mid, Vector2.zero, new Vector2(34f, 34f), true);
            m.dist = GameHUD.Text("Distance", m.rt, 15f, TextAlignmentOptions.Top, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(80f, 20f), true);
            _markers.Add(m);
        }
        float aim = wc != null ? wc.AdsBlend : 0f;
        float sx = 1f / Mathf.Max(0.01f, _canvas.scaleFactor);
        for (int k = 0; k < _markers.Count; k++)
        {
            var m = _markers[k];
            bool on = k < n;
            Vector3 sp = default; float d = 0f;
            if (on)
            {
                Vector3 w = BattleMap.Center(from + k) + Vector3.up * 7f;
                sp = cam.WorldToScreenPoint(w);
                d = Vector3.Distance(me.transform.position, w);
                on = sp.z > 0f && sp.x > 0f && sp.x < Screen.width && sp.y > 0f && sp.y < Screen.height && !BattleMap.Inside(from + k, me.transform.position);
            }
            if (m.rt.gameObject.activeSelf != on) m.rt.gameObject.SetActive(on);
            if (!on) continue;
            int i = from + k;
            m.rt.anchoredPosition = new Vector2(sp.x * sx, sp.y * sx);
            m.rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.62f, Mathf.InverseLerp(40f, 220f, d));
            float a = Mathf.Lerp(0.95f, 0.5f, Mathf.InverseLerp(60f, 260f, d)) * (1f - aim * 0.8f);
            float h = _shown[i];
            var c = Side(h > 0f ? 0 : h < 0f ? 1 : -1, me.Team); c.a = 0.85f * a;
            m.fill.fillAmount = Mathf.Abs(h); m.fill.color = c;
            var b = PanelCol; b.a *= a; m.bg.color = b;
            m.letter.alpha = a; m.dist.alpha = a;
            Set(m.letter, Match.Letter(i));
            Set(m.dist, Mathf.RoundToInt(d) + " m");
        }
    }

    // the activation circle on the ground, for the nearest point within 60 m of its edge
    void Ring(PlayerScore me, bool map)
    {
        int best = -1; float bd = 60f;
        if (Match.HasPoints && !map && !Match.Over)
        {
            Match.ActivePoints(out int from, out int to);
            Vector3 p = me.transform.position;
            for (int i = from; i < to; i++)
            {
                var c = BattleMap.Points[i];
                float d = Mathf.Abs(Vector2.Distance(new Vector2(p.x, p.z), c.pos) - c.radius);
                if (d < bd) { bd = d; best = i; }
            }
        }
        if (_ring == null)
        {
            if (best < 0) return;
            var go = new GameObject("PointRing") { layer = 2 };
            DontDestroyOnLoad(go);
            _ring = go.AddComponent<LineRenderer>();
            _ring.material = new Material(Resources.Load<Shader>("BattleZone"));
            _ring.loop = true; _ring.useWorldSpace = true;
            _ring.widthMultiplier = 0.22f; _ring.numCornerVertices = 1;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _ring.receiveShadows = false;
            _ring.alignment = LineAlignment.TransformZ;             // lies flat on the ground
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }
        _ring.enabled = best >= 0;
        if (best < 0) { _ringFor = -1; return; }
        if (_ringFor != best)
        {
            _ringFor = best;
            var c = BattleMap.Points[best];
            const int N = 160;
            _ring.positionCount = N;
            for (int k = 0; k < N; k++)
            {
                float a = k / (float)N * Mathf.PI * 2f;
                Vector3 g = BattleMap.Ground(c.pos.x + Mathf.Cos(a) * c.radius, c.pos.y + Mathf.Sin(a) * c.radius);
                if (WaterBody.SurfaceAt(g, out float s)) g.y = Mathf.Max(g.y, s);
                _ring.SetPosition(k, g + Vector3.up * 0.12f);
            }
        }
        float h = _shown[best];
        var col = Side(Capture.Owner[best] >= 0 ? Capture.Owner[best] : h > 0.02f ? 0 : h < -0.02f ? 1 : -1, me.Team);
        col.a = 0.75f * Mathf.Clamp01((60f - bd) / 15f);
        _ring.startColor = _ring.endColor = col;
    }

    void End(PlayerScore me)
    {
        bool draw, won; string sub;
        if (Match.FFA)
        {
            draw = string.IsNullOrEmpty(Match.WinnerName);
            won = !draw && Match.WinnerName == me.DisplayName;
            sub = draw ? "TWO PLAYERS HAVE THE SAME KILLS" : Match.WinnerName.ToUpperInvariant() + " WINS";
        }
        else
        {
            draw = Match.Winner < 0; won = Match.Winner == me.Team;
            sub = draw ? "BOTH TEAMS HAVE THE SAME SCORE"
                : Match.Warfare ? (Match.Winner == Match.Attackers ? "ALL 6 SECTORS TAKEN" : "SECTOR " + (Match.Stage + 1) + " WAS NOT TAKEN IN TIME")
                : (Match.Winner == 0 ? "RED" : "BLUE") + " WINS  " + Match.Score[0] + " : " + Match.Score[1];
        }
        Set(_end, draw ? "DRAW" : won ? "VICTORY" : "DEFEAT");
        _end.color = draw ? TextCol : won ? Ours : Theirs;
        Set(_endSub, sub + (NetworkServer.active ? "      [R] PLAY AGAIN" : "      WAITING FOR THE HOST"));
    }
}
