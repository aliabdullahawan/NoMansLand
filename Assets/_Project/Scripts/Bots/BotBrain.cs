using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

// Server-side tactical bot. It only knows what it has seen, heard or been told by a friend (Know / _known).
//   Hunt   - no enemy in sight: go to the capture point / the enemies' area. Safe ground: run, sprint while the breath
//            lasts. Enemies known to be near: from cover to cover, or walk slowly with the gun on the danger.
//   Engage - enemy in sight and no cover at hand: shoot in bursts, side-step, look for cover again soon.
//   Cover  - run to a place the enemies cannot see (BotCover), then in turns: down (hidden, reload, calm down) and up
//            (stand over a low wall / step round a corner, shoot). Reasons (Why): Fight, Bound (on the way forward),
//            Hide (hurt: stay away until healed), Hold (guard a capture point).
//   Search - lost him: walk to where he was last seen, look round, give up.
//   Flee   - a grenade landed close: run.
// Crouch is a SyncVar so every screen sees the bot get lower; its hitbox shrinks too.
public partial class BotBrain : NetworkBehaviour
{
    enum State { Hunt, Engage, Cover, Search, Flee }
    enum Why { Fight, Bound, Hide, Hold }
    enum Phase { Go, Down, Up }
    const int SightMask = ~(1 << 2); // everything except Ignore Raycast (invisible sector walls)
    const float Sprint = 6f, Run = 4.1f, Walk = 2.2f, Sneak = 1.7f;      // metres a second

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
    float _skill = 0.8f;        // how often it does the clever thing (difficulty)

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

    NavMeshAgent _agent;
    Health _health;
    PlayerScore _score;
    Collider _col;
    Vector3 _baseScale;
    float _baseOffset;

    State _state = State.Hunt;
    Health _target;             // the enemy seen last
    Vector3 _lastSeenPos;       // his feet
    float _lastSeenTime = -99f, _seenSince, _react;
    bool _headOnly;
    float _stateUntil, _nextFire, _nextThink, _nextMove, _lastShot = -99f;
    int _burstLeft, _strafeDir = 1;
    float _flankAngle, _preferredDist;
    float _stress;              // 0 calm .. 1 bullets all round: stays down longer, aims worse
    float _breath = 1f; bool _tired;

    // cover
    Why _why; Phase _phase;
    BotCover.Spot _spot; bool _hasCover;
    float _phaseUntil, _coverSince, _nextCover, _nextBound, _downAt;        // _downAt = since when it is back behind it
    int _peeks, _peekMax, _quiet;
    Vector3 _watch, _scan; float _nextScan;      // where it looks while nothing happens

    /// <summary>Play tests: what it is doing right now.</summary>
    public string Doing => _state == State.Cover ? _why + (_phase == Phase.Go ? " run" : _phase == Phase.Down ? " down" : " up") : _state.ToString();
    public string Info => $"{Doing}{(_hasCover ? "/" + _spot.kind : "")} {transform.position:F0} v{_agent.velocity.magnitude:0.0} path {_agent.hasPath}/{_agent.pathStatus} leg {_leg}/{_route.Count} target {(_target != null ? Vector3.Distance(transform.position, _target.transform.position).ToString("0") + "m seen " + (Time.time - _lastSeenTime).ToString("0.0") : "-")} knows {_known.Count} stress {_stress:0.0} hp {(_health != null ? _health.Current : 0f):0}";
    /// <summary>Play tests: bots that did not get on and were helped, and runs from grenades.</summary>
    public static int Unstuck, Warped, Fled;

