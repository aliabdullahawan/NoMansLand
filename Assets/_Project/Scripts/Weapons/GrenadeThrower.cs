using System.Collections;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// Grenades: [4] frag, [5] flash, [6] stun, [7] smoke, [8] molotov. The key takes that grenade out (pin pulled),
// the same key again puts it away. Hold the fire button to wind up: a red arc shows where it will fly and land -
// short hold = soft lob, long hold = far throw. Release throws, then the gun comes back.
// The server flies it with the same integrator as every client and sets it off after the fuse (the molotov on the
// first thing it touches); what each one does is in GrenadeFX. Bots use ServerThrowAt.
public class GrenadeThrower : NetworkBehaviour
{
    public const int Types = 5;
    public static readonly string[] Names = { "FRAG", "FLASH", "STUN", "SMOKE", "MOLOTOV" };
    static readonly float[] Fuses = { -1f, 1.6f, 2.0f, 1.8f, 6f };      // -1 = from the weapon catalog (frag)
    static readonly int[] PerLife = { -1, 1, 0, 1, 1 };                   // -1 = from the weapon catalog (frag); 0 = not carried (stun: taken out, the flashbang does it)
    /// <summary>The throwables a soldier carries, in picker order (the stun grenade was taken out).</summary>
    public static readonly GrenadeType[] Carried = { GrenadeType.Frag, GrenadeType.Flash, GrenadeType.Smoke, GrenadeType.Molotov };

    // counts of all five kinds, 4 bits each
    [SyncVar] int _packed;

    public int CountOf(GrenadeType t) => (_packed >> (4 * (int)t)) & 0xF;
    public int Count => CountOf(GrenadeType.Frag);                       // frags (bots)

    public bool Active { get; private set; }       // grenade in hand (local player)
    public GrenadeType Selected { get; private set; } = GrenadeType.Frag;
    /// <summary>The throwable the player picked (the grenade button / G takes this one out). Kept until changed,
    /// also between matches.</summary>
    public static GrenadeType Chosen
    {
        get
        {
            if (_chosen < 0) _chosen = Mathf.Clamp(PlayerPrefs.GetInt("NML_Nade", 0), 0, Types - 1);
            if (_chosen == (int)GrenadeType.Stun) _chosen = (int)GrenadeType.Flash;     // saved before the stun was taken out
            return (GrenadeType)_chosen;
        }
        private set { _chosen = (int)value; PlayerPrefs.SetInt("NML_Nade", _chosen); }
    }
    static int _chosen = -1;
    /// <summary>The local player's thrower (HUD, touch picker).</summary>
    public static GrenadeThrower Local { get; private set; }

    /// <summary>Pick a throwable (touch picker, keys 4-8, T). If one is in hand it is swapped for the new pick.</summary>
    public void Choose(GrenadeType t)
    {
        Chosen = t;
        if (!Active) { Selected = t; return; }
        if (Selected == t) return;
        Equip(false);
        Selected = t;
        if (CountOf(t) > 0) Equip(true);
    }
    public float Charge { get; private set; }      // 0..1 wind-up
    public bool Charging { get; private set; }
    public float ThrownAt { get; private set; } = -99f;

    const float ChargeTime = 1.1f, MinSpeed = 6f, MaxSpeed = 23f;

    LineRenderer _arc, _ring;
    public static Color ArcColor = new Color(1f, 0.12f, 0.08f, 0.95f);
    readonly Vector3[] _buf = new Vector3[160];
    Transform _cam;
    Health _health;
    SoldierBody _body;

    void Awake()
    { useGUILayout = false;
        _health = GetComponent<Health>();
        _body = GetComponent<SoldierBody>();
    }

    public override void OnStartServer() => ServerRefill();

    [Server]
    void SetCount(GrenadeType t, int n)
    {
        int s = 4 * (int)t;
        _packed = (_packed & ~(0xF << s)) | (Mathf.Clamp(n, 0, 15) << s);
    }

