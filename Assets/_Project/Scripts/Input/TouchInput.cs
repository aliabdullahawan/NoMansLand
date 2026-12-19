using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

// Phone and tablet controls. Only on a phone build (Android / iOS) or in the editor with
// Tools > NoMansLand > Mobile > Simulate Phone (the mouse then acts as one finger). A Windows build never shows them.
//
// Every finger is owned by what it first touched:
//   a button          -> that button is held (the right fire button also turns the view while you drag it)
//   the move stick    -> move; dragging far up past the ring locks sprint
//   the left side     -> the stick appears under the thumb (floating stick, Settings > Touch)
//   anywhere else     -> swipe to look
// Gyro aim (off / while aiming / always) adds the phone's turn to the swipe.
// GameInput reads all of it (Held / Pressed / Released / Move / LookCounts), so gameplay code needs no changes.
[DefaultExecutionOrder(-900)]
public class TouchInput : MonoBehaviour
{
    // ------------------------------------------------------------------ the buttons
    public enum Kind { Stick, Button }

    public struct Def
    {
        public string id, label; public Act act; public Kind kind;
        public Vector2 pos;     // centre in the safe area: 0..1 from the left, 0..1 from the bottom
        public float size;      // diameter in reference pixels (screen height 1080)
        public bool look;       // dragging the button also turns the view
        public string icon;     // picture in Resources/HudIcons (none: the label is written on the button)
    }

    static Def D(string id, string label, Act act, float x, float y, float size, bool look = false, string icon = null) =>
        new Def { id = id, label = label, act = act, kind = Kind.Button, pos = new Vector2(x, y), size = size, look = look, icon = icon };

    /// <summary>The default layout (the HUD reference: the right thumb has the gold fire button with sprint, aim,
    /// jump and use in a column beside it, reload and crouch under it; the left thumb the stick; the grenade button
    /// and its picker sit left of the gun slots at the bottom). Ids are saved with the player's layout, so they never
    /// change. The gun slots of the HUD are touch targets too (a tap takes that gun; a tap on the one in your hands
    /// lowers it: empty hands).</summary>
    public static readonly Def[] Defs =
    {
        new Def { id = "move", label = "", act = Act.Move, kind = Kind.Stick, pos = new Vector2(0.15f, 0.30f), size = 250f },
        D("fire_r", "FIRE", Act.Fire, 0.862f, 0.25f, 180f, true, "fire"),
        D("fire_l", "FIRE", Act.Fire, 0.105f, 0.66f, 200f, false, "fire"),   // the left thumb's fire button (Settings > Touch can hide it)
        D("aim", "AIM", Act.Aim, 0.955f, 0.395f, 104f, false, "aim"),
        D("jump", "JUMP", Act.Jump, 0.955f, 0.268f, 100f, false, "jump"),
        D("crouch", "CROUCH", Act.Crouch, 0.872f, 0.078f, 100f, false, "crouch"),
        D("reload", "RELOAD", Act.Reload, 0.80f, 0.078f, 100f, false, "reload"),
        D("nade", "GRENADE", Act.Grenade, 0.309f, 0.085f, 112f, false, "nade"),      // takes the chosen throwable out (FIRE throws it)
        D("nade_pick", "PICK", Act.NextGrenade, 0.309f, 0.178f, 58f, false, "chevron"), // opens the throwables picker
        D("use", "USE", Act.Interact, 0.937f, 0.138f, 100f, false, "interact"),
        D("swap", "SWAP", Act.NextWeapon, 0.766f, 0.20f, 92f, false, "swap"),
        D("sprint", "SPRINT", Act.Sprint, 0.955f, 0.524f, 100f, false, "sprint"),
        // a column down the left edge of the mini-map (top right; a tap on the map opens the big map). Until the player
        // moves them, TouchHud places these by the mini-map itself, so they follow it on every screen shape.
        D("pause", "MENU", Act.Pause, 0.80f, 0.925f, 66f, false, "menu"),
        D("weapons", "ARMORY", Act.WeaponMenu, 0.80f, 0.85f, 66f),
        D("board", "SCORE", Act.Pause, 0.80f, 0.775f, 66f),          // held: scoreboard (act unused)
    };

    public static int IndexOf(string id) { for (int i = 0; i < Defs.Length; i++) if (Defs[i].id == id) return i; return -1; }

