using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// First-person gun for the local player, drawn by the world camera together with the player's own body (true first
// person: SoldierBody shows the body without the head and IKs both hands onto this gun). The rifle's stock sits in the
// right shoulder; aiming lines the sight / optic up with the eye. Close to a wall the gun is pulled back and up instead
// of clipping through. All motion is procedural: sway with the mouse, walk bob, sprint carry, kick per shot, reload
// (gun cants, the magazine drops out and comes back), equip raise, and the grenade in hand while [4] is held.
[DefaultExecutionOrder(950)]
public class ViewModel : MonoBehaviour
{
    public static readonly Vector3 HipRifle = new Vector3(0.13f, -0.175f, 0.30f);
    public static Vector3 HipPistol = new Vector3(0.085f, -0.15f, 0.31f);
    /// <summary>Settings > Game > Weapon Bob (0..1).</summary>
    public static float BobScale = 1f;
    /// <summary>Pistols: eye to the rear sight when aimed (irons / pistol dot). Close enough that the pistol reads
    /// clearly over the hands (about what BF / COD / Tarkov show), the arms bent a little.</summary>
    public static float PistolIronEye = 0.27f, PistolDotEye = 0.25f;
    /// <summary>Right shoulder pocket in camera space: where a rifle's butt sits at the hip.</summary>
    public static Vector3 ShoulderPocket = new Vector3(0.155f, -0.215f, -0.03f);
    /// <summary>Aimed, the right-hand grip is at least this far in front of the eye (keeps the sleeve out of view).</summary>
    public static float AdsMinGrip = 0.17f;
    public static float AdsLowGrip = 0.11f;

    NetworkIdentity _id; WeaponController _wc; PlayerMotor _motor; GrenadeThrower _nade; Health _health; SoldierBody _body;
    FirstPersonArms _arms; GameObject _armsPrefab; bool _armsChecked;
    Camera _main;
    ScopeOverlay _scope;
    Transform _holder;
    GunModel _gun; GameObject _gunPrefab; string _gunMods; WeaponData _gunData; bool _gunCapTop;
    GameObject _grenade;
    bool _setup;
    float _wall;   // 0..1 how far the gun is pulled back from a wall

    float _equipT = 1f, _sprint01, _bobPhase, _lastFire = -99f, _grenadeW;
    Vector3 _swayRot, _swayVel, _recoilPos, _recoilPosVel, _recoilRot, _recoilRotVel;

    public GunModel Gun => _gun;
    public Camera Overlay => _main;
    public Transform Grenade => _grenade != null && _grenade.activeInHierarchy ? _grenade.transform : null;
    /// <summary>The first-person arms are holding the gun (the body's own arms are hidden in first person).</summary>
    public bool HasArms => _arms != null && _arms.gameObject.activeSelf;

    // free hands (camera space): the left hand low and out of view while the right one holds a grenade
    // empty hands: both hands lowered, out of the picture
    static readonly HandGrip.Frame RightLow = new HandGrip.Frame(new Vector3(0.16f, -0.42f, 0.22f), HandGrip.Hand(new Vector3(-0.1f, 0.2f, 1f), Vector3.left));
    static readonly HandGrip.Frame LeftLow = new HandGrip.Frame(new Vector3(-0.16f, -0.42f, 0.22f), HandGrip.Hand(new Vector3(0.1f, 0.2f, 1f), Vector3.right));

    public static float HipPitchUp = 3.5f;   // degrees

    void Awake()
    {
        _id = GetComponent<NetworkIdentity>(); _wc = GetComponent<WeaponController>(); _motor = GetComponent<PlayerMotor>();
        _nade = GetComponent<GrenadeThrower>(); _health = GetComponent<Health>(); _body = GetComponent<SoldierBody>();
    }

    void Setup()
    {
        _setup = true;
        _main = _wc != null && _wc.Cam != null ? _wc.Cam : GetComponentInChildren<Camera>(true);
        if (_main == null) return;
        // one camera draws the world, the player's body and the gun (so hands wrap the gun correctly)
        _main.cullingMask |= 1 << CombatFX.ViewLayer;
        _main.nearClipPlane = 0.03f;

        _holder = new GameObject("ViewModel").transform;
        _holder.SetParent(_main.transform, false);
    }

