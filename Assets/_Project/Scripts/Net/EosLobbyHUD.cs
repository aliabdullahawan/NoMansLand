using System;
using System.Collections.Generic;
using Epic.OnlineServices.Lobby;
using EpicTransport;
using Mirror;
using UnityEngine;
using LobbyAttribute = Epic.OnlineServices.Lobby.Attribute;

// IMGUI lobby panel (top-right).
// Flow:
//   Create Lobby  -> "Pick your team" dialog -> RED/BLUE creates the lobby and starts hosting.
//   Find Lobbies  -> list of rooms -> click a room -> "Join this room?" dialog (team counts,
//                    password if locked) -> Join RED / Join BLUE / Cancel.
//   Join by ID    -> same join dialog.
//   In a match    -> small status box with Leave button (visible when the cursor is unlocked, e.g. Esc).
public class EosLobbyHUD : MonoBehaviour
{
    public const string KeyTeams = "teams"; // "red/blue" human counts, written by the host

    enum Dialog { None, CreateTeam, JoinConfirm }

    struct Room
    {
        public string Id, Name, Mode, Sector, Tod, Bots, Max, Teams, Rules;
        public bool Locked;
    }

    [SerializeField] string _lobbyName = "My Room";
    [SerializeField] string _joinId = "";
    [SerializeField] string _password = "";

    static EosLobbyHUD _instance;

    string _status = "idle";
    readonly List<Room> _rooms = new List<Room>();
    Dialog _dialog = Dialog.None;
    Room _pending;
    string _joinPassword = "";
    Vector2 _scroll, _mainScroll;

