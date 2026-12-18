using System;
using System.Collections.Generic;
using Epic.OnlineServices.Lobby;
using EpicTransport;
using Mirror;
using UnityEngine;
using LobbyAttribute = Epic.OnlineServices.Lobby.Attribute;

// Rooms for the menus: create, find, join and leave - online through Epic Online Services, or on the local network
// (LAN, no account needed). Every room made here opens in the waiting room (RoomFlow): the host starts the match
// when everyone is in. Errors never hang the menus: every request has a time limit and ends in Failed(message).
public static class Lobby
{
    public struct Room
    {
        public string Id, Name, Mode, Sector, Tod, Bots, Rules, State, Teams;
        public int Max, Red, Blue, BotsIn;
        public bool Locked;
        public bool Playing => State == "playing";
    }

    public static readonly List<Room> Rooms = new List<Room>();
    public static bool Searching { get; private set; }
    public static float SearchedAt { get; private set; } = -1f;
    public static string Status { get; private set; } = "";
    /// <summary>A create or join is under way (the menus show a "please wait" box).</summary>
    public static bool Working => _until > 0f;
    public static string WorkingText { get; private set; } = "";
    /// <summary>The last request failed: the message for the player (the menus show it once and clear it).</summary>
    public static event Action<string> Failed;
    /// <summary>The room list changed.</summary>
    public static event Action Listed;

    public static bool Lan { get; private set; }
    public static string LanAddress = "127.0.0.1";
    public static int LanPort = 7900;

    /// <summary>Signed in to Epic Online Services (online rooms possible).</summary>
    public static bool Online => EOSManager.instance != null && EOSManager.Initialized;
    public static string RoomId => !Lan && EOSTransport.instance != null && EOSTransport.ConnectedToLobby ? EOSTransport.ConnectedLobbyInfo.LobbyId : "";