    static int FragsPerLife { get { var cat = WeaponCatalog.I; return cat != null ? cat.grenadesPerLife : 2; } }
    public bool CanTakeFrag => CountOf(GrenadeType.Frag) < FragsPerLife;

    /// <summary>Server: one more frag from a supply crate, up to the per-life count.</summary>
    [Server]
    public bool ServerAddFrag()
    {
        if (!CanTakeFrag) return false;
        SetCount(GrenadeType.Frag, CountOf(GrenadeType.Frag) + 1);
        return true;
    }

    [Server]
    public void ServerRefill()
    {
        var cat = WeaponCatalog.I;
        for (int i = 0; i < Types; i++)
            SetCount((GrenadeType)i, PerLife[i] >= 0 ? PerLife[i] : cat != null ? cat.grenadesPerLife : 2);
    }

    static float Fuse(GrenadeType t)
    {
        float f = Fuses[(int)t];
        if (f >= 0f) return f;
        var cat = WeaponCatalog.I;
        return cat != null ? cat.grenadeFuse : 3.2f;
    }

    static bool Impact(GrenadeType t) => t == GrenadeType.Molotov;

    // What the grenade looks like (frags: one of the three models, the same on every client for one throw).
    public static GameObject ModelFor(GrenadeType t, int id)
    {
        var ec = EnvCatalog.I; var wc = WeaponCatalog.I;
        GameObject m = null;
        if (ec != null)
            switch (t)
            {
                case GrenadeType.Frag: m = EnvCatalog.PickBy(ec.fragModels, id); break;
                case GrenadeType.Flash: m = ec.flashModel; break;
                case GrenadeType.Stun: m = ec.stunModel; break;
                case GrenadeType.Smoke: m = ec.smokeModel; break;
                case GrenadeType.Molotov: m = ec.molotovModel; break;
            }
        return m != null ? m : wc != null ? wc.grenadeModel : null;
    }

    /// <summary>The model in the hand right now (first-person view).</summary>
    public GameObject HandModel => ModelFor(Selected, _handPick);
    int _handPick;

    public override void OnStartLocalPlayer()
    {
        Local = this;
        Selected = Chosen;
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
        if (Local == this) Local = null;
        if (_arc != null) Destroy(_arc.gameObject);
        if (_ring != null) Destroy(_ring.gameObject);
    }

    // ------------------------------------------------------------------ local input
    bool _wasDead;

    void Update()
    {
        if (!isLocalPlayer) return;
        bool dead = _health != null && _health.IsDead;
        if (dead != _wasDead) { _wasDead = dead; GrenadeFX.ResetLocal(); }
        if (dead || !GameInput.Live || !Match.Live)
        {
            if (dead) { Active = false; }
            Charging = false; Charge = 0f; ShowArc(false);
            return;
        }

        {
            // a key per type (4..8), "Ready Grenade" takes the selected type out, "Next Grenade Type" steps through the ones you carry
            int key = GameInput.Pressed(Act.Frag) ? (int)GrenadeType.Frag : GameInput.Pressed(Act.Flash) ? (int)GrenadeType.Flash
                    : GameInput.Pressed(Act.Smoke) ? (int)GrenadeType.Smoke
                    : GameInput.Pressed(Act.Molotov) ? (int)GrenadeType.Molotov : -1;
            // keys 4-8 pick that type and take it out
            if (key >= 0)
            {
                var t = (GrenadeType)key;
                if (Active && Selected == t) Equip(false);
                else { Chosen = t; if (CountOf(t) > 0) { if (Active) Equip(false); Selected = t; Equip(true); } }
            }
            // G / the grenade button: the chosen one (none of it left: the next you carry, the choice stays)
            else if (GameInput.Pressed(Act.Grenade))
            {
                if (Active) Equip(false);
                else
                {
                    int k = CountOf(Chosen) > 0 ? (int)Chosen : NextCarried((int)Chosen);
                    if (k >= 0) { Selected = (GrenadeType)k; Equip(true); }
                }
            }
            // T: the next type you carry becomes the choice
            if (GameInput.Pressed(Act.NextGrenade) && !TouchInput.Driving)
            {
                int n = NextCarried((int)Chosen);
                if (n >= 0) Choose((GrenadeType)n);
            }
            if (Active && (GameInput.Pressed(Act.Primary) || GameInput.Pressed(Act.Sidearm) || GameInput.Pressed(Act.NextWeapon) || GameInput.Pressed(Act.Hands))) Equip(false);
        }

        if (!Active) { ShowArc(false); return; }
        if (Time.time - ThrownAt < 0.45f) { ShowArc(false); return; }   // follow-through
        if (CountOf(Selected) <= 0) { Equip(false); return; }

        if (GameInput.Held(Act.Fire))
        {
            Charging = true;
            Charge = Mathf.Clamp01(Charge + Time.deltaTime / ChargeTime);
            if (GameInput.Pressed(Act.Aim)) { Charging = false; Charge = 0f; ShowArc(false); return; } // cancel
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
            CmdThrow(o, v, (byte)Selected);
            Invoke(nameof(Unequip), 0.5f);   // gun comes back after the throw
        }
        else ShowArc(false);
    }

