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
    }

    static Def D(string id, string label, Act act, float x, float y, float size, bool look = false) =>
        new Def { id = id, label = label, act = act, kind = Kind.Button, pos = new Vector2(x, y), size = size, look = look };

    /// <summary>The default layout. Ids are saved with the player's layout, so they never change.</summary>
    public static readonly Def[] Defs =
    {
        new Def { id = "move", label = "", act = Act.Move, kind = Kind.Stick, pos = new Vector2(0.14f, 0.27f), size = 270f },
        D("fire_r", "FIRE", Act.Fire, 0.85f, 0.33f, 150f, true),
        D("fire_l", "FIRE", Act.Fire, 0.09f, 0.66f, 104f),
        D("aim", "AIM", Act.Aim, 0.945f, 0.53f, 104f),
        D("jump", "JUMP", Act.Jump, 0.955f, 0.25f, 96f),
        D("crouch", "CROUCH", Act.Crouch, 0.895f, 0.10f, 96f),
        D("reload", "RELOAD", Act.Reload, 0.765f, 0.58f, 90f),
        D("nade", "THROW", Act.Grenade, 0.715f, 0.26f, 90f),
        D("nade_next", "NADE", Act.NextGrenade, 0.665f, 0.12f, 66f),
        D("use", "USE", Act.Interact, 0.62f, 0.50f, 84f),
        D("swap", "SWAP", Act.NextWeapon, 0.305f, 0.11f, 88f),         // the bottom middle is the HUD (health, gun, grenades)
        D("sprint", "SPRINT", Act.Sprint, 0.14f, 0.62f, 80f),
        // the top left row (top right is the mini-map: a tap on it opens the map)
        D("pause", "MENU", Act.Pause, 0.035f, 0.91f, 66f),
        D("weapons", "ARMORY", Act.WeaponMenu, 0.095f, 0.91f, 66f),
        D("board", "SCORE", Act.Pause, 0.155f, 0.91f, 66f),          // held: scoreboard (act unused)
    };

    public static int IndexOf(string id) { for (int i = 0; i < Defs.Length; i++) if (Defs[i].id == id) return i; return -1; }

    // ------------------------------------------------------------------ the player's layout (saved in the settings)
    [Serializable] public class Item { public string id; public float x = -1f, y = -1f, size = 1f, alpha = 1f; public bool hidden; }
    [Serializable] public class Layout
    {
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
        return l ?? new Layout();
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
        if (!TouchHud.Shown) { _fingers.Clear(); _stickFinger = -1; SprintLock = false; return; }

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
        int best = -2; float bestD = float.MaxValue;
        for (int i = 0; i < Defs.Length; i++)
        {
            if (TouchHud.Hidden(i)) continue;
            float r = Defs[i].size * 0.5f * TouchHud.PixelScale * TouchHud.SizeOf(i) * (i == 0 ? 1.15f : 1.12f);
            float d = Vector2.Distance(p, TouchHud.ScreenPos(i));
            if (d <= r && d < bestD) { bestD = d; best = i; }
        }
        if (best >= 0) return best;
        if (MiniMap.Shown && MiniMap.ScreenRect.Contains(p)) { MiniMap.TapRequested = true; return -2; }     // the mini-map: open the map
        var safe = Screen.safeArea;
        float x = (p.x - safe.xMin) / Mathf.Max(1f, safe.width), y = (p.y - safe.yMin) / Mathf.Max(1f, safe.height);
        if (s.touchFloatingStick && x < 0.42f && y < 0.75f && !TouchHud.Hidden(0)) return -3;
        return -1;
    }

    void Look(Vector2 deltaPixels, SettingsData s)
    {
        // a swipe across the full screen height is about 150 degrees at sensitivity 1
        float degPerPixel = 150f / Mathf.Max(1f, Screen.height);
        const float degPerCount = 0.12f;      // PlayerLook's base: counts * 0.12 = degrees
        _look += new Vector2(deltaPixels.x * s.touchSensX, deltaPixels.y * s.touchSensY * (s.touchInvertY ? -1f : 1f)) * degPerPixel / degPerCount;
    }

    void Gyro(SettingsData s)
    {
        var g = UnityEngine.InputSystem.Gyroscope.current;
        if (g == null || s.gyro == 0 || (s.gyro == 1 && !GameInput.AimHeld)) return;
        if (!g.enabled) InputSystem.EnableDevice(g);
        Vector3 w = g.angularVelocity.ReadValue() * Mathf.Rad2Deg * Time.unscaledDeltaTime;   // degrees this frame, phone axes
        // phone axes to screen axes for the way the phone is held
        Vector2 turn = Screen.orientation == ScreenOrientation.LandscapeRight ? new Vector2(w.x, w.y)
                     : Screen.orientation == ScreenOrientation.Portrait ? new Vector2(-w.y, w.x)
                     : new Vector2(-w.x, -w.y);                                                // landscape left (usual)
        const float degPerCount = 0.12f;
        _look += new Vector2(turn.x, turn.y * (s.gyroInvertY ? -1f : 1f)) * s.gyroSens / degPerCount;
    }
}
