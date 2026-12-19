using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Laying things out on a menu picture: the picture covers the screen (cut at the sides or top on other screen shapes)
// and everything placed with Pic.Area sits on the same spot of the picture whatever the screen size.
// Covers the screen when it is about 16:9 (cuts a little), but fits the whole picture inside on screens much wider or
// taller (20:9 phones): otherwise the buttons painted near the picture's edge are cut off the screen.
public class PicFit : MonoBehaviour
{
    AspectRatioFitter _fit;
    void Awake() => _fit = GetComponent<AspectRatioFitter>();
    void Update()
    {
        var p = transform.parent as RectTransform;
        if (_fit == null || p == null || p.rect.height < 1f) return;
        float screen = p.rect.width / p.rect.height, pic = Pic.Src.x / Pic.Src.y;
        float cut = screen > pic ? 1f - pic / screen : 1f - screen / pic;        // share of the picture an envelope would hide
        var mode = cut > 0.06f ? AspectRatioFitter.AspectMode.FitInParent : AspectRatioFitter.AspectMode.EnvelopeParent;
        if (_fit.aspectMode != mode) _fit.aspectMode = mode;
    }
}

public static class Pic
{
    public static readonly Vector2 Src = new Vector2(1344f, 756f);     // the pictures in Resources/MenuArt

    public static RectTransform Make(RectTransform parent, string resource)
    {
        var tex = Resources.Load<Texture2D>(resource);
        // behind: the same picture covering the whole screen, darker (fills the sides on very wide phones)
        var back = Ui.Rect("PictureBack", parent);
        var bi = back.gameObject.AddComponent<RawImage>();
        bi.texture = tex; bi.raycastTarget = false;
        bi.color = tex != null ? new Color(0.42f, 0.42f, 0.42f, 1f) : new Color(0.05f, 0.06f, 0.07f, 1f);
        var bf = back.gameObject.AddComponent<AspectRatioFitter>();
        bf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        bf.aspectRatio = Src.x / Src.y;

        var holder = Ui.Rect("Picture", parent);
        var ri = holder.gameObject.AddComponent<RawImage>();
        ri.texture = tex;
        ri.raycastTarget = false;
        if (ri.texture == null) { ri.color = new Color(0.05f, 0.06f, 0.07f, 1f); Debug.LogWarning("[Menu] picture missing: " + resource); }
        var fit = holder.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = Src.x / Src.y;
        holder.gameObject.AddComponent<PicFit>();
        return holder;
    }

    /// <summary>A box on the picture, in the picture's own pixels (1344 x 756, x right, y down).</summary>
    public static RectTransform Area(RectTransform pic, float x0, float y0, float x1, float y1, string name = "Area")
    {
        var rt = Ui.Rect(name, pic);
        rt.anchorMin = new Vector2(x0 / Src.x, 1f - y1 / Src.y);
        rt.anchorMax = new Vector2(x1 / Src.x, 1f - y0 / Src.y);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    /// <summary>Darkens a spot of the picture with soft edges: hides text painted into it.</summary>
    public static Image Plate(RectTransform pic, float x0, float y0, float x1, float y1, float alpha, Color? tint = null)
    {
        var a = Area(pic, x0, y0, x1, y1, "Plate");
        var c = tint ?? new Color(0.055f, 0.055f, 0.05f, 1f);
        c.a = alpha;
        var im = Ui.Img(a, c, Art.SoftBox, "Soft");
        Ui.Fill(im.rectTransform, -22, -14, -22, -14);       // the soft edge grows outwards, the middle stays solid
        return im;
    }

    public static TextMeshProUGUI Text(RectTransform pic, float x0, float y0, float x1, float y1, string text, float size,
                                       TMP_FontAsset font, Color c, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var a = Area(pic, x0, y0, x1, y1, "Text");
        var t = Ui.Label(a, text, size, font, c, align);
        Ui.Fill(t.rectTransform);
        return t;
    }
}

// The first screen: the user's key art, real loading (settings, controls, online sign-in, the main menu scene loading in
// the background) and "PRESS ANY KEY TO CONTINUE". The painted logo stays; painted lines that are not true for this game
// (a studio name, a build number, a loading bar) are covered and real ones are written in their place.
public class BootScreen : MenuScreen
{
    public override bool CanBack => false;
    const float OnlineWait = 12f, MinShow = 2.2f;

