using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

// The game's sound output: FMOD (core engine of FMOD for Unity) when it starts, Unity audio otherwise.
// No FMOD Studio banks are needed: the clips are the project's AudioClips, copied once into FMOD sounds
// (short clips at first use, long ambience beds a little every frame so nothing hitches).
//  * one-shots (CombatFX.PlayAt / Play2D): 3D panning from the listener (StudioListener on the ear), the loudness,
//    dullness and direction cues worked out by CombatFX.Hear, a band filter (multiband EQ), the sound's travel time
//    (sample-accurate delay) and a send to the room reverb;
//  * loops (Ambience beds and emitters): the same, kept running and moved every frame;
//  * the reverb follows where the listener is: open air outside, a small hard room indoors.
// Every clip that can't go through FMOD (not decompressed on load, still loading, FMOD missing) plays through Unity.
public static class GameAudio
{
    public static bool Enabled = true;          // false = always Unity audio
    public enum Bus { Sfx, Ambience, Ui }

    static bool _tried, _ok;
    static FMOD.System _sys;
    static FMOD.ChannelGroup _master, _sfx, _amb, _ui;
    static int _rate = 48000;
    static Runner _run;

    public static bool Fmod
    {
        get
        {
            if (!Enabled || !Application.isPlaying) return false;
            if (!_tried) Init();
            return _ok;
        }
    }

