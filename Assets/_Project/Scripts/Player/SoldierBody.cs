using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

// Third-person soldier for every combatant (players, bots, the dummy).
//  - picks a soldier model for the team (RED = realistic soldiers, BLUE = armoured soldiers)
//  - runs the shared humanoid animator from what every peer already knows: movement, crouch, death, aim pitch
//  - the gun is held at the right shoulder along the aim line; both hands are IK'd onto it, the spine and head
//    follow the aim (look-at IK), so every rig holds every gun the same way
//  - shots / reloads / grenade throws / hits are pushed in by WeaponController, BotBrain and GrenadeThrower.
// The capsule meshes stay as hitboxes (renderers off); the head hitbox follows the animated head.
[DefaultExecutionOrder(900)]
public class SoldierBody : MonoBehaviour
{
    static readonly int PMoveX = Animator.StringToHash("MoveX"), PMoveZ = Animator.StringToHash("MoveZ"),
        PSpeed = Animator.StringToHash("Speed"), PCrouch = Animator.StringToHash("Crouch"), PGrounded = Animator.StringToHash("Grounded"),
        PDead = Animator.StringToHash("Dead"), PDeathIndex = Animator.StringToHash("DeathIndex"), PReload = Animator.StringToHash("Reload"),
        PThrow = Animator.StringToHash("Throw"), PHit = Animator.StringToHash("Hit"), PShoot = Animator.StringToHash("Shoot"),
        PDoor = Animator.StringToHash("Door"), PTurn = Animator.StringToHash("Turn"), PCrouchReload = Animator.StringToHash("CrouchReload"),
        PLocoSpeed = Animator.StringToHash("LocoSpeed"), PReloadSpeed = Animator.StringToHash("ReloadSpeed");

    public const int DeathClips = 6;   // DeathIndex 0..5 normal, 6 = blown away by an explosion

    /// <summary>How big every soldier is (players, bots, the dummy). In their fighting pose (knees bent, leaning forward)
    /// soldiers of size 1 were only 1.67 m tall; 1.2 makes them 2 m. The house and bunker doors are 2.2 m high, so this is
    /// as big as a soldier can be and still walk through them. Change it together with the capsules in PF_Player / PF_Bot
    /// (2 m) and the agent height in MansLandBuilder.WalkerSize.</summary>
    public const float Size = 1.2f;
    /// <summary>The own body seen from inside: it stands up straighter than the others, this puts the camera as high as
    /// their eyes (1.83 m), so everybody looks each other in the face.</summary>
    public const float OwnSize = 1.125f;
    float Big => FirstPerson ? OwnSize : Size;

    [Header("Standalone test (no network)")]
    public bool standalone;
    public int team;
    public int variant;
    /// <summary>Standalone: a soldier picked in the Armory (WeaponCatalog.SoldierAt), -1 = by team and variant.</summary>
    public int skin = -1;
    public WeaponData weapon;
    public Vector3 testVelocity;
    public float testPitch;
    public bool testCrouch, testDead;
    /// <summary>Standalone (menus): 0 = gun at the shoulder, 1 = held low across the body at rest.</summary>
    [Range(0f, 1f)] public float lowReady;

    [Header("First person (owner): body visible without the head, hands on the first-person gun")]
    public bool firstPerson;        // forced on (showcase); the owner is always first person
    public GunModel fpGun;          // showcase: the gun the hands hold (the owner uses its ViewModel's gun)
    public Transform fpEye;         // showcase: the eye (camera); the owner uses its camera pivot

    // Hold rotations of the hands relative to the gun (humanoid IK goal space: T-pose hand = identity).
    public static Quaternion RightHold = Quaternion.LookRotation(new Vector3(0f, 0.85f, 0.5f), Vector3.right);
    public static Quaternion LeftHold = Quaternion.LookRotation(new Vector3(-0.85f, 0f, 0.5f), Vector3.down);
    public static Quaternion LeftHoldPistol = Quaternion.LookRotation(new Vector3(0f, 0.85f, 0.5f), Vector3.left);
    public static Vector3 ShoulderPocket = new Vector3(-0.06f, 0.0f, 0.03f);
    /// <summary>First person: how far the eyes are in front of the head bone.</summary>
    public static float FpEyeForward = 0.15f;

