using System.Collections.Generic;
using Mirror;
using UnityEngine;

// Thrown grenades and launcher rounds. The same small deterministic integrator runs on the server (which decides
// where it blows up and who gets hurt) and on every client (the visual copy), so no physics object has to be synced.
public static class ProjectileSim
{
    public const float Step = 1f / 60f;
    public const float Radius = 0.06f;
    const int Mask = ~(1 << 2);

    // Advances one fixed step. Returns true when it touched something this step (impact rounds explode then).
    public static bool Advance(ref Vector3 pos, ref Vector3 vel, float bounce, Transform ignore, out Vector3 hitPoint)
    {
        hitPoint = pos;
        vel += Physics.gravity * Step;
        Vector3 move = vel * Step;
        float len = move.magnitude;
        if (len < 1e-5f) return false;
        Vector3 dir = move / len;
        if (Cast(pos, dir, len, ignore, out RaycastHit hit))
        {
            hitPoint = hit.point;
            pos = hit.point + hit.normal * (Radius + 0.005f);
            // reflect + lose energy; rolling friction along the surface
            Vector3 n = hit.normal;
            Vector3 vn = Vector3.Dot(vel, n) * n, vt = vel - vn;
            vel = vt * 0.62f - vn * bounce;
            if (vel.sqrMagnitude < 0.3f && n.y > 0.6f) vel = Vector3.zero;
            return true;
        }
        pos += move;
        return false;
    }

    static bool Cast(Vector3 pos, Vector3 dir, float len, Transform ignore, out RaycastHit hit)
    {
        var hits = Physics.SphereCastAll(pos, Radius, dir, len, Mask, QueryTriggerInteraction.Ignore);
        hit = default; float best = float.MaxValue; bool any = false;
        foreach (var h in hits)
        {
            if (h.distance <= 0f && h.point == Vector3.zero) continue;      // started inside: ignore
            if (ignore != null && h.collider.transform.IsChildOf(ignore)) continue;
            if (h.distance < best) { best = h.distance; hit = h; any = true; }
        }
        return any;
    }

    // Path for the aiming arc (first bounce shown, then a short roll).
    public static int Predict(Vector3 pos, Vector3 vel, float bounce, Transform ignore, Vector3[] buf, out Vector3 land, out Vector3 landNormal, int stepsPerPoint = 2)
    {
        int n = 0; land = pos; landNormal = Vector3.up;
        buf[n++] = pos;
        int bounces = 0;
        for (int i = 0; i < 60 * 4 && n < buf.Length; i++)
        {
            bool hit = Advance(ref pos, ref vel, bounce, ignore, out Vector3 hp);
            if (hit)
            {
                bounces++;
                if (bounces == 1)
                {
                    land = hp;
                    if (Physics.Raycast(hp + Vector3.up * 0.2f, Vector3.down, out var g, 0.6f, Mask, QueryTriggerInteraction.Ignore)) landNormal = g.normal;
                }
                buf[n++] = pos;
                if (bounces >= 2) break;
                continue;
            }
            if (i % stepsPerPoint == 0) buf[n++] = pos;
            if (vel.sqrMagnitude < 0.01f) break;
        }
        return n;
    }
}

// Visual copy of a flying grenade / launcher round on one client.
public class ProjectileView : MonoBehaviour
{
    static readonly Dictionary<int, ProjectileView> Live = new Dictionary<int, ProjectileView>();

    int _id; Vector3 _pos, _vel; float _bounce, _age, _life; Transform _ignore; bool _impact, _face;
    float _acc; Vector3 _prev;
    TrailRenderer _trail;

