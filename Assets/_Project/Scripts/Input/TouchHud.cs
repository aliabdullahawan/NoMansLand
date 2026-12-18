using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Draws the touch controls (TouchInput) in screen pixels: the move stick and the round buttons, each at its own
// place, size and see-through from the player's layout (Settings > Touch > Edit Layout). Up only in a match while
// the soldier is alive and no menu is open; the layout screen shows it as a preview (Preview).
public class TouchHud : MonoBehaviour
{
    static TouchHud _i;
    Canvas _canvas;
    RectTransform _root;
    struct Part { public RectTransform rt; public Image fill, ring; public TextMeshProUGUI label; }
    Part[] _parts;
    RectTransform _knob, _sprintMark;
    Image _knobImg; TextMeshProUGUI _sprintText;

    /// <summary>Up in a match: fingers drive the soldier.</summary>
    public static bool Shown { get; private set; }
    /// <summary>Drawn for the layout screen (fingers do not drive anything).</summary>
    public static bool Preview;
    /// <summary>The layout being edited (the layout screen); null = the saved one.</summary>
    public static TouchInput.Layout EditLayout;
    /// <summary>The selected button in the layout screen (-1 none).</summary>
    public static int Selected = -1;

    static TouchInput.Layout _saved; static string _savedJson;
    static TouchInput.Layout L
    {
        get
        {
            if (EditLayout != null) return EditLayout;
            string j = SettingsApply.Current.touchLayout;
            if (_saved == null || j != _savedJson) { _saved = TouchInput.Load(j); _savedJson = j; }
            return _saved;
        }
    }

    public static float PixelScale => Screen.height / 1080f * Mathf.Clamp(SettingsApply.Current.touchScale, 0.6f, 1.5f);
    public static float SizeOf(int i) => Mathf.Clamp(L.Get(TouchInput.Defs[i].id).size, 0.5f, 2f);
    public static float AlphaOf(int i) => Mathf.Clamp01(L.Get(TouchInput.Defs[i].id).alpha);
    public static bool Hidden(int i) => L.Get(TouchInput.Defs[i].id).hidden;
    public static Vector2 ScreenPos(int i)
    {
        var p = TouchInput.Pos(L, i);
        var s = Screen.safeArea;
        return new Vector2(s.xMin + p.x * s.width, s.yMin + p.y * s.height);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; Shown = false; Preview = false; EditLayout = null; Selected = -1; _saved = null; _savedJson = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (!TouchInput.On || _i != null) return;
        var go = new GameObject("TouchHud");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<TouchHud>();
        _i.Build();
    }

    void Build()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 450;                      // over the game HUD, under the menus (500)
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;
        _root = (RectTransform)transform;

