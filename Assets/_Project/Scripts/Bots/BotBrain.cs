using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

// Server-side tactical bot. States:
//   Hunt     - no enemy in sight: move toward the nearest enemy's area (flanking offset).
//   Engage   - enemy in sight and range: stop, shoot in bursts, strafe, sometimes crouch.
//   Cover    - got hit / shot at / low health: run to a spot the enemy can't see, crouch, wait.
//   Peek     - from cover: stand up and fire back for a moment, then duck again.
//   Chase    - lost sight: go to where the enemy was last seen.
// Crouch is a SyncVar so every screen sees the bot get lower; its hitbox shrinks too.
public class BotBrain : NetworkBehaviour
{
    enum State { Hunt, Engage, Cover, Peek, Chase }
    const int SightMask = ~(1 << 2); // everything except Ignore Raycast (invisible sector walls)

    [Header("Combat")]
    [SerializeField] float _range = 40f;
    [SerializeField] float _fireInterval = 0.6f;
    [SerializeField] float _damage = 12f;
    [SerializeField] float _aimError = 0.04f;
    [SerializeField] float _reactionTime = 0.35f;   // delay before first shot at a new target
    [SerializeField] float _headshotChance = 0.1f;

    [Header("Tactics")]
    [SerializeField] float _coverSearchRadius = 14f;
    [SerializeField] float _lowHealth = 40f;

    [Header("Audio")]
    [SerializeField] AudioClip _shotClip;

    [Header("Weapon")]
    [SerializeField] int _magSize = 30;
    [SerializeField] float _reloadTime = 2.2f;
    int _ammo, _burstShots;
    float _reloadEnd;
    bool Reloading => Time.time < _reloadEnd;

    // Squad roles: Assault pushes, Flanker goes wide around the side, Support holds back and suppresses.
    enum Role { Assault, Flanker, Support }
    Role _role;

    [SyncVar] public bool Crouched;

    // What every screen needs to draw this bot as a soldier: its gun (catalog bot list), the gun's attachments and
    // where it is aiming (pitch, + = up).
    [SyncVar] int _weaponIdx = -1;
    [SyncVar] string _mods = "";
    [SyncVar] public float AimPitch;
    public string Mods => _mods;
    public WeaponData Weapon
    {
        get
        {
            var cat = WeaponCatalog.I;
            if (cat == null || cat.botWeapons == null || _weaponIdx < 0 || _weaponIdx >= cat.botWeapons.Length) return null;
            return cat.botWeapons[_weaponIdx];
        }
    }
    GunStats _fxStats; string _fxStatsFor; WeaponData _fxStatsW;
    SoldierBody _body;
    GrenadeThrower _nade;
    float _nextNade;

    static readonly List<BotBrain> All = new List<BotBrain>();
    static readonly List<Vector3> ReservedCover = new List<Vector3>();

    NavMeshAgent _agent;
    Health _health;
    PlayerScore _score;
    Vector3 _baseScale;
    float _baseOffset, _baseSpeed;

    State _state = State.Hunt;
    Health _target;
    Vector3 _lastSeenPos;
    float _lastSeenTime = -99f;
    float _stateUntil, _nextFire, _nextThink, _nextMove, _seenSince;
    int _burstLeft, _strafeDir = 1;
    float _flankAngle, _preferredDist;
    Vector3 _coverPos; bool _hasCover;
    NetworkIdentity _threat; float _threatTime = -99f;

    // ------------------------------------------------------------------ setup
    void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _health = GetComponent<Health>();
        _score = GetComponent<PlayerScore>();
        _body = GetComponent<SoldierBody>();
        _nade = GetComponent<GrenadeThrower>();
        _baseScale = transform.localScale;
        if (_agent != null) { _baseOffset = _agent.baseOffset; _baseSpeed = _agent.speed; }

        _strafeDir = Random.value < 0.5f ? -1 : 1;
        _ammo = _magSize;