    /// <summary>
    /// Gun pose in camera space without the procedural extras: hip (rifle butt in the shoulder pocket, pistol held
    /// out) blended into aim-down-sights (sight / optic eye on the camera axis). Shared with the armory showcase.
    /// </summary>
    /// <summary>Screen height share of the scope picture (above 2x / 2x) and how much closer 1x sights come (1.1 = 10 % bigger).</summary>
    public static float ScopeFill = 0.85f, ScopeFill2x = 0.72f, DotCloser = 1.1f;
    /// <summary>Tube red dots: share of the screen height the view through the tube takes when aimed.</summary>
    public static float TubeFill = 0.56f;
    /// <summary>Camera field of view while aiming a magnified scope (default 60 x 0.88, see WeaponController).</summary>
    public const float PipFov = 52.8f;

    public static void BasePose(GunModel gun, bool pistol, float ads, out Vector3 pos, out Quaternion rot, out Vector3 gripL, out Quaternion baseRot, float adsFov = 50f)
    {
        Transform gt = gun.transform;
        gripL = gun.grip != null ? gt.InverseTransformPoint(gun.grip.position) : Vector3.zero;
        Vector3 stockL = gun.stock != null ? gt.InverseTransformPoint(gun.stock.position) : gripL + new Vector3(0f, 0.03f, -0.22f);
        Quaternion hipRot = pistol ? Quaternion.Euler(0.5f, -1f, 0f) : Quaternion.Euler(2.5f, -4f, -3f);
        Vector3 hipPos = pistol ? HipPistol - hipRot * gripL : ShoulderPocket - hipRot * stockL;

        Transform eye = gun.Eye;
        Vector3 eyeL = eye != null ? gt.InverseTransformPoint(eye.position) : gripL + new Vector3(0f, 0.08f, 0f);
        Quaternion eyeRotL = eye != null ? Quaternion.Inverse(gt.rotation) * eye.rotation : Quaternion.identity;
        Quaternion adsRot = Quaternion.Inverse(eyeRotL);
        bool scope = gun.SightKind == ScopeOverlay.Kind.Scope;
        float eyeDist;
        if (scope)
        {
            // magnified: the eyepiece comes up to the eye until the scope picture fills ScopeFill of the screen height
            // (85 % above 2x, 72 % for 2x sights); the camera looks through the scope at PipFov (WeaponController)
            float fill = gun.Magnification > 2.4f ? ScopeFill : ScopeFill2x;
            // built-in scopes: their eyecup reaches behind the sight point, keep the eye clear of it
            float minDist = gun.Optic == null ? 0.075f : 0.045f;
            eyeDist = Mathf.Clamp(gun.LensRadius / (fill * Mathf.Tan(PipFov * 0.5f * Mathf.Deg2Rad)), minDist, 0.14f);
        }
        else if (gun.TubeDepth > 0f && !pistol)
        {
            // tube red dot: the eye stays back from the tube until its rear opening is TubeFill of the screen height
            float rear = gun.LensRadius * 1.08f / (TubeFill * Mathf.Tan(Mathf.Clamp(adsFov, 20f, 90f) * 0.5f * Mathf.Deg2Rad));
            eyeDist = Mathf.Clamp(gun.TubeDepth + rear, 0.09f, 0.2f);
        }
        else eyeDist = gun.ReflexSight ? (pistol ? PistolDotEye : 0.12f / DotCloser) : pistol ? PistolIronEye : 0.14f;
        // the gun slides forward along the sight line until the grip hand is clear of the eye; a grip far below the
        // sight line (tall optics, scopes on high mounts) is out of view anyway and keeps the normal eye relief
        Vector3 gripC = adsRot * (gripL - eyeL);
        if (gripC.y > -AdsLowGrip) eyeDist += Mathf.Max(0f, AdsMinGrip - (eyeDist + gripC.z));
        Vector3 adsPos = new Vector3(0f, 0f, eyeDist) - adsRot * eyeL;

        float e = Mathf.SmoothStep(0f, 1f, ads);
        pos = Vector3.Lerp(hipPos, adsPos, e);
        rot = Quaternion.Slerp(hipRot, adsRot, e);
        baseRot = rot;
    }

