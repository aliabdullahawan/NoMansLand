using Mirror;
using UnityEngine;

public class MatchHUD : MonoBehaviour
{
    bool _showBoard;
    double _remaining = 300;
    bool _over;
    int _winner = -1;
    int _t0, _t1;
    string _feed = "";
    int _lastSeq = -1;
    float _feedUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("MatchHUD");
        DontDestroyOnLoad(go);
        go.AddComponent<MatchHUD>();
    }

    // Mirror clears client handlers on every disconnect (NetworkClient.Shutdown),
    // so re-register each time a new client session starts, not once in OnEnable.
    bool _registered;

    void Update()
    {
        if (NetworkClient.active && !_registered)
        {
            NetworkClient.ReplaceHandler<MatchStateMsg>(OnState, false);
            _registered = true;
            _lastSeq = -1; _over = false; _feed = ""; _remaining = 300;
            _rosterUntil = Time.time + 8f; // show both teams for a few seconds when you join
        }
        else if (!NetworkClient.active) _registered = false;
    }

    void OnState(MatchStateMsg msg)
    {
        if (!Mirror.NetworkServer.active) { MapSector.SetActive(msg.sector); TimeOfDayApplier.Set(msg.tod); Weather.FogLevel = msg.fog; }
        _remaining = msg.remaining;
        _over = msg.over;
        _winner = msg.winner;
        _t0 = msg.team0;
        _t1 = msg.team1;
        if (msg.feedSeq != _lastSeq)
        {
            _lastSeq = msg.feedSeq;
            _feed = msg.feed;
            _feedUntil = Time.time + 5f;
        }
    }

    void OnGUI()
    {
        if (!NetworkClient.isConnected) return; // nothing to show in the menu

        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Tab) _showBoard = true;
        if (Event.current.type == EventType.KeyUp && Event.current.keyCode == KeyCode.Tab) _showBoard = false;

        if (_over && NetworkServer.active && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R)
        {
            if (MatchManager.Instance != null) MatchManager.Instance.ServerRestart();
            Event.current.Use();
        }

        int mins = Mathf.FloorToInt((float)_remaining / 60f);
        int secs = Mathf.FloorToInt((float)_remaining % 60f);
        // Team 0 = RED, team 1 = BLUE everywhere (lobby, scoreboard, win text).
        GUI.Label(new Rect(Screen.width / 2f - 100f, 8f, 260f, 24f),
            "RED " + _t0 + "   " + mins.ToString("00") + ":" + secs.ToString("00") + "   BLUE " + _t1);

        if (Time.time < _feedUntil && !string.IsNullOrEmpty(_feed))
            GUI.Label(new Rect(Screen.width / 2f - 150f, 34f, 300f, 24f), _feed);

        if (_over)
        {
            string w = _winner < 0 ? "DRAW" : (_winner == 0 ? "RED WINS" : "BLUE WINS");
            GUI.Label(new Rect(Screen.width / 2f - 100f, Screen.height / 2f, 300f, 24f),
                "MATCH OVER - " + w + (NetworkServer.active ? "   [R] restart" : ""));
        }

        if (_showBoard || _over || Time.time < _rosterUntil) DrawBoard(_showBoard || _over);
    }

    float _rosterUntil;

    // Two columns, RED | BLUE, with every player and bot. Header shows head counts.
    void DrawBoard(bool full)
    {
        var red = new System.Collections.Generic.List<PlayerScore>();
        var blue = new System.Collections.Generic.List<PlayerScore>();
        foreach (var s in FindObjectsByType<PlayerScore>())
            if (s != null) (s.Team == 0 ? red : blue).Add(s);
        System.Comparison<PlayerScore> byKills = (a, b) => b.Kills != a.Kills ? b.Kills - a.Kills : string.CompareOrdinal(a.DisplayName, b.DisplayName);
        red.Sort(byKills); blue.Sort(byKills);

        float colW = 260f, rowH = 20f;
        int rows = Mathf.Max(red.Count, blue.Count);
        float w = colW * 2f + 30f, h = 60f + rows * rowH;
        Rect box = new Rect((Screen.width - w) / 2f, 70f, w, h);
        GUI.Box(box, full ? "SCOREBOARD" : "TEAMS   (hold Tab to see again)");

        var rich = new GUIStyle(GUI.skin.label) { richText = true };
        DrawColumn(new Rect(box.x + 10f, box.y + 24f, colW, h), "#e05050", "RED", red, rich, rowH);
        DrawColumn(new Rect(box.x + 20f + colW, box.y + 24f, colW, h), "#5080e0", "BLUE", blue, rich, rowH);
    }

    static void DrawColumn(Rect r, string color, string title, System.Collections.Generic.List<PlayerScore> list, GUIStyle st, float rowH)
    {
        int humans = 0;
        foreach (var s in list) if (!s.IsBot) humans++;
        GUI.Label(new Rect(r.x, r.y, r.width, rowH),
            "<color=" + color + "><b>" + title + "</b></color>  " + humans + " players, " + (list.Count - humans) + " bots     K / D", st);
        float y = r.y + rowH + 4f;
        foreach (var s in list)
        {
            bool me = s.isLocalPlayer;
            string name = (me ? "<b>> " : "") + s.DisplayName + (s.IsBot ? " <color=#999999>(bot)</color>" : "") + (me ? "</b>" : "");
            GUI.Label(new Rect(r.x, y, r.width - 60f, rowH), name, st);
            GUI.Label(new Rect(r.x + r.width - 60f, y, 60f, rowH), s.Kills + " / " + s.Deaths, st);
            y += rowH;
        }
    }
}
