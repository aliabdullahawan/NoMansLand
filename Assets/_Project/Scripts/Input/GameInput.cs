using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.XInput;

// Every game action in one place, for keyboard + mouse and for a controller, both rebindable (Settings > Controls and
// Settings > Controller). Gameplay scripts ask this class ("is Fire held?", "how far did the view turn?") instead of
// reading keys, so a new binding works everywhere at once.
//
//  * Bindings live in one InputActionAsset built here; the player's changes are saved as overrides in GameSettings.
//  * Hold / toggle for aim, crouch and sprint, auto reload and all look tuning come from GameSettings.
//  * The device used last (keyboard/mouse or controller) decides which button prompts the HUD shows; the controller
//    kind (Xbox / PlayStation) decides which glyphs.
//  * With "Use controller" off, controller bindings are masked out and a plugged-in pad does nothing in the game.
public enum Act
{
    Move, Look, Fire, Aim, Reload, Jump, Sprint, Crouch, Interact,
    Primary, Sidearm, NextWeapon, Grenade, NextGrenade, Frag, Smoke, Flash, Stun, Molotov,
    Gunsmith, WeaponMenu, Deploy, Pause, Map, Hands
}

public enum PadKind { None, Xbox, PlayStation, Generic }

public static class GameInput
{
    public const string KeyboardGroup = "KeyboardMouse", PadGroup = "Gamepad";

    /// <summary>What a row in the controls list shows and rebinds: an action, or one direction of Move.</summary>
    public struct Slot
    {
        public Act act; public int part;        // part: -1 = the whole action, 0..3 = Move forward / back / left / right
        public string label, help;
        public Slot(Act a, string l, int p = -1, string h = null) { act = a; label = l; part = p; help = h; }
    }

    // The order of the rebinding lists (Settings > Controls / Controller). Pause and the debug key are fixed.
    public static readonly Slot[] MoveSlots =
    {
        new Slot(Act.Move, "Move Forward", 0), new Slot(Act.Move, "Move Backward", 1),
        new Slot(Act.Move, "Move Left", 2), new Slot(Act.Move, "Move Right", 3),
        new Slot(Act.Sprint, "Sprint"), new Slot(Act.Crouch, "Crouch"), new Slot(Act.Jump, "Jump / Let Go of Zip Line"),
        new Slot(Act.Interact, "Use (Doors, Zip Lines)"),
    };
    public static readonly Slot[] CombatSlots =
    {
        new Slot(Act.Fire, "Fire / Throw"), new Slot(Act.Aim, "Aim Down Sights / Cancel Throw"), new Slot(Act.Reload, "Reload"),
        new Slot(Act.Primary, "Primary Weapon"), new Slot(Act.Sidearm, "Sidearm"), new Slot(Act.Hands, "Empty Hands"), new Slot(Act.NextWeapon, "Switch Weapon"),
        new Slot(Act.Grenade, "Ready Grenade"), new Slot(Act.NextGrenade, "Next Grenade Type"),
    };
    public static readonly Slot[] GearSlots =
    {
        new Slot(Act.Frag, "Frag Grenade"), new Slot(Act.Flash, "Flashbang"),
        new Slot(Act.Smoke, "Smoke Grenade"), new Slot(Act.Molotov, "Molotov"),
        new Slot(Act.WeaponMenu, "Armory (Weapons, Attachments)"), new Slot(Act.Map, "Map (Mark a Place)"), new Slot(Act.Deploy, "Deploy (Spawn Map)"),
    };

    static InputActionAsset _asset;
    static InputAction[] _a;
    static bool _ready;

    public static event Action BindingsChanged;
    /// <summary>A controller was plugged in (true) or removed (false); argument: its name.</summary>
    public static event Action<bool, string> PadChanged;
    /// <summary>The player switched between keyboard/mouse and controller.</summary>
    public static event Action DeviceSwitched;