    Transform _root;
    Animator _anim;
    GameObject _modelPrefab, _model;
    GunModel _gun; GameObject _gunPrefab; WeaponData _gunData; string _gunMods;
    Transform _rShoulder, _neck, _head, _lUpper, _rUpper;
    bool _armsHidden;
    Vector3 _shoulderLocal, _neckLocal, _headLocal;
    bool _bonesKnown;
    Vector3 _lastFeet; Vector3 _vel; float _lastYaw, _turnRate;
    float _crouch01, _sprint01, _pitch, _kick, _ikWeight;
    float _reloadStart = -99f, _reloadDur = 1f, _throwStart = -99f, _lastShot = -99f, _airTime;
    bool _dead, _hiddenForOwner;
    GameObject _dressed; bool _dressedDead;      // which model wears the living or the dead look
    // the body left behind at a respawn (Corpse): where it lies while down, and the fresh model kept out of sight
    // until it has been moved off the body
    Vector3 _corpsePos, _deathSpot; Quaternion _corpseRot = Quaternion.identity;
    bool _corpseKnown, _corpseLeft, _modelHidden; float _hideUntil = -99f;
    int _ikLayer = 1, _upperLayer = 1;

    // sources (whatever this combatant has)
    Health _health; PlayerScore _score; PlayerMotor _motor; PlayerLook _look; BotBrain _bot; WeaponController _wc;
    NavMeshAgent _agent; CharacterController _cc; CapsuleCollider _capsule; NetworkIdentity _id;
    float _agentOffset0 = 1f, _baseScaleY = 1f;
    Transform _headHitbox;
    ViewModel _vm;
    bool _lookFp, _lookKnown, _headHidden;
    Vector3 _fpOff = new Vector3(0f, 0f, -0.1f); float _fpEye = -1f;
    bool _fpLookApplied;

    /// <summary>A point just above the helmet (names and dots hang there); follows crouching and leaning.</summary>
    public Vector3 AboveHead => _head != null && _bonesKnown && !_dead ? new Vector3(_head.position.x, _head.position.y + 0.42f * Size, _head.position.z) : Feet() + Vector3.up * (2f * Size);
    public GunModel Gun => _gun;
    public Transform Muzzle => _gun != null && _gun.muzzle != null ? _gun.muzzle : (_gun != null ? _gun.transform : transform);
    public bool HasModel => _model != null;
    public Animator Anim => _anim;
    /// <summary>The soldier model this body wears (its first-person arms are cut from the same model).</summary>
    public GameObject ModelPrefab => _modelPrefab;
    public int TeamIndex => Team;
    // first person with the first-person arms: the body's own arms are collapsed (the arms on the gun replace them)
    bool FpArms => FirstPerson && _vm != null && _vm.HasArms;

    // ------------------------------------------------------------------ setup
    void Awake()
    {
        _health = GetComponent<Health>(); _score = GetComponent<PlayerScore>(); _motor = GetComponent<PlayerMotor>();
        _look = GetComponent<PlayerLook>(); _bot = GetComponent<BotBrain>(); _wc = GetComponent<WeaponController>();
        _agent = GetComponent<NavMeshAgent>(); _cc = GetComponent<CharacterController>(); _capsule = GetComponent<CapsuleCollider>();
        _id = GetComponent<NetworkIdentity>();
        _vm = GetComponent<ViewModel>();
        if (_agent != null) _agentOffset0 = _agent.baseOffset;
        _baseScaleY = Mathf.Max(0.01f, transform.localScale.y);

        _root = new GameObject("Soldier").transform;
        _root.SetParent(transform, false);

        foreach (var hb in GetComponentsInChildren<Hitbox>(true)) if (hb.isHead) _headHitbox = hb.transform;
        if (_health != null) _health.OnDamaged += _ => Hit();
    }