    void OnDestroy()
    {
        if (_scope != null) Destroy(_scope.gameObject);
    }

    void EnsureGun()
    {
        var w = _wc != null ? _wc.CurrentWeapon : null;
        var prefab = w != null ? (w.viewModel != null ? w.viewModel : w.Gun) : null;
        string mods = _wc != null ? _wc.CurrentModsCode : "";
        if (prefab == _gunPrefab && mods == _gunMods && _gun != null)
        {
            // graphics level changed during the match: full detail at ULTRA and up, capped below
            if (_gunCapTop != GraphicsLevels.Top) { _gunCapTop = GraphicsLevels.Top; _gun.CapDetail(_gunCapTop ? -1 : GraphicsLevels.Mobile ? 15000 : 30000); }
            return;
        }
        bool newGun = prefab != _gunPrefab;
        if (_gun != null) Destroy(_gun.gameObject);
        _gun = null; _gunPrefab = prefab; _gunMods = mods; _gunData = w;
        if (prefab == null) return;
        var go = Instantiate(prefab, _holder);
        go.name = "FP_" + prefab.name;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        _gun = go.GetComponent<GunModel>();
        if (_gun == null) { Destroy(go); return; }
        _gun.Fit(Gunsmith.Parse(mods));
        _gun.CapDetail(GraphicsLevels.Top ? -1 : GraphicsLevels.Mobile ? 15000 : 30000);   // close-up: Unity would always draw the full mesh; ULTRA and up: full detail
        _gunCapTop = GraphicsLevels.Top;
        _gun.SetLayer(CombatFX.ViewLayer);
        foreach (var lr in _gun.Lenses) if (lr != null) lr.enabled = false;   // the sight picture replaces the glass
        _gun.SetShadows(ShadowCastingMode.Off);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.receiveShadows = false;
        if (newGun)
        {
            _equipT = 0f;
            if (w.equip != null) CombatFX.Play2D(w.equip, 0.6f);
        }
    }

    // the player's own soldier's sleeves and gloves (or a team-mate's when that model has no finger bones)
    void EnsureArms()
    {
        var cat = WeaponCatalog.I;
        if (cat == null || _holder == null) return;
        var want = cat.FpArms(_body != null ? _body.ModelPrefab : null, _body != null ? _body.TeamIndex : 0);
        if (_armsChecked && want == _armsPrefab) return;
        _armsChecked = true;
        if (_arms != null) Destroy(_arms.gameObject);
        _arms = null; _armsPrefab = want;
        if (want != null) _arms = FirstPersonArms.Create(want, _holder, CombatFX.ViewLayer);
    }

    GameObject _grenadeOf;

