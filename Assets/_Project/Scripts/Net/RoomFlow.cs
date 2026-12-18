using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

// The waiting room. A room made from the new menus starts in the main menu: the EOS lobby and the Mirror host are up,
// everybody who joins connects and stays in the menu, sees both teams, can change team and mark ready; the host sets
// the match and presses START, then everyone loads the map together (late joiners go straight into the running match).
//
// How: the host starts with an empty online scene and nobody gets a player object (autoCreatePlayer off). START sets the
// online scene to the map and changes scene for all; each client adds its own player once the map is loaded.
// Rooms made the old way (tests, LAN tools) don't use this and behave exactly as before.
public static class RoomFlow
{
    public struct Entry
    {
        public string name;
        public int team;
        public bool ready, host;
        public int conn;
    }

    /// <summary>Host -> everyone: who is in the room and how the match is set.</summary>
    public struct StateMsg : NetworkMessage
    {
        public Entry[] entries;
        public bool started;
        public string room, mode, sector, rules, tod, map;
        public int max, fog, botDiff;
        public bool bots, locked;
        public float countdown;          // > 0: the match starts in this many seconds
        public int you;                  // the receiver's own connection (which entry is "you")
        public int port;                 // LAN rooms: the host's port
    }

    /// <summary>Player -> host: my team / ready.</summary>
    public struct ChoiceMsg : NetworkMessage { public int team; public bool ready; }

    public static bool Active { get; private set; }
    public static bool Started { get; private set; }
    public static StateMsg State;
    public static int StateVersion { get; private set; }
    public static string MapScene = "";
    public static event Action Changed;