    // play mode can start without a domain reload: forget the last session's FMOD objects
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _tried = false; _ok = false; _run = null; _host = null;
        _sounds.Clear(); _loading.Clear(); _eqFree.Clear(); _eqUsed.Clear();
        _indoor = 0f; _indoorSet = -1f;
        _deafSfx.clearHandle(); _deafAmb.clearHandle(); _deafOn = false;
    }

    static void Init()
    {
        _tried = true;
        try
        {
            _sys = FMODUnity.RuntimeManager.CoreSystem;
            if (!_sys.hasHandle()) { Debug.LogWarning("[Audio] FMOD did not start: Unity audio is used."); return; }
            Check(_sys.getMasterChannelGroup(out _master), "master");
            Check(_sys.createChannelGroup("SFX", out _sfx), "sfx");
            Check(_sys.createChannelGroup("Ambience", out _amb), "ambience");
            Check(_sys.createChannelGroup("UI", out _ui), "ui");
            _master.addGroup(_sfx); _master.addGroup(_amb); _master.addGroup(_ui);
            _deafVol = 1f; _night.clearHandle();
            _sys.getSoftwareFormat(out _rate, out _, out _);
            if (_rate <= 0) _rate = 48000;
            var props = Outdoor;
            _sys.setReverbProperties(0, ref props);
            var go = new GameObject("GameAudio");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _run = go.AddComponent<Runner>();
            _ok = true;
            ApplyBusVolumes();
            _run.EnsureListener();
            Debug.Log("[Audio] FMOD " + Version() + " running at " + _rate + " Hz");
        }
        catch (Exception e)
        {
            _ok = false;
            Debug.LogWarning("[Audio] FMOD unavailable, Unity audio is used: " + e.Message);
        }
    }

    static string Version()
    {
        _sys.getVersion(out uint v);
        return string.Format("{0:x}.{1:x2}.{2:x2}", v >> 16, (v >> 8) & 0xff, v & 0xff);
    }

    static bool Check(FMOD.RESULT r, string what)
    {
        if (r == FMOD.RESULT.OK) return true;
        throw new Exception(what + ": " + r);
    }

    static FMOD.ChannelGroup Group(Bus b) => b == Bus.Ambience ? _amb : b == Bus.Ui ? _ui : _sfx;

    // ------------------------------------------------------------------ player volume settings (Settings > Audio)
    static float _vSfx = 1f, _vAmb = 1f, _vUi = 1f, _deafVol = 1f;
    static FMOD.DSP _night;

    /// <summary>Volumes of the three groups: combat and world sounds, ambience, interface (0..1).</summary>
    public static void SetBusVolumes(float sfx, float ambience, float ui)
    {
        _vSfx = Mathf.Clamp01(sfx); _vAmb = Mathf.Clamp01(ambience); _vUi = Mathf.Clamp01(ui);
        if (Fmod) ApplyBusVolumes();
    }
    public static float SfxVolume => _vSfx;
    public static float UiVolume => _vUi;

    static void ApplyBusVolumes()
    {
        _sfx.setVolume(_deafVol * _vSfx); _amb.setVolume(_deafVol * _vAmb); _ui.setVolume(_vUi);
    }

    /// <summary>Night mode: a compressor on everything, so shots and blasts are not much louder than footsteps.</summary>
    public static void NightMode(bool on)
    {
        if (!Fmod) return;
        if (!_night.hasHandle())
        {
            if (!on) return;
            if (_sys.createDSPByType(FMOD.DSP_TYPE.COMPRESSOR, out _night) != FMOD.RESULT.OK) return;
            _night.setParameterFloat((int)FMOD.DSP_COMPRESSOR.THRESHOLD, -24f);
            _night.setParameterFloat((int)FMOD.DSP_COMPRESSOR.RATIO, 5f);
            _night.setParameterFloat((int)FMOD.DSP_COMPRESSOR.ATTACK, 5f);
            _night.setParameterFloat((int)FMOD.DSP_COMPRESSOR.RELEASE, 180f);
            _night.setParameterFloat((int)FMOD.DSP_COMPRESSOR.GAINMAKEUP, 9f);
            _master.addDSP(FMOD.CHANNELCONTROL_DSP_INDEX.TAIL, _night);
        }
        _night.setBypass(!on);
    }

    /// <summary>Sound output devices FMOD can play to (index 0 is the system default when it comes first).</summary>
    public static string[] OutputDevices()
    {
        if (!Fmod) return new[] { "System Default" };
        _sys.getNumDrivers(out int n);
        var list = new string[Mathf.Max(1, n)];
        list[0] = "System Default";
        for (int i = 0; i < n; i++)
        {
            _sys.getDriverInfo(i, out string name, 256, out _, out _, out _, out _);
            list[i] = i == 0 ? "System Default (" + name + ")" : name;
        }
        return list;
    }

    public static void SetOutputDevice(int index)
    {
        if (!Fmod) return;
        _sys.getNumDrivers(out int n);
        _sys.getDriver(out int cur);
        index = Mathf.Clamp(index, 0, Mathf.Max(0, n - 1));
        if (index != cur) _sys.setDriver(index);
    }

    public static float MasterVolume
    {
        set { if (Fmod) _master.setVolume(Mathf.Clamp01(value)); AudioListener.volume = Mathf.Clamp01(value); }
    }

    // ------------------------------------------------------------------ clips -> FMOD sounds
    class Entry
    {
        public FMOD.Sound sound;
        public bool ready, failed, loop;
        public int done, total, channels;     // sample frames copied / total (long clips copy a chunk per frame)
    }
    static readonly Dictionary<AudioClip, Entry> _sounds = new Dictionary<AudioClip, Entry>();
    static readonly List<(AudioClip clip, Entry e)> _loading = new List<(AudioClip, Entry)>();
    const int ChunkFrames = 96000;           // per frame for long clips (about 2 s of audio)
    const int LongClip = 48000 * 12;         // longer than ~12 s: copied in chunks

    // Get the FMOD sound for a clip (null while it is being prepared or when it can't be used).
    static Entry SoundFor(AudioClip clip, bool loop)
    {
        if (clip == null) return null;
        if (_sounds.TryGetValue(clip, out var e))
        {
            if (e.failed) return null;
            if (e.ready && loop && !e.loop) { e.sound.setMode(FMOD.MODE.LOOP_NORMAL); e.loop = true; }
            return e;
        }
        e = new Entry();
        _sounds[clip] = e;
        if (clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.channels <= 0 || clip.samples <= 0) { e.failed = true; return null; }
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        if (clip.loadState == AudioDataLoadState.Failed) { e.failed = true; return null; }
        e.channels = clip.channels; e.total = clip.samples; e.loop = loop;
        var ex = new FMOD.CREATESOUNDEXINFO();
        ex.cbsize = Marshal.SizeOf(typeof(FMOD.CREATESOUNDEXINFO));
        ex.length = (uint)(e.total * e.channels * 2);
        ex.numchannels = e.channels;
        ex.defaultfrequency = clip.frequency;
        ex.format = FMOD.SOUND_FORMAT.PCM16;
        var mode = FMOD.MODE.OPENUSER | FMOD.MODE.CREATESAMPLE | FMOD.MODE._3D | (loop ? FMOD.MODE.LOOP_NORMAL : FMOD.MODE.LOOP_OFF);
        var r = _sys.createSound((string)null, mode, ref ex, out e.sound);
        if (r != FMOD.RESULT.OK) { e.failed = true; Debug.LogWarning("[Audio] FMOD could not take " + clip.name + ": " + r); return null; }
        _loading.Add((clip, e));
        if (e.total <= LongClip) Fill(clip, e, e.total);        // short: right now
        return e.ready ? e : null;
    }

    // copy up to `frames` sample frames of the clip into the FMOD sound
    static float[] _buf = new float[0];
    static short[] _pcm = new short[0];
    static void Fill(AudioClip clip, Entry e, int frames)
    {
        if (clip == null) { e.failed = true; return; }
        if (clip.loadState != AudioDataLoadState.Loaded) return;             // still decoding
        frames = Mathf.Min(frames, e.total - e.done);
        int n = frames * e.channels;
        if (_buf.Length < n) { _buf = new float[n]; _pcm = new short[n]; }
        float[] buf = _buf.Length == n ? _buf : new float[n];
        if (!clip.GetData(buf, e.done)) { e.failed = true; return; }
        for (int i = 0; i < n; i++)
        {
            float s = buf[i] * 32767f;
            _pcm[i] = (short)(s > 32767f ? 32767f : s < -32768f ? -32768f : s);
        }
        uint off = (uint)(e.done * e.channels * 2), len = (uint)(n * 2);
        if (e.sound.@lock(off, len, out IntPtr p1, out IntPtr p2, out uint l1, out uint l2) != FMOD.RESULT.OK) { e.failed = true; return; }
        Marshal.Copy(_pcm, 0, p1, (int)(l1 / 2));
        if (p2 != IntPtr.Zero && l2 > 0) Marshal.Copy(_pcm, (int)(l1 / 2), p2, (int)(l2 / 2));
        e.sound.unlock(p1, p2, l1, l2);
        e.done += frames;
        if (e.done >= e.total)
        {
            e.ready = true;
            // the long beds can leave Unity's memory now (FMOD keeps its own copy)
            if (e.total > LongClip && !clip.preloadAudioData) clip.UnloadAudioData();
        }
    }

    /// <summary>Start preparing clips (match start), so the first shot of each does not hitch.</summary>
    public static void Prepare(IEnumerable<AudioClip> clips)
    {
        if (!Fmod || clips == null) return;
        foreach (var c in clips) if (c != null) SoundFor(c, false);
    }

    public static bool IsReady(AudioClip clip)
    {
        if (!Fmod || clip == null) return false;
        var e = SoundFor(clip, false);
        return e != null && e.ready;
    }

    // ------------------------------------------------------------------ filters
    static readonly Stack<FMOD.DSP> _eqFree = new Stack<FMOD.DSP>();
    static readonly List<(FMOD.Channel ch, FMOD.DSP eq)> _eqUsed = new List<(FMOD.Channel, FMOD.DSP)>();

    static FMOD.DSP NewEq()
    {
        if (_eqFree.Count > 0) return _eqFree.Pop();
        _sys.createDSPByType(FMOD.DSP_TYPE.MULTIBAND_EQ, out var dsp);
        dsp.setParameterInt((int)FMOD.DSP_MULTIBAND_EQ.A_FILTER, (int)FMOD.DSP_MULTIBAND_EQ_FILTER_TYPE.LOWPASS_12DB);
        dsp.setParameterInt((int)FMOD.DSP_MULTIBAND_EQ.B_FILTER, (int)FMOD.DSP_MULTIBAND_EQ_FILTER_TYPE.HIGHPASS_12DB);
        return dsp;
    }

    static void SetEq(FMOD.DSP dsp, float lowpass, float highpass)
    {
        dsp.setParameterFloat((int)FMOD.DSP_MULTIBAND_EQ.A_FREQUENCY, Mathf.Clamp(lowpass, 40f, 22000f));
        dsp.setParameterFloat((int)FMOD.DSP_MULTIBAND_EQ.B_FREQUENCY, Mathf.Clamp(highpass, 10f, 8000f));
    }

    static void ReleaseFinished()
    {
        for (int i = _eqUsed.Count - 1; i >= 0; i--)
        {
            var (ch, eq) = _eqUsed[i];
            bool playing = false;
            if (ch.hasHandle() && ch.isPlaying(out playing) == FMOD.RESULT.OK && playing) continue;
            eq.disconnectAll(true, true);
            _eqFree.Push(eq);
            _eqUsed.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ reverb (where the listener is)
    static readonly FMOD.REVERB_PROPERTIES Outdoor = new FMOD.REVERB_PROPERTIES(1600f, 60f, 40f, 5000f, 45f, 60f, 100f, 250f, 0f, 3200f, 70f, -21f);
    static readonly FMOD.REVERB_PROPERTIES Indoor = new FMOD.REVERB_PROPERTIES(850f, 8f, 10f, 5000f, 70f, 100f, 100f, 250f, 0f, 7000f, 80f, -9f);
    static float _indoor, _indoorSet = -1f;

    static void UpdateReverb(float indoorTarget, float dt)
    {
        _indoor = Mathf.MoveTowards(_indoor, indoorTarget, dt * 2.5f);
        if (Mathf.Abs(_indoor - _indoorSet) < 0.04f) return;
        _indoorSet = _indoor;
        float t = _indoor;
        var p = new FMOD.REVERB_PROPERTIES(
            Mathf.Lerp(Outdoor.DecayTime, Indoor.DecayTime, t), Mathf.Lerp(Outdoor.EarlyDelay, Indoor.EarlyDelay, t),
            Mathf.Lerp(Outdoor.LateDelay, Indoor.LateDelay, t), 5000f, Mathf.Lerp(Outdoor.HFDecayRatio, Indoor.HFDecayRatio, t),
            Mathf.Lerp(Outdoor.Diffusion, Indoor.Diffusion, t), 100f, 250f, 0f, Mathf.Lerp(Outdoor.HighCut, Indoor.HighCut, t),
            Mathf.Lerp(Outdoor.EarlyLateMix, Indoor.EarlyLateMix, t), Mathf.Lerp(Outdoor.WetLevel, Indoor.WetLevel, t));
        _sys.setReverbProperties(0, ref p);
    }

    // ------------------------------------------------------------------ stunned / flashed: the world goes dull and quiet
    static FMOD.DSP _deafSfx, _deafAmb;
    static bool _deafOn;

    /// <summary>0..1: the listener's head under water (Underwater): sounds go dull and a bit quieter.</summary>
    public static float Underwater;

    static void UpdateDeaf(float deaf)
    {
        float under = Mathf.Clamp01(Underwater);
        if (deaf <= 0.001f && under <= 0.001f && !_deafOn) return;
        if (!_deafSfx.hasHandle())
        {
            _deafSfx = NewEq(); _deafAmb = NewEq();
            _sfx.addDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, _deafSfx);
            _amb.addDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, _deafAmb);
        }
        _deafOn = deaf > 0.001f || under > 0.001f;
        float cut = Mathf.Min(Mathf.Lerp(22000f, 450f, Mathf.Pow(deaf, 0.6f)), Mathf.Lerp(22000f, 560f, Mathf.Pow(under, 0.5f)));
        foreach (var d in new[] { _deafSfx, _deafAmb })
        {
            d.setBypass(!_deafOn);
            SetEq(d, cut, 10f);
        }
        _deafVol = Mathf.Lerp(1f, 0.3f, deaf) * Mathf.Lerp(1f, 0.7f, under);
        ApplyBusVolumes();
    }

    /// <summary>2D sound that is never muffled (the ringing in the ears).</summary>
    public static bool Ui(AudioClip clip, float volume, float pitch = 1f) =>
        OneShot(clip, Vector3.zero, volume, pitch, 22000f, 10f, 0f, 0f, 0f, 0f, Bus.Ui, 0);

    // ------------------------------------------------------------------ one-shots
    /// <summary>Plays through FMOD. False = not possible for this clip right now (the caller plays it through Unity).</summary>
    public static bool OneShot(AudioClip clip, Vector3 pos, float volume, float pitch, float lowpass, float highpass,
                               float spatial, float delay, float reverb, float spread = 30f, Bus bus = Bus.Sfx, int priority = 128)
    {
        if (!Fmod || clip == null) return false;
        var e = SoundFor(clip, false);
        if (e == null || !e.ready) return false;
        if (_sys.playSound(e.sound, Group(bus), true, out var ch) != FMOD.RESULT.OK) return false;
        ch.setMode(FMOD.MODE.LOOP_OFF | (spatial > 0.001f ? FMOD.MODE._3D | FMOD.MODE._3D_WORLDRELATIVE : FMOD.MODE._2D));
        if (spatial > 0.001f)
        {
            var p = FMODUnity.RuntimeUtils.ToFMODVector(pos);
            var v = new FMOD.VECTOR();
            ch.set3DAttributes(ref p, ref v);
            ch.set3DMinMaxDistance(100000f, 100001f);     // loudness is worked out by the caller: pan only
            ch.set3DLevel(Mathf.Clamp01(spatial));
            ch.set3DSpread(spread);
            ch.set3DDopplerLevel(0f);
        }
        ch.setVolume(Mathf.Clamp(volume, 0f, 1.5f));
        ch.setPitch(Mathf.Clamp(pitch, 0.25f, 3f));
        ch.setPriority(priority);
        ch.setReverbProperties(0, Mathf.Clamp01(reverb));
        if (lowpass < 21000f || highpass > 20f)
        {
            var eq = NewEq();
            SetEq(eq, lowpass, highpass);
            ch.addDSP(0, eq);
            _eqUsed.Add((ch, eq));
        }
        if (delay > 0.004f && ch.getDSPClock(out _, out ulong parent) == FMOD.RESULT.OK)
            ch.setDelay(parent + (ulong)(delay * _rate), 0, false);
        ch.setPaused(false);
        return true;
    }

    // ------------------------------------------------------------------ loops (ambience)
    public sealed class Loop
    {
        readonly Bus _bus;
        readonly float _spatial, _spread;
        // unity
        AudioSource _src; AudioLowPassFilter _lp;
        // fmod
        FMOD.Channel _ch; FMOD.DSP _eq; bool _eqOn;
        AudioClip _clip, _pending;
        float _pendingStart, _pendingPitch = 1f;
        bool _paused;
        Vector3 _pos; float _vol, _cut = 22000f;

        public Loop(Bus bus, float spatial, float spread) { _bus = bus; _spatial = spatial; _spread = spread; }

        public AudioClip Clip => _pending != null ? _pending : _clip;
        public bool Playing => _clip != null || _pending != null;

        /// <summary>Start a looping clip at startSeconds (FMOD: as soon as it is prepared).</summary>
        public void Play(AudioClip clip, float startSeconds, float pitch)
        {
            Stop();
            if (clip == null) return;
            _pending = clip; _pendingStart = startSeconds; _pendingPitch = pitch;
            Tick();
        }

        public void Stop()
        {
            if (_ch.hasHandle()) { _ch.stop(); _ch.clearHandle(); }
            if (_src != null) _src.Stop();
            _clip = null; _pending = null;
        }

        public void Set(Vector3 pos, float volume, float lowpass)
        {
            _pos = pos; _vol = volume; _cut = lowpass;
            Tick();
        }

        void Tick()
        {
            if (_pending != null)
            {
                if (Fmod)
                {
                    var e = SoundFor(_pending, true);
                    if (e == null && _sounds.TryGetValue(_pending, out var f) && f.failed) StartUnity();
                    else if (e != null && e.ready) StartFmod(e);
                }
                else StartUnity();
            }
            bool silent = _vol <= 0.0005f;
            if (_ch.hasHandle())
            {
                if (_spatial > 0.001f)
                {
                    var p = FMODUnity.RuntimeUtils.ToFMODVector(_pos);
                    var v = new FMOD.VECTOR();
                    _ch.set3DAttributes(ref p, ref v);
                }
                _ch.setVolume(Mathf.Clamp(_vol, 0f, 1.5f));
                if (_cut < 21000f)
                {
                    if (!_eq.hasHandle()) _eq = NewEq();
                    SetEq(_eq, _cut, 10f);
                    if (!_eqOn) { _ch.addDSP(0, _eq); _eqOn = true; }
                }
                if (silent != _paused) { _ch.setPaused(silent); _paused = silent; }
            }
            else if (_src != null && _clip != null)
            {
                _src.transform.position = _pos;
                _src.volume = Mathf.Clamp01(_vol);
                _lp.cutoffFrequency = Mathf.Clamp(_cut, 300f, 22000f);
                if (silent) { if (_src.isPlaying) _src.Pause(); }
                else if (!_src.isPlaying) _src.UnPause();
            }
        }

        void StartFmod(Entry e)
        {
            var clip = _pending; _pending = null;
            if (_sys.playSound(e.sound, Group(_bus), true, out _ch) != FMOD.RESULT.OK) { _ch.clearHandle(); return; }
            _clip = clip;
            _ch.setMode(FMOD.MODE.LOOP_NORMAL | (_spatial > 0.001f ? FMOD.MODE._3D | FMOD.MODE._3D_WORLDRELATIVE : FMOD.MODE._2D));
            _ch.setLoopCount(-1);
            if (_spatial > 0.001f)
            {
                _ch.set3DMinMaxDistance(100000f, 100001f);
                _ch.set3DLevel(Mathf.Clamp01(_spatial));
                _ch.set3DSpread(_spread);
                _ch.set3DDopplerLevel(0f);
            }
            _ch.setPitch(_pendingPitch);
            _ch.setReverbProperties(0, _bus == Bus.Ambience ? 0f : 0.5f);
            _ch.setPosition((uint)Mathf.Clamp(_pendingStart * 1000f, 0f, Mathf.Max(0f, clip.length * 1000f - 50f)), FMOD.TIMEUNIT.MS);
            _ch.setPriority(64);
            _eqOn = false;
            _paused = true;              // Tick un-pauses it when it is audible
        }

        void StartUnity()
        {
            var clip = _pending; _pending = null;
            if (_src == null)
            {
                var host = _run != null ? _run.gameObject : EnsureHost();
                var g = new GameObject("Loop");
                g.transform.SetParent(host.transform, false);
                _src = g.AddComponent<AudioSource>();
                _lp = g.AddComponent<AudioLowPassFilter>();
                _src.playOnAwake = false; _src.loop = true; _src.dopplerLevel = 0f; _src.priority = 64;
                _src.spatialBlend = _spatial; _src.spread = _spread;
                _src.rolloffMode = AudioRolloffMode.Custom;
                _src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 1f)));
                _src.minDistance = 1f; _src.maxDistance = 5000f;
            }
            _clip = clip;
            _src.clip = clip;
            _src.pitch = _pendingPitch;
            _src.volume = 0f;
            _src.time = Mathf.Clamp(_pendingStart, 0f, Mathf.Max(0f, clip.length - 0.1f));
            _src.Play();
        }
    }

    static GameObject _host;
    static GameObject EnsureHost()
    {
        if (_host == null) { _host = new GameObject("GameAudioUnity"); UnityEngine.Object.DontDestroyOnLoad(_host); }
        return _host;
    }

    // ------------------------------------------------------------------ per frame
    sealed class Runner : MonoBehaviour
    {
        FMODUnity.StudioListener _listener;

        // FMOD hears from the same place as the game (the AudioListener / camera); until there is one, from here
        public void EnsureListener()
        {
            var ear = CombatFX.Listener;
            Transform want = ear != null ? ear : transform;
            if (_listener != null && _listener.transform == want) return;
            if (_listener != null) Destroy(_listener);
            _listener = want.GetComponent<FMODUnity.StudioListener>();
            if (_listener == null) _listener = want.gameObject.AddComponent<FMODUnity.StudioListener>();
        }

        void LateUpdate()
        {
            if (!_ok) return;
            EnsureListener();
            var ear = CombatFX.Listener;
            // long clips: a chunk per frame
            for (int i = _loading.Count - 1; i >= 0; i--)
            {
                var (clip, e) = _loading[i];
                if (e.failed || e.ready || clip == null) { if (clip == null) e.failed = true; _loading.RemoveAt(i); continue; }
                Fill(clip, e, e.total <= LongClip ? e.total : ChunkFrames);
            }
            ReleaseFinished();
            UpdateDeaf(GrenadeFX.Deaf01);
            UpdateReverb(ear != null && CombatFX.IsIndoors(ear.position) ? 1f : 0f, Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            foreach (var kv in _sounds) if (kv.Value.sound.hasHandle()) kv.Value.sound.release();
            _sounds.Clear(); _loading.Clear();
        }
    }
}
