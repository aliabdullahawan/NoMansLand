using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Settings: GAME, CONTROLS (keyboard + mouse), CONTROLLER, GRAPHICS, AUDIO, POST-FX.
// Works on a copy of the settings: SAVE & APPLY makes it live and saves it, CANCEL throws it away (sound and colour
// changes are heard / seen at once while editing and put back on cancel; key changes too).
public class SettingsScreen : MenuScreen
{
    static readonly string[] PcTabs = { "GAME", "CROSSHAIR", "CONTROLS", "CONTROLLER", "GRAPHICS", "AUDIO", "POST-FX" };
    static readonly string[] PhoneTabs = { "GAME", "CROSSHAIR", "CONTROLS", "CONTROLLER", "GRAPHICS", "AUDIO", "POST-FX", "TOUCH" };
    // visible tab -> page id (pages keep their old ids; CROSSHAIR is page 7)
    static int PageOf(int tab) => tab == 0 ? 0 : tab == 1 ? 7 : tab - 1;
    static string[] TabNames => TouchInput.On ? PhoneTabs : PcTabs;
    static readonly string[] HoldToggle = { "HOLD", "TOGGLE" };
    static readonly string[] OnOff = { "OFF", "ON" };
    public static int StartTab;

    SettingsData E;                       // the copy being edited
    string _bindSnap;                     // bindings when the screen opened (undo on cancel)
    string _savedJson;
    W.Tabs _tabs, _sub;
    RectTransform _page, _subHolder;
    TextMeshProUGUI _info, _status;
    Image _infoBg;
    W.Btn _reset, _cancel, _apply;
    readonly List<W.Row> _rows = new List<W.Row>();
    readonly List<Selectable> _chain = new List<Selectable>();
    readonly int[] _subOf = new int[8];
    string _hint;
    bool _waiting;                        // a rebind is running
    float _revertAt = -1f; SettingsData _revertTo;

    public override bool Busy => _waiting || GameInput.Rebinding || GameInput.RebindJustEnded;

    protected override void Build()
    {
        E = GameSettings.Data.Copy();
        _bindSnap = GameInput.BindingsJson;
        _savedJson = Json(GameSettings.Data);
        GameInput.MenuOpen = true;
        Ui.Backdrop(Full, PauseMenu.IsOpen ? 0.9f : 0.94f);
        R.SetAsLastSibling();
        Ui.Header(R, "SETTINGS", Back);

        _tabs = W.TabBar(R, TabNames, 50, 100, 1820, 56);
        _tabs.onChange = i => ShowTab(i);
        // the controller's bumper icons at the ends of the bar
        var lb = Ui.At(Ui.Rect("LB", R), 6, 112, 40, 32); lb.gameObject.AddComponent<PadOnly>().Set("<Gamepad>/leftShoulder", "Q");
        var rb = Ui.At(Ui.Rect("RB", R), 1876, 112, 40, 32); rb.gameObject.AddComponent<PadOnly>().Set("<Gamepad>/rightShoulder", "E");

        _subHolder = Ui.At(Ui.Rect("Sub", R), 50, 164, 1820, 42);
        _page = Ui.At(Ui.Rect("Page", R), 0, 0, 1920, 1080);

        // info line (what the focused option does) and the bottom buttons
        var infoRt = Ui.At(Ui.Rect("Info", R), 50, 964, 1820, 42);
        _infoBg = infoRt.gameObject.AddComponent<Image>();
        _info = Ui.Label(infoRt, "", 19f, Ui.Medium, Ui.Text2, TextAlignmentOptions.Center);
        Ui.Fill(_info.rectTransform, 16, 0, 16, 0);
        _info.characterSpacing = 1.5f;
        Ui.At(Ui.Img(R, Ui.LineSoft, null, "BottomRule").rectTransform, 50, 1014, 1820, 1);
        _reset = W.Button(R, "RESET TO DEFAULT", ResetTab);
        Ui.At(_reset.rt, 50, 1024, 270, 46);
        _cancel = W.Button(R, "CANCEL", Back);
        Ui.At(_cancel.rt, 1320, 1024, 260, 46);
        _apply = W.Button(R, "SAVE & APPLY", Apply, true);
        Ui.At(_apply.rt, 1600, 1024, 270, 46);
        _status = Ui.Label(R, "", 17f, Ui.Medium, Ui.Text3, TextAlignmentOptions.MidlineLeft);
        Ui.At(_status.rectTransform, 340, 1024, 900, 46);

        _tabs.Set(Mathf.Clamp(StartTab, 0, TabNames.Length - 1));
        StartTab = 0;
    }

    static string Json(SettingsData d) { var c = d.Copy(); c.bindings = ""; return JsonUtility.ToJson(c); }
    bool Dirty => Json(E) != _savedJson || GameInput.BindingsJson != _bindSnap;

    // ================================================================ pages
    void ShowTab(int i)
    {
        GameInput.CancelRebind();
        _waiting = false;
        foreach (Transform c in _subHolder) Destroy(c.gameObject);
        _sub = null;
        int pg = PageOf(i);
        string[] subs = pg == 1 ? new[] { "MOVEMENT & COMBAT", "GEAR & MENUS", "MOUSE & SENSITIVITY" }
                      : pg == 2 ? new[] { "GENERAL & STICKS", "BUTTON LAYOUT", "AIM SENSITIVITY" } : null;
        if (subs != null)
        {
            _sub = W.TabBar(_subHolder, subs, 0, 0, 1820, 42, true);
            _sub.onChange = s => { _subOf[i] = s; BuildPage(); };
            _sub.Set(_subOf[i], false);
        }
        BuildPage();
    }

    void BuildPage()
    {
        foreach (Transform c in _page) Destroy(c.gameObject);
        _rows.Clear(); _chain.Clear();
        W.ResetStripes();
        _hint = null;
        int s = _sub != null ? _sub.Current : 0;
        switch (PageOf(_tabs.Current))
        {
            case 0: GamePage(); break;
            case 7: CrossPage(); break;
            case 1: if (s == 2) MousePage(); else KeysPage(s); break;
            case 2: if (s == 0) PadPage(); else if (s == 1) PadLayoutPage(); else PadAimPage(); break;
            case 3: GraphicsPage(); break;
            case 4: AudioPage(); break;
            case 5: PostPage(); break;
            case 6: TouchPage(); break;
        }
        Chain();
        Focus(null);
    }

    RectTransform Col(string title, float x, float w, float y = 220, float h = 734)
    {
        var body = Ui.Section(_page, title, x, y, w, h);
        return Ui.List(body, 12f, 4f);
    }

    W.Row Add(W.Row r, string help) { if (help != null) r.help = () => help; _rows.Add(r); _chain.Add(r.sel); HookHelp(r); return r; }

    void HookHelp(W.Row r)
    {
        var prev = r.sel.onFocus;
        r.sel.onFocus = f => { prev?.Invoke(f); if (f) ShowHelp(r.help?.Invoke()); };
    }

    void ShowHelp(string s) { _info.text = s ?? _hint ?? ""; }

