using UnityEngine;
using Mirror;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class PlayerLook : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] Transform _pivot;
    [SerializeField] Camera _camera;
    [SerializeField] GameObject _body;

    [Header("Sensitivity")]
    [SerializeField] float _sensitivity = 0.12f;
    [SerializeField] float _minPitch = -85f;
    [SerializeField] float _maxPitch = 85f;

    float _pitch;
    WeaponController _wc;

    // Aim pitch in degrees, + = up. Owner: live value; everyone else: synced, so the soldier's gun and head follow.
    [SyncVar] float _netPitch;
    float _sentPitch, _nextPitchSend;
    public float AimPitch => isLocalPlayer ? -_pitch : _netPitch;

    [Command(channel = Channels.Unreliable)]
    void CmdPitch(float p) { _netPitch = Mathf.Clamp(p, -90f, 90f); }
    public float Sensitivity { get => _sensitivity; set => _sensitivity = value; }

    void Awake()
    {
    }

    void OnEnable()
    {
        // Nothing here — cursor and camera are set up in OnStartLocalPlayer only.
    }

    void OnDisable()
    {
        if (!isLocalPlayer) return;
        LockCursor(false);
    }

    void Update()
    {
        if (!isLocalPlayer) return;

        // Esc / Start opens the pause menu (PauseMenu), which frees the cursor; closing it captures it again.
        if (GetComponent<Health>() != null && GetComponent<Health>().IsDead) return;
        if (!GameInput.Captured) return;
        // a phone: a mouse plugged in takes over (cursor locked); a touch on the screen gives the fingers back
        if (TouchInput.On && !TouchInput.Simulate)
        {
            bool want = !TouchInput.Active;
            if ((Cursor.lockState == CursorLockMode.Locked) != want) { Cursor.lockState = want ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !want; }
        }

        if (_wc == null) _wc = GetComponent<WeaponController>();
        Vector2 mouseDelta = !GameInput.Live ? Vector2.zero
                           : GameInput.LookCounts * _sensitivity * (_wc != null ? _wc.LookScale : 1f) * GrenadeFX.LookScale;
        float dt = Time.deltaTime;

        // 1) Aim climb: each kick is applied ONCE in total, spread over ~50 ms (frame-rate independent).
        //    (Old code re-applied the kick every frame while it faded: 2-10x too strong, worse at high FPS.)
        float a = 1f - Mathf.Exp(-_climbSpeed * dt);
        Vector2 step = _pendingKick * a;
        _pendingKick -= step;
        _climb += step;

        // 2) Recovery: after you stop firing, the view settles back by RecoverFraction of the climb.
        //    Pulling the mouse down yourself counts as recovery, so it never over-corrects.
        if (mouseDelta.y < 0f && _climb.y > 0f) _climb.y = Mathf.Max(0f, _climb.y + mouseDelta.y);
        Vector2 back = Vector2.zero;
        if (Time.time - _lastShotTime > _recoverDelay)
        {
            Vector2 target = _climb * (1f - _recoverFraction);
            back = (_climb - target) * (1f - Mathf.Exp(-_recoverSpeed * dt));
            _climb -= back;
            if (_climb.sqrMagnitude < 0.0004f) { _climb = Vector2.zero; _recoverFraction = 0f; }
        }

        float yaw = mouseDelta.x + step.x - back.x;
        float pitchDelta = mouseDelta.y + step.y - back.y;

        _pitch = Mathf.Clamp(_pitch - pitchDelta, _minPitch, _maxPitch);
        _pivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        transform.Rotate(Vector3.up * yaw, Space.World);

        // 3) Camera punch: visual only (camera is a child of the aim pivot), springs back fast.
        //    Gives weight to each shot without moving where bullets go.
        _punchVel += (-_punch * _punchStiffness - _punchVel * _punchDamping) * dt;
        _punch += _punchVel * dt;
        if (_camera != null)
            _camera.transform.localRotation = Quaternion.Euler(new Vector3(-_punch.y, _punch.x, _punch.z) + CombatFX.ShakeEuler());

        if (Time.time >= _nextPitchSend && Mathf.Abs(-_pitch - _sentPitch) > 0.4f)
        {
            _nextPitchSend = Time.time + 0.08f;
            _sentPitch = -_pitch;
            CmdPitch(_sentPitch);
        }
    }

    // ---- recoil state ----
    [Header("Recoil Feel")]
    [SerializeField] float _climbSpeed = 40f;       // how fast a kick is applied
    [SerializeField] float _recoverDelay = 0.12f;   // wait after last shot before settling
    [SerializeField] float _recoverSpeed = 9f;
    [SerializeField] float _punchStiffness = 180f;  // camera spring
    [SerializeField] float _punchDamping = 18f;

    Vector2 _pendingKick, _climb;
    Vector3 _punch, _punchVel;
    float _lastShotTime = -99f, _recoverFraction;

    /// <param name="aimKick">degrees the aim really moves (x yaw, y pitch up)</param>
    /// <param name="punch">degrees of visual camera kick (springs back)</param>
    /// <param name="recover">0..1 how much of the climb settles back after firing</param>
    public void AddRecoil(Vector2 aimKick, float punch, float recover)
    {
        if (!isLocalPlayer) return;
        _pendingKick += aimKick;
        _recoverFraction = Mathf.Max(_recoverFraction, Mathf.Clamp01(recover));
        _lastShotTime = Time.time;
        // punch: impulse up, a little sideways and a little roll
        _punchVel += new Vector3(Random.Range(-0.35f, 0.35f) * punch, punch, Random.Range(-0.6f, 0.6f) * punch) * 22f;
    }

    /// <summary>Test: look straight ahead (level).</summary>
    public void TestLevel() => TestPitch(0f);

    /// <summary>Test: look up (positive) or down by this many degrees.</summary>
    public void TestPitch(float upDegrees)
    {
        _pitch = Mathf.Clamp(-upDegrees, _minPitch, _maxPitch);
        if (_pivot != null) _pivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
    }

    public void ResetRecoil()
    {
        _pendingKick = _climb = Vector2.zero;
        _punch = _punchVel = Vector3.zero;
        if (_camera != null) _camera.transform.localRotation = Quaternion.identity;
    }

    public override void OnStartLocalPlayer()
    {
        LockCursor(true);
        if (_camera != null) _camera.gameObject.SetActive(true);
        if (_body != null)
        {
            foreach (Renderer bodyRenderer in _body.GetComponentsInChildren<Renderer>(true))
                bodyRenderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }

    public static void LockCursor(bool locked)
    {
        GameInput.Captured = locked;
        // touch controls: nothing to lock (in the editor the mouse is the simulated finger and must move freely)
        bool lockIt = locked && !TouchInput.Active && !TouchInput.Simulate;
        Cursor.lockState = lockIt ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !lockIt;
    }

    public override void OnStartClient()
    {
        if (isLocalPlayer) return;

        var listener = GetComponentInChildren<AudioListener>(true);
        if (listener != null) listener.enabled = false;
    }

}