    AsyncOperation _load;
    bool _needLoad;
    int _builtFrame;
    float _start, _shown;
    Image _fill;
    TextMeshProUGUI _step, _log, _press;
    bool _ready, _continued;
    int _online;                  // 0 signing in, 1 signed in, -1 offline

    protected override void Build()
    {
        Ui.Fill(Ui.Img(Full, Color.black, null, "Black").rectTransform);
        // the key art with its painted words taken out (Tools > NoMansLand > UI > Clean Menu Pictures); the logo stays
        bool clean = Resources.Load<Texture2D>("MenuArt/BootBackgroundClean") != null;
        var pic = Pic.Make(Full, clean ? "MenuArt/BootBackgroundClean" : "MenuArt/BootBackground");
        if (!clean)
        {
            Pic.Plate(pic, 535, 372, 812, 396, 0.88f);
            Pic.Plate(pic, 430, 518, 915, 578, 0.92f);
            Pic.Plate(pic, 440, 642, 905, 724, 0.96f);
            Pic.Plate(pic, 30, 698, 345, 724, 0.94f);
            Pic.Plate(pic, 1085, 698, 1315, 724, 0.94f);
        }

        var cream = new Color32(232, 224, 200, 255);
        Ui.Shadow(Pic.Text(pic, 420, 518, 925, 548, "TACTICAL TEAM SHOOTER  •  SIX SECTORS  •  BOTS", 30f, Ui.Semi, cream)).characterSpacing = 2f;
        Ui.Shadow(Pic.Text(pic, 420, 548, 925, 578, "TEAM DEATHMATCH  •  DEATHMATCH  •  CAPTURE  •  WARFARE", 26f, Ui.Medium, new Color32(200, 194, 176, 255))).characterSpacing = 2f;

        _step = Ui.Shadow(Pic.Text(pic, 440, 644, 905, 666, "", 22f, Ui.Medium, Ui.Text));
        _step.characterSpacing = 2f;
        var track = Pic.Area(pic, 457, 670, 886, 679, "Bar");
        Ui.Fill(Ui.Img(track, new Color(0f, 0f, 0f, 0.65f), null, "Bg").rectTransform);
        Ui.Frame(track, new Color32(150, 150, 140, 200));
        _fill = Ui.Img(track, new Color32(214, 206, 180, 255), null, "Fill");
        _fill.rectTransform.anchorMin = Vector2.zero; _fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        _fill.rectTransform.offsetMin = new Vector2(2, 2); _fill.rectTransform.offsetMax = new Vector2(0, -2);
        _log = Pic.Text(pic, 560, 684, 905, 724, "", 15f, Ui.Medium, Ui.Text2, TextAlignmentOptions.TopLeft);
        _log.textWrappingMode = TextWrappingModes.Normal; _log.overflowMode = TextOverflowModes.Overflow;
        _log.lineSpacing = -8f;

        Ui.Shadow(_log);
        var build = Ui.Shadow(Pic.Text(pic, 40, 700, 345, 722, "BUILD v" + Ui.Version + "  |  EARLY ACCESS", 21f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineLeft));
        build.characterSpacing = 2f;
        _press = Ui.Shadow(Pic.Text(pic, 1000, 700, 1302, 722, "", 21f, Ui.Semi, Ui.Text, TextAlignmentOptions.MidlineRight));
        _press.characterSpacing = 2f;

        _start = Time.unscaledTime;
        // the main menu loads while this screen shows; it opens when the player presses a key
        // (started on a later frame: an async load asked for while the first scene is still coming in is switched to at once)
        _needLoad = SceneManager.GetActiveScene().name != MenuFlow.MenuScene;
        _builtFrame = Time.frameCount;
    }

