using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// Matches with capture points: after you die the map opens. Pick a spawn zone (Capture: any of SP1..SP7 that is inside
// the border; Warfare: your team's) or a point your team holds by more than 25 %, then press DEPLOY (or Space). You appear at a random safe place there: in
// the spawn zone, or just outside the point's circle. No choice within Health.DeployTimeout seconds = spawn zone.
// Added to the local player by Health at runtime.
public class DeployMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    Health _health;
    PlayerScore _me;
    bool _shown, _sent;
    float _sentAt;
    int _pick = -1;             // -1 = the team's own zone, 0.. = a capture point, Match.BasePick + i = SP i+1
    int Base => _pick >= Match.BasePick ? _pick - Match.BasePick : _pick < 0 ? Match.BaseOf(_me.Team) : -1;     // the zone picked
    static Texture2D _photo, _disc, _ring;
    GUIStyle _title, _small, _button, _letter, _left;

    /// <summary>Play tests: choose and deploy as the buttons do.</summary>
    public void TestDeploy(int pick) { _pick = pick; Deploy(); }
    public void TestPick(int pick) { _pick = pick; }

    void Awake() { useGUILayout = false; _health = GetComponent<Health>(); _me = GetComponent<PlayerScore>(); }
    void OnDisable() { if (_shown) { _shown = false; IsOpen = false; } }

    bool Active => _health != null && _me != null && _health.IsDead && _health.ChoosesDeploy && !Match.Over;

    void Update()
    {
        bool active = Active;
        if (active && !_shown) { _shown = IsOpen = true; _sent = false; _pick = -1; PlayerLook.LockCursor(false); }
        else if (!active && _shown) { _shown = IsOpen = false; if (_health != null && !_health.IsDead) PlayerLook.LockCursor(true); }
        if (!active) return;
        if (_pick >= 0 && !(_pick >= Match.BasePick ? Match.BaseOpen(Base, _me.Team) : Capture.CanDeploy(_pick, _me.Team))) _pick = -1;      // lost while the map was open
        if (_sent && Time.unscaledTime > _sentAt + 1.5f) _sent = false;          // the server did not take it: try again
        if (GameInput.Pressed(Act.Deploy) && !PlayerMotor.TestNoInput && !GameInput.MenuOpen) Deploy();
    }

    float Elapsed => (float)(NetworkTime.time - _health.DiedAt);
    bool Ready => Elapsed >= _health.RespawnDelay;

    void Deploy()
    {
        if (_sent || !Active || !Ready) return;
        _sent = true; _sentAt = Time.unscaledTime;
        _health.CmdDeploy(_pick);
    }

    // ------------------------------------------------------------------ drawing (a 1080 high virtual screen)
    Rect _view;         // the part of the photo shown (uv, y from the top)
    Rect _map;          // where it is on the screen

    static Vector2 ToUv(float x, float z) => new Vector2(
        (BattleMap.PhotoCenter.x + BattleMap.PhotoHalf - x) / (2f * BattleMap.PhotoHalf),
        (z - BattleMap.PhotoCenter.y + BattleMap.PhotoHalf) / (2f * BattleMap.PhotoHalf));

    Vector2 OnMap(float x, float z)
    {
        Vector2 uv = ToUv(x, z);
        return new Vector2(_map.x + (uv.x - _view.x) / _view.width * _map.width, _map.y + (uv.y - _view.y) / _view.height * _map.height);
    }
    float Pixels(float metres) => metres / (2f * BattleMap.PhotoHalf) / _view.width * _map.width;

    // the whole island, or a square round the sector being played
    void Frame()
    {
        int s = Match.Warfare ? Match.Stage : MapSector.Active;
        if (s < 0) { _view = new Rect(0.02f, 0.06f, 0.9f, 0.9f); return; }
        var zone = BattleMap.SectorZone(s);
        Rect r = zone[0];
        foreach (var q in zone) r = Rect.MinMaxRect(Mathf.Min(r.xMin, q.xMin), Mathf.Min(r.yMin, q.yMin), Mathf.Max(r.xMax, q.xMax), Mathf.Max(r.yMax, q.yMax));
        float half = Mathf.Max(r.width, r.height) * 0.5f + 12f;
        Vector2 a = ToUv(r.center.x + half, r.center.y - half), b = ToUv(r.center.x - half, r.center.y + half);
        _view = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        _view.x = Mathf.Clamp(_view.x, 0f, 1f - _view.width); _view.y = Mathf.Clamp(_view.y, 0f, 1f - _view.height);
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!Active) return;
        GUI.depth = -10;
        Styles();
        float k = Screen.height / 1080f, W = Screen.width / k;
        var old = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
        Fill(new Rect(0f, 0f, W, 1080f), new Color(0.02f, 0.03f, 0.04f, 0.72f));

        const float S = 860f, Side = 400f;
        _map = new Rect(Mathf.Max(10f, (W - S - Side - 20f) * 0.5f), 150f, S, S);
        Frame();
        if (_photo == null) _photo = Resources.Load<Texture2D>("MapTop");
        GUI.color = Color.white;
        if (_photo != null) GUI.DrawTextureWithTexCoords(_map, _photo, new Rect(_view.x, 1f - _view.y - _view.height, _view.width, _view.height));
        Fill(_map, new Color(0f, 0f, 0f, 0.22f));
        GUI.BeginGroup(_map);
        var abs = _map; _map.position = Vector2.zero;
        DrawMap();
        _map = abs;
        GUI.EndGroup();
        Border(_map, new Color(1f, 1f, 1f, 0.35f), 2f);

        DrawSide(new Rect(_map.xMax + 20f, _map.y, Side, S));
        GUI.matrix = old;
        GUI.color = Color.white; GUI.enabled = true;
    }

    void DrawMap()
    {
        int team = _me.Team;
        int s = Match.Warfare ? Match.Stage : MapSector.Active;
        for (int i = 0; i < 6; i++)
            if (s < 0 || s == i)
            {
                var r = MapRect(BattleMap.SectorBox[i]);
                Border(r, new Color(0.35f, 0.55f, 1f, 0.75f), 2f);
                GUI.Label(new Rect(r.x + 6f, r.y + 2f, 240f, 26f), (i + 1) + "  " + MapSector.Names[i], _left);
            }

        Match.ActivePoints(out int from, out int to);
        for (int i = from; i < to; i++)
        {
            var p = BattleMap.Points[i];
            Vector2 c = OnMap(p.pos.x, p.pos.y);
            float rad = Pixels(p.radius), h = Capture.Hold[i];
            var col = h == 0f ? BattleHUD.Empty : (h > 0f) == (team == 0) ? BattleHUD.Ours : BattleHUD.Theirs;
            bool can = Capture.CanDeploy(i, team);
            var circle = new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f);
            col.a = 0.16f + 0.3f * Mathf.Abs(h);
            GUI.color = col; GUI.DrawTexture(circle, Disc());
            col.a = 0.95f;
            GUI.color = _pick == i ? Color.white : col; GUI.DrawTexture(circle, Ring());

            var b = new Rect(c.x - 19f, c.y - 19f, 38f, 38f);
            Fill(b, can ? new Color(0.1f, 0.35f, 0.14f, 0.95f) : new Color(0.05f, 0.06f, 0.07f, 0.8f));
            Border(b, _pick == i ? Color.white : col, _pick == i ? 3f : 2f);
            GUI.color = can ? Color.white : new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(b, Match.Letter(i), _letter);
            GUI.color = Color.white;
            if (Mathf.Abs(h) > 0.005f) GUI.Label(new Rect(c.x - 40f, c.y + 19f, 80f, 24f), Mathf.RoundToInt(Mathf.Abs(h) * 100f) + "%", _small);
            float hit = Mathf.Max(rad, 22f);
            if (can && GUI.Button(new Rect(c.x - hit, c.y - hit, hit * 2f, hit * 2f), GUIContent.none, GUIStyle.none)) Choose(i);
        }

        // the spawn zones: green ones can be clicked
        for (int i = 0; i < 7; i++)
        {
            bool open = Match.BaseOpen(i, team);
            if (open || i == Match.BaseOf(1 - team)) DrawBase(i, open ? BattleHUD.Ours : BattleHUD.Theirs, open);
        }

        // friends who are alive, and where you fell
        foreach (var p in PlayerScore.All)
        {
            if (p == null || p.Team != team || p.Dead || p == _me) continue;
            Vector2 q = OnMap(p.transform.position.x, p.transform.position.z);
            GUI.color = new Color(0.5f, 1f, 0.55f, 0.95f); GUI.DrawTexture(new Rect(q.x - 5f, q.y - 5f, 10f, 10f), Disc());
        }
        GUI.color = Color.white;
        Vector2 d = OnMap(transform.position.x, transform.position.z);
        GUI.Label(new Rect(d.x - 15f, d.y - 15f, 30f, 30f), "X", _letter);
    }

    void DrawBase(int i, Color col, bool ours)
    {
        var r = MapRect(BattleMap.SpawnBox[i]);
        bool on = ours && Base == i;
        var f = col; f.a = ours ? 0.42f : 0.22f;
        Fill(r, f);
        Border(r, on ? Color.white : col, on ? 4f : 2f);
        var l = new Rect(r.center.x - 28f, r.center.y - 16f, 56f, 32f);
        Fill(l, new Color(0f, 0f, 0f, 0.55f));
        GUI.Label(l, "SP" + (i + 1), _letter);
        if (ours && GUI.Button(r, GUIContent.none, GUIStyle.none)) Choose(Match.BasePick + i);
    }

    void Choose(int i) { if (!_sent) _pick = i; }

    void DrawSide(Rect r)
    {
        GUI.Label(new Rect(_map.x, 92f, _map.width, 50f), "CHOOSE WHERE TO DEPLOY", _title);
        Fill(r, new Color(0.03f, 0.04f, 0.05f, 0.8f));
        int team = _me.Team;
        float y = r.y + 16f, x = r.x + 18f, w = r.width - 36f;
        GUI.Label(new Rect(x, y, w, 30f), "You can deploy at", _left); y += 36f;
        int bases = 0, n = 0;
        for (int i = 0; i < 7; i++) if (Match.BaseOpen(i, team)) bases++;
        for (int i = 0; i < 7; i++)
        {
            if (!Match.BaseOpen(i, team)) continue;
            bool home = i == Match.BaseOf(team);
            if (bases == 1) { if (Row(new Rect(x, y, w, 42f), "SP" + (i + 1) + "   Spawn zone", Base == i)) Choose(Match.BasePick + i); }
            else if (Row(new Rect(x + n % 4 * (w + 8f) / 4f, y + n / 4 * 47f, (w - 24f) / 4f, 42f), "SP" + (i + 1), Base == i, home)) Choose(Match.BasePick + i);
            n++;
        }
        y += (bases == 1 ? 1 : (n + 3) / 4) * 47f + 8f;
        Match.ActivePoints(out int from, out int to);
        int shown = 0;
        for (int i = from; i < to; i++)         // two beside each other: all 19 points fit
        {
            if (!Capture.CanDeploy(i, team)) continue;
            if (Row(new Rect(x + shown % 2 * (w + 8f) / 2f, y + shown / 2 * 41f, (w - 8f) / 2f, 36f), "Point " + Match.Letter(i) + "   " + Mathf.RoundToInt(Capture.HoldOf(i, team) * 100f) + "%", _pick == i)) Choose(i);
            shown++;
        }
        if (shown == 0)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUI.Label(new Rect(x, y, w, 60f), "Points open here when your team\nholds more than 25% of them.", _left);
            GUI.color = Color.white;
        }

        float wait = _health.RespawnDelay - Elapsed, auto = _health.RespawnDelay + Health.DeployTimeout - Elapsed;
        string info = _sent ? "Deploying..." : wait > 0f ? "Ready in " + Mathf.CeilToInt(wait) : "Deploys by itself in " + Mathf.Max(0, Mathf.CeilToInt(auto)) + " s";
        GUI.Label(new Rect(x, r.yMax - 138f, w, 28f), info, _small);
        GUI.enabled = wait <= 0f && !_sent;
        GUI.backgroundColor = new Color(0.35f, 1f, 0.45f);
        string where = Base >= 0 ? "SP" + (Base + 1) : "POINT " + Match.Letter(_pick);
        if (GUI.Button(new Rect(x, r.yMax - 104f, w, 86f), "DEPLOY  " + where + "\n<size=17>Space</size>", _button)) Deploy();
        GUI.backgroundColor = Color.white;
        GUI.enabled = true;
    }

    bool Row(Rect r, string text, bool on, bool mark = false)
    {
        if (mark) Fill(new Rect(r.x, r.yMax, r.width, 3f), BattleHUD.Ours);       // the team's own zone
        Fill(r, on ? new Color(0.16f, 0.5f, 0.22f, 0.95f) : new Color(1f, 1f, 1f, 0.09f));
        GUI.Label(new Rect(r.x + 12f, r.y, r.width - 20f, r.height), text, _left);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    Rect MapRect(Rect w)
    {
        Vector2 a = OnMap(w.xMax, w.yMin), b = OnMap(w.xMin, w.yMax);
        return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
    }

    static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    static void Border(Rect r, Color c, float t)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Styles()
    {
        if (_title != null) return;
        _title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        _small = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        _left = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        _letter = new GUIStyle(GUI.skin.label) { fontSize = 25, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
        _button = new GUIStyle(GUI.skin.button) { fontSize = 30, fontStyle = FontStyle.Bold, richText = true };
    }

    static Texture2D Disc() { if (_disc == null) _disc = Circle(0f); return _disc; }
    static Texture2D Ring() { if (_ring == null) _ring = Circle(0.94f); return _ring; }
    static Texture2D Circle(float inner)
    {
        const int S = 128;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = new Vector2(x - S / 2 + 0.5f, y - S / 2 + 0.5f).magnitude / (S / 2);
                float a = Mathf.Clamp01((1f - d) * S / 2f) * (inner > 0f ? Mathf.Clamp01((d - inner) * S / 2f) : 1f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        return t;
    }
}
