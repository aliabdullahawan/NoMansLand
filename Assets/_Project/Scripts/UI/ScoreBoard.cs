using System.Collections.Generic;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The scoreboard: hold Tab (or the SCORE touch button). It stays up when the match is over.
// Layout after the user's "after action report" pictures (Data/Blender/Game UI/Hud): the title row, two team cards
// (kills, deaths, share bar, VS with the clock), the two team tables (operator, kills / deaths, K/D, assists, headshots,
// score) and the three best players. Your own team is on the left. Deathmatch: your result | the leader, and one
// ranking over two tables. Every number is real match data (PlayerScore); nothing is made up for the look.
public class ScoreBoard : MonoBehaviour
{
    static ScoreBoard _i;
    /// <summary>The board is on screen (the HUD hides under it). Worked out when asked, so every HUD part sees the same
    /// answer in the same frame, whatever order the scripts run in.</summary>
    public static bool Shown => _i != null && Want();
    bool _on;

    static bool Want()
    {
        bool tab = Keyboard.current != null && Keyboard.current.tabKey.isPressed;
        return NetworkClient.isConnected && !MenuRoot.Covers && !DeployMenu.IsOpen && !MatchIntro.Cinematic
               && (tab || TouchInput.BoardHeld || Toggled || Match.Over || ForceShow);
    }
    /// <summary>Tests: keep the board up without Tab.</summary>
    public static bool ForceShow;
    /// <summary>Phones: opened by a tap on the score bar, closed by the next tap anywhere.</summary>
    public static bool Toggled;

    const float X0 = 96f, CardW = 830f, Gap = 68f, Top = 160f;
    const float X1 = X0 + CardW + Gap;

    static readonly Color BlueNum = new Color32(112, 170, 228, 255), RedNum = new Color32(232, 104, 88, 255), GoldNum = new Color32(214, 190, 128, 255);
    static readonly Color BlueBg = new Color32(19, 34, 51, 228), RedBg = new Color32(50, 22, 22, 228), GoldBg = new Color32(36, 33, 25, 228);
    static readonly Color BlueHead = new Color32(30, 60, 92, 242), RedHead = new Color32(96, 32, 30, 242), GoldHead = new Color32(70, 62, 40, 242);
    static readonly Color BlueEdge = new Color32(78, 140, 210, 255), RedEdge = new Color32(214, 78, 64, 255), GoldEdge = new Color32(208, 186, 128, 255);
    static readonly Color BlueRow = new Color32(26, 38, 51, 230), BlueRow2 = new Color32(22, 33, 45, 230);
    static readonly Color RedRow = new Color32(46, 29, 29, 230), RedRow2 = new Color32(40, 25, 25, 230);
    static readonly Color GoldRow = new Color32(38, 36, 31, 230), GoldRow2 = new Color32(33, 31, 27, 230);
    const string Grey = "#8A939A", Mvp = "#D6BE80", Kia = "#D66252", BotTag = "#6A7278";

    Canvas _canvas;
    CanvasScaler _scaler;
    RectTransform _page;
    TextMeshProUGUI _title, _sub, _mode, _status, _legend, _key;
    Image _keyBox;
    Card _left, _right;
    TextMeshProUGUI _vsClock;
    Table _tl, _tr;
    readonly TextMeshProUGUI[] _best = new TextMeshProUGUI[3];
    string _layout = "";
    float _next;

    class Card
    {
        public TextMeshProUGUI head, big1, label1, big2, label2, line, pct;
        public RectTransform bar; public Image fill; public bool mirror;
    }

    class Row
    {
        public Image bg, edge, dot; public TextMeshProUGUI name, kd, ratio, assists, hs, score;
    }

    class Table
    {
        public TextMeshProUGUI title, info; public Image mark; public readonly List<Row> rows = new List<Row>();
        public Color row1, row2, edge;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; ForceShow = false; Toggled = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("ScoreBoard");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<ScoreBoard>();
    }

