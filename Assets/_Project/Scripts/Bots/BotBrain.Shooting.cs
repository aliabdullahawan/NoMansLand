using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

// What the bot sees, and its gun: bursts, recoil, reloads, the effects on every screen.
public partial class BotBrain
{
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

    // blind = at a place, not at somebody it sees (covering fire)
    void TryShoot(Vector3 aim, bool blind)
    {
        if (Reloading) return;
        if (Time.time < _nextFire) return;
        if (!blind && Time.time - _seenSince < _react) return;

        if (_ammo <= 0) { StartReload(); return; }

        Vector3 origin = Eye();
        // the gun has to point there first
        Vector3 flat = aim - origin; flat.y = 0f;
        if (Vector3.Dot(transform.forward, flat.normalized) < 0.9f) return;

        // Never shoot through a teammate: sidestep instead.
        if (Physics.Linecast(origin, aim, out RaycastHit block, SightMask, QueryTriggerInteraction.Ignore))
        {
            var bs = block.collider.GetComponentInParent<PlayerScore>();
            if (bs != null && bs != _score && _score != null && !Match.Enemies(bs, _score))
            {
                _strafeDir = -_strafeDir;
                if (_state == State.Engage) Goto(Feet + Vector3.Cross(Vector3.up, (aim - origin).normalized) * _strafeDir * 3f);
                _nextFire = Time.time + 0.4f;
                return;
            }
        }

        if (_burstLeft <= 0) { _burstLeft = PickBurst(); _burstShots = 0; }

        // Recoil: the longer the burst, the worse the aim.
        int shotInBurst = _burstShots++;
        float err = _aimError * (Crouched ? 0.7f : 1f) * (_agent.velocity.sqrMagnitude > 1f ? 1.5f : 1f)
                    * (1f + Mathf.Min(shotInBurst, 10) * 0.06f) * (1f + _stress * 0.5f) * (blind ? 2f : 1f);
        // Bots against bots: straighter and harder, so their fights end (shots at people stay as the difficulty says).
        bool botTarget = _target != null && _target.GetComponent<BotBrain>() != null;
        if (botTarget) err *= 0.5f;
        Vector3 dir = ((aim - origin).normalized + Random.insideUnitSphere * err).normalized;

        if (Physics.Raycast(origin, dir, out RaycastHit hit, _range, SightMask, QueryTriggerInteraction.Ignore))
        {
            var h = hit.collider.GetComponentInParent<Health>();
            if (h != null && h != _health)
            {
                var hb = hit.collider.GetComponent<Hitbox>();
                float dmg = _damage * (hb != null && hb.isHead ? 2f : 1f);
                if (botTarget && h == _target) dmg *= 2f;
                h.ServerTakeDamage(dmg, netIdentity);
            }
        }
        NotifyShot(origin, dir, _score != null ? _score.Team : -1, netIdentity);
        RpcShotFX(origin, dir, Random.Range(1, int.MaxValue));

        _lastShot = Time.time;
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
        if (_state == State.Engage) GoCover(Why.Fight, true);
        else if (_state == State.Cover && _phase == Phase.Up) { Duck(); _phaseUntil = Mathf.Max(_phaseUntil, _reloadEnd); }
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
        if (_col != null) { var b = _col.bounds; return new Vector3(b.center.x, b.max.y - 0.25f, b.center.z); }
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
        return s != null && h != _health && (_score == null || Match.Enemies(_score, s));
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

    // His chest or at least his head in clear view? Enemies behind its back are not seen, only heard (within 6 m).
    bool CanSee(Health h, out bool headOnly)
    {
        headOnly = false;
        Vector3 from = Eye(), chest = AimPoint(h, false), to = chest - from;
        float d = to.magnitude;
        if (d > _range * 1.2f) return false;
        if (d > 6f && h != _target)
        {
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            if (Vector3.Dot(transform.forward, flat.normalized) < -0.1f) return false;      // about 190 degrees
        }
        if (GrenadeFX.SmokeBlocks(from, chest)) return false;   // smoke in between
        if (Clear(from, chest, h)) return true;
        headOnly = true;
        return Clear(from, AimPoint(h, true), h);
    }

    static bool Clear(Vector3 from, Vector3 to, Health h) =>
        !Physics.Linecast(from, to, out RaycastHit hit, SightMask, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<Health>() == h;

    Health VisibleEnemy(out bool headOnly)
    {
        headOnly = false;
        if (Time.time < _blindUntil) return null;          // flashed
        Health best = null; float bestD = float.MaxValue;
        foreach (var s in PlayerScore.All)
        {
            if (s == null || s == _score || (_score != null && !Match.Enemies(_score, s))) continue;
            var h = s.Hp;
            if (h == null || h.IsDead) continue;
            float d = Vector3.Distance(transform.position, h.transform.position);
            if (d > _range * 1.2f) continue;
            // Priority: whoever is shooting at me, then weak enemies, then the closest.
            float score = d;
            if (_threat != null && Time.time - _threatTime < 4f && _threat.gameObject == s.gameObject) score -= 15f;
            score -= (100f - h.Current) * 0.08f;
            if (h == _target) score -= 3f; // stick with the current target
            if (score >= bestD || !CanSee(h, out bool head)) continue;
            bestD = score; best = h; headOnly = head;
        }
        return best;
    }

    Health NearestEnemy()
    {
        Health best = null; float bestD = float.MaxValue;
        foreach (var s in PlayerScore.All)
        {
            if (s == null || s == _score) continue;
            if (_score != null && !Match.Enemies(_score, s)) continue;
            var h = s.Hp;
            if (h == null || h.IsDead) continue;
            float d = Vector3.Distance(transform.position, h.transform.position);
            if (d < bestD) { bestD = d; best = h; }
        }
        return best;
    }
}
