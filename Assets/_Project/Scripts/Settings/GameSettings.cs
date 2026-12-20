using System;
using System.IO;
using UnityEngine;

// Every player setting (Settings screen), saved as settings.json in the player's data folder and applied at start.
// GameSettings.Data is the live copy; the Settings screen edits a working copy and calls Apply + Save on "Apply".
[Serializable]
public class SettingsData
{
    public int version = 3;                  // 2: graphics levels no longer set the render scale; 3: FPS meter on

    // ---------- game
    public float fov = 60f;                  // vertical field of view at the hip, degrees
    public float weaponBob = 1f;             // 0..1 how much the gun bobs while walking
    public bool aimToggle, crouchToggle, sprintToggle;
    public bool autoReload = true;           // pulling the trigger on an empty magazine reloads
    public bool sprintCancelsReload;         // reserved for later: kept false
    public float hudScale = 1f;              // 0.8 .. 1.2
    public bool showFps = true;
    public int fpsColor;                     // FpsMeter.Colors: 0 white, 1 gold, 2 green, 3 cyan, 4 red, 5 yellow
    public bool damageNumbers = true;
    public bool killFeed = true;
    public bool friendNames = true;
    public float crosshairOpacity = 1f;
    public int crosshairColor;               // 0 green, 1 white, 2 yellow, 3 cyan, 4 red
    public bool crossDot = true;             // centre dot
    public bool crossDynamic = true;         // arms open with the spread (off: fixed gap)
    public float crossGap = 4f, crossLength = 6f, crossThickness = 2f;   // pixels at 1080p
    public bool crossOutline = true;
    public bool hitColorOn = true;           // crosshair changes colour on a hit
    public int hitColor = 4;                 // same colour list, red
    public bool hitMarker = true;            // an X flashes on a hit
    public bool sniperCross = true;          // crosshair at the hip with sniper rifles
    public bool shotgunCircle;               // shotguns: circle + centre dot instead of the cross
    public int throwLineColor = 4;           // grenade arc colour, same list
    public bool reduceMotion;                // menus: no slides or fades
    public bool notice = true;               // show the notice screen at start

    // ---------- mouse
    public float mouseSensX = 1f, mouseSensY = 1f, mouseMul = 1f;
    public float mouseAccel, mouseAccelMul = 2f;
    public bool mouseInvertY;
    // aim-down-sights look speed per zoom (1x red dot / iron, 2x, 3x, 4x, 6x, 8x); 1 = natural for that zoom
    public float[] adsMouse = { 1f, 1f, 1f, 1f, 1f, 1f };

    // ---------- controller
    public bool controller = true;
    public int padGlyphs;                    // 0 automatic, 1 Xbox, 2 PlayStation
    public float padSensX = 1f, padSensY = 0.8f;
    public float padAccel = 0.5f;
    public int padCurve = 1;                 // 0 linear, 1 exponential, 2 dynamic, 3 classic
    public bool padInvertY;
    public float deadLeft = 0.12f, deadRight = 0.10f;
    public float vibration = 0.6f;
    public float[] adsPad = { 1f, 1f, 1f, 1f, 1f, 1f };

    // touch (phones)
    public string touchLayout = "";          // TouchInput.Layout as JSON: each button's place, size, see-through, hidden
    public float touchOpacity = 0.6f;        // all touch buttons
    public float touchScale = 1f;            // all touch buttons, 0.6 .. 1.5
    public float touchSensX = 1f, touchSensY = 0.85f;
    public bool touchInvertY;
    public bool touchFloatingStick = true;   // the stick appears where the left thumb lands
    public bool touchFireLook = true;        // dragging the right fire button also turns the view
    public int gyro;                         // 0 off, 1 while aiming, 2 always
    public float gyroSens = 1f;
    public bool gyroInvertY;

    // ---------- audio
    public float master = 0.9f, sfx = 1f, footsteps = 1f, ambience = 1f, ui = 0.8f;
    public float music = 0.5f;               // menu and lobby music
    public int musicTrack = -1;              // -1 shuffle, else one track on repeat
    public bool nightMode;
    public bool muteInBackground = true;
    public int outputDevice;

    // ---------- display + graphics
    public int displayMode = 1;              // 0 fullscreen, 1 borderless window, 2 windowed
    public int resW, resH;                   // 0 = desktop size
    public int refresh;                      // Hz, 0 = highest
    public bool vsync;
    public int fpsLimit;                     // 0 unlimited, else frames per second
    public int preset = 4;                   // 0 Very Low .. 8 Max, 9 = Custom
    public int textures = 3;                 // 0 very low .. 3 high
    public int shadows = 3;                  // 0 off, 1 low, 2 medium, 3 high, 4 ultra
    public int antiAliasing = 2;             // 0 off, 1 FXAA, 2 SMAA, 3 MSAA 2x, 4 MSAA 4x, 5 MSAA 8x
    public float renderScale = 1f;           // 0.5 .. 1
    public int lod = 2;                      // 0 .. 4 object detail at distance
    public int grass = 2;                    // 0 off .. 4 dense
    public int effects = 2;                  // 0 low .. 3 ultra (particles, sparks, smoke)
    public int lighting = 2;                 // 0 very low .. 4 ultra (lamp lights: how many, per pixel or per vertex, their shadows)
    public int viewDistance = 3;             // 0 very near .. 4 very far (how far the world and small objects are drawn)
    public int shaderQuality = 2;            // 0 low .. 3 ultra (terrain blending, reflections, light cookies, soft shadow filter, water)
    public bool volumetricFog;               // ground fog in valleys (heavy)
    public bool ambientOcclusion = true;
    public bool softShadows = true;
    public bool bloom = true;
    public bool hdr = true;
    public int motionBlur;                   // 0 off, 1 low, 2 high
    public int anisotropic = 2;              // 0 off, 1 2x .. 2 per texture, 3 forced 16x