    // ------------------------------------------------------------------ setup
    void Awake()
    {
        _agent = GetComponent<NavMeshAgent>();
        _health = GetComponent<Health>();
        _score = GetComponent<PlayerScore>();
        _body = GetComponent<SoldierBody>();
        _nade = GetComponent<GrenadeThrower>();
        _col = GetComponent<Collider>();
        _baseScale = transform.localScale;
        if (_agent != null) _baseOffset = _agent.baseOffset;

        _strafeDir = Random.value < 0.5f ? -1 : 1;
        _ammo = _magSize;
        _nextThink = Time.time + Random.value * 0.2f;       // not all in the same frame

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
            case 0: _fireInterval = 0.8f;  _damage = 8f;  _range = 30f; _aimError = 0.07f;  _reactionTime = 0.7f;  _headshotChance = 0.03f; _skill = 0.5f; break;
            case 1: _fireInterval = 0.55f; _damage = 11f; _range = 40f; _aimError = 0.04f;  _reactionTime = 0.4f;  _headshotChance = 0.1f;  _skill = 0.8f; break;
            case 2: _fireInterval = 0.4f;  _damage = 14f; _range = 55f; _aimError = 0.018f; _reactionTime = 0.2f;  _headshotChance = 0.25f; _skill = 0.95f; break;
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
        if (_agent != null) { _agent.stoppingDistance = 0.3f; _agent.acceleration = 15f; _agent.angularSpeed = 540f; _agent.avoidancePriority = Random.Range(30, 70); }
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

    // ------------------------------------------------------------------ memory
    struct Known { public Health who; public Vector3 feet; public float time; }
    readonly List<Known> _known = new List<Known>();
    static readonly List<Vector3> _threats = new List<Vector3>();
    const float Memory = 9f;

    void Know(Health h, Vector3 feet, float time)
    {
        for (int i = 0; i < _known.Count; i++)
            if (_known[i].who == h) { if (time > _known[i].time) _known[i] = new Known { who = h, feet = feet, time = time }; return; }
        _known.Add(new Known { who = h, feet = feet, time = time });
    }

    void Forget()
    {
        for (int i = _known.Count - 1; i >= 0; i--)
            if (_known[i].who == null || _known[i].who.IsDead || Time.time - _known[i].time > Memory) _known.RemoveAt(i);
    }

    // the nearest enemy it knows about
    bool Danger(out Vector3 feet, out float dist)
    {
        feet = default; dist = 999f;
        foreach (var k in _known)
        {
            float d = Vector3.Distance(Feet, k.feet);
            if (d < dist) { dist = d; feet = k.feet; }
        }
        return dist < 60f;
    }

    // the eyes to hide from: whoever we fight first, then the nearest ones (three at most)
    List<Vector3> Threats()
    {
        _threats.Clear();
        if (_target != null && Time.time - _lastSeenTime < Memory) _threats.Add(_lastSeenPos + Vector3.up * 1.75f);
        while (_threats.Count < 3)
        {
            float bd = 70f; Vector3 best = default; bool any = false;
            foreach (var k in _known)
            {
                Vector3 e = k.feet + Vector3.up * 1.75f; bool have = false;
                foreach (var t in _threats) if ((t - e).sqrMagnitude < 4f) have = true;
                float d = Vector3.Distance(Feet, k.feet);
                if (!have && d < bd) { bd = d; best = e; any = true; }
            }
            if (!any) break;
            _threats.Add(best);
        }
        return _threats;
    }

    Vector3 Feet => transform.position - Vector3.up * (_agent != null ? _agent.baseOffset : 1.1f);
    static Vector3 FeetOf(Health h)
    {
        // TryGetComponent: no garbage when the component is missing (bots have no CharacterController)
        Collider c = h.TryGetComponent(out CharacterController cc) ? cc : h.TryGetComponent(out Collider any) ? any : null;
        if (c == null) return h.transform.position;
        var b = c.bounds;
        return new Vector3(b.center.x, b.min.y, b.center.z);
    }

    // ------------------------------------------------------------------ events
    NetworkIdentity _threat; float _threatTime = -99f;      // who shot at it last

    void OnDamaged(float amount, NetworkIdentity attacker)
    {
        _stress = Mathf.Min(1f, _stress + 0.35f);
        var ah = attacker != null && attacker != netIdentity ? attacker.GetComponent<Health>() : null;
        if (ah != null && IsEnemy(ah))
        {
            Know(ah, FeetOf(ah), Time.time);
            _threat = attacker; _threatTime = Time.time;
            if (_target == null || Time.time - _lastSeenTime > 1f) { _target = ah; _lastSeenPos = FeetOf(ah); _lastSeenTime = Time.time - 0.5f; }   // felt, not seen
        }
        if (_health.Current <= 0f || _state == State.Flee) return;
        if (_health.Current < _lowHealth) { if (!(_state == State.Cover && _why == Why.Hide) && Random.value < _skill) GoCover(Why.Hide, true); }
        else if (_state == State.Cover && _phase == Phase.Up) { if (Random.value < _skill * 0.6f) Duck(); }
        else if (_state == State.Cover && _phase == Phase.Down) GoCover(_why == Why.Hold ? Why.Fight : _why, true);      // this place is no cover any more
        else if (_state != State.Cover && Random.value < _skill * 0.7f) GoCover(Why.Fight, true);
    }

    // Called on the server for every shot (players and bots). Bots near the bullet's path duck, bots near the gun hear it.
    public static void NotifyShot(Vector3 origin, Vector3 dir, int shooterTeam, NetworkIdentity shooter)
    {
        dir.Normalize();
        var sh = shooter != null ? shooter.GetComponent<Health>() : null;
        foreach (var b in All)
        {
            if (b == null || b._score == null || (Match.FFA ? b.netIdentity == shooter : b._score.Team == shooterTeam)) continue;
            if (b._health != null && b._health.IsDead) continue;
            Vector3 to = b.Eye() - origin;
            float along = Vector3.Dot(to, dir), dist = to.magnitude;
            bool close = along > 0f && along < 90f && (to - dir * along).magnitude < 3.5f;      // the bullet passed within 3.5 m
            if (close) b.OnSuppressed(shooter, sh, dist);
            else if (dist < 32f && sh != null && b.IsEnemy(sh)) b.Hear(sh, dist);
        }
    }

    // a shot tells about where he is, not exactly
    void Hear(Health h, float dist)
    {
        foreach (var k in _known) if (k.who == h && Time.time - k.time < 1.5f) return;     // knows better already
        Vector2 off = Random.insideUnitCircle * dist * 0.15f;
        Know(h, FeetOf(h) + new Vector3(off.x, 0f, off.y), Time.time - 1f);
    }

    void OnSuppressed(NetworkIdentity shooter, Health sh, float dist)
    {
        _stress = Mathf.Min(1f, _stress + 0.16f);
        if (sh == null || !IsEnemy(sh)) return;
        _threat = shooter; _threatTime = Time.time;
        Hear(sh, dist);
        if (_state == State.Cover)
        {
            if (_phase == Phase.Up && _stress > 0.75f && Random.value < 0.3f) Duck();
        }
        else if (_state != State.Flee && _stress > 0.3f && Random.value < _skill * 0.35f) GoCover(Why.Fight, true);
    }

    // A grenade / launcher round went off: bots close by take cover from where it came from.
    public static void NotifyBlast(Vector3 pos, float radius, NetworkIdentity attacker)
    {
        var ah = attacker != null ? attacker.GetComponent<Health>() : null;
        foreach (var b in All)
        {
            if (b == null || (b._health != null && b._health.IsDead)) continue;
            if ((b.transform.position - pos).sqrMagnitude > radius * radius) continue;
            b._stress = Mathf.Min(1f, b._stress + 0.4f);
            if (ah != null && b.IsEnemy(ah)) b.Hear(ah, Vector3.Distance(b.transform.position, ah.transform.position));
            if (b._state != State.Cover) b.GoCover(Why.Fight, true);
        }
    }

    /// <summary>An enemy's grenade lies on the ground and will go off: whoever notices it runs.</summary>
    public static void NotifyGrenade(Vector3 pos, float radius, NetworkIdentity thrower)
    {
        var ts = thrower != null ? thrower.GetComponent<PlayerScore>() : null;
        foreach (var b in All)
        {
            if (b == null || b._agent == null || !b._agent.isOnNavMesh || (b._health != null && b._health.IsDead)) continue;
            if (ts != null && !Match.Enemies(ts, b._score)) continue;
            if ((b.transform.position - pos).sqrMagnitude > radius * radius || Random.value > b._skill) continue;
            b.Flee(pos, radius);
        }
    }

    void Flee(Vector3 from, float radius)
    {
        Vector3 best = default; float bs = float.MinValue;
        for (int i = 0; i < 10; i++)
        {
            Vector3 p = Feet + Quaternion.Euler(0f, i * 36f + Random.Range(-15f, 15f), 0f) * Vector3.forward * Random.Range(6f, 10f);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas) || NavMesh.Raycast(Feet, hit.position, out _, NavMesh.AllAreas)) continue;
            float s = Vector3.Distance(hit.position, from);
            if (Physics.Linecast(from + Vector3.up * 0.3f, hit.position + Vector3.up, SightMask, QueryTriggerInteraction.Ignore)) s += 6f;    // behind something
            if (s > bs) { bs = s; best = hit.position; }
        }
        if (bs < radius * 0.7f) return;
        Fled++;
        SetState(State.Flee, 2.2f);
        Goto(best);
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
            if (b._state != State.Cover) b.GoCover(Why.Fight, true); else if (b._phase == Phase.Up) b.Duck();
        }
    }
    float _blindUntil;

    // ------------------------------------------------------------------ main loop
    void Update()
    {
        if (!isServer) return;
        if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh) return;

        bool dead = _health != null && _health.IsDead;
        bool over = (MatchManager.Instance != null && MatchManager.Instance.MatchOver) || !Match.Live;     // before the start: wait
        if (dead || over)
        {
            if (_agent.hasPath) _agent.ResetPath();
            if (dead)
            {
                SetState(State.Hunt, 0f); _target = null; _known.Clear(); _objective = -1; _route.Clear(); Crouched = false;
                _ammo = _magSize; _reloadEnd = 0f; _stress = 0f; _breath = 1f; _preyUntil = 0f; _stuck = 0;
            }
            return;
        }

        if (Time.time >= _nextThink)
        {
            _nextThink = Time.time + 0.2f;
            Think();
        }
        Act();
        Unstick();
    }

    void Think()
    {
        float now = Time.time;
        _stress = Mathf.Max(0f, _stress - 0.05f);
        Forget();

        Health visible = VisibleEnemy(out bool headOnly);
        if (visible != null)
        {
            float gap = now - _lastSeenTime;
            if (visible != _target || gap > 1.2f) { _seenSince = now; _react = _reactionTime * (visible != _target || gap > 4f ? 1f : 0.6f); }
            _headOnly = headOnly;
            bool news = visible != _target || gap > 5f;
            _target = visible; _lastSeenPos = FeetOf(visible); _lastSeenTime = now;
            Know(visible, _lastSeenPos, now);
            if (news) Callout(visible);
        }
        else if (_target != null && (_target.IsDead || now - _lastSeenTime > Memory)) _target = null;

        bool see = visible != null;
        float dist = _target != null ? Vector3.Distance(Feet, _lastSeenPos) : 999f;
        Grenades(see, dist);

        // badly hurt and somebody about: out of sight until it has healed
        if (_health.Current < _lowHealth && _state != State.Flee && !(_state == State.Cover && _why == Why.Hide) && now >= _nextCover
            && (see || _stress > 0.2f || dist < 30f) && Random.value < _skill) GoCover(Why.Hide, false);

        switch (_state)
        {
            case State.Flee:
                if (now >= _stateUntil || (!_agent.pathPending && _agent.remainingDistance < 0.5f)) SetState(State.Hunt, 0f);
                break;
            case State.Cover:
                CoverThink(see, dist);
                break;
            case State.Engage:
                if (!see && now - _lastSeenTime > 0.8f) SetState(_target != null ? State.Search : State.Hunt, 9f);
                else if (dist > 8f && now >= _nextCover) { _nextCover = now + Random.Range(1.5f, 2.5f); if (Random.value < _skill) GoCover(Why.Fight, false); }
                break;
            case State.Search:
                if (see && dist <= _range) Fight(dist);
                else if (_target == null || now >= _stateUntil || dist < 2.5f) { _target = null; SetState(State.Hunt, 0f); }
                break;
            default:
                if (see && dist <= _range) Fight(dist);
                break;
        }
    }

    // an enemy comes into sight
    void Fight(float dist)
    {
        // far away: the next cover nearer to him, so fights are decided; else the best cover close by
        if (dist > 24f && _role != Role.Support && _stress < 0.5f && _health.Current > 60f && Random.value < 0.7f && GoCover(Why.Bound, true)) return;
        if (dist > 7f && Random.value < _skill && GoCover(Why.Fight, true)) return;
        SetState(State.Engage, 0f);
        _nextCover = Time.time + 0.6f;
    }

    void Grenades(bool see, float dist)
    {
        if (_nade == null || _target == null || Time.time < _nextNade) return;
        float gone = Time.time - _lastSeenTime;
        // Enemy just ducked behind something: sometimes drive him out with a grenade (frag, flash or molotov).
        if (!see && gone > 0.6f && gone < 5f && dist > 8f && dist < 28f && Random.value < 0.07f)
        {
            if (PickNade(dist, out GrenadeType t) && _nade.ServerThrowAt(Eye(), _lastSeenPos, t)) _nextNade = Time.time + Random.Range(14f, 25f);
        }
        // Hurt and under fire: pop smoke between us and him, then fall back.
        else if (see && _health.Current < 45f && dist > 10f && _nade.CountOf(GrenadeType.Smoke) > 0 && Random.value < 0.1f)
        {
            if (_nade.ServerThrowAt(Eye(), Vector3.Lerp(Feet, _lastSeenPos, Mathf.Clamp01(7f / dist)), GrenadeType.Smoke)) { _nextNade = Time.time + Random.Range(10f, 18f); GoCover(Why.Hide, true); }
        }
    }

    void Act()
    {
        bool known = _target != null && !_target.IsDead;
        float dist = known ? Vector3.Distance(Feet, _lastSeenPos) : 999f;
        bool canShoot = known && dist <= _range + 3f && Time.time - _lastSeenTime < 0.3f;

        switch (_state)
        {
            case State.Hunt: Travel(); break;

            case State.Flee:
                Pace(Sprint, false); LookAhead();
                break;

            case State.Search:
                // gun up, walking; runs the first part when he is far
                if (!known) break;
                Pace(dist > 26f ? Run : Walk, false);
                Look(_lastSeenPos + Vector3.up * 1.3f);
                if (Time.time >= _nextMove)
                {
                    _nextMove = Time.time + 1f;
                    Vector3 side = Quaternion.Euler(0f, _flankAngle * 0.5f, 0f) * (Feet - _lastSeenPos).normalized;
                    Goto(_lastSeenPos + side * Mathf.Clamp(dist - 5f, 0f, 8f));        // round the corner, not straight at it
                }
                if (canShoot) Shoot(); else Suppress();
                break;

            case State.Engage:
                if (!known) break;
                if (Time.time >= _nextMove)
                {
                    _nextMove = Time.time + Random.Range(0.8f, 1.6f);
                    if (dist > 22f && Random.value < 0.5f) { Pace(Walk, true); _agent.ResetPath(); }      // far away: kneel and shoot
                    else
                    {
                        Pace(dist > 22f ? Run : 2.8f, false);
                        if (Random.value < 0.35f) _strafeDir = -_strafeDir;
                        Vector3 to = _lastSeenPos - Feet; to.y = 0f; to.Normalize();
                        Goto(Feet + Vector3.Cross(Vector3.up, to) * _strafeDir * Random.Range(2f, 4f)
                             + (dist > 22f ? to * Random.Range(3f, 7f) : dist < _preferredDist * 0.6f ? -to * 3f : Vector3.zero));
                    }
                }
                Look(AimPoint(_target, false));
                if (canShoot) Shoot();
                break;

            case State.Cover: CoverAct(canShoot); break;
        }
        // breath: about 8 s of sprint, back in 7 s
        bool sprinting = _agent.velocity.sqrMagnitude > 25f;
        _breath = Mathf.Clamp01(_breath + (sprinting ? -Time.deltaTime / 8f : Time.deltaTime / 7f));
        if (_breath <= 0f) _tired = true; else if (_breath > 0.6f) _tired = false;
    }

    // Nobody in sight: on the way to the point / the enemies.
    void Travel()
    {
        bool danger = Danger(out Vector3 foe, out float dist);
        bool inside = _objective >= 0 && Match.HasPoints && BattleMap.Inside(_objective, Feet);
        if (Time.time >= _nextMove)
        {
            _nextMove = Time.time + Random.Range(1f, 2f);
            if (Match.HasPoints) GoToObjective(danger);
            else Prowl();
            if (_state != State.Hunt) return;
        }
        // enemies near: from cover to cover
        if (danger && dist < 45f && Time.time >= _nextBound && !inside)
        {
            _nextBound = Time.time + Random.Range(1.5f, 3f);
            if (Random.value < _skill && GoCover(Why.Bound, false)) return;
        }
        if (danger && dist < 26f) { Pace(Walk, false); Look(foe + Vector3.up * 1.3f); }
        else
        {
            bool far = _agent.hasPath && !_agent.pathPending && _agent.remainingDistance > 5f;
            Pace(inside ? Walk : far && !danger && !_tired && !Reloading ? Sprint : Run, false);
            LookAhead();
        }
        if (!Reloading && _ammo < _magSize * 0.6f) StartReload();
    }

    // TDM / DM: towards the area of the nearest enemy, every bot from its own side.
    Vector3 _prey; float _preyUntil;
    void Prowl()
    {
        if (Time.time >= _preyUntil || Vector3.Distance(Feet, _prey) < 6f)
        {
            _preyUntil = Time.time + Random.Range(4f, 7f);
            var h = NearestEnemy();
            if (h == null) _prey = Feet + Random.insideUnitSphere * 20f;
            else
            {
                Vector3 p = FeetOf(h), from = Quaternion.Euler(0f, _flankAngle, 0f) * (Feet - p).normalized;
                Vector2 r = Random.insideUnitCircle * 9f;        // about there: it does not know the exact place
                _prey = p + from * _preferredDist + new Vector3(r.x, 0f, r.y);
            }
        }
        Goto(_prey);
    }

    Vector3 Goal()
    {
        if (_target != null && Time.time - _lastSeenTime < 3f) return _lastSeenPos;
        if (!Match.HasPoints) return _prey;
        if (_route.Count > 0 && _leg < _route.Count) return _route[_leg];
        return _objective >= 0 ? BattleMap.Center(_objective) : Feet;
    }

    // ------------------------------------------------------------------ cover
    // Runs to cover. urgent = being shot at right now. False when there is none (hurt bots then just run away).
    bool GoCover(Why why, bool urgent)
    {
        if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || !BotCover.Budget(urgent)) return false;
        var threats = Threats();
        if (threats.Count == 0)
        {
            if (why != Why.Hold) return false;
            threats.Add(_watch);
        }
        bool inside = _objective >= 0 && Match.HasPoints && BattleMap.Inside(_objective, Feet);
        float radius = why == Why.Hide ? _coverSearchRadius * 1.5f : why == Why.Fight ? Mathf.Min(_coverSearchRadius, 12f) : _coverSearchRadius;
        bool ok = BotCover.Find(Feet, radius, threats, why == Why.Hide, why == Why.Bound, Goal(), inside && why != Why.Hide ? _objective : -1, out var spot);
        if (!ok && why != Why.Hide) return false;
        ReleaseCover();
        _state = State.Cover; _why = why; _burstLeft = 0; _nextMove = 0f;
        _phase = Phase.Go; _phaseUntil = Time.time + 6f; _coverSince = Time.time; _nextCover = Time.time + 2.5f;
        _peeks = _quiet = 0;
        _peekMax = why == Why.Bound ? 1 : why == Why.Hold ? 2 : _role == Role.Support ? Random.Range(3, 6) : Random.Range(2, 4);
        _watch = threats[0];
        if (ok)
        {
            _spot = spot; _hasCover = true; BotCover.Take(spot.pos);
            _agent.SetDestination(spot.pos);
        }
        else Goto(Feet + (Feet - threats[0]).normalized * 12f);       // nothing to hide behind: just away
        return true;
    }

    void ReleaseCover()
    {
        if (_hasCover) BotCover.Release(_spot.pos);
        _hasCover = false;
    }

    void Duck()
    {
        _phase = Phase.Down; _downAt = -1f;
        if (_hasCover && _agent.isOnNavMesh) _agent.SetDestination(_spot.pos);
        _phaseUntil = Time.time + (_why == Why.Hold ? Random.Range(3f, 6f) : _why == Why.Bound ? Random.Range(0.4f, 1f) : Random.Range(0.8f, 1.8f)) + _stress * 1.8f;
    }

    void Rise()
    {
        _phase = Phase.Up; _peeks++;
        if (_hasCover && _spot.kind == BotCover.Kind.Corner) _agent.SetDestination(_spot.step);
        _phaseUntil = Time.time + (_why == Why.Bound ? Random.Range(0.9f, 1.5f) : Random.Range(1.5f, 3f));
    }

    void CoverThink(bool see, float dist)
    {
        float now = Time.time;
        switch (_phase)
        {
            case Phase.Go:
                if (now >= _phaseUntil || (!_agent.pathPending && _agent.remainingDistance < 0.6f)) Duck();
                else if (see && dist < 5f) SetState(State.Engage, 0f);          // ran into him
                break;

            case Phase.Down:
                if (_downAt < 0f && !_agent.pathPending && _agent.remainingDistance < 0.35f) { _downAt = now; _phaseUntil = Mathf.Max(_phaseUntil, now + 0.6f); }
                if (_downAt < 0f && now < _phaseUntil + 2f) break;                      // still stepping back
                if (see && now - _downAt < 0.45f) see = false;                          // just getting down
                if (now < _blindUntil || (Reloading && !see)) break;
                if (_why == Why.Hide)
                {
                    if (see && dist < 10f) SetState(State.Engage, 0f);                  // found: defend yourself
                    else if (see && now >= _nextCover) GoCover(Why.Hide, true);         // still in sight here: further away
                    else if (_health.Current >= 70f || now - _coverSince > 14f) SetState(State.Hunt, 0f);
                    break;
                }
                if (see || now >= _phaseUntil) Rise();                                  // he came round: shoot back at once
                break;

            case Phase.Up:
                if (see) { _quiet = 0; if (_why == Why.Bound || _why == Why.Hold) { _why = Why.Fight; _peekMax = Random.Range(2, 4); } }
                if (now < _phaseUntil) break;
                if (!see) _quiet++;
                if (_peeks < _peekMax && _quiet < 2) Duck();
                else Next(see, dist);
                break;
        }
    }

    // Done at this place: go on.
    void Next(bool see, float dist)
    {
        if (_why == Why.Hold) { SetState(State.Hunt, 0f); return; }
        if (see || Time.time - _threatTime < 3f)
        {
            // the enemy shoots from there: advance while a friend keeps him busy, else another place or the same again
            if ((FriendCovers() || Random.value < 0.5f) && _stress < 0.7f && GoCover(Why.Bound, false)) return;
            if (Random.value < 0.4f && GoCover(Why.Fight, false)) return;
            _peeks = 0; _quiet = 0; Duck();
            return;
        }
        bool near = _target != null && Time.time - _lastSeenTime < Memory && dist < 30f;
        SetState(near && (_role != Role.Support || !Match.HasPoints) ? State.Search : State.Hunt, 9f);
        _nextBound = Time.time + 0.4f;
    }

    // a friend close by is shooting
    bool FriendCovers()
    {
        if (Match.FFA) return false;
        foreach (var b in All)
            if (b != null && b != this && b._score != null && b._score.Team == _score.Team && Time.time - b._lastShot < 1.5f
                && (b.transform.position - transform.position).sqrMagnitude < 30f * 30f) return true;
        return false;
    }

    void CoverAct(bool canShoot)
    {
        Vector3 danger = _target != null ? _lastSeenPos + Vector3.up * 1.3f : _watch;
        switch (_phase)
        {
            case Phase.Go:
                float left = _agent.pathPending ? 9f : _agent.remainingDistance;
                if (canShoot && left < 5f) { Pace(Run, false); Look(AimPoint(_target, false)); Shoot(); }     // side-steps in, shooting
                else { Pace(Sprint, false); LookAhead(); }
                break;

            case Phase.Down:
                bool low = !_hasCover || _spot.kind != BotCover.Kind.Corner || _why == Why.Hide || _stress > 0.5f;
                bool there = !_agent.pathPending && _agent.remainingDistance < 1f;
                Pace(there ? Walk : Run, low && there);
                if (_why == Why.Hold && _target == null) Scan(); else Look(danger);
                if (!Reloading && _ammo < _magSize * 0.6f) StartReload();
                if (canShoot) Shoot();
                break;

            case Phase.Up:
                Pace(2.6f, false);
                if (canShoot) { Look(AimPoint(_target, false)); Shoot(); }
                else { if (_target == null) Scan(); else Look(danger); Suppress(); }
                break;
        }
    }

    void Shoot() => TryShoot(AimPoint(_target, _headOnly || Random.value < _headshotChance), false);

    // Covering fire at the place he disappeared, so a friend can move (or he stays down).
    void Suppress()
    {
        if (_target == null || Reloading || _ammo < 4) return;
        float gone = Time.time - _lastSeenTime;
        if (gone < 0.3f || gone > (_role == Role.Support ? 3.5f : 1.2f) || Vector3.Distance(Feet, _lastSeenPos) > _range) return;
        TryShoot(_lastSeenPos + Vector3.up * 1.25f, true);
    }

    // looks round slowly
    void Scan()
    {
        if (Time.time >= _nextScan)
        {
            _nextScan = Time.time + Random.Range(1.4f, 3f);
            Vector3 f = _watch - Feet; f.y = 0f;
            _scan = Feet + Quaternion.Euler(0f, Random.Range(-55f, 55f), 0f) * (f.sqrMagnitude > 1f ? f.normalized : transform.forward) * 15f + Vector3.up * 1.5f;
        }
        Look(_scan, 3.5f);
    }

    // ------------------------------------------------------------------ squad call-outs
    // "Enemy spotted!" - friends within 50 m learn where he is; everyone then moves with care, from their own side.
    void Callout(Health enemy)
    {
        if (_score == null || Match.FFA) return;      // no friends to tell in deathmatch
        foreach (var b in All)
        {
            if (b == null || b == this || b._score == null || b._score.Team != _score.Team) continue;
            if (b._health != null && b._health.IsDead) continue;
            if ((b.transform.position - transform.position).sqrMagnitude > 50f * 50f) continue;
            b.Know(enemy, _lastSeenPos, Time.time - 0.5f);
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

    // ------------------------------------------------------------------ moving
    void Pace(float speed, bool crouch)
    {
        _agent.speed = crouch ? Mathf.Min(speed, Sneak) : speed;
        if (Crouched != crouch) Crouched = crouch;
    }

    void LookAhead()
    {
        _agent.updateRotation = true;
        AimPitch = Mathf.MoveTowards(AimPitch, 0f, 60f * Time.deltaTime);
    }

    void Look(Vector3 at, float speed = 10f)
    {
        _agent.updateRotation = false;
        Vector3 to = at - Eye();
        float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
        AimPitch = Mathf.Lerp(AimPitch, Mathf.Clamp(pitch, -60f, 60f), speed * Time.deltaTime);
        Vector3 flat = at - transform.position; flat.y = 0f;
        if (flat.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), speed * Time.deltaTime);
    }

    void Goto(Vector3 wanted)
    {
        wanted = MapSector.Clamp(wanted);
        if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            _agent.SetDestination(hit.position);
    }

    // Wants to walk but does not get on (another bot in the door, a corner): first a new way, then a small step aside.
    Vector3 _wasAt; float _nextCheck; int _stuck;
    void Unstick()
    {
        if (Time.time < _nextCheck) return;
        _nextCheck = Time.time + 1f;
        bool wants = _agent.hasPath && !_agent.pathPending && _agent.remainingDistance > 1.3f;
        bool moved = (transform.position - _wasAt).sqrMagnitude > 0.35f * 0.35f;
        _wasAt = transform.position;
        if (!wants || moved) { _stuck = 0; return; }
        _stuck++;
        if (_stuck == 2 || _stuck == 4)
        {
            Unstuck++;
            _agent.ResetPath(); _route.Clear(); _preyUntil = 0f; _strafeDir = -_strafeDir;
            SetState(State.Hunt, 0f);
        }
        else if (_stuck >= 6)
        {
            _stuck = 0; Warped++;
            Vector2 r = Random.insideUnitCircle.normalized * 1.5f;
            if (NavMesh.SamplePosition(Feet + new Vector3(r.x, 0f, r.y), out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) _agent.Warp(hit.position);
        }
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