        float roll = Random.value;
        _role = roll < 0.45f ? Role.Assault : roll < 0.75f ? Role.Flanker : Role.Support;
        switch (_role)
        {
            case Role.Assault: _flankAngle = Random.Range(-35f, 35f); _preferredDist = Random.Range(9f, 15f); break;
            case Role.Flanker: _flankAngle = (Random.value < 0.5f ? -1f : 1f) * Random.Range(80f, 115f); _preferredDist = Random.Range(7f, 12f); break;
            default:           _flankAngle = Random.Range(-20f, 20f); _preferredDist = Random.Range(18f, 26f); break;
        }
    }

    public void ApplyDifficulty(int level)
    {
        switch (Mathf.Clamp(level, 0, 2))
        {
            case 0: _fireInterval = 0.8f;  _damage = 8f;  _range = 30f; _aimError = 0.07f;  _reactionTime = 0.7f;  _headshotChance = 0.03f; break;
            case 1: _fireInterval = 0.55f; _damage = 11f; _range = 40f; _aimError = 0.04f;  _reactionTime = 0.4f;  _headshotChance = 0.1f;  break;
            case 2: _fireInterval = 0.4f;  _damage = 14f; _range = 55f; _aimError = 0.018f; _reactionTime = 0.2f;  _headshotChance = 0.25f; break;
        }
    }

    public override void OnStartServer()
    {
        All.Add(this);
        if (_health != null) _health.ServerDamaged += OnDamaged;
        var cat = WeaponCatalog.I;
        if (cat != null && cat.botWeapons != null && cat.botWeapons.Length > 0)
        {
            var rng = new System.Random((int)netId * 7919 + 17);
            _weaponIdx = rng.Next(cat.botWeapons.Length);
            var w = Weapon;
            if (w != null)
            {
                _magSize = Mathf.Max(5, w.magSize);
                _reloadTime = Mathf.Clamp(w.reloadTime, 1.5f, 4f);
                _ammo = _magSize;
                _mods = Gunsmith.RandomBuild(w, rng);
            }
        }
        if (_agent != null) { _agent.stoppingDistance = 0.4f; _agent.avoidancePriority = Random.Range(30, 70); }
    }

    public override void OnStopServer()
    {
        All.Remove(this);
        ReleaseCover();
        if (_health != null) _health.ServerDamaged -= OnDamaged;
    }

    public override void OnStartClient()
    {
        if (!isServer && _agent != null) _agent.enabled = false;
    }

    // ------------------------------------------------------------------ events
    void OnDamaged(float amount, NetworkIdentity attacker)
    {
        if (attacker != null && attacker != netIdentity) { _threat = attacker; _threatTime = Time.time; }

        var ah = attacker != null ? attacker.GetComponent<Health>() : null;
        if (ah != null && IsEnemy(ah)) { _target = ah; _lastSeenPos = ah.transform.position; _lastSeenTime = Time.time; }

        // Hit while exposed: get to cover (more likely when hurt).
        if (_state != State.Cover && (Random.value < 0.65f || _health.Current < _lowHealth))
            GoToCover();
    }

    // Called on the server for every shot (players and bots). Bots near the bullet's path react.
    public static void NotifyShot(Vector3 origin, Vector3 dir, int shooterTeam, NetworkIdentity shooter)
    {
        dir.Normalize();
        foreach (var b in All)
        {
            if (b == null || b._score == null || b._score.Team == shooterTeam) continue;
            if (b._health != null && b._health.IsDead) continue;
            Vector3 to = b.Eye() - origin;
            float along = Vector3.Dot(to, dir);
            if (along < 0f || along > 80f) continue;
            float miss = (to - dir * along).magnitude;
            if (miss > 3.5f) continue; // bullet passed within 3.5 m: suppressed
            b.OnSuppressed(shooter);
        }
    }

    // A grenade / launcher round went off: bots close by take cover from where it came from.
    public static void NotifyBlast(Vector3 pos, float radius, NetworkIdentity attacker)
    {
        foreach (var b in All)
        {
            if (b == null || (b._health != null && b._health.IsDead)) continue;
            if ((b.transform.position - pos).sqrMagnitude > radius * radius) continue;
            if (attacker != null && attacker != b.netIdentity) { b._threat = attacker; b._threatTime = Time.time; }
            if (b._state != State.Cover) b.GoToCover();
        }
    }

    void OnSuppressed(NetworkIdentity shooter)
    {
        _threat = shooter; _threatTime = Time.time;
        var sh = shooter != null ? shooter.GetComponent<Health>() : null;
        if (sh != null && IsEnemy(sh)) { _lastSeenPos = sh.transform.position; _lastSeenTime = Time.time; if (_target == null) _target = sh; }
        if (_state == State.Hunt || _state == State.Chase || (_state == State.Engage && Random.value < 0.4f))
            GoToCover();
    }

    // ------------------------------------------------------------------ main loop
    void Update()
    {
        if (!isServer) return;
        if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return;

        bool dead = _health != null && _health.IsDead;
        bool over = MatchManager.Instance != null && MatchManager.Instance.MatchOver;
        if (dead || over)
        {
            if (_agent.hasPath) _agent.ResetPath();
            if (dead) { _state = State.Hunt; _target = null; ReleaseCover(); Crouched = false; _ammo = _magSize; _reloadEnd = 0f; }
            return;
        }

        if (Time.time >= _nextThink)
        {
            _nextThink = Time.time + 0.2f;
            Think();
        }

        Act();
    }

    void Think()
    {
        // Keep / pick a target: prefer one we can see, otherwise the nearest enemy.
        Health visible = NearestVisibleEnemy();
        if (visible != null)
        {
            if (visible != _target) { _seenSince = Time.time; Callout(visible); }
            _target = visible;
            _lastSeenPos = visible.transform.position;
            _lastSeenTime = Time.time;
        }
        else if (_target == null || _target.IsDead)
        {
            _target = NearestEnemy();
        }

        bool seeTarget = _target != null && visible == _target;
        float dist = _target != null ? Vector3.Distance(transform.position, _target.transform.position) : 999f;

        // Enemy just ducked behind something: sometimes cook him out with a grenade (frag, flash or molotov).
        if (_nade != null && _target != null && !seeTarget && Time.time >= _nextNade
            && Time.time - _lastSeenTime < 4f && Time.time - _lastSeenTime > 0.6f && Random.value < 0.07f)
        {
            float d = Vector3.Distance(transform.position, _lastSeenPos);
            if (d > 8f && d < 28f && PickNade(d, out GrenadeType t) && _nade.ServerThrowAt(Eye(), _lastSeenPos, t)) _nextNade = Time.time + Random.Range(14f, 25f);
        }
        // Hurt and under fire: pop smoke between us and him, then fall back.
        if (_nade != null && seeTarget && _health != null && _health.Current < 45f && _nade.CountOf(GrenadeType.Smoke) > 0
            && Time.time >= _nextNade && Random.value < 0.02f && dist > 10f)
        {
            Vector3 mid = Vector3.Lerp(transform.position, _target.transform.position, Mathf.Clamp01(7f / dist));
            if (_nade.ServerThrowAt(Eye(), mid, GrenadeType.Smoke)) { _nextNade = Time.time + Random.Range(10f, 18f); GoToCover(); }
        }

        switch (_state)
        {
            case State.Cover:
                if (Time.time >= _stateUntil && (!_hasCover || _agent.remainingDistance < 0.6f))
                {
                    if (_health.Current < _lowHealth && Random.value < 0.5f) _stateUntil = Time.time + Random.Range(1f, 2f); // stay hidden longer
                    else SetState(State.Peek, Random.Range(1.2f, 2.5f));
                }
                break;

            case State.Peek:
                if (Time.time >= _stateUntil) { if (Random.value < 0.6f) GoToCover(); else SetState(seeTarget ? State.Engage : State.Chase, 0f); }
                break;

            case State.Engage:
                if (!seeTarget || dist > _range) SetState(State.Chase, 6f);
                break;

            case State.Chase:
                if (seeTarget && dist <= _range) SetState(State.Engage, 0f);
                else if (Time.time >= _stateUntil || Vector3.Distance(transform.position, _lastSeenPos) < 2f) SetState(State.Hunt, 0f);
                break;

            default: // Hunt
                if (seeTarget && dist <= _range) SetState(State.Engage, 0f);
                break;
        }
    }

    void Act()
    {
        float dist = _target != null ? Vector3.Distance(transform.position, _target.transform.position) : 999f;
        if (_state != State.Engage && _state != State.Peek) AimPitch = Mathf.MoveTowards(AimPitch, 0f, 60f * Time.deltaTime);
        bool canShoot = _target != null && !_target.IsDead && dist <= _range && Time.time - _lastSeenTime < 0.3f;

        switch (_state)
        {
            case State.Hunt:
                Crouched = false;
                _agent.speed = _baseSpeed;
                if (Time.time >= _nextMove)
                {
                    _nextMove = Time.time + Random.Range(1f, 2f);
                    if (_target != null)
                    {
                        // approach from this bot's own angle, so a squad spreads and flanks
                        Vector3 from = Quaternion.Euler(0f, _flankAngle, 0f) * (transform.position - _target.transform.position).normalized;
                        MoveTo(_target.transform.position + from * _preferredDist);
                    }
                    else MoveTo(transform.position + Random.insideUnitSphere * 20f);
                }
                break;

            case State.Chase:
                Crouched = false;
                _agent.speed = _baseSpeed * 1.15f;
                if (Time.time >= _nextMove) { _nextMove = Time.time + 0.8f; MoveTo(_lastSeenPos); }
                break;

            case State.Engage:
                _agent.speed = _baseSpeed * 0.6f;
                if (Time.time >= _nextMove)
                {
                    _nextMove = Time.time + Random.Range(0.8f, 1.6f);
                    // long range: crouch and hold; close range: strafe standing
                    Crouched = dist > 15f && Random.value < 0.6f;
                    if (Crouched) _agent.ResetPath();
                    else
                    {
                        if (Random.value < 0.35f) _strafeDir = -_strafeDir;
                        Vector3 to = (_target.transform.position - transform.position).normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, to) * _strafeDir * Random.Range(2f, 4f);
                        Vector3 adjust = dist < _preferredDist * 0.6f ? -to * 3f : Vector3.zero; // back off if too close
                        MoveTo(transform.position + side + adjust);
                    }
                }
                Face(_target.transform.position);
                if (canShoot) TryShoot();
                break;

            case State.Cover:
                TacticalReload();
                _agent.speed = _baseSpeed * 1.25f; // sprint to cover
                Crouched = _hasCover && _agent.remainingDistance < 1.5f;
                if (_target != null && Time.time - _lastSeenTime < 0.3f && !Crouched) TryShoot(); // shoot while running sometimes
                break;

            case State.Peek:
                Crouched = false;
                _agent.speed = _baseSpeed * 0.5f;
                if (_target != null) Face(_target.transform.position);
                if (canShoot) TryShoot();
                break;
        }
    }

    void SetState(State s, float duration)
    {
        if (s != State.Cover) ReleaseCover();
        _state = s;
        _stateUntil = Time.time + duration;
        _nextMove = 0f;
        _burstLeft = 0;
    }

    // ------------------------------------------------------------------ cover
    void GoToCover()
    {
        Vector3 threatPos = ThreatPosition();
        ReleaseCover();
        if (FindCover(threatPos, out Vector3 p))
        {
            _coverPos = p; _hasCover = true;
            ReservedCover.Add(p);
            _agent.SetDestination(p);
        }
        else
        {
            // No cover around: back away from the threat and crouch.
            _hasCover = false;
            MoveTo(transform.position + (transform.position - threatPos).normalized * 6f);
        }
        _state = State.Cover;
        _stateUntil = Time.time + Random.Range(1.5f, 3f);
    }

    Vector3 ThreatPosition()
    {
        if (_threat != null && Time.time - _threatTime < 5f) return _threat.transform.position;
        if (_target != null) return _target.transform.position;
        return transform.position + transform.forward * 10f;
    }

    bool FindCover(Vector3 threat, out Vector3 best)
    {
        best = default;
        float bestScore = float.MaxValue;
        Vector3 threatEye = threat + Vector3.up * 1.5f;

        for (int i = 0; i < 24; i++)
        {
            Vector2 r = Random.insideUnitCircle * _coverSearchRadius;
            Vector3 cand = transform.position + new Vector3(r.x, 0f, r.y);
            if (!NavMesh.SamplePosition(cand, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            Vector3 p = hit.position;

            if (IsReserved(p)) continue;
            // Hidden if a non-combatant object blocks the line from the threat to a crouched head.
            if (!Physics.Linecast(threatEye, p + Vector3.up * 0.9f, out RaycastHit block, SightMask, QueryTriggerInteraction.Ignore)) continue;
            if (block.collider.GetComponentInParent<Health>() != null) continue;

            float score = Vector3.Distance(transform.position, p);
            // don't run toward the enemy to reach cover
            if (Vector3.Distance(p, threat) < Vector3.Distance(transform.position, threat) - 2f) score += 10f;
            if (score < bestScore) { bestScore = score; best = p; }
        }
        return bestScore < float.MaxValue;
    }

    static bool IsReserved(Vector3 p)
    {
        foreach (var c in ReservedCover) if ((c - p).sqrMagnitude < 2.5f * 2.5f) return true;
        return false;
    }

    void ReleaseCover()
    {
        if (_hasCover) ReservedCover.Remove(_coverPos);
        _hasCover = false;
    }

    // ------------------------------------------------------------------ squad call-outs
    // "Enemy spotted!" - teammates within 50 m who can't see anyone learn where the enemy is
    // and move in (flankers from the side, support from range).
    void Callout(Health enemy)
    {
        if (_score == null) return;
        foreach (var b in All)
        {
            if (b == null || b == this || b._score == null || b._score.Team != _score.Team) continue;
            if (b._health != null && b._health.IsDead) continue;
            if (Vector3.Distance(b.transform.position, transform.position) > 50f) continue;
            if (b._state == State.Engage || b._state == State.Cover || b._state == State.Peek) continue;
            b._target = enemy;
            b._lastSeenPos = enemy.transform.position;
            b._lastSeenTime = Time.time - 0.5f; // known, not seen
            if (b._state == State.Hunt) b._nextMove = 0f; // re-plan now toward the call-out
        }
    }

    // ------------------------------------------------------------------ shooting
    // Burst length is random like a person: often 1-3 taps, sometimes 4-9, now and then a long spray.
    int PickBurst()
    {
        float r = Random.value;
        if (r < 0.10f) return Random.Range(10, 17);           // long spray
        if (r < 0.35f) return 1;                              // single tap
        if (r < 0.65f) return Random.Range(2, 4);             // 2-3
        if (r < 0.88f) return Random.Range(4, 7);             // 4-6
        return Random.Range(7, 10);                           // 7-9
    }

    void TryShoot()
    {
        if (Reloading) return;
        if (Time.time < _nextFire) return;
        if (Time.time - _seenSince < _reactionTime) return;

        if (_ammo <= 0) { StartReload(); return; }

        Vector3 origin = Eye();
        Vector3 aim = AimPoint(_target, Random.value < _headshotChance);

        // Never shoot through a teammate: sidestep instead.
        if (Physics.Linecast(origin, aim, out RaycastHit block, SightMask, QueryTriggerInteraction.Ignore))
        {
            var bs = block.collider.GetComponentInParent<PlayerScore>();
            if (bs != null && bs != _score && _score != null && bs.Team == _score.Team)
            {
                _strafeDir = -_strafeDir;
                MoveTo(transform.position + Vector3.Cross(Vector3.up, (aim - origin).normalized) * _strafeDir * 3f);
                _nextFire = Time.time + 0.4f;
                return;
            }
        }

        if (_burstLeft <= 0) { _burstLeft = PickBurst(); _burstShots = 0; }

        // Recoil: the longer the burst, the worse the aim.
        int shotInBurst = _burstShots++;
        float err = _aimError * (Crouched ? 0.7f : 1f) * (_agent.velocity.sqrMagnitude > 1f ? 1.5f : 1f)
                    * (1f + Mathf.Min(shotInBurst, 10) * 0.06f);
        Vector3 dir = ((aim - origin).normalized + Random.insideUnitSphere * err).normalized;

        if (Physics.Raycast(origin, dir, out RaycastHit hit, _range, SightMask, QueryTriggerInteraction.Ignore))
        {
            var h = hit.collider.GetComponentInParent<Health>();
            if (h != null && h != _health)
            {
                var hb = hit.collider.GetComponent<Hitbox>();
                float dmg = _damage * (hb != null && hb.isHead ? 2f : 1f);
                h.ServerTakeDamage(dmg, netIdentity);
            }
        }
        NotifyShot(origin, dir, _score != null ? _score.Team : -1, netIdentity);
        RpcShotFX(origin, dir, Random.Range(1, int.MaxValue));

        _ammo--;
        _burstLeft--;
        float gap = _role == Role.Support ? Random.Range(1.2f, 2.2f) : Random.Range(1.6f, 3.2f);
        _nextFire = Time.time + (_burstLeft > 0 ? _fireInterval * Random.Range(0.9f, 1.1f) : _fireInterval * gap);

        if (_ammo <= 0) StartReload();
    }

    void StartReload()
    {
        if (Reloading) return;
        _reloadEnd = Time.time + _reloadTime;
        _ammo = _magSize;
        _burstLeft = 0;
        RpcReload(_reloadTime);
        // Smart: reload behind cover if an enemy can see us.
        if (_state == State.Engage || _state == State.Peek) GoToCover();
    }

    // Tops up the magazine while hidden with a half-empty mag.
    void TacticalReload()
    {
        if (!Reloading && _ammo < _magSize / 2 && _state == State.Cover && Crouched) StartReload();
    }

    // Gunshot on every screen, as a 3D sound at the bot (quieter with distance).
    [ClientRpc(channel = Channels.Unreliable)]
    void RpcShotFX(Vector3 origin, Vector3 dir, int seed)
    {
        var w = Weapon;
        if (w != null)
        {
            if (_fxStatsW != w || _fxStatsFor != _mods) { _fxStatsW = w; _fxStatsFor = _mods; _fxStats = Gunsmith.Compute(w, Gunsmith.Parse(_mods)); }
            CombatFX.Shot(w, _fxStats, _body != null ? _body.Gun : null, _body != null ? _body.Muzzle : transform, origin, dir, false, false, transform, seed);
            if (_body != null) _body.Shot();
            return;
        }
        if (_shotClip == null) return;
        CombatFX.PlayAt(_shotClip, transform.position + Vector3.up * 1.5f, 0.8f, Random.Range(0.93f, 1.07f), 4f, 120f);
    }

    [ClientRpc]
    void RpcReload(float duration)
    {
        if (_body != null) _body.Reload(duration);
        var w = Weapon;
        if (w == null) return;
        var steps = w.reloadSteps;
        if (steps != null && steps.Length > 0) StartCoroutine(ReloadSounds(steps, duration));
        else if (w.reload != null) CombatFX.PlayAt(w.reload, transform.position + Vector3.up, 0.7f, 1f, 2f, 25f);
    }

    System.Collections.IEnumerator ReloadSounds(AudioClip[] steps, float duration)
    {
        for (int i = 0; i < steps.Length; i++)
        {
            float at = steps.Length == 1 ? 0.15f : Mathf.Lerp(0.15f, 0.85f, i / (float)(steps.Length - 1));
            yield return new WaitForSeconds(i == 0 ? at * duration : (at - Mathf.Lerp(0.15f, 0.85f, (i - 1) / (float)(steps.Length - 1))) * duration);
            if (_health != null && _health.IsDead) yield break;
            if (steps[i] != null) CombatFX.PlayAt(steps[i], transform.position + Vector3.up, 0.7f, 1f, 2f, 25f);
        }
    }

    // ------------------------------------------------------------------ helpers
    Vector3 Eye()
    {
        // ~head height of this bot's capsule (shorter while crouched)
        var col = GetComponent<Collider>();
        if (col != null) { var b = col.bounds; return new Vector3(b.center.x, b.max.y - 0.25f, b.center.z); }
        return transform.position + Vector3.up * 0.6f;
    }

    static Vector3 AimPoint(Health h, bool head)
    {
        Collider col = h.GetComponent<CharacterController>();
        if (col == null) col = h.GetComponent<Collider>();
        if (col == null) return h.transform.position + Vector3.up * 1.2f;
        var b = col.bounds;
        return new Vector3(b.center.x, head ? b.max.y - 0.15f : b.center.y + b.extents.y * 0.3f, b.center.z);
    }

    bool IsEnemy(Health h)
    {
        var s = h.GetComponent<PlayerScore>();
        return s != null && h != _health && (_score == null || s.Team != _score.Team);
    }

    bool PickNade(float d, out GrenadeType t)
    {
        t = GrenadeType.Frag;
        if (_nade.CountOf(GrenadeType.Flash) > 0 && d < 18f && Random.value < 0.3f) t = GrenadeType.Flash;
        else if (_nade.CountOf(GrenadeType.Molotov) > 0 && Random.value < 0.3f) t = GrenadeType.Molotov;
        else if (_nade.CountOf(GrenadeType.Frag) > 0) t = GrenadeType.Frag;
        else if (_nade.CountOf(GrenadeType.Stun) > 0) t = GrenadeType.Stun;
        else if (_nade.CountOf(GrenadeType.Molotov) > 0) t = GrenadeType.Molotov;
        else if (_nade.CountOf(GrenadeType.Flash) > 0) t = GrenadeType.Flash;
        else return false;
        return true;
    }

    // A flash / stun went off: bots that saw it can't see anything for a moment, and look for cover.
    public static void NotifyFlash(Vector3 pos, float range, float strength)
    {
        foreach (var b in All)
        {
            if (b == null || (b._health != null && b._health.IsDead)) continue;
            Vector3 eye = b.Eye();
            float d = Vector3.Distance(eye, pos);
            if (d > range) continue;
            if (Physics.Linecast(eye, pos + Vector3.up * 0.2f, out RaycastHit hit, SightMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Health>() == null) continue;
            float facing = Vector3.Dot(b.transform.forward, (pos - eye).normalized);
            float k = (facing > 0.2f ? 1f : 0.5f) * (1f - d / range) * strength;
            if (k < 0.05f) continue;
            b._blindUntil = Mathf.Max(b._blindUntil, Time.time + Mathf.Lerp(0.8f, 4.5f, k));
            if (b._state != State.Cover) b.GoToCover();
        }
    }
    float _blindUntil;

    bool CanSee(Health h)
    {
        if (Time.time < _blindUntil) return false;          // flashed
        Vector3 from = Eye();
        Vector3 to = AimPoint(h, false);
        if ((to - from).sqrMagnitude > _range * _range * 1.5f) return false;
        if (GrenadeFX.SmokeBlocks(from, to)) return false;   // smoke in between
        if (!Physics.Linecast(from, to, out RaycastHit hit, SightMask, QueryTriggerInteraction.Ignore)) return true;
        return hit.collider.GetComponentInParent<Health>() == h;
    }

    Health NearestVisibleEnemy()
    {
        Health best = null; float bestD = float.MaxValue;
        foreach (var s in FindObjectsByType<PlayerScore>())
        {
            if (s == null || s == _score) continue;
            if (_score != null && s.Team == _score.Team) continue;
            var h = s.GetComponent<Health>();
            if (h == null || h.IsDead) continue;
            float d = Vector3.Distance(transform.position, h.transform.position);
            if (d > _range * 1.2f) continue;
            // Priority: whoever is shooting at me, then weak enemies, then the closest.
            float score = d;
            if (_threat != null && Time.time - _threatTime < 4f && _threat.gameObject == s.gameObject) score -= 15f;
            score -= (100f - h.Current) * 0.08f;
            if (h == _target) score -= 3f; // stick with the current target
            if (score >= bestD) continue;
            if (!CanSee(h)) continue;
            bestD = score; best = h;
        }
        return best;
    }

    Health NearestEnemy()
    {
        Health best = null; float bestD = float.MaxValue;
        foreach (var s in FindObjectsByType<PlayerScore>())
        {
            if (s == null || s == _score) continue;
            if (_score != null && s.Team == _score.Team) continue;
            var h = s.GetComponent<Health>();
            if (h == null || h.IsDead) continue;
            float d = Vector3.Distance(transform.position, h.transform.position);
            if (d < bestD) { bestD = d; best = h; }
        }
        return best;
    }

    void Face(Vector3 p)
    {
        Vector3 to = p + Vector3.up * 1.1f - Eye();
        float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
        AimPitch = Mathf.Lerp(AimPitch, Mathf.Clamp(pitch, -60f, 60f), 10f * Time.deltaTime);
        Vector3 flat = p - transform.position; flat.y = 0f;
        if (flat.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), 10f * Time.deltaTime);
    }

    void MoveTo(Vector3 wanted)
    {
        wanted = MapSector.Clamp(wanted);
        if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            _agent.SetDestination(hit.position);
    }

    // Crouch visual + hitbox, on every peer. Server also lowers the agent so the feet stay on the ground.
    void LateUpdate()
    {
        float k = Crouched ? 0.65f : 1f;
        Vector3 s = transform.localScale;
        s.y = Mathf.Lerp(s.y, _baseScale.y * k, 10f * Time.deltaTime);
        transform.localScale = s;
        if (isServer && _agent != null) _agent.baseOffset = _baseOffset * (s.y / _baseScale.y);
    }
}
