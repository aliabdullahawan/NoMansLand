using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Local player's sight picture, drawn on top of the first-person gun.
//  * Magnified scopes: picture-in-picture. A second camera renders the world zoomed in, and that image is shown
//    inside the scope's rear lens (circle, reticle, dark rim). Everything around the scope stays normal.
//  * Red-dot / holo sights: the glowing reticle sits in the middle of the sight window.
// The pack lens glass is hidden on the first-person gun, so nothing hazy covers the view.
// Textures and the mask sprite are generated at runtime: no assets to lose.
public class ScopeOverlay : MonoBehaviour
{
    public enum Kind { None, Dot, Holo, Scope }

    RectTransform _circle, _dot;
    CanvasGroup _circleGroup, _dotGroup;
    RawImage _view, _dotImg;
    Camera _scopeCam;
    RenderTexture _rt;
    static Texture2D _scopeTex, _dotTex, _holoTex, _maskTex;
    static Sprite _maskSprite;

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

        // scope picture: circular mask -> zoomed camera image -> reticle + rim
        _circle = Child("ScopeCircle", transform);
        _circleGroup = _circle.gameObject.AddComponent<CanvasGroup>();
        _circleGroup.blocksRaycasts = false; _circleGroup.interactable = false;
        var maskImg = _circle.gameObject.AddComponent<Image>();
        maskImg.sprite = MaskSprite(); maskImg.raycastTarget = false;
        _circle.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var view = Child("View", _circle); Stretch(view);
        _view = view.gameObject.AddComponent<RawImage>(); _view.raycastTarget = false;
        var ret = Child("Reticle", _circle); Stretch(ret);
        var reticle = ret.gameObject.AddComponent<RawImage>(); reticle.texture = ScopeTex(); reticle.raycastTarget = false;

        _dot = Child("Dot", transform);
        _dotGroup = _dot.gameObject.AddComponent<CanvasGroup>();
        _dotGroup.blocksRaycasts = false; _dotGroup.interactable = false;
        _dotImg = _dot.gameObject.AddComponent<RawImage>(); _dotImg.raycastTarget = false;

