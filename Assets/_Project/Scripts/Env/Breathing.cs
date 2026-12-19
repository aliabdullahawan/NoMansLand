using UnityEngine;

// Our own soldier's heavy breathing (only the local player hears it, close and 2D). Only when stamina is low: it comes
// in under 15% stamina, grows as stamina runs out, stays while you are out of breath and fades as stamina fills back
// past 15%; stopping a sprint that low plays a few catch-breaths. Stamina is only in Capture and Warfare, so TDM and DM
// have no heavy breathing. Nothing under water (Underwater has its own sound) and nothing while dead.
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

    /// <summary>Heavy breathing starts below this share of stamina.</summary>
    public const float LowStamina = 0.15f;

    public static void Tick(bool sprinting, bool dead, float dt, float stamina01 = 1f, bool exhausted = false)
    {
        // how short of breath: 0 at 15% stamina and above, 1 at none
        float low = Mathf.Clamp01((LowStamina - stamina01) / LowStamina);
        var cat = EnvCatalog.I;
        bool mute = dead || Underwater.Active || cat == null;
        _run = Mathf.Clamp(_run + (sprinting && !mute ? dt : -Recover * dt), 0f, Max);
        if (dead) _run = 0f;

        // stopping after a long run: catch the breath
        if (_wasSprinting && !sprinting && !mute && low > 0f && Time.time - _lastRecover > 6f)
        {
            var clip = EnvCatalog.Pick(cat.breathRecover);
            if (clip != null)
            {
                CombatFX.Play2D(clip, Mathf.Lerp(0.2f, 0.34f, low), Random.Range(0.96f, 1.04f));
                _lastRecover = Time.time;
                Recovers++;
            }
        }
        _wasSprinting = sprinting && !mute;

        float target = mute || low <= 0f ? 0f : 0.3f * Mathf.Lerp(0.4f, 1f, Mathf.SmoothStep(0f, 1f, low)) * (sprinting || exhausted ? 1f : 0.75f);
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
