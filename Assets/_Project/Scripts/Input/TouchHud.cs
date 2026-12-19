using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Draws the touch controls (TouchInput) in screen pixels: the move stick and the round buttons, each at its own
// place, size and see-through from the player's layout (Settings > Touch > Edit Layout). Up only in a match while
// the soldier is alive and no menu is open; the layout screen shows it as a preview (Preview).
public class TouchHud : MonoBehaviour
{
    static TouchHud _i;
    Canvas _canvas;
    RectTransform _root;
    struct Part { public RectTransform rt; public Image fill, ring, icon; public TextMeshProUGUI label, count; public bool glass; }
    Part[] _parts;

    // ---- the throwables picker: five glass buttons on an arc over the grenade button
    /// <summary>The picker is open (the small arrow over the grenade button opens it).</summary>
    public static bool WheelOpen;
    struct Tile { public RectTransform rt; public Image bg, icon; public TextMeshProUGUI name, count; }
    Tile[] _tiles;
    static readonly Vector2[] _tilePos = new Vector2[GrenadeThrower.Carried.Length];
    static float _tileR;
    public static Vector2 TilePos(int i) => _tilePos[i];
    /// <summary>The throwable under a screen point while the picker is open (-1: none).</summary>
    public static int WheelHit(Vector2 p)
    {
        for (int i = 0; i < _tilePos.Length; i++) if (Vector2.Distance(p, _tilePos[i]) <= _tileR * 1.1f) return (int)GrenadeThrower.Carried[i];
        return -1;
    }
    RectTransform _knob, _sprintMark;
    Image _knobImg, _chev; TextMeshProUGUI _sprintText;

    /// <summary>Up in a match: fingers drive the soldier.</summary>
    public static bool Shown { get; private set; }
    /// <summary>Drawn for the layout screen (fingers do not drive anything).</summary>
    public static bool Preview;
    /// <summary>The layout being edited (the layout screen); null = the saved one.</summary>
    public static TouchInput.Layout EditLayout;
    /// <summary>The selected button in the layout screen (-1 none).</summary>
    public static int Selected = -1;

    static TouchInput.Layout _saved; static string _savedJson;
    static TouchInput.Layout L
    {
        get
        {
            if (EditLayout != null) return EditLayout;
            string j = SettingsApply.Current.touchLayout;
            if (_saved == null || j != _savedJson) { _saved = TouchInput.Load(j); _savedJson = j; }
            return _saved;
        }
    }