    float _nextTeamPush;
    string _lastTeams = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (_instance != null) return;
        GameObject go = new GameObject("EosLobbyHUD");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<EosLobbyHUD>();
    }

    void Awake()
    {
        try { RoomSettings.PlayerName = PlayerPrefs.GetString("playerName", ""); } catch { }
        try { RoomSettings.PrimaryIndex = Mathf.Clamp(PlayerPrefs.GetInt("primaryGun", 0), 0, RoomSettings.PrimaryNames.Length - 1); } catch { }
        try { RoomSettings.Fog = Mathf.Clamp(PlayerPrefs.GetInt("fog", RoomSettings.Fog), 0, 100); } catch { }
        try { RoomSettings.SidearmIndex = Mathf.Max(0, PlayerPrefs.GetInt("sidearmGun", 0)); } catch { }
        if (string.IsNullOrEmpty(RoomSettings.PlayerName))
            RoomSettings.PlayerName = "Player" + UnityEngine.Random.Range(100, 999);
    }

    static bool Busy => NetworkServer.active || NetworkClient.active;

    // ---------- host: publish live team counts to the lobby so the browser can show them ----------
    void Update()
    {
        if (MenuFlow.On) return;                 // the menus (Lobby) keep the room list up to date
        if (!NetworkServer.active || !EOSTransport.ConnectedToLobby) return;
        if (Time.unscaledTime < _nextTeamPush) return;
        _nextTeamPush = Time.unscaledTime + 2f;

        string teams = BuildRoster();
        if (teams == _lastTeams) return;
        _lastTeams = teams;
        try { EOSTransport.UpdateAttribute(new AttributeData { Key = KeyTeams, Value = teams }); }
        catch (Exception e) { Debug.LogWarning("[EosLobbyHUD] team count update failed: " + e.Message); }
    }

    // Roster published to the lobby: "Ali,~Bot 1,~Bot 2|Sam,~Bot 3"  (RED|BLUE, "~" = bot)
    internal static string BuildRoster()
    {
        var red = new List<string>(); var blue = new List<string>();
        foreach (var s in FindObjectsByType<PlayerScore>())
        {
            if (s == null) continue;
            string n = (s.IsBot ? "~" : "") + RoomSettings.CleanName(s.DisplayName);
            (s.Team == 0 ? red : blue).Add(n);
        }
        red.Sort(); blue.Sort();
        string r = string.Join(",", red) + "|" + string.Join(",", blue);
        return r.Length > 900 ? r.Substring(0, 900) : r; // EOS attribute size limit
    }

    // Turns one side of a roster into "2 players: Ali, Sam  + 3 bots"
    static string DescribeSide(string side, out int humans)
    {
        humans = 0; int bots = 0;
        var names = new List<string>();
        foreach (var raw in (side ?? "").Split(','))
        {
            if (raw.Length == 0) continue;
            if (raw[0] == '~') bots++;
            else { humans++; names.Add(raw); }
        }
        string txt = humans + (humans == 1 ? " player" : " players");
        if (names.Count > 0) txt += ": " + string.Join(", ", names);
        if (bots > 0) txt += "  + " + bots + " bots";
        return txt;
    }

    static void SplitRoster(string roster, out string red, out string blue)
    {
        red = ""; blue = "";
        if (string.IsNullOrEmpty(roster)) return;
        var parts = roster.Split('|');
        red = parts[0];
        if (parts.Length > 1) blue = parts[1];
    }

    static void CountTeams(out int red, out int blue)
    {
        red = 0; blue = 0;
        foreach (var s in FindObjectsByType<PlayerScore>())
        {
            if (s == null || s.IsBot) continue; // humans only
            if (s.Team == 0) red++; else blue++;
        }
    }

    // ---------- UI ----------
    float _lockUntil;   // after Create Lobby: every button / option stays disabled while the lobby is made

    void OnGUI()
    {
        if (MenuFlow.On) return;                 // replaced by the menus (Play, waiting room, pause)
        if (TransportSelector.KcpMode) return;
        GUI.enabled = Time.unscaledTime >= _lockUntil && !Mirror.NetworkServer.active;
        if (EOSManager.instance == null) return;

        if (Busy) { DrawInMatch(); return; }

        switch (_dialog)
        {
            case Dialog.CreateTeam: DrawCreateTeam(); return;
            case Dialog.JoinConfirm: DrawJoinConfirm(); return;
        }

        DrawMain();
    }

    void DrawMain()
    {
        GUILayout.BeginArea(new Rect(Screen.width - 450, 10, 440, Mathf.Min(Screen.height - 20, 900)), GUI.skin.box);
        _mainScroll = GUILayout.BeginScrollView(_mainScroll);
        GUILayout.Label("<b>Epic Online Services</b>", Rich());
        GUILayout.Label("PUID: " + (EOSManager.Initialized ? EOSManager.LocalUserProductIDString : "signing in..."));

        GUI.enabled = EOSManager.Initialized;

        string before = RoomSettings.PlayerName;
        Row("Name", ref RoomSettings.PlayerName, 16);
        if (before != RoomSettings.PlayerName)
            try { PlayerPrefs.SetString("playerName", RoomSettings.PlayerName); } catch { }

        GUILayout.Label("Starting gun:");
        int pick = GUILayout.SelectionGrid(RoomSettings.PrimaryIndex, RoomSettings.PrimaryNames, 4, GUI.skin.toggle);
        if (pick != RoomSettings.PrimaryIndex)
        {
            RoomSettings.PrimaryIndex = pick;
            try { PlayerPrefs.SetInt("primaryGun", pick); } catch { }
        }

        GUILayout.Space(4);
        GUILayout.Label("— Host a game —");
        Row("Room", ref _lobbyName, 24);
        Row("Pass", ref _password, 32);
        RoomSettings.Bots = GUILayout.Toggle(RoomSettings.Bots, " Fill empty slots with bots");
        if (RoomSettings.Bots)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Bots", GUILayout.Width(40));
            RoomSettings.BotDifficulty = GUILayout.Toolbar(RoomSettings.BotDifficulty, RoomSettings.DifficultyNames);
            GUILayout.EndHorizontal();
        }
        GUILayout.BeginHorizontal();
        GUILayout.Label("Map", GUILayout.Width(40));
        RoomSettings.MapIndex = GUILayout.Toolbar(RoomSettings.MapIndex, RoomSettings.MapNames);
        GUILayout.EndHorizontal();
        MatchOptionsUI.Draw();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Sky", GUILayout.Width(40));
        int tod = TimeOfDayApplier.FromName(RoomSettings.TimeOfDay);
        RoomSettings.TimeOfDay = TimeOfDayApplier.Names[GUILayout.SelectionGrid(tod, TimeOfDayApplier.Names, 4)];
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Fog", GUILayout.Width(40));
        int fog = Mathf.RoundToInt(GUILayout.HorizontalSlider(RoomSettings.Fog, 0f, 100f, GUILayout.MinWidth(160f)));
        if (fog != RoomSettings.Fog)
        {
            RoomSettings.Fog = fog;
            try { PlayerPrefs.SetInt("fog", fog); } catch { }
        }
        GUILayout.Label(RoomSettings.Fog + "%" + (RoomSettings.Fog == 0 ? " (clear)" : RoomSettings.Fog >= 70 ? " (thick)" : ""), GUILayout.Width(90));
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Create Lobby")) _dialog = Dialog.CreateTeam;

        GUILayout.Space(6);
        GUILayout.Label("— Join a game —");
        if (GUILayout.Button("Find Lobbies")) FindLobbies();

        if (_rooms.Count > 0)
        {
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(140));
            foreach (var r in _rooms)
            {
                SplitRoster(r.Teams, out string rs, out string bs);
                DescribeSide(rs, out int rh); DescribeSide(bs, out int bh);
                string line = (r.Locked ? "[LOCKED] " : "") + r.Name + "  |  " + r.Mode + "  |  " + r.Sector + (string.IsNullOrEmpty(r.Rules) ? "" : "  |  " + r.Rules) +
                              "\nRED " + rh + "  BLUE " + bh + "  |  bots " + r.Bots + "  |  max " + r.Max;
                if (GUILayout.Button(line)) OpenJoin(r);
            }
            GUILayout.EndScrollView();
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label("ID", GUILayout.Width(30));
        _joinId = GUILayout.TextField(_joinId, 60);
        if (GUILayout.Button("Join...", GUILayout.Width(60)) && !string.IsNullOrEmpty(_joinId.Trim()))
            OpenJoin(new Room { Id = _joinId.Trim(), Name = _joinId.Trim(), Locked = true });
        GUILayout.EndHorizontal();

        GUI.enabled = true;
        GUILayout.Label("Status: " + _status);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void DrawCreateTeam()
    {
        Rect r = Center(400, 175);
        GUILayout.BeginArea(r, GUI.skin.box);
        GUILayout.Label("<b>Create \"" + _lobbyName + "\"</b>", Rich());
        GUILayout.Label(RoomSettings.Mode + "  |  " + RoomSettings.Sector + "  |  " + RoomSettings.RulesText());
        GUILayout.Label(RoomSettings.Mode == "DM" ? "Pick your uniform (no teams in DM):" : RoomSettings.Mode == "Warfare" ? "Pick your team (RED attacks, BLUE defends):" : "Pick your team:");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("RED", GUILayout.Height(36))) { RoomSettings.PreferredTeam = 0; _dialog = Dialog.None; CreateLobby(); }
        if (GUILayout.Button("BLUE", GUILayout.Height(36))) { RoomSettings.PreferredTeam = 1; _dialog = Dialog.None; CreateLobby(); }
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Cancel")) _dialog = Dialog.None;
        GUILayout.EndArea();
    }

    void DrawJoinConfirm()
    {
        Rect r = Center(440, 290);
        GUILayout.BeginArea(r, GUI.skin.box);
        GUILayout.Label("<b>Join \"" + _pending.Name + "\"?</b>", Rich());
        if (!string.IsNullOrEmpty(_pending.Mode))
            GUILayout.Label(_pending.Mode + "  |  " + _pending.Sector + "  |  " + _pending.Rules + "  |  " + _pending.Tod + "  |  bots " + _pending.Bots);

        string red = "?", blue = "?";
        if (!string.IsNullOrEmpty(_pending.Teams))
        {
            SplitRoster(_pending.Teams, out string rs, out string bs);
            GUILayout.Label("<color=#e05050><b>RED</b></color>  " + DescribeSide(rs, out int rh), Rich());
            GUILayout.Label("<color=#5080e0><b>BLUE</b></color>  " + DescribeSide(bs, out int bh), Rich());
            red = rh.ToString(); blue = bh.ToString();
        }
        else GUILayout.Label("Team list not available (old room or ID join).");

        if (_pending.Locked) Row("Pass", ref _joinPassword, 32);

        GUILayout.Label("Pick your team:");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Join RED  (" + red + ")", GUILayout.Height(36))) { RoomSettings.PreferredTeam = 0; ConfirmJoin(); }
        if (GUILayout.Button("Join BLUE  (" + blue + ")", GUILayout.Height(36))) { RoomSettings.PreferredTeam = 1; ConfirmJoin(); }
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Cancel")) _dialog = Dialog.None;
        GUILayout.EndArea();
    }

    void DrawInMatch()
    {
        // Only draw while the cursor is free (Esc), so it never covers the game or eats clicks.
        if (GameInput.Captured) return;

        GUILayout.BeginArea(new Rect(Screen.width - 300, 10, 290, 130), GUI.skin.box);
        string id = EOSTransport.ConnectedToLobby ? EOSTransport.ConnectedLobbyInfo.LobbyId : "-";
        GUILayout.Label(NetworkServer.active ? "Hosting" :
                        NetworkClient.isConnected ? "Connected" : "Connecting...");
        GUILayout.Label("Lobby: " + id);
        CountTeams(out int red, out int blue);
        GUILayout.Label("RED " + red + "     BLUE " + blue);
        if (GUILayout.Button(NetworkServer.active ? "Close room" : "Leave")) Leave();
        GUILayout.EndArea();
    }

    // ---------- actions ----------
    void OpenJoin(Room r)
    {
        _pending = r;
        _joinPassword = "";
        _dialog = Dialog.JoinConfirm;
    }

    void ConfirmJoin()
    {
        _dialog = Dialog.None;
        RoomSettings.Password = _joinPassword;
        _status = "joining " + _pending.Name;
        try { EOSTransport.JoinLobbyByID(_pending.Id); }
        catch (Exception e)
        {
            _status = "join failed: " + e.Message;
            Debug.LogError("[EosLobbyHUD] join failed: " + e);
        }
    }

    void CreateLobby()
    {
        _lockUntil = Time.unscaledTime + 20f;
        string name = string.IsNullOrWhiteSpace(_lobbyName) ? "My Room" : _lobbyName.Trim();
        // EOS ids must be URL-safe: keep letters/digits/dash only.
        var safe = new System.Text.StringBuilder();
        foreach (char c in name) safe.Append(char.IsLetterOrDigit(c) ? c : '-');
        string id = safe + "-" + DateTime.UtcNow.ToString("yyMMddHHmmss");
        if (id.Length < 4) id = "room-" + id;
        if (id.Length > 60) id = id.Substring(id.Length - 60);

        _status = "creating " + name;
        try
        {
            RoomSettings.RoomName = name;
            RoomSettings.Password = _password;
            RoomSettings.Normalize();
            NetworkManager.singleton.onlineScene = RoomSettings.MapScenes[Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapScenes.Length - 1)];
            _lastTeams = "";
            var attrs = RoomSettings.Build();
            attrs.Add(new AttributeData { Key = KeyTeams, Value = "|" });
            EOSTransport.CreateLobby(id, (uint)RoomSettings.MaxHumans, attrs);
            _joinId = id;
            _status = "create requested";
        }
        catch (Exception e)
        {
            _status = "create failed: " + e.Message;
            Debug.LogError("[EosLobbyHUD] create failed: " + e);
        }
    }

    /// <summary>Leave the room or match (the host closes it for everyone).</summary>
    public static void LeaveMatch()
    {
        if (MenuFlow.On) { Lobby.Leave(); return; }
        if (_instance != null) _instance.Leave();
        else { NetworkManager.singleton?.StopHost(); NetworkManager.singleton?.StopClient(); }
    }

    void Leave()
    {
        try
        {
            if (EOSTransport.ConnectedToLobby) EOSTransport.LeaveLobby();
            else { NetworkManager.singleton.StopHost(); NetworkManager.singleton.StopClient(); }
            _status = "left";
        }
        catch (Exception e) { Debug.LogError("[EosLobbyHUD] leave failed: " + e); }
    }

    void FindLobbies()
    {
        _status = "searching...";
        _rooms.Clear();
        try
        {
            EOSTransport.FindLobbies(list =>
            {
                try
                {
                    _rooms.Clear();
                    if (list == null) { _status = "search returned nothing"; return; }
                    foreach (var d in list)
                    {
                        if (d == null) continue;
                        var copyopt = new LobbyDetailsCopyInfoOptions();
                        if (d.CopyInfo(ref copyopt, out LobbyDetailsInfo? info) != Epic.OnlineServices.Result.Success) continue;
                        if (string.IsNullOrEmpty(info?.LobbyId)) continue;

                        string name = Attr(d, RoomSettings.KeyName);
                        _rooms.Add(new Room
                        {
                            Id = info.Value.LobbyId,
                            Name = string.IsNullOrEmpty(name) ? info.Value.LobbyId : name,
                            Mode = Attr(d, RoomSettings.KeyMode),
                            Sector = Attr(d, RoomSettings.KeySector),
                            Rules = Attr(d, RoomSettings.KeyRules),
                            Tod = Attr(d, RoomSettings.KeyTimeOfDay),
                            Bots = Attr(d, RoomSettings.KeyBots) == "on"
                                   ? Attr(d, RoomSettings.KeyBotDifficulty) is string bd && bd.Length > 0 ? bd : "on"
                                   : "off",
                            Max = Attr(d, RoomSettings.KeyMaxHumans),
                            Teams = Attr(d, KeyTeams),
                            // Attr() returns "on"/"off" for bools (was compared to "True" before, so LOCKED never showed)
                            Locked = Attr(d, RoomSettings.KeyHasPassword) == "on",
                        });
                    }
                    _status = "found " + _rooms.Count;
                }
                catch (Exception e)
                {
                    _status = "search callback failed";
                    Debug.LogError("[EosLobbyHUD] search callback failed: " + e);
                }
            });
        }
        catch (Exception e)
        {
            _status = "search failed: " + e.Message;
            Debug.LogError("[EosLobbyHUD] search failed: " + e);
        }
    }

    // ---------- helpers ----------
    static string Attr(LobbyDetails details, string key)
    {
        var opt = new LobbyDetailsCopyAttributeByKeyOptions { AttrKey = key };
        if (details.CopyAttributeByKey(ref opt, out LobbyAttribute? attr) != Epic.OnlineServices.Result.Success) return "";
        if (!attr.HasValue) return "";
        AttributeData? data = attr.Value.Data;
        if (!data.HasValue) return "";
        var v = data.Value.Value;
        var s = v.AsUtf8;
        if (s != null && s.Bytes != null) return s.ToString();
        if (v.AsBool.HasValue) return v.AsBool.Value ? "on" : "off";
        if (v.AsInt64.HasValue) return v.AsInt64.Value.ToString();
        return "";
    }

    static void Row(string label, ref string value, int max)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(40));
        value = GUILayout.TextField(value ?? "", max);
        GUILayout.EndHorizontal();
    }

    static Rect Center(float w, float h) => new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);

    static GUIStyle Rich()
    {
        var st = new GUIStyle(GUI.skin.label) { richText = true };
        return st;
    }
}
