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

    void OnGUI()
    {
        if (NetworkManager.singleton == null) return;
        if (!TransportSelector.KcpMode) return;

        if (Event.current.type == EventType.KeyDown)
        {
            if (Event.current.keyCode == KeyCode.H) { Host(); Event.current.Use(); }
            else if (Event.current.keyCode == KeyCode.J) { Join(); Event.current.Use(); }
        }

        GUILayout.BeginArea(new Rect(Screen.width - 340, 10, 320, 190), GUI.skin.box);
        GUILayout.Label("LAN / Localhost (KCP)  [H]ost  [J]oin");

        bool busy = NetworkServer.active || NetworkClient.active;
        GUI.enabled = !busy;

        if (GUILayout.Button("Host")) Host();
        if (GUILayout.Button("Join")) Join();

        GUI.enabled = true;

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

        if (NetworkServer.active) GUILayout.Label("Hosting on port " + _port + "  players=" + (NetworkServer.connections.Count + 1));
        else if (NetworkClient.active && NetworkClient.isConnected) GUILayout.Label("Connected to " + _address);
        else if (NetworkClient.active) GUILayout.Label("Connecting to " + _address + "...");
        else GUILayout.Label("Idle");

        GUILayout.EndArea();
    }

    void Host()
    {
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