        var defs = TouchInput.Defs;
        _parts = new Part[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            var rt = Ui.Rect(defs[i].id, _root);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            var p = new Part { rt = rt };
            p.fill = Ui.Img(rt, Color.black, Art.BigDisc, "Fill"); Ui.Fill(p.fill.rectTransform);
            p.ring = Ui.Img(rt, Color.white, defs[i].kind == TouchInput.Kind.Stick ? Art.BigRingThin : Art.BigRing, "Ring"); Ui.Fill(p.ring.rectTransform);
            p.fill.raycastTarget = p.ring.raycastTarget = false;
            if (defs[i].kind == TouchInput.Kind.Button)
            {
                p.label = Ui.Label(rt, defs[i].label, 20f, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
                p.label.characterSpacing = 1.5f;
                p.label.raycastTarget = false;
                Ui.Fill(p.label.rectTransform);
            }
            _parts[i] = p;
        }
        // the stick's knob and the sprint-lock mark above it
        _knob = Ui.Rect("Knob", _root);
        _knob.anchorMin = _knob.anchorMax = Vector2.zero;
        _knobImg = Ui.Img(_knob, Color.white, Art.BigDisc, "Disc"); Ui.Fill(_knobImg.rectTransform);
        _knobImg.raycastTarget = false;
        _sprintMark = Ui.Rect("SprintLock", _root);
        _sprintMark.anchorMin = _sprintMark.anchorMax = Vector2.zero;
        _sprintText = Ui.Label(_sprintMark, "SPRINT LOCK", 18f, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
        _sprintText.characterSpacing = 2f;
        _sprintText.raycastTarget = false;
        Ui.Fill(_sprintText.rectTransform);
        _canvas.enabled = false;
    }

    void LateUpdate()
    {
        Shown = TouchInput.Active && !Preview && InMatch();
        bool visible = Shown || Preview;
        if (_canvas.enabled != visible) _canvas.enabled = visible;
        _canvas.sortingOrder = Preview ? 520 : 450;      // the layout screen: over its own menu
        if (!visible) return;

        var s = SettingsApply.Current;
        float px = PixelScale, baseA = Mathf.Clamp(s.touchOpacity, 0.1f, 1f);
        var defs = TouchInput.Defs;
        for (int i = 0; i < defs.Length; i++)
        {
            var p = _parts[i];
            bool hide = Hidden(i) && !Preview;
            if (p.rt.gameObject.activeSelf == hide) p.rt.gameObject.SetActive(!hide);
            if (hide) continue;
            float d = defs[i].size * px * SizeOf(i);
            p.rt.sizeDelta = new Vector2(d, d);
            Vector2 pos = i == 0 && TouchInput.StickActive && !Preview ? TouchInput.StickCentre : ScreenPos(i);
            p.rt.anchoredPosition = pos;
            bool down = !Preview && TouchInput.ButtonDown(i);
            bool sel = Preview && Selected == i;
            float a = baseA * AlphaOf(i) * (Preview && Hidden(i) ? 0.35f : 1f);
            bool fire = defs[i].act == Act.Fire;
            p.fill.color = down ? new Color(0.82f, 0.73f, 0.5f, 0.55f * a) : new Color(0.04f, 0.05f, 0.06f, (fire ? 0.5f : 0.38f) * a);
            p.ring.color = sel ? Ui.Gold : new Color(0.9f, 0.89f, 0.85f, (down ? 0.95f : 0.7f) * a);
            if (p.label != null)
            {
                p.label.fontSize = Mathf.Clamp(d * (defs[i].label.Length > 5 ? 0.17f : 0.21f), 12f, 40f);
                p.label.color = new Color(0.92f, 0.91f, 0.87f, Mathf.Clamp01(a * 1.25f));
            }
        }
        // stick knob
        float sd = defs[0].size * px * SizeOf(0);
        bool stickOn = !(Hidden(0) && !Preview);
        _knob.gameObject.SetActive(stickOn);
        _sprintMark.gameObject.SetActive(stickOn);
        if (stickOn)
        {
            Vector2 c = TouchInput.StickActive && !Preview ? TouchInput.StickCentre : ScreenPos(0);
            _knob.sizeDelta = new Vector2(sd * 0.42f, sd * 0.42f);
            _knob.anchoredPosition = TouchInput.StickActive && !Preview ? TouchInput.StickKnob : c;
            _knobImg.color = new Color(0.9f, 0.89f, 0.85f, (TouchInput.StickActive ? 0.55f : 0.32f) * baseA * AlphaOf(0));
            _sprintMark.sizeDelta = new Vector2(sd, 30f * px);
            _sprintMark.anchoredPosition = c + new Vector2(0f, sd * 0.5f + 34f * px);
            _sprintText.fontSize = 18f * px;
            _sprintText.color = TouchInput.SprintLock ? Ui.Gold : new Color(0.9f, 0.89f, 0.85f, 0.35f * baseA);
        }
    }

    static bool InMatch()
    {
        if (!GameInput.Captured || GameInput.MenuOpen || MenuRoot.Covers || MatchIntro.Cinematic) return false;
        var lp = NetworkClient.localPlayer;
        if (lp == null) return false;
        var h = lp.GetComponent<Health>();
        return h != null && !h.IsDead;
    }
}