    // ---------------------------------------------------------------- GAME
    void GamePage()
    {
        var a = Col("GAMEPLAY", 50, 895);
        Add(W.Slider(a, "Field of View", () => E.fov, v => E.fov = v, 50, 90, 1, v => Mathf.RoundToInt(v) + "°"), "How wide you see at the hip. Wider shows more around you; scopes keep their own zoom.");
        Add(W.Slider(a, "Weapon Bob", () => E.weaponBob, v => E.weaponBob = v, 0, 1, 0.05f, Ui.Pct), "How much the gun moves in your hands while walking and running.");
        Add(W.Choice(a, "Aim Down Sights", () => HoldToggle, () => E.aimToggle ? 1 : 0, i => E.aimToggle = i == 1), "HOLD: aim while the button is held.  TOGGLE: press once to aim, again to stop.");
        Add(W.Choice(a, "Crouch", () => HoldToggle, () => E.crouchToggle ? 1 : 0, i => E.crouchToggle = i == 1), "HOLD: crouch while the button is held.  TOGGLE: press to crouch, press again to stand.");
        Add(W.Choice(a, "Sprint", () => HoldToggle, () => E.sprintToggle ? 1 : 0, i => E.sprintToggle = i == 1), "TOGGLE: press once to run; stopping or aiming ends the sprint.");
        Add(W.Toggle(a, "Auto Reload", () => E.autoReload, v => E.autoReload = v), "Pulling the trigger with an empty magazine starts a reload.");
        Add(W.Toggle(a, "Menu Animations", () => !E.reduceMotion, v => E.reduceMotion = !v), "Fades and moving backgrounds in the menus. Off: menus change at once.");
        Add(W.Toggle(a, "Notice at Start", () => E.notice, v => E.notice = v), "Shows the early-access and photosensitivity notice when the game starts.");

        var b = Col("HUD & INTERFACE", 975, 895);
        Add(W.Slider(b, "HUD Size", () => E.hudScale, v => E.hudScale = v, 0.8f, 1.2f, 0.05f, Ui.Pct), "Size of the in-game HUD (health, ammo, map, score).");
        Add(W.Toggle(b, "Kill Feed", () => E.killFeed, v => E.killFeed = v), "The list of who eliminated whom, top right.");
        Add(W.Toggle(b, "Friendly Names", () => E.friendNames, v => E.friendNames = v), "Names above your team-mates.");
        Add(W.Toggle(b, "FPS Counter", () => E.showFps, v => E.showFps = v), "Frames per second, small in the top-left corner, on every screen.");
        Add(W.Choice(b, "FPS Counter Colour", () => FpsMeter.ColorNames, () => E.fpsColor, i => E.fpsColor = i), "Colour of the frames-per-second number.");
    }

    void CrossPage()
    {
        var a = Col("CROSSHAIR", 50, 895);
        Add(W.Choice(a, "Colour", () => CrossNames(), () => E.crosshairColor, i => E.crosshairColor = i), "Colour of the crosshair at the hip.");
        Add(W.Slider(a, "Opacity", () => E.crosshairOpacity, v => E.crosshairOpacity = v, 0.2f, 1f, 0.05f, Ui.Pct), "How see-through the crosshair is.");
        Add(W.Toggle(a, "Outline", () => E.crossOutline, v => E.crossOutline = v), "A thin dark edge so it shows on bright ground.");
        Add(W.Toggle(a, "Centre Dot", () => E.crossDot, v => E.crossDot = v), "A dot in the middle of the crosshair.");
        Add(W.Choice(a, "Style", () => new[] { "STATIC", "DYNAMIC" }, () => E.crossDynamic ? 1 : 0, i => E.crossDynamic = i == 1), "DYNAMIC: the arms open when you move, jump or spray.  STATIC: they stay put.");
        Add(W.Slider(a, "Gap", () => E.crossGap, v => E.crossGap = v, 0f, 20f, 1f, v => Mathf.RoundToInt(v) + " px"), "Distance from the centre to the arms (the smallest gap when dynamic).");
        Add(W.Slider(a, "Arm Length", () => E.crossLength, v => E.crossLength = v, 2f, 20f, 1f, v => Mathf.RoundToInt(v) + " px"), null);
        Add(W.Slider(a, "Thickness", () => E.crossThickness, v => E.crossThickness = v, 1f, 6f, 1f, v => Mathf.RoundToInt(v) + " px"), null);

        var b = Col("HITS, WEAPONS & THROWS", 975, 895, 220, 330);
        Add(W.Toggle(b, "Hit Colour", () => E.hitColorOn, v => E.hitColorOn = v), "The crosshair flashes another colour when your shot hits.");
        Add(W.Choice(b, "Hit Colour Is", () => CrossNames(), () => E.hitColor, i => E.hitColor = i), null);
        Add(W.Toggle(b, "Hit Marker", () => E.hitMarker, v => E.hitMarker = v), "A small X flashes around the centre when you hit someone.");
        Add(W.Toggle(b, "Sniper Crosshair", () => E.sniperCross, v => E.sniperCross = v), "Show the crosshair at the hip with sniper rifles.");
        Add(W.Toggle(b, "Shotgun Circle", () => E.shotgunCircle, v => E.shotgunCircle = v), "Shotguns: a circle showing the pellet spread with a centre dot, instead of the cross.");
        Add(W.Choice(b, "Throw Line Colour", () => CrossNames(), () => E.throwLineColor, i => E.throwLineColor = i), "Colour of the grenade aim line and landing ring.");

        // live preview of what the crosshair will look like in a match (a hit flashes every 2 s)
        var pv = Ui.Section(_page, "PREVIEW", 975, 566, 895, 388);
        CrosshairPreview.Make(pv, 150, 70, "RIFLE / PISTOL", false, () => E);
        CrosshairPreview.Make(pv, 505, 70, "SHOTGUN", true, () => E);
    }

    static string[] CrossNames()
    {
        var n = SettingsApply.CrossColorNames;
        string[] hex = { "8CFF8C", "F2F2EB", "FFDB59", "73E6FF", "FF6152" };
        var o = new string[n.Length];
        for (int i = 0; i < n.Length; i++) o[i] = "<color=#" + hex[i] + ">■</color>  " + n[i];
        return o;
    }

    // ---------------------------------------------------------------- CONTROLS (keyboard)
    void KeysPage(int sub)
    {
        _hint = "CLICK ANY BOX TO REBIND.  PRESS ESC TO CANCEL, BACKSPACE TO CLEAR.";
        if (sub == 0)
        {
            var a = Col("MOVEMENT & STANCE", 50, 895);
            foreach (var s in GameInput.MoveSlots) KeyRow(a, s, false);
            var b = Col("COMBAT & WEAPON HANDLING", 975, 895);
            foreach (var s in GameInput.CombatSlots) KeyRow(b, s, false);
        }
        else
        {
            var a = Col("GRENADES", 50, 895);
            foreach (var s in GameInput.GearSlots.Where(x => x.act <= Act.Molotov)) KeyRow(a, s, false);
            var b = Col("MENUS & SPAWN MAP", 975, 895);
            foreach (var s in GameInput.GearSlots.Where(x => x.act > Act.Molotov)) KeyRow(b, s, false);
            W.Heading(b, "FIXED KEYS");
            Add(W.Info(b, "Pause Menu / Back", () => "ESC", 0.42f), "Always Esc, so you can never lock yourself out of the menu.");
            Add(W.Info(b, "Debug Overlay", () => "F3", 0.42f), "Shows frame time and network numbers.");
        }
    }

    void KeyRow(RectTransform list, GameInput.Slot s, bool pad)
    {
        Func<bool> tg = null; Action<bool> st = null;
        if (s.act == Act.Aim) { tg = () => E.aimToggle; st = v => E.aimToggle = v; }
        else if (s.act == Act.Crouch) { tg = () => E.crouchToggle; st = v => E.crouchToggle = v; }
        else if (s.act == Act.Sprint) { tg = () => E.sprintToggle; st = v => E.sprintToggle = v; }
        bool mine = false;
        W.Row r = null;
        r = W.Key(list, s.label, () => GameInput.Name(s.act, pad, s.part),
            () =>
            {
                if (GameInput.Rebinding) return;
                mine = true; _waiting = true;
                ShowHelp(pad ? "PRESS A BUTTON FOR " + s.label.ToUpperInvariant() + ".  START / OPTIONS TO CANCEL." : "PRESS A KEY FOR " + s.label.ToUpperInvariant() + ".  ESC TO CANCEL, BACKSPACE TO CLEAR.");
                r.Paint();
                GameInput.Rebind(s.act, pad, s.part, changed =>
                {
                    mine = false; _waiting = false;
                    foreach (var x in _rows) x.Paint();
                    ShowHelp(r.help?.Invoke());
                    if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(r.sel.gameObject);
                });
            },
            () => mine && GameInput.Rebinding,
            () => GameInput.ClashWith(s.act, pad, s.part), tg, st);
        Add(r, null);
        var h = r.help;
        r.help = () => h?.Invoke() ?? s.help;
    }