    void Awake()
    {
        gameObject.layer = 5;
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 435;                         // over the HUD and the match intro, under the touch buttons (450) and menus (500)
        _scaler = gameObject.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.referenceResolution = new Vector2(1920f, 1080f);
        _canvas.enabled = false;
    }

    void Update()
    {
        if (Toggled && (!NetworkClient.isConnected || MenuRoot.Covers || !TouchInput.Active)) Toggled = false;
        bool want = Want();
        if (want != _on) { _on = want; _canvas.enabled = want; _next = 0f; }
        if (!want) return;
        _scaler.matchWidthOrHeight = (float)Screen.width / Mathf.Max(1, Screen.height) >= 16f / 9f ? 1f : 0f;   // the 1920 x 1080 page always fits
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.25f;
        Refresh();
    }

    // ------------------------------------------------------------------ data
    // team modes: by score; deathmatch: by kills (the kills decide who wins)
    static int ByScore(PlayerScore a, PlayerScore b)
    {
        if (Match.FFA && a.Kills != b.Kills) return b.Kills - a.Kills;
        if (a.Points != b.Points) return b.Points - a.Points;
        if (a.Kills != b.Kills) return b.Kills - a.Kills;
        if (a.Deaths != b.Deaths) return a.Deaths - b.Deaths;
        return string.CompareOrdinal(a.DisplayName, b.DisplayName);
    }

    void Refresh()
    {
        var all = new List<PlayerScore>();
        foreach (var s in PlayerScore.All) if (s != null) all.Add(s);
        all.Sort(ByScore);
        var lp = NetworkClient.localPlayer;
        var me = lp != null ? lp.GetComponent<PlayerScore>() : null;
        bool ffa = Match.FFA;
        int leftTeam = me != null ? me.Team : 1;

        var L = new List<PlayerScore>(); var R = new List<PlayerScore>();
        if (ffa) { for (int i = 0; i < all.Count; i++) (i < (all.Count + 1) / 2 ? L : R).Add(all[i]); }
        else foreach (var s in all) (s.Team == leftTeam ? L : R).Add(s);

        int nl = Mathf.Max(L.Count, 1), nr = Mathf.Max(R.Count, 1);
        if (ffa) nl = nr = Mathf.Max(nl, nr);
        bool compact = Mathf.Max(nl, nr) > 7;
        string key = ffa + "|" + compact + "|" + nl + "|" + nr + "|" + leftTeam;
        if (key != _layout) { _layout = key; Build(ffa, compact, nl, nr, leftTeam); }

        PlayerScore mvp = null;
        foreach (var s in all) if (s.Points > 0 && (mvp == null || ByScore(s, mvp) < 0)) mvp = s;

        Header(me);
        if (ffa) FfaCards(all, me);
        else { TeamCard(_left, leftTeam, L, R); TeamCard(_right, 1 - leftTeam, R, L); }
        double t = Match.Timed ? Match.Remaining : Match.Elapsed;
        Set(_vsClock, Clock(t));

        Fill(_tl, L, mvp, ffa ? 0 : -1, ffa);
        Fill(_tr, R, mvp, ffa ? L.Count : -1, ffa);
        TableHead(_tl, ffa ? "RANKING" : TeamName(leftTeam), L, ffa, 1, L.Count);
        TableHead(_tr, ffa ? "RANKING" : TeamName(1 - leftTeam), R, ffa, L.Count + 1, L.Count + R.Count);
        Best(all);
    }

    static string TeamName(int team) => team == 0 ? "TEAM RED" : "TEAM BLUE";
    static string TeamWord(int team) => team == 0 ? "<color=#D64E40>RED</color>" : "<color=#4E8CD2>BLUE</color>";

