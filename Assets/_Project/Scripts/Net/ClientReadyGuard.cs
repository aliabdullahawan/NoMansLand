using Mirror;
using UnityEngine;

// Fix for a Mirror race with a login step (RoomAuthenticator): when the map finishes loading before the host's
// "login ok" answer arrives, Mirror's OnClientSceneChanged skips NetworkClient.Ready() (not logged in yet), and the
// later OnClientConnect skips it too (a scene was already loaded). The client then stays "not ready" for ever:
// connected, in the map, but no soldier and no camera. Also seen (4 of ~7 first matches in editor tests): the host's own
// login request was sent but never handled, so the login answer never came. This resends the login after 2 s, and
// finishes the two missing steps (ready, then the soldier) when they were skipped.
public static class ClientReadyGuard
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("ClientReadyGuard");
        go.hideFlags = HideFlags.HideInHierarchy;
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Runner>();
    }

    class Runner : MonoBehaviour
    {
        float _since = -1f, _loginAt = -1f; int _resends;

        void Update()
        {
            var c = NetworkClient.connection;

            // host's own login answer missing (seen: the login was sent but the host's server never handled it): send again
            bool waitingLogin = NetworkClient.isConnected && c != null && !c.isAuthenticated && NetworkServer.active;
            if (!waitingLogin) { _loginAt = -1f; _resends = 0; }
            else if (_loginAt < 0f) _loginAt = Time.unscaledTime;
            else if (Time.unscaledTime - _loginAt > 2f && _resends < 5)
            {
                _loginAt = Time.unscaledTime; _resends++;
                var nm1 = NetworkManager.singleton;
                Debug.LogWarning("[Net] no login answer from the own host after 2 s: sending the login again (" + _resends + ") | server loading " + NetworkServer.isLoadingScene
                    + " connections " + NetworkServer.connections.Count + " local conn auth " + (NetworkServer.localConnection != null && NetworkServer.localConnection.isAuthenticated));
                if (nm1 != null && nm1.authenticator != null) nm1.authenticator.OnClientAuthenticate();
            }
            bool stuck = NetworkClient.isConnected && c != null && c.isAuthenticated && !NetworkClient.ready
                         && !NetworkClient.isLoadingScene && NetworkManager.loadingSceneAsync == null;
            if (!stuck) { _since = -1f; return; }
            if (_since < 0f) { _since = Time.unscaledTime; return; }
            if (Time.unscaledTime - _since < 1f) return;     // Mirror does it within a frame when all goes well
            _since = -1f;
            Debug.Log("[Net] client was never set ready (the map loaded before the login answer): setting it now");
            NetworkClient.Ready();
            // normal rooms add the soldier here; menu rooms (RoomFlow, autoCreatePlayer off) add it themselves once ready
            var nm = NetworkManager.singleton;
            if (nm != null && nm.autoCreatePlayer && NetworkClient.localPlayer == null && !string.IsNullOrEmpty(nm.onlineScene))
                NetworkClient.AddPlayer();
        }
    }
}
