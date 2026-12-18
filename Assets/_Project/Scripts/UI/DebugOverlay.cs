using EpicTransport;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// F3 debug overlay (GDD Appendix F.8): FPS, RTT, humans, bots, lobby id, role, connection state.
public class DebugOverlay : MonoBehaviour
{
    bool _show;
    public static bool Shown { get; private set; }    // the HUD hides its own FPS counter while this is open
    float _fps, _fpsTimer;
    int _frames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("DebugOverlay");
        DontDestroyOnLoad(go);
        go.AddComponent<DebugOverlay>();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.f3Key.wasPressedThisFrame) _show = !_show;
        Shown = _show;

        _frames++;
        _fpsTimer += Time.unscaledDeltaTime;
        if (_fpsTimer >= 0.5f) { _fps = _frames / _fpsTimer; _frames = 0; _fpsTimer = 0f; }
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!_show) return;

        int humans = 0, bots = 0;
        foreach (var s in FindObjectsByType<PlayerScore>())
        {
            if (s == null) continue;
            if (s.IsBot) bots++; else humans++;
        }

        string role = NetworkServer.active && NetworkClient.active ? "HOST"
                    : NetworkServer.active ? "SERVER"
                    : NetworkClient.active ? "CLIENT" : "OFFLINE";
        string state = NetworkClient.isConnected ? "connected"
                     : NetworkClient.active ? "connecting" : "disconnected";
        string lobby = EOSTransport.ConnectedToLobby && EOSTransport.ConnectedLobbyInfo != null
                     ? EOSTransport.ConnectedLobbyInfo.LobbyId : "-";
        string rtt = NetworkClient.isConnected && !NetworkServer.active
                     ? Mathf.RoundToInt((float)(NetworkTime.rtt * 1000.0)) + " ms" : "- (host)";

        GUILayout.BeginArea(new Rect(10, 10, 300, 170), GUI.skin.box);
        GUILayout.Label("DEBUG  [F3]");
        GUILayout.Label("FPS: " + Mathf.RoundToInt(_fps));
        GUILayout.Label("RTT: " + rtt);
        GUILayout.Label("Role: " + role + "   State: " + state);
        GUILayout.Label("Humans: " + humans + "   Bots: " + bots);
        GUILayout.Label("Lobby: " + lobby);
        GUILayout.EndArea();
    }
}