    void Header(PlayerScore me)
    {
        Set(_title, Match.Over ? "AFTER ACTION REPORT" : "SCOREBOARD");
        string map = PauseScreen.MapName().ToUpperInvariant();
        if (MapSector.Active >= 0 && MapSector.Active < MapSector.Names.Length) map += " - " + MapSector.Names[MapSector.Active].ToUpperInvariant();
        Set(_mode, PauseScreen.ModeName() + "  •  " + map + (Match.Warfare ? "  •  SECTOR " + (Match.Stage + 1) + " OF 6" : ""));

        string status;
        if (Match.Over)
        {
            string w = Match.FFA ? (string.IsNullOrEmpty(Match.WinnerName) ? "DRAW" : Match.WinnerName.ToUpperInvariant())
                     : Match.Winner < 0 ? "DRAW" : "TEAM " + TeamWord(Match.Winner);
            status = "MATCH STATUS: FINISHED  •  WINNER: " + w;
        }
        else if (!Match.Live) status = "MATCH STATUS: <color=#E2AC4E>STARTING</color>";
        else status = "MATCH STATUS: <color=#80C474>LIVE</color>  •  " + (Match.Timed ? "TIME LEFT " : "TIME PLAYED ") + Clock(Match.Timed ? Match.Remaining : Match.Elapsed);
        Set(_status, status);

        bool host = NetworkServer.active;
        _keyBox.gameObject.SetActive(Match.Over);
        Set(_key, host ? "[R]   PLAY AGAIN" : "WAITING FOR THE HOST");
    }

    void TeamCard(Card c, int team, List<PlayerScore> mine, List<PlayerScore> theirs)
    {
        int kills = 0, deaths = 0, assists = 0, hs = 0;
        foreach (var s in mine) { kills += s.Kills; deaths += s.Deaths; assists += s.Assists; hs += s.Headshots; }
        bool points = Match.HasPoints;
        int otherKills = 0; foreach (var s in theirs) otherKills += s.Kills;
        // TDM: the team score is its kills (the same numbers as the tables); Capture / Warfare: the capture score
        int score = points ? Match.Score[team] : kills, other = points ? Match.Score[1 - team] : otherKills;
        string state = Match.Over ? (Match.Winner < 0 ? "DRAW" : Match.Winner == team ? "VICTORY" : "DEFEATED")
                     : score > other ? "LEADING" : score < other ? "BEHIND" : "LEVEL";
        if (Match.Warfare) state = (team == Match.Attackers ? "ATTACKING" : "DEFENDING") + "  •  " + state;
        Set(c.head, TeamName(team) + "  -  " + state);
        Set(c.big1, score.ToString());
        Set(c.label1, points ? "SCORE" : "KILLS");
        Set(c.big2, (points ? kills : deaths).ToString());
        Set(c.label2, points ? "KILLS" : "DEATHS");
        float kd = deaths > 0 ? (float)kills / deaths : kills;
        Set(c.line, kd.ToString("0.00") + " K/D RATIO   |   " + assists + " ASSISTS   |   " + hs + " HEADSHOTS");
        int sum = score + other;
        float share = sum > 0 ? (float)score / sum : 0.5f;
        SetBar(c, share, Mathf.RoundToInt(share * 100f) + "%");
    }

