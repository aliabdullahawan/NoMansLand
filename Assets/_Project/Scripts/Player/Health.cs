using UnityEngine;
using Mirror;

public class Health : NetworkBehaviour
{
    [SerializeField] float _maxHealth = 100f;
    [SerializeField] bool _autoRespawn = false;
    [SerializeField] float _respawnDelay = 3f;
    [SerializeField] GameObject _visual;

    [Header("Regeneration")]
    [Tooltip("Seconds without taking damage before health starts to come back.")]
    [SerializeField] float _regenDelay = 5f;
    [Tooltip("Health points per second while regenerating (slow).")]
    [SerializeField] float _regenPerSecond = 6f;
    float _lastHurt = -999f;

    [SyncVar(hook = nameof(OnHealthChanged))]
    public float Current = 100f;

    [SyncVar(hook = nameof(OnDeadChanged))]
    public bool IsDead;

    // The killing blow was a grenade / launcher blast (soldier plays the blown-away death).
    [SyncVar] public bool KilledByBlast;

    // Matches with capture points: a dead player picks where to deploy on the map (DeployMenu): the team's spawn zone or
    // a point the team holds. After DeployTimeout seconds without a choice they start in the spawn zone.
    public const float DeployTimeout = 15f;
    [SyncVar] public double DiedAt;
    public float RespawnDelay => _respawnDelay;
    public bool ChoosesDeploy => Match.HasPoints && GetComponent<PlayerMotor>() != null;

    public float Max => _maxHealth;
    public float Normalized => _maxHealth > 0f ? Current / _maxHealth : 0f;

    public event System.Action<float> OnDamaged;
    public event System.Action OnDied;
    // Server-only: (damage, attacker). Bots use it to react (take cover, turn to the shooter).
    public event System.Action<float, NetworkIdentity> ServerDamaged;

    public override void OnStartLocalPlayer()
    {
        if (GetComponent<PlayerMotor>() != null && GetComponent<DeployMenu>() == null)
            gameObject.AddComponent<DeployMenu>();
    }

    public override void OnStartServer()
    {
        Current = _maxHealth;
        IsDead = false;
    }

    // Server: who hurt this soldier and when (for assists). Cleared on death.
    readonly System.Collections.Generic.Dictionary<NetworkIdentity, float> _hurtBy = new System.Collections.Generic.Dictionary<NetworkIdentity, float>();
    const float AssistWindow = 12f;

    [Server]
    public void ServerTakeDamage(float amount, NetworkIdentity attacker, bool explosive = false, bool headshot = false)
    {
        if (IsDead || amount <= 0f) return;
        if (HealthTest.PlayersUnhurt && TryGetComponent(out PlayerMotor _)) return;
        if (MatchManager.Instance != null && MatchManager.Instance.MatchOver) return; // no kills after the timer ends
        if (!Match.Live) return;                                                       // warm-up: nobody gets hurt

        // Friendly fire guard: same-team players can't damage each other (in deathmatch everyone is an enemy).
        if (attacker != null && attacker != netIdentity)
        {
            var a = attacker.GetComponent<PlayerScore>();
            var v = GetComponent<PlayerScore>();
            if (a != null && v != null && !Match.Enemies(a, v)) return;
        }

        Current = Mathf.Max(0f, Current - amount);
        _lastHurt = Time.time;
        if (attacker != null && attacker != netIdentity) _hurtBy[attacker] = Time.time;
        ServerDamaged?.Invoke(amount, attacker);
        Debug.Log($"[Health] {name} took {amount:F1} → {Current:F1}/{_maxHealth}");

        if (Current <= 0f)
        {
            KilledByBlast = explosive;
            IsDead = true;
            var motor = GetComponent<PlayerMotor>();
            if (motor != null) motor.IsDead = true;
            
            Debug.Log($"[Health] {name} DIED");
            if (MatchManager.Instance != null)
            {
                var helpers = new System.Collections.Generic.List<NetworkIdentity>();
                foreach (var kv in _hurtBy)
                    if (kv.Key != null && kv.Key != attacker && Time.time - kv.Value <= AssistWindow) helpers.Add(kv.Key);
                MatchManager.Instance.ServerRegisterKill(attacker, netIdentity, headshot && !explosive, helpers);
            }
            _hurtBy.Clear();

            DiedAt = NetworkTime.time;
            if (_autoRespawn)
            {
                if (ChoosesDeploy) Invoke(nameof(ServerAutoDeploy), _respawnDelay + DeployTimeout);
                else Invoke(nameof(ServerRespawn), _respawnDelay);
            }
        }
    }


    // Sent by the local player's DeployMenu: -1 = the team's spawn zone, 0.. = a capture point (BattleMap.Points),
    // Match.BasePick + i = spawn zone SP i+1 (Capture).
    [Command]
    public void CmdDeploy(int point)
    {
        if (!IsDead || NetworkTime.time - DiedAt < _respawnDelay) return;
        if (Match.Over) return;
        CancelInvoke(nameof(ServerAutoDeploy));
        ServerDeploy(point);
    }

