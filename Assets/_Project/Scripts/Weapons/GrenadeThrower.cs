using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// Frag grenades. [4] takes the grenade out (pin pulled), hold the fire button to wind up: a red arc shows where it
// will fly and land - short hold = soft lob, long hold = far throw. Release throws, then the gun comes back.
// The server flies it with the same integrator as every client, blows it up after the fuse and applies the blast.
// Bots use ServerThrowAt.
public class GrenadeThrower : NetworkBehaviour
{
    [SyncVar] public int Count;

    public bool Active { get; private set; }       // grenade in hand (local player)
    public float Charge { get; private set; }      // 0..1 wind-up
    public bool Charging { get; private set; }
    public float ThrownAt { get; private set; } = -99f;

    const float ChargeTime = 1.1f, MinSpeed = 6f, MaxSpeed = 23f;

    LineRenderer _arc, _ring;
    readonly Vector3[] _buf = new Vector3[160];
    Transform _cam;
    Health _health;
    SoldierBody _body;

    void Awake()
    {
        _health = GetComponent<Health>();
        _body = GetComponent<SoldierBody>();
    }

    public override void OnStartServer() => ServerRefill();

    [Server]
    public void ServerRefill()
    {
        var cat = WeaponCatalog.I;
        Count = cat != null ? cat.grenadesPerLife : 2;
    }

    public override void OnStartLocalPlayer()
    {
        var cam = GetComponentInChildren<Camera>(true);
        _cam = cam != null ? cam.transform : transform;
        _arc = MakeLine("GrenadeArc", 0.035f);
        _ring = MakeLine("GrenadeLanding", 0.025f);
        _ring.loop = true;
    }