    void FfaCards(List<PlayerScore> ranked, PlayerScore me)
    {
        int limit = Match.Limit;
        int place = me != null ? ranked.IndexOf(me) + 1 : 0;
        var lead = ranked.Count > 0 ? ranked[0] : null;
        if (Match.Over && !string.IsNullOrEmpty(Match.WinnerName))
            foreach (var s in ranked) if (s.DisplayName == Match.WinnerName) { lead = s; break; }
        Set(_left.head, "YOUR RESULT" + (place > 0 ? "  -  " + Ord(place) + " OF " + ranked.Count : ""));
        Set(_left.big1, me != null ? me.Kills.ToString() : "0"); Set(_left.label1, "KILLS");
        Set(_left.big2, me != null ? me.Deaths.ToString() : "0"); Set(_left.label2, "DEATHS");
        Set(_left.line, me != null ? me.KD.ToString("0.00") + " K/D RATIO   |   " + me.Assists + " ASSISTS   |   " + me.Headshots + " HEADSHOTS" : "");
        float f1 = limit > 0 && me != null ? Mathf.Clamp01((float)me.Kills / limit) : 0f;
        SetBar(_left, f1, limit > 0 ? (me != null ? me.Kills : 0) + " / " + limit : "—");

        Set(_right.head, Match.Over ? "WINNER" : "LEADER");
        Set(_right.big1, lead != null ? lead.Kills.ToString() : "0"); Set(_right.label1, "KILLS");
        Set(_right.big2, lead != null ? lead.Deaths.ToString() : "0"); Set(_right.label2, "DEATHS");
        Set(_right.line, lead != null ? lead.DisplayName.ToUpperInvariant() + "   |   " + lead.KD.ToString("0.00") + " K/D" : "");
        float f2 = limit > 0 && lead != null ? Mathf.Clamp01((float)lead.Kills / limit) : 0f;
        SetBar(_right, f2, limit > 0 ? "FIRST TO " + limit : "NO KILL LIMIT");
    }

    static string Ord(int n) => n + (n % 100 >= 11 && n % 100 <= 13 ? "TH" : n % 10 == 1 ? "ST" : n % 10 == 2 ? "ND" : n % 10 == 3 ? "RD" : "TH");

    static void SetBar(Card c, float f, string text)
    {
        var rt = c.fill.rectTransform;
        rt.anchorMin = c.mirror ? new Vector2(1f - f, 0f) : Vector2.zero;
        rt.anchorMax = c.mirror ? Vector2.one : new Vector2(f, 1f);
        rt.offsetMin = new Vector2(2f, 2f); rt.offsetMax = new Vector2(-2f, -2f);
        c.fill.enabled = f > 0.001f;
        Set(c.pct, text);
    }

    void TableHead(Table t, string title, List<PlayerScore> list, bool ffa, int from, int to)
    {
        int humans = 0; foreach (var s in list) if (!s.IsBot) humans++;
        Set(t.title, ffa ? title + "  " + (list.Count > 0 ? from + " - " + to : "") : title);
        Set(t.info, humans + (humans == 1 ? " PLAYER" : " PLAYERS") + "   •   " + (list.Count - humans) + (list.Count - humans == 1 ? " BOT" : " BOTS"));
    }

    static void Fill(Table t, List<PlayerScore> list, PlayerScore mvp, int rankFrom, bool ffa)
    {
        for (int i = 0; i < t.rows.Count; i++)
        {
            var r = t.rows[i];
            bool has = i < list.Count;
            r.bg.color = i % 2 == 0 ? t.row1 : t.row2;
            r.dot.enabled = has;
            if (!has)
            {
                r.edge.enabled = false;
                Set(r.name, ""); Set(r.kd, ""); Set(r.ratio, ""); Set(r.assists, ""); Set(r.hs, ""); Set(r.score, "");
                continue;
            }
            var s = list[i];
            bool me = s.isLocalPlayer, dead = s.Dead;
            r.edge.enabled = me;
            if (me) r.bg.color = Color.Lerp(t.row1, t.edge, 0.22f);
            r.dot.color = dead && !Match.Over ? new Color(0.42f, 0.45f, 0.48f, 1f) : (ffa ? GoldEdge : t.edge);
            string n = (rankFrom >= 0 ? "<color=" + Grey + ">" + (rankFrom + i + 1) + "</color>   " : "") + s.DisplayName.ToUpperInvariant();
            if (s == mvp) n += " <color=" + Mvp + ">(MVP)</color>";
            if (s.IsBot) n += "  <size=72%><color=" + BotTag + ">BOT</color></size>";
            if (dead && !Match.Over) n += "  <size=72%><color=" + Kia + ">KIA</color></size>";
            Set(r.name, n);
            r.name.color = dead && !Match.Over ? Ui.Text2 : Ui.Text;
            Set(r.kd, s.Kills + " / " + s.Deaths);
            Set(r.ratio, s.KD.ToString("0.00"));
            Set(r.assists, s.Assists.ToString());
            Set(r.hs, s.Headshots.ToString());
            Set(r.score, s.Points.ToString("N0"));
        }
    }