    void Start()
    {
        // old capsule / sphere meshes: keep them as hitboxes, stop drawing them
        foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr.transform.IsChildOf(_root)) continue;
            var mf = mr.GetComponent<MeshFilter>();
            string n = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
            if (n == "Capsule" || n == "Sphere" || n == "Cube" || n == "Cylinder") mr.enabled = false;
        }
        _lastFeet = Feet();
        _lastYaw = transform.eulerAngles.y;
    }

    bool IsOwner => _id != null && _id.isLocalPlayer;
    /// <summary>Seen from inside: this is the local player's own body (or the first-person showcase).</summary>
    public bool FirstPerson => firstPerson || (!standalone && IsOwner);
    GunModel FpGun => _vm != null ? _vm.Gun : fpGun;
    /// <summary>Eye height above the feet from the animated head (first person), metres.</summary>
    public float EyeHeight => _fpEye;
    int Team => standalone ? team : _score != null ? _score.Team : 0;
    uint Seed => standalone ? (uint)Mathf.Max(0, variant) : _id != null ? _id.netId * 7u + (uint)(_bot != null ? 3 : 0) : 0u;

    WeaponData CurrentWeapon
    {
        get
        {
            if (standalone) return weapon;
            if (_bot != null) return _bot.Weapon;
            if (_wc != null) return _wc.CurrentWeapon;
            return weapon;
        }
    }

    // ------------------------------------------------------------------ model / gun
    void EnsureModel()
    {
        var cat = WeaponCatalog.I;
        if (cat == null) return;
        int picked = standalone ? skin : _score != null && _bot == null ? _score.Skin : -1;
        var want = picked >= 0 ? cat.SoldierAt(picked) : null;
        if (want == null) want = cat.Soldier(Team, Seed);
        if (want == null || want == _modelPrefab) return;
        if (_model != null) Destroy(_model);
        _modelPrefab = want;
        _model = Instantiate(want, _root);
        _model.name = want.name;
        _model.transform.localPosition = Vector3.zero;
        _model.transform.localRotation = Quaternion.identity;
        _anim = _model.GetComponent<Animator>();
        if (_anim == null) _anim = _model.AddComponent<Animator>();
        if (_anim.runtimeAnimatorController == null) _anim.runtimeAnimatorController = cat.soldierController;
        _anim.applyRootMotion = false;
        _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _anim.SetInteger(PDeathIndex, 0);
        if (!_model.TryGetComponent<SoldierIKRelay>(out var relay)) relay = _model.AddComponent<SoldierIKRelay>();
        relay.body = this;
        _upperLayer = Mathf.Max(0, _anim.GetLayerIndex("Upper"));
        _ikLayer = _anim.layerCount - 1;
        _rShoulder = _anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        _neck = _anim.GetBoneTransform(HumanBodyBones.Neck) ?? _anim.GetBoneTransform(HumanBodyBones.Head);
        _head = _anim.GetBoneTransform(HumanBodyBones.Head);
        _lUpper = _anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); _rUpper = _rShoulder;
        _armsHidden = false;
        _bonesKnown = false;
        _gunPrefab = null; // re-create the gun on the new model
        _hiddenForOwner = false;
        _fpLookApplied = false; _headHidden = false;
        _modelHidden = false;
        foreach (var r in _model.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
    }

    // ------------------------------------------------------------------ bodies left behind
    // players and bots respawn elsewhere and leave their body; the training dummy gets up where it fell
    bool LeavesCorpse => !standalone && (_motor != null || _bot != null);

    void LeaveCorpse()
    {
        // the full skeleton (first person collapses the neck and arms only while drawing)
        if (_neck != null) _neck.localScale = Vector3.one;
        SetArmsScale(1f);
        var body = _model;
        _model = null; _modelPrefab = null; _anim = null;
        _neck = _head = _rShoulder = _lUpper = _rUpper = null;
        body.transform.SetParent(null, true);
        body.transform.SetPositionAndRotation(_corpsePos, _corpseRot);
        foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
        var corpse = Corpse.Make(body);
        var ni = GetComponentInParent<Mirror.NetworkIdentity>();
        if (ni != null) corpse.Of = ni.netId;
        _corpseLeft = true;
        _deathSpot = _corpsePos;
        _hideUntil = Time.time + 0.8f;
    }

    void SetModelVisible(bool on)
    {
        _modelHidden = !on;
        if (_model == null) return;
        foreach (var r in _model.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
    }

    // blood pooling under the body once it is down: hips first, then the chest
    System.Collections.IEnumerator BleedOut()
    {
        yield return new WaitForSeconds(1.0f);
        for (int k = 0; k < 2; k++)
        {
            if (!_dead || _anim == null) yield break;
            var b = _anim.GetBoneTransform(k == 0 ? HumanBodyBones.Hips : HumanBodyBones.Chest);
            if (b != null) Gore.Pool(b.position, k == 0 ? 1.9f : 1.35f, k == 0 ? 9f : 7f);
            yield return new WaitForSeconds(0.8f);
        }
    }

    void EnsureGun()
    {
        var w = CurrentWeapon;
        _gunData = w;
        var prefab = w != null ? w.Gun : null;
        string mods = standalone ? "" : _bot != null ? _bot.Mods : _wc != null ? _wc.CurrentModsCode : "";
        if (prefab == _gunPrefab)
        {
            if (_gun != null && mods != _gunMods) { _gunMods = mods; _gun.Fit(Gunsmith.Parse(mods)); _hiddenForOwner = false; _fpLookApplied = false; }
            return;
        }
        if (_gun != null) Destroy(_gun.gameObject);
        _gun = null; _gunPrefab = prefab;
        if (prefab == null) return;
        var go = Instantiate(prefab, _root);
        go.name = "HeldGun";
        _gun = go.GetComponent<GunModel>();
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        if (_gun == null) { Destroy(go); _gunPrefab = null; return; }
        _gunMods = mods;
        _gun.Fit(Gunsmith.Parse(mods));
        _hiddenForOwner = false;
        _fpLookApplied = false;
    }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        // a soldier taken away to respawn leaves the body where it fell (every client does this from the synced death
        // and respawn): at the respawn, or as soon as it is moved while still down (whichever reaches us first)
        bool downNow = standalone ? testDead : _health != null && _health.IsDead;
        if (_dead && _model != null && _corpseKnown && !_corpseLeft && LeavesCorpse && (!downNow || (Feet() - _lastFeet).sqrMagnitude > 9f))
            LeaveCorpse();
        EnsureModel();
        if (_anim == null) return;
        EnsureGun();

        // place the model at the feet, upright, always the same size whatever the root is doing (bots squash for crouch)
        Vector3 feet = Feet();
        _root.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        // first person: slide the body back so the shoulders sit just behind the eye (we look over our own chest)
        bool fp = FirstPerson;
        if (fp && _bonesKnown)
        {
            // the camera is the eyes: put the animated head right under it (eyes a little in front of the head bone),
            // so we look down over our own chest at our legs and never at the back of our own collar
            // looking down the head leans out over the chest (as a real neck does), so the legs come into view
            float lean = FpEyeForward + 0.18f * Mathf.Clamp01(-_pitch / 80f);
            Vector3 off = -new Vector3(_headLocal.x, 0f, _headLocal.z + lean);
            off = Vector3.ClampMagnitude(off, 0.6f);
            _fpOff = Vector3.Lerp(_fpOff, off, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }
        float big = Big;
        _root.position = feet + (fp ? _root.rotation * _fpOff * big : Vector3.zero);
        Vector3 ls = transform.lossyScale;
        _root.localScale = new Vector3(big / Mathf.Max(0.01f, ls.x), big / Mathf.Max(0.01f, ls.y), big / Mathf.Max(0.01f, ls.z));
        // where the body lies while down (not on the frame it is taken away to the spawn)
        bool jumped = (feet - _lastFeet).sqrMagnitude > 9f;
        if (downNow && !jumped && !_corpseLeft) { _corpsePos = _root.position; _corpseRot = _root.rotation; _corpseKnown = true; }
        // the fresh model after a body was left: hidden while still down, and while it is being moved off the body
        bool hide = (_corpseLeft && downNow) || (Time.time < _hideUntil && ((feet - _deathSpot).sqrMagnitude < 9f || (feet - _lastFeet).sqrMagnitude > 0.25f));
        if (hide != _modelHidden) SetModelVisible(!hide);

        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        Vector3 v = standalone ? testVelocity : (feet - _lastFeet) / dt;
        if (!standalone && (feet - _lastFeet).sqrMagnitude > 9f) v = Vector3.zero; // teleport / respawn
        float up = v.y;
        v.y = 0f;
        _lastFeet = feet;
        _vel = Vector3.Lerp(_vel, v, 1f - Mathf.Exp(-12f * dt));
        Vector3 local = Quaternion.Inverse(_root.rotation) * _vel;

        float yaw = transform.eulerAngles.y;
        _turnRate = Mathf.Lerp(_turnRate, Mathf.DeltaAngle(_lastYaw, yaw) / dt, 1f - Mathf.Exp(-8f * dt));
        _lastYaw = yaw;

        bool crouch = standalone ? testCrouch : _motor != null ? _motor.IsCrouching : _bot != null && _bot.Crouched;
        bool dead = standalone ? testDead : _health != null && _health.IsDead;
        bool grounded = Grounded(feet);
        bool takeoff = _groundedRaw && !grounded && up > 2f;   // a jump (not a step off a ledge)
        _groundedRaw = grounded;
        _airTime = grounded ? 0f : _airTime + dt;
        float speed = local.magnitude;
        bool sprint = !crouch && local.z > 5.0f && Time.time - _lastShot > 0.4f && !Reloading;
        _crouch01 = Mathf.MoveTowards(_crouch01, crouch ? 1f : 0f, dt * 12f);
        _sprint01 = Mathf.MoveTowards(_sprint01, sprint ? 1f : 0f, dt * 4f);
        _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(AimPitch(), -70f, 70f), 1f - Mathf.Exp(-15f * dt));
        _kick = Mathf.MoveTowards(_kick, 0f, dt * 9f);

        if (_dressed != _model || _dressedDead != dead) { _dressed = _model; _dressedDead = dead; SoldierLook.Dress(_model, dead); }

        if (dead && !_dead) OnDied();
        else if (!dead && _dead) OnRevived();
        _dead = dead;
        // footsteps by surface (every soldier, on every client)
        if (!standalone) Footsteps.Tick(ref _steps, feet, speed, crouch, sprint, _airTime < 0.15f, takeoff, dead, IsOwner, dt);
        if (!standalone && IsOwner) Breathing.Tick((_motor != null ? _motor.IsSprinting : sprint) && _airTime < 0.5f && speed > 3f, dead, dt,
                                                  _motor != null ? _motor.Stamina01 : 1f, _motor != null && _motor.Exhausted);

        // bigger legs make longer steps: the clips get the speed of a soldier of size 1, so the feet do not slide
        float walk = speed / big;
        _anim.SetFloat(PMoveX, local.x / big, 0.08f, dt);
        _anim.SetFloat(PMoveZ, local.z / big, 0.08f, dt);
        _anim.SetFloat(PSpeed, walk);
        _anim.SetFloat(PTurn, speed < 0.3f ? Mathf.Clamp(_turnRate / 180f, -1f, 1f) : 0f, 0.1f, dt);
        _anim.SetBool(PCrouch, crouch);
        _anim.SetBool(PGrounded, _airTime < 0.18f);
        _anim.SetBool(PDead, dead);
        _anim.SetBool(PShoot, Time.time - _lastShot < 0.35f && !dead);
        _anim.SetBool(PCrouchReload, crouch);
        // stretch the locomotion clips when moving faster than they were captured (no foot sliding)
        var catT = WeaponCatalog.I;
        float loco = 1f;
        if (catT != null)
        {
            if (crouch) loco = Mathf.Clamp(walk / Mathf.Max(0.5f, catT.crouchClipSpeed), 1f, 1.8f);
            else if (walk > catT.sprintClipSpeed) loco = Mathf.Clamp(walk / Mathf.Max(1f, catT.sprintClipSpeed), 1f, 1.4f);
        }
        _anim.SetFloat(PLocoSpeed, loco);

        // upper body actions only override while they play
        float upper = dead ? 0f : (Reloading || Throwing || Time.time - _lastShot < 0.35f || Time.time - _doorAt < 1.2f) ? 1f : 0f;
        _upperW = Mathf.MoveTowards(_upperW, upper, dt * 6f);
        if (_upperLayer > 0) _anim.SetLayerWeight(_upperLayer, _upperW);

        _ikWeight = Mathf.MoveTowards(_ikWeight, dead || _gun == null ? 0f : 1f, dt * 6f);
        if (_gun != null) _gun.gameObject.SetActive(!dead && !Throwing);

        // first person: the body is drawn (head hidden in LateUpdate); its third-person gun only casts the shadow,
        // the first-person gun is the one we see and the hands hold
        if (_model != null && (!_fpLookApplied || !_lookKnown || _lookFp != fp))
        {
            foreach (var r in _model.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
            if (_gun != null) foreach (var r in _gun.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (_gun != null) _gun.CapDetail(fp ? 4000 : -1);   // a shadow needs no fine detail
            _fpLookApplied = true; _lookKnown = true; _lookFp = fp;
        }
    }
    float _upperW, _doorAt = -99f;
    Footsteps.State _steps;
    bool _groundedRaw = true;

    bool Reloading => Time.time - _reloadStart < _reloadDur;
    bool Throwing => Time.time - _throwStart < 1.15f;

    float AimPitch()
    {
        if (standalone) return testPitch;
        if (_look != null) return _look.AimPitch;
        if (_bot != null) return _bot.AimPitch;
        return 0f;
    }

    Vector3 Feet()
    {
        if (_agent != null)
            return transform.position - Vector3.up * (_agentOffset0 * transform.localScale.y / _baseScaleY);
        if (_cc != null)
            return transform.TransformPoint(new Vector3(0f, _cc.center.y - _cc.height * 0.5f, 0f));
        if (_capsule != null)
            return transform.TransformPoint(_capsule.center + Vector3.down * (_capsule.height * 0.5f));
        return transform.position;
    }

    bool Grounded(Vector3 feet)
    {
        if (standalone || _bot != null || _agent != null) return true;
        if (IsOwner && _motor != null) return _motor.IsGrounded || (_motor.IsZipping == false && Physics.Raycast(feet + Vector3.up * 0.25f, Vector3.down, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore));
        if (_motor != null && _motor.IsZipping) return false;
        return Physics.Raycast(feet + Vector3.up * 0.25f, Vector3.down, 0.55f, ~(1 << 2), QueryTriggerInteraction.Ignore);
    }

    void LateUpdate()
    {
        if (_anim == null) return;
        // (the first-person neck is collapsed only for drawing: measure the skeleton at full size)
        if (_headHidden && _neck != null) _neck.localScale = Vector3.one;
        if (_armsHidden) SetArmsScale(1f);
        // bone positions in soldier space, for next frame's gun placement (smooth so a single odd frame can't jerk the gun)
        if (_rShoulder != null && _neck != null && _head != null)
        {
            Vector3 s = _root.InverseTransformPoint(_rShoulder.position), n = _root.InverseTransformPoint(_neck.position), h = _root.InverseTransformPoint(_head.position);
            float k = _bonesKnown ? 1f - Mathf.Exp(-25f * Time.deltaTime) : 1f;
            _shoulderLocal = Vector3.Lerp(_shoulderLocal, s, k); _neckLocal = Vector3.Lerp(_neckLocal, n, k); _headLocal = Vector3.Lerp(_headLocal, h, k);
            _bonesKnown = true;
        }
        // head hitbox follows the animated head (crouching, leaning, dying)
        if (_headHitbox != null && _head != null && !_dead)
            _headHitbox.position = _head.position + _root.up * (0.07f * Big);

        // first person: hide the head (the camera sits in it) and give the camera the head's eye height
        // first person: collapse the neck and head (the camera sits there) so no collar / hood / helmet hangs in view
        bool hideHead = FirstPerson && !_dead;
        if (_neck != null && (hideHead || _headHidden)) { _neck.localScale = hideHead ? Vector3.one * 0.0001f : Vector3.one; _headHidden = hideHead; }
        bool hideArms = hideHead && FpArms;
        if (hideArms) SetArmsScale(0.0001f);
        _armsHidden = hideArms;
        if ((FirstPerson || (IsOwner && !standalone)) && _head != null)
        {
            if (_bonesKnown)
            {
                float eye = (_headLocal.y + 0.095f) * Big;
                _fpEye = _fpEye < 0f ? eye : Mathf.Lerp(_fpEye, eye, 1f - Mathf.Exp(-22f * Time.deltaTime));
                if (_motor != null) _motor.bodyEyeHeight = _dead ? -1f : _fpEye;
            }
        }
    }

    void SetArmsScale(float s)
    {
        if (_lUpper != null) _lUpper.localScale = Vector3.one * s;
        if (_rUpper != null) _rUpper.localScale = Vector3.one * s;
    }

    // ------------------------------------------------------------------ IK (called by SoldierIKRelay)
    internal void OnIK(int layer)
    {
        if (_anim == null || layer != _ikLayer) return;
        if (!_bonesKnown) return;

        float alive = _dead ? 0f : 1f;
        Quaternion aim = Quaternion.Euler(-_pitch, 0f, 0f);
        Vector3 headW = _root.TransformPoint(_headLocal);
        Vector3 aimW = _root.rotation * (aim * Vector3.forward);
        // first person: the spine barely bends to the aim (looking down shows the legs, not our own shoulders)
        float low = standalone ? lowReady : 0f;
        float bodyW = (FirstPerson ? 0.1f : 0.45f) * (1f - Mathf.Max(_sprint01, low) * 0.7f);
        _anim.SetLookAtWeight(alive * _ikWeight, bodyW, 0.85f, 0f, 0.55f);
        _anim.SetLookAtPosition(headW + aimW * 20f);

        if (_gun == null) return;
        bool pistol = _gunData != null && _gunData.IsPistol;
        var fg = FirstPerson ? FpGun : null;
        Quaternion gunRotW;
        GunModel held = _gun;
        if (fg != null && fg.gameObject.activeInHierarchy)
        {
            // hands go onto the first-person gun; the (shadow-only) third-person gun copies it so the shadow matches
            _gun.transform.SetPositionAndRotation(fg.transform.position, fg.transform.rotation);
            gunRotW = fg.transform.rotation;
            held = fg;
        }
        else
        {
            PlaceGun(aim, out Quaternion gunRotLocal);
            gunRotW = _root.rotation * gunRotLocal;
        }

        float throwing = Throwing ? 1f : 0f;
        float rw = alive * _ikWeight * (1f - throwing) * (FpArms ? 0f : 1f);
        float lw = rw * (1f - LeftHandBusy());

        // first person, grenade in hand: the right hand holds it
        var nade = FirstPerson && _vm != null ? _vm.Grenade : null;
        if (nade != null && !FpArms)
        {
            Quaternion nr = nade.rotation * RightHold;
            SetHand(AvatarIKGoal.RightHand, nade.position - nr * Vector3.right * (0.06f * Big), nr, alive);
            rw = 0f;
        }

        Vector3 rGrip = held.grip != null ? held.grip.position : held.transform.position;
        Quaternion rRot = gunRotW * RightHold;
        Vector3 rFinger = rRot * Vector3.right;                    // T-pose: right-hand fingers along +X
        if (nade == null) SetHand(AvatarIKGoal.RightHand, rGrip - rFinger * (0.075f * Big), rRot, rw);

        Vector3 lGrip = held.foregrip != null ? held.foregrip.position : rGrip;
        // long guns: the support hand stays within arm's reach of the grip (along the hand guard)
        if (!pistol) lGrip = rGrip + Vector3.ClampMagnitude(lGrip - rGrip, 0.38f * Big);
        Quaternion lRot = gunRotW * (pistol ? LeftHoldPistol : LeftHold);
        Vector3 lFinger = lRot * Vector3.left;                     // left-hand fingers along -X
        SetHand(AvatarIKGoal.LeftHand, lGrip - lFinger * (0.06f * Big) - gunRotW * Vector3.up * (pistol ? 0f : 0.03f * Big), lRot, lw);
    }

    void SetHand(AvatarIKGoal g, Vector3 p, Quaternion r, float w)
    {
        _anim.SetIKPositionWeight(g, w); _anim.SetIKRotationWeight(g, w);
        _anim.SetIKPosition(g, p); _anim.SetIKRotation(g, r);
    }

    float LeftHandBusy()
    {
        if (!Reloading) return 0f;
        float t = (Time.time - _reloadStart) / Mathf.Max(0.1f, _reloadDur);
        return Mathf.Clamp01(Mathf.Min((t - 0.08f) / 0.12f, (0.88f - t) / 0.12f));
    }

    void PlaceGun(Quaternion aim, out Quaternion rot)
    {
        bool pistol = _gunData != null && _gunData.IsPistol;
        Vector3 pos;
        Vector3 pivot;
        rot = aim * Quaternion.Euler(-_kick * (pistol ? 9f : 4f), 0f, 0f);
        if (pistol)
        {
            pivot = _neckLocal;
            pos = pivot + aim * new Vector3(0.04f, -0.16f, 0.40f - _kick * 0.05f);
        }
        else
        {
            pivot = _shoulderLocal + ShoulderPocket;
            Vector3 stock = _gun.stock != null ? _gun.stock.localPosition : new Vector3(0f, 0.03f, -0.25f);
            pos = pivot + aim * new Vector3(0f, 0f, -_kick * 0.045f) - rot * stock;
        }
        // sprint: rifle swung down and across the chest; reload: canted and lowered
        float r = Reloading ? Mathf.Clamp01(Mathf.Min((Time.time - _reloadStart) / 0.25f, (_reloadStart + _reloadDur - Time.time) / 0.25f)) : 0f;
        // low ready (menus): muzzle down in front of the body, the stock off the shoulder
        float low = standalone ? lowReady : 0f;
        Quaternion swing = Quaternion.Euler(32f * _sprint01 + 12f * r + 40f * low, -28f * _sprint01 - 8f * r - 22f * low, -12f * _sprint01 + 30f * r - 6f * low);
        pos = pivot + swing * (pos - pivot) + Vector3.down * (0.05f * r);
        rot = swing * rot;
        _gun.transform.localPosition = pos;
        _gun.transform.localRotation = rot;
    }

    // ------------------------------------------------------------------ events
    public void Shot()
    {
        _lastShot = Time.time;
        _kick = 1f;
    }

    public void Reload(float duration)
    {
        if (_anim == null) return;
        _reloadStart = Time.time; _reloadDur = Mathf.Max(0.5f, duration);
        var cat = WeaponCatalog.I;
        float clip = cat == null ? _reloadDur : (_crouch01 > 0.5f ? cat.crouchReloadClipSeconds : cat.reloadClipSeconds);
        _anim.SetFloat(PReloadSpeed, Mathf.Clamp(clip / _reloadDur, 0.5f, 2.5f));
        _anim.SetTrigger(PReload);
    }

    public void Throw()
    {
        if (_anim == null) return;
        _throwStart = Time.time;
        _anim.SetTrigger(PThrow);
    }

    public void Door()
    {
        if (_anim == null) return;
        _doorAt = Time.time;
        _anim.SetTrigger(PDoor);
    }

    public void Hit()
    {
        if (_anim == null || _dead) return;
        _anim.SetTrigger(PHit);
    }

    void OnDied()
    {
        if (_anim == null) return;
        bool blast = _health != null && _health.KilledByBlast;
        _anim.SetInteger(PDeathIndex, blast ? DeathClips : Random.Range(0, DeathClips));
        _reloadStart = _throwStart = -99f;
        DropGun();
        _corpseKnown = false;
        if (!standalone) StartCoroutine(BleedOut());
    }

    void OnRevived()
    {
        if (_corpseLeft) _hideUntil = Mathf.Max(_hideUntil, Time.time + 0.8f);
        _corpseLeft = false; _corpseKnown = false;
        _anim.SetInteger(PDeathIndex, 0);
        _anim.Rebind();   // snap out of the death pose (the body has been moved to the spawn)
        _anim.Update(0f);
        _ikWeight = 0f;
    }

    void DropGun()
    {
        if (_gun == null || !_gun.gameObject.activeInHierarchy) return;
        var copy = Instantiate(_gunPrefab, _gun.transform.position, _gun.transform.rotation);
        copy.name = "DroppedGun"; copy.transform.localScale *= Size;       // as big as it was in his hands
        foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
        var b = new Bounds(Vector3.zero, Vector3.zero); bool any = false;
        foreach (var r in copy.GetComponentsInChildren<Renderer>())
        {
            var lb = new Bounds(copy.transform.InverseTransformPoint(r.bounds.center), Vector3.zero);
            if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
            b.Encapsulate(copy.transform.InverseTransformPoint(r.bounds.min)); b.Encapsulate(copy.transform.InverseTransformPoint(r.bounds.max));
        }
        var box = copy.AddComponent<BoxCollider>(); box.center = b.center; box.size = Vector3.Max(b.size, Vector3.one * 0.04f);
        copy.layer = 2; // Ignore Raycast: never blocks bullets
        var rb = copy.AddComponent<Rigidbody>();
        rb.mass = 3.5f;
        rb.linearVelocity = _vel * 0.6f + _root.forward * 0.6f + Vector3.up * 0.8f;
        rb.angularVelocity = Random.insideUnitSphere * 3f;
        Destroy(copy, Corpse.Lifetime);
    }
}