    // ------------------------------------------------------------------ the player's layout (saved in the settings)
    [Serializable] public class Item { public string id; public float x = -1f, y = -1f, size = 1f, alpha = 1f; public bool hidden; }
    /// <summary>Layout version: an older saved layout (buttons placed for the old HUD) starts from the new defaults.</summary>
    public const int LayoutVersion = 3;
    [Serializable] public class Layout
    {
        public int ver;                  // 0 in layouts saved before versions (JsonUtility keeps the default for a missing field)
        public List<Item> items = new List<Item>();
        public Item Get(string id)
        {
            foreach (var i in items) if (i.id == id) return i;
            var n = new Item { id = id };
            items.Add(n);
            return n;
        }
    }

    public static Layout Load(string json)
    {
        Layout l = null;
        if (!string.IsNullOrEmpty(json)) { try { l = JsonUtility.FromJson<Layout>(json); } catch { } }
        if (l != null && l.ver < LayoutVersion) l = null;           // saved for the old HUD
        return l ?? new Layout { ver = LayoutVersion };
    }

    /// <summary>Where a button sits now (its own place, or the default).</summary>
    public static Vector2 Pos(Layout l, int i) { var it = l.Get(Defs[i].id); return it.x >= 0f ? new Vector2(it.x, it.y) : Defs[i].pos; }

    // ------------------------------------------------------------------ is it on
    /// <summary>Editor only: act like a phone (Tools > NoMansLand > Mobile > Simulate Phone).</summary>
    public static bool Simulate;
    /// <summary>Touch controls in use: a phone, or the editor simulating one.</summary>
    public static bool On => Application.isMobilePlatform || Simulate;
    /// <summary>On a phone, fingers were used last (a key, a real mouse or a controller turns the touch HUD off;
    /// the next touch on the screen turns it back on).</summary>
    public static bool Active => On && _active;
    static bool _active = true;
    /// <summary>GameInput: a keyboard, mouse or controller was used.</summary>
    public static void UsedOther(string what) { _active = false; LastOther = what; }
    /// <summary>What turned the touch HUD off last (tests, debugging).</summary>
    public static string LastOther = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Boot()
    {
#if UNITY_EDITOR
        Simulate = UnityEditor.EditorPrefs.GetBool("NML_SimulatePhone", false);
#else
        Simulate = false;
#endif
        _i = null; _held.Clear(); _was.Clear(); BoardHeld = false; SprintLock = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (!On || _i != null) return;
        var go = new GameObject("TouchInput");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<TouchInput>();
    }

    static TouchInput _i;

    // ------------------------------------------------------------------ state read by GameInput
    static readonly HashSet<Act> _held = new HashSet<Act>(), _was = new HashSet<Act>();
    static Vector2 _move, _look;
    public static bool SprintLock { get; private set; }
    public static bool BoardHeld { get; private set; }
    /// <summary>True while the touch HUD is up and fingers drive the soldier.</summary>
    public static bool Driving => On && _i != null && TouchHud.Shown;

    public static bool Held(Act a) => Driving && _held.Contains(a);
    public static bool Pressed(Act a) => Driving && _held.Contains(a) && !_was.Contains(a);
    public static bool Released(Act a) => Driving && !_held.Contains(a) && _was.Contains(a);
    public static Vector2 Move => Driving ? _move : Vector2.zero;
    /// <summary>This frame's swipe and gyro turn, in mouse counts (as GameInput.LookCounts).</summary>
    public static Vector2 LookCounts => Driving ? _look : Vector2.zero;

    /// <summary>Short name of the touch button for an action (hints: "USE to open").</summary>
    public static string Label(Act a)
    {
        foreach (var d in Defs) if (d.act == a && d.id != "board") return d.label;
        return a.ToString().ToUpperInvariant();
    }