    void Best(List<PlayerScore> all)
    {
        PlayerScore k = null, d = null, h = null;
        foreach (var s in all)
        {
            if (s.Kills > 0 && (k == null || s.Kills > k.Kills)) k = s;
            if (s.Kills > 0 && (d == null || s.Deaths < d.Deaths || (s.Deaths == d.Deaths && s.Kills > d.Kills))) d = s;
            if (s.Headshots > 0 && (h == null || s.Headshots > h.Headshots)) h = s;
        }
        Set(_best[0], Line("MOST KILLS", k, k != null ? k.Kills + (k.Kills == 1 ? " KILL" : " KILLS") : ""));
        Set(_best[1], Line("FEWEST DEATHS", d, d != null ? d.Deaths + (d.Deaths == 1 ? " DEATH" : " DEATHS") : ""));
        Set(_best[2], Line("MOST HEADSHOTS", h, h != null ? h.Headshots + (h.Headshots == 1 ? " HEADSHOT" : " HEADSHOTS") : ""));
    }

    static string Line(string what, PlayerScore s, string detail)
    {
        string head = "<color=" + Grey + ">" + what + ":</color>  ";
        if (s == null) return head + "<color=" + Grey + ">—</color>";
        return head + s.DisplayName.ToUpperInvariant() + " (" + detail + ")" + (Match.FFA ? "" : "  <color=" + Grey + ">•</color>  " + TeamWord(s.Team));
    }

