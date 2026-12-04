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
    [SerializeField] float _standHeight = 1.8f;
    [SerializeField] float _crouchHeight = 1.1f;
    [SerializeField] float _crouchLerpSpeed = 10f;
    [SerializeField] Transform _cameraPivot;
    [SerializeField] float _standEyeHeight = 1.6f;
    [SerializeField] float _crouchEyeHeight = 0.9f;


    [Header("Ground Check")]
    [SerializeField] float _groundCheckDistance = 0.15f;
    [SerializeField] LayerMask _groundMask = ~0;

    CharacterController _cc;
    PlayerControls _controls;
    Health _health;
    Vector2 _moveInput;
    Vector3 _velocity;
    bool _jumpQueued;
    bool _isGrounded;

    public bool IsSprinting { get; private set; }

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
    public bool IsCrouching;

    [SerializeField] Transform _visual;

    public bool IsGrounded => _isGrounded;
    public float Speed01 { get; private set; }
    public Vector3 Velocity => _cc != null ? _cc.velocity : Vector3.zero;

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _health = GetComponent<Health>();
        _controls = new PlayerControls();
    }

    void OnEnable()
    {
        // Intentionally empty, input setup is moved below
    }

    public override void OnStartLocalPlayer()
    {
        _controls.Player.Enable();
        _controls.Player.Jump.performed += OnJump;
        _controls.Player.Sprint.performed += OnSprintStart;
        _controls.Player.Sprint.canceled += OnSprintEnd;
        _controls.Player.Crouch.performed += OnCrouchStart;
        _controls.Player.Crouch.canceled += OnCrouchEnd;
    }


    void OnDisable()
    {
        if (!isLocalPlayer) return;
        _controls.Player.Disable();
        _controls.Player.Jump.performed -= OnJump;
        _controls.Player.Sprint.performed -= OnSprintStart;
        _controls.Player.Sprint.canceled -= OnSprintEnd;
        _controls.Player.Crouch.performed -= OnCrouchStart;
        _controls.Player.Crouch.canceled -= OnCrouchEnd;
    }

    void OnJump(InputAction.CallbackContext _) => _jumpQueued = true;
    void OnSprintStart(InputAction.CallbackContext _) => IsSprinting = true;
    void OnSprintEnd(InputAction.CallbackContext _) => IsSprinting = false;
    void OnCrouchStart(InputAction.CallbackContext _) { if (isLocalPlayer) CmdSetCrouch(true); }
    void OnCrouchEnd(InputAction.CallbackContext _) { if (isLocalPlayer) CmdSetCrouch(false); }

    [Command]
    void CmdSetCrouch(bool value)
    {
        IsCrouching = value;
    }

    void OnCrouchChanged(bool oldValue, bool newValue)
    {

        // hook fires on every peer; nothing to do here, LateUpdate lerps
    }



    void Update()
    {
        if (!isLocalPlayer) return;
        if (IsDead) return;
        _moveInput = _controls.Player.Move.ReadValue<Vector2>();

        _isGrounded = Physics.SphereCast(
            transform.position + Vector3.up * _cc.radius,
            _cc.radius * 0.95f,
            Vector3.down,
            out _,
            _cc.radius + _groundCheckDistance,
            _groundMask,
            QueryTriggerInteraction.Ignore);

        bool canSprint = IsSprinting && _moveInput.y > 0.1f && !IsCrouching;
        float targetSpeed = IsCrouching ? _crouchSpeed : canSprint ? _sprintSpeed : _walkSpeed;

        Vector3 wish = transform.right * _moveInput.x + transform.forward * _moveInput.y;
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        if (_isGrounded && _velocity.y < 0f) _velocity.y = -2f;

        if (_isGrounded && _jumpQueued && !IsCrouching)
            _velocity.y = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
        _jumpQueued = false;

        _velocity.y += _gravity * Time.deltaTime;

        Vector3 motion = wish * targetSpeed + Vector3.up * _velocity.y;
        _cc.Move(motion * Time.deltaTime);



        Vector3 flat = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
        Speed01 = Mathf.Clamp01(flat.magnitude / _sprintSpeed);
    }

    bool _inputEnabled = true;

    void LateUpdate()
    {
        ApplyCrouchHeight();

        if (!isLocalPlayer) return;

        bool shouldEnable = !IsDead;
        if (shouldEnable != _inputEnabled)
        {
            _inputEnabled = shouldEnable;
            if (shouldEnable) _controls.Player.Enable();
            else
            {
                _controls.Player.Disable();
                // Disabling the map drops the Crouch "canceled" event, so stand up and stop sprinting explicitly.
                IsSprinting = false;
                _jumpQueued = false;
                if (IsCrouching) CmdSetCrouch(false);
            }
        }
    }


    void ApplyCrouchHeight()
    {
        float targetHeight = IsCrouching ? _crouchHeight : _standHeight;

        if (_cc != null && !Mathf.Approximately(_cc.height, targetHeight))
        {
            _cc.height = Mathf.Lerp(_cc.height, targetHeight, _crouchLerpSpeed * Time.deltaTime);
            _cc.center = Vector3.up * _cc.height * 0.5f;
        }

        if (_cameraPivot != null)
        {
            float targetEye = IsCrouching ? _crouchEyeHeight : _standEyeHeight;
            Vector3 p = _cameraPivot.localPosition;
            p.y = Mathf.Lerp(p.y, targetEye, _crouchLerpSpeed * Time.deltaTime);
            _cameraPivot.localPosition = p;
        }

        if (_visual != null)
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


}
