using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct SupplyMsg : NetworkMessage
{
    public ulong up;     // bit i = supply spot i is open
}

// Ammo supply crates. Each match the server opens a random share of the map's supply spots; a living player
// who walks onto an open one while missing spare rounds (or a frag) is restocked, and that crate is gone for
// RespawnTime seconds. The open set goes to every client once a second and on every change (late joiners
// catch up within a second). Bots carry their own ammo and ignore the crates.
public class SupplyNet : MonoBehaviour
{
    public const float PickupRadius = 1.6f, RespawnTime = 40f, OpenShare = 0.7f;
    const int MinOpenPerSector = 3;
    const int Max = 64;

    static SupplyNet _i;
    static ulong _clientUp;

    ulong _up, _open;
    readonly float[] _back = new float[Max];
    float _nextCheck, _nextSend;
    bool _picked, _registered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null) return;
        var go = new GameObject("SupplyNet");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<SupplyNet>();
    }

    /// <summary>Is supply spot i open right now (as this machine knows it)?</summary>
    public static bool IsUp(int i)
    {
        if (i < 0 || i >= Max) return false;
        ulong m = NetworkServer.active && _i != null ? _i._up : _clientUp;
        return (m & (1UL << i)) != 0;
    }

    void OnEnable() => SceneManager.sceneLoaded += OnScene;
    void OnDisable() => SceneManager.sceneLoaded -= OnScene;

    void OnScene(Scene s, LoadSceneMode mode)
    {
        _picked = false;
        _up = _open = 0;
        _clientUp = 0;
        Apply(0);
    }

    void Update()
    {
        // Mirror drops client handlers on every disconnect: register again for each client session
        if (NetworkClient.active && !_registered)
        {
            NetworkClient.ReplaceHandler<SupplyMsg>(OnMsg, false);
            _registered = true;
        }
        else if (!NetworkClient.active && _registered)
        {
            _registered = false;
            _clientUp = 0;
            if (!NetworkServer.active) Apply(0);
        }

        if (!NetworkServer.active) { _picked = false; return; }
        if (SupplyCrate.All.Count == 0) return;
        if (!_picked) Pick();

        float now = Time.time;
        bool changed = false;
        for (int i = 0; i < Max; i++)
        {
            ulong b = 1UL << i;
            if ((_open & b) != 0 && (_up & b) == 0 && now >= _back[i]) { _up |= b; changed = true; }
        }
        if (now >= _nextCheck)
        {
            _nextCheck = now + 0.2f;
            changed |= Pickups(now);
        }
        if (changed) { Apply(_up); Send(); }
        else if (now >= _nextSend) Send();
    }

    void Pick()
    {
        _picked = true;
        _open = 0;
        foreach (var c in SupplyCrate.All)
            if (c != null && c.index >= 0 && c.index < Max && Random.value < OpenShare) _open |= 1UL << c.index;
        // at least a few open in every sector (a one-sector match must not end up with one crate)
        for (int s = 0; s < MapSector.Names.Length; s++)
        {
            var closed = new System.Collections.Generic.List<SupplyCrate>();
            int open = 0;
            foreach (var c in SupplyCrate.All)
            {
                if (c == null || BattleMap.SectorAt(c.transform.position) != s || c.index < 0 || c.index >= Max) continue;
                if ((_open & (1UL << c.index)) != 0) open++; else closed.Add(c);
            }
            while (open < MinOpenPerSector && closed.Count > 0)
            {
                int k = Random.Range(0, closed.Count);
                _open |= 1UL << closed[k].index;
                closed.RemoveAt(k);
                open++;
            }
        }
        _up = _open;
        for (int i = 0; i < Max; i++) _back[i] = 0f;
        Apply(_up);
        Send();
    }

    bool Pickups(float now)
    {
        bool changed = false;
        foreach (var conn in NetworkServer.connections.Values)
        {
            var id = conn != null ? conn.identity : null;
            if (id == null) continue;
            var hp = id.GetComponent<Health>();
            var wc = id.GetComponent<WeaponController>();
            if (hp == null || wc == null || hp.IsDead) continue;
            Vector3 p = id.transform.position;
            foreach (var c in SupplyCrate.All)
            {
                if (c == null || c.index < 0 || c.index >= Max) continue;
                ulong b = 1UL << c.index;
                if ((_up & b) == 0) continue;
                Vector3 d = c.transform.position - p;
                if (d.y > 2.2f || d.y < -2.2f || d.x * d.x + d.z * d.z > PickupRadius * PickupRadius) continue;
                // nothing missing: the crate stays for someone else
                if (wc.NeedsSupplies() && wc.ServerRestock())
                {
                    _up &= ~b;
                    _back[c.index] = now + RespawnTime;
                    changed = true;
                }
                break;
            }
        }
        return changed;
    }

    void Send()
    {
        _nextSend = Time.time + 1f;
        NetworkServer.SendToAll(new SupplyMsg { up = _up });
    }

    void OnMsg(SupplyMsg msg)
    {
        _clientUp = msg.up;
        if (!NetworkServer.active) Apply(msg.up);
    }

    static void Apply(ulong m)
    {
        foreach (var c in SupplyCrate.All)
            if (c != null) c.SetUp(c.index >= 0 && c.index < Max && (m & (1UL << c.index)) != 0);
    }
}
