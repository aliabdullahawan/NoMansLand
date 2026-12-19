using System.Collections.Generic;
using Indigolay.StylizedFPSUI.Lite;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The in-match HUD: our own layout, built at runtime. The fonts and the toast come from the Stylized FPS UI Lite pack
// (Resources/HudCatalog); the gun and grenade pictures are rendered from the game's own models ("Tools > NoMansLand >
// UI > Render HUD Icons" -> WeaponData.hudIcon, HudCatalog.grenadeIcons).
//  * bottom left: your name, the health bar with a trail showing the last hit, hit points and a "+" while health comes
//    back; red screen edges when hit and while health is low;
//  * bottom right: what is in your hands - the gun's picture, name, fire mode, rounds in the magazine / spare rounds and
//    a reload bar, or the grenade with how many are left; above it the slots: primary [1], sidearm [2] and the five
//    grenades [4-8] with their counts (the one in use lit, empty ones dimmed);
//  * RELOADING / OUT OF AMMO hints, a toast for supply crate pick-ups, AMMO markers over open supply crates nearby
//    (further out when you are short of rounds);
//  * a small FPS counter top left (always on; F3 still opens the full debug overlay).
public class GameHUD : MonoBehaviour
{
    /// <summary>True while the HUD is on screen (GrenadeThrower then leaves the grenade counts to it).</summary>
    public static bool Visible { get; private set; }
    /// <summary>Settings > Game: frame counter in the corner.</summary>
    public static bool ShowFps = false;      // FpsMeter draws the counter now (every screen)
    /// <summary>HUD size (Settings > Game, 0.8 .. 1.2).</summary>
    public static float Scale { get => _scale; set { _scale = Mathf.Clamp(value, 0.7f, 1.3f); foreach (var s in _scalers) if (s != null) s.referenceResolution = new Vector2(1920f, 1080f) / _scale; } }
    static float _scale = 1f;
    static readonly System.Collections.Generic.List<CanvasScaler> _scalers = new System.Collections.Generic.List<CanvasScaler>();

    static GameHUD _i;

    static readonly Color Accent = new Color(0.98f, 0.74f, 0.3f);
    static readonly Color PanelCol = new Color(0.03f, 0.04f, 0.05f, 0.6f);
    static readonly Color ChipCol = new Color(0.03f, 0.04f, 0.05f, 0.5f);
    static readonly Color ChipOn = new Color(0.16f, 0.15f, 0.12f, 0.82f);
    static readonly Color TextCol = new Color(0.93f, 0.94f, 0.95f);
    static readonly Color DimText = new Color(0.64f, 0.67f, 0.7f);
    static readonly Color Warn = new Color(1f, 0.69f, 0.3f), Bad = new Color(1f, 0.36f, 0.3f);

    sealed class Chip { public RectTransform rt; public Image bg, icon, line, frame; public TMP_Text key, count; public int shown = -99; }

    HudCatalog _cat;
    Canvas _canvas, _fpsCanvas;
    RectTransform _root, _toasts;
    TMP_Text _fps, _name, _hpText, _regen, _gunName, _ammo, _mode, _hint;
    Image _hpFill, _hpTrail, _reload, _doll, _plus, _runner, _stFill;
    RectTransform _hpPanel;
    GameObject[] _stRow;
    Chip _nadeChip;
    int _stOn = -1;
    RawImage _edges;
    readonly Chip[] _chips = new Chip[2];
    static readonly Dictionary<TMP_FontAsset, Material> _mats = new Dictionary<TMP_FontAsset, Material>();
    readonly List<TMP_Text> _markers = new List<TMP_Text>();
    readonly List<int> _markerDist = new List<int>();

    NetworkIdentity _player;
    Health _hp;
    WeaponController _wc;
    GrenadeThrower _gt;
    PlayerScore _score;