        Hide();
    }

    /// <param name="kind">sight type in use (None while reloading, throwing, in menus...)</param>
    /// <param name="ads">aim blend 0..1</param>
    /// <param name="main">world camera</param>
    /// <param name="view">first-person (overlay) camera that draws the gun</param>
    /// <param name="eye">sight eye point on the first-person gun (+Z = line of sight)</param>
    /// <param name="lensRadius">rear lens radius, metres</param>
    /// <param name="zoomFov">the scope's field of view</param>
    /// <param name="baseFov">normal (hip) field of view; magnification = baseFov / zoomFov</param>
    public void Show(Kind kind, float ads, Camera main, Camera view, Transform eye, float lensRadius, float zoomFov, float baseFov)
    {
        if (main == null || view == null || eye == null) { Hide(); return; }
        Vector3 c = view.WorldToScreenPoint(eye.position);
        Vector3 edge = view.WorldToScreenPoint(eye.position + eye.up * lensRadius);
        bool inFront = c.z > 0.001f;

        float scopeA = kind == Kind.Scope && inFront ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.9f, ads)) : 0f;
        float dotA = (kind == Kind.Dot || kind == Kind.Holo) && inFront ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, ads)) : 0f;
        _circleGroup.alpha = scopeA;
        _dotGroup.alpha = dotA;

        if (scopeA > 0f)
        {
            float d = Mathf.Clamp(Mathf.Abs(edge.y - c.y) * 2f, Screen.height * 0.15f, Screen.height * 0.9f);
            Place(_circle, c, d, d);
            EnsureScopeCam(main, Mathf.Clamp(Mathf.NextPowerOfTwo((int)d), 256, 1024));
            _scopeCam.enabled = true;
            // looks exactly down the scope: same eye, the scope's own direction (sway and recoil move the picture)
            _scopeCam.transform.SetPositionAndRotation(main.transform.position, eye.rotation);
            // the circle covers angle a of the screen; showing (a / magnification) of the world in it gives true zoom
            float a = 2f * Mathf.Atan(d / Screen.height * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            float mag = Mathf.Max(1f, baseFov / Mathf.Max(1f, zoomFov));
            _scopeCam.fieldOfView = Mathf.Clamp(a / mag, 1f, 60f);
            _scopeCam.cullingMask = main.cullingMask;
            _scopeCam.farClipPlane = main.farClipPlane;
            _view.texture = _rt;
        }
        else if (_scopeCam != null) _scopeCam.enabled = false;

        if (dotA > 0f)
        {
            _dotImg.texture = kind == Kind.Holo ? HoloTex() : DotTex();
            float s = kind == Kind.Holo ? Screen.height * 0.075f : Screen.height * 0.018f;
            Place(_dot, c, s, s);
        }
    }

    public void Hide()
    {
        if (_circleGroup != null) _circleGroup.alpha = 0f;
        if (_dotGroup != null) _dotGroup.alpha = 0f;
        if (_scopeCam != null) _scopeCam.enabled = false;
    }

    void EnsureScopeCam(Camera main, int size)
    {
        if (_rt != null && _rt.width != size) { if (_scopeCam != null) _scopeCam.targetTexture = null; _rt.Release(); Destroy(_rt); _rt = null; }
        if (_rt == null) _rt = new RenderTexture(size, size, 24) { name = "ScopeRT", antiAliasing = 1 };
        if (_scopeCam == null)
        {
            var go = new GameObject("ScopeCamera");
            go.transform.SetParent(transform, false);
            _scopeCam = go.AddComponent<Camera>();
            _scopeCam.CopyFrom(main);
            _scopeCam.nearClipPlane = 0.2f;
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
    }

    void OnDestroy()
    {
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
        _maskTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ScopeMask" };
        _maskTex.SetPixels32(px); _maskTex.Apply(false, false);
        _maskSprite = Sprite.Create(_maskTex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        return _maskSprite;
    }

    // Clear glass with a soft dark rim towards the edge and a mil-dot crosshair with thick outer posts.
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
                float rim = Mathf.InverseLerp(R * 0.72f, R * 0.99f, r);
                float a = rim * rim * 0.9f;
                float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                float thin = 1.4f, thick = 7f;
                bool lineH = ay < (ax > R * 0.55f ? thick : thin);
                bool lineV = ax < (ay > R * 0.55f ? thick : thin);
                if (lineH || lineV) a = 1f;
                for (int k = 1; k <= 7; k++)
                {
                    float m = R * 0.07f * k;
                    if ((Sq(ax - m) + Sq(ay) < 10f) || (Sq(ay - m) + Sq(ax) < 10f)) a = 1f;
                }
                px[y * N + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 255f));
            }
        _scopeTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "ScopeReticle" };
        _scopeTex.SetPixels32(px); _scopeTex.Apply(false, false);
        return _scopeTex;
    }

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
                float core = 1f - Mathf.SmoothStep(0.22f, 0.32f, r), glow = Mathf.Clamp01(1f - r) * 0.35f;
                float a = Mathf.Max(core, glow * glow);
                px[y * N + x] = new Color32(255, (byte)(40 + core * 60f), (byte)(30 + core * 40f), (byte)(a * 255f));
            }
        _dotTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RedDot" };
        _dotTex.SetPixels32(px); _dotTex.Apply(false, false);
        return _dotTex;
    }

    public static Texture2D HoloTex()
    {
        if (_holoTex != null) return _holoTex;
        const int N = 256;
        var px = new Color32[N * N];
        float c = (N - 1) * 0.5f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float r = Mathf.Sqrt(Sq(x - c) + Sq(y - c)) / (N * 0.5f);
                float ring = 1f - Mathf.SmoothStep(0.015f, 0.04f, Mathf.Abs(r - 0.82f));
                float dot = 1f - Mathf.SmoothStep(0.035f, 0.06f, r);
                float ax = Mathf.Abs(x - c) / (N * 0.5f), ay = Mathf.Abs(y - c) / (N * 0.5f);
                float tick = ((ax < 0.018f && ay > 0.84f && ay < 0.97f) || (ay < 0.018f && ax > 0.84f && ax < 0.97f)) ? 1f : 0f;
                float a = Mathf.Clamp01(Mathf.Max(ring, Mathf.Max(dot, tick)));
                px[y * N + x] = new Color32(255, 60, 50, (byte)(a * 235f));
            }
        _holoTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HoloReticle" };
        _holoTex.SetPixels32(px); _holoTex.Apply(false, false);
        return _holoTex;
    }

    static float Sq(float v) => v * v;
}