    // ------------------------------------------------------------------ build
    void Build(bool ffa, bool compact, int nl, int nr, int leftTeam)
    {
        if (_page != null) Destroy(_page.gameObject);
        var root = (RectTransform)transform;
        _page = Ui.Rect("Page", root);
        Ui.Fill(_page);

        // the dark wash over the game (the world still shows a little through it, like the references)
        Ui.Fill(Ui.Img(_page, new Color(0.03f, 0.04f, 0.05f, 0.80f), null, "Wash").rectTransform);
        if (SettingsApply.MenuRich) Ui.Fill(Ui.Img(_page, new Color(0.01f, 0.015f, 0.02f, 0.7f), Art.Vignette, "Vignette").rectTransform);

        var p = Ui.Rect("Board", _page);
        p.anchorMin = p.anchorMax = p.pivot = new Vector2(0.5f, 0.5f);
        p.sizeDelta = new Vector2(1920f, 1080f);

        _title = T(p, X0, 34, 900, 54, 46, Ui.Semi, Ui.Text);
        _sub = T(p, X0 + 2, 84, 600, 26, 19, Ui.Medium, Ui.Text3);
        _sub.text = "NO MAN'S LAND  //  v" + Ui.Version;
        _mode = T(p, X0, 112, 1000, 34, 24, Ui.Semi, Ui.Text);
        _status = T(p, 1824 - 760, 112, 760, 34, 21, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);

        Color lNum = ffa ? GoldNum : leftTeam == 0 ? RedNum : BlueNum, rNum = ffa ? GoldNum : leftTeam == 0 ? BlueNum : RedNum;
        Color lBg = ffa ? GoldBg : leftTeam == 0 ? RedBg : BlueBg, rBg = ffa ? GoldBg : leftTeam == 0 ? BlueBg : RedBg;
        Color lHead = ffa ? GoldHead : leftTeam == 0 ? RedHead : BlueHead, rHead = ffa ? GoldHead : leftTeam == 0 ? BlueHead : RedHead;
        Color lEdge = ffa ? GoldEdge : leftTeam == 0 ? RedEdge : BlueEdge, rEdge = ffa ? GoldEdge : leftTeam == 0 ? BlueEdge : RedEdge;

        float ch = compact ? 170f : 232f;
        _left = MakeCard(p, X0, ch, false, lBg, lHead, lEdge, lNum, compact);
        _right = MakeCard(p, X1, ch, true, ffa ? new Color32(30, 31, 33, 228) : rBg, ffa ? (Color)new Color32(48, 52, 56, 242) : rHead, ffa ? Ui.Line : rEdge, ffa ? Ui.Text : rNum, compact);

        // VS with the clock, between the cards
        var vs = Ui.At(Ui.Rect("VS", p), 960 - 54, Top + 46 + (ch - 46) / 2f - 54, 108, 108);
        Ui.Fill(Ui.Img(vs, new Color32(16, 20, 24, 248), null, "Bg").rectTransform);
        Ui.Frame(vs, Ui.Line);
        var vt = T(vs, 0, 14, 108, 48, 42, Ui.Bold, Ui.Text, TextAlignmentOptions.Center); vt.text = "VS";
        _vsClock = T(vs, 0, 62, 108, 30, 21, Ui.Medium, Ui.Text2, TextAlignmentOptions.Center);

        // the two tables
        float ty = Top + ch + 22f;
        int rows = Mathf.Max(nl, nr);
        float rowH = Mathf.Clamp((1080f - 150f - (ty + 92f)) / Mathf.Max(rows, 5) - 3f, 22f, 54f);
        _tl = MakeTable(p, X0, ty, nl, rowH, lBg, lHead, lEdge, ffa ? null : leftTeam == 0 ? Art.RedMark : Art.BlueMark,
                        ffa ? GoldRow : leftTeam == 0 ? RedRow : BlueRow, ffa ? GoldRow2 : leftTeam == 0 ? RedRow2 : BlueRow2, lNum);
        _tr = MakeTable(p, X1, ty, nr, rowH, rBg, rHead, rEdge, ffa ? null : leftTeam == 0 ? Art.BlueMark : Art.RedMark,
                        ffa ? GoldRow : leftTeam == 0 ? BlueRow : RedRow, ffa ? GoldRow2 : leftTeam == 0 ? BlueRow2 : RedRow2, rNum);
        float tablesEnd = ty + 92f + rows * (rowH + 3f) + 6f;

        // the three best players
        float by = tablesEnd + 20f, bw = (1728f - 40f) / 3f;
        for (int i = 0; i < 3; i++)
        {
            var b = Ui.At(Ui.Rect("Best" + i, p), X0 + i * (bw + 20f), by, bw, 50);
            Ui.Fill(Ui.Img(b, new Color32(18, 22, 26, 228), null, "Bg").rectTransform);
            Ui.Frame(b, Ui.LineSoft);
            _best[i] = T(b, 10, 0, bw - 20, 50, 21, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
        }

        // how the score is made, and the key for the next match
        float fy = by + 66f;
        _legend = T(p, X0, fy, 1100, 44, 18, Ui.Medium, Ui.Text3);
        _legend.text = "SCORE:   KILL " + PlayerScore.KillPoints + "   •   HEADSHOT KILL +" + PlayerScore.HeadPoints + "   •   ASSIST " + PlayerScore.AssistPoints
                     + (Match.HasPoints ? "   •   POINT CAPTURED " + PlayerScore.CapturePoints : "");
        var kb = Ui.At(Ui.Rect("Key", p), 1824 - 300, fy, 300, 44);
        _keyBox = Ui.Img(kb, new Color32(20, 25, 30, 235), null, "Bg"); Ui.Fill(_keyBox.rectTransform);
        Ui.Frame(_keyBox.transform, Ui.Line);
        _key = T(_keyBox.transform, 0, 0, 300, 44, 21, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
        _keyBox.gameObject.SetActive(false);
    }

    Card MakeCard(RectTransform p, float x, float h, bool mirror, Color bg, Color head, Color edge, Color num, bool compact)
    {
        var c = new Card { mirror = mirror };
        var r = Ui.At(Ui.Rect("Card", p), x, Top, CardW, h);
        Ui.Fill(Ui.Img(r, bg, null, "Bg").rectTransform);
        Ui.Frame(r, Ui.A(edge, 0.55f));
        var strip = Ui.At(Ui.Rect("Head", r), 1, 1, CardW - 2, 46);
        Ui.Fill(Ui.Img(strip, head, null, "Bg").rectTransform);
        Ui.At(Ui.Img(strip, edge, null, "Edge").rectTransform, mirror ? CardW - 7 : 0, 0, 5, 46);
        c.head = T(strip, 24, 0, CardW - 50, 46, 25, Ui.Semi, Ui.Text, mirror ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);

        float big = compact ? 64f : 92f, ny = compact ? 52f : 64f, bh = big * 1.08f;
        var al = mirror ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
        // left card: [big1 | big2] at the left edge; right card: [big1 | big2] at the right edge (same reading order)
        float x1 = mirror ? CardW - 24 - 150 - 26 - 140 : 24, x2 = mirror ? CardW - 24 - 150 : 24 + 140 + 26;
        c.big1 = T(r, x1, ny, 140, bh, big, Ui.Semi, num, al);
        c.label1 = T(r, x1, ny + bh - 4, 140, 24, 19, Ui.Medium, Ui.Text2, al);
        c.big2 = T(r, x2, ny, 150, bh, big, Ui.Semi, new Color32(178, 184, 188, 255), al);
        c.label2 = T(r, x2, ny + bh - 4, 150, 24, 19, Ui.Medium, Ui.Text2, al);
        Ui.At(Ui.Img(r, Ui.A(Ui.Line, 0.8f), null, "Divider").rectTransform, mirror ? CardW - 24 - 150 - 13 : 24 + 140 + 12, ny + 10, 1, bh + 6);

        float barX = mirror ? 70f : CardW - 70f - 400f, barY = ny + (compact ? 10f : 24f);
        c.bar = Ui.At(Ui.Rect("Bar", r), barX, barY, 400, 30);
        Ui.Fill(Ui.Img(c.bar, new Color(0f, 0f, 0f, 0.38f), null, "Bg").rectTransform);
        Ui.Frame(c.bar, Ui.A(edge, 0.5f));
        c.fill = Ui.Img(c.bar, Ui.A(edge, 0.85f), null, "Fill");
        c.pct = T(c.bar, 12, 0, 376, 30, 21, Ui.Semi, Ui.Text, mirror ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight);
        c.pct.transform.SetAsLastSibling();
        c.line = T(r, mirror ? 70f : CardW - 70f - 560f, barY + 40f, 560, 28, 19, Ui.Medium, Ui.Text2,
                   mirror ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight);
        return c;
    }

    static readonly float[] ColX = { 400f, 520f, 605f, 680f, 710f };   // centres: K / D, K/D, ASSISTS, HS; SCORE's left edge
    static readonly float[] ColW = { 150f, 80f, 100f, 60f, 100f };

    Table MakeTable(RectTransform p, float x, float y, int n, float rowH, Color bg, Color head, Color edge, Sprite mark, Color row1, Color row2, Color num)
    {
        var t = new Table { row1 = row1, row2 = row2, edge = edge };
        float h = 92f + n * (rowH + 3f) + 6f;
        var r = Ui.At(Ui.Rect("Table", p), x, y, CardW, h);
        Ui.Fill(Ui.Img(r, Ui.A(bg, 0.92f), null, "Bg").rectTransform);
        Ui.Frame(r, Ui.A(edge, 0.45f));
        var strip = Ui.At(Ui.Rect("Head", r), 1, 1, CardW - 2, 52);
        Ui.Fill(Ui.Img(strip, head, null, "Bg").rectTransform);
        float tx = 22f;
        if (mark != null)
        {
            t.mark = Ui.Img(strip, num, mark, "Mark");
            Ui.At(t.mark.rectTransform, 14, 7, 38, 38);
            tx = 62f;
        }
        t.title = T(strip, tx, 0, 420, 52, 27, Ui.Semi, Ui.Text);
        t.info = T(strip, CardW - 22 - 360, 0, 360, 52, 18, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);

        var cols = Ui.At(Ui.Rect("Columns", r), 0, 53, CardW, 36);
        T(cols, 22, 0, 200, 36, 17, Ui.Medium, Ui.Text3).text = "OPERATOR";
        string[] names = { "KILLS / DEATHS", "K/D", "ASSISTS", "HS" };
        for (int i = 0; i < 4; i++) T(cols, ColX[i] - ColW[i] / 2f, 0, ColW[i], 36, 17, Ui.Medium, Ui.Text3, TextAlignmentOptions.Center).text = names[i];
        T(cols, ColX[4], 0, ColW[4], 36, 17, Ui.Medium, Ui.Text3, TextAlignmentOptions.MidlineRight).text = "SCORE";
        Ui.At(Ui.Img(r, Ui.A(Ui.LineSoft, 0.9f), null, "Rule").rectTransform, 1, 89, CardW - 2, 1);

        float fs = Mathf.Clamp(rowH * 0.56f, 16f, 24f);
        for (int i = 0; i < n; i++)
        {
            var row = new Row();
            var rr = Ui.At(Ui.Rect("Row" + i, r), 8, 92 + i * (rowH + 3f), CardW - 16, rowH);
            row.bg = Ui.Img(rr, i % 2 == 0 ? row1 : row2, null, "Bg"); Ui.Fill(row.bg.rectTransform);
            row.edge = Ui.Img(rr, edge, null, "Edge"); Ui.At(row.edge.rectTransform, 0, 0, 4, rowH); row.edge.enabled = false;
            float d = Mathf.Min(12f, rowH * 0.4f);
            row.dot = Ui.Img(rr, edge, Art.Dot, "Dot"); Ui.At(row.dot.rectTransform, 14, (rowH - d * 1.6f) / 2f, d * 1.6f, d * 1.6f);
            row.name = T(rr, 34, 0, 290, rowH, fs, Ui.Medium, Ui.Text);
            row.name.overflowMode = TextOverflowModes.Ellipsis;
            row.kd = T(rr, ColX[0] - 8 - ColW[0] / 2f, 0, ColW[0], rowH, fs, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
            row.ratio = T(rr, ColX[1] - 8 - ColW[1] / 2f, 0, ColW[1], rowH, fs, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
            row.assists = T(rr, ColX[2] - 8 - ColW[2] / 2f, 0, ColW[2], rowH, fs, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
            row.hs = T(rr, ColX[3] - 8 - ColW[3] / 2f, 0, ColW[3], rowH, fs, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
            row.score = T(rr, ColX[4] - 8, 0, ColW[4], rowH, fs, Ui.Semi, Ui.Text, TextAlignmentOptions.MidlineRight);
            t.rows.Add(row);
        }
        return t;
    }

    static TextMeshProUGUI T(Transform parent, float x, float y, float w, float h, float size, TMP_FontAsset font, Color c,
                             TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var t = Ui.Label(parent, "", size, font, c, align);
        Ui.At(t.rectTransform, x, y, w, h);
        return t;
    }

    static void Set(TMP_Text t, string s) { if (t != null && t.text != s) t.text = s; }

    static string Clock(double s)
    {
        int t = Mathf.Max(0, Mathf.CeilToInt((float)s));
        return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
    }
}