    protected override void Update()
    {
        base.Update();
        float t = Time.unscaledTime - _start;

        bool eosThere = EpicTransport.EOSManager.instance != null;
        if (_online == 0)
        {
            if (Lobby.Online) _online = 1;
            else if (t > OnlineWait || (!eosThere && t > 1f)) _online = -1;
        }
        if (_needLoad && Time.frameCount > _builtFrame + 1)
        {
            _needLoad = false;
            _load = SceneManager.LoadSceneAsync(MenuFlow.MenuScene);
            if (_load != null) _load.allowSceneActivation = _continued;
        }
        float scene = _needLoad ? 0f : _load == null ? 1f : Mathf.Clamp01(_load.progress / 0.9f);
        float online = _online != 0 ? 1f : Mathf.Clamp01(t / OnlineWait);
        float p = Mathf.Clamp01(0.15f + 0.35f * online + 0.5f * scene);
        p = Mathf.Min(p, t / MinShow);                 // never a flash: the bar takes at least a moment
        _fill.rectTransform.anchorMax = new Vector2(Mathf.Lerp(_fill.rectTransform.anchorMax.x, p, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)), 1f);

        _ready = p >= 0.999f && _online != 0 && scene >= 1f;
        _step.text = _ready ? "READY" : (_online == 0 ? "SIGNING IN TO ONLINE SERVICES" : "LOADING MAIN MENU") + "...  " + Mathf.RoundToInt(p * 100f) + "%";

        var sb = new StringBuilder();
        sb.Append(Ok(true)).Append("SETTINGS AND CONTROLS LOADED\n");
        sb.Append(_online == 0 ? Wait() + "SIGNING IN TO EPIC ONLINE SERVICES" : _online > 0 ? Ok(true) + "ONLINE SERVICES: SIGNED IN" : Ok(false) + "OFFLINE: LOCAL NETWORK (LAN) ONLY").Append('\n');
        sb.Append(scene >= 1f ? Ok(true) + "MAIN MENU LOADED" : Wait() + "LOADING MAIN MENU");
        _log.text = sb.ToString();

        if (_ready)
        {
            _shown += Time.unscaledDeltaTime;
            _press.text = GameInput.UsingPad ? "PRESS ANY BUTTON TO CONTINUE" : "PRESS ANY KEY TO CONTINUE";
            _press.alpha = 0.55f + 0.45f * Mathf.Cos(_shown * 3.2f);
            if (!_continued && _shown > 0.25f && AnyPress()) Continue();
        }
        else _press.text = "";
    }

    static string Ok(bool ok) => ok ? "<color=#8DC77B>[OK]</color>  " : "<color=#D9A55A>[--]</color>  ";
    static string Wait() => "<color=#9AA3AA>[..]</color>  ";

    static bool AnyPress()
    {
        var k = Keyboard.current; var m = Mouse.current; var g = Gamepad.current;
        if (k != null && k.anyKey.wasPressedThisFrame) return true;
        if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) return true;
        if (g != null && (g.buttonSouth.wasPressedThisFrame || g.buttonEast.wasPressedThisFrame || g.buttonNorth.wasPressedThisFrame ||
                          g.buttonWest.wasPressedThisFrame || g.startButton.wasPressedThisFrame)) return true;
        return Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame;
    }

    /// <summary>Past "press any key": the notice (until it is turned off), then the main menu.</summary>
    public void Continue()
    {
        if (_continued) return;
        _continued = true;
        Debug.Log("[Menu] boot: continue");
        UiSound.Click();
        if (GameSettings.Data.notice) { var n = Root.Push<NoticeScreen>(); n.onAccept = Open; }
        else Open();
    }

    void Open()
    {
        if (_load != null) _load.allowSceneActivation = true;    // MenuFlow shows the main menu when the scene is in
        else if (_needLoad) { _needLoad = false; SceneManager.LoadScene(MenuFlow.MenuScene); }
        else MenuFlow.ShowMain();
    }
}