    /// <summary>True when the last input came from a controller (and controllers are switched on).</summary>
    public static bool UsingPad { get; private set; }
    public static PadKind Pad => PadOf(Gamepad.current);
    /// <summary>The icon style to draw: the pad in use, else the setting (Xbox when "auto" and nothing is plugged in).</summary>
    public static PadKind ShownPad
    {
        get
        {
            var p = Pad;
            if (p == PadKind.Xbox || p == PadKind.PlayStation) return p;
            return GameSettings.Data.padGlyphs == 2 ? PadKind.PlayStation : PadKind.Xbox;
        }
    }
    public static bool PadConnected => Gamepad.current != null;
    public static bool Rebinding => _rebind != null;

    public static InputActionAsset Asset { get { Init(); return _asset; } }
    public static InputAction Action(Act a) { Init(); return _a[(int)a]; }

    // ------------------------------------------------------------------ setup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot() { _ready = false; _asset = null; Init(); }

    public static void Init()
    {
        if (_ready) return;
        _ready = true;
        _asset = ScriptableObject.CreateInstance<InputActionAsset>();
        _asset.name = "NoMansLandInput";
        _asset.AddControlScheme(KeyboardGroup).WithRequiredDevice("<Keyboard>").WithOptionalDevice("<Mouse>");
        _asset.AddControlScheme(PadGroup).WithRequiredDevice("<Gamepad>");
        var map = _asset.AddActionMap("Player");
        int n = Enum.GetValues(typeof(Act)).Length;
        _a = new InputAction[n];

        var mv = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
        mv.AddCompositeBinding("2DVector")
          .With("Up", "<Keyboard>/w", KeyboardGroup).With("Down", "<Keyboard>/s", KeyboardGroup)
          .With("Left", "<Keyboard>/a", KeyboardGroup).With("Right", "<Keyboard>/d", KeyboardGroup);
        mv.AddBinding("<Gamepad>/leftStick", groups: PadGroup);
        _a[(int)Act.Move] = mv;

        var lk = map.AddAction("Look", InputActionType.PassThrough, expectedControlLayout: "Vector2");
        lk.AddBinding("<Mouse>/delta", groups: KeyboardGroup);
        lk.AddBinding("<Gamepad>/rightStick", groups: PadGroup);
        _a[(int)Act.Look] = lk;

        Button(map, Act.Fire, "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
        Button(map, Act.Aim, "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
        Button(map, Act.Reload, "<Keyboard>/r", "<Gamepad>/buttonWest");
        Button(map, Act.Jump, "<Keyboard>/space", "<Gamepad>/buttonSouth");
        Button(map, Act.Sprint, "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
        Button(map, Act.Crouch, "<Keyboard>/c", "<Gamepad>/buttonEast");
        Button(map, Act.Interact, "<Keyboard>/e", "<Gamepad>/buttonWest");      // the same button as Reload: near a door it opens it
        Button(map, Act.Primary, "<Keyboard>/1", "");
        Button(map, Act.Sidearm, "<Keyboard>/2", "");
        var sw = Button(map, Act.NextWeapon, "<Mouse>/scroll/up", "<Gamepad>/buttonNorth");
        sw.AddBinding("<Mouse>/scroll/down", groups: KeyboardGroup);
        Button(map, Act.Grenade, "<Keyboard>/g", "<Gamepad>/rightShoulder");
        Button(map, Act.NextGrenade, "<Keyboard>/t", "<Gamepad>/dpad/right");
        Button(map, Act.Frag, "<Keyboard>/4", "");
        Button(map, Act.Flash, "<Keyboard>/5", "");
        Button(map, Act.Stun, "", "");          // the stun grenade was taken out (it was a second flashbang); kept so saved bindings line up
        Button(map, Act.Smoke, "<Keyboard>/7", "");
        Button(map, Act.Molotov, "<Keyboard>/8", "");
        Button(map, Act.Gunsmith, "<Keyboard>/b", "<Gamepad>/dpad/down");
        Button(map, Act.WeaponMenu, "<Keyboard>/h", "<Gamepad>/dpad/up");
        Button(map, Act.Deploy, "<Keyboard>/space", "<Gamepad>/buttonSouth");
        Button(map, Act.Pause, "<Keyboard>/escape", "<Gamepad>/start");
        Button(map, Act.Map, "<Keyboard>/m", "<Gamepad>/select");
        Button(map, Act.Hands, "<Keyboard>/3", "");

        LoadBindings(GameSettings.Data.bindings);
        ApplyMask();
        _asset.Enable();
        InputSystem.onDeviceChange -= OnDeviceChange;
        InputSystem.onDeviceChange += OnDeviceChange;
        Driver.Make();
    }

    static InputAction Button(InputActionMap map, Act a, string key, string pad)
    {
        var act = map.AddAction(a.ToString(), InputActionType.Button);
        // an empty binding still makes a row that can be bound later
        act.AddBinding(key, groups: KeyboardGroup);
        act.AddBinding(pad, groups: PadGroup);
        _a[(int)a] = act;
        return act;
    }

    /// <summary>Controller bindings only count while "Use controller" is on.</summary>
    public static void ApplyMask()
    {
        if (_asset == null) return;
        _asset.bindingMask = GameSettings.Data.controller ? (InputBinding?)null : InputBinding.MaskByGroup(KeyboardGroup);
        if (!GameSettings.Data.controller && UsingPad) { UsingPad = false; DeviceSwitched?.Invoke(); }
    }

    static void OnDeviceChange(InputDevice d, InputDeviceChange c)
    {
        if (!(d is Gamepad)) return;
        if (c == InputDeviceChange.Added || c == InputDeviceChange.Reconnected) PadChanged?.Invoke(true, PadName(d as Gamepad));
        else if (c == InputDeviceChange.Removed || c == InputDeviceChange.Disconnected)
        {
            PadChanged?.Invoke(false, PadName(d as Gamepad));
            if (UsingPad) { UsingPad = false; DeviceSwitched?.Invoke(); }
        }
    }

    public static PadKind PadOf(Gamepad g)
    {
        if (g == null) return PadKind.None;
        int forced = GameSettings.Data.padGlyphs;            // 0 auto, 1 Xbox, 2 PlayStation
        if (forced == 1) return PadKind.Xbox;
        if (forced == 2) return PadKind.PlayStation;
        if (g is DualShockGamepad) return PadKind.PlayStation;
        if (g is XInputController) return PadKind.Xbox;
        string n = (g.displayName + " " + g.name).ToLowerInvariant();
        if (n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("playstation") || n.Contains("wireless controller")) return PadKind.PlayStation;
        if (n.Contains("xbox") || n.Contains("xinput")) return PadKind.Xbox;
        return PadKind.Generic;
    }

    public static string PadName(Gamepad g)
    {
        if (g == null) return "";
        switch (PadOf(g))
        {
            case PadKind.PlayStation: return g.displayName != null && g.displayName.ToLowerInvariant().Contains("dualsense") ? "DualSense Controller" : "PlayStation Controller";
            case PadKind.Xbox: return "Xbox Controller";
            default: return string.IsNullOrEmpty(g.displayName) ? "Controller" : g.displayName;
        }
    }

    // ------------------------------------------------------------------ reading
    /// <summary>Gameplay input is on: a match view with the cursor captured, no menu open, no rebinding running.</summary>
    public static bool Live => Captured && !Rebinding && !PlayerMotor.TestNoInput && !MenuOpen;
    /// <summary>The game has the controls (PlayerLook.LockCursor): on a PC the cursor is locked; on a phone there is none to lock.</summary>
    public static bool Captured;
    /// <summary>Set by full-screen menus (pause, settings) so gameplay ignores the buttons that drive them.</summary>
    public static bool MenuOpen;

    public static bool Pressed(Act a) { Init(); return (!MouseOff(a) && _a[(int)a].WasPressedThisFrame()) || TouchInput.Pressed(a); }
    // with touch controls the simulated finger is the mouse: its buttons must not also fire and aim
    // editor phone test: the mouse is the simulated finger, so its buttons are not Fire / Aim (a real mouse on a phone is)
    static bool MouseOff(Act a) => TouchInput.Simulate && (a == Act.Fire || a == Act.Aim);

    /// <summary>Menu "back": Esc, or B / Circle on a controller (fixed, not rebindable). Not on the frame a rebind ended.</summary>
    public static bool BackPressed
    {
        get
        {
            if (Rebinding || Time.frameCount - _rebindEnd <= 1) return false;
            var kb = Keyboard.current; var gp = Gamepad.current;
            return (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && GameSettings.Data.controller && gp.buttonEast.wasPressedThisFrame);
        }
    }
    static int _rebindEnd = -10;
    /// <summary>The frame a rebind finished (its Esc / Start must not also close the menu).</summary>
    public static bool RebindJustEnded => Time.frameCount - _rebindEnd <= 1;
    public static bool Released(Act a) { Init(); return (!MouseOff(a) && _a[(int)a].WasReleasedThisFrame()) || TouchInput.Released(a); }
    public static bool Held(Act a) { Init(); return (!MouseOff(a) && _a[(int)a].IsPressed()) || TouchInput.Held(a); }

    public static Vector2 Move
    {
        get
        {
            Init();
            Vector2 v = _a[(int)Act.Move].ReadValue<Vector2>();
            if (UsingPad) v = Dead(v, GameSettings.Data.deadLeft);
            Vector2 t = TouchInput.Move;
            if (t.sqrMagnitude > v.sqrMagnitude) v = t;
            return Vector2.ClampMagnitude(v, 1f);
        }
    }

    /// <summary>Aiming wanted this frame (hold or toggle, Settings > Game).</summary>
    public static bool AimHeld => GameSettings.Data.aimToggle ? _aimToggled : Held(Act.Aim);
    /// <summary>Sprint wanted (hold or toggle).</summary>
    public static bool SprintHeld => TouchInput.SprintLock && TouchInput.Driving || (GameSettings.Data.sprintToggle ? _sprintToggled : Held(Act.Sprint));
    static bool _aimToggled, _sprintToggled;

    /// <summary>Clears the toggled aim / sprint (death, weapon switch, reload, a menu).</summary>
    public static void ResetToggles(bool aim = true, bool sprint = true) { if (aim) _aimToggled = false; if (sprint) _sprintToggled = false; }

    /// <summary>
    /// How far the view should turn this frame, in mouse counts (PlayerLook multiplies by its base sensitivity).
    /// Mouse: X/Y sensitivity, multiplier, acceleration, invert. Controller: dead zone, response curve, X/Y speed,
    /// acceleration at full tilt, invert.
    /// </summary>
    public static Vector2 LookCounts
    {
        get
        {
            if (_lookFrame == Time.frameCount) return _look;       // asked by the camera and the gun sway: work it out once
            _lookFrame = Time.frameCount;
            _look = Look() + TouchInput.LookCounts;
            return _look;
        }
    }
    static int _lookFrame = -1;
    static Vector2 _look;

    static Vector2 Look()
    {
        {
            Init();
            var s = GameSettings.Data;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            if (UsingPad)
            {
                var gp = Gamepad.current;
                Vector2 v = gp != null ? Dead(gp.rightStick.ReadValue(), s.deadRight) : Vector2.zero;
                float m = v.magnitude;
                float c = Curve(m, s.padCurve);
                Vector2 dir = m > 1e-4f ? v / m : Vector2.zero;
                // full tilt held: speed ramps up (acceleration), released: back to normal at once
                _padHold = m > 0.93f ? _padHold + dt : 0f;
                float boost = 1f + s.padAccel * 1.6f * Mathf.Clamp01((_padHold - 0.18f) / 0.6f);
                // degrees per second at full tilt / base sensitivity (0.12 deg per count) = counts per second
                const float baseDegPerSec = 170f, degPerCount = 0.12f;
                return new Vector2(dir.x * c * s.padSensX, dir.y * c * s.padSensY * (s.padInvertY ? -1f : 1f))
                       * (baseDegPerSec / degPerCount) * boost * dt;
            }
            // touch: the mouse is the simulated finger (editor); TouchInput gives the look
            Vector2 d = Mouse.current != null && !TouchInput.Simulate ? Mouse.current.delta.ReadValue() : Vector2.zero;
            float speed = d.magnitude / dt;                                    // counts per second
            float gain = 1f + s.mouseAccel * s.mouseAccelMul * Mathf.Clamp01(speed / 4000f);
            float k = s.mouseMul * gain;
            return new Vector2(d.x * s.mouseSensX * k, d.y * s.mouseSensY * k * (s.mouseInvertY ? -1f : 1f));
        }
    }
    static float _padHold;

    static Vector2 Dead(Vector2 v, float dead)
    {
        float m = v.magnitude;
        if (m <= dead) return Vector2.zero;
        float t = Mathf.Clamp01((m - dead) / Mathf.Max(0.01f, 1f - dead));
        return v / m * t;
    }

    /// <summary>Stick response: 0 linear, 1 exponential (fine aim near the centre), 2 dynamic (S-curve), 3 classic.</summary>
    public static float Curve(float x, int curve)
    {
        x = Mathf.Clamp01(x);
        switch (curve)
        {
            case 1: return x * x;
            case 2: return x < 0.5f ? 2f * x * x * 0.9f + x * 0.1f : 1f - Mathf.Pow(-2f * x + 2f, 2f) * 0.45f - (1f - x) * 0.1f;
            case 3: return Mathf.Pow(x, 1.5f);
            default: return x;
        }
    }

    /// <summary>Is the given action bound to the same controller button as another one (Reload / Use share one)?</summary>
    public static bool SameButton(Act a, Act b)
    {
        Init();
        string pa = BindingPath(a, true), pb = BindingPath(b, true);
        return !string.IsNullOrEmpty(pa) && pa == pb && UsingPad;
    }

    // ------------------------------------------------------------------ frame driver
    class Driver : MonoBehaviour
    {
        static Driver _i;
        public static void Make()
        {
            if (_i != null) return;
            var go = new GameObject("GameInput");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            _i = go.AddComponent<Driver>();
        }

        float _rumbleUntil;
        void Update()
        {
            var s = GameSettings.Data;
            // which device was used last
            var gp = Gamepad.current;
            bool pad = false, kbm = false;
            string what = null;
            if (gp != null && s.controller)
            {
                if (gp.leftStick.ReadValue().sqrMagnitude > 0.2f || gp.rightStick.ReadValue().sqrMagnitude > 0.2f
                    || gp.leftTrigger.ReadValue() > 0.4f || gp.rightTrigger.ReadValue() > 0.4f) { pad = true; what = "pad stick/trigger"; }
                else foreach (var c in gp.allControls) if (c is UnityEngine.InputSystem.Controls.ButtonControl b && b.wasPressedThisFrame) { pad = true; what = "pad " + c.path; break; }
            }
            var kb = Keyboard.current; var ms = Mouse.current;
            // phones: the back button comes in as Escape (not a keyboard); in the editor phone test the mouse is the finger
            if (kb != null && kb.anyKey.wasPressedThisFrame && !(TouchInput.On && kb.escapeKey.wasPressedThisFrame)) { kbm = true; what ??= "keyboard"; }
            if (ms != null && !TouchInput.Simulate && (ms.delta.ReadValue().sqrMagnitude > 9f || ms.leftButton.wasPressedThisFrame || ms.rightButton.wasPressedThisFrame)) { kbm = true; what ??= "mouse"; }
            if ((pad || kbm) && TouchInput.Active) { TouchInput.UsedOther(what); DeviceSwitched?.Invoke(); }
            if (pad && !UsingPad) { UsingPad = true; DeviceSwitched?.Invoke(); }
            else if (kbm && !pad && UsingPad) { UsingPad = false; DeviceSwitched?.Invoke(); }

            // toggles
            if (Live)
            {
                if (s.aimToggle && Pressed(Act.Aim)) _aimToggled = !_aimToggled;
                if (s.sprintToggle && Pressed(Act.Sprint)) _sprintToggled = !_sprintToggled;
                if (_sprintToggled && Move.sqrMagnitude < 0.04f) _sprintToggled = false;      // stopping ends a toggled sprint
            }
            else { _aimToggled = false; }

            if (_rumbleUntil > 0f && Time.unscaledTime > _rumbleUntil) { _rumbleUntil = 0f; Gamepad.current?.SetMotorSpeeds(0f, 0f); }
        }

        public void Rumble(float low, float high, float time, float force = -1f)
        {
            var gp = Gamepad.current;
            float k = force >= 0f ? force : GameSettings.Data.vibration;
            if (gp == null || (force < 0f && !UsingPad) || k <= 0f) return;
            gp.SetMotorSpeeds(Mathf.Clamp01(low * k), Mathf.Clamp01(high * k));
            _rumbleUntil = Mathf.Max(_rumbleUntil, Time.unscaledTime + time);
        }

        void OnDisable() { Gamepad.current?.SetMotorSpeeds(0f, 0f); }
        void OnApplicationFocus(bool f) { if (!f) Gamepad.current?.SetMotorSpeeds(0f, 0f); }
        public static Driver I => _i;
    }

    /// <summary>Controller vibration (scaled by Settings > Controller > Vibration; nothing on keyboard).</summary>
    public static void Rumble(float low, float high, float time) { Init(); Driver.I?.Rumble(low, high, time); }

    /// <summary>The "test vibration" button: buzz at this strength even when the mouse clicked it.</summary>
    public static void RumbleTest(float strength) { Init(); Driver.I?.Rumble(0.7f, 1f, 0.45f, strength); }

    /// <summary>Short names of the actions on a controller control ("Jump / Deploy").</summary>
    public static string ActionsOn(string padPath)
    {
        Init();
        var names = new List<string>();
        foreach (Act a in Enum.GetValues(typeof(Act)))
        {
            if (a == Act.Move || a == Act.Look) continue;
            int i = BindingIndex(a, true);
            if (i < 0 || _a[(int)a].bindings[i].effectivePath != padPath) continue;
            names.Add(Short(a));
        }
        return names.Count == 0 ? null : string.Join(" / ", names);
    }

    public static string Short(Act a)
    {
        switch (a)
        {
            case Act.Aim: return "Aim";
            case Act.Interact: return "Use";
            case Act.NextWeapon: return "Switch Weapon";
            case Act.Grenade: return "Grenade";
            case Act.NextGrenade: return "Next Grenade";
            case Act.WeaponMenu: return "Armory";
            case Act.Pause: return "Pause Menu";
            case Act.Map: return "Map";
            case Act.Hands: return "Hands";
            case Act.Frag: return "Frag";
            case Act.Molotov: return "Molotov";
            default: return a.ToString();
        }
    }

    // ------------------------------------------------------------------ bindings: names, rebinding, saving
    /// <summary>Index of the binding a slot shows for a device group (part = direction of Move).</summary>
    public static int BindingIndex(Act a, bool pad, int part = -1)
    {
        Init();
        var act = _a[(int)a];
        string g = pad ? PadGroup : KeyboardGroup;
        var bs = act.bindings;
        if (part >= 0)
        {
            string[] names = { "up", "down", "left", "right" };
            for (int i = 0; i < bs.Count; i++)
                if (bs[i].isPartOfComposite && string.Equals(bs[i].name, names[part], StringComparison.OrdinalIgnoreCase) && Has(bs[i].groups, g)) return i;
            return -1;
        }
        for (int i = 0; i < bs.Count; i++)
            if (!bs[i].isComposite && !bs[i].isPartOfComposite && Has(bs[i].groups, g)) return i;
        return -1;
    }

    static bool Has(string groups, string g) => !string.IsNullOrEmpty(groups) && groups.Split(';').Contains(g);

    static string BindingPath(Act a, bool pad, int part = -1)
    {
        int i = BindingIndex(a, pad, part);
        if (i < 0) return "";
        return _a[(int)a].bindings[i].effectivePath ?? "";
    }

    /// <summary>Short text for a binding: "R", "LMB", "Left Shift"; for a controller the button name of the pad in use.</summary>
    public static string Name(Act a, bool pad, int part = -1)
    {
        // looked up every frame by HUD hints: reading an action's bindings makes garbage, so the text is kept
        // until a binding changes (rebinding, reset, loading) or the controller kind changes
        if (!_nameHooked) { _nameHooked = true; InputSystem.onActionChange += (o, c) => { if (c == InputActionChange.BoundControlsChanged) _names.Clear(); }; }
        int key = ((int)a * 8 + (part + 1)) * 8 + (pad ? 1 + (int)Pad : 0);
        if (_names.TryGetValue(key, out var cached)) return cached;
        string p = BindingPath(a, pad, part);
        string s = a == Act.NextWeapon && !pad && (p == "<Mouse>/scroll/up" || p == "<Mouse>/scroll/down") ? "MOUSE WHEEL"
                 : PathName(p, pad ? (Pad == PadKind.None ? PadKind.Xbox : Pad) : PadKind.None);
        _names[key] = s;
        return s;
    }
    static readonly Dictionary<int, string> _names = new Dictionary<int, string>();
    static bool _nameHooked;
    /// <summary>Forget the cached button names (bindings were changed in a way Unity does not report).</summary>
    public static void NamesChanged() => _names.Clear();

    /// <summary>Button prompt for the device in use (keyboard text or controller button).</summary>
    public static string Prompt(Act a) => TouchInput.Active && !UsingPad ? TouchInput.Label(a) : Name(a, UsingPad);

    public static string PathName(string path, PadKind pad)
    {
        if (string.IsNullOrEmpty(path)) return "—";
        if (pad != PadKind.None || path.StartsWith("<Gamepad>"))
        {
            string c = path.Substring(path.IndexOf('/') + 1);
            bool ps = pad == PadKind.PlayStation;
            switch (c)
            {
                case "buttonSouth": return ps ? "CROSS" : "A";
                case "buttonEast": return ps ? "CIRCLE" : "B";
                case "buttonWest": return ps ? "SQUARE" : "X";
                case "buttonNorth": return ps ? "TRIANGLE" : "Y";
                case "leftShoulder": return ps ? "L1" : "LB";
                case "rightShoulder": return ps ? "R1" : "RB";
                case "leftTrigger": return ps ? "L2" : "LT";
                case "rightTrigger": return ps ? "R2" : "RT";
                case "leftStickPress": return ps ? "L3" : "LS";
                case "rightStickPress": return ps ? "R3" : "RS";
                case "start": return ps ? "OPTIONS" : "MENU";
                case "select": return ps ? "CREATE" : "VIEW";
                case "dpad/up": return "D-PAD UP";
                case "dpad/down": return "D-PAD DOWN";
                case "dpad/left": return "D-PAD LEFT";
                case "dpad/right": return "D-PAD RIGHT";
                case "leftStick": return ps ? "L-STICK" : "LEFT STICK";
                case "rightStick": return ps ? "R-STICK" : "RIGHT STICK";
            }
            return c.ToUpperInvariant();
        }
        switch (path)
        {
            case "<Mouse>/leftButton": return "MOUSE 1";
            case "<Mouse>/rightButton": return "MOUSE 2";
            case "<Mouse>/middleButton": return "MOUSE 3";
            case "<Mouse>/backButton": return "MOUSE 4";
            case "<Mouse>/forwardButton": return "MOUSE 5";
            case "<Mouse>/scroll/up": return "WHEEL UP";
            case "<Mouse>/scroll/down": return "WHEEL DOWN";
        }
        string s = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        return string.IsNullOrEmpty(s) ? "—" : s.ToUpperInvariant().Replace("LEFT ", "L-").Replace("RIGHT ", "R-")
                                                 .Replace("L-SHIFT", "LEFT SHIFT").Replace("L-CTRL", "LEFT CTRL").Replace("L-ALT", "LEFT ALT");
    }

    /// <summary>Other actions using the same key or button (shown as a warning next to the row).</summary>
    public static string ClashWith(Act a, bool pad, int part = -1)
    {
        string p = BindingPath(a, pad, part);
        if (string.IsNullOrEmpty(p)) return null;
        foreach (var list in new[] { MoveSlots, CombatSlots, GearSlots })
            foreach (var s in list)
            {
                if (s.act == a && s.part == part) continue;
                if (BindingPath(s.act, pad, s.part) != p) continue;
                // shared on purpose: Jump / Deploy (deploy only on the spawn map), Reload / Use on a controller (context)
                if (Pair(a, s.act, Act.Jump, Act.Deploy)) continue;
                if (pad && Pair(a, s.act, Act.Reload, Act.Interact)) continue;
                return s.label;
            }
        return null;
    }
    static bool Pair(Act a, Act b, Act x, Act y) => (a == x && b == y) || (a == y && b == x);

    static InputActionRebindingExtensions.RebindingOperation _rebind;

    /// <summary>
    /// Waits for the next key / button and binds it. Esc (or Start on a controller) cancels; Backspace on the keyboard
    /// clears the binding. done(true) when something changed.
    /// </summary>
    public static void Rebind(Act a, bool pad, int part, Action<bool> done)
    {
        Init();
        CancelRebind();
        int index = BindingIndex(a, pad, part);
        if (index < 0) { done?.Invoke(false); return; }
        var act = _a[(int)a];
        act.Disable();
        var op = act.PerformInteractiveRebinding(index)
            .WithCancelingThrough(pad ? "<Gamepad>/start" : "<Keyboard>/escape")
            .WithControlsExcluding("<Mouse>/position").WithControlsExcluding("<Mouse>/delta")
            .WithControlsExcluding("<Pointer>/position").WithControlsExcluding("<Pointer>/delta")
            .WithControlsExcluding("<Mouse>/scroll").WithControlsExcluding("<Mouse>/scroll/x")
            .WithControlsExcluding("<Mouse>/scroll/y").WithControlsExcluding("<Mouse>/scroll/left").WithControlsExcluding("<Mouse>/scroll/right")
            .WithControlsExcluding("<Gamepad>/leftStick").WithControlsExcluding("<Gamepad>/rightStick")
            .OnMatchWaitForAnother(0.08f);
        if (pad) op.WithControlsHavingToMatchPath("<Gamepad>");
        else op.WithControlsHavingToMatchPath("<Keyboard>").WithControlsHavingToMatchPath("<Mouse>");
        bool clear = false;
        op.OnPotentialMatch(o =>
        {
            // Backspace = clear this binding
            if (!pad && o.selectedControl != null && o.selectedControl.path.EndsWith("/backspace")) { clear = true; o.Cancel(); }
        });
        op.OnComplete(o => Finish(act, true, done));
        op.OnCancel(o =>
        {
            if (clear) act.ApplyBindingOverride(index, ""); _names.Clear();
            Finish(act, clear, done);
        });
        _rebind = op;
        op.Start();
    }

    static void Finish(InputAction act, bool changed, Action<bool> done)
    {
        var op = _rebind; _rebind = null;
        _rebindEnd = Time.frameCount;
        _names.Clear();
        try { op?.Dispose(); } catch { }
        act.Enable();
        if (changed) { SaveBindings(); BindingsChanged?.Invoke(); }
        done?.Invoke(changed);
    }

    public static void CancelRebind()
    {
        if (_rebind == null) return;
        var op = _rebind;
        try { op.Cancel(); } catch { }
        if (_rebind == op) { _rebind = null; try { op.Dispose(); } catch { } }
    }

    /// <summary>Back to the default keys (pad = false) or default controller buttons (pad = true).</summary>
    public static void ResetBindings(bool pad)
    {
        Init();
        foreach (var act in _a)
            for (int i = 0; i < act.bindings.Count; i++)
                if (Has(act.bindings[i].groups, pad ? PadGroup : KeyboardGroup)) { act.RemoveBindingOverride(i); _names.Clear(); }
        SaveBindings();
        BindingsChanged?.Invoke();
    }

    /// <summary>All changed bindings as text (the Settings screen keeps it to undo on Cancel).</summary>
    public static string BindingsJson { get { Init(); return _asset.SaveBindingOverridesAsJson(); } }

    /// <summary>Back to exactly these bindings (Cancel in Settings).</summary>
    public static void RestoreBindings(string json)
    {
        Init();
        CancelRebind();
        _asset.RemoveAllBindingOverrides(); _names.Clear();
        LoadBindings(json);
        SaveBindings();
        BindingsChanged?.Invoke();
    }

    static void SaveBindings()
    {
        GameSettings.Data.bindings = _asset.SaveBindingOverridesAsJson();
        GameSettings.Save();
    }

    static void LoadBindings(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        _names.Clear();
        try { _asset.LoadBindingOverridesFromJson(json); }
        catch (Exception e) { Debug.LogWarning("[GameInput] saved bindings could not be read: " + e.Message); }
    }
}

static class StringArrayExt
{
    public static bool Contains(this string[] a, string s) { foreach (var x in a) if (x == s) return true; return false; }
}
