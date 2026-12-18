using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// [B] Gunsmith: fit optics, muzzle devices, grips, lasers, lights, magazines and stocks from the weapon packs.
// Live 3D preview (drag to turn it), stat bars that compare the stock gun with the build, and every change really
// alters spread, recoil, aim speed, zoom, range, magazine, reload and move speed. Builds are saved per gun.
public class GunsmithMenu : MonoBehaviour
{
    const int PreviewLayer = 29;
    static GunsmithMenu _inst;
    public static bool IsOpen => _inst != null && _inst._open;

    bool _open;
    WeaponController _wc;
    int _slot;                         // 0 primary, 1 sidearm
    int _pickSlot = -1;                // attachment slot whose list is open
    AttachmentData[] _work = new AttachmentData[Gunsmith.Slots];
    WeaponData _workGun;
    Vector2 _scrollList;

    // preview rig
    Camera _cam; RenderTexture _rt; Transform _rig; GunModel _preview; Light _key, _fill;
    float _yaw = -35f, _pitch = 8f, _zoom = 1f;
    string _previewKey;

    static readonly string[] SlotNames = { "OPTIC", "MUZZLE", "UNDERBARREL", "LASER", "LIGHT", "MAGAZINE", "STOCK" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_inst != null) return;
        var go = new GameObject("GunsmithMenu");
        DontDestroyOnLoad(go);
        _inst = go.AddComponent<GunsmithMenu>();
    }

    public static void Open(int slot)
    {
        if (_inst == null) Boot();
        _inst._slot = Mathf.Clamp(slot, 0, 1);
        _inst.SetOpen(true);
    }

    void Update()
    {
        if (!NetworkClient.isConnected) { if (_open) SetOpen(false); return; }
        if (GameInput.Pressed(Act.Gunsmith) && !GameInput.MenuOpen && !GameInput.Rebinding) SetOpen(!_open);
        if (_open && GameInput.Pressed(Act.Pause)) { SetOpen(false); PauseMenu.SkipFrame(); }
        if (!_open) return;
        if (_wc == null) FindLocal();
        if (_wc == null) return;
        var w = _wc.Loadout != null && _slot < _wc.Loadout.Length ? _wc.Loadout[_slot] : null;
        if (w != _workGun) LoadWork(w);
        UpdatePreview();
    }

    void FindLocal()
    {
        foreach (var id in FindObjectsByType<NetworkIdentity>())
        {
            if (!id.isLocalPlayer) continue;
            _wc = id.GetComponent<WeaponController>();
            break;
        }
    }

    void SetOpen(bool open)
    {
        _open = open;
        PlayerLook.LockCursor(!open);
        _pickSlot = -1;
        if (open) { FindLocal(); _workGun = null; }
        if (_rig != null) _rig.gameObject.SetActive(open);
        if (_cam != null) _cam.enabled = open;
    }

    void LoadWork(WeaponData w)
    {
        _workGun = w;
        _work = new AttachmentData[Gunsmith.Slots];
        var cur = _wc.ModsFor(_slot);
        if (cur != null) for (int i = 0; i < Gunsmith.Slots && i < cur.Length; i++) _work[i] = cur[i];
        _previewKey = null;
        _pickSlot = -1;
    }

    // ------------------------------------------------------------------ preview
    void EnsureRig()
    {
        if (_rig != null) return;
        _rig = new GameObject("GunsmithPreview").transform;
        DontDestroyOnLoad(_rig.gameObject);
        _rig.position = new Vector3(0f, -600f, 0f);
        _rt = new RenderTexture(1024, 640, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "GunsmithRT" };
        var cg = new GameObject("Cam"); cg.transform.SetParent(_rig, false);
        _cam = cg.AddComponent<Camera>();
        _cam.targetTexture = _rt; _cam.cullingMask = 1 << PreviewLayer;
        _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(0.09f, 0.1f, 0.11f, 1f);
        _cam.fieldOfView = 30f; _cam.nearClipPlane = 0.02f; _cam.farClipPlane = 20f;
        var lg = new GameObject("Key"); lg.transform.SetParent(_rig, false);
        _key = lg.AddComponent<Light>(); _key.type = LightType.Directional; _key.intensity = 1.6f; _key.cullingMask = 1 << PreviewLayer;
        _key.transform.rotation = Quaternion.Euler(35f, -40f, 0f); _key.shadows = LightShadows.None;
        var fg = new GameObject("Fill"); fg.transform.SetParent(_rig, false);
        _fill = fg.AddComponent<Light>(); _fill.type = LightType.Directional; _fill.intensity = 0.7f; _fill.cullingMask = 1 << PreviewLayer;
        _fill.color = new Color(0.75f, 0.85f, 1f); _fill.transform.rotation = Quaternion.Euler(10f, 150f, 0f); _fill.shadows = LightShadows.None;
        var main = Camera.main; if (main != null) main.cullingMask &= ~(1 << PreviewLayer);
    }

    void UpdatePreview()
    {
        EnsureRig();
        if (_workGun == null || _workGun.Gun == null) return;
        string key = _workGun.name + "|" + Gunsmith.Encode(_work);
        if (key != _previewKey)
        {
            _previewKey = key;
            if (_preview != null) Destroy(_preview.gameObject);
            var go = Instantiate(_workGun.Gun, _rig);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            _preview = go.GetComponent<GunModel>();
            if (_preview != null) { _preview.SetLayer(PreviewLayer); _preview.Fit(_work); _preview.SetLayer(PreviewLayer); }
        }
        if (_preview == null) return;
        // frame the gun
        var b = new Bounds(_preview.transform.position, Vector3.zero); bool any = false;
        foreach (var r in _preview.GetComponentsInChildren<Renderer>())
        {
            if (r is LineRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        _preview.transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        _preview.transform.localPosition = Vector3.zero;
        Vector3 centre = any ? b.center : _preview.transform.position;
        float size = any ? b.extents.magnitude : 0.5f;
        float dist = size / Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f * _zoom;
        _cam.transform.position = centre + new Vector3(0f, 0.02f, -dist);
        _cam.transform.rotation = Quaternion.LookRotation(centre - _cam.transform.position);
    }

    // ------------------------------------------------------------------ GUI
    GUIStyle _h, _small, _btn, _sel;

    void Styles()
    {
        if (_h != null) return;
        _h = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, richText = true };
        _small = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
        _btn = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 13, richText = true };
        _sel = new GUIStyle(_btn); _sel.normal.textColor = new Color(1f, 0.8f, 0.3f);
    }

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!_open || _wc == null) return;
        Styles();
        float W = Mathf.Min(Screen.width - 40f, 1280f), H = Mathf.Min(Screen.height - 40f, 760f);
        var area = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        GUI.color = new Color(0f, 0f, 0f, 0.85f); GUI.DrawTexture(area, Texture2D.whiteTexture); GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(area.x + 14f, area.y + 10f, W - 28f, H - 20f));

        // header + gun choice
        GUILayout.BeginHorizontal();
        GUILayout.Label("GUNSMITH", _h, GUILayout.Width(160));
        var lo = _wc.Loadout;
        for (int i = 0; i < 2 && lo != null && i < lo.Length; i++)
            if (GUILayout.Toggle(_slot == i, (i == 0 ? "  PRIMARY: " : "  SIDEARM: ") + (lo[i] != null ? lo[i].displayName : "-"), GUI.skin.button, GUILayout.Height(28), GUILayout.Width(260)) && _slot != i)
            { _slot = i; _workGun = null; }
        GUILayout.FlexibleSpace();
        GUILayout.Label("[B] / [Esc] close", _small, GUILayout.Width(120));
        GUILayout.EndHorizontal();
        GUILayout.Space(6);

        if (_workGun == null) { GUILayout.EndArea(); return; }
        var gm = _workGun.Gun != null ? _workGun.Gun.GetComponent<GunModel>() : null;

        GUILayout.BeginHorizontal();
        // ---- slots
        GUILayout.BeginVertical(GUILayout.Width(250));
        for (int s = 0; s < Gunsmith.Slots; s++)
        {
            bool allowed = gm != null && gm.Allows((AttachSlot)s) && HasOptions(s);
            GUI.enabled = allowed;
            string cur = _work[s] != null ? _work[s].displayName : (allowed ? "<color=#888888>none</color>" : "<color=#555555>n/a</color>");
            if (GUILayout.Button("<b>" + SlotNames[s] + "</b>\n" + cur, _pickSlot == s ? _sel : _btn, GUILayout.Height(46)))
                _pickSlot = _pickSlot == s ? -1 : s;
            GUI.enabled = true;
        }
        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("APPLY", GUILayout.Height(36))) { _wc.ApplyMods(_slot, _work); SetOpen(false); }
        if (GUILayout.Button("STRIP ALL", GUILayout.Height(36))) { _work = new AttachmentData[Gunsmith.Slots]; }
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();

        // ---- options of the chosen slot or the preview
        GUILayout.BeginVertical();
        Rect pr = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true), GUILayout.Height(H * 0.56f));
        if (_rt != null) GUI.DrawTexture(pr, _rt, ScaleMode.ScaleToFit);
        PreviewInput(pr);
        GUILayout.Label("<color=#9aa>" + _workGun.displayName + "  •  " + _workGun.weaponClass + "  •  drag to turn, wheel to zoom</color>", _small);
        if (_pickSlot >= 0)
        {
            _scrollList = GUILayout.BeginScrollView(_scrollList);
            if (GUILayout.Button((_work[_pickSlot] == null ? "● " : "○ ") + "None", _btn, GUILayout.Height(26))) _work[_pickSlot] = null;
            var cat = WeaponCatalog.I;
            if (cat != null && cat.attachments != null)
                foreach (var a in cat.attachments)
                {
                    if (a == null || (int)a.slot != _pickSlot || !a.Fits(_workGun)) continue;
                    bool on = _work[_pickSlot] == a;
                    if (GUILayout.Button((on ? "● " : "○ ") + a.displayName + "   <color=#9ab>" + Effects(a) + "</color>", on ? _sel : _btn, GUILayout.Height(26)))
                        _work[_pickSlot] = a;
                }
            GUILayout.EndScrollView();
        }
        GUILayout.EndVertical();

        // ---- stats
        GUILayout.BeginVertical(GUILayout.Width(300));
        var baseS = Gunsmith.Compute(_workGun, null);
        var modS = Gunsmith.Compute(_workGun, _work);
        GUILayout.Label("<b>STATS</b>", _h);
        Bar("Damage", Gunsmith.RateDamage(_workGun), Gunsmith.RateDamage(_workGun), _workGun.damage.ToString("0") + (_workGun.pellets > 1 ? " x" + _workGun.pellets : ""));
        Bar("Fire rate", Gunsmith.RateFireRate(_workGun), Gunsmith.RateFireRate(_workGun), _workGun.rpm.ToString("0") + " rpm");
        Bar("Range", Gunsmith.RateRange(baseS), Gunsmith.RateRange(modS), modS.falloffEnd.ToString("0") + " m");
        Bar("Accuracy", Gunsmith.RateAccuracy(baseS), Gunsmith.RateAccuracy(modS), modS.hipSpread.ToString("0.0") + "° hip");
        Bar("Control", Gunsmith.RateControl(_workGun, baseS), Gunsmith.RateControl(_workGun, modS), "recoil " + Pct(modS.recoil));
        Bar("Handling", Gunsmith.RateHandling(baseS), Gunsmith.RateHandling(modS), "aim " + (modS.adsTime * 1000f).ToString("0") + " ms");
        Bar("Mobility", Gunsmith.RateMobility(_workGun, baseS), Gunsmith.RateMobility(_workGun, modS), Pct(modS.mobility));
        Bar("Magazine", Gunsmith.RateMag(baseS), Gunsmith.RateMag(modS), modS.magSize + " rds");
        Bar("Reload", Gunsmith.RateReload(baseS), Gunsmith.RateReload(modS), modS.reloadTime.ToString("0.0") + " s");
        GUILayout.Space(6);
        string flags = (modS.suppressed ? "Suppressed (quiet, no flash)  " : "") + (modS.hidesFlash && !modS.suppressed ? "Flash hidden  " : "")
                     + (modS.bipod ? "Bipod (crouch)  " : "") + (modS.laser ? "Laser  " : "") + (modS.flashlight ? "Flashlight  " : "")
                     + (modS.adsFov < _workGun.adsFov - 0.5f ? "Zoom " + (60f / modS.adsFov).ToString("0.0") + "x" : "");
        if (flags.Length > 0) GUILayout.Label("<color=#cfa>" + flags + "</color>", _small);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    bool HasOptions(int s)
    {
        var cat = WeaponCatalog.I;
        if (cat == null || cat.attachments == null) return false;
        foreach (var a in cat.attachments) if (a != null && (int)a.slot == s && a.Fits(_workGun)) return true;
        return false;
    }

    void PreviewInput(Rect r)
    {
        var e = Event.current;
        if (!r.Contains(e.mousePosition)) return;
        if (e.type == EventType.MouseDrag) { _yaw += e.delta.x * 0.5f; _pitch = Mathf.Clamp(_pitch + e.delta.y * 0.3f, -40f, 40f); e.Use(); }
        if (e.type == EventType.ScrollWheel) { _zoom = Mathf.Clamp(_zoom + e.delta.y * 0.03f, 0.45f, 1.6f); e.Use(); }
    }

    void Bar(string label, float before, float after, string value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, _small, GUILayout.Width(70));
        Rect r = GUILayoutUtility.GetRect(150f, 14f, GUILayout.Width(150));
        r.y += 3f; r.height = 9f;
        GUI.color = new Color(1f, 1f, 1f, 0.12f); GUI.DrawTexture(r, Texture2D.whiteTexture);
        float lo = Mathf.Min(before, after), hi = Mathf.Max(before, after);
        GUI.color = new Color(0.85f, 0.85f, 0.85f, 0.9f); GUI.DrawTexture(new Rect(r.x, r.y, r.width * lo, r.height), Texture2D.whiteTexture);
        if (hi - lo > 0.002f)
        {
            GUI.color = after > before ? new Color(0.35f, 0.9f, 0.4f) : new Color(0.95f, 0.3f, 0.25f);
            GUI.DrawTexture(new Rect(r.x + r.width * lo, r.y, r.width * (hi - lo), r.height), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
        GUILayout.Label(value, _small, GUILayout.Width(80));
        GUILayout.EndHorizontal();
    }

    static string Pct(float m) => (m >= 1f ? "+" : "") + ((m - 1f) * 100f).ToString("0") + "%";

    static string Effects(AttachmentData a)
    {
        var sb = new System.Text.StringBuilder();
        void Add(string n, float m, bool lowerIsBetter)
        {
            if (Mathf.Abs(m - 1f) < 0.01f) return;
            bool good = lowerIsBetter ? m < 1f : m > 1f;
            sb.Append(good ? "<color=#7d7>" : "<color=#e77>").Append(n).Append(' ').Append(Pct(m)).Append("</color>  ");
        }
        Add("recoil", a.recoil, true);
        Add("hip", a.hipSpread, true);
        Add("ads spread", a.adsSpread, true);
        Add("move spread", a.moveSpread, true);
        Add("aim time", a.adsTime, true);
        Add("range", a.range, false);
        Add("reload", a.reload, true);
        if (a.magBonus != 0) sb.Append(a.magBonus > 0 ? "<color=#7d7>+" : "<color=#e77>").Append(a.magBonus).Append(" rds</color>  ");
        if (a.zoom > 1f) sb.Append("zoom ").Append((60f / a.zoom).ToString("0.0")).Append("x  ");
        if (a.suppressed) sb.Append("silent  ");
        if (a.bipod) sb.Append("bipod  ");
        return sb.ToString();
    }
}