    void EnsureGrenade()
    {
        var want = _nade != null ? _nade.HandModel : null;
        if (want == null) { var cat = WeaponCatalog.I; want = cat != null ? cat.grenadeModel : null; }
        if (_grenade != null && _grenadeOf == want) return;
        if (want == null) return;
        if (_grenade != null) Destroy(_grenade);
        _grenadeOf = want;
        _grenade = Instantiate(want, _holder);
        _grenade.name = "FP_Grenade";
        foreach (var c in _grenade.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var t in _grenade.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CombatFX.ViewLayer;
        foreach (var r in _grenade.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
    }

    public void OnFired()
    {
        if (_gunData == null) return;
        _lastFire = Time.time;
        var w = _gunData;
        float heavy = w.weaponClass == WeaponClass.Shotgun || w.weaponClass == WeaponClass.SR || w.weaponClass == WeaponClass.OldRifle ? 1.9f
                    : w.weaponClass == WeaponClass.MR ? 1.4f : w.IsPistol ? 1.2f : w.weaponClass == WeaponClass.SMG ? 0.7f : 1f;
        float ads = _wc != null ? _wc.AdsBlend : 0f;
        float rec = _wc != null ? _wc.CurrentStats.recoil : 1f;
        float k = heavy * Mathf.Lerp(1f, 0.55f, ads) * Mathf.Lerp(0.7f, 1f, rec);
        _recoilPosVel += new Vector3(Random.Range(-0.03f, 0.03f), 0.05f, -0.9f) * k;
        _recoilRotVel += new Vector3(-90f * k, Random.Range(-25f, 25f) * k, Random.Range(-40f, 40f) * k * (1f - ads * 0.7f));
    }

    void LateUpdate()
    {
        if (_id == null || !_id.isLocalPlayer) return;
        if (!_setup) Setup();
        if (_holder == null) return;

        bool dead = _health != null && _health.IsDead;
        EnsureGun();
        EnsureGrenade();
        EnsureArms();
        float dt = Time.deltaTime;

        bool nade = _nade != null && _nade.Active;
        bool hands = _wc != null && _wc.Hands && !nade;
        _grenadeW = Mathf.MoveTowards(_grenadeW, nade || hands ? 1f : 0f, dt * 5f);
        if (_gun != null) _gun.gameObject.SetActive(!dead && _grenadeW < 0.98f);
        if (_grenade != null) _grenade.SetActive(!dead && !hands && _grenadeW > 0.02f && Time.time - (_nade != null ? _nade.ThrownAt : -99f) > 0.45f);
        if (dead || _gun == null)
        {
            if (_scope != null) _scope.Hide();
            _wc.PipScope = false;
            if (_arms != null) _arms.gameObject.SetActive(false);
            return;
        }
        if (_scope == null) _scope = ScopeOverlay.Create();
        _wc.PipScope = _gun.SightKind == ScopeOverlay.Kind.Scope;

        var w = _gunData;
        bool pistol = w != null && w.IsPistol;
        float ads = _wc.AdsBlend;
        bool sprint = _motor != null && _motor.IsSprinting && !_wc.IsReloading;
        _sprint01 = Mathf.MoveTowards(_sprint01, sprint ? 1f : 0f, dt * 5f);
        _equipT = Mathf.Min(1f, _equipT + dt / 0.38f);

        // ---------- hip and ADS poses (gun space: +Z barrel)
        Transform gt = _gun.transform;
        BasePose(_gun, pistol, ads, out Vector3 pos, out Quaternion rot, out Vector3 gripL, out Quaternion baseRot, _wc.AdsFov);

        // ---------- wall: pull the gun back (and tip it up) instead of pushing it through the wall
        float reach = _gun.length * 0.75f + 0.1f;
        float wallTarget = 0f;
        Vector3 fwd = _main.transform.forward;
        foreach (var h in Physics.SphereCastAll(_main.transform.position, 0.06f, fwd, reach, ~((1 << 2) | (1 << CombatFX.ViewLayer)), QueryTriggerInteraction.Ignore))
        {
            if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
            // only a real wall in front: not the ground / terrain trees (TerrainCollider), grass, bushes, thin posts,
            // or anything met at a glancing angle (aiming down a slope, a trunk beside the barrel)
            if (h.collider is TerrainCollider || h.collider.isTrigger || h.distance <= 0f) continue;
            if (Vector3.Dot(h.normal, -fwd) < 0.55f) continue;
            Vector3 sz = h.collider.bounds.size;
            if (Mathf.Max(sz.x, sz.z) < 0.6f || sz.y < 0.5f) continue;
            wallTarget = Mathf.Max(wallTarget, Mathf.Clamp01((reach - h.distance) / reach));
        }
        _wall = Mathf.MoveTowards(_wall, wallTarget, dt * 4f);

        // ---------- sway (mouse), bob (walking), sprint, reload, equip, grenade
        Vector2 md = GameInput.Live ? GameInput.LookCounts : Vector2.zero;
        float swayK = Mathf.Lerp(1f, 0.15f, ads);
        Vector3 swayTarget = new Vector3(Mathf.Clamp(md.y * 0.05f, -4f, 4f), Mathf.Clamp(-md.x * 0.05f, -4f, 4f), Mathf.Clamp(-md.x * 0.08f, -6f, 6f)) * swayK;
        _swayRot = Vector3.SmoothDamp(_swayRot, swayTarget, ref _swayVel, 0.09f);

        float speed01 = _motor != null ? _motor.Speed01 : 0f;
        bool grounded = _motor == null || _motor.IsGrounded;
        if (grounded) _bobPhase += dt * Mathf.Lerp(0f, sprint ? 13.5f : 9.5f, speed01);
        float bobAmp = BobScale * speed01 * (grounded ? 1f : 0.2f) * Mathf.Lerp(1f, 0.12f, ads) * (sprint ? 1.8f : 1f);
        Vector3 bob = new Vector3(Mathf.Sin(_bobPhase) * 0.011f, -Mathf.Abs(Mathf.Cos(_bobPhase)) * 0.009f, 0f) * bobAmp;
        Vector3 bobRot = new Vector3(Mathf.Abs(Mathf.Cos(_bobPhase)) * 1.2f, Mathf.Sin(_bobPhase) * 1.0f, Mathf.Sin(_bobPhase) * 1.6f) * bobAmp;
        // breathing when still
        float br = Time.time * 1.4f;
        bob += new Vector3(Mathf.Sin(br * 0.5f) * 0.0015f, Mathf.Sin(br) * 0.002f, 0f) * (1f - speed01) * Mathf.Lerp(1f, 0.3f, ads);

        Quaternion sprintRot = pistol ? Quaternion.Euler(32f, -8f, 4f) : Quaternion.Euler(14f, -42f, 18f);
        Vector3 sprintPos = pistol ? new Vector3(-0.02f, -0.07f, -0.06f) : new Vector3(-0.05f, -0.045f, -0.06f);

        float rel = 0f, magOut = 0f;
        if (_wc.IsReloading)
        {
            float p = _wc.ReloadProgress;
            rel = Mathf.Clamp01(Mathf.Min(p / 0.18f, (1f - p) / 0.18f));
            rel = Mathf.SmoothStep(0f, 1f, rel);
            magOut = p < 0.15f ? 0f : p < 0.3f ? (p - 0.15f) / 0.15f : p < 0.55f ? 1f : p < 0.72f ? 1f - (p - 0.55f) / 0.17f : 0f;
            // charging handle / slide pull at the end
            if (p > 0.8f && p < 0.92f) pos += new Vector3(0f, 0f, -0.012f) * Mathf.Sin((p - 0.8f) / 0.12f * Mathf.PI);
        }
        _gun.SetMagOut(Mathf.SmoothStep(0f, 1f, magOut));
        Quaternion reloadRot = Quaternion.Euler(-10f, pistol ? 10f : 14f, pistol ? 22f : 34f);
        Vector3 reloadPos = new Vector3(-0.02f, -0.06f, -0.03f);

        float eq = 1f - Mathf.SmoothStep(0f, 1f, _equipT);
        Quaternion equipRot = Quaternion.Euler(45f * eq, -15f * eq, 10f * eq);
        Vector3 equipPos = new Vector3(0f, -0.28f, -0.05f) * eq;

        Vector3 nadePos = new Vector3(0f, -0.32f, -0.05f) * _grenadeW;

        // recoil springs, in small fixed steps: a slow frame must not overshoot (the gun flipping up, the flash with it)
        for (float left = Mathf.Min(dt, 0.25f); left > 1e-5f; )
        {
            float h = Mathf.Min(left, 1f / 240f); left -= h;
            _recoilPosVel += (-_recoilPos * 300f - _recoilPosVel * 24f) * h;
            _recoilPos += _recoilPosVel * h;
            _recoilRotVel += (-_recoilRot * 230f - _recoilRotVel * 20f) * h;
            _recoilRot += _recoilRotVel * h;
        }

        float wl = Mathf.SmoothStep(0f, 1f, _wall);
        Vector3 wallPos = new Vector3(-0.02f, -0.03f, -0.22f) * wl;
        Quaternion wallRot = Quaternion.Euler(-38f * wl, -14f * wl, 8f * wl);

        pos += bob + sprintPos * _sprint01 + reloadPos * rel + equipPos + nadePos + _recoilPos + wallPos;
        // hip fire: muzzle tipped up a little so the barrel points at the crosshair / laser dot
        Quaternion hipUp = Quaternion.Euler(-HipPitchUp * (1f - ads) * (1f - _sprint01), 0f, 0f);
        rot = hipUp * Quaternion.Euler(_swayRot + bobRot + _recoilRot) * wallRot * Quaternion.Slerp(Quaternion.identity, sprintRot, _sprint01)
              * Quaternion.Slerp(Quaternion.identity, reloadRot, rel) * equipRot * rot;

        // rotate about the grip, not the gun origin, so it feels held
        Vector3 pivot = gripL;
        gt.localRotation = rot;
        gt.localPosition = pos + (baseRot * pivot - rot * pivot);

        // sight picture (scope image / red dot), placed on the gun's eye point after the gun has moved this frame
        bool canAim = !_wc.IsReloading && _grenadeW < 0.02f && _wall < 0.3f && GameInput.Captured;
        _scope.Show(canAim ? _gun.SightKind : ScopeOverlay.Kind.None, _wc.AdsBlend, _main, _main, _gun.Eye, _gun.LensRadius, _wc.AdsFov, _wc.DefaultFov,
                    _gun.SightWindow, _gun.SightAspect, _gun.Magnification > 2.4f ? ScopeFill : ScopeFill2x, _gun.TubeDepth, _gun.ThermalMode);

        // ---------- grenade in hand
        if (_grenade != null && _grenade.activeSelf)
        {
            float c = _nade != null ? _nade.Charge : 0f;
            Vector3 gp = new Vector3(0.17f, -0.2f, 0.34f) + new Vector3(0.03f, 0.05f, -0.12f) * c + new Vector3(0f, -0.3f, 0f) * (1f - _grenadeW);
            _grenade.transform.localPosition = gp + bob;
            _grenade.transform.localRotation = Quaternion.Euler(-20f - 25f * c, -30f, 10f) * Quaternion.Euler(_swayRot);
        }

        DriveArms(pistol, dt);
    }

    /// <summary>
    /// Both hands onto this frame's gun (HandGrip frames, the same grips every soldier uses), the support hand onto the
    /// magazine during a reload, the right hand onto the grenade while one is out.
    /// </summary>
    void DriveArms(bool pistol, float dt)
    {
        if (_arms == null) return;
        if (!_arms.gameObject.activeSelf) _arms.gameObject.SetActive(true);
        Transform gt = _gun.transform;
        var style = HandGrip.StyleOf(_gun, pistol);
        var grip = style == GripStyle.Pistol ? FirstPersonArms.Grip.Pistol : style == GripStyle.Vertical ? FirstPersonArms.Grip.Vertical : FirstPersonArms.Grip.Rifle;
        var r = HandGrip.Right(_gun, pistol).ToWorld(gt);
        var l = HandGrip.Left(_gun, style).ToWorld(gt);
        if (_wc.IsReloading)
        {
            float p = _wc.ReloadProgress;
            float onMag = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min((p - 0.04f) / 0.11f, (0.86f - p) / 0.11f)));
            if (onMag > 0f) l = Blend(l, HandGrip.OnMag(_gun).ToWorld(gt), onMag);
        }
        // grenade out: the gun drops away, the right hand takes the grenade, the left one drops out of view
        float g = Mathf.SmoothStep(0f, 1f, _grenadeW);
        if (g > 0f && _wc.Hands && !(_nade != null && _nade.Active))
        {
            r = Blend(r, RightLow.ToWorld(_holder), g);
            l = Blend(l, LeftLow.ToWorld(_holder), g);
        }
        else if (g > 0f && _grenade != null && _grenade.activeSelf)
        {
            var nr = new HandGrip.Frame(_grenade.transform.localPosition + _grenade.transform.localRotation * new Vector3(0.04f, -0.015f, -0.03f),
                                        _grenade.transform.localRotation * HandGrip.Hand(new Vector3(-0.25f, 0.35f, 0.9f), Vector3.left)).ToWorld(_holder);
            r = Blend(r, nr, g);
            l = Blend(l, LeftLow.ToWorld(_holder), g);
            if (g > 0.5f) grip = FirstPersonArms.Grip.Grenade;
        }
        _arms.Drive(grip, pistol, r, 1f, l, 1f, dt);
    }

    static HandGrip.Frame Blend(HandGrip.Frame a, HandGrip.Frame b, float t) =>
        new HandGrip.Frame(Vector3.Lerp(a.palm, b.palm, t), Quaternion.Slerp(a.rot, b.rot, t));
}