    [Server]
    void ServerAutoDeploy()
    {
        if (IsDead) ServerDeploy(-1);
    }

    [Server]
    void ServerDeploy(int point)
    {
        var score = GetComponent<PlayerScore>();
        ServerRevive();
        // the point can be lost while the map was open: then the spawn zone
        if (score != null && Capture.CanDeploy(point, score.Team) && TeamSpawn.PickPoint(point, score, score.Team, out var pos, out var rot)) ServerTeleport(pos, rot);
        else if (score != null && BattleMap.Available && Match.BaseOpen(point - Match.BasePick, score.Team)
                 && TeamSpawn.PickBase(score, score.Team, point - Match.BasePick, out pos, out rot)) ServerTeleport(pos, rot);
        else ServerMoveToSpawn();
    }

    /// <summary>The match starts after the warm-up: back to the team's start with full health and ammo.</summary>
    [Server]
    public void ServerStartOver()
    {
        CancelInvoke(nameof(ServerRespawn)); CancelInvoke(nameof(ServerAutoDeploy));
        ServerRevive();
        ServerMoveToSpawn();
    }

    [Server]
    void ServerRespawn()
    {
        ServerRevive();
        ServerMoveToSpawn();
    }

    // Health slowly comes back after a few seconds without damage (server; the SyncVar carries it to everyone).
    [ServerCallback]
    void Update()
    {
        if (IsDead || Current <= 0f || Current >= _maxHealth || _regenPerSecond <= 0f) return;
        if (Time.time - _lastHurt < _regenDelay) return;
        Current = Mathf.Min(_maxHealth, Current + _regenPerSecond * Time.deltaTime);
    }

    /// <summary>Seconds until regeneration starts (0 = regenerating or full). Server-side value.</summary>
    public float RegenDelay => _regenDelay;

    [Server]
    void ServerRevive()
    {
        _lastHurt = -999f;
        Current = _maxHealth;
        KilledByBlast = false;
        IsDead = false;

        var nades = GetComponent<GrenadeThrower>();
        if (nades != null) nades.ServerRefill();

        var motor = GetComponent<PlayerMotor>();
        if (motor != null) motor.IsDead = false;

        // Full health (above) and full ammo on every weapon.
        var weapons = GetComponent<WeaponController>();
        if (weapons != null) weapons.ServerRefillOnRespawn();
    }

    // Puts this combatant on its own team's spawn (falls back to the old spawn points).
    [Server]
    public void ServerMoveToSpawn()
    {
        var score = GetComponent<PlayerScore>();
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();

        Vector3 pos = default; Quaternion rot = Quaternion.identity;
        bool ok = score != null && TeamSpawn.PickStart(score, score.Team, agent != null, out pos, out rot);
        if (!ok)
        {
            if (agent != null && BotManager.Instance != null && BotManager.Instance.TryGetSpawn(out pos, out rot)) ok = true;
            else
            {
                Transform start = NetworkManager.singleton != null ? NetworkManager.singleton.GetStartPosition() : null;
                ok = start != null;
                pos = ok ? start.position : default; rot = ok ? start.rotation : Quaternion.identity;
            }
        }
        if (!ok) return;
        ServerTeleport(pos, rot);
    }

    [Server]
    void ServerTeleport(Vector3 pos, Quaternion rot)
    {
        var motor = GetComponent<PlayerMotor>();
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (motor != null) motor.ServerTeleport(pos, rot);
        else if (agent != null && agent.enabled) { agent.Warp(pos); transform.rotation = rot; }
        else transform.SetPositionAndRotation(pos, rot);
    }


    void OnHealthChanged(float oldValue, float newValue)
    {
        if (newValue < oldValue)
            OnDamaged?.Invoke(oldValue - newValue);

        if (newValue <= 0f && oldValue > 0f)
            OnDied?.Invoke();
    }

    void OnDeadChanged(bool oldValue, bool newValue)
    {
        ApplyDeadVisuals(newValue);
    }

    // Hide the body and stop it absorbing bullets while dead.
    // If no _visual is set (e.g. PF_Bot, whose mesh is on the root), hide renderers instead of
    // deactivating the root, which would also stop the respawn timer.
    void ApplyDeadVisuals(bool dead)
    {
        if (GetComponent<SoldierBody>() != null)
        {
            // the soldier model stays and plays its death; only stop the corpse absorbing bullets
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (!(c is CharacterController)) c.enabled = !dead;
            return;
        }
        if (_visual != null) _visual.SetActive(!dead);
        else
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !dead;

        foreach (var c in GetComponentsInChildren<Collider>(true))
            if (!(c is CharacterController)) c.enabled = !dead;
    }
}

/// <summary>Tests (benchmark): human players take no damage, so every run sees the same view.
/// Kept outside Health: Mirror does not allow static fields on network scripts.</summary>
public static class HealthTest
{
    public static bool PlayersUnhurt;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() => PlayersUnhurt = false;
}
