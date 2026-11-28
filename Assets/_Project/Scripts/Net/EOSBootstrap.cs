using System.IO;
using UnityEngine;
using EpicTransport;
using Epic.OnlineServices.Auth;
using Epic.OnlineServices;
using Epic.OnlineServices.Logging;

[DefaultExecutionOrder(100)]
public class EOSBootstrap : MonoBehaviour
{
    [SerializeField] string _productName = "NoMansLand";
    [SerializeField] string _displayName = "Chuza";

    [SerializeField] string _productId = "";
    [SerializeField] string _sandboxId = "";
    [SerializeField] string _deploymentId = "";
    [SerializeField] string _clientId = "";
    [SerializeField] string _clientSecret = "";
    [SerializeField] string _encryptionKey = "";

    [SerializeField] int _mainPort = 8080;
    [SerializeField] int _clonePort = 8081;
    [SerializeField] string _mainCredential = "Player1";
    [SerializeField] string _cloneCredential = "Player2";
    [SerializeField] bool _verboseEosLog = true;
    [SerializeField] bool _useDeviceIdLogin = true;
    [SerializeField] bool _useAccountPortalLogin = false;

    static bool IsClone => Directory.GetParent(Application.dataPath).Name.Contains("_clone");

    static string InstanceKey()
    {
        string key = Directory.GetParent(Application.dataPath).Name;
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-eosCacheSuffix")
            {
                key += "_" + args[i + 1];
                break;
            }
        }
        return key;
    }

    string ResolveAuthId() => $"localhost:{(IsClone ? _clonePort : _mainPort)}";

    string ResolveCredential() => IsClone ? _cloneCredential : _mainCredential;

    static bool IsKcpMode()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-transport" && args[i + 1] == "kcp") return true;
        }
        return false;
    }

    static string ArgValue(string name)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return null;
    }

    void Awake()
    {
        if (IsKcpMode())
        {
            Debug.Log("[EOSBootstrap] skipped (kcp mode)");
            return;
        }

        string cacheDirectory = Path.Combine(Application.temporaryCachePath, InstanceKey());

        bool deviceLogin = _useDeviceIdLogin;
        string deviceArg = ArgValue("-eosDeviceLogin");
        if (deviceArg == "0") deviceLogin = false;
        else if (deviceArg == "1") deviceLogin = true;

        bool portalLogin = _useAccountPortalLogin;
        string loginArg = ArgValue("-eosLogin");
        if (loginArg == "accountportal") { portalLogin = true; deviceLogin = false; }
        else if (loginArg == "devauth") { portalLogin = false; deviceLogin = false; }
        else if (loginArg == "device") { portalLogin = false; deviceLogin = true; }

        string authId = (deviceLogin || portalLogin) ? null : ResolveAuthId();
        string credential = (deviceLogin || portalLogin) ? null : ResolveCredential();

        string authArg = ArgValue("-eosAuthId");
        if (!string.IsNullOrEmpty(authArg)) { authId = authArg; deviceLogin = false; portalLogin = false; }

        string credArg = ArgValue("-eosCredential");
        if (!string.IsNullOrEmpty(credArg)) { credential = credArg; deviceLogin = false; portalLogin = false; }

        LoginCredentialType authType = LoginCredentialType.Developer;
        if (deviceLogin) authType = LoginCredentialType.ExternalAuth;
        else if (portalLogin) authType = LoginCredentialType.AccountPortal;

        var options = new TransportInitializeOptions
        {
            AuthInterfaceCredentialType = authType,
            ConnectInterfaceCredentialType = deviceLogin ? ExternalCredentialType.DeviceidAccessToken : ExternalCredentialType.Epic,
            ProductName = _productName,
            ProductId = _productId,
            ClientId = _clientId,
            ClientSecret = _clientSecret,
            SandboxId = _sandboxId,
            DeploymentId = _deploymentId,
            EncryptionKey = _encryptionKey,
            DisplayName = _displayName,
            AuthId = authId,
            LoginToken = credential,
            CacheDirectory = cacheDirectory
        };

        EOSManager.Initialize(options);

        if (_verboseEosLog)
        {
            LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Verbose);
            Debug.Log($"[EOSBootstrap] project={Directory.GetParent(Application.dataPath).Name} authId={options.AuthId} credential={options.LoginToken} cacheDir={cacheDirectory} deviceIdLogin={deviceLogin} portalLogin={portalLogin}");
        }
    }
}