    // what is on screen now (only changed when it changes)
    int _hpShown = -1, _mag = -1, _size = -1, _res = -1, _held = -99;
    float _trail = 1f, _trailWait, _lastHp = -1f, _regenUntil, _hurt;
    string _nameShown, _hintShown;
    WeaponData _w0, _w1, _wShown;
    float _fpsTime;
    int _fpsFrames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null || Application.isBatchMode) return;
        var go = new GameObject("GameHUD");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<GameHUD>();
    }

    void OnEnable() => WeaponController.LocalRestocked += OnRestocked;
    void OnDisable() { WeaponController.LocalRestocked -= OnRestocked; Unhook(); }

    void Start() => Build();

    // ------------------------------------------------------------------ build
    void Build()
    {
        _cat = HudCatalog.I;
        _fpsCanvas = MakeCanvas("FpsCanvas", 30);
        _fps = Text("Fps", (RectTransform)_fpsCanvas.transform, 20f, TextAlignmentOptions.TopLeft,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(200f, 30f));
        if (_cat == null || _cat.font == null)
        {
            Debug.LogWarning("[GameHUD] Resources/HudCatalog is missing or has no font (Tools > NoMansLand > UI > Setup HUD); only the FPS counter is shown");
            return;
        }
        _canvas = MakeCanvas("HudCanvas", 0);
        _root = Stretch("Root", (RectTransform)_canvas.transform);

        // red screen edges: hits and low health (under everything else)
        var er = Stretch("HurtEdges", _root);
        _edges = er.gameObject.AddComponent<RawImage>();
        _edges.texture = EdgeTex(); _edges.raycastTarget = false;
        _edges.color = new Color(0.72f, 0.04f, 0.02f, 0f);

        BuildHealth();
        BuildWeapon();

        _hint = Text("Hint", _root, 28f, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1000f, 40f), true);

        _toasts = new GameObject("Toasts", typeof(RectTransform)).GetComponent<RectTransform>();
        _toasts.SetParent(_root, false);
        _toasts.anchorMin = _toasts.anchorMax = new Vector2(0.5f, 0f);
        _toasts.pivot = new Vector2(0.5f, 0f);
        _toasts.anchoredPosition = new Vector2(0f, 200f);
        _toasts.sizeDelta = new Vector2(600f, 190f);
        var vl = _toasts.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.childAlignment = TextAnchor.LowerCenter;
        vl.spacing = 8f;
        vl.childControlWidth = vl.childControlHeight = false;
        vl.childForceExpandWidth = vl.childForceExpandHeight = false;

        if (TouchInput.On) PhoneLayout();
        _canvas.enabled = false;
    }

    // Phones: the same layout (it was drawn for the phone); the grenade chip is the touch grenade button there, and
    // the key letters go.
    void PhoneLayout()
    {
        _nadeChip.rt.gameObject.SetActive(false);
        foreach (var c in _chips) if (c != null && c.key != null) c.key.gameObject.SetActive(false);
        _hint.rectTransform.anchoredPosition = new Vector2(0f, 300f);
        _toasts.anchoredPosition = new Vector2(0f, 330f);
    }

    // bottom left: the body figure (its colour = your health), the health bar and, in Capture and Warfare, stamina
    void BuildHealth()
    {
        _doll = Img("Body", _root, Vector2.zero, Vector2.zero, new Vector2(30f, 26f), new Vector2(74f, 122f), Ui.Good);
        _doll.sprite = HudArt.Get("doll"); _doll.preserveAspect = true; _doll.enabled = _doll.sprite != null;
        _hpPanel = Panel("HealthPanel", _root, Vector2.zero, new Vector2(114f, 30f), new Vector2(312f, 86f), Ui.A(Ui.Panel, 0.74f));
        var strip = Img("Accent", _hpPanel, Vector2.zero, Vector2.zero, new Vector2(0f, 12f), new Vector2(3f, 62f), Ui.Gold);
        strip.sprite = null;
        var tl = new Vector2(0f, 1f);
        _plus = Img("Plus", _hpPanel, tl, new Vector2(0f, 0.5f), new Vector2(12f, -26f), new Vector2(24f, 24f), Ui.Text);
        _plus.sprite = HudArt.Get("plus");
        var back = Img("HealthBack", _hpPanel, tl, new Vector2(0f, 0.5f), new Vector2(46f, -26f), new Vector2(186f, 12f), new Color(0f, 0f, 0f, 0.55f));
        _hpTrail = Bar("HealthTrail", back.rectTransform, new Color(1f, 0.92f, 0.86f, 0.5f));
        _hpFill = Bar("HealthFill", back.rectTransform, Ui.Good);
        _hpText = Text("Health", _hpPanel, 34f, TextAlignmentOptions.MidlineRight, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-12f, -26f), new Vector2(70f, 40f), true);
        _regen = Text("Regen", _hpPanel, 18f, TextAlignmentOptions.MidlineLeft, tl, new Vector2(0f, 0.5f), new Vector2(46f, -46f), new Vector2(150f, 20f), true);
        _regen.text = "RECOVERING"; _regen.color = Ui.A(Ui.Good, 0f); _regen.characterSpacing = 2f;
        _runner = Img("Runner", _hpPanel, tl, new Vector2(0f, 0.5f), new Vector2(12f, -62f), new Vector2(22f, 22f), Ui.Text2);
        _runner.sprite = HudArt.Get("runner");
        var sb = Img("StaminaBack", _hpPanel, tl, new Vector2(0f, 0.5f), new Vector2(46f, -62f), new Vector2(186f, 7f), new Color(0f, 0f, 0f, 0.55f));
        _stFill = Bar("StaminaFill", sb.rectTransform, Ui.Text);
        _stRow = new GameObject[] { _runner.gameObject, sb.gameObject };
        _name = Text("PlayerName", _hpPanel, 15f, TextAlignmentOptions.MidlineRight, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-12f, -62f), new Vector2(70f, 20f), true);
        _name.gameObject.SetActive(false);         // the name is on the scoreboard and over your head for the others
    }

    // bottom middle: [primary] [sidearm] [ammo], the gun's name over them; the grenade chip to their left (PC)
    void BuildWeapon()
    {
        const float SW0 = 200f, SW1 = 180f, AW = 176f, G = 8f, H = 76f;
        float W = SW0 + SW1 + AW + 2 * G;
        var row = new GameObject("Slots", typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(_root, false);
        row.anchorMin = row.anchorMax = row.pivot = new Vector2(0.5f, 0f);
        row.anchoredPosition = new Vector2(0f, 30f); row.sizeDelta = new Vector2(W, H);
        _chips[0] = MakeChip(row, 0, 0f, SW0, H, "1");
        _chips[1] = MakeChip(row, 1, SW0 + G, SW1, H, "2");

        var p = Panel("WeaponPanel", row, Vector2.zero, new Vector2(SW0 + SW1 + 2 * G, 0f), new Vector2(AW, H), Ui.A(Ui.Panel, 0.74f));
        for (int i = 0; i < 3; i++)                                  // three rounds: the ammo mark
        {
            var r = Img("Round_" + i, p, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f + i * 8f, -2f), new Vector2(5f, 24f), Ui.Gold);
            r.sprite = Round(); r.type = Image.Type.Sliced; r.pixelsPerUnitMultiplier = 4f;
        }
        _ammo = Text("Ammo", p, 44f, TextAlignmentOptions.MidlineRight, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, -2f), new Vector2(136f, 56f), true);
        _mode = Text("FireMode", p, 15f, TextAlignmentOptions.TopRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -3f), new Vector2(120f, 18f), true);
        _mode.color = Ui.Gold; _mode.characterSpacing = 2f;
        _reload = Img("ReloadBar", p, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(AW, 3f), Ui.Gold);
        _reload.type = Image.Type.Filled; _reload.fillMethod = Image.FillMethod.Horizontal; _reload.fillAmount = 0f;
        _reload.sprite = White();
        _gunName = Text("GunName", row, 19f, TextAlignmentOptions.Bottom, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(W, 24f), true);
        _gunName.color = Ui.Text2; _gunName.characterSpacing = 2f;

        // the grenade chip (PC): the chosen throwable, how many, its key
        var n = new Chip();
        n.bg = Img("NadeSlot", _root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-W * 0.5f - 64f, 30f), new Vector2(82f, 82f), Color.white);
        n.bg.sprite = HudArt.Get("btn"); if (n.bg.sprite == null) n.bg.color = ChipCol;
        n.rt = n.bg.rectTransform;
        n.icon = Img("Icon", n.rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54f, 54f), Ui.Text);
        n.icon.preserveAspect = true;
        n.count = Text("NadeCount", n.rt, 19f, TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-2f, -2f), new Vector2(30f, 24f), true);
        n.key = Text("Key", n.rt, 16f, TextAlignmentOptions.Top, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(120f, 20f), true);
        n.key.color = Ui.Text3; n.key.characterSpacing = 1.5f;
        _nadeChip = n;
    }

    Chip MakeChip(RectTransform row, int i, float x, float w, float h, string key)
    {
        var c = new Chip();
        c.bg = Img("Slot_" + i, row, Vector2.zero, Vector2.zero, new Vector2(x, 0f), new Vector2(w, h), Ui.A(Ui.Panel, 0.74f));
        c.bg.sprite = Round(); c.bg.type = Image.Type.Sliced;
        c.rt = c.bg.rectTransform;
        c.frame = Img("Frame", c.rt, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(w, h), Ui.Gold);
        c.frame.sprite = RoundRing(); c.frame.type = Image.Type.Sliced; c.frame.enabled = false;
        c.icon = Img("Icon", c.rt, Vector2.zero, Vector2.zero, new Vector2(12f, 8f), new Vector2(w - 24f, h - 16f), Color.white);
        c.icon.preserveAspect = true;
        var ol = c.icon.gameObject.AddComponent<Outline>();          // a faint light rim: dark guns on a dark slot
        ol.effectColor = new Color(1f, 1f, 1f, 0.22f); ol.effectDistance = new Vector2(1.3f, -1.3f);
        c.line = Img("Lit", c.rt, Vector2.zero, Vector2.zero, new Vector2(10f, 0f), new Vector2(w - 20f, 3f), Ui.Gold);
        c.line.enabled = false;
        c.key = Text("Key", c.rt, 15f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -3f), new Vector2(22f, 20f), true);
        c.key.text = key; c.key.color = Ui.Text3;
        return c;
    }

    /// <summary>Screen rectangle (pixels) of a gun slot (0 primary, 1 sidearm) while the HUD is up; touch taps on it
    /// take that gun. Empty when hidden.</summary>
    public static Rect SlotScreen(int i)
    {
        if (_i == null || !Visible || _i._chips[i] == null) return default;
        _i._chips[i].rt.GetWorldCorners(_corners);
        return Rect.MinMaxRect(_corners[0].x, _corners[0].y, _corners[2].x, _corners[2].y);
    }
    static readonly Vector3[] _corners = new Vector3[4];

    Canvas MakeCanvas(string name, int order) => MakeCanvas(transform, name, order);

    // these builders are shared with BattleHUD (score, capture points)
    internal static Canvas MakeCanvas(Transform parent, string name, int order)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(parent, false);
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;           // the scope overlay sits at -50, under the HUD
        var sc = go.GetComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f) / _scale;
        sc.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        sc.matchWidthOrHeight = 0.5f;
        _scalers.RemoveAll(x => x == null);
        if (name != "FpsCanvas") _scalers.Add(sc);
        return c;                         // no GraphicRaycaster: the HUD never takes clicks
    }

    internal static RectTransform Stretch(string name, RectTransform parent)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    // a rounded dark panel anchored at a screen corner (anchor = pivot)
    internal static RectTransform Panel(string name, RectTransform parent, Vector2 corner, Vector2 pos, Vector2 size, Color col)
    {
        var img = Img(name, parent, corner, corner, pos, size, col);
        img.sprite = Round(); img.type = Image.Type.Sliced;
        return img.rectTransform;
    }

    internal static Image Img(string name, RectTransform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color col)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.raycastTarget = false;
        img.color = col;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return img;
    }

    // a bar filling its parent from the left
    internal static Image Bar(string name, RectTransform parent, Color col)
    {
        var rt = Stretch(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.raycastTarget = false; img.color = col; img.sprite = White();
        img.type = Image.Type.Filled; img.fillMethod = Image.FillMethod.Horizontal; img.fillAmount = 1f;
        return img;
    }

    internal static TMP_Text Text(string name, RectTransform parent, float size, TextAlignmentOptions align, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, bool bold = false)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        var cat = HudCatalog.I;
        var font = cat != null ? (bold && cat.fontBold != null ? cat.fontBold : cat.font) : null;
        if (font != null)
        {
            t.font = font;
            var m = OutlineMat(font);
            if (m != null) t.fontSharedMaterial = m;
        }
        t.fontSize = size;
        t.alignment = align;
        t.raycastTarget = false;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.color = TextCol;
        t.text = "";
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        return t;
    }

    // the pack's font with a dark outline, so the text reads over snow and bright sky
    static Material OutlineMat(TMP_FontAsset font)
    {
        if (font == null || font.material == null) return null;
        if (_mats.TryGetValue(font, out var m)) return m;
        m = new Material(font.material) { name = font.name + " (HUD outline)" };
        m.EnableKeyword("OUTLINE_ON");
        if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", 0.18f);
        if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", new Color(0f, 0f, 0f, 0.85f));
        if (m.HasProperty("_FaceDilate")) m.SetFloat("_FaceDilate", 0.12f);
        _mats[font] = m;
        return m;
    }

    // ------------------------------------------------------------------ pictures made here
    static Sprite _round, _white;
    internal static Sprite Round()
    {
        if (_round != null) return _round;
        const int S = 32; const float R = 9f;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "HudRound" };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float dx = Mathf.Max(R - px, px - (S - R), 0f), dy = Mathf.Max(R - py, py - (S - R), 0f);
                float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        _round = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R + 1f, R + 1f, R + 1f, R + 1f));
        return _round;
    }

    // a rounded-rectangle outline (the lit gun slot)
    static Sprite _ring;
    static Sprite RoundRing()
    {
        if (_ring != null) return _ring;
        const int S = 32; const float R = 9f, T = 2f;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "HudRoundRing" };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float dx = Mathf.Max(R - px, px - (S - R), 0f), dy = Mathf.Max(R - py, py - (S - R), 0f);
                float d = R - Mathf.Sqrt(dx * dx + dy * dy);           // inside distance from the edge
                float a = Mathf.Clamp01(d + 0.5f) * Mathf.Clamp01(T - d + 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        _ring = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R + 1f, R + 1f, R + 1f, R + 1f));
        return _ring;
    }

    internal static Sprite White()
    {
        if (_white == null) _white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        return _white;
    }

    // clear in the middle, solid towards the edges and corners
    static Texture2D EdgeTex()
    {
        const int S = 128;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "HudHurtEdges" };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                float r = Mathf.Sqrt(u * u * 0.8f + v * v);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.25f, r))));
            }
        t.Apply();
        return t;
    }

    // ------------------------------------------------------------------ per frame
    void LateUpdate()
    {
        Fps();
        if (_canvas == null) { Visible = false; return; }
        Bind();
        bool show = _hp != null && _wc != null && NetworkClient.isConnected && !_hp.IsDead && _wc.CurrentWeapon != null && !MatchIntro.Cinematic && !ScoreBoard.Shown;
        if (_canvas.enabled != show)
        {
            _canvas.enabled = show;
            if (show) Forget();
        }
        Visible = show;
        if (!show) { _hurt = 0f; return; }
        ShowHealth();
        ShowHands();
        ShowSlots();
        ShowHint();
        ShowMarkers();
    }

    void Bind()
    {
        var lp = NetworkClient.active ? NetworkClient.localPlayer : null;
        if (lp == _player) return;
        Unhook();
        _player = lp;
        _hp = lp != null ? lp.GetComponent<Health>() : null;
        _wc = lp != null ? lp.GetComponent<WeaponController>() : null;
        _gt = lp != null ? lp.GetComponent<GrenadeThrower>() : null;
        _score = lp != null ? lp.GetComponent<PlayerScore>() : null;
        if (_hp != null) _hp.OnDamaged += OnHurt;
        Forget();
    }

    void Unhook()
    {
        if (_hp != null) _hp.OnDamaged -= OnHurt;
    }

    void OnHurt(float amount) => _hurt = Mathf.Min(1f, _hurt + 0.35f + amount / 100f);

    void Forget()
    {
        _hpShown = _mag = _size = _res = -1;
        _held = -99;
        _w0 = _w1 = _wShown = null;
        _nameShown = _hintShown = null;
        _lastHp = -1f; _trail = 1f;
        foreach (var c in _chips) if (c != null) c.shown = -99;
    }

    void ShowHealth()
    {
        float cur = Mathf.Max(0f, _hp.Current), max = Mathf.Max(1f, _hp.Max), f = Mathf.Clamp01(cur / max), dt = Time.unscaledDeltaTime;
        if (_lastHp < 0f) { _lastHp = cur; _trail = f; }
        if (cur > _lastHp + 0.01f && cur < max) _regenUntil = Time.unscaledTime + 0.6f;   // coming back
        if (cur < _lastHp - 0.01f) _trailWait = 0.45f;                                  // just hit: the trail waits, then follows
        _lastHp = cur;

        _hpFill.fillAmount = f;
        if (f >= _trail) _trail = f;
        else if ((_trailWait -= dt) <= 0f) _trail = Mathf.MoveTowards(_trail, f, dt * 0.6f);
        _hpTrail.fillAmount = _trail;
        // the body figure and the bar: green when healthy, amber when hurt, red when low
        Color hc = f > 0.6f ? Ui.Good : f > 0.3f ? Color.Lerp(Ui.Warn, Ui.Good, (f - 0.3f) / 0.3f) : Color.Lerp(Ui.Bad, Ui.Warn, f / 0.3f);
        _hpFill.color = hc;
        _doll.color = Color.Lerp(hc, Color.white, 0.12f);

        int shown = Mathf.CeilToInt(cur);
        if (shown != _hpShown) { _hpShown = shown; _hpText.text = shown.ToString(); _hpText.color = f > 0.3f ? Ui.Text : Ui.Bad; }
        bool regen = Time.unscaledTime < _regenUntil;
        float pulse = regen ? 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
        _plus.color = Color.Lerp(Ui.Text, Ui.Good, pulse);
        bool st = PlayerMotor.StaminaOn;
        _regen.color = Ui.A(Ui.Good, Mathf.MoveTowards(_regen.color.a, regen && !st ? 0.9f : 0f, dt * 6f));

        // stamina (Capture and Warfare): the row appears, the panel grows
        if ((st ? 1 : 0) != _stOn)
        {
            _stOn = st ? 1 : 0;
            foreach (var g in _stRow) g.SetActive(st);
            _hpPanel.sizeDelta = new Vector2(_hpPanel.sizeDelta.x, st ? 86f : 66f);
        }
        if (st)
        {
            var mo = _player != null ? _player.GetComponent<PlayerMotor>() : null;
            float s01 = mo != null ? mo.Stamina01 : 1f;
            bool out_ = mo != null && mo.Exhausted;
            _stFill.fillAmount = s01;
            _stFill.color = out_ ? Ui.Warn : Ui.Text;
            _runner.color = out_ ? Ui.Warn : s01 < 0.999f ? Ui.Text : Ui.Text2;
        }

        // red edges: a flash on each hit, a slow pulse while low
        _hurt = Mathf.MoveTowards(_hurt, 0f, dt * 1.4f);
        float low = f < 0.35f ? (1f - f / 0.35f) * (0.32f + 0.14f * Mathf.Sin(Time.unscaledTime * 5f)) : 0f;
        var ec = _edges.color; ec.a = Mathf.Max(low, _hurt * 0.6f); _edges.color = ec;

        string n = _score != null ? _score.DisplayName ?? "" : "";      // the raw name: cleaned only when it changes
        if (n != _nameShown) { _nameShown = n; _name.text = RoomSettings.CleanName(n).ToUpperInvariant(); }
    }

    // what is in your hands: the gun's name, rounds and fire mode, the grenade and how many are left, or nothing
    void ShowHands()
    {
        bool nade = _gt != null && _gt.Active, hands = !nade && _wc.Hands;
        int held = nade ? 100 + (int)_gt.Selected : hands ? 50 : _wc.CurrentIndex;
        var cw = _wc.CurrentWeapon;
        if (held != _held || (!nade && !hands && cw != _wShown))
        {
            _held = held; _wShown = cw; _mag = _size = _res = -1;
            if (nade) { _gunName.text = GrenadeThrower.Names[(int)_gt.Selected] + (_gt.Selected == GrenadeType.Molotov ? "" : " GRENADE"); _mode.text = "THROW"; }
            else if (hands) { _gunName.text = "EMPTY HANDS"; _mode.text = ""; }
            else { _gunName.text = cw != null ? cw.displayName.ToUpperInvariant() : ""; _mode.text = ModeOf(cw); }
        }
        if (nade)
        {
            int c = _gt.CountOf(_gt.Selected);
            if (c != _mag) { _mag = c; _ammo.text = c + "<size=24><color=#A0A7AC>  LEFT</color></size>"; _ammo.color = c > 0 ? Ui.Text : Ui.Bad; }
            _reload.fillAmount = 0f;
            return;
        }
        if (hands)
        {
            if (_mag != -2) { _mag = -2; _ammo.text = "<size=26><color=#A0A7AC>HANDS</color></size>"; _ammo.color = Ui.Text; }
            _reload.fillAmount = 0f;
            return;
        }
        int mag = _wc.CurrentAmmo, size = _wc.CurrentMagSize, res = _wc.CurrentReserve;
        if (mag != _mag || size != _size || res != _res)
        {
            _mag = mag; _size = size; _res = res;
            _ammo.text = mag + "<size=26><color=" + (res > 0 ? "#A0A7AC" : "#D66252") + "> / " + res + "</color></size>";
            _ammo.color = mag <= 0 ? Ui.Bad : mag * 4 <= size ? Ui.Warn : Ui.Text;
        }
        _reload.fillAmount = _wc.IsReloading ? _wc.ReloadProgress : 0f;
    }

    // the two gun slots (the one in your hands framed in gold) and the grenade chip
    void ShowSlots()
    {
        var lo = _wc.Loadout;
        var w0 = lo != null && lo.Length > 0 ? lo[0] : null;
        var w1 = lo != null && lo.Length > 1 ? lo[1] : null;
        if (w0 != _w0) { _w0 = w0; _chips[0].icon.sprite = GunIcon(w0); _chips[0].icon.enabled = w0 != null; }
        if (w1 != _w1) { _w1 = w1; _chips[1].icon.sprite = GunIcon(w1); _chips[1].icon.enabled = w1 != null; }
        bool nade = _gt != null && _gt.Active;
        int lit = nade || _wc.Hands ? -1 : Mathf.Clamp(_wc.CurrentIndex, 0, 1);
        for (int i = 0; i < 2; i++)
        {
            var c = _chips[i];
            int state = i == lit ? 1 : 0;
            if (state == c.shown) continue;
            c.shown = state;
            bool on = i == lit;
            c.bg.color = on ? new Color(0.17f, 0.16f, 0.13f, 0.82f) : Ui.A(Ui.Panel, 0.74f);
            c.frame.enabled = on;
            c.frame.color = Ui.A(Ui.Gold, 0.9f);
            c.line.enabled = on;
            c.key.color = on ? Ui.Gold : Ui.Text3;
            c.icon.color = new Color(1f, 1f, 1f, on ? 1f : 0.7f);
        }
        if (_gt != null && _nadeChip.rt.gameObject.activeSelf)
        {
            var t = nade ? _gt.Selected : GrenadeThrower.Chosen;
            int count = _gt.CountOf(t);
            int state = (int)t * 100 + count * 2 + (nade ? 1 : 0);
            if (state != _nadeChip.shown)
            {
                _nadeChip.shown = state;
                _nadeChip.icon.sprite = NadeIcon((int)t);
                _nadeChip.icon.color = count > 0 ? (nade ? Color.white : Ui.A(Color.white, 0.85f)) : Ui.A(Color.white, 0.25f);
                _nadeChip.bg.sprite = HudArt.Get(nade ? "btn_fire" : "btn") ?? _nadeChip.bg.sprite;
                _nadeChip.count.text = count.ToString();
                _nadeChip.count.color = count > 0 ? (nade ? Ui.Gold : Ui.Text) : Ui.Bad;
                _nadeChip.key.text = "[" + GameInput.Name(Act.Grenade, GameInput.UsingPad) + "]  " + GrenadeThrower.Names[(int)t];
            }
        }
    }

    Sprite GunIcon(WeaponData w)
    {
        if (w == null) return null;
        if (w.hudIcon != null) return w.hudIcon;
        if (_cat == null) return null;
        switch (w.weaponClass)
        {
            case WeaponClass.Shotgun: return _cat.iconShotgun;
            case WeaponClass.SR:
            case WeaponClass.OldRifle:
            case WeaponClass.MR: return _cat.iconSniper;
            case WeaponClass.Pistol: return _cat.iconPistol;
            default: return _cat.iconRifle;
        }
    }

    Sprite NadeIcon(int t)
    {
        var art = t >= 0 && t < HudArt.Nades.Length ? HudArt.Get(HudArt.Nades[t]) : null;     // cut from the HUD sheets
        if (art != null) return art;
        var sp = _cat.grenadeIcons != null && t >= 0 && t < _cat.grenadeIcons.Length ? _cat.grenadeIcons[t] : null;
        return sp != null ? sp : _cat.iconGrenade;
    }

    static string ModeOf(WeaponData w)
    {
        if (w == null) return "";
        if (w.launcher || w.weaponClass == WeaponClass.Launcher) return "SINGLE";
        switch (w.fireMode)
        {
            case FireMode.Auto: return "AUTO";
            case FireMode.Semi: return w.weaponClass == WeaponClass.Shotgun ? "SEMI" : "SEMI";
            default: return w.weaponClass == WeaponClass.Shotgun ? "PUMP" : "BOLT";
        }
    }

    void ShowHint()
    {
        int mag = _wc.CurrentAmmo, size = _wc.CurrentMagSize, res = _wc.CurrentReserve;
        string h;
        if (_gt != null && _gt.Active) h = "";
        else if (_wc.IsReloading) h = "RELOADING";
        else if (mag <= 0 && res <= 0) h = "<color=#ff6a5a>OUT OF AMMO</color>   FIND A SUPPLY CRATE";
        else if (mag <= 0) h = "RELOAD  <size=80%>[R]</size>";
        else if (res <= 0 && mag * 4 <= size) h = "<color=#ffb25a>LAST MAGAZINE</color>   FIND A SUPPLY CRATE";
        else h = "";
        if (h != _hintShown) { _hintShown = h; _hint.text = h; }
    }

    // "AMMO" over open supply crates nearby (further out when you are short of spare rounds)
    void ShowMarkers()
    {
        int used = 0;
        var cam = Camera.main;
        int res = _wc.CurrentReserve, size = _wc.CurrentMagSize;
        if (cam != null && SupplyCrate.All.Count > 0)
        {
            Vector3 eye = cam.transform.position;
            float range = res < Mathf.Max(1, size) ? 90f : 35f;
            foreach (var c in SupplyCrate.All)
            {
                if (c == null || !c.Up) continue;
                Vector3 p = c.transform.position + Vector3.up * 1.15f;
                float d = Vector3.Distance(eye, p);
                if (d > range || d < 1.5f) continue;
                Vector3 sp = cam.WorldToScreenPoint(p);
                if (sp.z <= 0f) continue;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, sp, null, out Vector2 lp)) continue;
                var t = Marker(used);
                t.rectTransform.anchoredPosition = lp;
                int m = Mathf.RoundToInt(d);
                if (_markerDist[used] != m) { _markerDist[used] = m; t.text = "AMMO\n<size=70%>" + m + " m</size>"; }
                t.alpha = Mathf.Lerp(1f, 0.45f, d / range);
                if (!t.enabled) t.enabled = true;
                if (++used >= 8) break;
            }
        }
        for (int i = used; i < _markers.Count; i++)
            if (_markers[i].enabled) { _markers[i].enabled = false; _markerDist[i] = -1; }
    }

    TMP_Text Marker(int i)
    {
        while (_markers.Count <= i)
        {
            var t = Text("AmmoMarker", _root, 18f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 44f), true);
            t.color = new Color(0.62f, 1f, 0.5f, 1f);
            t.enabled = false;
            _markers.Add(t);
            _markerDist.Add(-1);
        }
        return _markers[i];
    }

    void Fps()
    {
        if (_fps == null) return;
        _fpsFrames++;
        _fpsTime += Time.unscaledDeltaTime;
        bool on = !DebugOverlay.Shown && ShowFps;
        if (_fps.enabled != on) _fps.enabled = on;
        if (_fpsTime < 0.5f) return;
        int f = Mathf.RoundToInt(_fpsFrames / _fpsTime);
        _fpsFrames = 0; _fpsTime = 0f;
        _fps.text = f + " FPS";
        _fps.color = f >= 55 ? new Color(0.62f, 1f, 0.62f, 0.85f) : f >= 30 ? new Color(1f, 0.9f, 0.45f, 0.9f) : new Color(1f, 0.45f, 0.4f, 0.95f);
    }

    // ------------------------------------------------------------------ supply crate pick-up (local player)
    void OnRestocked(int rounds, bool nade)
    {
        var ec = EnvCatalog.I;
        if (ec != null) CombatFX.Play2D(EnvCatalog.Pick(ec.supplyPickup), 0.7f);
        string msg = rounds > 0 ? "+" + rounds + " ROUNDS" : "";
        if (nade) msg += msg.Length > 0 ? "   +1 FRAG" : "+1 FRAG";
        ShowToast(msg);
    }

    void ShowToast(string msg, float seconds = 2.6f)
    {
        if (_cat == null || _cat.toast == null || _toasts == null || string.IsNullOrEmpty(msg)) return;
        int extra = _toasts.childCount - 2;          // three at most
        for (int i = 0; i < extra; i++) Destroy(_toasts.GetChild(i).gameObject);
        var go = Instantiate(_cat.toast, _toasts, false);
        var t = go.GetComponent<Toast>();
        if (t != null) t.Show(msg, seconds);
        else Destroy(go, seconds);
    }
}
