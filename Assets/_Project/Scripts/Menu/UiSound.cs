using UnityEngine;

// Menu sounds made in code (no files): a dry tick when the focus moves, a short mechanical click to confirm, a softer
// low click for back. Played through the Interface volume.
public static class UiSound
{
    static AudioSource _src;
    static AudioClip _move, _click, _back;
    static float _lastMove;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _src = null; _move = _click = _back = null; _lastMove = -1f; }

    static void Ensure()
    {
        if (_src != null) return;
        var go = new GameObject("UiSound");
        Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _src = go.AddComponent<AudioSource>();
        _src.playOnAwake = false; _src.spatialBlend = 0f; _src.priority = 0; _src.bypassReverbZones = true; _src.ignoreListenerPause = true;
        _move = Make("ui_move", 0.022f, 3400f, 0.9f, 0f, 0f, 0.20f, 11);
        _click = Make("ui_click", 0.06f, 2300f, 0.6f, 120f, 0.045f, 0.42f, 23);
        _back = Make("ui_back", 0.055f, 1500f, 0.5f, 95f, 0.04f, 0.34f, 37);
    }

    // band-limited noise tick (freq, q) plus an optional low thump (thumpHz, thumpTime), exponential decay
    static AudioClip Make(string name, float len, float freq, float bw, float thumpHz, float thumpTime, float gain, int seed)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(len * rate);
        var d = new float[n];
        var rnd = new System.Random(seed);
        // two-pole band-pass (state variable filter)
        float f = 2f * Mathf.Sin(Mathf.PI * freq / rate), q = bw, low = 0f, band = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
            low += f * band; float high = noise - low - q * band; band += f * high;
            float env = Mathf.Exp(-t / (len * 0.18f));
            float v = band * env * 1.6f;
            if (thumpHz > 0f) v += Mathf.Sin(2f * Mathf.PI * thumpHz * t) * Mathf.Exp(-t / (thumpTime * 0.35f)) * 0.55f;
            float attack = Mathf.Clamp01(i / (rate * 0.0012f));
            d[i] = Mathf.Clamp(v * attack * gain, -1f, 1f);
        }
        var c = AudioClip.Create(name, n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    static float Vol => SettingsApply.Current.ui;

    public static void Move()
    {
        if (Time.unscaledTime - _lastMove < 0.045f) return;
        _lastMove = Time.unscaledTime;
        Ensure();
        _src.pitch = Random.Range(0.97f, 1.03f);
        _src.PlayOneShot(_move, Vol);
    }

    public static void Click() { Ensure(); _src.pitch = 1f; _src.PlayOneShot(_click, Vol); }
    public static void Back() { Ensure(); _src.pitch = 1f; _src.PlayOneShot(_back, Vol); }
}
