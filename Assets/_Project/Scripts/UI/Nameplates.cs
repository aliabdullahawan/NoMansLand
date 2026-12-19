using System.Collections.Generic;
using Mirror;
using UnityEngine;

// Marks above heads.
//  Friends: their name and health in the HUD's green, always shown.
//  Enemies: never a name, only a red dot (Resources/EnemyDot.png), and only when you look at them (within 15 degrees of
//  the middle of the view), they are close (full up to 10 m, fading out at 15 m) and no wall or smoke is in between.
//  In deathmatch everybody is an enemy.
// Inside a scope picture the marks are placed with the scope's own camera.
public class Nameplates : MonoBehaviour
{
    /// <summary>How far away names of friends and dots of enemies show, metres; how far from the middle of the view an
    /// enemy may be for his dot, degrees.</summary>
    public const float FriendRange = 120f, DotFull = 10f, DotRange = 15f, DotAngle = 15f;
    /// <summary>Settings > Game: names over friends.</summary>
    public static bool ShowFriendNames = true;
    const int Walls = ~((1 << 2) | (1 << CombatFX.ViewLayer));

    /// <summary>What was drawn in the last frame (play tests).</summary>
    public static int Names, Dots;

    class Mark { public SoldierBody body; public Health hp; public float next, alpha; public bool seen; }
    readonly Dictionary<PlayerScore, Mark> _marks = new Dictionary<PlayerScore, Mark>();
    readonly List<PlayerScore> _gone = new List<PlayerScore>();
    PlayerScore _me;
    GUIStyle _style;
    static Texture2D _dot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Nameplates");
        DontDestroyOnLoad(go);
        go.AddComponent<Nameplates>();
    }

    // who can be seen: asked ten times a second for every enemy, the dots fade in and out
    void Update()
    {
        _me = null;
        if (!NetworkClient.isConnected) { _marks.Clear(); return; }
        foreach (var s in PlayerScore.All) if (s != null && s.isLocalPlayer) { _me = s; break; }
        var cam = Camera.main;
        if (_me == null || cam == null) return;
        foreach (var s in PlayerScore.All)
        {
            if (s == null || s == _me) continue;
            if (!_marks.TryGetValue(s, out var m)) _marks[s] = m = new Mark { body = s.GetComponent<SoldierBody>(), hp = s.GetComponent<Health>(), next = Time.time + Random.value * 0.1f };
            bool dead = m.hp != null && m.hp.IsDead;
            if (dead || !Match.Enemies(_me, s)) { m.seen = false; m.alpha = 0f; continue; }
            Vector3 to = Above(s, m) + Vector3.down * 0.7f - cam.transform.position;
            float d = to.magnitude;
            bool look = d < DotRange && Vector3.Angle(cam.transform.forward, to) < DotAngle;
            if (!look) m.seen = false;
            else if (Time.time >= m.next)
            {
                m.next = Time.time + 0.1f;
                m.seen = InSight(cam.transform.position, s, m);
            }
            m.alpha = Mathf.MoveTowards(m.alpha, m.seen ? Mathf.InverseLerp(DotRange, DotFull, d) : 0f, Time.deltaTime / 0.15f);
        }
        _gone.Clear();
        foreach (var k in _marks.Keys) if (k == null) _gone.Add(k);
        foreach (var k in _gone) _marks.Remove(k);
    }

    static Vector3 Above(PlayerScore s, Mark m) => m.body != null && m.body.HasModel ? m.body.AboveHead : s.transform.position + Vector3.up * (s.IsBot ? 1.2f : 2.3f);

    // his head or his chest is in clear view
    static bool InSight(Vector3 eye, PlayerScore s, Mark m)
    {
        Vector3 above = Above(s, m), head = above + Vector3.down * 0.4f, chest = above + Vector3.down * 0.95f;
        return Clear(eye, head, s) || Clear(eye, chest, s);
    }

    static bool Clear(Vector3 eye, Vector3 p, PlayerScore s)
    {
        Vector3 from = Vector3.MoveTowards(eye, p, 0.45f);       // past the own body
        if (GrenadeFX.SmokeBlocks(from, p)) return false;
        return !Physics.Linecast(from, p, out RaycastHit hit, Walls, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<PlayerScore>() == s;
    }

    // where this point is on the screen (pixels, origin bottom left)
    static bool Place(Camera cam, Vector3 world, bool scope, Camera scopeCam, Rect pic, out Vector3 p)
    {
        p = cam.WorldToScreenPoint(world);
        if (p.z <= 0f) return false;
        if (!scope) return true;
        Vector2 half = pic.size * 0.5f, c = pic.center;
        Vector3 v = scopeCam.WorldToViewportPoint(world);
        if (v.z > 0f)
        {
            Vector2 q = new Vector2((v.x - 0.5f) * 2f, (v.y - 0.5f) * 2f);
            bool round = Mathf.Abs(pic.width - pic.height) < 2f;
            if (round ? q.magnitude < 0.93f : Mathf.Abs(q.x) < 0.95f && Mathf.Abs(q.y) < 0.95f) { p = new Vector3(c.x + q.x * half.x, c.y + q.y * half.y, p.z); return true; }
        }
        // not in the picture: beside it, or hidden behind it
        return Mathf.Abs(p.x - c.x) > half.x || Mathf.Abs(p.y - c.y) > half.y;
    }

    void Awake() { useGUILayout = false; }      // OnGUI never uses GUILayout: no layout pass (half the OnGUI calls)

    void OnGUI()
    {
        if (MenuRoot.Covers || MatchIntro.Cinematic || ScoreBoard.Shown) return;     // a menu screen (loading, waiting room, pause) is on top
        if (Event.current.type != EventType.Repaint) return;
        Names = Dots = 0;
        var cam = Camera.main;
        if (_me == null || cam == null || !NetworkClient.isConnected || DeployMenu.IsOpen) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        if (_dot == null) _dot = Resources.Load<Texture2D>("EnemyDot");
        _style.fontSize = Mathf.Max(12, Screen.height / 78);
        float px = Screen.height / 1080f;
        bool scope = ScopeOverlay.Picture(out Camera sc, out Rect pic);

        foreach (var s in PlayerScore.All)
        {
            if (s == null || s == _me || !_marks.TryGetValue(s, out var m) || (m.hp != null && m.hp.IsDead)) continue;
            bool enemy = Match.Enemies(_me, s);
            if (enemy && m.alpha <= 0f) continue;
            if (!Place(cam, Above(s, m) + (enemy ? Vector3.down * 0.12f : Vector3.zero), scope, sc, pic, out Vector3 p)) continue;

            if (enemy)
            {
                // the dot: 18 pixels near him, 14 at the end of its range (at 1080p)
                float d = Mathf.Lerp(18f, 14f, Mathf.InverseLerp(4f, DotRange, p.z)) * px;
                GUI.DrawTexture(new Rect(p.x - d * 0.5f, Screen.height - p.y - d * 0.5f, d, d), _dot, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, m.alpha), 0f, 0f);
                Dots++;
                continue;
            }
            if (p.z > FriendRange || !ShowFriendNames) continue;  // 16 names across the whole island would only be clutter
            string label = s.DisplayName + (s.IsBot && !s.DisplayName.StartsWith("Bot") ? " (bot)" : "");
            if (m.hp != null) label += "  " + Mathf.CeilToInt(m.hp.Current);
            var r = new Rect(p.x - 110f * px, Screen.height - p.y - 14f * px, 220f * px, 26f * px);
            _style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            _style.Draw(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), label, false, false, false, false);
            _style.normal.textColor = Color.Lerp(BattleHUD.Ours, Color.white, 0.15f);
            _style.Draw(r, label, false, false, false, false);
            Names++;
        }
    }
}
