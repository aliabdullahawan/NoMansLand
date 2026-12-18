using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// The one menu canvas (kept across scenes) and the screen stack: open a screen on top, Back / Esc / B returns to the
// one below and gives the focus back to the button that opened it.
public class MenuRoot : MonoBehaviour
{
    public static MenuRoot I { get; private set; }
    /// <summary>A dialog or list took this frame's Back press.</summary>
    public static int BackUsed = -1;
    public RectTransform Canvas { get; private set; }
    public Canvas Cv { get; private set; }

    readonly List<MenuScreen> _stack = new List<MenuScreen>();
    readonly List<GameObject> _focusBefore = new List<GameObject>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => Ensure();

    public static MenuRoot Ensure()
    {
        if (I != null) return I;
        var go = new GameObject("MenuRoot");
        DontDestroyOnLoad(go);
        I = go.AddComponent<MenuRoot>();
        I.Build();
        return I;
    }

    void Build()
    {
        var cgo = new GameObject("MenuCanvas", typeof(RectTransform));
        cgo.layer = 5;
        cgo.transform.SetParent(transform, false);
        Cv = cgo.AddComponent<Canvas>();
        Cv.renderMode = RenderMode.ScreenSpaceOverlay;
        Cv.sortingOrder = 500;                      // above the HUD
        Cv.pixelPerfect = false;
        var cs = cgo.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = new Vector2(1920, 1080);
        cs.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;    // 16:9 layout always fits; wider screens get more side room
        cgo.AddComponent<GraphicRaycaster>();
        Canvas = (RectTransform)cgo.transform;
        EnsureEventSystem();
    }

    /// <summary>One event system for every scene, driven by the Input System (mouse, keys and controller).</summary>
    public static void EnsureEventSystem()
    {
        var es = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            var go = new GameObject("EventSystem");
            DontDestroyOnLoad(go);
            es = go.AddComponent<EventSystem>();
        }
        var old = es.GetComponent<StandaloneInputModule>();
        if (old != null) Destroy(old);
        if (!es.TryGetComponent(out InputSystemUIInputModule m)) m = es.gameObject.AddComponent<InputSystemUIInputModule>();
        m.deselectOnBackgroundClick = false;
        es.sendNavigationEvents = true;
    }

    // ---------------------------------------------------------------- screen stack
    public MenuScreen Top => _stack.Count > 0 ? _stack[_stack.Count - 1] : null;
    public MenuScreen Bottom => _stack.Count > 0 ? _stack[0] : null;
    public bool Has<T>() where T : MenuScreen { foreach (var s in _stack) if (s is T) return true; return false; }
    public bool Any => _stack.Count > 0;
    /// <summary>A menu screen is open: the old in-game IMGUI overlays keep quiet.</summary>
    public static bool Covers => I != null && I._stack.Count > 0;

    public T Push<T>() where T : MenuScreen
    {
        var es = EventSystem.current;
        _focusBefore.Add(es != null ? es.currentSelectedGameObject : null);
        if (Top != null) Top.Hide();
        var go = new GameObject(typeof(T).Name, typeof(RectTransform));
        go.layer = 5;
        var rt = (RectTransform)go.transform;
        rt.SetParent(Canvas, false);
        Ui.Fill(rt);
        var s = go.AddComponent<T>();
        _stack.Add(s);
        s.Open(this);
        return s;
    }

    public void Pop()
    {
        if (_stack.Count == 0) return;
        var s = Top;
        _stack.RemoveAt(_stack.Count - 1);
        var focus = _focusBefore[_focusBefore.Count - 1];
        _focusBefore.RemoveAt(_focusBefore.Count - 1);
        s.Close();
        if (Top != null) { Top.Show(); Top.Focus(focus); }
    }

    /// <summary>Close every screen (entering a match).</summary>
    public void Clear()
    {
        while (_stack.Count > 0) { var s = Top; _stack.RemoveAt(_stack.Count - 1); s.Close(); }
        _focusBefore.Clear();
    }

    /// <summary>Replace all screens with this one.</summary>
    public T Root<T>() where T : MenuScreen { Clear(); return Push<T>(); }

    public static void ShowPause(bool on)
    {
        var r = Ensure();
        if (on) { if (!(r.Top is PauseScreen)) r.Root<PauseScreen>(); }
        else if (r.Has<PauseScreen>()) r.Clear();
    }

    void Update()
    {
        var t = Top;
        if (t == null || GameInput.Rebinding || Popup.IsOpen || Dialog.IsOpen) return;
        if (t.Busy || BackUsed == Time.frameCount || t.OpenedFrame == Time.frameCount) return;
        if (GameInput.BackPressed && t.CanBack) { UiSound.Back(); t.Back(); }
    }
}

// A full-screen menu page. Screens build themselves in Build(); Back() pops by default.
public abstract class MenuScreen : MonoBehaviour
{
    protected MenuRoot Root;
    /// <summary>R: the 1920 x 1080 layout frame, centred (wider screens get room at the sides).  Full: the whole screen.</summary>
    protected RectTransform R, Full;
    protected CanvasGroup Group;
    public virtual bool CanBack => true;
    /// <summary>A dialog or rebinding on this screen takes the Back press itself.</summary>
    public virtual bool Busy => false;
    public int OpenedFrame { get; private set; }
    float _fade;

    public void Open(MenuRoot root)
    {
        Root = root;
        OpenedFrame = Time.frameCount;
        Full = (RectTransform)transform;
        Group = gameObject.AddComponent<CanvasGroup>();
        R = Ui.Rect("Frame", Full);
        R.anchorMin = R.anchorMax = R.pivot = new Vector2(0.5f, 0.5f);
        R.sizeDelta = new Vector2(1920f, 1080f);
        Build();
        _fade = SettingsApply.Motion ? 0f : 1f;
        Group.alpha = _fade;
        Focus(null);
    }

    protected abstract void Build();
    public virtual void Back() => Root.Pop();
    public virtual void Hide() => gameObject.SetActive(false);
    public virtual void Show() => gameObject.SetActive(true);
    public virtual void Close() => Destroy(gameObject);

    /// <summary>Selected first when the screen opens (controller and keys start here).</summary>
    protected virtual Selectable First => GetComponentInChildren<Selectable>();

    public void Focus(GameObject prefer)
    {
        var es = EventSystem.current;
        if (es == null) return;
        var go = prefer != null && prefer.activeInHierarchy ? prefer : (First != null ? First.gameObject : null);
        es.SetSelectedGameObject(null);
        if (go != null && GameInput.UsingPad) es.SetSelectedGameObject(go);
        _want = go;
    }

    GameObject _want;
    protected virtual void Update()
    {
        if (_fade < 1f) { _fade = Mathf.MoveTowards(_fade, 1f, Time.unscaledDeltaTime / 0.22f); Group.alpha = _fade; }
        // a controller needs something selected; the mouse doesn't (and a highlighted button under a mouse looks wrong)
        var es = EventSystem.current;
        if (es != null && GameInput.UsingPad && (es.currentSelectedGameObject == null || !es.currentSelectedGameObject.activeInHierarchy))
        {
            var go = _want != null && _want.activeInHierarchy ? _want : (First != null ? First.gameObject : null);
            if (go != null) es.SetSelectedGameObject(go);
        }
    }
}
