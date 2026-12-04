using UnityEngine;
using Mirror;

public class Health : NetworkBehaviour
{
    [SerializeField] float _maxHealth = 100f;
    [SerializeField] bool _autoRespawn = false;
    [SerializeField] float _respawnDelay = 3f;
    [SerializeField] GameObject _visual;

    [SyncVar(hook = nameof(OnHealthChanged))]
    public float Current = 100f;

    [SyncVar(hook = nameof(OnDeadChanged))]
    public bool IsDead;

    public float Max => _maxHealth;
    public float Normalized => _maxHealth > 0f ? Current / _maxHealth : 0f;

    public event System.Action<float> OnDamaged;
    public event System.Action OnDied;
    // Server-only: (damage, attacker). Bots use it to react (take cover, turn to the shooter).
    public event System.Action<float, NetworkIdentity> ServerDamaged;

    public override void OnStartServer()
    {
        Current = _maxHealth;
        IsDead = false;
    }

    [Server]
    public void ServerTakeDamage(float amount, NetworkIdentity attacker)
    {
        if (IsDead || amount <= 0f) return;
        if (MatchManager.Instance != null && MatchManager.Instance.MatchOver) return; // no kills after the timer ends

        // Friendly fire guard: same-team players can't damage each other.
        if (attacker != null && attacker != netIdentity)
        {
            var a = attacker.GetComponent<PlayerScore>();
            var v = GetComponent<PlayerScore>();
            if (a != null && v != null && a.Team == v.Team) return;
        }

        Current = Mathf.Max(0f, Current - amount);
        ServerDamaged?.Invoke(amount, attacker);
        Debug.Log($"[Health] {name} took {amount:F1} → {Current:F1}/{_maxHealth}");

        if (Current <= 0f)
        {
            IsDead = true;
            var motor = GetComponent<PlayerMotor>();
            if (motor != null) motor.IsDead = true;
            
            Debug.Log($"[Health] {name} DIED");
            if (MatchManager.Instance != null)
                MatchManager.Instance.ServerRegisterKill(attacker, netIdentity);

            if (_autoRespawn)
                Invoke(nameof(ServerRespawn), _respawnDelay);
        }
    }


    [Server]
    void ServerRespawn()
    {
        Current = _maxHealth;
        IsDead = false;

        var motor = GetComponent<PlayerMotor>();
        if (motor != null) motor.IsDead = false;

        // Full health (above) and full ammo on every weapon.
        var weapons = GetComponent<WeaponController>();
        if (weapons != null) weapons.ServerRefillOnRespawn();

        ServerMoveToSpawn();
    }

    // Puts this combatant on its own team's spawn (falls back to the old spawn points).
    [Server]
    public void ServerMoveToSpawn()
    {
        var score = GetComponent<PlayerScore>();
        var motor = GetComponent<PlayerMotor>();
        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();

        Vector3 pos = default; Quaternion rot = Quaternion.identity;
        bool ok = score != null && TeamSpawn.Pick(score.Team, out pos, out rot);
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
        if (_visual != null) _visual.SetActive(!dead);
        else
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !dead;

        foreach (var c in GetComponentsInChildren<Collider>(true))
            if (!(c is CharacterController)) c.enabled = !dead;
    }
}
