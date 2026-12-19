using UnityEngine;
using UnityEngine.InputSystem;
using Mirror;

[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : NetworkBehaviour
{
    [Header("Speeds (m/s)")]
    [SerializeField] float _walkSpeed = 4.2f;
    [SerializeField] float _sprintSpeed = 6.8f;
    [SerializeField] float _crouchSpeed = 2.2f;

    [Header("Jump & Gravity")]
    [SerializeField] float _jumpHeight = 1.0f;
    [SerializeField] float _gravity = -20f;

    [Header("Crouch")]
    [SerializeField] float _standHeight = 2f;          // SoldierBody.Size
    [SerializeField] float _crouchHeight = 1.24f;
    [SerializeField] float _crouchLerpSpeed = 10f;
    /// <summary>Crouch / stand speed floor (1/s): about 0.15 s from standing to crouched.</summary>
    public static float CrouchLerp = 24f;
    [SerializeField] Transform _cameraPivot;
    [SerializeField] float _standEyeHeight = 1.8f;
    [SerializeField] float _crouchEyeHeight = 1f;


    [Header("Ground Check")]
    [SerializeField] float _groundCheckDistance = 0.15f;
    [SerializeField] LayerMask _groundMask = ~0;

    CharacterController _cc;
    /// <summary>Something to grab or ride is in reach (the controller's Use button then does not reload).</summary>
    public bool CanUse => _zipHint != null || _zip != null;
    Health _health;
    Vector2 _moveInput;
    Vector3 _velocity;
    bool _jumpQueued;
    bool _isGrounded;

    bool _sprintHeld;
    /// <summary>Set every frame by WeaponController while fire or aim is held: you drop to a walk and shoot.</summary>
    [System.NonSerialized] public bool SprintBlocked;
    /// <summary>Real sprint: shift held, moving forward, standing, not firing / aiming.</summary>
    public bool IsSprinting => _sprintHeld && !SprintBlocked && !IsCrouching && _moveInput.y > 0.1f && (!StaminaOn || !_exhausted);

    // ---- stamina (Capture and Warfare only): 30 s of sprint; after you stop (or run dry) 1 s of rest, then it fills
    // back in 3.5 s (a little used) to 5 s (all used)
    public const float StaminaMax = 30f, StaminaRest = 1f, RefillMin = 3.5f, RefillMax = 5f;
    public static bool StaminaOn => Match.Mode == MatchMode.Capture || Match.Mode == MatchMode.Warfare;
    float _stamina = StaminaMax, _restUntil, _refillRate;
    bool _exhausted;                 // ran dry: no sprint until it is full again
    /// <summary>Stamina left, 0..1 (1 where stamina is off).</summary>
    public float Stamina01 => StaminaOn ? _stamina / StaminaMax : 1f;
    public bool Exhausted => StaminaOn && _exhausted;
    void Stamina(bool sprinting, float dt)
    {
        if (!StaminaOn || IsDead) { _stamina = StaminaMax; _exhausted = false; return; }
        if (sprinting)
        {
            _stamina = Mathf.Max(0f, _stamina - dt);
            if (_stamina <= 0f) _exhausted = true;
            _restUntil = Time.time + StaminaRest;
            _refillRate = 0f;
        }
        else if (_stamina < StaminaMax && Time.time >= _restUntil)
        {
            if (_refillRate <= 0f)          // the refill starts: its pace from how much was used
            {
                float used = StaminaMax - _stamina;
                _refillRate = used / Mathf.Lerp(RefillMin, RefillMax, used / StaminaMax);
            }
            _stamina = Mathf.Min(StaminaMax, _stamina + _refillRate * dt);
            if (_stamina >= StaminaMax) { _exhausted = false; _refillRate = 0f; }
        }
    }
    /// <summary>What is in the hands slows you (WeaponController.CarryOf, relative to a rifle).</summary>
    [System.NonSerialized] public float Carry = 1f;

    /// <summary>Play tests: the local player ignores keyboard and mouse (keys typed in other windows can reach the
    /// editor). Off at the start of every play session; the play test sets it while it runs.</summary>
    public static bool TestNoInput;
    /// <summary>Play tests (only while TestNoInput): the stick / WASD input and whether shift is held.</summary>
    public static Vector2 TestMove; public static bool TestSprint;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetTestInput() { TestNoInput = false; TestMove = Vector2.zero; TestSprint = false; }
    /// <summary>Play tests: jump (as the jump key would).</summary>
    public void TestJump() => _jumpQueued = true;
    /// <summary>Shift is held (whatever else is going on).</summary>
    public bool SprintHeld => _sprintHeld;
    /// <summary>Eye height (local) from the soldier's animated head; set by SoldierBody for the owner. &lt;= 0: use the fixed heights.</summary>
    [System.NonSerialized] public float bodyEyeHeight = -1f;
    public Vector2 MoveInput => _moveInput;
    public float SpeedMultiplier { get; set; } = 1f;   // gun handling (gunsmith)

    // Death state is owned by Health.IsDead, which is a SyncVar, so every peer
    // (including the owning client) stops moving on the same frame.
    public bool IsDead
    {
        get => _health != null ? _health.IsDead : _deadFallback;
        set
        {
            _deadFallback = value;
            if (_health != null && isServer) _health.IsDead = value;
        }
    }

    bool _deadFallback;
    [SyncVar(hook = nameof(OnCrouchChanged))]
    bool _netCrouch;
    // the owner crouches the instant the key goes down (no wait for the server); everyone else sees the synced value
    bool _crouchLocal;
    public bool IsCrouching => isLocalPlayer ? _crouchLocal : _netCrouch;
    void SetCrouch(bool v) { _crouchLocal = v; CmdSetCrouch(v); }

    [SerializeField] Transform _visual;

    public bool IsGrounded => _isGrounded;
    public float Speed01 { get; private set; }
    public Vector3 Velocity => _cc != null ? _cc.velocity : Vector3.zero;

    void Awake()
    { useGUILayout = false;
        _cc = GetComponent<CharacterController>();
        _health = GetComponent<Health>();
    }

    void OnEnable()
    {
        // Intentionally empty, input setup is moved below
    }

    public override void OnStartLocalPlayer()
    {
    }


    void OnDisable()
    {
        if (!isLocalPlayer) return;
    }

    // Keys and buttons come from GameInput (rebindable, keyboard or controller). Crouch: hold or toggle (Settings).
    void ReadInput()
    {
        bool live = GameInput.Live && Match.CanMove;          // flyover and 3-2-1: stand still
        _moveInput = live ? GameInput.Move : Vector2.zero;
        _sprintHeld = live && GameInput.SprintHeld;
        if (!live) return;
        if (GameInput.Pressed(Act.Jump)) { if (_zip != null) StopZip(true); else _jumpQueued = true; }
        if (_zip != null) return;
        if (GameSettings.Data.crouchToggle) { if (GameInput.Pressed(Act.Crouch)) SetCrouch(!_crouchLocal); }
        else
        {
            if (GameInput.Pressed(Act.Crouch)) SetCrouch(true);
            else if (GameInput.Released(Act.Crouch) && _crouchLocal) SetCrouch(false);
        }
    }

    [Command]
    void CmdSetCrouch(bool value)
    {
        _netCrouch = value;
    }

    void OnCrouchChanged(bool oldValue, bool newValue)
    {

        // hook fires on every peer; nothing to do here, LateUpdate lerps
    }



    void Update()
    {
        if (!isLocalPlayer) return;
        if (IsDead) { if (_zip != null) StopZip(false); return; }
        ReadInput();
        if (TestNoInput) { _moveInput = TestMove; _sprintHeld = TestSprint; }

        if (UpdateZip()) return;

        _isGrounded = Physics.SphereCast(
            transform.position + Vector3.up * _cc.radius,
            _cc.radius * 0.95f,
            Vector3.down,
            out _,
            _cc.radius + _groundCheckDistance,
            _groundMask,
            QueryTriggerInteraction.Ignore);

        bool canSprint = IsSprinting;
        Stamina(canSprint && _moveInput.sqrMagnitude > 0.01f, Time.deltaTime);
        float targetSpeed = (IsCrouching ? _crouchSpeed * 1.1f : canSprint ? _sprintSpeed : _walkSpeed) * Mathf.Clamp(SpeedMultiplier, 0.8f, 1.1f) * Carry * (isLocalPlayer ? GrenadeFX.MoveScale : 1f);

        Vector3 wish = transform.right * _moveInput.x + transform.forward * _moveInput.y;
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        if (_isGrounded && _velocity.y < 0f) _velocity.y = -2f;

        if (_isGrounded && _jumpQueued && !IsCrouching)
            _velocity.y = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
        _jumpQueued = false;

        _velocity.y += _gravity * Time.deltaTime;

        Vector3 motion = wish * targetSpeed + Vector3.up * _velocity.y + _carry;
        _carry = Vector3.MoveTowards(_carry, Vector3.zero, (_isGrounded ? 14f : 3f) * Time.deltaTime);
        _cc.Move(motion * Time.deltaTime);



        Vector3 flat = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
        Speed01 = Mathf.Clamp01(flat.magnitude / _sprintSpeed);
    }

    bool _inputEnabled = true;

    void LateUpdate()
    {
        ApplyCrouchHeight();

        if (!isLocalPlayer) return;

        bool shouldEnable = !IsDead && !TestNoInput;
        if (shouldEnable != _inputEnabled)
        {
            _inputEnabled = shouldEnable;
            if (!shouldEnable)
            {
                // dead or under test control: stand up and stop sprinting
                _sprintHeld = false;
                _jumpQueued = false;
                if (IsCrouching) SetCrouch(false);
            }
        }
    }


    void ApplyCrouchHeight()
    {
        float targetHeight = IsCrouching ? _crouchHeight : _standHeight;

        if (_cc != null && !Mathf.Approximately(_cc.height, targetHeight))
        {
            _cc.height = Mathf.Lerp(_cc.height, targetHeight, Mathf.Max(_crouchLerpSpeed, CrouchLerp) * Time.deltaTime);
            _cc.center = Vector3.up * _cc.height * 0.5f;
        }

        if (_cameraPivot != null)
        {
            float targetEye = bodyEyeHeight > 0.3f ? bodyEyeHeight : IsCrouching ? _crouchEyeHeight : _standEyeHeight;
            Vector3 p = _cameraPivot.localPosition;
            p.y = Mathf.Lerp(p.y, targetEye, Mathf.Max(_crouchLerpSpeed, CrouchLerp) * Time.deltaTime);
            _cameraPivot.localPosition = p;
        }

        if (_visual != null && GetComponent<SoldierBody>() == null) // soldier models crouch by animation
        {
            float target = IsCrouching ? _crouchHeight / _standHeight : 1f;
            Vector3 s = _visual.localScale;
            s.y = Mathf.Lerp(s.y, target, _crouchLerpSpeed * Time.deltaTime);
            _visual.localScale = s;
        }
    }



    [Server]
    public void ServerTeleport(Vector3 position, Quaternion rotation)
    {
        ApplyTeleport(position, rotation);
        TargetTeleport(position, rotation);
    }

    void ApplyTeleport(Vector3 position, Quaternion rotation)
    {
        _zip = null;
        if (_cc != null) _cc.enabled = false;
        transform.SetPositionAndRotation(position, rotation);
        _velocity = Vector3.zero;
        if (_cc != null) _cc.enabled = true;
    }

    [TargetRpc]
    void TargetTeleport(Vector3 position, Quaternion rotation)
    {
        ApplyTeleport(position, rotation);
    }



    // ------------------------------------------------------------------ zip lines
    ZipLine _zip;
    float _zipT, _zipSpeed;
    int _zipDir;
    float _zipStuck;
    Vector3 _carry;          // momentum kept after letting go of a zip line
    ZipLine _zipHint;

    static bool GrabPressed()
    {
        if (TestNoInput) return false;
        return GameInput.Live && GameInput.Pressed(Act.Interact);
    }

    // Returns true while riding (normal movement is skipped).
    bool UpdateZip()
    {
        if (_zip == null)
        {
            _zipHint = ZipLine.All.Count > 0 ? ZipLine.Find(transform.position, out _, out _) : null;
            if (_zipHint != null && GrabPressed())
            {
                _zip = ZipLine.Find(transform.position, out _zipT, out _zipDir);
                _zipSpeed = 3f;
                _zipStuck = 0f;
                _velocity = Vector3.zero;
                if (IsCrouching) SetCrouch(false);
                return _zip != null; // start moving next frame (E is still "pressed" this frame)
            }
            return false;
        }

        if (GrabPressed() || (GameInput.Live && GameInput.Pressed(Act.Crouch))) { StopZip(false); return false; }

        float len = Mathf.Max(1f, _zip.Length);
        Vector3 along = (_zip.B - _zip.A).normalized * _zipDir;
        float slope = along.y;                                       // < 0 = downhill
        float top = slope < -0.02f ? 18f : 11f;
        _zipSpeed = Mathf.MoveTowards(_zipSpeed, top, (slope < -0.02f ? 9f : 5f) * Time.deltaTime);
        _zipT += _zipDir * _zipSpeed * Time.deltaTime / len;

        bool end = _zipT <= 0f || _zipT >= 1f || (_zipDir > 0 ? (1f - _zipT) * len : _zipT * len) < 1.2f;
        _zipT = Mathf.Clamp01(_zipT);
        Vector3 target = _zip.Point(_zipT) - Vector3.up * ZipLine.HangDrop;
        Vector3 delta = target - transform.position;
        Vector3 before = transform.position;
        _cc.Move(delta);
        float moved = (transform.position - before).magnitude;
        _zipStuck = moved < delta.magnitude * 0.3f && delta.magnitude > 0.05f ? _zipStuck + Time.deltaTime : 0f;
        Speed01 = 0f;

        if (end || _zipStuck > 0.25f) StopZip(true);
        return true;
    }

    void StopZip(bool keepMomentum)
    {
        if (_zip != null && keepMomentum)
        {
            Vector3 along = (_zip.B - _zip.A).normalized * _zipDir;
            _carry = new Vector3(along.x, 0f, along.z) * Mathf.Min(_zipSpeed, 10f) * 0.6f;
            _velocity.y = 2.5f; // little hop off the cable
        }
        _zip = null;
    }

    public bool IsZipping => _zip != null;

    void OnGUI()
    {
        if (MenuRoot.Covers) return;     // a menu screen (loading, waiting room, pause) is on top
        if (!isLocalPlayer || IsDead || !GameInput.Captured) return;
        string msg = _zip != null ? "[E] / [Space] let go" : _zipHint != null ? "[E] Zip line" : null;
        if (msg == null) return;
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(14, Screen.height / 45), fontStyle = FontStyle.Bold };
        var r = new Rect(0f, Screen.height * 0.62f, Screen.width, 40f);
        GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), msg, style);
        GUI.color = Color.white; GUI.Label(r, msg, style);
    }
}
