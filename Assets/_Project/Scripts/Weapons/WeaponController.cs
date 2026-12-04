using UnityEngine;
using UnityEngine.InputSystem;
using Mirror;


public class WeaponController : NetworkBehaviour
{
    [Header("Loadout")]
    [SerializeField] WeaponData[] _loadout = new WeaponData[2];

    [Header("References")]
    [SerializeField] Transform _camPivot;
    [SerializeField] PlayerLook _look;
    [SerializeField] PlayerMotor _motor;
    [SerializeField] LayerMask _hitMask = ~0;
    [SerializeField] Camera _camera;
    [SerializeField] float _defaultFov = 60f;

    [Header("Feedback")]
    [SerializeField] GameObject _damagePopupPrefab;
    [SerializeField] float _popupHeight = 1.2f;
    [SerializeField] bool _showDamageNumbers = true;
    [SerializeField] bool _autoReload = true;
    [SerializeField] AudioSource _audio;


    // Every primary gun the player may pick (order must match RoomSettings.PrimaryNames).
    // Slot 0 of _loadout = chosen primary, slot 1 = pistol (permanent).
    [Header("Primary catalog")]
    [SerializeField] WeaponData[] _primaries;

    [SyncVar(hook = nameof(OnPrimaryChanged))]
    int _primaryIndex;

    public WeaponData[] Primaries => _primaries;
    public int PrimaryIndex => _primaryIndex;

    [SyncVar(hook = nameof(OnWeaponChanged))]
    int _current;

    readonly SyncList<int> _ammo = new SyncList<int>();

    float _nextFireTime;
    float _serverNextFireTime;
    float _reloadEndTime;

    int _shotIndex;
    bool _isAds;
    float _adsBlend;

    public WeaponData CurrentWeapon => _loadout[_current];
    public int CurrentAmmo => GetAmmo(_current);
    public WeaponData[] Loadout => _loadout;
    public int CurrentIndex => _current;

    public void CmdEquip(int index) { CmdSwitch(index); }

    int GetAmmo(int index)
    {
        if (index < 0 || index >= _ammo.Count) return 0;
        return _ammo[index];
    }

    [Server]
    void SetAmmo(int index, int value)
    {
        if (index < 0 || index >= _ammo.Count) return;
        _ammo[index] = value;
    }

    public override void OnStartClient()
    {
        ApplyPrimary(_primaryIndex); // late joiners: hooks don't fire for the initial value
    }

    public override void OnStartLocalPlayer()
    {
        // Take the gun picked in the lobby (M4 by default).
        if (_primaries != null && _primaries.Length > 0)
            CmdSetPrimary(Mathf.Clamp(RoomSettings.PrimaryIndex, 0, _primaries.Length - 1));
    }

    void OnPrimaryChanged(int oldIdx, int newIdx) => ApplyPrimary(newIdx);

    void ApplyPrimary(int idx)
    {
        if (_primaries == null || idx < 0 || idx >= _primaries.Length || _primaries[idx] == null) return;
        if (_loadout == null || _loadout.Length == 0) return;
        _loadout[0] = _primaries[idx];
    }

    // Respawn: every weapon back to a full magazine, no reload running, primary in hand.
    [Server]
    public void ServerRefillOnRespawn()
    {
        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f;
        for (int i = 0; i < _loadout.Length && i < _ammo.Count; i++)
            if (_loadout[i] != null) _ammo[i] = _loadout[i].magSize;
        _current = 0;
        _shotIndex = 0;
        TargetRespawned(connectionToClient);
    }

    [TargetRpc]
    void TargetRespawned(NetworkConnectionToClient target)
    {
        _reloadEndTime = 0f;
        _shotIndex = 0;
        if (_look != null) _look.ResetRecoil();
    }

    // Swap the primary (slot 0) for any gun in the catalog. Pistol in slot 1 never changes.
    [Command]
    public void CmdSetPrimary(int idx)
    {
        if (_primaries == null || idx < 0 || idx >= _primaries.Length || _primaries[idx] == null) return;
        if (IsOwnerDead()) return;

        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f;
        _primaryIndex = idx;
        ApplyPrimary(idx);                 // server copy (hook also runs on host)
        SetAmmo(0, _primaries[idx].magSize);
        _current = 0;                      // equip the new gun
        _shotIndex = 0;
    }

    public override void OnStartServer()
    {
        _ammo.Clear();
        for (int i = 0; i < _loadout.Length; i++)
            _ammo.Add(_loadout[i] != null ? _loadout[i].magSize : 0);
    }



