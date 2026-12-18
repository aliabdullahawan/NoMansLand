using UnityEngine;
using UnityEngine.SceneManagement;

// Music in the boot screen, the menus and the lobby (Resources/Music, streamed). Fades out when a match loads.
// Settings > Audio: Menu Music volume and the track (Shuffle = all tracks in random order, or one track on repeat).
// The main menu shows "now playing" with previous / next.
public class MenuMusic : MonoBehaviour
{
    const float Fade = 2.5f;
    static MenuMusic _i;
    AudioSource _a, _b;            // two sources for a cross-fade between tracks
    AudioClip[] _tracks;
    int _cur = -1;
    float _gain;                   // 0..1 fade in/out of the whole music
    int[] _order; int _pos;

    public static string[] Names { get; private set; } = new string[0];
    public static string[] Artists { get; private set; } = new string[0];
    public static int Current => _i != null ? _i._cur : -1;
    public static bool Playing => _i != null && _i._cur >= 0 && _i._gain > 0.01f;
    /// <summary>Seconds into the track and its length (the "now playing" line).</summary>
    public static float Position => _i != null && _i._a != null && _i._a.clip != null ? _i._a.time : 0f;
    public static float Length => _i != null && _i._a != null && _i._a.clip != null ? _i._a.clip.length : 0f;

    /// <summary>Pick from the track list in the main menu or the waiting room: -1 = shuffle, else that track on repeat.
    /// Saved like the Settings > Audio choice.</summary>
    public static void Choose(int track)
    {
        GameSettings.Data.musicTrack = track;
        GameSettings.Save();
        if (track >= 0) PlayTrack(track);
        else Step(1);
    }
    /// <summary>Menus that want music (main menu, lobby) keep this true; a match loading sets it false.</summary>
    public static bool Wanted = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null) return;
        var go = new GameObject("MenuMusic");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<MenuMusic>();
    }

    void Awake()
    {
        _tracks = Resources.LoadAll<AudioClip>("Music");
        System.Array.Sort(_tracks, (x, y) => string.CompareOrdinal(x.name, y.name));
        Names = new string[_tracks.Length]; Artists = new string[_tracks.Length];
        for (int i = 0; i < _tracks.Length; i++)
        {
            // "03 War - The Mountain" -> title "War", artist "The Mountain"
            string n = _tracks[i].name;
            if (n.Length > 3 && char.IsDigit(n[0]) && char.IsDigit(n[1]) && n[2] == ' ') n = n.Substring(3);
            int dash = n.IndexOf(" - ", System.StringComparison.Ordinal);
            Names[i] = (dash > 0 ? n.Substring(0, dash) : n).ToUpperInvariant();
            Artists[i] = dash > 0 ? n.Substring(dash + 3) : "";
        }
        _a = Source(); _b = Source();
        Shuffle();
    }

    AudioSource Source()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false; s.loop = false; s.spatialBlend = 0f; s.priority = 0; s.volume = 0f;
        s.bypassReverbZones = true; s.ignoreListenerPause = true;
        return s;
    }

    void Shuffle()
    {
        _order = new int[_tracks.Length];
        for (int i = 0; i < _order.Length; i++) _order[i] = i;
        for (int i = _order.Length - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (_order[i], _order[j]) = (_order[j], _order[i]); }
        // the main theme first on the very first start
        int main = System.Array.FindIndex(_tracks, t => t.name.StartsWith("01"));
        if (_cur < 0 && main >= 0) { int k = System.Array.IndexOf(_order, main); (_order[0], _order[k]) = (_order[k], _order[0]); }
        _pos = 0;
    }

    static bool InMenuScene
    {
        get
        {
            string n = SceneManager.GetActiveScene().name;
            return n == "Boot" || n == "MainMenu";
        }
    }

    /// <summary>Skip to the previous (-1) or next (+1) track.</summary>
    public static void Step(int dir)
    {
        if (_i == null || _i._tracks.Length == 0) return;
        int n = _i._tracks.Length;
        _i.Begin(((_i._cur < 0 ? 0 : _i._cur) + dir + n) % n, 1.2f);
    }

    /// <summary>Play this track now (from the Settings track list).</summary>
    public static void PlayTrack(int index)
    {
        if (_i == null || _i._tracks.Length == 0) return;
        _i.Begin(Mathf.Clamp(index, 0, _i._tracks.Length - 1), 1.2f);
    }

    float _xfade = 1f, _xTime = 1f;
    void Begin(int index, float fadeTime)
    {
        if (_tracks.Length == 0) return;
        (_a, _b) = (_b, _a);                       // _a = the new track, _b fades out
        _a.clip = _tracks[index];
        _a.time = 0f;
        _a.volume = 0f;
        _a.Play();
        _cur = index;
        _xfade = 0f; _xTime = Mathf.Max(0.1f, fadeTime);
    }

    void Update()
    {
        if (_tracks == null || _tracks.Length == 0) return;
        var s = SettingsApply.Current;
        bool want = Wanted && InMenuScene && s.music > 0.001f;
        _gain = Mathf.MoveTowards(_gain, want ? 1f : 0f, Time.unscaledDeltaTime / (want ? 1.5f : 1.2f));

        if (want && _a.clip != null && !_a.isPlaying && _a.time > 0.05f) _a.UnPause();     // back from a match: carry on
        else if (want && (_cur < 0 || !_a.isPlaying))
        {
            int pick = s.musicTrack >= 0 && s.musicTrack < _tracks.Length ? s.musicTrack : NextShuffled();
            Begin(pick, 0.1f);
        }
        // the end of a track: cross-fade into the next one a little before it stops
        else if (want && _a.clip != null && _a.isPlaying && _a.clip.length - _a.time < Fade && _xfade >= 1f)
        {
            int pick = s.musicTrack >= 0 && s.musicTrack < _tracks.Length ? s.musicTrack : NextShuffled();
            Begin(pick, Fade);
        }

        _xfade = Mathf.MoveTowards(_xfade, 1f, Time.unscaledDeltaTime / _xTime);
        float v = s.music * _gain;
        _a.volume = v * _xfade;
        _b.volume = v * (1f - _xfade);
        if (_xfade >= 1f && _b.isPlaying) _b.Stop();
        if (_gain <= 0f && _a.isPlaying && !want) { _a.Pause(); _b.Stop(); }
    }

    int NextShuffled()
    {
        if (_order == null || _pos >= _order.Length) Shuffle();
        int k = _order[_pos++];
        if (k == _cur && _order.Length > 1) { if (_pos >= _order.Length) Shuffle(); k = _order[_pos++]; }
        return k;
    }
}