    void Unequip() => Equip(false);

    /// <summary>The next grenade type after 'from' that you still carry (-1: none).</summary>
    int NextCarried(int from)
    {
        int n = System.Enum.GetValues(typeof(GrenadeType)).Length;
        for (int i = 1; i <= n; i++) { int k = (from + i) % n; if (CountOf((GrenadeType)k) > 0) return k; }
        return -1;
    }

    /// <summary>Play test (local player): take a grenade of this type in hand, as keys 4-8 do, or put it away.</summary>
    public void TestHold(GrenadeType t, bool on)
    {
        if (!on) { Equip(false); return; }
        if (Active && Selected == t) return;
        if (Active) Equip(false);
        Selected = t;
        Equip(true);
    }

    void Equip(bool on)
    {
        if (Active == on) return;
        Active = on; Charging = false; Charge = 0f;
        if (on) _handPick = Random.Range(0, 1000);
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
        int n = ProjectileSim.Predict(o, v, Impact(Selected) ? 0f : 0.33f, transform, _buf, out Vector3 land, out Vector3 nrm);
        _arc.startColor = ArcColor; _arc.endColor = new Color(ArcColor.r, ArcColor.g, ArcColor.b, 0.55f);
        _ring.startColor = _ring.endColor = ArcColor;
        _arc.positionCount = n;
        _arc.SetPositions(_buf);
        _arc.enabled = n > 1;
        const int seg = 28;
        _ring.positionCount = seg;
        Quaternion r = Quaternion.FromToRotation(Vector3.up, nrm);
        float rad = Selected == GrenadeType.Molotov ? GrenadeFX.FireRadius : Selected == GrenadeType.Smoke ? 1.2f : 0.55f;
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
    void CmdThrow(Vector3 origin, Vector3 vel, byte type)
    {
        if (type >= Types) return;
        var t = (GrenadeType)type;
        if (CountOf(t) <= 0 || (_health != null && _health.IsDead) || !Match.Live) return;
        if ((origin - transform.position).sqrMagnitude > 4f * 4f) return;
        if (vel.magnitude > MaxSpeed + 8f) vel = vel.normalized * (MaxSpeed + 8f);
        ServerLaunch(origin, vel, t);
    }

    [Server]
    void ServerLaunch(Vector3 origin, Vector3 vel, GrenadeType t)
    {
        var cat = WeaponCatalog.I;
        float radius = cat != null ? cat.grenadeRadius : 7.5f;
        float dmg = cat != null ? cat.grenadeDamage : 140f;
        SetCount(t, CountOf(t) - 1);
        int id = Explosives.NewId();
        RpcThrown(id, origin, vel, (byte)t);
        var who = netIdentity;
        StartCoroutine(Explosives.ServerFlight(origin, vel, Impact(t), Fuse(t), transform, p =>
        {
            RpcExplode(id, p, (byte)t);
            switch (t)
            {
                case GrenadeType.Frag: Explosives.ServerBlast(p, radius, dmg, who); break;
                case GrenadeType.Flash: GrenadeFX.ServerFlash(p); break;
                case GrenadeType.Stun: GrenadeFX.ServerStun(p, who); break;
                case GrenadeType.Smoke: GrenadeFX.ServerSmoke(p); break;
                case GrenadeType.Molotov: StartCoroutine(GrenadeFX.ServerBurn(p, who)); break;
            }
        }, t == GrenadeType.Frag ? p => BotBrain.NotifyGrenade(p, radius + 1f, who) : (System.Action<Vector3>)null));
    }

    // Bot throw: lob onto a point with a ~38 degree arc.
    [Server]
    public bool ServerThrowAt(Vector3 from, Vector3 target) => ServerThrowAt(from, target, GrenadeType.Frag);

    [Server]
    public bool ServerThrowAt(Vector3 from, Vector3 target, GrenadeType t)
    {
        if (CountOf(t) <= 0) return false;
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
        ServerLaunch(from, dir * speed * Random.Range(0.93f, 1.05f), t);
        return true;
    }

    [ClientRpc]
    void RpcThrown(int id, Vector3 origin, Vector3 vel, byte type)
    {
        var cat = WeaponCatalog.I;
        var t = (GrenadeType)Mathf.Min(type, Types - 1);
        if (_body != null) _body.Throw();
        if (cat != null)
        {
            if (isLocalPlayer) CombatFX.Play2D(cat.grenadeThrow, 0.8f);
            else CombatFX.PlayAt(cat.grenadeThrow, origin, 0.7f, 1f, 2f, 30f);
        }
        ProjectileView.Spawn(id, ModelFor(t, id), origin, vel, Impact(t), Fuse(t), transform, false, t != GrenadeType.Molotov);
    }

    [ClientRpc]
    void RpcExplode(int id, Vector3 pos, byte type)
    {
        ProjectileView.Remove(id);
        GrenadeFX.Explode((GrenadeType)Mathf.Min(type, Types - 1), id, pos);
    }

    // ------------------------------------------------------------------ HUD
    GUIStyle _st;

    void OnGUI()
    {
        if (!isLocalPlayer) return;
        // flash-bang white-out (over everything)
        float w = GrenadeFX.White01;
        if (w > 0.001f)
        {
            GUI.depth = -100;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(w));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        if (_health != null && _health.IsDead) return;
        if (MenuRoot.Covers || MatchIntro.Cinematic || ScoreBoard.Shown) return;
        if (GameHUD.Visible) { ChargeBar(); return; }    // the HUD shows the grenade counts
        if (_st == null) _st = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleRight, richText = true };
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Types; i++)
        {
            int n = CountOf((GrenadeType)i);
            bool sel = Active && (int)Selected == i;
            string col = sel ? "#ff5a4a" : n > 0 ? "#dddddd" : "#777777";
            if (i > 0) sb.Append("<color=#888888>  ·  </color>");
            sb.Append("<color=").Append(col).Append(">").Append(Names[i]).Append(" ").Append(n).Append(" [").Append(4 + i).Append("]</color>");
        }
        GUI.Label(new Rect(Screen.width - 620f, Screen.height - 118f, 600f, 24f), sb.ToString(), _st);
        ChargeBar();
    }

    // throw wind-up bar under the crosshair
    void ChargeBar()
    {
        if (!Active || !Charging) return;
        float bw = 160f;
        var r = new Rect(Screen.width / 2f - bw / 2f, Screen.height / 2f + 60f, bw, 8f);
        GUI.color = new Color(0f, 0f, 0f, 0.5f); GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.2f, 0.12f, 0.95f); GUI.DrawTexture(new Rect(r.x, r.y, bw * Charge, r.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}
