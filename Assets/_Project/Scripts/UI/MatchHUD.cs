using Mirror;
using UnityEngine;

// Receives the match state from the server (Match / Capture) and shows the kill feed (the scoreboard is ScoreBoard).
// The score, the clock and the capture points on top of the screen are drawn by BattleHUD.
public class MatchHUD : MonoBehaviour
{
    bool _registered;
    int _lastSeq = -1;
    struct Line { public string text; public float until; }
    readonly System.Collections.Generic.List<Line> _feed = new System.Collections.Generic.List<Line>();
    /// <summary>Settings > Game: kill feed lines.</summary>
    public static bool ShowFeed = true;
    GUIStyle _line;

    /// <summary>The last point / sector news ("RED captured B") and when it came.</summary>
    public static string News = "";
    public static float NewsAt = -99f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("MatchHUD");
        DontDestroyOnLoad(go);
        go.AddComponent<MatchHUD>();
    }

    // Mirror clears client handlers on every disconnect (NetworkClient.Shutdown),
    // so re-register each time a new client session starts, not once in OnEnable.
    void Update()
    {
        if (NetworkClient.active && !_registered)
        {
            NetworkClient.ReplaceHandler<MatchStateMsg>(OnState, false);
            NetworkClient.ReplaceHandler<CaptureMsg>(OnPoints, false);
            NetworkClient.ReplaceHandler<KillMarkMsg>(m => KillMarks.Add(m.victim, m.pos), false);
            KillMarks.All.Clear();
            _registered = true;
            _lastSeq = -1; _feed.Clear(); News = "";
            if (!NetworkServer.active) { Match.Over = false; Capture.Clear(); Match.Phase = Match.Playing; Match.PhaseLeft = 0f; }
        }
        else if (!NetworkClient.active) _registered = false;
    }

    void OnState(MatchStateMsg msg)
    {
        if (!NetworkServer.active)
        {
            Match.Mode = (MatchMode)msg.mode;
            Match.Stage = msg.stage;
            Match.Timed = msg.timed;
            Match.Remaining = msg.remaining; Match.Elapsed = msg.elapsed;
            Match.Over = msg.over; Match.Winner = msg.winner; Match.WinnerName = msg.winnerName;
            Match.Score[0] = msg.team0; Match.Score[1] = msg.team1; Match.Limit = msg.limit;
            MapSector.SetActive(msg.sector);        // also moves the border when the front moved
            TimeOfDayApplier.Set(msg.tod);
            Weather.FogLevel = msg.fog;
            Match.Phase = msg.phase; Match.PhaseLeft = msg.phaseLeft;
        }
        if (msg.feedSeq == _lastSeq) return;
        _lastSeq = msg.feedSeq;
        if (string.IsNullOrEmpty(msg.feed)) return;
        if (msg.feedEvent) { News = msg.feed; NewsAt = Time.time; }
        _feed.Add(new Line { text = msg.feed, until = Time.time + 6f });
        if (_feed.Count > 5) _feed.RemoveAt(0);
    }

    void OnPoints(CaptureMsg msg)
    {
        if (NetworkServer.active || msg.hold == null || msg.hold.Length != Capture.Count) return;
        for (int i = 0; i < Capture.Count; i++)
        {
            Capture.Hold[i] = (msg.hold[i] - 100) / 100f;
            Capture.Owner[i] = msg.owner[i] - 1;
            Capture.Red[i] = msg.red[i];
            Capture.Blue[i] = msg.blue[i];
        }
    }

    void Awake() { useGUILayout = false; }      // OnGUI never uses GUILayout: no layout pass (half the OnGUI calls)

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!NetworkClient.isConnected) return; // nothing to show in the menu


        if (Match.Over && NetworkServer.active && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R)
        {
            if (MatchManager.Instance != null) MatchManager.Instance.ServerRestart();
            Event.current.Use();
        }

        // the last kills, top right under the corner line
        if (_line == null) _line = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
        _line.fontSize = Mathf.Max(12, Screen.height / 68);
        if (Event.current.type == EventType.Repaint) _feed.RemoveAll(l => Time.time > l.until);
        float lh = _line.fontSize * 1.5f, y = Screen.height * 0.05f;
        if (MiniMap.Shown) y = (MiniMap.Margin + MiniMap.Size + 56f) * Screen.height / 1080f;      // under the mini-map and its clock
        foreach (var l in _feed)
        {
            if (!ShowFeed || ScoreBoard.Shown) break;
            var r = new Rect(Screen.width - 620f, y, 605f, lh);
            float a = Mathf.Clamp01(l.until - Time.time);
            GUI.color = new Color(0f, 0f, 0f, a * 0.8f); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), l.text, _line);
            GUI.color = new Color(1f, 1f, 1f, a); GUI.Label(r, l.text, _line);
            y += lh;
        }
        GUI.color = Color.white;
    }       // the scoreboard (hold Tab / SCORE, and after the match) is ScoreBoard
}
