using EpicTransport;
using Mirror;
using UnityEngine;

public class KcpHUD : MonoBehaviour
{
    [SerializeField] string _address = "127.0.0.1";
    [SerializeField] int _port = 7900; // outside EOS P2P's default 7777-7876 range

    static KcpHUD _instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("KcpHUD");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<KcpHUD>();
    }
    void Start()
    {
        StartCoroutine(HideEosHud());
    }

    System.Collections.IEnumerator HideEosHud()
    {
        for (int i = 0; i < 60; i++)
        {
            if (!TransportSelector.KcpMode) yield break;

            EOSHUD[] huds = Object.FindObjectsByType<EOSHUD>(FindObjectsInactive.Include);
            if (huds != null && huds.Length > 0)
            {
                for (int j = 0; j < huds.Length; j++) huds[j].enabled = false;
                Debug.Log("[KcpHUD] disabled EOSHUD count=" + huds.Length);
                yield break;
            }

            yield return null;
        }
    }

    GUIStyle _line;

    void OnGUI()
    {
        if (NetworkManager.singleton == null) return;
        if (!TransportSelector.KcpMode || MenuFlow.On) return;

        // in a match: one quiet line in the corner instead of the whole panel, and [H] / [J] do nothing
        if (NetworkServer.active || NetworkClient.active)
        {
            if (_line == null)
                _line = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontSize = 12, normal = { textColor = new Color(1f, 1f, 1f, 0.55f) } };
            string s = NetworkServer.active ? "LAN host  port " + TransportSelector.Port + "  players " + NetworkServer.connections.Count   // the host's own connection is one of them
                     : NetworkClient.isConnected ? "LAN  connected to " + _address
                     : "LAN  connecting to " + _address + "...";
            GUI.Label(new Rect(Screen.width - 330, 4, 320, 20), s, _line);
            return;
        }

        if (Event.current.type == EventType.KeyDown)
        {
            if (Event.current.keyCode == KeyCode.H) { Host(); Event.current.Use(); }
            else if (Event.current.keyCode == KeyCode.J) { Join(); Event.current.Use(); }
        }

        GUILayout.BeginArea(new Rect(Screen.width - 450, 10, 440, 500), GUI.skin.box);
        GUILayout.Label("LAN / Localhost (KCP)  [H]ost  [J]oin");

        if (GUILayout.Button("Host")) Host();
        if (GUILayout.Button("Join")) Join();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Address", GUILayout.Width(60));
        _address = GUILayout.TextField(_address, 40);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Port", GUILayout.Width(60));
        string portText = GUILayout.TextField(_port.ToString(), 5);
        int parsed;
        if (int.TryParse(portText, out parsed)) _port = parsed;
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        MatchOptionsUI.Draw();

        GUILayout.EndArea();
    }

    void Host()
    {
        RoomSettings.Normalize();
        _port = TransportSelector.FreePort(_port); // the label below shows the port actually used
        TransportSelector.EnableKcp(_port, _address);
        NetworkManager.singleton.StartHost();
    }

    void Join()
    {
        TransportSelector.EnableKcp(_port, _address);
        NetworkManager.singleton.networkAddress = _address;
        NetworkManager.singleton.StartClient();
    }
}
