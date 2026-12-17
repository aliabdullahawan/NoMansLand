using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Local player's sight picture, drawn on top of the first-person gun.
//  * Magnified scopes: picture-in-picture. A second camera renders the world zoomed in (never the player's own gun
//    or arms) and the image is cut to the scope's eyepiece: a circle for round scopes, a rounded rectangle for
//    box-shaped ones, with a black reticle (no red dot). Around a round eyepiece the screen goes dark (black eyepiece
//    ring fading into a dimmed world), so the picture is what you look at, as in modern shooters. Inside the picture an
//    eye-relief shadow opens up as the scope comes to the eye and slides in from the side when the scope swings off the
//    line of sight (sway, recoil, walking): the picture only looks perfect when you are settled.
//  * Red-dot / holo sights (1x): a small glowing red dot (red dot) or a thin ring + dot (holo) in the window.
//    Tube sights (Aimpoint style): the world seen through the tube's rear opening is drawn there at 1x, lined up
//    with the world around it, so the inside of the tube never shows up as a grey funnel.
// The lens glass is hidden on the first-person gun, so nothing hazy covers the view.
// Textures and mask sprites are generated at runtime: no assets to lose.
//  * Thermal scopes: the same scope picture. While the scope camera renders (without post-processing), every warm
//    body (anything with Health, and corpses) draws with the ThermalHeat material and every flame particle with a
//    ThermalHeatParticle copy of its own texture; the picture is shown through ThermalView: white-hot grey (world cold
//    grey, black sky, heat white) or red heat (the world in its own colours, heat bright red).
//    Walls still hide bodies: it is a real render, not an outline through walls. Grey scopes: at dawn, dusk, night or
//    in a storm the scope camera renders with noon light (TimeOfDayApplier.DaylightBegin / End) and the picture's
//    brightness adjusts itself, so the scope shows the world as clearly as at noon while the rest of the screen stays
//    dark. Red scopes show the real time of day (night stays night), heat in red.
public class ScopeOverlay : MonoBehaviour
{
    public enum Kind { None, Dot, Holo, Scope }

    /// <summary>On-screen size of the 1x reticles (fraction of the screen height).</summary>
    public static float DotSize = 0.02f, HoloSize = 0.03f;

    /// <summary>How dark the screen around a scope picture gets (3x and up / 2x / box-shaped windows).</summary>
    public static float DimHigh = 0.6f, DimLow = 0.42f, DimRect = 0.3f;
    /// <summary>Eye-relief shadow: how far it slides per pixel the scope swings off the line of sight, past a small
    /// dead zone (share of the picture) that keeps the picture clean while you hold still.</summary>
    public static float EyeShadowGain = 2f, EyeShadowDead = 0.025f;
    /// <summary>Last frame, in pixels: eye point from the screen centre, scope axis from the eye point, shadow offset.</summary>
    public Vector2 EyePx { get; private set; }
    public Vector2 AxisPx { get; private set; }
    public Vector2 EyeShadowOffset => _eyeOff;

    RectTransform _circle, _dot, _shadow, _eyeShadow;
    CanvasGroup _circleGroup, _dotGroup, _shadowGroup, _dimGroup, _eyeGroup;
    Image _mask;
    RawImage _view, _dotImg, _reticle, _shadowImg;
    Camera _scopeCam;
    RenderTexture _rt;
    static Texture2D _scopeTex, _scopeRectTex, _dotTex, _holoTex, _maskTex, _rectMaskTex, _shadowTex, _tubeTex, _tubeShadeTex, _eyeHoleTex;
    bool _offCentre;
    Vector2 _eyeOff;
    static Sprite _maskSprite, _rectMaskSprite;

    // the zoomed picture that is on screen now (marks above heads are placed with it)
    static ScopeOverlay _live; Rect _picture; int _pictureFrame = -9;
    /// <summary>Is a magnified scope picture on the screen? Its camera and its place in pixels (origin bottom left).</summary>
    public static bool Picture(out Camera cam, out Rect px)
    {
        cam = _live != null ? _live._scopeCam : null; px = _live != null ? _live._picture : default;
        return cam != null && Time.frameCount - _live._pictureFrame <= 1;
    }

