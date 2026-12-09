using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Head under water (the eye below a lake, pond, canal, shell hole or the sea): the world turns murky blue-green and
// close (fog, no sky), a little blurred and wobbly, the surface glows above with light shafts coming down, bubbles
// rise, sounds go dull (GameAudio.Underwater) and a low rumble plays. Splash going in, splash coming out.
// Runs after the sky / weather have set this frame's fog, and gives everything back when the head comes up.
[DefaultExecutionOrder(10000)]
public class Underwater : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static float Amount => _k;
    static float _k;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Application.isBatchMode || FindAnyObjectByType<Underwater>() != null) return;
        var go = new GameObject("Underwater");
        DontDestroyOnLoad(go);
        go.AddComponent<Underwater>();
    }

    // the colour of each kind of water a metre or two down at noon, and how far you see in it
    struct Look { public Color tint; public float see; public string name; }
    static readonly Look Sea = new Look { tint = new Color(0.08f, 0.30f, 0.36f), see = 16f, name = "sea" };
    static readonly Look Lake = new Look { tint = new Color(0.09f, 0.27f, 0.22f), see = 12f, name = "lake" };
    static readonly Look Stream = new Look { tint = new Color(0.12f, 0.26f, 0.20f), see = 9f, name = "stream" };
    static readonly Look Canal = new Look { tint = new Color(0.17f, 0.22f, 0.13f), see = 7f, name = "canal" };
    static readonly Look Hole = new Look { tint = new Color(0.20f, 0.19f, 0.11f), see = 4f, name = "shell hole" };

    static Underwater _i;
    public static string WaterName => _i != null ? _i._look.name : "-";
    public static float Light01 => _i != null ? _i._light : 0f;

    Camera _cam;
    float _depth, _light = 1f;
    Look _look = Sea;

    // what we change and give back
    bool _saved; Camera _savedCam;
    bool _fog; FogMode _fogMode; Color _fogColor; float _fogStart, _fogEnd, _fogDensity;
    Color _setFog; FogMode _setMode;
    CameraClearFlags _clear; Color _bg; float _far;

    Volume _vol;
    LensDistortion _ld;

    Canvas _canvas; CanvasGroup _group;
    RawImage _glow, _shafts;
    Texture2D _glowTex;
    Color32[] _glowPx;
    const int GlowRows = 64;
    sealed class Bubble { public RectTransform rt; public Image img; public float life, age, speed, wob, size, x; }
    readonly List<Bubble> _bubbles = new List<Bubble>();
    float _nextBubble;

    GameAudio.Loop _loop;
    static AudioClip _loopClip, _burstClip;

    void Awake() { _i = this; }

    void LateUpdate()
    {
        _cam = Camera.main;
        bool under = false;
        if (_cam != null && _cam.isActiveAndEnabled && WaterBody.SurfaceAt(_cam.transform.position, out float level))
        {
            float d = level - _cam.transform.position.y;
            under = d > (Active ? -0.03f : 0.05f);          // a little hysteresis at the surface
            if (under) _depth = Mathf.Max(0f, d);
        }
        if (under != Active)
        {
            Active = under;
            if (under) _look = PickWater(_cam.transform.position);
            Splash(under);
        }
        float dt = Time.unscaledDeltaTime;
        _k = Mathf.MoveTowards(_k, Active ? 1f : 0f, dt * (Active ? 7f : 4f));
        GameAudio.Underwater = _k;

        if (_k > 0.001f) Apply(); else Restore();
        UpdateBubbles(dt);
        UpdateSound();
    }

    void OnDisable() { Restore(); GameAudio.Underwater = 0f; Active = false; _k = 0f; if (_loop != null) _loop.Stop(); }

    // ------------------------------------------------------------------ which water
    static Look PickWater(Vector3 p)
    {
        // over ground below sea level at sea level: the sea (the port canal runs out into the harbour)
        var ter = Terrain.activeTerrain;
        bool seaBed = ter != null && ter.SampleHeight(p) + ter.transform.position.y < WaterBody.SeaLevel - 0.05f;
        foreach (var w in WaterBody.Bodies)
        {
            if (w == null || !w.Inside(p, 0f, out float s)) continue;
            if (seaBed && Mathf.Abs(s - WaterBody.SeaLevel) < 0.2f) return Sea;
            if (w.name.StartsWith("shellhole")) return Hole;
            if (w.kind == WaterBody.Kind.Canal) return w.running ? Stream : Canal;
            return Lake;
        }
        return Sea;
    }

    // how much daylight gets into the water: full at noon, a little at night
    static float DayLight()
    {
        var p = TimeOfDayApplier.Presets[Mathf.Clamp(TimeOfDayApplier.Current, 0, TimeOfDayApplier.Presets.Length - 1)];
        return Mathf.Lerp(1f, 0.5f, p.darkness) * Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(p.sunIntensity / 1.5f));
    }

    // ------------------------------------------------------------------ picture
    void Apply()
    {
        if (!_saved)
        {
            _saved = true; _savedCam = _cam;
            _fog = RenderSettings.fog; _fogMode = RenderSettings.fogMode; _fogColor = RenderSettings.fogColor;
            _fogStart = RenderSettings.fogStartDistance; _fogEnd = RenderSettings.fogEndDistance; _fogDensity = RenderSettings.fogDensity;
            _setFog = _fogColor; _setMode = _fogMode;
            if (_cam != null) { _clear = _cam.clearFlags; _bg = _cam.backgroundColor; _far = _cam.farClipPlane; }
        }
        else
        {
            // the sky / weather changed the fog while we were under: that is what comes back afterwards
            if (RenderSettings.fogColor != _setFog) _fogColor = RenderSettings.fogColor;
            if (RenderSettings.fogMode != _setMode) _fogMode = RenderSettings.fogMode;
            if (RenderSettings.fogEndDistance > _look.see * 1.5f) { _fogStart = RenderSettings.fogStartDistance; _fogEnd = RenderSettings.fogEndDistance; }
        }
        EnsureVolume(); EnsureOverlay();

        _light = DayLight();
        float deep = Mathf.Clamp01(_depth / 12f);
        Color water = _look.tint * _light * Mathf.Lerp(1f, 0.6f, deep);
        water.a = 1f;
        float k = _k, see = _look.see * Mathf.Lerp(1f, 0.75f, deep);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Color.Lerp(_fogColor, water, k);
        RenderSettings.fogStartDistance = Mathf.Lerp(_fogStart, 0.4f, k);
        RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Max(_fogEnd, see + 1f), see, k);
        _setFog = RenderSettings.fogColor; _setMode = RenderSettings.fogMode;
        if (_cam != null && _cam == _savedCam)
        {
            // no sky through the water: the water colour behind everything, and nothing drawn past the murk
            if (k > 0.5f) { _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = RenderSettings.fogColor; _cam.farClipPlane = Mathf.Max(see * 2.5f, 30f); }
            else if (_cam.clearFlags != _clear) { _cam.clearFlags = _clear; _cam.backgroundColor = _bg; _cam.farClipPlane = _far; }
        }

        if (_vol != null)
        {
            _vol.weight = k;
            float t = Time.time;
            _ld.intensity.Override(0.12f + Mathf.Sin(t * 1.7f) * 0.05f);
            _ld.xMultiplier.Override(0.85f + Mathf.Sin(t * 1.1f) * 0.15f);
            _ld.yMultiplier.Override(0.85f + Mathf.Cos(t * 1.3f) * 0.15f);
        }
        if (_group != null)
        {
            _group.alpha = k;
            UpdateOverlay(water, see);
        }
    }

    void Restore()
    {
        if (!_saved) return;
        _saved = false;
        RenderSettings.fog = _fog; RenderSettings.fogMode = _fogMode; RenderSettings.fogColor = _fogColor;
        RenderSettings.fogStartDistance = _fogStart; RenderSettings.fogEndDistance = _fogEnd; RenderSettings.fogDensity = _fogDensity;
        if (_savedCam != null) { _savedCam.clearFlags = _clear; _savedCam.backgroundColor = _bg; _savedCam.farClipPlane = _far; }
        _savedCam = null;
        if (_vol != null) _vol.weight = 0f;
        if (_group != null) _group.alpha = 0f;
    }

    void EnsureVolume()
    {
        if (_vol != null) return;
        var go = new GameObject("UnderwaterVolume");
        go.transform.SetParent(transform, false);
        // a layer the game camera's volumes are read from
        int layer = 0;
        var data = _cam != null ? _cam.GetUniversalAdditionalCameraData() : null;
        if (data != null && (data.volumeLayerMask.value & 1) == 0)
            for (int i = 0; i < 32; i++) if ((data.volumeLayerMask.value & (1 << i)) != 0) { layer = i; break; }
        go.layer = layer;
        _vol = go.AddComponent<Volume>();
        _vol.isGlobal = true; _vol.priority = 90f; _vol.weight = 0f;
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        p.name = "Underwater (runtime)";
        // the sky's own exposure stays: only colour, edges, blur and wobble change
        var ca = p.Add<ColorAdjustments>();
        ca.saturation.Override(-20f); ca.contrast.Override(-8f); ca.colorFilter.Override(new Color(0.72f, 0.95f, 0.97f));
        var vig = p.Add<Vignette>();
        vig.intensity.Override(0.3f); vig.smoothness.Override(0.75f); vig.color.Override(new Color(0f, 0.06f, 0.08f));
        var chr = p.Add<ChromaticAberration>();
        chr.intensity.Override(0.3f);
        _ld = p.Add<LensDistortion>();
        _ld.scale.Override(1.03f);
        var dof = p.Add<DepthOfField>();
        dof.mode.Override(DepthOfFieldMode.Gaussian);
        dof.gaussianStart.Override(2.5f); dof.gaussianEnd.Override(16f); dof.gaussianMaxRadius.Override(1f); dof.highQualitySampling.Override(false);
        _vol.sharedProfile = p;
    }

    // ------------------------------------------------------------------ overlay: the surface above, light shafts, bubbles
    void EnsureOverlay()
    {
        if (_canvas != null) return;
        var go = new GameObject("UnderwaterCanvas");
        go.transform.SetParent(transform, false);
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = -40;                                   // over the scope picture, under the HUD
        var sc = go.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920f, 1080f); sc.matchWidthOrHeight = 0.5f;
        _group = go.AddComponent<CanvasGroup>(); _group.alpha = 0f; _group.blocksRaycasts = false; _group.interactable = false;

        _glowTex = new Texture2D(1, GlowRows, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UnderwaterGlow" };
        _glowPx = new Color32[GlowRows];
        _glow = Full("Surface", go.transform);
        _glow.texture = _glowTex;

        _shafts = Full("Shafts", go.transform);
        _shafts.texture = ShaftTex();
        _shafts.rectTransform.localEulerAngles = new Vector3(0f, 0f, 7f);
    }

    static RawImage Full(string name, Transform parent)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = rt.gameObject.AddComponent<RawImage>();
        img.raycastTarget = false;
        return img;
    }

    // Each screen row: looking up, the surface at depth / sin(angle) through the murk; inside the ~49 degree window
    // the sky shows bright through it, outside it the surface mirrors the water. Looking down: the dark deep.
    // Shafts of light hang from the surface down to a little below the horizon.
    void UpdateOverlay(Color water, float see)
    {
        if (_cam == null) return;
        var tr = _cam.transform;
        float tanH = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float fs = 0.4f, fe = Mathf.Max(fs + 0.5f, see);
        Color sky = new Color(0.62f, 0.86f, 0.9f) * _light;
        float depth = Mathf.Max(0.05f, _depth), t = Time.time;
        for (int y = 0; y < GlowRows; y++)
        {
            float v = (y + 0.5f) / GlowRows * 2f - 1f;
            Vector3 d = (tr.forward + tr.up * (v * tanH)).normalized;
            Color c; float a;
            if (d.y > 0.01f)
            {
                float f = Mathf.Clamp01((fe - depth / d.y) / (fe - fs));
                float win = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.72f, d.y));
                c = Color.Lerp(water * 1.9f + sky * 0.12f, sky, win);
                a = f * Mathf.Lerp(0.3f, 0.7f, win) * (0.93f + 0.07f * Mathf.Sin(t * 2.3f + y * 0.7f));
            }
            else
            {
                c = water * 0.4f;
                a = Mathf.Clamp01(-d.y * 1.2f - 0.2f) * 0.18f;
            }
            _glowPx[y] = new Color(c.r, c.g, c.b, a);
        }
        _glowTex.SetPixels32(_glowPx);
        _glowTex.Apply(false);

        // shafts: from above the top of the screen to a bit under the horizon, drifting slowly
        float hz = (-tr.forward.y / Mathf.Max(0.05f, tr.up.y * tanH) + 1f) * 0.5f;   // horizon height, 0 bottom .. 1 top
        float top = 1.15f, bottom = Mathf.Clamp(hz - 0.3f, -0.2f, 1.1f);
        bool show = bottom < 0.95f && _light > 0.5f;            // daylight only
        _shafts.enabled = show;
        if (show)
        {
            var rt = _shafts.rectTransform;
            rt.anchorMin = new Vector2(-0.15f, bottom); rt.anchorMax = new Vector2(1.15f, top);
            _shafts.uvRect = new Rect(t * 0.012f + tr.eulerAngles.y / 360f * 2f, 0f, 1.6f, 1f);
            float fade = Mathf.Clamp01(1f - depth / 14f);
            _shafts.color = new Color(0.75f, 0.95f, 1f, 0.2f * _light * fade);
        }
    }

    // soft vertical beams of different widths and strengths, fading towards the bottom (wraps sideways)
    static Texture2D ShaftTex()
    {
        const int W = 256, H = 64;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, name = "UnderwaterShafts" };
        var rng = new System.Random(911);
        var beam = new float[W];
        for (int b = 0; b < 11; b++)
        {
            float c = (float)rng.NextDouble() * W, w = 3f + (float)rng.NextDouble() * 12f, s = 0.35f + (float)rng.NextDouble() * 0.65f;
            for (int x = 0; x < W; x++)
            {
                float dx = Mathf.Abs(x - c); dx = Mathf.Min(dx, W - dx);
                beam[x] += s * Mathf.Exp(-dx * dx / (2f * w * w));
            }
        }
        for (int y = 0; y < H; y++)
        {
            float v = y / (H - 1f);                                   // 0 bottom .. 1 top
            float fall = Mathf.SmoothStep(0f, 1f, v) * Mathf.Lerp(1f, 0.7f, v);
            for (int x = 0; x < W; x++) t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(beam[x]) * fall));
        }
        t.Apply();
        return t;
    }

    static Sprite _bubbleSprite;
    static Sprite BubbleSprite()
    {
        if (_bubbleSprite != null) return _bubbleSprite;
        const int S = 32;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Bubble" };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.14f);              // bright edge
                float fill = r < 0.82f ? 0.08f : 0f;                                         // nearly clear inside
                float hi = Mathf.Clamp01(1f - new Vector2(dx + 0.35f, dy - 0.38f).magnitude / 0.22f);   // highlight
                float a = Mathf.Clamp01(Mathf.Max(rim * 0.75f, Mathf.Max(fill, hi)));
                if (r > 0.98f) a = 0f;
                t.SetPixel(x, y, new Color(0.85f, 0.97f, 1f, a));
            }
        t.Apply();
        _bubbleSprite = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        return _bubbleSprite;
    }

    void SpawnBubble(bool burst)
    {
        if (_canvas == null) return;
        Bubble b = null;
        foreach (var x in _bubbles) if (!x.rt.gameObject.activeSelf) { b = x; break; }
        if (b == null)
        {
            if (_bubbles.Count >= 28) return;
            var rt = new GameObject("Bubble", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(_canvas.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = BubbleSprite(); img.raycastTarget = false;
            b = new Bubble { rt = rt, img = img };
            _bubbles.Add(b);
        }
        b.age = 0f;
        b.life = Random.Range(1.4f, 2.6f);
        b.speed = Random.Range(160f, 320f) * (burst ? 1.4f : 1f);
        b.size = Random.Range(burst ? 10f : 6f, burst ? 30f : 18f);
        b.wob = Random.Range(0f, 10f);
        b.x = burst ? Random.Range(-260f, 260f) : Random.Range(-120f, 120f);   // breath bubbles from about the mouth
        b.rt.sizeDelta = new Vector2(b.size, b.size);
        b.rt.anchoredPosition = new Vector2(b.x, burst ? Random.Range(40f, 380f) : Random.Range(120f, 260f));
        b.rt.gameObject.SetActive(true);
    }

    void UpdateBubbles(float dt)
    {
        if (Active && _canvas != null && Time.unscaledTime > _nextBubble)
        {
            // a breath every few seconds: a little stream of bubbles
            int n = Random.Range(2, 6);
            for (int i = 0; i < n; i++) SpawnBubble(false);
            _nextBubble = Time.unscaledTime + Random.Range(1.2f, 2.8f);
        }
        foreach (var b in _bubbles)
        {
            if (!b.rt.gameObject.activeSelf) continue;
            b.age += dt;
            if (b.age >= b.life || !Active && _k <= 0.01f) { b.rt.gameObject.SetActive(false); continue; }
            var p = b.rt.anchoredPosition;
            p.y += b.speed * dt * (1f + b.age * 0.4f);
            p.x = b.x + Mathf.Sin(b.wob + b.age * 7f) * (6f + b.size * 0.4f);
            b.rt.anchoredPosition = p;
            float a = Mathf.Clamp01(b.age / 0.15f) * Mathf.Clamp01((b.life - b.age) / 0.5f);
            b.img.color = new Color(1f, 1f, 1f, a * 0.85f);
        }
    }

    // ------------------------------------------------------------------ sound
    void Splash(bool goingIn)
    {
        var ec = EnvCatalog.I;
        var clip = ec != null ? EnvCatalog.Pick(ec.stepWater) : null;
        if (clip != null) GameAudio.Ui(clip, goingIn ? 0.85f : 0.6f, goingIn ? 0.72f : 0.95f);
        if (goingIn)
        {
            if (_burstClip == null) _burstClip = Synth.BubbleBurst();
            GameAudio.Ui(_burstClip, 0.55f, Random.Range(0.9f, 1.1f));
            EnsureOverlay();
            for (int i = 0; i < 12; i++) SpawnBubble(true);
            _nextBubble = Time.unscaledTime + 1.5f;
        }
    }

    void UpdateSound()
    {
        if (_k > 0.001f)
        {
            if (_loopClip == null) _loopClip = Synth.Rumble();
            if (_loop == null) _loop = new GameAudio.Loop(GameAudio.Bus.Ui, 0f, 0f);
            if (!_loop.Playing) _loop.Play(_loopClip, Random.Range(0f, _loopClip.length), 1f);
            _loop.Set(_cam != null ? _cam.transform.position : Vector3.zero, 0.6f * _k, 22000f);
        }
        else if (_loop != null && _loop.Playing) _loop.Stop();
    }

    // Made here (no recording in the project): a low, slowly swelling rumble with now and then a bubble, and a burst
    // of bubbles for going in.
    static class Synth
    {
        const int Rate = 22050;

        public static AudioClip Rumble()
        {
            const float Len = 6f, Fade = 0.4f;
            int n = (int)(Len * Rate), x = (int)(Fade * Rate);
            var raw = new float[n + x];
            var rng = new System.Random(7331);
            float b1 = 0f, b2 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                b1 = b1 * 0.985f + w * 0.015f;                 // brown-ish
                b2 = b2 * 0.9f + b1 * 0.1f;                    // a bit duller still
                float t = i / (float)Rate;
                float swell = 0.75f + 0.25f * Mathf.Sin(t * Mathf.PI * 2f / 3f) * Mathf.Sin(t * Mathf.PI * 2f / 6f + 1f);
                raw[i] = b2 * 9f * swell;
            }
            for (int k = 0; k < 9; k++) Blip(raw, rng, (int)(rng.NextDouble() * (n - Rate * 0.2f)), 0.12f + (float)rng.NextDouble() * 0.12f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < x) { float a = i / (float)x; data[i] = raw[i] * a + raw[n + i] * (1f - a); }
                else data[i] = raw[i];
            }
            Normalize(data, 0.55f);
            var c = AudioClip.Create("Underwater Rumble", n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        public static AudioClip BubbleBurst()
        {
            int n = (int)(0.8f * Rate);
            var data = new float[n];
            var rng = new System.Random(4242);
            for (int k = 0; k < 14; k++) Blip(data, rng, (int)(Mathf.Pow((float)rng.NextDouble(), 1.8f) * (n - Rate * 0.12f)), 0.25f + (float)rng.NextDouble() * 0.4f);
            Normalize(data, 0.7f);
            var c = AudioClip.Create("Underwater Bubbles", n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        // one bubble: a short sine whose pitch rises as it decays
        static void Blip(float[] buf, System.Random rng, int at, float amp)
        {
            float f0 = 260f + (float)rng.NextDouble() * 520f, rise = 1.5f + (float)rng.NextDouble() * 1.2f;
            float dur = 0.03f + (float)rng.NextDouble() * 0.06f;
            int len = (int)(dur * Rate * 2.5f);
            double ph = 0;
            for (int i = 0; i < len && at + i < buf.Length; i++)
            {
                float t = i / (float)Rate;
                float f = f0 * Mathf.Lerp(1f, rise, Mathf.Clamp01(t / dur));
                ph += 2.0 * Mathf.PI * f / Rate;
                float env = Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t / (dur * 0.45f));
                buf[at + i] += (float)System.Math.Sin(ph) * env * amp;
            }
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 1e-6f;
            foreach (float v in d) m = Mathf.Max(m, Mathf.Abs(v));
            float g = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
        }
    }
}
