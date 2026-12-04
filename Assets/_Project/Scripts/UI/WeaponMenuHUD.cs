using Mirror;
using UnityEngine;

// [H] weapon menu: every primary gun in the catalog. Picking one replaces the primary slot
// (slot 1 / key 1). The pistol (slot 2 / key 2) is permanent.
public class WeaponMenuHUD : MonoBehaviour
{
    bool _open;
    WeaponController _wc;
    Vector2 _scroll;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("WeaponMenuHUD");
        DontDestroyOnLoad(go);
        go.AddComponent<WeaponMenuHUD>();
    }

    void Update()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (!NetworkClient.isConnected) { _open = false; return; }
        if (kb != null && kb.hKey.wasPressedThisFrame) SetOpen(!_open);
    }

    void SetOpen(bool open)
    {
        _open = open;
        PlayerLook.LockCursor(!open); // free the mouse so the buttons can be clicked
    }

    void OnGUI()
    {
        if (!_open) return;

        if (_wc == null)
        {
            foreach (var id in FindObjectsByType<NetworkIdentity>())
            {
                if (!id.isLocalPlayer) continue;
                _wc = id.GetComponent<WeaponController>();
                break;
            }
        }
        if (_wc == null) return;

        var list = _wc.Primaries;
        int n = list != null ? list.Length : 0;
        float h = 120f + n * 36f;
        GUILayout.BeginArea(new Rect(Screen.width / 2f - 180f, Screen.height / 2f - h / 2f, 360f, h), GUI.skin.box);
        GUILayout.Label("<b>WEAPONS</b>   pick your primary   [H] close", new GUIStyle(GUI.skin.label) { richText = true });

        _scroll = GUILayout.BeginScrollView(_scroll);
        for (int i = 0; i < n; i++)
        {
            var w = list[i];
            if (w == null) continue;
            bool current = i == _wc.PrimaryIndex;
            string label = (current ? "●  " : "○  ") + w.displayName + "   (" + w.magSize + " rds)";
            if (GUILayout.Button(label, GUILayout.Height(30)))
            {
                RoomSettings.PrimaryIndex = i;
                try { PlayerPrefs.SetInt("primaryGun", i); } catch { }
                _wc.CmdSetPrimary(i);
                SetOpen(false);
            }
        }
        GUILayout.EndScrollView();

        var pistol = _wc.Loadout != null && _wc.Loadout.Length > 1 ? _wc.Loadout[1] : null;
        GUILayout.Label("Sidearm (always): " + (pistol != null ? pistol.displayName : "-") + "    keys: 1 primary, 2 pistol");
        GUILayout.EndArea();
    }
}
