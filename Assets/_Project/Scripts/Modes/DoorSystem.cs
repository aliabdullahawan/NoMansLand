using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// Networked open/closed state of every Door on the map (one scene object, built by the map builder).
// Local player: look at a door within reach and press E (gamepad: Y / Triangle, same "use" button as zip lines) to open or close it.
// The server checks the player is near the door, flips the state, and every client (late joiners too) follows.
public class DoorSystem : NetworkBehaviour
{
    public static DoorSystem Instance;
    /// <summary>The local player looks at a door in reach (the controller's Use button then does not reload).</summary>
    public static bool Focused => Instance != null && Instance._focus != null;

    const float Reach = 3f;          // how far the player can use a door from the camera
    const float ServerReach = 5f;    // server-side sanity check from the player's body

    readonly SyncList<bool> _open = new SyncList<bool>();
    Door _focus;

    void Awake() { useGUILayout = false; Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public static bool IsOpen(int id, bool fallback)
    {
        var s = Instance;
        if (s == null || id < 0 || id >= s._open.Count) return fallback;
        return s._open[id];
    }

    public override void OnStartServer()
    {
        int n = 0;
        foreach (var d in Door.All) n = Mathf.Max(n, d.id + 1);
        var state = new bool[n];
        foreach (var d in Door.All) if (d.id >= 0) state[d.id] = d.startOpen;
        _open.Clear();
        foreach (bool b in state) _open.Add(b);
    }

    public int Count => _open.Count;

    // Same as pressing E on the door (goes through the server).
    public void Toggle(int id) => CmdToggle(id);

    // Server-side (scripts, game modes, tests): no reach check.
    [Server]
    public void ServerToggle(int id) { if (id >= 0 && id < _open.Count) _open[id] = !_open[id]; }

    [Command(requiresAuthority = false)]
    void CmdToggle(int id, NetworkConnectionToClient sender = null)
    {
        if (id < 0 || id >= _open.Count) return;
        var d = Door.Find(id);
        if (d == null) return;
        if (sender != null && sender.identity != null &&
            (sender.identity.transform.position - d.Center).sqrMagnitude > ServerReach * ServerReach) return;
        _open[id] = !_open[id];
        if (sender != null && sender.identity != null) RpcDoorAnim(sender.identity);
    }

    // the soldier who used the door pushes / pulls it
    [ClientRpc]
    void RpcDoorAnim(NetworkIdentity who)
    {
        if (who == null) return;
        var body = who.GetComponent<SoldierBody>();
        if (body != null) body.Door();
    }

    void Update()
    {
        _focus = null;
        if (!isClient) return;
        var cam = Camera.main;
        if (cam == null) return;
        if (Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, Reach, ~0, QueryTriggerInteraction.Ignore))
            _focus = hit.collider.GetComponentInParent<Door>();
        if (_focus == null) return;

        if (GameInput.Live && GameInput.Pressed(Act.Interact)) CmdToggle(_focus.id);
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (_focus == null || !GameInput.Live) return;
        string label = "[" + GameInput.Prompt(Act.Interact) + "] " + (_focus.IsOpen ? "Close door" : "Open door");
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold };
        var r = new Rect(Screen.width * 0.5f - 120f, Screen.height * 0.5f + 40f, 240f, 30f);
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), label, style);
        GUI.color = Color.white; GUI.Label(r, label, style);
    }
}