    // ---------------------------------------------------------------- MOUSE
    void MousePage()
    {
        var a = Col("MOUSE LOOK", 50, 895);
        Add(W.Slider(a, "Sensitivity X (Left / Right)", () => E.mouseSensX, v => E.mouseSensX = v, 0.05f, 5f, 0.01f, v => v.ToString("0.00")), "How far the view turns left and right per mouse movement.");
        Add(W.Slider(a, "Sensitivity Y (Up / Down)", () => E.mouseSensY, v => E.mouseSensY = v, 0.05f, 5f, 0.01f, v => v.ToString("0.00")), "How far the view turns up and down per mouse movement.");
        Add(W.Slider(a, "Sensitivity Multiplier", () => E.mouseMul, v => E.mouseMul = v, 0.1f, 3f, 0.05f, v => "x" + v.ToString("0.00")), "Scales both directions together. Handy after changing your mouse DPI.");
        Add(W.Slider(a, "Mouse Acceleration", () => E.mouseAccel, v => E.mouseAccel = v, 0f, 1f, 0.05f, v => v <= 0.001f ? "OFF" : Ui.Pct(v)), "Fast flicks turn further than slow movements. OFF keeps it 1:1 (most players).");
        var accMul = Add(W.Slider(a, "Acceleration Multiplier", () => E.mouseAccelMul, v => E.mouseAccelMul = v, 1f, 4f, 0.1f, v => "x" + v.ToString("0.0")), "How strong the acceleration gets at full speed.");
        Add(W.Toggle(a, "Invert Vertical", () => E.mouseInvertY, v => E.mouseInvertY = v), "Moving the mouse forward looks down.");
        accMul.rt.gameObject.AddComponent<Ticker>().tick = () =>
        {
            bool on = E.mouseAccel > 0f;
            if (accMul.sel.interactable != on) { accMul.sel.interactable = on; accMul.Paint(); }
        };

        var b = Col("AIM DOWN SIGHTS (PER ZOOM)", 975, 895);
        AdsRows(b, E.adsMouse);
    }

    static readonly string[] ZoomLabels = { "1x (Red Dot / Iron Sights)", "2x Scope", "3x Scope", "4x Scope", "6x Scope", "8x Scope" };

    void AdsRows(RectTransform list, float[] arr)
    {
        for (int i = 0; i < 6; i++)
        {
            int k = i;
            Add(W.Slider(list, ZoomLabels[i], () => arr[k], v => arr[k] = v, 0.2f, 2f, 0.01f, v => "x" + v.ToString("0.00"), 0.52f),
                "x1.00 = the natural speed for this zoom (the view moves as far on screen as at the hip). Lower = steadier.");
        }
        W.Gap(list, 8);
        var note = Ui.Label(Ui.Rect("Note", list), "", 17f, Ui.Regular, Ui.Text3, TextAlignmentOptions.TopLeft);
        Ui.Height(note.transform.parent as RectTransform, 60);
        Ui.Fill(note.rectTransform, 6, 0, 6, 0);
        note.textWrappingMode = TextWrappingModes.Normal;
        note.text = "Scopes found in the game: 1x, 2x, 3x, 4x, 6x and 8x. The gunsmith shows the zoom of each optic.";
    }

    // ---------------------------------------------------------------- CONTROLLER
    void PadStatus(float y)
    {
        var rt = Ui.At(Ui.Rect("PadStatus", _page), 50, y, 1820, 0);
        rt.gameObject.AddComponent<PadStatusLine>();
    }

    void PadPage()
    {
        var a = Col("CONTROLLER", 50, 895);
        Add(W.Toggle(a, "Use Controller", () => E.controller, v => E.controller = v), "Off: a plugged-in controller is ignored in the game and menus.");
        Add(W.Choice(a, "Button Icons", () => new[] { "AUTOMATIC", "XBOX", "PLAYSTATION" }, () => E.padGlyphs, i => E.padGlyphs = i), "Which button names and icons the game shows. AUTOMATIC follows the controller you plug in.");
        Add(W.Slider(a, "Vibration", () => E.vibration, v => E.vibration = v, 0f, 1f, 0.05f, v => v <= 0.001f ? "OFF" : Ui.Pct(v)), "Rumble when firing, getting hit and from explosions.");
        W.Heading(a, "LOOK");
        Add(W.Slider(a, "Look Sensitivity X", () => E.padSensX, v => E.padSensX = v, 0.1f, 3f, 0.05f, v => v.ToString("0.00")), "Turn speed left and right at full stick.");
        Add(W.Slider(a, "Look Sensitivity Y", () => E.padSensY, v => E.padSensY = v, 0.1f, 3f, 0.05f, v => v.ToString("0.00")), "Turn speed up and down at full stick.");
        Add(W.Slider(a, "Look Acceleration", () => E.padAccel, v => E.padAccel = v, 0f, 1f, 0.05f, v => v <= 0.001f ? "OFF" : Ui.Pct(v)), "Holding the stick fully over speeds the turn up after a moment.");
        Add(W.Choice(a, "Aim Response Curve", () => new[] { "LINEAR", "EXPONENTIAL", "DYNAMIC", "CLASSIC" }, () => E.padCurve, i => E.padCurve = i),
            "LINEAR: speed follows the stick.  EXPONENTIAL: fine aim near the centre.  DYNAMIC: S-curve.  CLASSIC: in between.");
        Add(W.Toggle(a, "Invert Vertical", () => E.padInvertY, v => E.padInvertY = v), "Pushing the stick up looks down.");

        var b = Col("STICKS & TEST", 975, 895);
        Add(W.Slider(b, "Left Stick Dead Zone", () => E.deadLeft, v => E.deadLeft = v, 0f, 0.4f, 0.01f, Ui.Pct), "Stick movement ignored around the centre (stops drift on worn sticks).");
        Add(W.Slider(b, "Right Stick Dead Zone", () => E.deadRight, v => E.deadRight = v, 0f, 0.4f, 0.01f, Ui.Pct), null);
        var test = Ui.Rect("Test", b);
        Ui.Height(test, 330);
        test.gameObject.AddComponent<StickTest>().Init(() => E);
        var vib = W.Button(b, "TEST VIBRATION", () => { var g = Gamepad.current; if (g != null && E.controller) StickTest.Buzz(E.vibration); });
        Ui.Height(vib.rt, 46);
        _chain.Add(vib.sel);
        PadStatus(964 - 0);
    }

    void PadLayoutPage()
    {
        _hint = "SELECT A BUTTON BOX TO REBIND.  START / OPTIONS TO CANCEL.";
        var a = Col("BUTTON LAYOUT", 50, 760);
        Add(W.Info(a, "Move", () => GameInput.PathName("<Gamepad>/leftStick", PadView), 0.42f), "Fixed: the left stick moves.");
        Add(W.Info(a, "Look", () => GameInput.PathName("<Gamepad>/rightStick", PadView), 0.42f), "Fixed: the right stick looks.");
        var acts = new[] { GameInput.CombatSlots[0], GameInput.CombatSlots[1], GameInput.CombatSlots[2], GameInput.MoveSlots[7], GameInput.MoveSlots[6],
                           GameInput.MoveSlots[4], GameInput.MoveSlots[5], GameInput.CombatSlots[5], GameInput.CombatSlots[6], GameInput.CombatSlots[7],
                           GameInput.CombatSlots[3], GameInput.CombatSlots[4] };
        foreach (var s in acts) KeyRow(a, s, true);
        foreach (var s in GameInput.GearSlots) KeyRow(a, s, true);
        Add(W.Info(a, "Pause Menu", () => GameInput.PathName("<Gamepad>/start", PadView) + "  (FIXED)", 0.42f), null);
        Add(W.Info(a, "Back in Menus", () => GameInput.PathName("<Gamepad>/buttonEast", PadView) + "  (FIXED)", 0.42f), null);

        var dia = Ui.At(Ui.Rect("Diagram", _page), 830, 220, 1040, 734);
        Ui.Fill(Ui.Img(dia, Ui.Panel, null, "Bg").rectTransform);
        Ui.Frame(dia, Ui.LineSoft);
        dia.gameObject.AddComponent<PadDiagram>();
        PadStatus(964);
    }

