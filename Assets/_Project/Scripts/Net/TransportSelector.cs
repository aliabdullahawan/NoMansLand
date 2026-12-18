using System;
using EpicTransport;
using kcp2k;
using Mirror;
using UnityEngine;

[DefaultExecutionOrder(-10000)]
public class TransportSelector : MonoBehaviour
{
    const string Tag = "[TRANSPORT] ";

    static bool _kcpMode, _applied;
    static int _port = 7900; // EOS P2P binds 7777-7876
    static string _address = "127.0.0.1";
    static TransportSelector _instance;

    public static bool KcpMode { get { return _kcpMode; } }
    public static int Port => _port;      // the LAN (KCP) port in use

    // First UDP port from `start` that can be bound (a crashed editor Play session can keep the old one).
    public static int FreePort(int start)
    {
        for (int p = start; p < start + 20; p++)
        {
            try
            {
                using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetworkV6,
                           System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp))
                {
                    s.DualMode = true;
                    s.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.IPv6Any, p));
                }
                return p;
            }
            catch (System.Net.Sockets.SocketException) { }
        }
        return start;
    }

    public static void EnableKcp(int port, string address)
    {
        _port = port;
        _address = address;
        _kcpMode = true;
        _applied = false;      // a second LAN game may use another port

        if (_instance == null)
        {
            GameObject go = new GameObject("TransportSelector");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<TransportSelector>();
        }

        _instance.Apply();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        try
        {
            if (!ParseArgs()) return;

            GameObject go = new GameObject("TransportSelector");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<TransportSelector>();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "bootstrap failed: " + e);
        }
    }

    static bool ParseArgs()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-transport" && i + 1 < args.Length && args[i + 1] == "kcp")
                _kcpMode = true;
            else if (args[i] == "-kcpPort" && i + 1 < args.Length)
            {
                int port;
                if (int.TryParse(args[i + 1], out port)) _port = port;
            }
            else if (args[i] == "-kcpAddress" && i + 1 < args.Length)
            {
                _address = args[i + 1];
            }
        }
        return _kcpMode;
    }

    void Awake()
    {
        _instance = this;
        Apply();
    }

    void Start()
    {
        Apply();
    }

    // Always release the LAN socket on quit / leaving Play mode, even if Mirror's own shutdown fails,
    // so hosting again doesn't hit "Only one usage of each socket address".
    void OnApplicationQuit()
    {
        KcpTransport kcp = Transport.active as KcpTransport;
        if (kcp == null && NetworkManager.singleton != null) kcp = NetworkManager.singleton.GetComponent<KcpTransport>();
        if (kcp != null) kcp.ServerStop(); // closing twice is safe (socket?.Close)
    }

    /// <summary>Back to online play (Epic) after a LAN game.</summary>
    public static void EnableEos()
    {
        if (!_kcpMode) return;
        _kcpMode = false; _applied = false;
        var manager = NetworkManager.singleton;
        if (manager == null) return;
        var eos = manager.GetComponent<EOSTransport>();
        if (eos == null) return;
        eos.enabled = true;
        manager.transport = eos;
        Transport.active = eos;
        Debug.Log(Tag + "eos");
    }

    void Apply()
    {
        if (_applied || !_kcpMode) return;

        NetworkManager manager = NetworkManager.singleton;
        if (manager == null) manager = GetComponent<NetworkManager>();
        if (manager == null) return; // scene not loaded yet, Start retries

        KcpTransport kcp = manager.GetComponent<KcpTransport>();
        if (kcp == null) kcp = manager.gameObject.AddComponent<KcpTransport>();

        EOSTransport eos = manager.GetComponent<EOSTransport>();
        if (eos != null) eos.enabled = false;

        EOSHUD eosHud = manager.GetComponent<EOSHUD>();
        if (eosHud != null) eosHud.enabled = false;

        kcp.port = (ushort)_port;
        kcp.debugLog = true;

        manager.transport = kcp;
        Transport.active = kcp;
        manager.networkAddress = _address;

        _applied = true;
        Debug.Log(Tag + "kcp port=" + _port + " address=" + _address);
    }
}
