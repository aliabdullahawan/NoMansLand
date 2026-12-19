using System.Collections;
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


    // Fallback list when there is no WeaponCatalog (Resources/WeaponCatalog) yet.
    // Slot 0 of _loadout = chosen primary, slot 1 = chosen sidearm.
    [Header("Primary catalog (fallback)")]
    [SerializeField] WeaponData[] _primaries;

    [SyncVar(hook = nameof(OnPrimaryChanged))]
    int _primaryIndex;
    [SyncVar(hook = nameof(OnSidearmChanged))]
    int _sidearmIndex = -1;
    [SyncVar(hook = nameof(OnModsChanged))]
    string _primaryMods = "";
    [SyncVar(hook = nameof(OnModsChanged))]
    string _sidearmMods = "";

    public WeaponData[] Primaries
    {
        get
        {
            var cat = WeaponCatalog.I;
            return cat != null && cat.primaries != null && cat.primaries.Length > 0 ? cat.primaries : _primaries;
        }
    }
    public WeaponData[] Sidearms
    {
        get
        {
            var cat = WeaponCatalog.I;
            return cat != null && cat.sidearms != null && cat.sidearms.Length > 0 ? cat.sidearms : null;
        }
    }
    public int PrimaryIndex => _primaryIndex;
    public int SidearmIndex => _sidearmIndex;

    [SyncVar(hook = nameof(OnWeaponChanged))]
    int _current;

    readonly SyncList<int> _ammo = new SyncList<int>();
    readonly SyncList<int> _reserve = new SyncList<int>();     // spare rounds per slot (refilled on respawn and at supply crates)

    /// <summary>Local player only: rounds (both guns together) and whether a frag was added, after a supply crate.</summary>
    public static event System.Action<int, bool> LocalRestocked;

    float _nextFireTime;
    float _serverNextFireTime;
    float _reloadEndTime, _reloadDur = 1f;

    int _shotIndex;
    bool _isAds;
    float _adsBlend;

    readonly GunStats[] _stats = new GunStats[2];
    readonly AttachmentData[][] _mods = { new AttachmentData[Gunsmith.Slots], new AttachmentData[Gunsmith.Slots] };

    SoldierBody _body;
    ViewModel _vm;
    GrenadeThrower _nade;

    public WeaponData CurrentWeapon => _loadout[_current];
    public int CurrentAmmo => GetAmmo(_current);
    public int CurrentReserve => GetReserve(_current);
    public int AmmoFor(int slot) => GetAmmo(slot);
    public int ReserveFor(int slot) => GetReserve(slot);
    public int MagSizeFor(int slot) => slot >= 0 && slot < _loadout.Length ? MagOf(slot) : 0;
    public WeaponData[] Loadout => _loadout;
    public int CurrentIndex => _current;
    public Camera Cam => _camera;
    public float AdsBlend => _adsBlend;
    public GunStats CurrentStats => _stats[Mathf.Clamp(_current, 0, 1)];
    public GunStats StatsFor(int slot) => _stats[Mathf.Clamp(slot, 0, 1)];
    public string CurrentModsCode => _current == 0 ? _primaryMods : _sidearmMods;
    public string ModsCode(int slot) => slot == 0 ? _primaryMods : _sidearmMods;
    public AttachmentData[] ModsFor(int slot) => _mods[Mathf.Clamp(slot, 0, 1)];
    public float ReloadProgress => IsReloading ? Mathf.Clamp01(1f - (_reloadEndTime - Time.time) / Mathf.Max(0.1f, _reloadDur)) : 0f;

    public void CmdEquip(int index) { CmdSwitch(index); }

    void Awake()
    {
        _body = GetComponent<SoldierBody>();
        _vm = GetComponent<ViewModel>();
        _nade = GetComponent<GrenadeThrower>();
    }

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

    int GetReserve(int index)
    {
        if (index < 0 || index >= _reserve.Count) return 0;
        return _reserve[index];
    }

    [Server]
    void SetReserve(int index, int value)
    {
        if (index < 0 || index >= _reserve.Count) return;
        _reserve[index] = Mathf.Max(0, value);
    }

    // Spare rounds carried for a gun: whole magazines beyond the loaded one.
    int MaxReserveOf(int slot)
    {
        var w = slot >= 0 && slot < _loadout.Length ? _loadout[slot] : null;
        if (w == null) return 0;
        int mags = w.launcher || w.weaponClass == WeaponClass.Launcher ? 2
                 : w.weaponClass == WeaponClass.LMG ? 2
                 : w.weaponClass == WeaponClass.Shotgun || w.weaponClass == WeaponClass.SR || w.weaponClass == WeaponClass.OldRifle ? 5
                 : 4;
        return MagOf(slot) * mags;
    }

    void FillReserves()
    {
        while (_reserve.Count < _loadout.Length) _reserve.Add(0);
        for (int i = 0; i < _loadout.Length; i++) _reserve[i] = MaxReserveOf(i);
    }

    /// <summary>Server: a supply crate tops up the spare rounds of both guns (and one frag). False when nothing was missing.</summary>
    [Server]
    public bool ServerRestock()
    {
        if (IsOwnerDead()) return false;
        int added = 0;
        for (int i = 0; i < _loadout.Length && i < _reserve.Count; i++)
        {
            int give = MaxReserveOf(i) - GetReserve(i);
            if (give > 0) { SetReserve(i, GetReserve(i) + give); added += give; }
        }
        bool nade = _nade != null && _nade.ServerAddFrag();
        if (added <= 0 && !nade) return false;
        if (connectionToClient != null) TargetRestocked(connectionToClient, added, nade);
        return true;
    }

    [TargetRpc]
    void TargetRestocked(NetworkConnectionToClient target, int rounds, bool nade)
    {
        LocalRestocked?.Invoke(rounds, nade);
    }

    /// <summary>Server: set a gun's spare rounds (clamped to what it can carry); for game modes and the play test.</summary>
    [Server]
    public void ServerSetReserve(int slot, int value) => SetReserve(slot, Mathf.Min(value, MaxReserveOf(slot)));

    /// <summary>Server: set the rounds in a gun's magazine (clamped to the magazine); for the play test.</summary>
    [Server]
    public void ServerSetAmmo(int slot, int value) => SetAmmo(slot, Mathf.Clamp(value, 0, MagOf(slot)));

    /// <summary>Server: is anything missing that a supply crate would give?</summary>
    public bool NeedsSupplies()
    {
        for (int i = 0; i < _loadout.Length && i < _reserve.Count; i++) if (GetReserve(i) < MaxReserveOf(i)) return true;
        return _nade != null && _nade.CanTakeFrag;
    }

    public override void OnStartClient()
    {
        // late joiners: hooks don't fire for the initial values
        ApplyPrimary(_primaryIndex);
        ApplySidearm(_sidearmIndex);
        RefreshStats();
    }

    public override void OnStartLocalPlayer()
    {
        // Take the guns picked in the lobby / weapon menu, with the attachments saved in the gunsmith.
        var prim = Primaries;
        int p = prim != null && prim.Length > 0 ? Mathf.Clamp(RoomSettings.PrimaryIndex, 0, prim.Length - 1) : 0;
        var side = Sidearms;
        int s = side != null && side.Length > 0 ? Mathf.Clamp(RoomSettings.SidearmIndex, 0, side.Length - 1) : -1;
        string pm = prim != null && p < prim.Length ? Gunsmith.LoadSaved(prim[p]) : "";
        string sm = side != null && s >= 0 ? Gunsmith.LoadSaved(side[s]) : _loadout.Length > 1 ? Gunsmith.LoadSaved(_loadout[1]) : "";
        CmdSetLoadout(p, s, pm ?? "", sm ?? "");
    }

    void OnPrimaryChanged(int oldIdx, int newIdx) { ApplyPrimary(newIdx); RefreshStats(); }
    void OnSidearmChanged(int oldIdx, int newIdx) { ApplySidearm(newIdx); RefreshStats(); }
    void OnModsChanged(string oldV, string newV) => RefreshStats();

    void ApplyPrimary(int idx)
    {
        var list = Primaries;
        if (list == null || idx < 0 || idx >= list.Length || list[idx] == null) return;
        if (_loadout == null || _loadout.Length == 0) return;
        _loadout[0] = list[idx];
    }

    void ApplySidearm(int idx)
    {
        var list = Sidearms;
        if (list == null || idx < 0 || idx >= list.Length || list[idx] == null) return;
        if (_loadout == null || _loadout.Length < 2) return;
        _loadout[1] = list[idx];
    }

    void RefreshStats()
    {
        for (int i = 0; i < 2 && i < _loadout.Length; i++)
        {
            var m = Gunsmith.Parse(i == 0 ? _primaryMods : _sidearmMods);
            _mods[i] = m;
            _stats[i] = Gunsmith.Compute(_loadout[i], m);
        }
        if (_motor != null) _motor.SpeedMultiplier = CurrentWeapon != null ? Mathf.Lerp(1f, _stats[Mathf.Clamp(_current, 0, 1)].mobility, 1f) : 1f;
    }

    int MagOf(int slot) => _loadout[slot] != null ? Mathf.Max(1, _stats[slot].magSize > 0 ? _stats[slot].magSize : _loadout[slot].magSize) : 0;

    // Respawn: every weapon back to a full magazine, no reload running, primary in hand.
    [Server]
    public void ServerRefillOnRespawn()
    {
        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f;
        RefreshStats();
        for (int i = 0; i < _loadout.Length && i < _ammo.Count; i++)
            if (_loadout[i] != null) _ammo[i] = MagOf(i);
        FillReserves();
        _current = 0;
        _shotIndex = 0;
        if (_nade != null) _nade.ServerRefill();
        TargetRespawned(connectionToClient);
    }

    [TargetRpc]
    void TargetRespawned(NetworkConnectionToClient target)
    {
        _reloadEndTime = 0f;
        _shotIndex = 0;
        if (_look != null) _look.ResetRecoil();
    }

    // ------------------------------------------------------------------ loadout / gunsmith (local helpers)
    public void SelectPrimary(int idx)
    {
        var list = Primaries;
        if (list == null || idx < 0 || idx >= list.Length) return;
        RoomSettings.PrimaryIndex = idx;
        try { PlayerPrefs.SetInt("primaryGun", idx); } catch { }
        CmdSetPrimary(idx, Gunsmith.LoadSaved(list[idx]));
    }

    public void SelectSidearm(int idx)
    {
        var list = Sidearms;
        if (list == null || idx < 0 || idx >= list.Length) return;
        RoomSettings.SidearmIndex = idx;
        try { PlayerPrefs.SetInt("sidearmGun", idx); } catch { }
        CmdSetSidearm(idx, Gunsmith.LoadSaved(list[idx]));
    }

    // Gunsmith "apply": saves the build for that gun and fits it now.
    public void ApplyMods(int slot, AttachmentData[] mods)
    {
        slot = Mathf.Clamp(slot, 0, 1);
        var w = _loadout[slot];
        Gunsmith.Save(w, mods);
        CmdSetMods(slot, Gunsmith.Sanitize(w, Gunsmith.Encode(mods)));
    }

    [Command]
    void CmdSetLoadout(int primary, int sidearm, string primaryMods, string sidearmMods)
    {
        var list = Primaries;
        if (list != null && primary >= 0 && primary < list.Length && list[primary] != null)
        {
            _primaryIndex = primary;
            ApplyPrimary(primary);
        }
        var sl = Sidearms;
        if (sl != null && sidearm >= 0 && sidearm < sl.Length && sl[sidearm] != null)
        {
            _sidearmIndex = sidearm;
            ApplySidearm(sidearm);
        }
        _primaryMods = Gunsmith.Sanitize(_loadout[0], primaryMods);
        if (_loadout.Length > 1) _sidearmMods = Gunsmith.Sanitize(_loadout[1], sidearmMods);
        RefreshStats();
        for (int i = 0; i < _loadout.Length && i < _ammo.Count; i++)
            if (_loadout[i] != null) _ammo[i] = MagOf(i);
        FillReserves();
    }

    // Swap the primary (slot 0) for any gun in the catalog.
    [Command]
    public void CmdSetPrimary(int idx, string mods)
    {
        var list = Primaries;
        if (list == null || idx < 0 || idx >= list.Length || list[idx] == null) return;
        if (IsOwnerDead()) return;

        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f;
        _primaryIndex = idx;
        ApplyPrimary(idx);                 // server copy (hook also runs on host)
        _primaryMods = Gunsmith.Sanitize(list[idx], mods);
        RefreshStats();
        SetAmmo(0, MagOf(0));
        SetReserve(0, MaxReserveOf(0));
        _current = 0;                      // equip the new gun
        _shotIndex = 0;
    }

    [Command]
    public void CmdSetSidearm(int idx, string mods)
    {
        var list = Sidearms;
        if (list == null || idx < 0 || idx >= list.Length || list[idx] == null) return;
        if (IsOwnerDead()) return;
        CancelInvoke(nameof(ServerFinishReload));
        _reloadEndTime = 0f;
        _sidearmIndex = idx;
        ApplySidearm(idx);
        _sidearmMods = Gunsmith.Sanitize(list[idx], mods);
        RefreshStats();
        SetAmmo(1, MagOf(1));
        SetReserve(1, MaxReserveOf(1));
        _current = 1;
        _shotIndex = 0;
    }

    [Command]
    void CmdSetMods(int slot, string mods)
    {
        slot = Mathf.Clamp(slot, 0, 1);
        if (slot >= _loadout.Length || _loadout[slot] == null) return;
        string clean = Gunsmith.Sanitize(_loadout[slot], mods);
        if (slot == 0) _primaryMods = clean; else _sidearmMods = clean;
        RefreshStats();
        if (slot == _current) { CancelInvoke(nameof(ServerFinishReload)); _reloadEndTime = 0f; }
        SetAmmo(slot, Mathf.Min(GetAmmo(slot), MagOf(slot)));
        SetReserve(slot, Mathf.Min(GetReserve(slot), MaxReserveOf(slot)));
    }

    public override void OnStartServer()
    {
        _ammo.Clear(); _reserve.Clear();
        RefreshStats();
        for (int i = 0; i < _loadout.Length; i++)
            _ammo.Add(_loadout[i] != null ? MagOf(i) : 0);
        FillReserves();
    }



    public int CurrentMagSize => CurrentWeapon != null ? MagOf(Mathf.Clamp(_current, 0, 1)) : 0;
    public bool IsReloading => Time.time < _reloadEndTime;
    public bool IsAds => _isAds;
    /// <summary>Local player: nothing in the hands (key 3 / the HANDS slot). No firing, aiming or reloading; the
    /// fastest walk. A gun key, the swap button or a grenade takes something in hand again.</summary>
    public bool Hands { get; private set; }
    public void SetHands(bool on) { if (Hands == on) return; Hands = on; GameInput.ResetToggles(true, false); ApplyCarry(); }

    /// <summary>What you carry slows you (share of full speed): hands / a grenade 1, pistol 0.95, rifles, SMGs and
    /// machine guns 0.93, shotguns 0.92, sniper rifles 0.90. The rifle is the old normal speed.</summary>
    public static float CarryOf(WeaponData w)
    {
        if (w == null) return 1f;
        switch (w.weaponClass)
        {
            case WeaponClass.Pistol: return 0.95f;
            case WeaponClass.Shotgun: return 0.92f;
            case WeaponClass.SR: return 0.90f;
            default: return 0.93f;
        }
    }
    void ApplyCarry()
    {
        if (_motor == null) return;
        bool empty = Hands || (_nade != null && _nade.Active);
        _motor.Carry = (empty ? 1f : CarryOf(CurrentWeapon)) / 0.93f;
    }



    void Update()
    {
        if (!isLocalPlayer) return;
        if (CurrentWeapon == null) return;

        bool nade = _nade != null && _nade.Active;
        if (Hands && _motor != null && _motor.IsDead) Hands = false;          // a new life starts with the gun
        ApplyCarry();
        if ((_motor != null && _motor.IsDead) || nade || Hands)
        {
            if (_isAds || _adsBlend > 0f)
            {
                _isAds = false;
                _adsBlend = 0f;
                if (_camera != null) _camera.fieldOfView = _defaultFov;
            }
            if ((nade || Hands) && GameInput.Captured) HandleSwitch();
            if (Hands && _motor != null) _motor.SprintBlocked = false;
            return;
        }

        // Cursor free = a menu is open; don't aim or fire while clicking UI.
        if (!GameInput.Captured) { if (_motor != null) _motor.SprintBlocked = false; return; }

        // firing or aiming while sprinting: drop to a walk at once and shoot / aim (sprint resumes on release)
        if (_motor != null) _motor.SprintBlocked = TestHoldAds || (GameInput.Live && (GameInput.Held(Act.Fire) || GameInput.AimHeld));

        HandleAds();
        if (PlayerMotor.TestNoInput) return;       // play test: no keys or clicks from other windows
        HandleSwitch();
        HandleReload();
        HandleFire();
    }


    void HandleAds()
    {
        var st = CurrentStats;
        if (_defaultFov != GameSettings.Data.fov && !_isAds) { _defaultFov = GameSettings.Data.fov; if (_camera != null && _adsBlend <= 0f) _camera.fieldOfView = _defaultFov; }
        bool wantAds = (TestHoldAds || (GameInput.Live && GameInput.AimHeld))
                       && !_motor.IsSprinting
                       && !IsReloading;

        _isAds = wantAds;
        float target = _isAds ? 1f : 0f;
        _adsBlend = Mathf.MoveTowards(_adsBlend, target,
            Time.deltaTime / Mathf.Max(0.01f, st.adsTime > 0f ? st.adsTime : CurrentWeapon.adsTime));

        if (_camera != null)
        {
            // magnified scopes zoom inside the scope only (picture-in-picture); the screen around it barely zooms
            float fov = PipScope ? Mathf.Max(AdsFov, _defaultFov * 0.88f) : AdsFov;
            _camera.fieldOfView = Mathf.Lerp(_defaultFov, fov, _adsBlend);
        }

        // mouse look slows down with the zoom you look through (the scope's magnification, or the narrower aim view of
        // open sights), so the reticle crosses a target about as fast as the hip cross-hair does
        float zoom = Mathf.Max(1f, _defaultFov / Mathf.Max(1f, AdsFov));
        float full = PipScope ? Mathf.Pow(zoom, -AdsLookPower)
                              : Mathf.Tan(Mathf.Min(AdsFov, _defaultFov) * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(_defaultFov * 0.5f * Mathf.Deg2Rad);
        // and the player's own aim speed for this zoom (Settings: 1x for red dots and iron sights, 2x .. 8x for scopes)
        float mine = GameSettings.AdsLook(PipScope ? zoom : 1f);
        LookScale = Mathf.Lerp(1f, Mathf.Clamp(full, 0.08f, 1f) * mine, _adsBlend);
    }

    /// <summary>Mouse look multiplier for the current aim (1 at the hip).</summary>
    public float LookScale { get; private set; } = 1f;
    /// <summary>Scoped look speed = (1 / magnification) ^ this (1 = exact, lower = a little quicker at high zoom).</summary>
    public static float AdsLookPower = 0.9f;
    /// <summary>Settings > Game: damage numbers over the target.</summary>
    public static bool ShowDamageNumbers = true;

    /// <summary>Set each frame by the view model when the fitted sight is a magnified scope.</summary>
    [System.NonSerialized] public bool PipScope;
    /// <summary>Editor smoke test only: holds aim-down-sights without a mouse.</summary>
    public static bool TestHoldAds;
    public float DefaultFov => _defaultFov;
    /// <summary>Aim-down-sights field of view of the current weapon + mods (the scope's zoom for scopes).</summary>
    public float AdsFov => CurrentWeapon == null ? _defaultFov : CurrentStats.adsFov > 1f ? CurrentStats.adsFov : CurrentWeapon.adsFov;

    void HandleSwitch()
    {
        if (!GameInput.Live) return;
        if (GameInput.Pressed(Act.Hands) && !Hands) { SetHands(true); return; }
        if (GameInput.Pressed(Act.Primary)) { if (Hands) SetHands(false); if (_current != 0) CmdSwitch(0); GameInput.ResetToggles(true, false); }
        if (GameInput.Pressed(Act.Sidearm)) { if (Hands) SetHands(false); if (_current != 1) CmdSwitch(1); GameInput.ResetToggles(true, false); }
        if (GameInput.Pressed(Act.NextWeapon) && !(_nade != null && _nade.Active))
        {
            if (Hands) SetHands(false);                           // from empty hands: the gun you had
            else CmdSwitch(_current == 0 ? 1 : 0);
            GameInput.ResetToggles(true, false);
        }
    }

    void HandleReload()
    {
        if (!GameInput.Live || !GameInput.Pressed(Act.Reload)) return;
        // on a controller Reload and Use share a button: next to a door or zip line it uses, not reloads
        if (GameInput.SameButton(Act.Reload, Act.Interact) && (DoorSystem.Focused || (_motor != null && _motor.CanUse))) return;
        if (CurrentReserve <= 0 || CurrentAmmo >= CurrentMagSize || IsReloading) return;   // nothing to load
        CmdReload();
    }

    void HandleFire()
    {

        if (!GameInput.Live || !Match.Live) return;        // warm-up / flyover / count: no shooting
        bool pressed = GameInput.Pressed(Act.Fire);
        bool wantFire = CurrentWeapon.fireMode == FireMode.Auto ? GameInput.Held(Act.Fire) : pressed;

        if (!wantFire) return;
        if (Time.time < _nextFireTime) return;
        if (IsReloading) return;
        if (_motor.IsSprinting) return;
        if (CurrentAmmo <= 0)
        {
            if (CurrentReserve > 0) { if (_autoReload && GameSettings.Data.autoReload) CmdReload(); }
            else if (pressed) { CombatFX.DryFire(); _nextFireTime = Time.time + 0.25f; }   // empty: click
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
        int seed = Random.Range(1, int.MaxValue);
        ApplyRecoil();

        CmdFire(origin, dir, seed);
        // instant feedback on this screen (the server result arrives a moment later)
        CombatFX.Shot(CurrentWeapon, CurrentStats, _vm != null ? _vm.Gun : null, _camPivot, origin, dir, true, true, transform, seed);
        if (_vm != null) _vm.OnFired();
        if (_body != null) _body.Shot();
        GameInput.Rumble(0.18f + CurrentWeapon.damage * 0.004f, 0.45f, 0.06f);
    }


    bool IsOwnerDead()
    {
        return _motor != null && _motor.IsDead;
    }


    [Command]
    void CmdFire(Vector3 origin, Vector3 dir, int seed)
    {
        var w = CurrentWeapon;
        if (w == null) return;
        if (IsOwnerDead()) return;
        if (!Match.Live) return;
        if (GetAmmo(_current) <= 0) return;
        if (Time.time < _serverNextFireTime) return;
        if (IsReloading) return;

        // Don't trust the client's shot origin: it must be near where the server thinks the player's eyes are.
        // 3 m tolerance covers NetworkTransform lag on a client-authoritative player.
        if (_camPivot != null && (origin - _camPivot.position).sqrMagnitude > 3f * 3f) return;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir = dir.normalized;

        _serverNextFireTime = Time.time + w.SecondsPerShot * 0.9f;
        SetAmmo(_current, GetAmmo(_current) - 1);

        if (w.launcher)
        {
            ServerLaunch(w, origin + dir * 0.9f, dir);
        }
        else
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < w.pellets; i++)
            {
                Vector3 pelletDir = w.pellets > 1 ? CombatFX.PelletDir(dir, rng) : dir;

                if (Physics.Raycast(origin, pelletDir, out RaycastHit hit, 600f,
                                    _hitMask & ~(1 << 2), QueryTriggerInteraction.Ignore)) // never hit invisible sector walls
                {
                    var health = hit.collider.GetComponentInParent<Health>();
                    if (health != null && !health.IsDead && health.netIdentity != netIdentity)
                    {
                        float dmg = ComputeDamage(hit, origin);
                        float before = health.Current;
                        health.ServerTakeDamage(dmg, netIdentity, false, IsHeadshot(hit.collider));
                        if (health.Current < before) // no popup when friendly fire / match-over blocked it
                            SpawnPopup(hit.point, dmg, IsHeadshot(hit.collider));
                    }
                }
            }
        }

        var myScore = GetComponent<PlayerScore>();
        BotBrain.NotifyShot(origin, dir, myScore != null ? myScore.Team : -1, netIdentity);

        RpcFireFX(origin, dir, seed);
    }

    // ------------------------------------------------------------------ launcher
    [Server]
    void ServerLaunch(WeaponData w, Vector3 origin, Vector3 dir)
    {
        Vector3 vel = dir * Mathf.Clamp(w.muzzleVelocity, 15f, 90f);
        int id = Explosives.NewId();
        RpcLaunch(id, origin, vel);
        var who = netIdentity;
        float radius = w.blastRadius, dmg = w.blastDamage;
        StartCoroutine(Explosives.ServerFlight(origin, vel, true, 6f, transform, p =>
        {
            RpcBlast(id, p, radius);
            Explosives.ServerBlast(p, radius, dmg, who);
        }));
    }

    [ClientRpc]
    void RpcLaunch(int id, Vector3 origin, Vector3 vel)
    {
        if (!isLocalPlayer) MiniMap.Fired(this);
        var cat = WeaponCatalog.I;
        GameObject model = cat != null ? (cat.launcherRound != null ? cat.launcherRound : cat.grenadeModel) : null;
        ProjectileView.Spawn(id, model, origin, vel, true, 6f, transform);
    }

    [ClientRpc]
    void RpcBlast(int id, Vector3 pos, float radius)
    {
        ProjectileView.Remove(id);
        CombatFX.Explosion(pos, radius, true);
    }

    // ------------------------------------------------------------------ reload
    [Command]
    void CmdReload()
    {
        if (CurrentWeapon == null) return;
        if (IsOwnerDead()) return;
        if (IsReloading) return;
        if (GetAmmo(_current) >= CurrentMagSize) return;
        if (GetReserve(_current) <= 0) return;           // no spare rounds left

        float t = CurrentStats.reloadTime > 0f ? CurrentStats.reloadTime : CurrentWeapon.reloadTime;
        _reloadEndTime = Time.time + t; _reloadDur = t;
        RpcReload(t);
        Invoke(nameof(ServerFinishReload), t);
    }

    // Everyone: the soldier plays the reload; the owner mirrors the timer (HUD, ADS, fire gate) and hears it up close.
    [ClientRpc]
    void RpcReload(float duration)
    {
        if (isLocalPlayer || !isServer) { _reloadEndTime = Time.time + duration; _reloadDur = duration; }
        if (_body != null) _body.Reload(duration);
        var w = CurrentWeapon;
        if (w == null) return;
        StartCoroutine(ReloadSounds(w, duration, isLocalPlayer));
    }

    IEnumerator ReloadSounds(WeaponData w, float duration, bool local)
    {
        var steps = w.reloadSteps;
        if (steps == null || steps.Length == 0)
        {
            if (w.reload != null) { if (local) CombatFX.Play2D(w.reload, 0.8f); else CombatFX.PlayAt(w.reload, transform.position + Vector3.up * 1.2f, 0.7f, 1f, 2f, 25f); }
            yield break;
        }
        float[] at = ReloadTimes(steps.Length);
        float start = Time.time;
        for (int i = 0; i < steps.Length; i++)
        {
            while (Time.time - start < at[i] * duration) yield return null;
            if (!IsReloading && i > 0) yield break;   // cancelled by a switch
            if (steps[i] == null) continue;
            if (local) CombatFX.Play2D(steps[i], 0.8f);
            else CombatFX.PlayAt(steps[i], transform.position + Vector3.up * 1.2f, 0.7f, 1f, 2f, 25f);
        }
    }

    // mag out early, new mag in around the middle, charge at the end (matches the view model)
    static float[] ReloadTimes(int n)
    {
        var t = new float[n];
        if (n == 1) { t[0] = 0.15f; return t; }
        if (n == 2) { t[0] = 0.18f; t[1] = 0.6f; return t; }
        if (n == 3) { t[0] = 0.18f; t[1] = 0.6f; t[2] = 0.84f; return t; }
        for (int i = 0; i < n; i++) t[i] = Mathf.Lerp(0.12f, 0.86f, i / (float)(n - 1));
        return t;
    }

    [Server]
    void ServerFinishReload()
    {
        if (CurrentWeapon == null) return;
        int take = Mathf.Min(CurrentMagSize - GetAmmo(_current), GetReserve(_current));
        if (take <= 0) return;
        SetAmmo(_current, GetAmmo(_current) + take);
        SetReserve(_current, GetReserve(_current) - take);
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

    [ClientRpc(channel = Channels.Unreliable)]
    void RpcFireFX(Vector3 origin, Vector3 dir, int seed)
    {
        if (isLocalPlayer) return;
        MiniMap.Fired(this);
        var w = CurrentWeapon;
        if (w == null) return;
        CombatFX.Shot(w, CurrentStats, _body != null ? _body.Gun : null, _body != null ? _body.Muzzle : transform, origin, dir, false, false, transform, seed);
        if (_body != null) _body.Shot();
    }


    void OnWeaponChanged(int oldIndex, int newIndex)
    {
        _shotIndex = 0;
        _reloadEndTime = 0f;
        _nextFireTime = Mathf.Max(_nextFireTime, Time.time + 0.3f);
        if (_motor != null) _motor.SpeedMultiplier = _stats[Mathf.Clamp(newIndex, 0, 1)].mobility > 0f ? _stats[Mathf.Clamp(newIndex, 0, 1)].mobility : 1f;
    }

    float ComputeDamage(RaycastHit hit, Vector3 origin)
    {
        var st = CurrentStats;
        float dist = Vector3.Distance(origin, hit.point);
        float t = Mathf.InverseLerp(st.falloffStart, Mathf.Max(st.falloffStart + 1f, st.falloffEnd), dist);
        float dmg = CurrentWeapon.damage * Mathf.Lerp(1f, CurrentWeapon.minDamageScale, t);

        var hitbox = hit.collider.GetComponent<Hitbox>();
        if (hitbox != null)
            dmg *= hitbox.isHead ? CurrentWeapon.headMultiplier : hitbox.multiplier;

        return dmg;
    }

    Vector3 ApplySpread(Vector3 forward)
    {
        float radius = Mathf.Tan(CurrentSpreadDeg * Mathf.Deg2Rad);
        Vector2 r = Random.insideUnitCircle * radius;
        return (forward + _camPivot.right * r.x + _camPivot.up * r.y).normalized;
    }

    // The cone a shot fired now would use (degrees). The crosshair opens and closes with it.
    public float CurrentSpreadDeg
    {
        get
        {
            var w = CurrentWeapon;
            if (w == null || _motor == null) return 0f;
            return SpreadDeg(w, CurrentStats);
        }
    }

    public float CameraFov => _camera != null ? _camera.fieldOfView : _defaultFov;

    /// <summary>Accuracy lost (share of the reference cone) when walking while aiming down sights.</summary>
    public static float AdsMovePenalty = 0.05f;

    float SpreadDeg(WeaponData w, GunStats st)
    {
        bool auto = w.fireMode == FireMode.Auto;
        float spreadDeg = _isAds ? st.adsSpread : st.hipSpread;

        float move = _motor.Speed01 < 0.12f ? 0f : _motor.Speed01;   // stopped = accurate
        float kick = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(st.recoil));
        if (_isAds)
        {
            // aimed: walking costs about 5 accuracy points (95 -> 90 %, 90 -> 85 %, 85 -> 80 %), a shotgun 10 % of its cone
            float walk = Mathf.InverseLerp(0.12f, 0.62f, move);
            spreadDeg += walk * (w.weaponClass == WeaponClass.Shotgun ? st.hipSpread * 0.1f : AdsMovePenalty * WeaponData.AdsReferenceCone);
            // long sprays open the aimed cone a little (at most ~13 points after 10 shots)
            if (auto) spreadDeg += Mathf.Min(_shotIndex, 10) * 0.02f * kick;
        }
        else
        {
            // CS-style hip fire: running ruins accuracy (stand still / crouch / counter-strafe to hit)
            spreadDeg += move * st.moveSpread * (auto ? 3f : 2.5f);
            // spray bloom: each shot in a spray widens the cone (first shot is pinpoint)
            if (auto) spreadDeg += Mathf.Min(_shotIndex, 14) * 0.12f * kick;
        }
        // in the air: very inaccurate
        if (!_motor.IsGrounded) spreadDeg += 6f;
        // - crouching steadies (a bipod even more)
        if (_motor.IsCrouching) spreadDeg *= st.bipod ? 0.6f : 0.8f;
        return spreadDeg;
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
        var st = CurrentStats;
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
            if (pattern == null || pattern.Length == 0) pattern = DefaultPattern(w);
            kick = pattern[Mathf.Min(_shotIndex, pattern.Length - 1)] * w.recoilScale;
            kick.x += Random.Range(-0.5f, 0.5f) * Mathf.Abs(kick.y) * 0.3f;
        }

        kick *= st.recoil > 0f ? st.recoil : 1f;
        if (_isAds) kick *= w.adsRecoilScale;
        if (_motor != null && _motor.IsCrouching) kick *= st.bipod ? 0.55f : 0.9f;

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
            case WeaponClass.Launcher: punch = 2.8f;  recover = 0.95f; break;
            case WeaponClass.SR:
            case WeaponClass.OldRifle: punch = 2.6f;  recover = 0.95f; break;
            default:                   punch = 0.6f;  recover = 0.75f; break;
        }
        if (_isAds) punch *= 0.6f;
        punch *= Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(st.recoil));

        // Global recoil difficulty: one knob for all guns.
        kick *= RecoilDifficulty;
        punch *= Mathf.Lerp(1f, RecoilDifficulty, 0.5f);
        // CS-style: nothing comes back on its own WHILE spraying (PlayerLook only recovers after you stop),
        // then the view resets almost fully - so you must pull down during the spray.
        recover = auto ? 0.9f : recover / RecoilDifficulty;

        _look.AddRecoil(kick, punch, recover);
        _shotIndex++;
    }

    static Vector2[] DefaultPattern(WeaponData w)
    {
        float up = w.weaponClass == WeaponClass.Shotgun ? 2.4f : w.weaponClass == WeaponClass.SR || w.weaponClass == WeaponClass.OldRifle ? 3f
                 : w.weaponClass == WeaponClass.Launcher ? 3.5f : w.IsPistol ? 1.1f : 1.4f;
        return new[] { new Vector2(0f, up), new Vector2(0.1f, up * 1.1f), new Vector2(-0.15f, up * 1.2f) };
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
        if (!ShowDamageNumbers) return;
        var go = Instantiate(_damagePopupPrefab, worldPos + Vector3.up * _popupHeight, Quaternion.identity);
        go.GetComponent<DamagePopup>()?.Show(damage, headshot);
    }

    static bool IsHeadshot(Collider col)
    {
        var hb = col.GetComponent<Hitbox>();
        return hb != null && hb.isHead;
    }

}