    public int CurrentMagSize => CurrentWeapon != null ? CurrentWeapon.magSize : 0;
    public bool IsReloading => Time.time < _reloadEndTime;
    public bool IsAds => _isAds;



    void Update()
    {
        if (!isLocalPlayer) return;
        if (CurrentWeapon == null) return;

        if (_motor != null && _motor.IsDead)
        {
            if (_isAds)
            {
                _isAds = false;
                _adsBlend = 0f;
                if (_camera != null) _camera.fieldOfView = _defaultFov;
            }
            return;
        }

        // Cursor free = a menu is open; don't aim or fire while clicking UI.
        if (Cursor.lockState != CursorLockMode.Locked) return;

        HandleAds();
        HandleSwitch();
        HandleReload();
        HandleFire();
    }


    void HandleAds()
    {
        bool wantAds = Mouse.current != null
                       && Mouse.current.rightButton.isPressed
                       && !_motor.IsSprinting
                       && !IsReloading;

        _isAds = wantAds;
        float target = _isAds ? 1f : 0f;
        _adsBlend = Mathf.MoveTowards(_adsBlend, target,
            Time.deltaTime / Mathf.Max(0.01f, CurrentWeapon.adsTime));

        if (_camera != null)
            _camera.fieldOfView = Mathf.Lerp(_defaultFov, CurrentWeapon.adsFov, _adsBlend);
    }