    // ---------- post-processing (colour)
    public bool postFx = true;
    public float brightness, contrast, saturation;   // -1..1 (0 = as the map is made)
    public bool filmGrain, vignette = true, chromatic;
    public float grain = 0.15f;

    // ---------- controls (saved InputSystem overrides)
    public string bindings = "";

    public SettingsData Copy() => JsonUtility.FromJson<SettingsData>(JsonUtility.ToJson(this));
}

public static class GameSettings
{
    static SettingsData _data;
    public static event Action Applied;

    public static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

    public static SettingsData Data
    {
        get
        {
            if (_data == null) Load();
            return _data;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _data = null; Applied = null; }

    public static void Load()
    {
        _data = null;
        try
        {
            if (File.Exists(FilePath)) _data = JsonUtility.FromJson<SettingsData>(File.ReadAllText(FilePath));
        }
        catch (Exception e) { Debug.LogWarning("[Settings] could not read " + FilePath + ": " + e.Message); }
        if (_data == null)
        {
            _data = new SettingsData();
            _data.preset = GraphicsLevels.Recommended();
            GraphicsLevels.Fill(_data, _data.preset);
            GraphicsLevels.FirstStart(_data);
            // touch: one tap aims, one tap crouches, one tap sprints (holding a finger on a button blocks that thumb)
            if (TouchInput.On) { _data.aimToggle = true; _data.crouchToggle = true; _data.sprintToggle = true; }
        }
        Fix(_data);
    }

    static void Fix(SettingsData d)
    {
        if (d.adsMouse == null || d.adsMouse.Length != 6) d.adsMouse = new[] { 1f, 1f, 1f, 1f, 1f, 1f };
        if (d.adsPad == null || d.adsPad.Length != 6) d.adsPad = new[] { 1f, 1f, 1f, 1f, 1f, 1f };
        d.fov = Mathf.Clamp(d.fov, 50f, 90f);
        d.mouseSensX = Mathf.Clamp(d.mouseSensX, 0.05f, 5f); d.mouseSensY = Mathf.Clamp(d.mouseSensY, 0.05f, 5f);
        d.mouseMul = Mathf.Clamp(d.mouseMul, 0.1f, 3f);
        if (d.version < 2) { d.renderScale = 1f; d.version = 2; }      // old levels lowered it; now it is only set by hand
        if (d.version < 3) { d.showFps = true; d.version = 3; }        // the FPS meter is shown unless turned off
        d.renderScale = Mathf.Clamp(d.renderScale, 0.5f, 1f);
        d.lighting = Mathf.Clamp(d.lighting, 0, 4); d.viewDistance = Mathf.Clamp(d.viewDistance, 0, 4); d.shaderQuality = Mathf.Clamp(d.shaderQuality, 0, 3);
        d.preset = Mathf.Clamp(d.preset, 0, GraphicsLevels.Names.Length);
        d.hudScale = Mathf.Clamp(d.hudScale, 0.8f, 1.2f);
    }

    public static void Save()
    {
        try { File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true)); }
        catch (Exception e) { Debug.LogWarning("[Settings] could not save: " + e.Message); }
    }

    /// <summary>Make d the live settings, apply everything and save.</summary>
    public static void Set(SettingsData d)
    {
        string keepBindings = Data.bindings;
        _data = d.Copy();
        _data.bindings = keepBindings;          // bindings are saved by GameInput the moment they change
        Fix(_data);
        Apply();
        Save();
    }

    /// <summary>Puts every setting into effect (safe to call any time, also from a match).</summary>
    public static void Apply()
    {
        SettingsApply.All(Data);
        Applied?.Invoke();
    }

    /// <summary>Index into the six scope zoom steps: 1x, 2x, 3x, 4x, 6x, 8x.</summary>
    public static int ZoomStep(float magnification)
    {
        float[] z = { 1f, 2f, 3f, 4f, 6f, 8f };
        int best = 0;
        for (int i = 1; i < z.Length; i++) if (Mathf.Abs(Mathf.Log(magnification / z[i])) < Mathf.Abs(Mathf.Log(magnification / z[best]))) best = i;
        return best;
    }

    /// <summary>The player's aim-down-sights look speed for this zoom (mouse or controller list).</summary>
    public static float AdsLook(float magnification) =>
        (GameInput.UsingPad ? Data.adsPad : Data.adsMouse)[ZoomStep(Mathf.Max(1f, magnification))];
}
