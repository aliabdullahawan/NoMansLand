using Mirror;
using UnityEngine;

// Plus-sign crosshair (+) for the local player. Creates itself at startup, so no scene or prefab setup is needed.
// The four arms sit on the edge of the real bullet cone: they open when moving / jumping / spraying and close
// when standing still, crouching or aiming down sights. Hidden while a menu frees the mouse or the player is dead.
public class Crosshair : MonoBehaviour
{
    public static Color Color = new Color(0.55f, 1f, 0.55f, 0.95f);
    public static float Thickness = 2f, Length = 6f, MinGap = 3f, Gap = 4f;
    public static bool Dynamic = true, Outline = true, HitColorOn = true, HitMarker = true, SniperCross = true, ShotgunCircle;
    public static Color HitColor = new Color(1f, 0.38f, 0.32f, 0.95f);
    const float HitTime = 0.22f;
    static float _hitAt = -9f;

    /// <summary>Called on the shooter's own computer (host or client) when one of their shots hits someone.</summary>
    public static void OnHit(bool headshot) { _hitAt = Time.unscaledTime; }
    /// <summary>Arms sit at this share of the true cone edge (tighter crosshair), and vanish past this aim blend.</summary>
    public static float GapScale = 0.55f, AdsHide = 0.35f;
    public static bool CenterDot = true;

    static Texture2D _white;
    WeaponController _weapons;
    Health _health;
    float _gap;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<Crosshair>() != null) return;
        var go = new GameObject("Crosshair") { hideFlags = HideFlags.DontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<Crosshair>();
    }

    void Update()
    {
        if (_weapons == null && Time.frameCount % 15 == 0) FindLocalPlayer();
    }

    void FindLocalPlayer()
    {
        var id = NetworkClient.localPlayer;
        if (id == null) return;
        _weapons = id.GetComponent<WeaponController>();
        _health = id.GetComponent<Health>();
    }

    void Awake() { useGUILayout = false; }      // OnGUI never uses GUILayout: no layout pass (half the OnGUI calls)

    void OnGUI()
    {
        if (MenuRoot.Covers || MatchIntro.Cinematic || ScoreBoard.Shown) return;     // a menu screen (loading, waiting room, pause) is on top
        if (Event.current.type != EventType.Repaint) return;
        if (_weapons == null || !GameInput.Captured) return;
        if (_health != null && _health.IsDead) return;
        if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, UnityEngine.Color.white); _white.Apply(); }

        float scale = Mathf.Max(1f, Screen.height / 1080f);
        float cx = Mathf.Round(Screen.width * 0.5f), cy = Mathf.Round(Screen.height * 0.5f);
        float t = Mathf.Max(1f, Mathf.Round(Thickness * scale)), len = Mathf.Round(Length * scale);
        float hit = Mathf.Clamp01(1f - (Time.unscaledTime - _hitAt) / HitTime);      // 1 just hit .. 0
        var wc = _weapons.CurrentWeapon != null ? _weapons.CurrentWeapon.weaponClass : WeaponClass.AR;
        Color col = HitColorOn && hit > 0f ? HitColor : Color;

        // aiming down sights: the sight is the aim, the crosshair fades out as the gun comes up
        float ads = _weapons.AdsBlend;
        bool show = ads < AdsHide && !(wc == WeaponClass.SR && !SniperCross);
        if (show)
        {
            float adsFade = 1f - Mathf.SmoothStep(0f, 1f, ads / AdsHide);
            float minGap = Gap * scale;
            float target = minGap;
            if (Dynamic)
            {
                // spread cone -> pixels at the screen centre (drawn tighter than the cone: GapScale)
                float fov = Mathf.Max(1f, _weapons.CameraFov);
                float pxPerUnit = Screen.height * 0.5f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                target = Mathf.Clamp(Mathf.Tan(_weapons.CurrentSpreadDeg * Mathf.Deg2Rad) * pxPerUnit * GapScale, minGap, Screen.height * 0.2f);
            }
            _gap = Mathf.Lerp(_gap <= 0f ? target : _gap, target, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            float gap = Mathf.Round(_gap);
            float alpha = (_weapons.IsReloading ? 0.35f : 1f) * adsFade;
            bool circle = ShotgunCircle && wc == WeaponClass.Shotgun;

            // dark outline first, then the colour
            for (int pass = Outline ? 0 : 1; pass < 2; pass++)
            {
                float o = pass == 0 ? 1f : 0f;
                GUI.color = pass == 0 ? new Color(0f, 0f, 0f, 0.6f * alpha) : new Color(col.r, col.g, col.b, col.a * alpha);
                if (circle)
                {
                    float r = Mathf.Max(gap + len * 0.5f, 6f * scale);
                    int seg = Mathf.Clamp(Mathf.RoundToInt(r * 0.8f), 24, 96);
                    for (int i = 0; i < seg; i++)
                    {
                        float a = i * Mathf.PI * 2f / seg;
                        Bar(cx + Mathf.Cos(a) * r - t * 0.5f - o, cy + Mathf.Sin(a) * r - t * 0.5f - o, t + 2 * o, t + 2 * o);
                    }
                    Bar(cx - t * 0.5f - o, cy - t * 0.5f - o, t + 2 * o, t + 2 * o);          // the shotgun circle always has its dot
                }
                else
                {
                    Bar(cx - t * 0.5f - o, cy - gap - len - o, t + 2 * o, len + 2 * o); // up
                    Bar(cx - t * 0.5f - o, cy + gap - o, t + 2 * o, len + 2 * o);       // down
                    Bar(cx - gap - len - o, cy - t * 0.5f - o, len + 2 * o, t + 2 * o); // left
                    Bar(cx + gap - o, cy - t * 0.5f - o, len + 2 * o, t + 2 * o);       // right
                    if (CenterDot) Bar(cx - t * 0.5f - o, cy - t * 0.5f - o, t + 2 * o, t + 2 * o);
                }
            }
        }
        else _gap = 0f;

        // hit marker: four long diagonal strokes bursting out around the centre (also while aiming)
        if (HitMarker && hit > 0f)
        {
            float inner = (Mathf.Max(_gap, Gap * scale) + t * 2f) * 1.0f + (1f - hit) * 4f * scale;
            float mlen = Mathf.Round((Length * 2.4f + 8f) * scale);
            float mt = Mathf.Max(2f, Mathf.Round(Thickness * 1.3f * scale));
            var keep = GUI.matrix;
            for (int pass = Outline ? 0 : 1; pass < 2; pass++)
            {
                float o = pass == 0 ? 1f : 0f;
                GUI.color = pass == 0 ? new Color(0f, 0f, 0f, 0.55f * hit) : new Color(col.r, col.g, col.b, col.a * Mathf.Sqrt(hit));
                for (int k = 0; k < 4; k++)
                {
                    GUI.matrix = keep;
                    GUIUtility.RotateAroundPivot(45f + 90f * k, new Vector2(cx, cy));
                    Bar(cx + inner - o, cy - mt * 0.5f - o, mlen + 2 * o, mt + 2 * o);
                }
            }
            GUI.matrix = keep;
        }
        GUI.color = UnityEngine.Color.white;
    }

    static void Bar(float x, float y, float w, float h) => GUI.DrawTexture(new Rect(x, y, w, h), _white);
}
