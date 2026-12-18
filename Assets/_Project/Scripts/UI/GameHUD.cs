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

    sealed class Chip { public RectTransform rt; public Image bg, icon, line; public TMP_Text key, count; public int shown = -99; }

    HudCatalog _cat;
    Canvas _canvas, _fpsCanvas;
    RectTransform _root, _toasts;
    TMP_Text _fps, _name, _hpText, _regen, _gunName, _ammo, _mode, _hint;
    Image _hpFill, _hpTrail, _gunImg, _reload;
    RawImage _edges;
    readonly Chip[] _chips = new Chip[7];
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

    // Phones: the thumbs own both lower corners, so everything sits in the bottom middle, smaller:
    // health at the very bottom, the gun on it, the guns and grenades row on top. (PC keeps the corners.)
    void PhoneLayout()
    {
        var health = (RectTransform)_root.Find("HealthPanel");
        var gun = (RectTransform)_root.Find("WeaponPanel");
        var slots = (RectTransform)_root.Find("Slots");
        float y = 10f;
        y = Stack(health, y, 0.86f);
        y = Stack(gun, y + 6f, 0.78f);
        Stack(slots, y + 6f, 0.78f);
        _hint.rectTransform.anchoredPosition = new Vector2(0f, 300f);
        _toasts.anchoredPosition = new Vector2(0f, 330f);
    }

    static float Stack(RectTransform rt, float y, float scale)
    {
        if (rt == null) return y;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, y);
        rt.localScale = Vector3.one * scale;
        return y + rt.sizeDelta.y * scale;
    }

    void BuildHealth()
    {
        var p = Panel("HealthPanel", _root, new Vector2(0f, 0f), new Vector2(30f, 28f), new Vector2(430f, 86f), PanelCol);
        var strip = Img("Accent", p, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 12f), new Vector2(4f, 62f), Accent);
        strip.sprite = null;
        _name = Text("PlayerName", p, 21f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -8f), new Vector2(300f, 26f), true);
        var back = Img("HealthBack", p, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 18f), new Vector2(300f, 16f), new Color(0f, 0f, 0f, 0.55f));
        _hpTrail = Bar("HealthTrail", back.rectTransform, new Color(1f, 0.92f, 0.86f, 0.55f));
        _hpFill = Bar("HealthFill", back.rectTransform, TextCol);
        _hpText = Text("Health", p, 44f, TextAlignmentOptions.BaselineRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 14f), new Vector2(96f, 56f), true);
        _regen = Text("Regen", p, 30f, TextAlignmentOptions.BaselineRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-104f, 16f), new Vector2(24f, 40f), true);
        _regen.text = "+"; _regen.color = new Color(0.55f, 1f, 0.55f, 0f);
    }

    void BuildWeapon()
    {
        const float W = 524f, H = 138f, X = -30f, Y = 28f;
        var p = Panel("WeaponPanel", _root, new Vector2(1f, 0f), new Vector2(X, Y), new Vector2(W, H), PanelCol);
        _gunImg = Img("GunPicture", p, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 33f), new Vector2(310f, 100f), Color.white);
        _gunImg.preserveAspect = true;
        var ol = _gunImg.gameObject.AddComponent<Outline>();          // a faint light rim: dark guns on a dark panel
        ol.effectColor = new Color(1f, 1f, 1f, 0.22f); ol.effectDistance = new Vector2(1.3f, -1.3f);
        _gunName = Text("GunName", p, 23f, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 7f), new Vector2(320f, 28f), true);
        _ammo = Text("Ammo", p, 66f, TextAlignmentOptions.BaselineRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 46f), new Vector2(200f, 82f), true);
        _mode = Text("FireMode", p, 19f, TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 9f), new Vector2(180f, 26f), true);
        _mode.color = Accent;
        _reload = Img("ReloadBar", p, new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(W, 3f), Accent);
        _reload.type = Image.Type.Filled; _reload.fillMethod = Image.FillMethod.Horizontal; _reload.fillAmount = 0f;
        _reload.sprite = White();

        // the slots: two guns, a gap, five grenades
        var row = new GameObject("Slots", typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(_root, false);
        row.anchorMin = row.anchorMax = new Vector2(1f, 0f); row.pivot = new Vector2(1f, 0f);
        row.anchoredPosition = new Vector2(X, Y + H + 8f); row.sizeDelta = new Vector2(W, 58f);
        float x = W - (2 * 98f + 6f + 14f + 5 * 56f + 4 * 6f);
        for (int i = 0; i < 7; i++)
        {
            bool gun = i < 2;
            float w = gun ? 98f : 56f;
            _chips[i] = MakeChip(row, i, x, w, gun ? (i + 1).ToString() : (i + 2).ToString());
            x += w + (i == 1 ? 6f + 14f : 6f);
        }
    }

    Chip MakeChip(RectTransform row, int i, float x, float w, string key)
    {
        var c = new Chip();
        c.bg = Img("Slot_" + i, row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(x, 0f), new Vector2(w, 58f), ChipCol);
        c.bg.sprite = Round(); c.bg.type = Image.Type.Sliced;
        c.rt = c.bg.rectTransform;
        bool gun = i < 2;
        c.icon = Img("Icon", c.rt, new Vector2(0f, 0f), new Vector2(0f, 0f), gun ? new Vector2(8f, 8f) : new Vector2(8f, 6f), gun ? new Vector2(w - 14f, 36f) : new Vector2(w - 16f, 40f), Color.white);
        c.icon.preserveAspect = true;
        c.line = Img("Lit", c.rt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(6f, 0f), new Vector2(w - 12f, 3f), Accent);
        c.line.enabled = false;
        c.key = Text("Key", c.rt, 16f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(6f, -2f), new Vector2(22f, 20f), true);
        c.key.text = key; c.key.color = DimText;
        if (!gun)
        {
            c.count = Text("NadeCount_" + (i - 2), c.rt, 20f, TextAlignmentOptions.BottomRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-5f, 2f), new Vector2(30f, 24f), true);
            var sp = _cat.grenadeIcons != null && _cat.grenadeIcons.Length > i - 2 ? _cat.grenadeIcons[i - 2] : null;
            c.icon.sprite = sp != null ? sp : _cat.iconGrenade;
        }
        return c;
    }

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
        bool show = _hp != null && _wc != null && NetworkClient.isConnected && !_hp.IsDead && _wc.CurrentWeapon != null && !MatchIntro.Cinematic;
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
        _hpFill.color = f > 0.6f ? TextCol : f > 0.3f ? Color.Lerp(Warn, TextCol, (f - 0.3f) / 0.3f) : Bad;

        int shown = Mathf.CeilToInt(cur);
        if (shown != _hpShown) { _hpShown = shown; _hpText.text = shown.ToString(); _hpText.color = f > 0.3f ? TextCol : Bad; }
        float regen = Time.unscaledTime < _regenUntil ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
        _regen.color = new Color(0.55f, 1f, 0.55f, Mathf.MoveTowards(_regen.color.a, regen, dt * 6f));

        // red edges: a flash on each hit, a slow pulse while low
        _hurt = Mathf.MoveTowards(_hurt, 0f, dt * 1.4f);
        float low = f < 0.35f ? (1f - f / 0.35f) * (0.32f + 0.14f * Mathf.Sin(Time.unscaledTime * 5f)) : 0f;
        var ec = _edges.color; ec.a = Mathf.Max(low, _hurt * 0.6f); _edges.color = ec;

        string n = _score != null ? _score.DisplayName ?? "" : "";      // the raw name: cleaned only when it changes
        if (n != _nameShown) { _nameShown = n; _name.text = RoomSettings.CleanName(n).ToUpperInvariant(); }
    }

    // the gun (or grenade) in your hands
    void ShowHands()
    {
        bool nade = _gt != null && _gt.Active;
        int held = nade ? 100 + (int)_gt.Selected : _wc.CurrentIndex;
        var cw = _wc.CurrentWeapon;
        if (held != _held || (!nade && cw != _wShown))
        {
            _held = held; _wShown = cw; _mag = _size = _res = -1;
            if (nade)
            {
                int t = (int)_gt.Selected;
                _gunImg.sprite = NadeIcon(t);
                _gunName.text = GrenadeThrower.Names[t] + " GRENADE";
                _mode.text = "THROW";
            }
            else
            {
                _gunImg.sprite = GunIcon(cw);
                _gunName.text = cw != null ? cw.displayName.ToUpperInvariant() : "";
                _mode.text = ModeOf(cw);
            }
            _gunImg.enabled = _gunImg.sprite != null;
        }
        if (nade)
        {
            int c = _gt.CountOf(_gt.Selected);
            if (c != _mag) { _mag = c; _ammo.text = "<size=66>" + c + "</size><size=26><color=#A4AAB0>  LEFT</color></size>"; _ammo.color = c > 0 ? TextCol : Bad; }
            _reload.fillAmount = 0f;
            return;
        }
        int mag = _wc.CurrentAmmo, size = _wc.CurrentMagSize, res = _wc.CurrentReserve;
        if (mag != _mag || size != _size || res != _res)
        {
            _mag = mag; _size = size; _res = res;
            _ammo.text = "<size=66>" + mag + "</size><size=30><color=" + (res > 0 ? "#A4AAB0" : "#FF6A5A") + ">  / " + res + "</color></size>";
            _ammo.color = mag <= 0 ? Bad : mag * 4 <= size ? Warn : TextCol;
        }
        _reload.fillAmount = _wc.IsReloading ? _wc.ReloadProgress : 0f;
    }

    // the slot row: two guns and five grenades
    void ShowSlots()
    {
        var lo = _wc.Loadout;
        var w0 = lo != null && lo.Length > 0 ? lo[0] : null;
        var w1 = lo != null && lo.Length > 1 ? lo[1] : null;
        if (w0 != _w0) { _w0 = w0; _chips[0].icon.sprite = GunIcon(w0); _chips[0].icon.enabled = w0 != null; }
        if (w1 != _w1) { _w1 = w1; _chips[1].icon.sprite = GunIcon(w1); _chips[1].icon.enabled = w1 != null; }
        int lit = _gt != null && _gt.Active ? 2 + (int)_gt.Selected : Mathf.Clamp(_wc.CurrentIndex, 0, 1);
        for (int i = 0; i < 7; i++)
        {
            var c = _chips[i];
            int count = i < 2 ? 1 : _gt != null ? _gt.CountOf((GrenadeType)(i - 2)) : 0;
            int state = (i == lit ? 1000 : 0) + count;
            if (state == c.shown) continue;
            c.shown = state;
            bool on = i == lit;
            c.bg.color = on ? ChipOn : ChipCol;
            c.line.enabled = on;
            c.key.color = on ? Accent : DimText;
            float a = on ? 1f : i < 2 ? 0.55f : count > 0 ? 0.8f : 0.22f;
            c.icon.color = new Color(1f, 1f, 1f, a);
            if (c.count != null)
            {
                c.count.text = count.ToString();
                c.count.color = count > 0 ? (on ? Accent : TextCol) : new Color(DimText.r, DimText.g, DimText.b, 0.6f);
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
