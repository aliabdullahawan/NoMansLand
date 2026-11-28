using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Epic.OnlineServices.Lobby;
using EpicTransport;
using Mirror;
using UnityEngine;

public class EOSAutoTest : MonoBehaviour
{
    const string Tag = "[AUTOTEST] ";
    const float InitTimeout = 45f;
    const float ResultDelay = 75f;

    bool _everConnected;
    bool _everHadClient;

    string _role;
    string _lobbyArg;
    bool _playMode;
    bool _resultLogged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        try
        {
            string role = ParseRole();
            if (string.IsNullOrEmpty(role)) return;

            GameObject go = new GameObject("EOSAutoTest");
            DontDestroyOnLoad(go);
            EOSAutoTest test = go.AddComponent<EOSAutoTest>();
            test._role = role;
            test._lobbyArg = ArgValue("-eosLobby");
            test._playMode = HasFlag("-eosPlay");
            Debug.Log(Tag + "role=" + role + " play=" + test._playMode + " lobby=" + (test._lobbyArg ?? "auto"));
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "bootstrap failed: " + e);
        }
    }

    static string ArgValue(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return null;
    }

    static bool HasFlag(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == name) return true;
        }
        return false;
    }

    static string LobbyFilePath()
    {
        try
        {
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), "EOS_LobbyId.txt");
        }
        catch
        {
            return "EOS_LobbyId.txt";
        }
    }

    static string ParseRole()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-eosRole")
            {
                string value = args[i + 1];
                if (value == "host" || value == "client") return value;
            }
        }
        return null;
    }

    static bool IsKcpMode()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-transport" && args[i + 1] == "kcp") return true;
        }
        return false;
    }

    static string ParseKcpAddress()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-kcpAddress") return args[i + 1];
        }
        return "127.0.0.1";
    }

    void Start()
    {
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        float start = Time.realtimeSinceStartup;
        bool kcp = IsKcpMode();

        if (!kcp)
        {
            while (!EOSManager.Initialized && Time.realtimeSinceStartup - start < InitTimeout)
                yield return new WaitForSeconds(0.25f);

            if (!EOSManager.Initialized)
            {
                Debug.LogError(Tag + "not initialized after " + InitTimeout + "s");
                LogResult(false);
                yield break;
            }

            Debug.Log(Tag + "initialized PUID=" + EOSManager.LocalUserProductIDString);
        }

        if (_role == "host") StartCoroutine(kcp ? KcpHostFlow() : HostFlow());
        else StartCoroutine(kcp ? KcpClientFlow() : ClientFlow());

        yield return new WaitForSeconds(ResultDelay);

        bool connected = _role == "host"
            ? (_everHadClient && NetworkServer.active)
            : _everConnected;

        if (_playMode)
        {
            Debug.Log(Tag + "play mode: staying connected, connected=" + connected);
            yield break;
        }

        LogResult(connected);
    }

    IEnumerator KcpHostFlow()
    {
        try
        {
            NetworkManager.singleton.StartHost();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "StartHost failed: " + e);
        }

        float start = Time.realtimeSinceStartup;
        bool readyLogged = false;
        while (Time.realtimeSinceStartup - start < InitTimeout)
        {
            if (NetworkServer.active && !readyLogged)
            {
                readyLogged = true;
                Debug.Log(Tag + "host ready");
            }

            if (NetworkServer.active && NetworkServer.connections.Count > 0 && !_everHadClient)
            {
                _everHadClient = true;
                Debug.Log(Tag + "host saw client connections=" + NetworkServer.connections.Count);
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    IEnumerator KcpClientFlow()
    {
        yield return new WaitForSeconds(3f);

        try
        {
            NetworkManager.singleton.networkAddress = ParseKcpAddress();
            NetworkManager.singleton.StartClient();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "StartClient failed: " + e);
        }

        float start = Time.realtimeSinceStartup;
        bool connectedLogged = false;
        while (Time.realtimeSinceStartup - start < InitTimeout)
        {
            if (NetworkClient.active && NetworkClient.isConnected)
            {
                _everConnected = true;
                if (!connectedLogged)
                {
                    connectedLogged = true;
                    Debug.Log(Tag + "client connected");
                }
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    IEnumerator HostFlow()
    {
        try
        {
            string lobbyId = "at" + DateTime.UtcNow.ToString("yyMMddHHmmss");
            Debug.Log(Tag + "creating lobby=" + lobbyId);
            EOSTransport.CreateLobby(lobbyId, 4);
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "CreateLobby failed: " + e);
        }

        float start = Time.realtimeSinceStartup;
        bool lobbyLogged = false;
        while (Time.realtimeSinceStartup - start < InitTimeout)
        {
            try
            {
                if (!lobbyLogged && EOSTransport.ConnectedToLobby)
                {
                    lobbyLogged = true;
                    string id = EOSTransport.ConnectedLobbyInfo.LobbyId;
                    Debug.Log(Tag + "host lobby=" + id);
                    try
                    {
                        File.WriteAllText(LobbyFilePath(), id);
                        Debug.Log(Tag + "lobby id written to " + LobbyFilePath());
                    }
                    catch (Exception fe)
                    {
                        Debug.LogWarning(Tag + "could not write lobby file: " + fe.Message);
                    }
                }

                if (NetworkServer.active)
                {
                    Debug.Log(Tag + "host ready");
                    yield break;
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "host poll failed: " + e);
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    IEnumerator ClientFlow()
    {
        yield return new WaitForSeconds(5f);

        bool joined = false;

        if (!string.IsNullOrEmpty(_lobbyArg))
        {
            Debug.Log(Tag + "joining lobby=" + _lobbyArg + " (from -eosLobby)");
            try
            {
                EOSTransport.JoinLobbyByID(_lobbyArg);
                joined = true;
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "JoinLobbyByID failed: " + e);
            }
        }

        for (int attempt = 1; attempt <= 8 && !joined; attempt++)
        {
            Debug.Log(Tag + "finding lobbies attempt=" + attempt);
            bool found = false;

            try
            {
                EOSTransport.FindLobbies(lobbies =>
                {
                    try
                    {
                        if (lobbies == null || lobbies.Count == 0) return;

                        string id = null;
                        foreach (var details in lobbies)
                        {
                            if (details == null) continue;
                            LobbyDetailsCopyInfoOptions copyopt = new LobbyDetailsCopyInfoOptions();
                            if (details.CopyInfo(ref copyopt, out LobbyDetailsInfo? info) != Epic.OnlineServices.Result.Success) continue;
                            string candidate = info?.LobbyId;
                            if (!string.IsNullOrEmpty(candidate))
                            {
                                id = candidate;
                                break;
                            }
                        }

                        if (string.IsNullOrEmpty(id)) return;

                        found = true;
                        Debug.Log(Tag + "joining lobby=" + id);
                        EOSTransport.JoinLobbyByID(id);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError(Tag + "FindLobbies callback failed: " + e);
                    }
                });
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "FindLobbies failed: " + e);
            }

            yield return new WaitForSeconds(4f);
            joined = found;
        }

        if (!joined) Debug.LogError(Tag + "no lobbies found after 8 attempts");

        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < InitTimeout)
        {
            try
            {
                if (NetworkClient.active && NetworkClient.isConnected)
                {
                    Debug.Log(Tag + "client connected");
                    yield break;
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "client poll failed: " + e);
            }

            yield return new WaitForSeconds(0.25f);
        }
    }

    void LogResult(bool connected)
    {
        if (_resultLogged) return;
        _resultLogged = true;

        try
        {
            string puid = IsKcpMode() ? "none" : EOSManager.LocalUserProductIDString;
            Debug.Log(Tag + "RESULT connected=" + connected + " puid=" + puid);
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "RESULT log failed: " + e);
        }

        Application.Quit(connected ? 0 : 1);
    }
}