    LineRenderer MakeLine(string n, float w)
    {
        var go = new GameObject(n);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true; lr.widthMultiplier = w; lr.positionCount = 0;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = new Color(1f, 0.12f, 0.08f, 0.95f); lr.endColor = new Color(1f, 0.15f, 0.1f, 0.55f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
        lr.numCapVertices = 2;
        lr.enabled = false;
        return lr;
    }

    void OnDestroy()
    {
        if (_arc != null) Destroy(_arc.gameObject);
        if (_ring != null) Destroy(_ring.gameObject);
    }

    // ------------------------------------------------------------------ local input
    void Update()
    {
        if (!isLocalPlayer) return;
        bool dead = _health != null && _health.IsDead;
        var kb = Keyboard.current; var mouse = Mouse.current;
        if (dead || Cursor.lockState != CursorLockMode.Locked)
        {
            if (dead) { Active = false; }
            Charging = false; Charge = 0f; ShowArc(false);
            return;
        }

        if (kb != null)
        {
            if (kb.digit4Key.wasPressedThisFrame)
            {
                if (!Active && Count > 0) Equip(true);
                else if (Active) Equip(false);
            }
            if (Active && (kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame)) Equip(false);
        }

        if (!Active) { ShowArc(false); return; }
        if (Time.time - ThrownAt < 0.45f) { ShowArc(false); return; }   // follow-through
        if (Count <= 0) { Equip(false); return; }

        if (mouse != null && mouse.leftButton.isPressed)
        {
            Charging = true;
            Charge = Mathf.Clamp01(Charge + Time.deltaTime / ChargeTime);
            if (mouse.rightButton.wasPressedThisFrame) { Charging = false; Charge = 0f; ShowArc(false); return; } // cancel
            Aim(out Vector3 o, out Vector3 v);
            DrawArc(o, v);
        }
        else if (Charging)
        {
            Charging = false;
            Aim(out Vector3 o, out Vector3 v);
            ShowArc(false);
            ThrownAt = Time.time;
            Charge = 0f;
            CmdThrow(o, v);
            Invoke(nameof(Unequip), 0.5f);   // gun comes back after the throw
        }
        else ShowArc(false);
    }

    void Unequip() => Equip(false);

    void Equip(bool on)
    {
        if (Active == on) return;
        Active = on; Charging = false; Charge = 0f;
        var cat = WeaponCatalog.I;
        if (on && cat != null) CombatFX.Play2D(cat.grenadePin, 0.7f);
        if (!on) ShowArc(false);
    }

    void Aim(out Vector3 origin, out Vector3 vel)
    {
        Vector3 f = _cam.forward;
        origin = _cam.position + f * 0.45f + _cam.right * 0.18f - _cam.up * 0.05f;
        // throws leave a little above the crosshair
        Vector3 dir = Quaternion.AngleAxis(-7f, _cam.right) * f;
        float speed = Mathf.Lerp(MinSpeed, MaxSpeed, Mathf.SmoothStep(0f, 1f, Charge));
        vel = dir * speed;
        var motor = GetComponent<CharacterController>();
        if (motor != null) vel += Vector3.ProjectOnPlane(motor.velocity, Vector3.up) * 0.5f;
    }

    void DrawArc(Vector3 o, Vector3 v)
    {
        int n = ProjectileSim.Predict(o, v, 0.33f, transform, _buf, out Vector3 land, out Vector3 nrm);
        _arc.positionCount = n;
        _arc.SetPositions(_buf);
        _arc.enabled = n > 1;
        const int seg = 28;
        _ring.positionCount = seg;
        Quaternion r = Quaternion.FromToRotation(Vector3.up, nrm);
        float rad = 0.55f;
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            _ring.SetPosition(i, land + nrm * 0.04f + r * new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad));
        }
        _ring.enabled = true;
    }

    void ShowArc(bool on)
    {
        if (_arc != null) _arc.enabled = on;
        if (_ring != null) _ring.enabled = on;
    }

    // ------------------------------------------------------------------ network
    [Command]
    void CmdThrow(Vector3 origin, Vector3 vel)
    {
        if (Count <= 0 || (_health != null && _health.IsDead)) return;
        if ((origin - transform.position).sqrMagnitude > 4f * 4f) return;
        if (vel.magnitude > MaxSpeed + 8f) vel = vel.normalized * (MaxSpeed + 8f);
        ServerLaunch(origin, vel);
    }

    [Server]
    void ServerLaunch(Vector3 origin, Vector3 vel)
    {
        var cat = WeaponCatalog.I;
        float fuse = cat != null ? cat.grenadeFuse : 3.2f;
        float radius = cat != null ? cat.grenadeRadius : 7.5f;
        float dmg = cat != null ? cat.grenadeDamage : 140f;
        Count--;
        int id = Explosives.NewId();
        RpcThrown(id, origin, vel);
        var who = netIdentity;
        StartCoroutine(Explosives.ServerFlight(origin, vel, false, fuse, transform, p =>
        {
            RpcExplode(id, p);
            Explosives.ServerBlast(p, radius, dmg, who);
        }));
    }

    // Bot throw: lob onto a point with a ~38 degree arc.
    [Server]
    public bool ServerThrowAt(Vector3 from, Vector3 target)
    {
        if (Count <= 0) return false;
        Vector3 flat = target - from; float h = flat.y; flat.y = 0f;
        float d = flat.magnitude;
        if (d < 4f || d > 32f) return false;
        float g = -Physics.gravity.y, ang = 38f * Mathf.Deg2Rad;
        float den = 2f * Mathf.Cos(ang) * Mathf.Cos(ang) * (d * Mathf.Tan(ang) - h);
        if (den <= 0.01f) return false;
        float speed = Mathf.Sqrt(g * d * d / den);
        if (float.IsNaN(speed) || speed > MaxSpeed + 4f) return false;
        Vector3 dir = flat / d * Mathf.Cos(ang) + Vector3.up * Mathf.Sin(ang);
        // a bit of human error
        dir = Quaternion.Euler(Random.Range(-3f, 3f), Random.Range(-5f, 5f), 0f) * dir;
        ServerLaunch(from, dir * speed * Random.Range(0.93f, 1.05f));
        return true;
    }

    [ClientRpc]
    void RpcThrown(int id, Vector3 origin, Vector3 vel)
    {
        var cat = WeaponCatalog.I;
        if (_body != null) _body.Throw();
        if (cat != null)
        {
            if (isLocalPlayer) CombatFX.Play2D(cat.grenadeThrow, 0.8f);
            else CombatFX.PlayAt(cat.grenadeThrow, origin, 0.7f, 1f, 2f, 30f);
        }
        ProjectileView.Spawn(id, cat != null ? cat.grenadeModel : null, origin, vel, false, cat != null ? cat.grenadeFuse : 3.2f, transform);
    }

    [ClientRpc]
    void RpcExplode(int id, Vector3 pos)
    {
        ProjectileView.Remove(id);
        var cat = WeaponCatalog.I;
        CombatFX.Explosion(pos, cat != null ? cat.grenadeRadius : 7.5f, false);
    }

    void OnGUI()
    {
        if (!isLocalPlayer || (_health != null && _health.IsDead)) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleRight, richText = true };
        string c = Active ? "<color=#ff5a4a>" : "<color=#dddddd>";
        GUI.Label(new Rect(Screen.width - 260f, Screen.height - 118f, 240f, 24f), c + "GRENADE x" + Count + "  [4]</color>", st);
        if (Active && Charging)
        {
            float w = 160f;
            var r = new Rect(Screen.width / 2f - w / 2f, Screen.height / 2f + 60f, w, 8f);
            GUI.color = new Color(0f, 0f, 0f, 0.5f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.2f, 0.12f, 0.95f); GUI.DrawTexture(new Rect(r.x, r.y, w * Charge, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
