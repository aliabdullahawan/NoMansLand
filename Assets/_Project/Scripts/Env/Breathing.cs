using UnityEngine;

// Our own soldier's breathing (only the local player hears it, close and 2D): after a couple of seconds of sprinting
// the hard breathing comes in and grows; stop after a long run and you catch your breath (a few heavy breaths) while
// the run breathing fades. "Out of breath" builds up while sprinting and wears off at walking pace / standing still.
// Nothing under water (Underwater has its own sound) and nothing while dead.
public static class Breathing
{
    const float Max = 12f;          // seconds of sprinting it remembers
    const float Recover = 0.7f;     // how fast that wears off when not sprinting (per second)

    static GameAudio.Loop _loop;
    static float _run, _vol, _lastRecover = -99f;
    static bool _wasSprinting;

    /// <summary>For tests: how out of breath (seconds of sprint remembered), the run-breathing loudness, catch-breaths played.</summary>
    public static float Run => _run;
    public static float Level => _vol;
    public static int Recovers { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        _loop = null; _run = 0f; _vol = 0f; _lastRecover = -99f; _wasSprinting = false; Recovers = 0;
    }

    public static void Tick(bool sprinting, bool dead, float dt)
    {
        var cat = EnvCatalog.I;
        bool mute = dead || Underwater.Active || cat == null;
        _run = Mathf.Clamp(_run + (sprinting && !mute ? dt : -Recover * dt), 0f, Max);
        if (dead) _run = 0f;

        // stopping after a long run: catch the breath
        if (_wasSprinting && !sprinting && !mute && _run > 3f && Time.time - _lastRecover > 6f)
        {
            var clip = EnvCatalog.Pick(cat.breathRecover);
            if (clip != null)
            {
                CombatFX.Play2D(clip, Mathf.Lerp(0.2f, 0.34f, Mathf.InverseLerp(3f, Max, _run)), Random.Range(0.96f, 1.04f));
                _lastRecover = Time.time;
                Recovers++;
            }
        }
        _wasSprinting = sprinting && !mute;

        float target = mute ? 0f : sprinting ? 0.3f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 5f, _run)) : 0f;
        _vol = Mathf.MoveTowards(_vol, target, dt * (target > _vol ? 0.25f : mute ? 3f : 0.3f));

        if (_vol > 0.002f && cat != null && cat.breathRun != null && cat.breathRun.Length > 0)
        {
            if (_loop == null) _loop = new GameAudio.Loop(GameAudio.Bus.Sfx, 0f, 0f);
            if (!_loop.Playing)
            {
                var clip = EnvCatalog.Pick(cat.breathRun);
                if (clip != null) _loop.Play(clip, Random.Range(0f, clip.length * 0.8f), Random.Range(0.97f, 1.03f));
            }
            var ear = CombatFX.Listener;
            _loop.Set(ear != null ? ear.position : Vector3.zero, _vol, 22000f);
        }
        else if (_loop != null && _loop.Playing) _loop.Stop();
    }
}
