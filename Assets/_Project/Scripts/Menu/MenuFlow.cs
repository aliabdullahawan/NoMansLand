using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

// Which menu is on screen from the start of the game to a match and back:
//   Boot scene      -> boot screen (sign-in, loading) -> notice (until turned off) -> MainMenu scene
//   MainMenu scene  -> main menu; in a room: the waiting room on top of it
//   a map loading   -> loading screen until our soldier is in the world, then the HUD
//   leaving a match -> Mirror loads MainMenu again -> main menu
// Editor play tests that host a match by themselves set NML_NOMENU=1 and get the old behaviour (no menus at all).
public static class MenuFlow
{
    public const string BootScene = "Boot", MenuScene = "MainMenu";
    public const string MenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";

    static int _on = -1;
    /// <summary>The menus run the game (false in editor play tests that start a match by themselves).</summary>
    public static bool On
    {
        get
        {
            if (_on < 0) _on = System.Environment.GetEnvironmentVariable("NML_NOMENU") == "1" ? 0 : 1;
            return _on == 1;
        }
    }

    static Runner _run;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _on = -1; _run = null; _toBoot = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        ArmoryScreen.LoadPrefs();
        if (!On) return;
        var go = new GameObject("MenuFlow");
        Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _run = go.AddComponent<Runner>();
        HideOldPanels();
        var s = SceneManager.GetActiveScene();
        Debug.Log("[Menu] start in scene " + s.name);
#if UNITY_EDITOR
        // Play pressed with the menu scene open: the network (NetworkManager, EOS) lives in Boot, so rooms could not be made.
        // Start from Boot instead, as the built game does (menu tests that need only the menu scene skip this).
        if (s.name == MenuScene && Mirror.NetworkManager.singleton == null && !UnityEditor.SessionState.GetBool("MLUI_menuOnly", false))
        {
            Debug.Log("[Menu] no network in this scene: starting from Boot");
            _toBoot = true;
            SceneManager.LoadScene(BootScene);
            return;
        }
#endif
        if (s.name == BootScene) MenuRoot.Ensure().Root<BootScreen>();
        else if (s.name == MenuScene) ShowMain();
    }

    /// <summary>The main menu (and the waiting room on top while in a room).</summary>
    public static void ShowMain()
    {
        Debug.Log("[Menu] main menu (scene " + SceneManager.GetActiveScene().name + ")");
        var r = MenuRoot.Ensure();
        Cursor.lockState = CursorLockMode.None;
        GameInput.Captured = false;
        Cursor.visible = true;
        MenuMusic.Wanted = true;
        if (!(r.Bottom is MainMenuScreen)) r.Root<MainMenuScreen>();
        if (RoomFlow.InRoom && !r.Has<LobbyScreen>()) r.Push<LobbyScreen>();
    }

    public static bool IsMap(string pathOrName)
    {
        if (string.IsNullOrEmpty(pathOrName)) return false;
        foreach (var m in RoomSettings.MapScenes)
            if (m == pathOrName || System.IO.Path.GetFileNameWithoutExtension(m) == pathOrName) return true;
        return false;
    }

    // the IMGUI panels of the network plug-in: the menus replace them
    static void HideOldPanels()
    {
        foreach (var h in Object.FindObjectsByType<EpicTransport.EOSHUD>(FindObjectsInactive.Include)) h.enabled = false;
    }

    static bool _toBoot;

    class Runner : MonoBehaviour
    {
        float _backAt;
        void OnEnable() => SceneManager.sceneLoaded += Loaded;
        void OnDisable() => SceneManager.sceneLoaded -= Loaded;

        void Loaded(Scene s, LoadSceneMode m)
        {
            if (m != LoadSceneMode.Single) return;
            HideOldPanels();
            if (_toBoot && s.name == BootScene) { _toBoot = false; MenuRoot.Ensure().Root<BootScreen>(); }
            else if (s.name == MenuScene) ShowMain();
            else if (IsMap(s.path))
            {
                MenuMusic.Wanted = false;
                var r = MenuRoot.Ensure();
                if (!(r.Top is LoadingScreen)) r.Root<LoadingScreen>();
            }
        }

        void Update()
        {
            // Mirror's own "offline scene" moves the NetworkManager out of DontDestroyOnLoad into the map when a match
            // stops (it expects the menu scene to bring a new one): the map unloads, the manager is gone, and no room can
            // be made again. The manager lives in Boot only, so it stays where it is and the menus load the menu scene.
            var nm = NetworkManager.singleton;
            if (nm != null && !string.IsNullOrEmpty(nm.offlineScene)) nm.offlineScene = "";
            if (nm != null && !NetworkServer.active && !NetworkClient.active && NetworkManager.loadingSceneAsync == null)
            {
                var s = SceneManager.GetActiveScene();
                if (IsMap(s.path) && Time.unscaledTime > _backAt)
                {
                    _backAt = Time.unscaledTime + 5f;
                    Debug.Log("[Menu] left the match: back to the main menu");
                    SceneManager.LoadScene(MenuScene);
                }
            }

            // a match is loading (the host pressed START, or we joined a match that runs already): the loading screen
            if (NetworkManager.loadingSceneAsync != null && IsMap(NetworkManager.networkSceneName))
            {
                MenuMusic.Wanted = false;
                var r = MenuRoot.Ensure();
                if (!(r.Top is LoadingScreen)) r.Root<LoadingScreen>();
            }
        }
    }
}