    // thermal
    int _thermal;                     // 0 off, 1 white-hot grey, 2 red heat
    readonly Dictionary<Material, Material> _flameMats = new Dictionary<Material, Material>();
    readonly List<Renderer> _hot = new List<Renderer>();
    readonly List<List<Material>> _hotSaved = new List<List<Material>>();
    readonly List<Material> _heatList = new List<Material>();
    float _nextHotScan;
    bool _swapped;
    /// <summary>Thermal picture in use (last frame).</summary>
    public bool ThermalOn => _thermal > 0 && _scopeCam != null && _scopeCam.enabled;
    /// <summary>Flame particle systems drawn hot in the last thermal frame.</summary>
    public int FlameCount { get; private set; }
    /// <summary>Warm bodies drawn hot in the last thermal frame.</summary>
    public int HotCount { get; private set; }

    public static ScopeOverlay Create()
    {
        var go = new GameObject("ScopeOverlay");
        var so = go.AddComponent<ScopeOverlay>();
        so.Build();
        return so;
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -50;   // under the HUD and every menu
        gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

        // whole screen dimmed around a scope picture
        var dim = Child("ScopeDim", transform); Stretch(dim);
        _dimGroup = Group(dim);
        var di = dim.gameObject.AddComponent<RawImage>(); di.texture = Texture2D.whiteTexture; di.color = Color.black; di.raycastTarget = false;

        // eyepiece shadow (behind the scope picture): black ring fading out around a round eyepiece; for tube sights the
        // dark inside of the tube around the view
        _shadow = Child("ScopeShadow", transform);
        _shadowGroup = Group(_shadow);
        _shadowImg = _shadow.gameObject.AddComponent<RawImage>(); _shadowImg.texture = ShadowTex(); _shadowImg.raycastTarget = false;

        // scope picture: mask (circle / rounded rectangle) -> zoomed camera image -> reticle + rim
        _circle = Child("ScopeCircle", transform);
        _circleGroup = Group(_circle);
        _mask = _circle.gameObject.AddComponent<Image>();
        _mask.sprite = MaskSprite(); _mask.raycastTarget = false;
        _circle.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var view = Child("View", _circle); Stretch(view);
        _view = view.gameObject.AddComponent<RawImage>(); _view.raycastTarget = false;
        var ret = Child("Reticle", _circle); Stretch(ret);
        _reticle = ret.gameObject.AddComponent<RawImage>(); _reticle.texture = ScopeTex(); _reticle.raycastTarget = false;
        // eye-relief shadow over the picture (clipped to it by the mask): black with a soft round hole
        _eyeShadow = Child("EyeShadow", _circle);
        _eyeShadow.anchorMin = _eyeShadow.anchorMax = _eyeShadow.pivot = new Vector2(0.5f, 0.5f);
        _eyeGroup = Group(_eyeShadow);
        var eh = _eyeShadow.gameObject.AddComponent<RawImage>(); eh.texture = EyeHoleTex(); eh.raycastTarget = false;

        _dot = Child("Dot", transform);
        _dotGroup = Group(_dot);
        _dotImg = _dot.gameObject.AddComponent<RawImage>(); _dotImg.raycastTarget = false;

        Hide();
    }

    static CanvasGroup Group(RectTransform r)
    {
        var g = r.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false; g.interactable = false;
        return g;
    }