    // ------------------------------------------------------------------ fingers
    class Finger { public int owner = -2; public Vector2 start, last; public float startTime; }   // owner: button index, -1 look, -3 floating stick
    readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>();
    int _stickFinger = -1;
    Vector2 _stickCentre;          // screen pixels
    bool _stickFloating;
    /// <summary>The stick's centre and knob while it is used (TouchHud draws them), screen pixels.</summary>
    public static Vector2 StickCentre => _i != null ? _i._stickCentre : Vector2.zero;
    public static Vector2 StickKnob { get; private set; }
    public static bool StickActive => _i != null && _i._stickFinger >= 0;
    static readonly bool[] _buttonDown = new bool[32];
    public static bool ButtonDown(int i) => i >= 0 && i < _buttonDown.Length && _buttonDown[i];

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
#if UNITY_EDITOR
        if (Simulate) TouchSimulation.Enable();
#endif
        if (UnityEngine.InputSystem.Gyroscope.current != null) InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        if (Simulate) TouchSimulation.Disable();
#endif
        EnhancedTouchSupport.Disable();
    }

    void Update()
    {
        _was.Clear();
        foreach (var a in _held) _was.Add(a);
        _held.Clear();
        _move = Vector2.zero; _look = Vector2.zero;
        for (int i = 0; i < _buttonDown.Length; i++) _buttonDown[i] = false;
        BoardHeld = false;
        if (!_active)
            foreach (var t in UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches)
                if (t.began) { _active = true; break; }
        if (!TouchHud.Shown) { _fingers.Clear(); _stickFinger = -1; SprintLock = false; _tap.Clear(); return; }
        foreach (var a in _tap) _held.Add(a);          // taps on the gun slots: pressed for one frame
        _tap.Clear();

        var s = GameSettings.Data;
        float scale = TouchHud.PixelScale;            // screen pixels per reference pixel
        var seen = new HashSet<int>();
        foreach (var t in ETouch.activeTouches)
        {
            int id = t.finger.index;
            seen.Add(id);
            Vector2 p = t.screenPosition;
            if (!_fingers.TryGetValue(id, out var f) || t.phase == UnityEngine.InputSystem.TouchPhase.Began)
            {
                f = new Finger { start = p, last = p, startTime = Time.unscaledTime };
                f.owner = Claim(p, s);
                _fingers[id] = f;
                if (f.owner == 0 || f.owner == -3)
                {
                    _stickFinger = id;
                    _stickFloating = f.owner == -3;
                    _stickCentre = f.owner == -3 ? p : TouchHud.ScreenPos(0);
                }
            }
            Vector2 delta = p - f.last;
            f.last = p;
            if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended || t.phase == UnityEngine.InputSystem.TouchPhase.Canceled) { Drop(id, f); continue; }

            if (f.owner == 0 || f.owner == -3)
            {
                float radius = Defs[0].size * 0.5f * scale * TouchHud.SizeOf(0);
                Vector2 v = (p - _stickCentre) / Mathf.Max(1f, radius);
                // dragged far up past the ring: sprint locks on; pulling back down below the middle ends it
                if (v.y > 1.45f && Mathf.Abs(v.x) < 0.8f) SprintLock = true;
                else if (v.y < 0.2f) SprintLock = false;
                _move = Vector2.ClampMagnitude(v, 1f);
                if (_move.magnitude < 0.08f) _move = Vector2.zero;
                StickKnob = _stickCentre + _move * radius;
            }
            else if (f.owner == -1) Look(delta, s);
            else if (f.owner > 0)
            {
                var d = Defs[f.owner];
                _buttonDown[f.owner] = true;
                if (d.id == "board") BoardHeld = true;
                else _held.Add(d.act);
                if (d.look && s.touchFireLook) Look(delta, s);
            }
        }
        // fingers that vanished without an end (app paused)
        var gone = new List<int>();
        foreach (var k in _fingers.Keys) if (!seen.Contains(k)) gone.Add(k);
        foreach (var k in gone) Drop(k, _fingers[k]);
        if (_stickFinger < 0) { StickKnob = _stickCentre = TouchHud.ScreenPos(0); }
        if (SprintLock && _stickFinger >= 0) _held.Add(Act.Sprint);

        Gyro(s);
    }

    void Drop(int id, Finger f)
    {
        _fingers.Remove(id);
        if (id == _stickFinger) { _stickFinger = -1; SprintLock = false; }
    }

    // which control a new finger takes: the nearest button under it, the stick, or look
    int Claim(Vector2 p, SettingsData s)
    {
        if (ScoreBoard.Toggled) { ScoreBoard.Toggled = false; return -2; }      // the board opened by a tap: any tap closes it
        // the throwables picker is open: a tap on one picks it (kept until changed); a tap anywhere else closes it
        bool wheel = TouchHud.WheelOpen;
        if (wheel)
        {
            TouchHud.WheelOpen = false;
            int w = TouchHud.WheelHit(p);
            if (w >= 0) { var gt = GrenadeThrower.Local; if (gt != null) gt.Choose((GrenadeType)w); return -2; }
        }
        int best = -2; float bestD = float.MaxValue;
        for (int i = 0; i < Defs.Length; i++)
        {
            if (TouchHud.Hidden(i)) continue;
            float r = Defs[i].size * 0.5f * TouchHud.PixelScale * TouchHud.SizeOf(i) * (i == 0 ? 1.15f : 1.12f);
            float d = Vector2.Distance(p, TouchHud.ScreenPos(i));
            if (d <= r && d < bestD) { bestD = d; best = i; }
        }
        if (best >= 0)
        {
            string id = Defs[best].id;
            if (id == "nade_pick") { TouchHud.WheelOpen = !wheel; return -2; }
            return best;
        }
        // the gun slots of the HUD: a tap takes that gun; a tap on the one in your hands lowers it (empty hands)
        for (int k = 0; k < 2; k++)
            if (GameHUD.SlotScreen(k).Contains(p)) { TapSlot(k); return -2; }
        if (BattleHUD.TopRect.Contains(p) && !Match.Over) { ScoreBoard.Toggled = true; return -2; }      // the score bar: open the scoreboard
        if (MiniMap.Shown && MiniMap.ScreenRect.Contains(p)) { MiniMap.TapRequested = true; return -2; }     // the mini-map: open the map
        var safe = Screen.safeArea;
        float x = (p.x - safe.xMin) / Mathf.Max(1f, safe.width), y = (p.y - safe.yMin) / Mathf.Max(1f, safe.height);
        if (s.touchFloatingStick && x < 0.42f && y < 0.75f && !TouchHud.Hidden(0)) return -3;
        return -1;
    }

    static readonly HashSet<Act> _tap = new HashSet<Act>();
    static void TapSlot(int k)
    {
        var lp = Mirror.NetworkClient.localPlayer;
        var wc = lp != null ? lp.GetComponent<WeaponController>() : null;
        if (wc == null) return;
        var gt = GrenadeThrower.Local;
        bool nade = gt != null && gt.Active;
        if (!wc.Hands && !nade && wc.CurrentIndex == k) _tap.Add(Act.Hands);
        else _tap.Add(k == 0 ? Act.Primary : Act.Sidearm);
    }

    void Look(Vector2 deltaPixels, SettingsData s)
    {
        // a swipe across the full screen height is about 150 degrees at sensitivity 1
        float degPerPixel = 150f / Mathf.Max(1f, Screen.height);
        const float degPerCount = 0.12f;      // PlayerLook's base: counts * 0.12 = degrees
        _look += new Vector2(deltaPixels.x * s.touchSensX, deltaPixels.y * s.touchSensY * (s.touchInvertY ? -1f : 1f)) * degPerPixel / degPerCount;
    }

    bool _gyroRate;
    void Gyro(SettingsData s)
    {
        var g = UnityEngine.InputSystem.Gyroscope.current;
        if (g == null || s.gyro == 0 || (s.gyro == 1 && !GameInput.AimHeld)) return;
        if (!g.enabled) InputSystem.EnableDevice(g);
        if (!_gyroRate) { _gyroRate = true; try { if (g.samplingFrequency < 100f) g.samplingFrequency = 100f; } catch { } }
        Vector3 w = g.angularVelocity.ReadValue();                       // rad/s, right-hand rule
        // The Input System already turns sensor values to the screen (x = screen right, y = screen up, z = out of the
        // screen) when "compensate for screen orientation" is on (the default). Turning them again here swapped yaw
        // and pitch in landscape - that was the broken gyro. Only rotate by hand when the setting is off.
        if (!InputSystem.settings.compensateForScreenOrientation)
        {
            float a = Screen.orientation == ScreenOrientation.LandscapeLeft ? 90f : Screen.orientation == ScreenOrientation.LandscapeRight ? 270f
                    : Screen.orientation == ScreenOrientation.PortraitUpsideDown ? 180f : 0f;
            w = Quaternion.Euler(0f, 0f, a) * w;
        }
        // a small dead zone hides sensor noise (no slow drift while holding still), then the rest passes in full
        Vector2 rate = new Vector2(-w.y, w.x);                           // turn right = negative spin about screen-up; look up = positive about screen-right
        const float dead = 0.015f;                                       // rad/s (~0.9 deg/s)
        rate.x = Mathf.Sign(rate.x) * Mathf.Max(0f, Mathf.Abs(rate.x) - dead);
        rate.y = Mathf.Sign(rate.y) * Mathf.Max(0f, Mathf.Abs(rate.y) - dead);
        Vector2 turn = rate * Mathf.Rad2Deg * Time.unscaledDeltaTime;   // degrees this frame
        const float degPerCount = 0.12f;
        _look += new Vector2(turn.x, turn.y * (s.gyroInvertY ? -1f : 1f)) * s.gyroSens / degPerCount;
    }
}