    static bool _savedAuto = true; static string _savedOnline = ""; static bool _saved;
    static readonly Dictionary<int, bool> _ready = new Dictionary<int, bool>();
    static Runner _run;
    static float _countAt = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = Started = false; _saved = false; _ready.Clear(); _run = null; Changed = null; _countAt = -1f; StateVersion = 0; }

    static void Ensure()
    {
        if (_run != null) return;
        var go = new GameObject("RoomFlow");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _run = go.AddComponent<Runner>();
    }

    static void Save(NetworkManager nm)
    {
        if (_saved) return;
        _saved = true;
        _savedAuto = nm.autoCreatePlayer;
        _savedOnline = nm.onlineScene;
    }

    /// <summary>Before creating a room from the menus: stay in the menu after hosting.</summary>
    public static void BeginHost(string mapScene)
    {
        var nm = NetworkManager.singleton;
        if (nm == null) return;
        Ensure();
        Save(nm);
        Active = true; Started = false; MapScene = mapScene;
        _ready.Clear(); _countAt = -1f;
        nm.onlineScene = "";
        nm.autoCreatePlayer = false;
        State = default;
    }

    /// <summary>Before joining a room from the menus.</summary>
    public static void BeginClient()
    {
        var nm = NetworkManager.singleton;
        if (nm == null) return;
        Ensure();
        Save(nm);
        Active = true; Started = false;
        nm.autoCreatePlayer = false;
        State = default;
    }

    /// <summary>Back to the normal Mirror setup (left the room).</summary>
    public static void End()
    {
        var nm = NetworkManager.singleton;
        if (_saved && nm != null) { nm.autoCreatePlayer = _savedAuto; nm.onlineScene = _savedOnline; }
        _saved = false;
        Active = Started = false;
        _ready.Clear(); _countAt = -1f;
        State = default;
        StateVersion++;
        Changed?.Invoke();
    }

    public static bool IsHost => NetworkServer.active;
    public static bool InRoom => Active && (NetworkServer.active || NetworkClient.isConnected);

    // ---------------------------------------------------------------- player choices
    public static void SetChoice(int team, bool ready)
    {
        if (!NetworkClient.isConnected) return;
        RoomSettings.PreferredTeam = team;
        NetworkClient.Send(new ChoiceMsg { team = team, ready = ready });
    }

    /// <summary>The host starts the match: a short countdown, then everyone loads the map.</summary>
    public static void StartMatch(float countdown = 3f)
    {
        if (!NetworkServer.active || Started || _countAt > 0f) return;
        _countAt = Time.unscaledTime + countdown;
        Broadcast();
    }

    public static void CancelStart()
    {
        if (!NetworkServer.active || Started) return;
        _countAt = -1f;
        Broadcast();
    }

    static void Go()
    {
        _countAt = -1f;
        Started = true;
        Broadcast();
        var nm = NetworkManager.singleton;
        RoomSettings.Normalize();
        nm.onlineScene = MapScene;
        nm.ServerChangeScene(MapScene);
    }

    // ---------------------------------------------------------------- host side
    static void OnChoice(NetworkConnectionToClient conn, ChoiceMsg m)
    {
        if (!Active) return;
        int team = Mathf.Clamp(m.team, 0, 1);
        if (RoomSettings.Mode != "DM")
        {
            // a team can't take more than half the room
            int cap = Mathf.Max(1, RoomSettings.MaxHumans / 2), n = 0;
            foreach (var kv in RoomAuthenticator.TeamChoice) if (kv.Key != conn && kv.Value == team) n++;
            if (n >= cap) team = 1 - team;
        }
        RoomAuthenticator.TeamChoice[conn] = team;
        _ready[conn.connectionId] = m.ready;
        Broadcast();
    }

    static StateMsg Build()
    {
        var list = new List<Entry>();
        foreach (var kv in NetworkServer.connections)
        {
            var c = kv.Value;
            if (c == null || !c.isAuthenticated) continue;
            RoomAuthenticator.NameChoice.TryGetValue(c, out string n);
            RoomAuthenticator.TeamChoice.TryGetValue(c, out int t);
            _ready.TryGetValue(c.connectionId, out bool r);
            bool host = c is LocalConnectionToClient;
            list.Add(new Entry { name = string.IsNullOrEmpty(n) ? "Player" : n, team = t, ready = r || host, host = host, conn = c.connectionId });
        }
        list.Sort((a, b) => a.host != b.host ? (a.host ? -1 : 1) : string.CompareOrdinal(a.name, b.name));
        int map = Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapNames.Length - 1);
        return new StateMsg
        {
            entries = list.ToArray(),
            started = Started,
            room = RoomSettings.RoomName, mode = RoomSettings.Mode, sector = RoomSettings.Sector, rules = RoomSettings.RulesText(),
            tod = RoomSettings.TimeOfDay, map = RoomSettings.MapNames[map], max = RoomSettings.MaxHumans, fog = RoomSettings.Fog,
            bots = RoomSettings.Bots, botDiff = RoomSettings.BotDifficulty, locked = !string.IsNullOrEmpty(RoomSettings.Password),
            countdown = _countAt > 0f ? Mathf.Max(0f, _countAt - Time.unscaledTime) : 0f,
            port = TransportSelector.KcpMode ? TransportSelector.Port : 0,
        };
    }

    /// <summary>Send the room to everyone now (the host changed a setting).</summary>
    public static void Broadcast()
    {
        if (!NetworkServer.active || !Active) return;
        var s = Build();
        foreach (var kv in NetworkServer.connections)
        {
            var c = kv.Value;
            if (c == null || !c.isAuthenticated) continue;
            s.you = c.connectionId;
            c.Send(s);
        }
    }

    /// <summary>"Ali,Sam|Kim" for the room list (people in the waiting room).</summary>
    public static string Roster()
    {
        var red = new List<string>(); var blue = new List<string>();
        foreach (var e in Build().entries) (e.team == 0 ? red : blue).Add(RoomSettings.CleanName(e.name));
        return string.Join(",", red) + "|" + string.Join(",", blue);
    }

    // ---------------------------------------------------------------- client side
    static void OnState(StateMsg s)
    {
        State = s;
        StateVersion++;
        if (s.started) Started = true;
        Changed?.Invoke();
    }

    static bool IsMapScene(Scene s)
    {
        foreach (var m in RoomSettings.MapScenes) if (m == s.path) return true;
        return false;
    }

    class Runner : MonoBehaviour
    {
        bool _srv, _cli, _added; float _next;
        void OnEnable() { SceneManager.sceneLoaded += Loaded; }
        void OnDisable() { SceneManager.sceneLoaded -= Loaded; }
        void Loaded(Scene s, LoadSceneMode m) { _added = false; }

        void Update()
        {
            // message handlers live as long as the server / client
            if (NetworkServer.active && !_srv)
            {
                _srv = true;
                NetworkServer.RegisterHandler<ChoiceMsg>(OnChoice, true);
            }
            else if (!NetworkServer.active) _srv = false;
            if (NetworkClient.active && !_cli) { _cli = true; NetworkClient.RegisterHandler<StateMsg>(OnState, true); }
            else if (!NetworkClient.active) _cli = false;

            if (!Active) return;
            if (!NetworkServer.active && !NetworkClient.active)
            {
                // still being made / joined on the online service (a few seconds with no network yet): wait
                if (Lobby.Working) return;
                // the room is gone (left, kicked, host closed it)
                End();
                return;
            }
            if (NetworkServer.active)
            {
                if (_countAt > 0f && Time.unscaledTime >= _countAt) Go();
                if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 0.5f; Broadcast(); }
            }
            // in the map: add my soldier once the scene is ready
            if (NetworkClient.isConnected && NetworkClient.ready && NetworkClient.localPlayer == null && !_added && IsMapScene(SceneManager.GetActiveScene()))
            {
                _added = true;
                NetworkClient.AddPlayer();
            }
        }
    }
}
