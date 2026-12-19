using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Frames per second: small white text in the top-left corner, on every screen (menus, loading, match), PC and phone.
// Settings > GAME > FPS Counter turns it off; FPS Counter Colour picks its colour. The number is the average of the last half second, so it does not flicker.
public class FpsMeter : MonoBehaviour
{
    public static bool Show = true;
    public static int ColorIndex;
    public static readonly string[] ColorNames = { "WHITE", "GOLD", "GREEN", "CYAN", "RED", "YELLOW" };
    static readonly Color[] Colors =
    {
        new Color(1f, 1f, 1f, 0.82f), new Color32(208, 186, 128, 230), new Color32(128, 220, 116, 230),
        new Color32(110, 210, 230, 230), new Color32(236, 92, 78, 230), new Color32(240, 222, 90, 230),
    };
    static FpsMeter _i;

    TextMeshProUGUI _text;
    Canvas _canvas;
    int _frames; float _time;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; Show = true; ColorIndex = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("FpsMeter");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<FpsMeter>();
    }

    void Awake()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 32000;                         // over every menu and HUD
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        var rt = (RectTransform)new GameObject("Text", typeof(RectTransform)).transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(160f, 28f);
        _text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        _text.font = Ui.Medium;
        _text.fontSize = 18f;
        _text.characterSpacing = 1.5f;
        _text.alignment = TextAlignmentOptions.TopLeft;
        _text.color = new Color(1f, 1f, 1f, 0.82f);
        _text.raycastTarget = false;
        _text.text = "";
        // a soft dark edge so the white stays readable over sky and snow
        _text.fontMaterial.EnableKeyword("UNDERLAY_ON");
        _text.fontMaterial.SetFloat("_UnderlaySoftness", 0.5f);
        _text.fontMaterial.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.7f));
        _text.fontMaterial.SetFloat("_UnderlayOffsetX", 0.6f);
        _text.fontMaterial.SetFloat("_UnderlayOffsetY", -0.6f);
    }

    void Update()
    {
        bool on = Show && !DebugOverlay.Shown;
        if (_canvas.enabled != on) _canvas.enabled = on;
        // phones: keep clear of the notch / rounded corner
        var safe = Screen.safeArea;
        float k = 1080f / Mathf.Max(1f, Screen.height);
        ((RectTransform)_text.transform).anchoredPosition = new Vector2(10f + safe.xMin * k, -6f - (Screen.height - safe.yMax) * k);
        var c = Colors[Mathf.Clamp(ColorIndex, 0, Colors.Length - 1)];
        if (_text.color != c) _text.color = c;
        _frames++;
        _time += Time.unscaledDeltaTime;
        if (_time < 0.5f) return;
        _text.text = Mathf.RoundToInt(_frames / _time) + " FPS";
        _frames = 0; _time = 0f;
    }
}