    static float _until, _abandon;
    static Runner _run;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Rooms.Clear(); Searching = false; SearchedAt = -1f; _until = 0f; _run = null; Failed = null; Listed = null; Lan = false; }

    static void Ensure()
    {
        if (_run != null) return;
        var go = new GameObject("Lobby");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _run = go.AddComponent<Runner>();
    }

    static void Work(string text, float seconds) { Ensure(); WorkingText = text; _until = Time.unscaledTime + seconds; }
    static void Done() { _until = 0f; WorkingText = ""; }
    static void Fail(string msg)
    {
        Debug.LogWarning("[Lobby] " + msg);
        Done();
        Status = msg;
        try { Failed?.Invoke(msg); } catch (Exception e) { Debug.LogException(e); }
    }

    // ---------------------------------------------------------------- create
    /// <summary>Make a room with the settings in RoomSettings (name, password, mode ...) and wait in it.</summary>
    public static void Create(bool lan)
    {
        if (NetworkServer.active || NetworkClient.active) { Fail("You are already in a room."); return; }
        var nm = NetworkManager.singleton;
        if (nm == null) { Fail("The network is not ready yet."); return; }
        RoomSettings.Normalize();
        string map = RoomSettings.MapScenes[Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapScenes.Length - 1)];
        Lan = lan;
        if (lan)
        {
            try
            {
                int port = TransportSelector.FreePort(LanPort);
                TransportSelector.EnableKcp(port, "localhost");
                RoomFlow.BeginHost(map);
                nm.StartHost();
                Status = "hosting on the local network, port " + port;
            }
            catch (Exception e) { RoomFlow.End(); Fail("Could not open the LAN room: " + e.Message); }
            return;
        }

        if (!Online) { Fail("Not signed in to the online service. Check the internet connection, or play on the local network (LAN)."); return; }
        TransportSelector.EnableEos();
        string name = string.IsNullOrWhiteSpace(RoomSettings.RoomName) ? "My Room" : RoomSettings.RoomName.Trim();
        RoomSettings.RoomName = name;
        // Epic room ids must be URL-safe: letters, digits and dashes
        var safe = new System.Text.StringBuilder();
        foreach (char c in name) safe.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '-');
        string id = safe + "-" + DateTime.UtcNow.ToString("yyMMddHHmmss");
        if (id.Length < 4) id = "room-" + id;
        if (id.Length > 60) id = id.Substring(id.Length - 60);
        try
        {
            RoomFlow.BeginHost(map);
            var attrs = RoomSettings.Build();
            attrs.Add(new AttributeData { Key = EosLobbyHUD.KeyTeams, Value = "|" });
            Work("CREATING ROOM", 20f);
            EOSTransport.CreateLobby(id, (uint)RoomSettings.MaxHumans, attrs);
            Status = "creating " + name;
        }
        catch (Exception e) { RoomFlow.End(); Fail("Could not create the room: " + e.Message); }
    }

    // ---------------------------------------------------------------- find
    public static void Find()
    {
        if (!Online) { Rooms.Clear(); Status = "offline"; Listed?.Invoke(); return; }
        if (Searching) return;
        Ensure();
        TransportSelector.EnableEos();
        Searching = true;
        Status = "searching";
        try
        {
            EOSTransport.FindLobbies(list =>
            {
                Searching = false;
                SearchedAt = Time.unscaledTime;
                Rooms.Clear();
                try
                {
                    if (list != null)
                        foreach (var d in list)
                        {
                            if (d == null) continue;
                            var copyopt = new LobbyDetailsCopyInfoOptions();
                            if (d.CopyInfo(ref copyopt, out LobbyDetailsInfo? info) != Epic.OnlineServices.Result.Success || string.IsNullOrEmpty(info?.LobbyId)) continue;
                            Rooms.Add(Read(d, info.Value.LobbyId));
                        }
                    Status = Rooms.Count + (Rooms.Count == 1 ? " room" : " rooms");
                }
                catch (Exception e) { Status = "search failed"; Debug.LogError("[Lobby] search callback failed: " + e); }
                Listed?.Invoke();
            });
        }
        catch (Exception e) { Searching = false; Status = "search failed"; Debug.LogError("[Lobby] search failed: " + e); Listed?.Invoke(); }
    }

    static Room Read(LobbyDetails d, string id)
    {
        string name = Attr(d, RoomSettings.KeyName);
        var r = new Room
        {
            Id = id,
            Name = string.IsNullOrEmpty(name) ? id : name,
            Mode = Attr(d, RoomSettings.KeyMode),
            Sector = Attr(d, RoomSettings.KeySector),
            Rules = Attr(d, RoomSettings.KeyRules),
            Tod = Attr(d, RoomSettings.KeyTimeOfDay),
            Bots = Attr(d, RoomSettings.KeyBots) == "on" ? (Attr(d, RoomSettings.KeyBotDifficulty) is string bd && bd.Length > 0 ? bd : "on") : "off",
            State = Attr(d, RoomSettings.KeyState),
            Teams = Attr(d, EosLobbyHUD.KeyTeams),
            Locked = Attr(d, RoomSettings.KeyHasPassword) == "on",
        };
        int.TryParse(Attr(d, RoomSettings.KeyMaxHumans), out r.Max);
        Count(r.Teams, out r.Red, out r.Blue, out r.BotsIn);
        return r;
    }

    /// <summary>"Ali,~Bot 1|Sam" -> people per side and bots.</summary>
    public static void Count(string roster, out int red, out int blue, out int bots)
    {
        red = blue = bots = 0;
        if (string.IsNullOrEmpty(roster)) return;
        var sides = roster.Split('|');
        for (int s = 0; s < sides.Length && s < 2; s++)
            foreach (var n in sides[s].Split(','))
            {
                if (n.Length == 0) continue;
                if (n[0] == '~') bots++;
                else if (s == 0) red++; else blue++;
            }
    }

    // ---------------------------------------------------------------- join
    public static void Join(Room r, string password) => JoinId(r.Id, password, r.Red <= r.Blue ? 0 : 1);

    public static void JoinId(string id, string password, int team = 0)
    {
        id = (id ?? "").Trim();
        if (id.Length == 0) { Fail("Type a room ID first."); return; }
        if (NetworkServer.active || NetworkClient.active) { Fail("You are already in a room."); return; }
        if (!Online) { Fail("Not signed in to the online service."); return; }
        TransportSelector.EnableEos();
        Lan = false;
        RoomSettings.Password = password ?? "";
        RoomSettings.PreferredTeam = team;
        try
        {
            RoomFlow.BeginClient();
            Work("JOINING ROOM", 20f);
            EOSTransport.JoinLobbyByID(id);
        }
        catch (Exception e) { RoomFlow.End(); Fail("Could not join: " + e.Message); }
    }

    public static void JoinLan(string address, int port, string password)
    {
        if (NetworkServer.active || NetworkClient.active) { Fail("You are already in a room."); return; }
        address = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
        LanAddress = address; LanPort = port;
        Lan = true;
        RoomSettings.Password = password ?? "";
        try
        {
            TransportSelector.EnableKcp(port, address);
            NetworkManager.singleton.networkAddress = address;
            RoomFlow.BeginClient();
            Work("CONNECTING TO " + address, 12f);
            NetworkManager.singleton.StartClient();
        }
        catch (Exception e) { RoomFlow.End(); Fail("Could not connect: " + e.Message); }
    }

    // ---------------------------------------------------------------- leave
    /// <summary>Leave the room or match; the host closes it for everyone.</summary>
    public static void Leave()
    {
        if (Working) _abandon = Time.unscaledTime + 30f;     // a room that is still being made: close it when it arrives
        Done();
        try
        {
            if (EOSTransport.instance != null && EOSTransport.ConnectedToLobby) EOSTransport.LeaveLobby();
            else
            {
                var nm = NetworkManager.singleton;
                if (nm != null) { if (NetworkServer.active) nm.StopHost(); else nm.StopClient(); }
            }
        }
        catch (Exception e) { Debug.LogError("[Lobby] leave failed: " + e); }
        RoomFlow.End();
    }

    // ---------------------------------------------------------------- host: keep the room list right
    /// <summary>The host changed a setting: tell the room list and everyone in the room.</summary>
    public static void PushSettings()
    {
        RoomSettings.Normalize();
        RoomFlow.Broadcast();
        if (!NetworkServer.active || Lan || EOSTransport.instance == null || !EOSTransport.ConnectedToLobby) return;
        try { foreach (var a in RoomSettings.Build()) EOSTransport.UpdateAttribute(a); }
        catch (Exception e) { Debug.LogWarning("[Lobby] settings update failed: " + e.Message); }
    }

    static string Attr(LobbyDetails details, string key)
    {
        var opt = new LobbyDetailsCopyAttributeByKeyOptions { AttrKey = key };
        if (details.CopyAttributeByKey(ref opt, out LobbyAttribute? attr) != Epic.OnlineServices.Result.Success || !attr.HasValue) return "";
        AttributeData? data = attr.Value.Data;
        if (!data.HasValue) return "";
        var v = data.Value.Value;
        var s = v.AsUtf8;
        if (s != null && s.Bytes != null) return s.ToString();
        if (v.AsBool.HasValue) return v.AsBool.Value ? "on" : "off";
        if (v.AsInt64.HasValue) return v.AsInt64.Value.ToString();
        return "";
    }

    class Runner : MonoBehaviour
    {
        float _nextPush; string _lastTeams = "", _lastState = "";
        bool _wasIn;

        void Update()
        {
            bool inRoom = NetworkServer.active || NetworkClient.isConnected;
            if (_abandon > Time.unscaledTime && !RoomFlow.Active && (NetworkServer.active || NetworkClient.active))
            {
                _abandon = 0f;
                Leave();
                return;
            }
            if (Working)
            {
                // done: we are in (the host is up, or our client is connected and accepted)
                if (NetworkServer.active || (NetworkClient.isConnected && NetworkClient.connection != null && NetworkClient.connection.isAuthenticated)) Done();
                else if (Time.unscaledTime > _until)
                {
                    string what = WorkingText;
                    Leave();
                    Fail(what.StartsWith("CREATING") ? "The room could not be made in time. Check the internet connection and try again."
                                                     : "No answer from the room. It may be closed or full, or the password is wrong.");
                }
            }
            else if (_wasIn && !inRoom && RoomFlow.Active)
            {
                // thrown out: wrong password, the host closed the room, or the connection dropped
                RoomFlow.End();
                Fail("You left the room: the host closed it, the password was wrong, or the connection dropped.");
            }
            _wasIn = inRoom;

            // the host keeps the room list's team lists and state up to date
            if (!NetworkServer.active || Lan || EOSTransport.instance == null || !EOSTransport.ConnectedToLobby) return;
            if (Time.unscaledTime < _nextPush) return;
            _nextPush = Time.unscaledTime + 2f;
            string teams = RoomFlow.Active && !RoomFlow.Started ? RoomFlow.Roster() : EosLobbyHUD.BuildRoster();
            string state = RoomFlow.Active && !RoomFlow.Started ? "waiting" : "playing";
            try
            {
                if (teams != null && teams != _lastTeams) { _lastTeams = teams; EOSTransport.UpdateAttribute(new AttributeData { Key = EosLobbyHUD.KeyTeams, Value = teams }); }
                if (state != _lastState) { _lastState = state; EOSTransport.UpdateAttribute(new AttributeData { Key = RoomSettings.KeyState, Value = state }); }
            }
            catch (Exception e) { Debug.LogWarning("[Lobby] room list update failed: " + e.Message); }
        }
    }
}