    void HandleSwitch()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.digit1Key.wasPressedThisFrame) CmdSwitch(0);
        if (kb.digit2Key.wasPressedThisFrame) CmdSwitch(1);
    }

    void HandleReload()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.rKey.wasPressedThisFrame) return;
        CmdReload();
    }

    void HandleFire()
    {

        var mouse = Mouse.current;
        if (mouse == null) return;

        bool wantFire = CurrentWeapon.fireMode == FireMode.Auto
            ? mouse.leftButton.isPressed
            : mouse.leftButton.wasPressedThisFrame;

        if (!wantFire) return;
        if (Time.time < _nextFireTime) return;
        if (IsReloading) return;
        if (_motor.IsSprinting) return;
        if (CurrentAmmo <= 0)
        {
            if (_autoReload) CmdReload();
            return;
        }

        _nextFireTime = Time.time + CurrentWeapon.SecondsPerShot;

        // CS-style recovery of the spray: the pattern position winds back with time since the last
        // shot (~0.07 s per step). Tapping slowly stays at shot 1; re-spraying quickly continues the pattern.
        float since = Time.time - _lastShotTime;
        _shotIndex = Mathf.Max(0, _shotIndex - Mathf.FloorToInt(since / 0.07f));
        _lastShotTime = Time.time;

        Vector3 origin = _camPivot.position;
        Vector3 dir = ApplySpread(_camPivot.forward);
        ApplyRecoil();

        CmdFire(origin, dir);
        PlayShot(CurrentWeapon.fireClose);

    }

    void PlayShot(AudioClip[] clips)
    {
        if (_audio == null || clips == null || clips.Length == 0) return;
        var clip = clips[Random.Range(0, clips.Length)];
        if (clip != null) _audio.PlayOneShot(clip);
    }


    bool IsOwnerDead()
    {
        return _motor != null && _motor.IsDead;
    }


    [Command]
    void CmdFire(Vector3 origin, Vector3 dir)
    {
        if (CurrentWeapon == null) return;
        if (IsOwnerDead()) return;
        if (GetAmmo(_current) <= 0) return;
        if (Time.time < _serverNextFireTime) return;
        if (IsReloading) return;

        // Don't trust the client's shot origin: it must be near where the server thinks the player's eyes are.
        // 3 m tolerance covers NetworkTransform lag on a client-authoritative player.
        if (_camPivot != null && (origin - _camPivot.position).sqrMagnitude > 3f * 3f) return;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir = dir.normalized;

        _serverNextFireTime = Time.time + CurrentWeapon.SecondsPerShot;
        SetAmmo(_current, GetAmmo(_current) - 1);

        for (int i = 0; i < CurrentWeapon.pellets; i++)
        {
            Vector3 pelletDir = CurrentWeapon.pellets > 1
                ? (dir + Random.insideUnitSphere * 0.06f).normalized
                : dir;

            if (Physics.Raycast(origin, pelletDir, out RaycastHit hit, 600f,
                                _hitMask, QueryTriggerInteraction.Ignore))
            {
                var health = hit.collider.GetComponentInParent<Health>();
                if (health != null && !health.IsDead && health.netIdentity != netIdentity)
                {
                    float dmg = ComputeDamage(hit, origin);
                    float before = health.Current;
                    health.ServerTakeDamage(dmg, netIdentity);
                    if (health.Current < before) // no popup when friendly fire / match-over blocked it
                    SpawnPopup(hit.point, dmg, IsHeadshot(hit.collider));
                }
            }
        }

        var myScore = GetComponent<PlayerScore>();
        BotBrain.NotifyShot(origin, dir, myScore != null ? myScore.Team : -1, netIdentity);

        RpcFireFX(origin, dir);
    }

    [Command]
    void CmdReload()
    {
        if (CurrentWeapon == null) return;
        if (IsOwnerDead()) return;
        if (IsReloading) return;
        if (GetAmmo(_current) >= CurrentWeapon.magSize) return;

        _reloadEndTime = Time.time + CurrentWeapon.reloadTime;
        TargetPlayReloadSound(connectionToClient);
        Invoke(nameof(ServerFinishReload), CurrentWeapon.reloadTime);
    }

    [TargetRpc]
    void TargetPlayReloadSound(NetworkConnectionToClient target)
    {
        // Mirror the reload timer on the owning client, so IsReloading (HUD, ADS, fire gate)
        // is true there too. Before this only the server knew a reload was happening.
        if (CurrentWeapon != null) _reloadEndTime = Time.time + CurrentWeapon.reloadTime;

        if (_audio == null) return;
        if (CurrentWeapon == null || CurrentWeapon.reload == null) return;

        _audio.PlayOneShot(CurrentWeapon.reload);
    }

    [Server]
    void ServerFinishReload()
    {
        if (CurrentWeapon != null)
            SetAmmo(_current, CurrentWeapon.magSize);
    }

    [Command]
    void CmdSwitch(int index)
    {
        if (index < 0 || index >= _loadout.Length) return;
        if (_loadout[index] == null || index == _current) return;
        if (IsOwnerDead()) return;

        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f; // switching cancels the reload; otherwise firing stays blocked
        _current = index;
        _shotIndex = 0;
        _nextFireTime = Time.time + 0.25f;
    }

    [ClientRpc]
    void RpcFireFX(Vector3 origin, Vector3 dir)
    {
        if (isLocalPlayer) return;
        PlayShot(CurrentWeapon != null ? CurrentWeapon.fireDistant : null);
    }


    void OnWeaponChanged(int oldIndex, int newIndex)
    {
        _shotIndex = 0;
        _reloadEndTime = 0f;
    }

    float ComputeDamage(RaycastHit hit, Vector3 origin)
    {
        float dist = Vector3.Distance(origin, hit.point);
        float t = Mathf.InverseLerp(CurrentWeapon.falloffStart, CurrentWeapon.falloffEnd, dist);
        float dmg = CurrentWeapon.damage * Mathf.Lerp(1f, CurrentWeapon.minDamageScale, t);

        var hitbox = hit.collider.GetComponent<Hitbox>();
        if (hitbox != null)
            dmg *= hitbox.isHead ? CurrentWeapon.headMultiplier : hitbox.multiplier;

        return dmg;
    }

    Vector3 ApplySpread(Vector3 forward)
    {
        var w = CurrentWeapon;
        bool auto = w.fireMode == FireMode.Auto;
        float spreadDeg = _isAds ? w.adsSpread : w.hipSpread;

        // CS-style accuracy:
        // - running ruins accuracy (stand still / crouch / counter-strafe to hit)
        float movePenalty = _motor.Speed01 * w.moveSpreadAdd * (auto ? 3f : 2.5f);
        if (_motor.Speed01 < 0.12f) movePenalty = 0f;            // stopped = accurate
        spreadDeg += movePenalty;
        // - in the air: very inaccurate
        if (!_motor.IsGrounded) spreadDeg += 6f;
        // - spray bloom: each shot in a spray widens the cone (first shot is pinpoint)
        if (auto) spreadDeg += Mathf.Min(_shotIndex, 14) * (_isAds ? 0.06f : 0.12f);
        // - crouching steadies
        if (_motor.IsCrouching) spreadDeg *= 0.8f;

        float radius = Mathf.Tan(spreadDeg * Mathf.Deg2Rad);
        Vector2 r = Random.insideUnitCircle * radius;

        return (forward + _camPivot.right * r.x + _camPivot.up * r.y).normalized;
    }

    const float RecoilDifficulty = 1.55f;
    float _lastShotTime = -99f;

    // CS-style fixed spray pattern for automatic guns (degrees per shot, x = yaw, y = pitch up).
    // Shots 1-9: strong straight climb. 10-16: swing LEFT. 17-23: swing RIGHT. 24+: back LEFT.
    // Same every time, so it can be learned and pulled against. Tiny jitter keeps it from being robotic.
    static Vector2 SprayStep(int i)
    {
        float pitch, yaw;
        if (i < 1)       { pitch = 0.25f; yaw = 0f; }
        else if (i < 9)  { pitch = Mathf.Lerp(0.75f, 0.55f, (i - 1) / 8f); yaw = (i % 2 == 0 ? 0.04f : -0.03f); }
        else if (i < 16) { pitch = 0.12f; yaw = -0.42f; }
        else if (i < 23) { pitch = 0.05f; yaw =  0.48f; }
        else             { pitch = 0.08f; yaw = -0.40f; }
        return new Vector2(yaw, pitch);
    }

    void ApplyRecoil()
    {
        if (_look == null) return;
        var w = CurrentWeapon;
        bool auto = w.fireMode == FireMode.Auto;

        Vector2 kick;
        if (auto)
        {
            // Per-class strength of the shared spray shape.
            float k = w.weaponClass == WeaponClass.SMG ? 0.7f : w.weaponClass == WeaponClass.LMG ? 1.15f : 1f;
            kick = SprayStep(_shotIndex) * k;
            kick += new Vector2(Random.Range(-0.04f, 0.04f), Random.Range(-0.03f, 0.03f)); // tiny human jitter
        }
        else
        {
            var pattern = w.recoilPattern;
            if (pattern == null || pattern.Length == 0) return;
            kick = pattern[Mathf.Min(_shotIndex, pattern.Length - 1)] * w.recoilScale;
            kick.x += Random.Range(-0.5f, 0.5f) * Mathf.Abs(kick.y) * 0.3f;
        }

        if (_isAds) kick *= w.adsRecoilScale;
        if (_motor != null && _motor.IsCrouching) kick *= 0.9f;

        // Per class: how hard the camera punches (visual only) and how much of the climb settles back.
        float punch, recover;
        switch (w.weaponClass)
        {
            case WeaponClass.SMG:      punch = 0.4f;  recover = 0.6f;  break;
            case WeaponClass.AR:       punch = 0.55f; recover = 0.5f;  break;
            case WeaponClass.LMG:      punch = 0.65f; recover = 0.4f;  break;
            case WeaponClass.Pistol:   punch = 0.9f;  recover = 0.8f;  break;
            case WeaponClass.MR:       punch = 1.2f;  recover = 0.8f;  break;
            case WeaponClass.Shotgun:  punch = 2.2f;  recover = 0.95f; break;
            case WeaponClass.SR:
            case WeaponClass.OldRifle: punch = 2.6f;  recover = 0.95f; break;
            default:                   punch = 0.6f;  recover = 0.75f; break;
        }
        if (_isAds) punch *= 0.6f;

        // Global recoil difficulty: one knob for all guns.
        kick *= RecoilDifficulty;
        punch *= Mathf.Lerp(1f, RecoilDifficulty, 0.5f);
        // CS-style: nothing comes back on its own WHILE spraying (PlayerLook only recovers after you stop),
        // then the view resets almost fully - so you must pull down during the spray.
        recover = auto ? 0.9f : recover / RecoilDifficulty;

        _look.AddRecoil(kick, punch, recover);
        _shotIndex++;
    }

    // Popups were created on the server only (never network-spawned), so remote shooters
    // never saw their damage numbers. Now the shooter's own client draws them.
    [Server]
    void SpawnPopup(Vector3 worldPos, float damage, bool headshot)
    {
        if (!_showDamageNumbers) return;
        if (connectionToClient != null) TargetShowPopup(connectionToClient, worldPos, damage, headshot);
    }

    [TargetRpc]
    void TargetShowPopup(NetworkConnectionToClient target, Vector3 worldPos, float damage, bool headshot)
    {
        if (_damagePopupPrefab == null) return;
        var go = Instantiate(_damagePopupPrefab, worldPos + Vector3.up * _popupHeight, Quaternion.identity);
        go.GetComponent<DamagePopup>()?.Show(damage, headshot);
    }

    static bool IsHeadshot(Collider col)
    {
        var hb = col.GetComponent<Hitbox>();
        return hb != null && hb.isHead;
    }

}