    static PadKind PadView => GameInput.ShownPad;

    void PadAimPage()
    {
        var a = Col("AIM DOWN SIGHTS (PER ZOOM)", 50, 895);
        AdsRows(a, E.adsPad);
        var b = Ui.Section(_page, "HOW IT WORKS", 975, 220, 895, 340);
        var t = Ui.Label(b, "", 19f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
        Ui.Fill(t.rectTransform, 22, 16, 22, 16);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.text = "Every zoom already slows the view by itself, so a 4x scope turns four times slower on the stick and the target moves "
               + "the same distance on screen as at the hip.\n\nThese values change that on top: below x1.00 for steadier long shots, "
               + "above x1.00 to track moving targets faster.\n\nRed dots, holographic sights and iron sights use the 1x value.";
        PadStatus(964);
    }

    // ---------------------------------------------------------------- GRAPHICS
    static string[] _resNames; static Vector2Int[] _res;
    static readonly string[] FpsNames = { "UNLIMITED", "30", "60", "75", "90", "120", "144", "165", "240" };
    static readonly int[] FpsVals = { 0, 30, 60, 75, 90, 120, 144, 165, 240 };
    static readonly string[] PhoneFpsNames = { "30", "45", "60", "90", "120" };
    static readonly int[] PhoneFps = { 30, 45, 60, 90, 120 };
    // the nearest phone choice (a PC value such as "unlimited" or 144 shows as what a phone really does with it)
    static int PhoneFpsIndex(int fps)
    {
        if (fps <= 0) return 2;
        int best = 0;
        for (int i = 1; i < PhoneFps.Length; i++) if (Mathf.Abs(PhoneFps[i] - fps) < Mathf.Abs(PhoneFps[best] - fps)) best = i;
        return best;
    }

    static void Resolutions()
    {
        var list = new List<Vector2Int>();
        foreach (var r in Screen.resolutions) { var v = new Vector2Int(r.width, r.height); if (!list.Contains(v) && r.width >= 1024) list.Add(v); }
        var cur = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
        if (!list.Contains(cur)) list.Add(cur);
        list.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));
        _res = new Vector2Int[list.Count + 1];
        _resNames = new string[list.Count + 1];
        _res[0] = Vector2Int.zero;
        _resNames[0] = "NATIVE (" + cur.x + " x " + cur.y + ")";
        for (int i = 0; i < list.Count; i++) { _res[i + 1] = list[i]; _resNames[i + 1] = list[i].x + " x " + list[i].y + "  (" + Aspect(list[i].x, list[i].y) + ")"; }
    }

    static string Aspect(int w, int h)
    {
        float a = (float)w / h;
        if (Mathf.Abs(a - 16f / 9f) < 0.02f) return "16:9";
        if (Mathf.Abs(a - 16f / 10f) < 0.02f) return "16:10";
        if (Mathf.Abs(a - 21f / 9f) < 0.08f) return "21:9";
        if (Mathf.Abs(a - 4f / 3f) < 0.02f) return "4:3";
        if (Mathf.Abs(a - 32f / 9f) < 0.08f) return "32:9";
        return a.ToString("0.00") + ":1";
    }

    string[] Refreshes()
    {
        var hz = new List<int>();
        int w = E.resW > 0 ? E.resW : Screen.currentResolution.width, h = E.resH > 0 ? E.resH : Screen.currentResolution.height;
        foreach (var r in Screen.resolutions)
            if (r.width == w && r.height == h) { int v = Mathf.RoundToInt((float)r.refreshRateRatio.value); if (v > 0 && !hz.Contains(v)) hz.Add(v); }
        hz.Sort((a, b) => b.CompareTo(a));
        _hz = hz.ToArray();
        var n = new string[hz.Count + 1];
        n[0] = "HIGHEST";
        for (int i = 0; i < hz.Count; i++) n[i + 1] = hz[i] + " Hz";
        return n;
    }
    int[] _hz = new int[0];

    void Gfx() { E.preset = GraphicsLevels.Match(E); RepaintAll(); }

    void GraphicsPage()
    {
        if (_resNames == null) Resolutions();
        // header strip with the preset name and the recommendation
        var head = Ui.At(Ui.Rect("GfxHead", _page), 50, 220, 1820, 48);
        Ui.Fill(Ui.Img(head, Ui.PanelHead, null, "Bg").rectTransform);
        Ui.Frame(head, Ui.LineSoft);
        var ht = Ui.Label(head, "", 22f, Ui.Semi, Ui.Text); Ui.Fill(ht.rectTransform, 20, 0, 20, 0); ht.characterSpacing = 1.5f;
        var rec = Ui.Label(head, "", 18f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight); Ui.Fill(rec.rectTransform, 20, 0, 20, 0);
        int recommended = GraphicsLevels.Recommended();
        head.gameObject.AddComponent<Ticker>().tick = () =>
        {
            ht.text = "GRAPHICS CONFIGURATION  •  PRESET: " + (E.preset >= GraphicsLevels.Custom ? "CUSTOM" : GraphicsLevels.Names[E.preset]);
            rec.text = (GraphicsLevels.Mobile ? "RECOMMENDED FOR THIS DEVICE: <color=#D0BA80>" : "RECOMMENDED FOR THIS PC: <color=#D0BA80>") + GraphicsLevels.Names[recommended] + "</color>";
        };

        // the nine levels in one bar
        var bar = Ui.Rect("Presets", _page);
        Ui.At(bar, 50, 276, 1820, 52);
        var row = W.RowBase(bar, "Quality Preset", 0.12f, 52);
        Ui.Fill(row.rt);
        var cells = new List<(Image bg, TextMeshProUGUI t, GameObject br)>();
        float cw = (1820f * 0.88f - 10f) / 9f;
        for (int i = 0; i < 9; i++)
        {
            int k = i;
            var c = Ui.At(Ui.Rect("Level", row.right), i * cw, -2, cw - 4, 44);
            var cbg = c.gameObject.AddComponent<Image>();
            var t = Ui.Label(c, GraphicsLevels.Names[i], 17f, Ui.Semi, Ui.Text2, TextAlignmentOptions.Center); Ui.Fill(t.rectTransform);
            t.characterSpacing = 1.2f;
            var brk = Ui.Rect("Br", c); Ui.Fill(brk, 2, 2, 2, 2); W.Brackets(brk, Ui.Gold, 7f, 2f);
            if (i == recommended) { var dot = Ui.Img(c, Ui.GoldDim, Art.Dot, "Rec"); Ui.Pin(dot.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(10, 10)); }
            W.AddClick(c.gameObject, () => { GraphicsLevels.Fill(E, k); Gfx(); row.Paint(); });
            cells.Add((cbg, t, brk.gameObject));
        }
        row.paint = () =>
        {
            for (int i = 0; i < 9; i++)
            {
                bool on = E.preset == i;
                cells[i].bg.color = on ? new Color32(58, 53, 38, 240) : new Color32(17, 21, 25, 200);
                cells[i].t.color = on ? Ui.Gold : Ui.Text2;
                cells[i].br.SetActive(on);
            }
        };
        row.sel.onStep = d => { int p = E.preset >= GraphicsLevels.Custom ? 4 : E.preset; GraphicsLevels.Fill(E, Mathf.Clamp(p + d, 0, 8)); Gfx(); row.Paint(); };
        Add(row, "Sets textures, shadows, lighting, shaders, view distance, detail and effects at once (not the resolution). VERY LOW runs on weak laptops and phones; MAX needs a strong graphics card.");
        row.Paint();

        bool phone = GraphicsLevels.Mobile;
        var a = Col(phone ? "SCREEN & SPEED" : "DISPLAY & RESOLUTION", 50, 600, 336, 560);
        if (!phone)
        {
            Add(W.Choice(a, "Display Mode", () => new[] { "FULLSCREEN", "BORDERLESS WINDOW", "WINDOWED" }, () => E.displayMode, i => E.displayMode = i, 0.42f), "BORDERLESS: switch windows quickly.  FULLSCREEN: can be a little faster.");
            Add(W.Choice(a, "Resolution", () => _resNames, () => ResIndex(), i => { E.resW = _res[i].x; E.resH = _res[i].y; E.refresh = 0; RepaintAll(); }, 0.42f), "The size of the game picture. The quality level never changes it.");
            Add(W.Choice(a, "Refresh Rate", Refreshes, () => Array.IndexOf(_hz, E.refresh) + 1, i => E.refresh = i == 0 ? 0 : _hz[i - 1], 0.42f), null);
            Add(W.Choice(a, "VSync", () => OnOff, () => E.vsync ? 1 : 0, i => E.vsync = i == 1, 0.42f), "Stops screen tearing; adds a little input delay. Overrides the frame rate limit.");
            Add(W.Choice(a, "Frame Rate Limit", () => FpsNames, () => Mathf.Max(0, Array.IndexOf(FpsVals, E.fpsLimit)), i => E.fpsLimit = FpsVals[i], 0.42f), "A cap keeps the card cooler and the frame times even.");
        }
        else
            Add(W.Choice(a, "Frame Rate", () => PhoneFpsNames, () => PhoneFpsIndex(E.fpsLimit), i => E.fpsLimit = PhoneFps[i], 0.42f), "30 saves battery and heat; 60 is smooth; 90 and 120 only on phones with fast screens.");
        Add(W.Slider(a, "Render Scale", () => E.renderScale, v => { E.renderScale = v; RepaintAll(); }, 0.5f, 1f, 0.05f, Ui.Pct, 0.42f),
            phone ? "Draws the 3D world at a lower resolution. 70-80 % looks almost the same on a phone and is much faster. The HUD stays sharp."
                  : "Draws the 3D world at a lower resolution and sharpens it up (FSR). Set by hand only: the quality level never changes it.");
        Add(W.Choice(a, "Anti-Aliasing", () => new[] { "OFF", "FXAA", "SMAA", "MSAA 2X", "MSAA 4X", "MSAA 8X" }, () => E.antiAliasing, i => { E.antiAliasing = i; Gfx(); }, 0.42f),
            phone ? "Smooths jagged edges. On phones MSAA 2X / 4X is the cheapest; FXAA and SMAA cost more here." : "Smooths jagged edges. FXAA is the cheapest, MSAA the sharpest and the slowest.");
        Add(W.Choice(a, "Motion Blur", () => new[] { "OFF", "LOW", "HIGH" }, () => E.motionBlur, i => E.motionBlur = i, 0.42f), "Blur when turning fast. Many players keep it OFF.");

        var b = Col("QUALITY & WORLD", 670, 600, 336, 560);
        Add(W.Choice(b, "Texture Quality", () => new[] { "VERY LOW", "LOW", "MEDIUM", "HIGH" }, () => E.textures, i => { E.textures = i; Gfx(); }, 0.46f), "Sharpness of surfaces (lower = smaller texture sizes). Uses the most video memory.");
        Add(W.Choice(b, "Texture Filtering", () => new[] { "OFF", "2X", "PER TEXTURE", "16X" }, () => E.anisotropic, i => { E.anisotropic = i; Gfx(); }, 0.46f), "Keeps the ground sharp at shallow angles.");
        Add(W.Choice(b, "Shadow Quality", () => new[] { "OFF", "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.shadows, i => { E.shadows = i; Gfx(); }, 0.46f), "Sun shadows: how sharp and how far. OFF is the biggest speed-up.");
        Add(W.Choice(b, "Lighting Quality", () => new[] { "VERY LOW", "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.lighting, i => { E.lighting = i; Gfx(); }, 0.46f), "Lamps and fires: how many light each object, lit per pixel or per vertex (LOW), and whether they cast shadows (HIGH).");
        Add(W.Choice(b, "Shader Quality", () => new[] { "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.shaderQuality, i => { E.shaderQuality = i; Gfx(); }, 0.46f), "Surface detail: far terrain blending, reflections, light patterns, soft shadow filter and the water's refraction.");
        Add(W.Choice(b, "Effects Quality", () => new[] { "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.effects, i => { E.effects = i; Gfx(); }, 0.46f), "Smoke, sparks, fire and particles that collide with the world.");
        Add(W.Choice(b, "View Distance", () => new[] { "VERY NEAR", "NEAR", "MEDIUM", "FAR", "VERY FAR" }, () => E.viewDistance, i => { E.viewDistance = i; Gfx(); }, 0.46f), "How far the world is drawn, and when small objects stop drawing (they come back through a scope).");
        Add(W.Choice(b, "Object Detail", () => new[] { "VERY LOW", "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.lod, i => { E.lod = i; Gfx(); }, 0.46f), "How far away buildings, rocks and trees keep their full shape (LOD).");
        Add(W.Choice(b, "Grass & Foliage", () => new[] { "OFF", "LOW", "MEDIUM", "HIGH", "ULTRA" }, () => E.grass, i => { E.grass = i; Gfx(); }, 0.46f), "Density and draw distance of grass. Lower is faster but hides less.");
        Add(W.Choice(b, "Volumetric Fog", () => OnOff, () => E.volumetricFog ? 1 : 0, i => { E.volumetricFog = i == 1; Gfx(); }, 0.46f), "Ground fog lying in the valleys. Heavy: only for strong graphics cards.");

        // preview and memory
        var pv = Ui.Section(_page, "PREVIEW", 1290, 336, 580, 560);
        var view = Ui.At(Ui.Rect("View", pv), 14, 14, 552, 310);
        PreviewView.Make(view);
        Ui.Frame(view, Ui.LineSoft);
        var mem = Ui.Label(pv, "", 17f, Ui.Medium, Ui.Text2); Ui.At(mem.rectTransform, 16, 334, 548, 26);
        var memBar = Ui.At(Ui.Rect("MemBar", pv), 16, 364, 548, 8);
        Ui.Fill(Ui.Img(memBar, new Color32(14, 17, 20, 255), null, "Bg").rectTransform);
        Ui.Frame(memBar, Ui.LineSoft);
        var memFill = Ui.Img(memBar, Ui.Text2, null, "Fill").rectTransform;
        memFill.anchorMin = Vector2.zero; memFill.anchorMax = new Vector2(0, 1); memFill.offsetMin = new Vector2(1, 1); memFill.offsetMax = new Vector2(0, -1);
        var sys = Ui.Label(pv, "", 16f, Ui.Regular, Ui.Text3, TextAlignmentOptions.TopLeft); Ui.At(sys.rectTransform, 16, 386, 548, 120);
        sys.textWrappingMode = TextWrappingModes.Normal;
        sys.text = "GRAPHICS  " + SystemInfo.graphicsDeviceName.ToUpperInvariant() + "\nPROCESSOR  " + SystemInfo.processorCount + " THREADS\nMEMORY  "
                 + (SystemInfo.systemMemorySize / 1024f).ToString("0.0") + " GB\nThe preview changes after SAVE & APPLY.";
        pv.gameObject.AddComponent<Ticker>().tick = () =>
        {
            int w = E.resW > 0 ? E.resW : Screen.currentResolution.width, h = E.resH > 0 ? E.resH : Screen.currentResolution.height;
            int need = GraphicsLevels.EstimateMemory(E, w, h), have = Mathf.Max(1, SystemInfo.graphicsMemorySize);
            float f = (float)need / have;
            mem.text = "ESTIMATED VIDEO MEMORY:  " + (need / 1024f).ToString("0.0") + " GB / " + (have / 1024f).ToString("0.0") + " GB  (" + Mathf.RoundToInt(f * 100) + "%)";
            memFill.anchorMax = new Vector2(Mathf.Clamp01(f), 1);
            memFill.GetComponent<Image>().color = f > 0.9f ? Ui.Bad : f > 0.75f ? Ui.Warn : Ui.Text2;
        };

        // the on / off switches
        var sw = Ui.At(Ui.Rect("Switches", _page), 50, 904, 1820, 50);
        Ui.Fill(Ui.Img(sw, new Color32(16, 20, 24, 200), null, "Bg").rectTransform);
        Ui.Frame(sw, Ui.LineSoft);
        _chain.Add(W.Check(sw, "Ambient Occlusion", () => E.ambientOcclusion, v => { E.ambientOcclusion = v; Gfx(); }, 16, 8, 250));
        _chain.Add(W.Check(sw, "Soft Shadows", () => E.softShadows, v => { E.softShadows = v; Gfx(); }, 290, 8, 220));
        _chain.Add(W.Check(sw, "Bloom", () => E.bloom, v => { E.bloom = v; Gfx(); }, 530, 8, 150));
        _chain.Add(W.Check(sw, "HDR Colour", () => E.hdr, v => { E.hdr = v; Gfx(); }, 700, 8, 190));
    }

    int ResIndex()
    {
        if (E.resW <= 0) return 0;
        for (int i = 1; i < _res.Length; i++) if (_res[i].x == E.resW && _res[i].y == E.resH) return i;
        return 0;
    }

    // ---------------------------------------------------------------- AUDIO
    void AudioPage()
    {
        var a = Col("VOLUME MIXER", 50, 895);
        Add(W.Slider(a, "Master Volume", () => E.master, v => { E.master = v; Live(); }, 0, 1, 0.01f, Ui.Pct), null);
        Add(W.Slider(a, "Weapons & Effects", () => E.sfx, v => { E.sfx = v; Live(); }, 0, 1, 0.01f, Ui.Pct), "Gunfire, explosions, impacts and grenades.");
        Add(W.Slider(a, "Footsteps & Movement", () => E.footsteps, v => { E.footsteps = v; Live(); }, 0, 1, 0.01f, Ui.Pct), "Your steps and other soldiers' steps.");
        Add(W.Slider(a, "Ambience & World", () => E.ambience, v => { E.ambience = v; Live(); }, 0, 1, 0.01f, Ui.Pct), "Wind, rain, birds, water and the sounds of the map.");
        Add(W.Slider(a, "Interface", () => E.ui, v => { E.ui = v; Live(); UiSound.Move(); }, 0, 1, 0.01f, Ui.Pct), "Menu clicks and HUD sounds.");
        Add(W.Slider(a, "Menu Music", () => E.music, v => { E.music = v; Live(); }, 0, 1, 0.01f, Ui.Pct), "Music in the main menu and the lobby. There is no music during a match.");

        var b = Col("OUTPUT & MUSIC", 975, 895);
        var devs = GameAudio.OutputDevices();
        if (devs == null || devs.Length == 0) devs = new[] { "SYSTEM DEFAULT" };
        Add(W.Choice(b, "Output Device", () => devs.Select(d => d.ToUpperInvariant()).ToArray(), () => Mathf.Clamp(E.outputDevice, 0, devs.Length - 1), i => E.outputDevice = i, 0.4f), "Speakers or headphones the game plays through.");
        Add(W.Choice(b, "Dynamic Range", () => new[] { "FULL (HOME THEATRE)", "NIGHT MODE (COMPRESSED)" }, () => E.nightMode ? 1 : 0, i => { E.nightMode = i == 1; Live(); }, 0.4f),
            "NIGHT MODE makes loud gunfire quieter and quiet steps louder, for headphones at low volume.");
        Add(W.Toggle(b, "Mute in Background", () => E.muteInBackground, v => E.muteInBackground = v, "ON", "OFF", 0.4f), "Silence the game while another window is in front.");
        W.Heading(b, "MENU MUSIC");
        Add(W.Choice(b, "Track", () => Tracks(), () => E.musicTrack + 1, i => { E.musicTrack = i - 1; if (i > 0) MenuMusic.PlayTrack(i - 1); }, 0.4f), "SHUFFLE plays every track in random order; a single track repeats.");
        Add(W.Info(b, "Now Playing", () => MenuMusic.Current >= 0 && MenuMusic.Playing ? MenuMusic.Names[MenuMusic.Current] + (MenuMusic.Artists[MenuMusic.Current].Length > 0 ? "  —  " + MenuMusic.Artists[MenuMusic.Current].ToUpperInvariant() : "") : "—", 0.4f), null);
        var nowRow = _rows[_rows.Count - 1];
        nowRow.rt.gameObject.AddComponent<Ticker>().tick = () => nowRow.Paint();
        nowRow.sel.onStep = d => MenuMusic.Step(d);
        nowRow.help = () => "LEFT / RIGHT: previous or next track.";
        W.Gap(b, 12);
        var test = W.Button(b, "TEST SOUND", () => StickTest.TestSound());
        Ui.Height(test.rt, 46);
        _chain.Add(test.sel);
    }

    static string[] Tracks()
    {
        var o = new string[MenuMusic.Names.Length + 1];
        o[0] = "SHUFFLE ALL";
        for (int i = 0; i < MenuMusic.Names.Length; i++) o[i + 1] = MenuMusic.Names[i] + (MenuMusic.Artists[i].Length > 0 ? " — " + MenuMusic.Artists[i].ToUpperInvariant() : "");
        return o;
    }

    void Live() => SettingsApply.Preview(E);

    // ---------------------------------------------------------------- TOUCH (phones)
    static readonly string[] GyroNames = { "OFF", "WHILE AIMING", "ALWAYS" };

    void TouchPage()
    {
        var a = Col("TOUCH CONTROLS", 50, 880);
        var edit = W.RowBase(a, "Edit Button Layout", 0.5f);
        var ev = Ui.Label(edit.right, "OPEN", 19f, Ui.Semi, Ui.Gold, TextAlignmentOptions.MidlineRight);
        ev.characterSpacing = 2f; Ui.Fill(ev.rectTransform, 0, 0, 8, 0);
        edit.sel.onClick = () => { SettingsApply.Preview(E); TouchLayoutScreen.Target = E; Root.Push<TouchLayoutScreen>(); };
        edit.Paint();
        Add(edit, "Move every button where your thumbs want it, and set its own size and see-through, or hide it.");
        Add(W.Slider(a, "Button Size", () => E.touchScale, v => { E.touchScale = v; Live(); }, 0.6f, 1.5f, 0.05f, Ui.Pct), "Size of all touch buttons at once.");
        Add(W.Slider(a, "Button Opacity", () => E.touchOpacity, v => { E.touchOpacity = v; Live(); }, 0.1f, 1f, 0.05f, Ui.Pct), "How solid the buttons are drawn. Lower shows more of the game behind them.");
        Add(W.Toggle(a, "Floating Stick", () => E.touchFloatingStick, v => E.touchFloatingStick = v), "ON: the move stick appears where your left thumb lands.  OFF: it stays in its place.");
        Add(W.Toggle(a, "Fire Button Turns View", () => E.touchFireLook, v => E.touchFireLook = v), "Drag the right fire button to aim while shooting.");
        Add(W.Choice(a, "Aim", () => HoldToggle, () => E.aimToggle ? 1 : 0, i => E.aimToggle = i == 1), "TOGGLE: tap AIM to aim, tap again to stop (best with one thumb).");
        Add(W.Choice(a, "Crouch", () => HoldToggle, () => E.crouchToggle ? 1 : 0, i => E.crouchToggle = i == 1), null);
        Add(W.Choice(a, "Sprint", () => HoldToggle, () => E.sprintToggle ? 1 : 0, i => E.sprintToggle = i == 1), "Also: push the stick far up past its ring to lock sprint.");

        var b = Col("LOOK & GYRO", 990, 880);
        Add(W.Slider(b, "Look Sensitivity X", () => E.touchSensX, v => E.touchSensX = v, 0.1f, 3f, 0.05f, v => v.ToString("0.00")), "How far a swipe turns you left and right.");
        Add(W.Slider(b, "Look Sensitivity Y", () => E.touchSensY, v => E.touchSensY = v, 0.1f, 3f, 0.05f, v => v.ToString("0.00")), "How far a swipe turns you up and down.");
        Add(W.Toggle(b, "Invert Look Y", () => E.touchInvertY, v => E.touchInvertY = v), null);
        Add(W.Choice(b, "Gyro Aim", () => GyroNames, () => E.gyro, i => E.gyro = i), "Tilt the phone to aim. WHILE AIMING: only when you aim down sights.");
        Add(W.Slider(b, "Gyro Sensitivity", () => E.gyroSens, v => E.gyroSens = v, 0.1f, 3f, 0.05f, v => v.ToString("0.00")), null);
        Add(W.Toggle(b, "Invert Gyro Y", () => E.gyroInvertY, v => E.gyroInvertY = v), null);
        _hint = "Scope sensitivity for each zoom is in CONTROLS > MOUSE & SENSITIVITY (it also sets touch).";
    }

    // ---------------------------------------------------------------- POST-FX
    void PostPage()
    {
        var a = Col("COLOUR & CAMERA EFFECTS", 50, 760);
        Add(W.Toggle(a, "Post-Processing", () => E.postFx, v => { E.postFx = v; E.preset = GraphicsLevels.Match(E); Live(); }), "All screen effects at once (colour grading, bloom, grain). OFF is fastest.");
        Add(W.Slider(a, "Brightness", () => E.brightness, v => { E.brightness = v; Live(); }, -1, 1, 0.05f, Signed), "Raise it if dark rooms are too dark on your screen.");
        Add(W.Slider(a, "Contrast", () => E.contrast, v => { E.contrast = v; Live(); }, -1, 1, 0.05f, Signed), null);
        Add(W.Slider(a, "Saturation", () => E.saturation, v => { E.saturation = v; Live(); }, -1, 1, 0.05f, Signed), "Colour strength. Lower = greyer, more washed-out look.");
        Add(W.Toggle(a, "Film Grain", () => E.filmGrain, v => { E.filmGrain = v; Live(); }), null);
        Add(W.Slider(a, "Grain Amount", () => E.grain, v => { E.grain = v; Live(); }, 0, 1, 0.05f, Ui.Pct), null);
        Add(W.Toggle(a, "Vignette", () => E.vignette, v => { E.vignette = v; Live(); }), "Darker screen corners, like a camera lens.");
        Add(W.Toggle(a, "Chromatic Aberration", () => E.chromatic, v => { E.chromatic = v; Live(); }), "Colour fringes at the screen edges, like a cheap lens.");
        Add(W.Toggle(a, "Bloom", () => E.bloom, v => { E.bloom = v; E.preset = GraphicsLevels.Match(E); Live(); }), "Glow around lamps, the sun and muzzle flashes.");

        var pv = Ui.Section(_page, "LIVE PREVIEW", 830, 220, 1040, 734);
        var view = Ui.At(Ui.Rect("View", pv), 14, 14, 1012, 569);
        PreviewView.Make(view);
        Ui.Frame(view, Ui.LineSoft);
        var cap = Ui.Label(pv, "", 17f, Ui.Medium, Ui.Text3); Ui.At(cap.rectTransform, 16, 594, 1010, 26);
        pv.gameObject.AddComponent<Ticker>().tick = () =>
            cap.text = "VIGNETTE: " + (E.vignette ? "ON" : "OFF") + "     FILM GRAIN: " + (E.filmGrain ? Mathf.RoundToInt(E.grain * 100) + "%" : "OFF")
                     + "     BLOOM: " + (E.bloom ? "ON" : "OFF") + "     BRIGHTNESS: " + Signed(E.brightness);
    }

    static string Signed(float v) { int i = Mathf.RoundToInt(v * 100f); return "[ " + (i > 0 ? "+" : "") + i + " ]"; }

    // ================================================================ chain, reset, apply, back
    void Chain()
    {
        // keys / controller: one vertical list through every column, then the bottom buttons; LB / RB change tabs
        var all = new List<Selectable>(_chain);
        for (int i = 0; i < all.Count; i++)
        {
            var n = new Navigation { mode = Navigation.Mode.Explicit };
            n.selectOnUp = i > 0 ? all[i - 1] : null;
            n.selectOnDown = i < all.Count - 1 ? all[i + 1] : _apply.sel;
            all[i].navigation = n;
        }
        var bottom = new Selectable[] { _reset.sel, _cancel.sel, _apply.sel };
        for (int i = 0; i < bottom.Length; i++)
        {
            var n = new Navigation { mode = Navigation.Mode.Explicit };
            n.selectOnLeft = i > 0 ? bottom[i - 1] : null;
            n.selectOnRight = i < bottom.Length - 1 ? bottom[i + 1] : null;
            n.selectOnUp = all.Count > 0 ? all[all.Count - 1] : null;
            bottom[i].navigation = n;
        }
    }

    protected override Selectable First => _chain.Count > 0 ? _chain[0] : _apply?.sel;

    void RepaintAll() { foreach (var r in _rows) r.Paint(); }

    void ResetTab()
    {
        var d = new SettingsData();
        int t = PageOf(_tabs.Current), s = _sub != null ? _sub.Current : 0;
        string what = TabNames[_tabs.Current];
        Dialog.Ask("RESET " + what, "Put every option on this page back to its default value?", "RESET", () =>
        {
            switch (t)
            {
                case 0:
                    E.fov = d.fov; E.weaponBob = d.weaponBob; E.aimToggle = d.aimToggle; E.crouchToggle = d.crouchToggle; E.sprintToggle = d.sprintToggle;
                    E.autoReload = d.autoReload; E.reduceMotion = d.reduceMotion; E.notice = d.notice; E.hudScale = d.hudScale; E.crosshairColor = d.crosshairColor;
                    E.crosshairOpacity = d.crosshairOpacity; E.damageNumbers = d.damageNumbers; E.killFeed = d.killFeed; E.friendNames = d.friendNames; E.showFps = d.showFps; E.fpsColor = d.fpsColor;
                    break;
                case 7:
                    E.crosshairColor = d.crosshairColor; E.crosshairOpacity = d.crosshairOpacity; E.crossOutline = d.crossOutline; E.crossDot = d.crossDot;
                    E.crossDynamic = d.crossDynamic; E.crossGap = d.crossGap; E.crossLength = d.crossLength; E.crossThickness = d.crossThickness;
                    E.hitColorOn = d.hitColorOn; E.hitColor = d.hitColor; E.hitMarker = d.hitMarker; E.sniperCross = d.sniperCross;
                    E.shotgunCircle = d.shotgunCircle; E.throwLineColor = d.throwLineColor;
                    break;
                case 1:
                    if (s == 2) { E.mouseSensX = d.mouseSensX; E.mouseSensY = d.mouseSensY; E.mouseMul = d.mouseMul; E.mouseAccel = d.mouseAccel; E.mouseAccelMul = d.mouseAccelMul; E.mouseInvertY = d.mouseInvertY; E.adsMouse = d.adsMouse; }
                    else { GameInput.ResetBindings(false); E.aimToggle = d.aimToggle; E.crouchToggle = d.crouchToggle; E.sprintToggle = d.sprintToggle; }
                    break;
                case 2:
                    if (s == 1) GameInput.ResetBindings(true);
                    else if (s == 2) E.adsPad = d.adsPad;
                    else { E.controller = d.controller; E.padGlyphs = d.padGlyphs; E.vibration = d.vibration; E.padSensX = d.padSensX; E.padSensY = d.padSensY; E.padAccel = d.padAccel; E.padCurve = d.padCurve; E.padInvertY = d.padInvertY; E.deadLeft = d.deadLeft; E.deadRight = d.deadRight; }
                    break;
                case 3:
                    GraphicsLevels.Fill(E, GraphicsLevels.Recommended());
                    E.displayMode = d.displayMode; E.resW = d.resW; E.resH = d.resH; E.refresh = d.refresh; E.vsync = d.vsync; E.fpsLimit = d.fpsLimit; E.motionBlur = d.motionBlur;
                    E.renderScale = d.renderScale; GraphicsLevels.FirstStart(E);
                    break;
                case 6:
                    E.touchLayout = d.touchLayout; E.touchScale = d.touchScale; E.touchOpacity = d.touchOpacity; E.touchFloatingStick = d.touchFloatingStick;
                    E.touchFireLook = d.touchFireLook; E.touchSensX = d.touchSensX; E.touchSensY = d.touchSensY; E.touchInvertY = d.touchInvertY;
                    E.gyro = d.gyro; E.gyroSens = d.gyroSens; E.gyroInvertY = d.gyroInvertY; Live();
                    break;
                case 4:
                    E.master = d.master; E.sfx = d.sfx; E.footsteps = d.footsteps; E.ambience = d.ambience; E.ui = d.ui; E.music = d.music; E.musicTrack = d.musicTrack;
                    E.nightMode = d.nightMode; E.muteInBackground = d.muteInBackground; E.outputDevice = d.outputDevice; Live();
                    break;
                case 5:
                    E.postFx = d.postFx; E.brightness = d.brightness; E.contrast = d.contrast; E.saturation = d.saturation; E.filmGrain = d.filmGrain; E.grain = d.grain;
                    E.vignette = d.vignette; E.chromatic = d.chromatic; E.bloom = true; E.preset = GraphicsLevels.Match(E); Live();
                    break;
            }
            BuildPage();
        });
    }

    void Apply()
    {
        bool display = E.displayMode != GameSettings.Data.displayMode || E.resW != GameSettings.Data.resW || E.resH != GameSettings.Data.resH || E.refresh != GameSettings.Data.refresh;
        var before = GameSettings.Data.Copy();
        GameSettings.Set(E);
        E = GameSettings.Data.Copy();
        _savedJson = Json(GameSettings.Data);
        _bindSnap = GameInput.BindingsJson;
        _flash = 2.5f;
        RepaintAll();
        if (display && !Application.isEditor)
        {
            _revertTo = before; _revertAt = Time.unscaledTime + 15f;
            Dialog.Ask("KEEP THESE DISPLAY SETTINGS?", "", "KEEP", () => _revertAt = -1f, "REVERT", RevertDisplay);
        }
    }

    void RevertDisplay()
    {
        _revertAt = -1f;
        if (_revertTo == null) return;
        E.displayMode = _revertTo.displayMode; E.resW = _revertTo.resW; E.resH = _revertTo.resH; E.refresh = _revertTo.refresh;
        GameSettings.Set(E);
        E = GameSettings.Data.Copy();
        _savedJson = Json(GameSettings.Data);
        if (Dialog.IsOpen) Dialog.Close();
        BuildPage();
    }

    float _flash;

    public override void Back()
    {
        if (_waiting) return;
        if (!Dirty) { Leave(); return; }
        Dialog.Ask("UNSAVED CHANGES", "You changed some settings. Apply them before leaving?", "SAVE & APPLY", () => { Apply(); Leave(); }, "DISCARD", Discard, null, true);
    }

    void Discard()
    {
        GameInput.RestoreBindings(_bindSnap);
        GameSettings.Apply();                 // puts back the sound and colour previews
        Leave();
    }

    void Leave()
    {
        GameInput.CancelRebind();
        if (!PauseMenu.IsOpen) GameInput.MenuOpen = false;
        Root.Pop();
    }

    public override void Close()
    {
        GameInput.CancelRebind();
        base.Close();
    }

    // however the screen goes away (BACK, a match starting, a test), the game must not stay "in a menu"
    void OnDestroy()
    {
        if (!PauseMenu.IsOpen) GameInput.MenuOpen = false;
    }

    protected override void Update()
    {
        base.Update();
        if (_tabs == null) return;
        // tabs: LB / RB on a controller, Q / E on the keyboard
        if (!Busy && !Popup.IsOpen && !Dialog.IsOpen)
        {
            var gp = Gamepad.current; var kb = Keyboard.current;
            if ((gp != null && gp.leftShoulder.wasPressedThisFrame) || (kb != null && kb.qKey.wasPressedThisFrame)) _tabs.Step(-1);
            else if ((gp != null && gp.rightShoulder.wasPressedThisFrame) || (kb != null && kb.eKey.wasPressedThisFrame)) _tabs.Step(1);
            else if (_sub != null && gp != null && gp.leftTrigger.wasPressedThisFrame) _sub.Step(-1);
            else if (_sub != null && gp != null && gp.rightTrigger.wasPressedThisFrame) _sub.Step(1);
            else if (gp != null && gp.buttonWest.wasPressedThisFrame && _apply.Enabled) { UiSound.Click(); Apply(); }
            else if (gp != null && gp.buttonNorth.wasPressedThisFrame) { UiSound.Click(); ResetTab(); }
        }
        bool dirty = Dirty;
        _apply.Enabled = dirty;
        _flash -= Time.unscaledDeltaTime;
        _status.text = _flash > 0f ? "<color=#80C474>SETTINGS SAVED.</color>" : dirty ? "UNSAVED CHANGES" : "";
        bool rebindStrip = _hint != null;
        _infoBg.color = rebindStrip ? new Color32(92, 84, 58, 235) : new Color32(16, 20, 24, 200);
        _info.color = rebindStrip ? Ui.Text : Ui.Text2;
        if (string.IsNullOrEmpty(_info.text) && _hint != null) _info.text = _hint;
        if (_revertAt > 0f)
        {
            float left = _revertAt - Time.unscaledTime;
            Dialog.SetBody("The screen changed. Going back to the old display settings in " + Mathf.CeilToInt(Mathf.Max(0, left)) + " seconds unless you keep them.");
            if (left <= 0f) RevertDisplay();
        }
    }
}

// Calls a function every frame (live numbers on a page).
public class Ticker : MonoBehaviour
{
    public Action tick;
#if UNITY_EDITOR
    string _sample;
    void Update()
    {
        if (tick == null) return;
        if (_sample == null) { var p = transform; _sample = "Ticker " + (p.parent != null ? p.parent.name + "/" : "") + name; }
        UnityEngine.Profiling.Profiler.BeginSample(_sample);
        tick();
        UnityEngine.Profiling.Profiler.EndSample();
    }
#else
    void Update() => tick?.Invoke();
#endif
}

// Shows a controller button icon only while a controller is in use (keyboard text otherwise).
public class PadOnly : MonoBehaviour
{
    string _pad, _key; bool _was; bool _built;
    public void Set(string pad, string key) { _pad = pad; _key = key; _built = false; }
    void Update()
    {
        if (_built && _was == GameInput.UsingPad) return;
        _built = true; _was = GameInput.UsingPad;
        foreach (Transform c in transform) Destroy(c.gameObject);
        Glyphs.Make((RectTransform)transform, _was ? _pad : _key, 30f, 0f);
    }
}
