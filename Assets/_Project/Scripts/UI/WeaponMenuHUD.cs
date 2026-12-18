using Mirror;
using UnityEngine;

// [H] weapon menu: every primary and sidearm in the weapon catalog, plus the way into the gunsmith.
// Picking a gun fits the attachments last saved for it in the gunsmith.
public class WeaponMenuHUD : MonoBehaviour
{
    bool _open;
    WeaponController _wc;
    Vector2 _scroll, _scroll2;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("WeaponMenuHUD");
        DontDestroyOnLoad(go);
        go.AddComponent<WeaponMenuHUD>();
    }

    void Update()
    {
        if (!NetworkClient.isConnected) { _open = false; return; }
        if (GameInput.Pressed(Act.WeaponMenu) && !GameInput.MenuOpen && !GameInput.Rebinding) SetOpen(!_open);
        if (_open && GameInput.Pressed(Act.Pause)) { SetOpen(false); PauseMenu.SkipFrame(); }
        if (_open && GunsmithMenu.IsOpen) _open = false;
    }

    void SetOpen(bool open)
    {
        _open = open;
        PlayerLook.LockCursor(!open); // free the mouse so the buttons can be clicked
    }

    static string Line(WeaponData w, bool current)
    {
        string cls = w.weaponClass.ToString();
        return (current ? "●  " : "○  ") + w.displayName + "   <color=#99aabb>" + cls + " · " + w.rpm.ToString("0") + " rpm · " + w.magSize + " rds</color>";
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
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

        var btn = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, richText = true };
        var list = _wc.Primaries;
        var side = _wc.Sidearms;
        float W = 760f, H = Mathf.Min(Screen.height - 60f, 640f);
        GUILayout.BeginArea(new Rect(Screen.width / 2f - W / 2f, Screen.height / 2f - H / 2f, W, H), GUI.skin.box);
        GUILayout.Label("<b>WEAPONS</b>   [1] primary  [2] sidearm  [4] grenade  [B] gunsmith  [H] close", new GUIStyle(GUI.skin.label) { richText = true });

        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.Width(450));
        GUILayout.Label("PRIMARY");
        _scroll = GUILayout.BeginScrollView(_scroll);
        for (int i = 0; list != null && i < list.Length; i++)
        {
            var w = list[i];
            if (w == null) continue;
            if (GUILayout.Button(Line(w, i == _wc.PrimaryIndex), btn, GUILayout.Height(28)))
            {
                _wc.SelectPrimary(i);
                SetOpen(false);
            }
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();

        GUILayout.BeginVertical();
        GUILayout.Label("SIDEARM");
        _scroll2 = GUILayout.BeginScrollView(_scroll2, GUILayout.Height(H * 0.55f));
        if (side != null)
            for (int i = 0; i < side.Length; i++)
            {
                if (side[i] == null) continue;
                bool cur = _wc.Loadout != null && _wc.Loadout.Length > 1 && _wc.Loadout[1] == side[i];
                if (GUILayout.Button(Line(side[i], cur), btn, GUILayout.Height(28))) { _wc.SelectSidearm(i); SetOpen(false); }
            }
        else
        {
            var pistol = _wc.Loadout != null && _wc.Loadout.Length > 1 ? _wc.Loadout[1] : null;
            GUILayout.Label(pistol != null ? pistol.displayName : "-");
        }
        GUILayout.EndScrollView();
        GUILayout.Space(10);
        if (GUILayout.Button("GUNSMITH: customise primary", GUILayout.Height(34))) { _open = false; GunsmithMenu.Open(0); }
        if (GUILayout.Button("GUNSMITH: customise sidearm", GUILayout.Height(34))) { _open = false; GunsmithMenu.Open(1); }
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