    public static float PixelScale => Screen.height / 1080f * Mathf.Clamp(SettingsApply.Current.touchScale, 0.6f, 1.5f);
    public static float SizeOf(int i) => Mathf.Clamp(L.Get(TouchInput.Defs[i].id).size, 0.5f, 2f);
    public static float AlphaOf(int i) => Mathf.Clamp01(L.Get(TouchInput.Defs[i].id).alpha);
    public static bool Hidden(int i) => L.Get(TouchInput.Defs[i].id).hidden;
    static readonly string[] Docked = { "pause", "weapons", "board" };
    public static Vector2 ScreenPos(int i)
    {
        // MENU, ARMORY, SCORE: a column against the left edge of the mini-map (until the player moves them)
        int j = System.Array.IndexOf(Docked, TouchInput.Defs[i].id);
        if (j >= 0 && L.Get(TouchInput.Defs[i].id).x < 0f)
        {
            var sa = Screen.safeArea;
            float k = Screen.height / 1080f, r = TouchInput.Defs[i].size * 0.5f * PixelScale * SizeOf(i), gap = 8f * k;
            float left = sa.xMax - (MiniMap.Margin + MiniMap.Size) * k, top = sa.yMax - MiniMap.Margin * k;
            return new Vector2(left - gap - r, top - r - j * (2f * r + gap));
        }
        var p = TouchInput.Pos(L, i);
        var s = Screen.safeArea;
        return new Vector2(s.xMin + p.x * s.width, s.yMin + p.y * s.height);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { WheelOpen = false; _i = null; Shown = false; Preview = false; EditLayout = null; Selected = -1; _saved = null; _savedJson = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (!TouchInput.On || _i != null) return;
        var go = new GameObject("TouchHud");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<TouchHud>();
        _i.Build();
    }

    void Build()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 450;                      // over the game HUD, under the menus (500)
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;
        _root = (RectTransform)transform;

        var defs = TouchInput.Defs;
        _parts = new Part[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            var rt = Ui.Rect(defs[i].id, _root);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            var p = new Part { rt = rt };
            bool stick = defs[i].kind == TouchInput.Kind.Stick;
            // the glass button from the HUD sheets (in the game's colours); the old flat disc if the picture is missing
            var glass = HudArt.Get(stick ? "stick" : defs[i].act == Act.Fire ? "btn_fire" : "btn");
            p.glass = glass != null;
            p.fill = Ui.Img(rt, Color.black, glass != null ? glass : Art.BigDisc, "Fill"); Ui.Fill(p.fill.rectTransform);
            p.ring = Ui.Img(rt, Color.white, stick ? Art.BigRingThin : Art.BigRing, "Ring"); Ui.Fill(p.ring.rectTransform);
            p.fill.raycastTarget = p.ring.raycastTarget = false;
            if (defs[i].kind == TouchInput.Kind.Button)
            {
                var ic = HudArt.Get(defs[i].icon);
                if (ic != null)
                {
                    p.icon = Ui.Img(rt, Ui.Text, ic, "Icon"); p.icon.raycastTarget = false; p.icon.preserveAspect = true;
                    var irt = p.icon.rectTransform; irt.anchorMin = new Vector2(0.17f, 0.17f); irt.anchorMax = new Vector2(0.83f, 0.83f);
                    irt.offsetMin = irt.offsetMax = Vector2.zero;
                    if (defs[i].id == "nade_pick") { irt.anchorMin = new Vector2(0.2f, 0.3f); irt.anchorMax = new Vector2(0.8f, 0.7f); }
                }
                else
                {
                    p.label = Ui.Label(rt, defs[i].label, 20f, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
                    p.label.characterSpacing = 1.5f;
                    p.label.raycastTarget = false;
                    Ui.Fill(p.label.rectTransform);
                }
                if (defs[i].id == "nade")
                {
                    p.count = Ui.Label(rt, "", 20f, Ui.Bold, Ui.Text, TextAlignmentOptions.BottomRight);
                    p.count.raycastTarget = false;
                    var crt = p.count.rectTransform; crt.anchorMin = new Vector2(0.55f, 0f); crt.anchorMax = new Vector2(1.05f, 0.4f); crt.offsetMin = crt.offsetMax = Vector2.zero;
                }
            }
            _parts[i] = p;
        }
        // the stick's knob and the sprint-lock mark above it
        _knob = Ui.Rect("Knob", _root);
        _knob.anchorMin = _knob.anchorMax = Vector2.zero;
        var knob = HudArt.Get("knob");
        _knobImg = Ui.Img(_knob, Color.white, knob != null ? knob : Art.BigDisc, "Disc"); Ui.Fill(_knobImg.rectTransform);
        _knobImg.raycastTarget = false;
        _sprintMark = Ui.Rect("SprintLock", _root);
        _sprintMark.anchorMin = _sprintMark.anchorMax = Vector2.zero;
        _sprintText = Ui.Label(_sprintMark, "SPRINT LOCK", 18f, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
        _sprintText.characterSpacing = 2f;
        _sprintText.raycastTarget = false;
        Ui.Fill(_sprintText.rectTransform);
        var cv = HudArt.Get("chevron");
        if (cv != null)
        {
            _chev = Ui.Img(_root, Color.white, cv, "SprintChevron"); _chev.raycastTarget = false; _chev.preserveAspect = true;
            _chev.rectTransform.anchorMin = _chev.rectTransform.anchorMax = Vector2.zero;
            _sprintText.gameObject.SetActive(false);         // the chevron says it (gold while sprint is locked)
        }

        // the throwables picker
        _tiles = new Tile[GrenadeThrower.Carried.Length];
        for (int i = 0; i < _tiles.Length; i++)
        {
            int ty = (int)GrenadeThrower.Carried[i];
            var t = new Tile { rt = Ui.Rect("Pick_" + GrenadeThrower.Names[ty], _root) };
            t.rt.anchorMin = t.rt.anchorMax = Vector2.zero; t.rt.pivot = new Vector2(0.5f, 0.5f);
            var b = HudArt.Get("btn");
            t.bg = Ui.Img(t.rt, Color.white, b != null ? b : Art.BigDisc, "Fill"); Ui.Fill(t.bg.rectTransform);
            t.icon = Ui.Img(t.rt, Color.white, HudArt.Get(HudArt.Nades[ty]), "Icon"); t.icon.preserveAspect = true;
            var irt = t.icon.rectTransform; irt.anchorMin = new Vector2(0.16f, 0.16f); irt.anchorMax = new Vector2(0.84f, 0.84f); irt.offsetMin = irt.offsetMax = Vector2.zero;
            t.name = Ui.Label(t.rt, GrenadeThrower.Names[ty], 16f, Ui.Semi, Ui.Text, TextAlignmentOptions.Top);
            var nrt = t.name.rectTransform; nrt.anchorMin = new Vector2(-0.3f, -0.34f); nrt.anchorMax = new Vector2(1.3f, -0.02f); nrt.offsetMin = nrt.offsetMax = Vector2.zero;
            t.name.characterSpacing = 1.5f;
            t.count = Ui.Label(t.rt, "", 18f, Ui.Bold, Ui.Text, TextAlignmentOptions.BottomRight);
            var crt = t.count.rectTransform; crt.anchorMin = new Vector2(0.55f, 0f); crt.anchorMax = new Vector2(1.05f, 0.38f); crt.offsetMin = crt.offsetMax = Vector2.zero;
            t.bg.raycastTarget = t.icon.raycastTarget = t.name.raycastTarget = t.count.raycastTarget = false;
            t.rt.gameObject.SetActive(false);
            _tiles[i] = t;
        }
        _canvas.enabled = false;
    }

    void LateUpdate()
    {
        Shown = TouchInput.Active && !Preview && InMatch();
        bool visible = Shown || Preview;
        if (_canvas.enabled != visible) _canvas.enabled = visible;
        _canvas.sortingOrder = Preview ? 520 : 450;      // the layout screen: over its own menu
        if (!visible) return;

        var s = SettingsApply.Current;
        float px = PixelScale, baseA = Mathf.Clamp(s.touchOpacity, 0.1f, 1f);
        var defs = TouchInput.Defs;
        bool board = !Preview && ScoreBoard.Shown;       // the scoreboard is up: only the SCORE button stays (the finger is on it)
        // empty hands: nothing to fire or aim (FIRE and AIM go); a grenade in hand: FIRE throws it
        var lp = NetworkClient.localPlayer;
        var wc = lp != null ? lp.GetComponent<WeaponController>() : null;
        var gt = GrenadeThrower.Local;
        bool nadeOut = gt != null && gt.Active;
        bool hands = !Preview && wc != null && wc.Hands && !nadeOut;
        if (Preview || board || Hidden(TouchInput.IndexOf("nade_pick"))) WheelOpen = false;
        for (int i = 0; i < defs.Length; i++)
        {
            var p = _parts[i];
            bool hide = (Hidden(i) && !Preview) || (board && defs[i].id != "board") || (hands && (defs[i].act == Act.Fire || defs[i].act == Act.Aim));
            if (p.rt.gameObject.activeSelf == hide) p.rt.gameObject.SetActive(!hide);
            if (hide) continue;
            float d = defs[i].size * px * SizeOf(i);
            p.rt.sizeDelta = new Vector2(d, d);
            Vector2 pos = i == 0 && TouchInput.StickActive && !Preview ? TouchInput.StickCentre : ScreenPos(i);
            p.rt.anchoredPosition = pos;
            bool down = !Preview && TouchInput.ButtonDown(i);
            bool sel = Preview && Selected == i;
            float a = baseA * AlphaOf(i) * (Preview && Hidden(i) ? 0.35f : 1f);
            bool fire = defs[i].act == Act.Fire;
            string id = defs[i].id;
            bool lit = down || (id == "nade" && nadeOut) || (id == "nade_pick" && WheelOpen);
            if (p.glass)
            {
                // the glass picture carries its own rings; pressed: a gold ring over it and a brighter face
                p.fill.color = new Color(lit ? 1.25f : 1f, lit ? 1.2f : 1f, lit ? 1.1f : 1f, Mathf.Clamp01(a * 1.35f));
                p.ring.color = sel ? Ui.Gold : Ui.A(Ui.Gold, lit ? 0.9f * a : 0f);
            }
            else
            {
                p.fill.color = down ? new Color(0.82f, 0.73f, 0.5f, 0.55f * a) : new Color(0.04f, 0.05f, 0.06f, (fire ? 0.5f : 0.38f) * a);
                p.ring.color = sel ? Ui.Gold : new Color(0.9f, 0.89f, 0.85f, (down ? 0.95f : 0.7f) * a);
            }
            if (p.icon != null)
            {
                if (id == "nade")
                {
                    var t = nadeOut ? gt.Selected : GrenadeThrower.Chosen;
                    int n = gt != null ? gt.CountOf(t) : 0;
                    var sp = HudArt.Get(HudArt.Nades[(int)t]);
                    if (sp != null && p.icon.sprite != sp) p.icon.sprite = sp;
                    p.icon.color = Ui.A(Color.white, Mathf.Clamp01(a * 1.35f) * (n > 0 || Preview ? 1f : 0.35f));
                    p.count.text = Preview ? "" : n.ToString();
                    p.count.fontSize = Mathf.Max(12f, d * 0.2f);
                    p.count.color = Ui.A(n > 0 ? (nadeOut ? Ui.Gold : Ui.Text) : Ui.Bad, Mathf.Clamp01(a * 1.35f));
                }
                else p.icon.color = Ui.A(id == "nade_pick" || fire ? Color.white : lit ? Ui.Gold : Ui.Text, Mathf.Clamp01(a * 1.35f));
            }
            if (p.label != null)
            {
                p.label.fontSize = Mathf.Clamp(d * (defs[i].label.Length > 5 ? 0.17f : 0.21f), 12f, 40f);
                p.label.color = new Color(0.92f, 0.91f, 0.87f, Mathf.Clamp01(a * 1.25f));
            }
        }
        // stick knob
        float sd = defs[0].size * px * SizeOf(0);
        bool stickOn = !(Hidden(0) && !Preview) && !board;
        _knob.gameObject.SetActive(stickOn);
        _sprintMark.gameObject.SetActive(stickOn);
        if (_chev != null) _chev.gameObject.SetActive(stickOn);
        if (stickOn)
        {
            Vector2 c = TouchInput.StickActive && !Preview ? TouchInput.StickCentre : ScreenPos(0);
            _knob.sizeDelta = new Vector2(sd * 0.42f, sd * 0.42f);
            _knob.anchoredPosition = TouchInput.StickActive && !Preview ? TouchInput.StickKnob : c;
            _knobImg.color = _parts[0].glass ? Ui.A(Color.white, Mathf.Clamp01((TouchInput.StickActive ? 1f : 0.8f) * baseA * AlphaOf(0) * 1.35f))
                                              : new Color(0.9f, 0.89f, 0.85f, (TouchInput.StickActive ? 0.55f : 0.32f) * baseA * AlphaOf(0));
            _sprintMark.sizeDelta = new Vector2(sd, 30f * px);
            _sprintMark.anchoredPosition = c + new Vector2(0f, sd * 0.5f + 34f * px);
            _sprintText.fontSize = 18f * px;
            _sprintText.color = TouchInput.SprintLock ? Ui.Gold : new Color(0.9f, 0.89f, 0.85f, 0.35f * baseA);
            if (_chev != null)
            {
                _chev.rectTransform.sizeDelta = new Vector2(44f * px, 26f * px);
                _chev.rectTransform.anchoredPosition = c + new Vector2(0f, sd * 0.5f + 12f * px);
                _chev.color = Ui.A(Color.white, TouchInput.SprintLock ? 1f : 0.45f * baseA);
            }
        }

        // the throwables picker over the grenade button
        int np = TouchInput.IndexOf("nade");
        bool wOpen = WheelOpen && Shown && np >= 0;
        float td = 92f * px * Mathf.Clamp(SizeOf(Mathf.Max(0, np)), 0.8f, 1.3f);
        _tileR = td * 0.5f;
        Vector2 c0 = np >= 0 ? ScreenPos(np) + new Vector2(td * 0.45f, 0f) : Vector2.zero;     // a little right: clear of the stick
        float R = td * 2.75f;
        for (int i = 0; i < _tiles.Length; i++)
        {
            var t = _tiles[i];
            if (t.rt.gameObject.activeSelf != wOpen) t.rt.gameObject.SetActive(wOpen);
            if (!wOpen) continue;
            float ang = (150f - i * 40f) * Mathf.Deg2Rad;
            Vector2 pos = c0 + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * R;
            _tilePos[i] = pos;
            t.rt.anchoredPosition = pos;
            t.rt.sizeDelta = new Vector2(td, td);
            var ty = GrenadeThrower.Carried[i];
            int n = gt != null ? gt.CountOf(ty) : 0;
            bool chosen = GrenadeThrower.Chosen == ty;
            var bg = HudArt.Get(chosen ? "btn_fire" : "btn");
            if (bg != null && t.bg.sprite != bg) t.bg.sprite = bg;
            t.bg.color = Ui.A(Color.white, 0.95f);
            t.icon.color = Ui.A(Color.white, n > 0 ? 1f : 0.3f);
            t.name.fontSize = Mathf.Max(11f, 16f * px);
            t.name.color = chosen ? Ui.Gold : n > 0 ? Ui.Text : Ui.Text3;
            t.count.fontSize = Mathf.Max(12f, 18f * px);
            t.count.text = n.ToString();
            t.count.color = n > 0 ? Ui.Text : Ui.Bad;
        }
    }

    static bool InMatch()
    {
        if (!GameInput.Captured || GameInput.MenuOpen || MenuRoot.Covers || MatchIntro.Cinematic) return false;
        var lp = NetworkClient.localPlayer;
        if (lp == null) return false;
        var h = lp.GetComponent<Health>();
        return h != null && !h.IsDead;
    }
}
