using Mirror;
using UnityEngine;

// [H] / D-pad up in a match: the ARMORY (weapons tab, with MODIFY for attachments) over the game. The game does not stop.
// It opens during the warm-up and in the first OpenWindow seconds after you die; after that [H] only says so.
// A gun you EQUIP goes into your hands at once (alive) or at your next life; a SAVE in the gunsmith fits the gun now.
public class InMatchArmory : MonoBehaviour
{
    public const float OpenWindow = 5f;
    static InMatchArmory _i;
    static float _deniedAt = -99f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; _deniedAt = -99f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("InMatchArmory");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<InMatchArmory>();
    }

    static Health MyHealth => NetworkClient.localPlayer != null ? NetworkClient.localPlayer.GetComponent<Health>() : null;
    static WeaponController MyGuns => NetworkClient.localPlayer != null ? NetworkClient.localPlayer.GetComponent<WeaponController>() : null;

    /// <summary>Seconds left to open the armory (0 = closed for now).</summary>
    public static float TimeLeft
    {
        get
        {
            if (Match.Over) return 0f;
            if (!Match.Live) return 99f;                              // warm-up, flyover, count
            var h = MyHealth;
            if (h == null || h.DiedAt <= 0) return 0f;
            return Mathf.Max(0f, OpenWindow - (float)(NetworkTime.time - h.DiedAt));
        }
    }
    public static bool CanOpen => TimeLeft > 0f;
    public static bool IsOpen => MenuRoot.I != null && (MenuRoot.I.Top is ArmoryScreen || MenuRoot.I.Top is GunsmithScreen);

    /// <summary>The line in the armory's corner.</summary>
    public static string StatusText
    {
        get
        {
            var h = MyHealth;
            if (!Match.Live) return "BEFORE THE START  •  YOUR PICK IS IN YOUR HANDS AT ONCE";
            if (h != null && h.IsDead) return "PICKS ARE YOURS WHEN YOU COME BACK";
            return "PICKS GO STRAIGHT INTO YOUR HANDS  •  THE MATCH GOES ON";
        }
    }

    /// <summary>Opened by H, by the test, or by the touch WEAPONS button.</summary>
    public static bool TryOpen()
    {
        if (IsOpen) return true;
        if (!CanOpen) { _deniedAt = Time.unscaledTime; return false; }
        var root = MenuRoot.Ensure();
        if (root.Top != null) return false;                          // pause / settings on screen
        ArmoryScreen.StartTab = 1;
        GameInput.MenuOpen = true;
        GameInput.ResetToggles();
        PlayerLook.LockCursor(false);
        root.Push<ArmoryScreen>();
        return true;
    }

    public static void CloseAll()
    {
        var root = MenuRoot.I;
        while (root != null && (root.Top is ArmoryScreen || root.Top is GunsmithScreen)) root.Pop();
        Closed();
    }

    static void Closed()
    {
        if (PauseMenu.IsOpen) return;
        GameInput.MenuOpen = false;
        var h = MyHealth;
        if (h != null && !h.IsDead && !DeployMenu.IsOpen) PlayerLook.LockCursor(true);
    }

    /// <summary>ArmoryScreen EQUIP in a match.</summary>
    public static void Equip(bool side, int index)
    {
        var wc = MyGuns;
        if (wc == null) return;
        if (side) wc.SelectSidearm(index); else wc.SelectPrimary(index);
    }

    /// <summary>GunsmithScreen SAVE in a match: fit the build if that gun is in your loadout.</summary>
    public static void Fit(WeaponData gun, AttachmentData[] mods)
    {
        var wc = MyGuns;
        if (wc == null || gun == null || wc.Loadout == null) return;
        for (int s = 0; s < wc.Loadout.Length && s < 2; s++)
            if (wc.Loadout[s] == gun) wc.ApplyMods(s, mods);
    }

    bool _wasOpen;

    void Update()
    {
        bool open = IsOpen;
        if (!NetworkClient.isConnected || NetworkClient.localPlayer == null)
        {
            _wasOpen = false;
            return;
        }
        if (_wasOpen && !open) Closed();                                   // closed with BACK / Esc
        _wasOpen = open;
        if (GameInput.Rebinding || Dialog.IsOpen) return;
        if (open)
        {
            // open: the key closes it again (the D-pad moves through the screen, so a controller closes with B / Circle)
            bool key = GameInput.Pressed(Act.WeaponMenu) && !GameInput.UsingPad;
            if (key && !W.Typing) { CloseAll(); _wasOpen = false; }
            return;
        }
        if (!GameInput.Pressed(Act.WeaponMenu)) return;
        if (GameInput.MenuOpen) return;
        TryOpen();
        _wasOpen = IsOpen;
    }

    // "ARMORY CLOSED" for a moment when H is pressed too late
    GUIStyle _style;
    void Awake() { useGUILayout = false; }      // OnGUI never uses GUILayout: no layout pass (half the OnGUI calls)

    void OnGUI()
    {
        if (Time.unscaledTime - _deniedAt > 1.8f || MenuRoot.Covers || !NetworkClient.isConnected) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _style.fontSize = Mathf.Max(14, Screen.height / 48);
        float a = Mathf.Clamp01(1.8f - (Time.unscaledTime - _deniedAt)) ;
        var r = new Rect(0f, Screen.height * 0.7f, Screen.width, 40f);
        string msg = "ARMORY: ONLY IN THE FIRST " + OpenWindow.ToString("0") + " SECONDS AFTER YOU DIE";
        GUI.color = new Color(0f, 0f, 0f, 0.7f * a); GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), msg, _style);
        GUI.color = new Color(1f, 0.85f, 0.5f, a); GUI.Label(r, msg, _style);
        GUI.color = Color.white;
    }
}
