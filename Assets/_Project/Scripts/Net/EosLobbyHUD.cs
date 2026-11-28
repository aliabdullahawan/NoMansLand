using System;
using System.Collections.Generic;
using Epic.OnlineServices.Lobby;
using EpicTransport;
using Mirror;
using UnityEngine;

public class EosLobbyHUD : MonoBehaviour
{
    [SerializeField] string _lobbyName = "nomansland";
    [SerializeField] string _joinId = "";
    [SerializeField] int _maxPlayers = 8;

    static EosLobbyHUD _instance;

    string _status = "idle";
    string _lobbyId = "";
    List<string> _found = new List<string>();
    Vector2 _scroll;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("EosLobbyHUD");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<EosLobbyHUD>();
    }

    void OnGUI()
    {
        if (TransportSelector.KcpMode) return;
        if (EOSManager.instance == null) return;

        if (Event.current.type == EventType.KeyDown)
        {
            if (Event.current.keyCode == KeyCode.C) { CreateLobby(); Event.current.Use(); }
            else if (Event.current.keyCode == KeyCode.F) { FindLobbies(); Event.current.Use(); }
            else if (Event.current.keyCode == KeyCode.J && !string.IsNullOrEmpty(_joinId)) { Join(_joinId); Event.current.Use(); }
        }

        GUILayout.BeginArea(new Rect(Screen.width - 340, 10, 330, 420), GUI.skin.box);
        GUILayout.Label("Epic Online Services   [C]reate [F]ind [J]oin");

        GUILayout.Label("PUID: " + (EOSManager.Initialized ? EOSManager.LocalUserProductIDString : "signing in..."));

        bool busy = NetworkServer.active || NetworkClient.active;
        GUI.enabled = !busy && EOSManager.Initialized;

        GUILayout.BeginHorizontal();
        GUILayout.Label("Lobby", GUILayout.Width(48));
        _lobbyName = GUILayout.TextField(_lobbyName, 40);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Create Lobby")) CreateLobby();

        if (GUILayout.Button("Find Lobbies")) FindLobbies();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Join ID", GUILayout.Width(48));
        _joinId = GUILayout.TextField(_joinId, 60);
        GUILayout.EndHorizontal();

        if (GUILayout.Button("Join by ID") && !string.IsNullOrEmpty(_joinId)) Join(_joinId);

        GUI.enabled = true;

        if (_found.Count > 0)
        {
            GUILayout.Label("Found " + _found.Count + ":");
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(90));
            for (int i = 0; i < _found.Count; i++)
            {
                if (GUILayout.Button(_found[i])) Join(_found[i]);
            }
            GUILayout.EndScrollView();
        }

        GUILayout.Label("Status: " + _status);
        if (!string.IsNullOrEmpty(_lobbyId)) GUILayout.Label("Lobby: " + _lobbyId);

        if (NetworkServer.active) GUILayout.Label("Hosting, players=" + (NetworkServer.connections.Count + 1));
        else if (NetworkClient.active && NetworkClient.isConnected) GUILayout.Label("Connected");
        else if (NetworkClient.active) GUILayout.Label("Connecting...");

        GUILayout.EndArea();
    }

    void CreateLobby()
    {
        string id = _lobbyName.Replace(" ", "-");
        if (id.Length < LobbyInterface.MIN_LOBBYIDOVERRIDE_LENGTH) id = id.PadRight(LobbyInterface.MIN_LOBBYIDOVERRIDE_LENGTH, '0');

        _status = "creating " + id;
        try
        {
            EOSTransport.CreateLobby(id, (uint)_maxPlayers);
            _lobbyId = id;
            _joinId = id;
            _status = "create requested";
        }
        catch (Exception e)
        {
            _status = "create failed: " + e.Message;
            Debug.LogError("[EosLobbyHUD] create failed: " + e);
        }
    }

    void FindLobbies()
    {
        _status = "searching";
        _found.Clear();

        try
        {
            EOSTransport.FindLobbies(list =>
            {
                try
                {
                    if (list == null) { _status = "search returned null"; return; }

                    for (int i = 0; i < list.Count; i++)
                    {
                        LobbyDetailsCopyInfoOptions copyopt = new LobbyDetailsCopyInfoOptions();
                        if (list[i].CopyInfo(ref copyopt, out LobbyDetailsInfo? info) != Epic.OnlineServices.Result.Success) continue;
                        string candidate = info?.LobbyId;
                        if (!string.IsNullOrEmpty(candidate) && !_found.Contains(candidate)) _found.Add(candidate);
                    }

                    _status = "found " + _found.Count;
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

    void Join(string id)
    {
        _status = "joining " + id;
        try
        {
            EOSTransport.JoinLobbyByID(id);
            _lobbyId = id;
        }
        catch (Exception e)
        {
            _status = "join failed: " + e.Message;
            Debug.LogError("[EosLobbyHUD] join failed: " + e);
        }
    }
}