    /// <param name="kind">sight type in use (None while reloading, throwing, in menus...)</param>
    /// <param name="ads">aim blend 0..1</param>
    /// <param name="main">world camera</param>
    /// <param name="view">camera that draws the gun (the same world camera in true first person)</param>
    /// <param name="eye">sight eye point on the first-person gun (+Z = line of sight)</param>
    /// <param name="lensRadius">eyepiece radius (half height of a rectangular window), metres</param>
    /// <param name="zoomFov">the scope's field of view</param>
    /// <param name="baseFov">normal (hip) field of view; magnification = baseFov / zoomFov</param>
    /// <param name="window">0 round eyepiece, 1 rectangular window</param>
    /// <param name="aspect">window width / height (rectangular windows)</param>
    /// <param name="fill">smallest share of the screen height the scope picture takes when fully aimed</param>
    /// <param name="tubeDepth">1x tube sights: distance from the eye point back to the tube's rear opening (0 = open sight)</param>
    public void Show(Kind kind, float ads, Camera main, Camera view, Transform eye, float lensRadius, float zoomFov, float baseFov,
                     int window = 0, float aspect = 1f, float fill = 0f, float tubeDepth = 0f, int thermal = 0)
    {
        if (main == null || view == null || eye == null) { Hide(); return; }
        Vector3 c = view.WorldToScreenPoint(eye.position);
        Vector3 edge = view.WorldToScreenPoint(eye.position + eye.up * lensRadius);
        bool inFront = c.z > 0.001f;

        float scopeA = kind == Kind.Scope && inFront ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.9f, ads)) : 0f;
        float dotA = (kind == Kind.Dot || kind == Kind.Holo) && inFront ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, ads)) : 0f;
        bool tube = (kind == Kind.Dot || kind == Kind.Holo) && tubeDepth > 0.005f && inFront;
        float tubeA = tube ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.85f, ads)) : 0f;
        _circleGroup.alpha = Mathf.Max(scopeA, tubeA);
        _dotGroup.alpha = dotA;

        bool rect = window == 1;
        float mag = Mathf.Max(1f, baseFov / Mathf.Max(1f, zoomFov));
        _shadowGroup.alpha = rect ? 0f : Mathf.Max(scopeA, tubeA);
        _dimGroup.alpha = scopeA * (rect ? DimRect : mag > 2.4f ? DimHigh : DimLow);
        _eyeGroup.alpha = scopeA;
        if (scopeA > 0f)
        {
            if (_offCentre && _scopeCam != null) { _scopeCam.ResetProjectionMatrix(); _offCentre = false; }
            // eyepiece as projected, but at least `fill` of the screen height once aimed (85 % above 2x)
            float d = Mathf.Max(Mathf.Abs(edge.y - c.y) * 2f, fill * Screen.height * SS(0.55f, 0.95f, ads));
            d = Mathf.Clamp(d, Screen.height * 0.15f, Screen.height * 0.95f);
            float w = rect ? d * Mathf.Clamp(aspect, 0.5f, 2.5f) : d;
            Place(_circle, c, w, d);
            if (scopeA > 0.5f) { _live = this; _pictureFrame = Time.frameCount; _picture = new Rect(c.x - w * 0.5f, c.y - d * 0.5f, w, d); }
            if (!rect) { Place(_shadow, c, d * 2f, d * 2f); _shadowImg.texture = ShadowTex(); }
            EyeShadow(view, eye, c, w, d, ads, rect);
            _mask.sprite = rect ? RectMaskSprite() : MaskSprite();
            _mask.type = rect ? Image.Type.Sliced : Image.Type.Simple;
            _reticle.texture = rect ? ScopeRectTex() : ScopeTex();

            int h = Mathf.Clamp(Mathf.NextPowerOfTwo((int)d), 256, 1024);
            EnsureScopeCam(main, Mathf.Max(64, Mathf.RoundToInt(h * w / d)), h);
            SetThermal(thermal, main);
            _scopeCam.enabled = true;
            // looks exactly down the scope: same eye, the scope's own direction (sway and recoil move the picture)
            _scopeCam.transform.SetPositionAndRotation(main.transform.position, eye.rotation);
            // the window covers angle a of the screen (vertically); showing (a / magnification) of the world in it gives true zoom
            float a = 2f * Mathf.Atan(d / Screen.height * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            _scopeCam.fieldOfView = Mathf.Clamp(a / mag, 0.5f, 60f);
            // the world only: never the player's own gun, arms or grenade (they sit right in front of the lens)
            _scopeCam.cullingMask = main.cullingMask & ~(1 << CombatFX.ViewLayer);
            _scopeCam.farClipPlane = main.farClipPlane;
            _view.texture = _rt;
        }
        else if (tubeA > 0f && !TubeView(main, view, eye, lensRadius, tubeDepth)) _circleGroup.alpha = _shadowGroup.alpha = 0f;
        else if (tubeA <= 0f && _scopeCam != null) _scopeCam.enabled = false;

        if (dotA > 0f)
        {
            _dotImg.texture = kind == Kind.Holo ? HoloTex() : DotTex();
            float s = Screen.height * (kind == Kind.Holo ? HoloSize : DotSize);
            Place(_dot, c, s, s);
        }
    }

    // Eye-relief shadow: a soft round hole the size of the picture once the scope is at the eye (smaller while it comes
    // up), sliding off-centre by how far the scope's line of sight is from the eye's: the gap between where the
    // eyepiece and a point down the tube land on screen (zero when you look straight down the scope).
    void EyeShadow(Camera view, Transform eye, Vector3 c, float w, float d, float ads, bool rect)
    {
        Vector3 far = view.WorldToScreenPoint(eye.position + eye.forward * 0.3f);
        Vector2 m = far.z > 0f ? (Vector2)(far - c) : Vector2.zero;
        EyePx = new Vector2(c.x - Screen.width * 0.5f, c.y - Screen.height * 0.5f); AxisPx = m;
        float len = m.magnitude, dead = d * EyeShadowDead;
        Vector2 target = len > dead ? m * ((len - dead) / len * EyeShadowGain) : Vector2.zero;
        target = Vector2.ClampMagnitude(target, d * 0.38f);
        _eyeOff = Vector2.Lerp(_eyeOff, target, 1f - Mathf.Exp(-30f * Time.deltaTime));
        float open = Mathf.Lerp(0.3f, 1f, SS(0.6f, 0.97f, ads));
        // hole diameter (the texture is twice that): a little wider than a round picture; a box window's corners darken
        float hole = (rect ? Mathf.Sqrt(w * w + d * d) * 0.98f : d * 1.12f) * open;
        _eyeShadow.anchoredPosition = _eyeOff;
        _eyeShadow.sizeDelta = new Vector2(hole * 2f, hole * 2f);
    }

    // 1x view through a tube sight's rear opening: the main camera's own view of that part of the screen (off-centre
    // frustum), without the player's gun, so the world inside lines up with the world around the tube.
    bool TubeView(Camera main, Camera view, Transform eye, float lensRadius, float tubeDepth)
    {
        Vector3 rear = eye.position - eye.forward * tubeDepth;
        Vector3 rc = view.WorldToScreenPoint(rear);
        if (rc.z <= 0.05f) { if (_scopeCam != null) _scopeCam.enabled = false; return false; }
        Vector3 re = view.WorldToScreenPoint(rear + eye.up * lensRadius * 1.08f);
        float d = Mathf.Clamp(Mathf.Abs(re.y - rc.y) * 2f, 16f, Screen.height * 1.4f);
        Place(_circle, rc, d, d);
        // the inside of the tube around the view is dark (not the grey of the lit model)
        Place(_shadow, rc, d * TubeShadeSpan, d * TubeShadeSpan); _shadowImg.texture = TubeShadeTex();
        _mask.sprite = MaskSprite(); _mask.type = Image.Type.Simple;
        _reticle.texture = TubeTex();
        int px = Mathf.Clamp(Mathf.CeilToInt(d / 64f) * 64, 64, 2048);   // about screen resolution, few re-allocations
        EnsureScopeCam(main, px, px);
        SetThermal(0, main);
        _scopeCam.enabled = true;
        _scopeCam.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
        _scopeCam.fieldOfView = main.fieldOfView;
        float n = _scopeCam.nearClipPlane, ty = Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad), tx = ty * main.aspect;
        float l = ((rc.x - d * 0.5f) / Screen.width * 2f - 1f) * tx * n, r = ((rc.x + d * 0.5f) / Screen.width * 2f - 1f) * tx * n;
        float b = ((rc.y - d * 0.5f) / Screen.height * 2f - 1f) * ty * n, t = ((rc.y + d * 0.5f) / Screen.height * 2f - 1f) * ty * n;
        _scopeCam.projectionMatrix = Matrix4x4.Frustum(l, r, b, t, n, main.farClipPlane);
        _offCentre = true;
        _scopeCam.cullingMask = main.cullingMask & ~(1 << CombatFX.ViewLayer);
        _scopeCam.farClipPlane = main.farClipPlane;
        _view.texture = _rt;
        return true;
    }

    public void Hide()
    {
        if (_circleGroup != null) _circleGroup.alpha = 0f;
        if (_shadowGroup != null) _shadowGroup.alpha = 0f;
        if (_dimGroup != null) _dimGroup.alpha = 0f;
        if (_eyeGroup != null) _eyeGroup.alpha = 0f;
        if (_dotGroup != null) _dotGroup.alpha = 0f;
        if (_scopeCam != null) _scopeCam.enabled = false;
    }

    void EnsureScopeCam(Camera main, int w, int h)
    {
        if (_rt != null && (_rt.width != w || _rt.height != h)) { if (_scopeCam != null) _scopeCam.targetTexture = null; _rt.Release(); Destroy(_rt); _rt = null; }
        // mip maps: the thermal picture reads the smallest one as the picture's average brightness (auto gain)
        if (_rt == null) _rt = new RenderTexture(w, h, 24) { name = "ScopeRT", antiAliasing = 1, useMipMap = true, autoGenerateMips = true };
        if (_scopeCam == null)
        {
            var go = new GameObject("ScopeCamera");
            go.transform.SetParent(transform, false);
            _scopeCam = go.AddComponent<Camera>();
            _scopeCam.CopyFrom(main);
            _scopeCam.nearClipPlane = 0.3f;
            _scopeCam.depth = main.depth - 1;
            var d = _scopeCam.GetUniversalAdditionalCameraData();
            var md = main.GetUniversalAdditionalCameraData();
            d.renderType = CameraRenderType.Base;
            d.cameraStack.Clear();
            d.renderPostProcessing = md != null && md.renderPostProcessing;
            d.renderShadows = true;
            d.antialiasing = AntialiasingMode.None;
        }
        _scopeCam.targetTexture = _rt;
        _scopeCam.aspect = (float)w / h;
    }

    // ---------------------------------------------------------------- thermal
    void SetThermal(int mode, Camera main)
    {
        var cat = WeaponCatalog.I;
        var viewMat = cat == null ? null : mode == 2 ? cat.thermalViewRed : mode == 1 ? cat.thermalView : null;
        if (viewMat == null || cat.thermalHeat == null) mode = 0;
        if (mode == _thermal) return;
        _thermal = mode;
        bool on = mode > 0;
        _view.material = on ? viewMat : null;
        // white-hot: the sky is cold (black); red heat keeps the sky as it is
        _scopeCam.clearFlags = mode == 1 ? CameraClearFlags.SolidColor : main.clearFlags;
        _scopeCam.backgroundColor = mode == 1 ? Color.black : main.backgroundColor;
        var d = _scopeCam.GetUniversalAdditionalCameraData();
        var md = main.GetUniversalAdditionalCameraData();
        d.renderPostProcessing = !on && md != null && md.renderPostProcessing;
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += BeginCam;
        RenderPipelineManager.endCameraRendering += EndCam;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCam;
        RenderPipelineManager.endCameraRendering -= EndCam;
        Restore();
    }

    // every warm body: players, bots, the dummy (Health), and bodies left on the ground
    void ScanHot()
    {
        _hot.Clear();
        foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None)) AddHot(h.gameObject);
        foreach (var c in FindObjectsByType<Corpse>(FindObjectsSortMode.None)) AddHot(c.gameObject);
        foreach (var p in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None)) if (IsFlame(p)) _hot.Add(p);
    }

    static readonly string[] HotWords = { "fire", "flame", "burn", "molotov", "ember", "torch", "spark", "blaze" };
    static readonly string[] ColdWords = { "smoke", "firefl", "steam", "dust", "fog", "mist", "water", "rain", "blood",
                                                  "distort", "haze", "glow", "ash", "light", "refract" };

    // a flame: its own name, a parent's (a few levels up), its material or its shader says fire, and nothing says smoke
    static bool IsFlame(ParticleSystemRenderer r)
    {
        var m = r.sharedMaterial;
        string names = (m != null ? m.name + " " + (m.shader != null ? m.shader.name : "") : "").ToLowerInvariant();
        for (var t = r.transform; t != null && names.Length < 400; t = t.parent) names += " " + t.name.ToLowerInvariant();
        foreach (var w in ColdWords) if (names.Contains(w)) return false;
        foreach (var w in HotWords) if (names.Contains(w)) return true;
        return false;
    }

    // where flame shaders keep the flame picture (URP / built-in particles, Vefects erosion particles)
    static readonly string[] FlameTexProps = { "_BaseMap", "_MainTex", "_Texture", "_MaskTexture" };

    // the flame's own texture (flipbook and all) in the heat marker colour
    Material FlameMat(Material orig)
    {
        var tmpl = WeaponCatalog.I != null ? WeaponCatalog.I.thermalHeatFlame : null;
        if (orig == null || tmpl == null) return tmpl;
        if (_flameMats.TryGetValue(orig, out var m) && m != null) return m;
        m = new Material(tmpl) { name = "ThermalFlame_" + orig.name };
        Texture tex = null;
        foreach (var prop in FlameTexProps)
            if (tex == null && orig.HasProperty(prop)) tex = orig.GetTexture(prop);
        if (tex != null) m.mainTexture = tex;
        _flameMats[orig] = m;
        return m;
    }

    void AddHot(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
            if (r is SkinnedMeshRenderer || r is MeshRenderer) _hot.Add(r);
    }

    void BeginCam(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _scopeCam || _thermal == 0 || _swapped) return;
        // grey (white-hot) scopes see the world as at noon whatever the hour; red scopes show the real time of day
        if (_thermal == 1) TimeOfDayApplier.DaylightBegin();
        var heat = WeaponCatalog.I != null ? WeaponCatalog.I.thermalHeat : null;
        if (heat == null) return;
        if (Time.unscaledTime >= _nextHotScan) { ScanHot(); _nextHotScan = Time.unscaledTime + 0.5f; }
        while (_hotSaved.Count < _hot.Count) _hotSaved.Add(new List<Material>());
        int n = 0, f = 0;
        for (int i = 0; i < _hot.Count; i++)
        {
            var r = _hot[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) { _hotSaved[i].Clear(); continue; }
            r.GetSharedMaterials(_hotSaved[i]);
            bool flame = r is ParticleSystemRenderer;
            _heatList.Clear();
            for (int k = 0; k < _hotSaved[i].Count; k++) _heatList.Add(flame ? FlameMat(_hotSaved[i][k]) : heat);
            r.SetSharedMaterials(_heatList);
            if (flame) f++; else n++;
        }
        HotCount = n; FlameCount = f;
        _swapped = true;
    }

    void EndCam(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam == _scopeCam) Restore();
    }

    void Restore()
    {
        TimeOfDayApplier.DaylightEnd();
        if (!_swapped) return;
        _swapped = false;
        for (int i = 0; i < _hot.Count && i < _hotSaved.Count; i++)
        {
            var r = _hot[i];
            if (r == null || _hotSaved[i].Count == 0) continue;
            r.SetSharedMaterials(_hotSaved[i]);
            _hotSaved[i].Clear();
        }
    }

    void OnDestroy()
    {
        foreach (var m in _flameMats.Values) if (m != null) Destroy(m);
        _flameMats.Clear();
        if (_scopeCam != null) _scopeCam.targetTexture = null;
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
    }

    // ---------------------------------------------------------------- helpers
    static RectTransform Child(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

    static void Place(RectTransform r, Vector3 screen, float w, float h)
    {
        r.anchorMin = r.anchorMax = Vector2.zero;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = new Vector2(screen.x, screen.y);
        r.sizeDelta = new Vector2(w, h);
    }

    /// <summary>GLSL-style smoothstep: 0 below e0, 1 above e1 (Mathf.SmoothStep is an interpolation, not this).</summary>
    public static float SS(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    static float Sq(float v) => v * v;

    static Texture2D Make(string name, int w, int h, Color32[] px, bool mips)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, mips) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = name };
        t.SetPixels32(px); t.Apply(mips, false);
        return t;
    }

    static Sprite MaskSprite()
    {
        if (_maskSprite != null) return _maskSprite;
        const int N = 256;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c));
                px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(N * 0.5f - 1f - r) * 255f));
            }
        _maskTex = Make("ScopeMask", N, N, px, false);
        _maskSprite = Sprite.Create(_maskTex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        return _maskSprite;
    }

    // rounded rectangle, 9-sliced so the corners stay round on any window shape
    static Sprite RectMaskSprite()
    {
        if (_rectMaskSprite != null) return _rectMaskSprite;
        const int N = 128, R = 40;
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float qx = Mathf.Max(0f, Mathf.Abs(x - (N - 1) * 0.5f) - ((N - 1) * 0.5f - R));
                float qy = Mathf.Max(0f, Mathf.Abs(y - (N - 1) * 0.5f) - ((N - 1) * 0.5f - R));
                float dist = Mathf.Sqrt(qx * qx + qy * qy);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(R - dist) * 255f));
            }
        _rectMaskTex = Make("ScopeRectMask", N, N, px, false);
        _rectMaskSprite = Sprite.Create(_rectMaskTex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
        return _rectMaskSprite;
    }

    // Round eyepiece: clear glass with a soft dark rim and a black crosshair with thick outer posts and mil dots.
    public static Texture2D ScopeTex()
    {
        if (_scopeTex != null) return _scopeTex;
        const int N = 1024;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f, R = N * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = SS(R * 0.955f, R * 0.998f, r);      // thin black edge; the eye shadow does the soft vignette
                a = Mathf.Max(a, Reticle(Mathf.Abs(dx), Mathf.Abs(dy), R));
                px[y * N + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 255f));
            }
        _scopeTex = Make("ScopeReticle", N, N, px, true);
        return _scopeTex;
    }

    // Rectangular window (box prism / digital sight): same reticle, edges darken towards the frame.
    public static Texture2D ScopeRectTex()
    {
        if (_scopeRectTex != null) return _scopeRectTex;
        const int N = 1024;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f, R = N * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float ax = Mathf.Abs(x - c), ay = Mathf.Abs(y - c);
                float e = Mathf.Max(ax, ay) / R;
                float a = SS(0.86f, 1f, e) * 0.8f;
                a = Mathf.Max(a, Reticle(ax, ay, R));
                px[y * N + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 255f));
            }
        _scopeRectTex = Make("ScopeRectReticle", N, N, px, true);
        return _scopeRectTex;
    }

    // fine centre cross (gap in the middle) + thick posts from 55 % out + small mil dots
    static float Reticle(float ax, float ay, float R)
    {
        const float thin = 2.1f, thick = 7.5f;
        float a = 0f;
        bool lineH = ay < (ax > R * 0.55f ? thick : thin) && ax > R * 0.012f;
        bool lineV = ax < (ay > R * 0.55f ? thick : thin) && ay > R * 0.012f;
        if (lineH || lineV) a = 1f;
        for (int k = 1; k <= 7; k++)
        {
            float m = R * 0.07f * k;
            if ((Sq(ax - m) + Sq(ay) < 12f) || (Sq(ay - m) + Sq(ax) < 12f)) a = 1f;
        }
        if (ax * ax + ay * ay < 6f) a = 1f;   // centre point
        return a;
    }

    // Eyepiece surround, drawn at twice the picture's size: opaque under the picture, a solid black eyepiece ring just
    // outside it, then fading out by twice the picture radius into the dimmed screen.
    static Texture2D ShadowTex()
    {
        if (_shadowTex != null) return _shadowTex;
        const int N = 512;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float rr = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.25f);     // 1 = picture edge, 2 = texture edge
                float a = 1f - SS(1.05f, 1.97f, rr);
                px[y * N + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a * (2f - a)) * 255f));
            }
        _shadowTex = Make("ScopeShadow", N, N, px, true);
        return _shadowTex;
    }

    /// <summary>Tube sights: the dark band drawn around the view, as a multiple of the view's diameter.</summary>
    public static float TubeShadeSpan = 1.45f;

    // Tube sights: dark band around the view covering the tube's inside wall (radius 1 .. 1.15), fading out by 1.42x
    // where the housing's own dark rim takes over.
    static Texture2D TubeShadeTex()
    {
        if (_tubeShadeTex != null) return _tubeShadeTex;
        const int N = 512;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f, R = N * 0.5f / TubeShadeSpan;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float rr = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / R;
                float a = 1f - SS(1.15f, 1.42f, rr);
                px[y * N + x] = new Color32(9, 9, 11, (byte)(Mathf.Clamp01(a) * 240f));
            }
        _tubeShadeTex = Make("TubeShade", N, N, px, true);
        return _tubeShadeTex;
    }

    // Eye-relief shadow: black with a soft round hole of half the texture's size.
    static Texture2D EyeHoleTex()
    {
        if (_eyeHoleTex != null) return _eyeHoleTex;
        const int N = 512;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.5f);     // hole edge at 0.5
                px[y * N + x] = new Color32(0, 0, 0, (byte)(SS(0.4f, 0.5f, r) * 255f));
            }
        _eyeHoleTex = Make("EyeHole", N, N, px, true);
        return _eyeHoleTex;
    }

    // Inside edge of a tube sight: clear, darkening over the last few percent so the picture meets the tube wall softly.
    static Texture2D TubeTex()
    {
        if (_tubeTex != null) return _tubeTex;
        const int N = 512;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.5f);
                px[y * N + x] = new Color32(8, 8, 10, (byte)(SS(0.88f, 1f, r) * 235f));
            }
        _tubeTex = Make("TubeEdge", N, N, px, true);
        return _tubeTex;
    }

    // Small red dot (about 1/200 of the screen height) with a faint glow.
    public static Texture2D DotTex()
    {
        if (_dotTex != null) return _dotTex;
        const int N = 64;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.5f);
                float core = 1f - SS(0.17f, 0.27f, r);
                float glow = (1f - SS(0.2f, 0.75f, r)) * 0.22f;
                float a = Mathf.Clamp01(core + glow);
                px[y * N + x] = new Color32(255, (byte)(35 + core * 70f), (byte)(30 + core * 50f), (byte)(a * 255f));
            }
        _dotTex = Make("RedDot", N, N, px, true);
        return _dotTex;
    }

    // Holographic reticle: thin ring (about one degree across) around a small dot.
    public static Texture2D HoloTex()
    {
        if (_holoTex != null) return _holoTex;
        const int N = 128;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.5f);
                float ring = 1f - SS(0.035f, 0.07f, Mathf.Abs(r - 0.8f));
                float dot = 1f - SS(0.08f, 0.13f, r);
                float a = Mathf.Clamp01(Mathf.Max(ring * 0.9f, dot));
                px[y * N + x] = new Color32(255, (byte)(45 + dot * 60f), (byte)(40 + dot * 40f), (byte)(a * 245f));
            }
        _holoTex = Make("HoloReticle", N, N, px, true);
        return _holoTex;
    }
}