    public static void Spawn(int id, GameObject model, Vector3 pos, Vector3 vel, bool impactRound, float life, Transform ignore, bool trail = true, bool faceVelocity = true)
    {
        GameObject go;
        if (model != null) { go = Instantiate(model, pos, Quaternion.LookRotation(vel.sqrMagnitude > 0.01f ? vel : Vector3.forward)); foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c); }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * 0.09f;
            go.transform.position = pos;
        }
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
        var v = go.AddComponent<ProjectileView>();
        v._id = id; v._pos = v._prev = pos; v._vel = vel; v._impact = impactRound; v._life = life; v._ignore = ignore; v._face = impactRound && faceVelocity;
        v._bounce = impactRound ? 0f : 0.33f;
        if (impactRound && trail)
        {
            v._trail = go.AddComponent<TrailRenderer>();
            v._trail.time = 0.25f; v._trail.widthMultiplier = 0.06f;
            v._trail.material = new Material(Shader.Find("Sprites/Default"));
            v._trail.startColor = new Color(1f, 0.9f, 0.7f, 0.8f); v._trail.endColor = new Color(0.6f, 0.6f, 0.6f, 0f);
        }
        if (Live.TryGetValue(id, out var old) && old != null) Destroy(old.gameObject);
        Live[id] = v;
    }

    // Server said it exploded: remove the visual (the explosion effect is played by the caller).
    public static void Remove(int id)
    {
        if (Live.TryGetValue(id, out var v) && v != null) Destroy(v.gameObject);
        Live.Remove(id);
    }

    void Update()
    {
        _age += Time.deltaTime;
        if (_age > _life + 1.5f) { Live.Remove(_id); Destroy(gameObject); return; }
        _acc += Time.deltaTime;
        while (_acc >= ProjectileSim.Step)
        {
            _acc -= ProjectileSim.Step;
            _prev = _pos;
            if (_vel.sqrMagnitude <= 0f) continue;
            bool hit = ProjectileSim.Advance(ref _pos, ref _vel, _bounce, _ignore, out _);
            if (hit)
            {
                if (_impact) { _vel = Vector3.zero; break; }
                float spd = _vel.magnitude;
                var cat = WeaponCatalog.I;
                if (cat != null && spd > 1.2f) CombatFX.PlayAt(cat.grenadeBounce, _pos, Mathf.Clamp01(spd / 10f), Random.Range(0.9f, 1.1f), 2f, 35f);
            }
        }
        float a = _acc / ProjectileSim.Step;
        transform.position = Vector3.Lerp(_prev, _pos, a);
        if (_vel.sqrMagnitude > 0.2f)
        {
            if (_face) transform.rotation = Quaternion.LookRotation(_vel);
            else transform.Rotate(new Vector3(540f, 120f, 0f) * Time.deltaTime, Space.Self);
        }
    }
}

// Server-side flight + blast damage (shared by GrenadeThrower and the launcher in WeaponController).
public static class Explosives
{
    static int _nextId = 1;
    public static int NewId() => _nextId++ & 0x7fffffff;

    // Runs the flight on the server; calls onExplode(pos) at fuse end (or on first touch for impact rounds).
    public static System.Collections.IEnumerator ServerFlight(Vector3 pos, Vector3 vel, bool impactRound, float fuse, Transform ignore, System.Action<Vector3> onExplode, System.Action<Vector3> onLand = null)
    {
        float t = 0f, acc = 0f;
        float bounce = impactRound ? 0f : 0.33f;
        bool armed = false;
        while (t < fuse)
        {
            acc += Time.deltaTime; t += Time.deltaTime;
            while (acc >= ProjectileSim.Step)
            {
                acc -= ProjectileSim.Step;
                if (vel.sqrMagnitude <= 0f) continue;
                bool hit = ProjectileSim.Advance(ref pos, ref vel, bounce, ignore, out Vector3 hp);
                if (hit && onLand != null && vel.sqrMagnitude < 25f) { onLand(pos); onLand = null; }      // slow now: bots notice it
                if (hit && impactRound)
                {
                    armed = true; pos = hp; break;
                }
            }
            if (armed) break;
            yield return null;
        }
        onExplode(pos);
    }

    [Server]
    public static void ServerBlast(Vector3 pos, float radius, float maxDamage, NetworkIdentity attacker)
    {
        var done = new HashSet<Health>();
        foreach (var c in Physics.OverlapSphere(pos, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            var h = c.GetComponentInParent<Health>();
            if (h == null || h.IsDead || !done.Add(h)) continue;
            Vector3 centre = c.bounds.center;
            var cc = h.GetComponent<Collider>();
            if (cc != null) centre = cc.bounds.center;
            float d = Vector3.Distance(pos, centre);
            float k = 1f - Mathf.Clamp01(d / radius);
            k = k * k * 0.75f + k * 0.25f;
            // walls soak most of the blast
            if (Physics.Linecast(pos + Vector3.up * 0.25f, centre, out var block, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && block.collider.GetComponentInParent<Health>() != h)
                k *= 0.25f;
            float dmg = maxDamage * k;
            if (dmg < 2f) continue;
            h.ServerTakeDamage(dmg, attacker, true);
        }
        // bots nearby hear it and react like being shot at
        BotBrain.NotifyBlast(pos, radius * 2f, attacker);
    }
}
