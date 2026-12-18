using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Focusable menu element: mouse hover, keys and controller all show the same focus. Left / right can change a value
// (sliders, choices) instead of moving the focus; Enter / A / a click runs onClick.
public class UiSel : Selectable, ISubmitHandler, IPointerClickHandler
{
    public Action onClick;
    public Action<int> onStep;                 // -1 / +1 from left / right (null: left / right move the focus)
    public Action<bool> onFocus;
    /// <summary>Selected by keys / controller (not just under the mouse): lists scroll it into view.</summary>
    public Action onSelected;
    public bool Focused { get; private set; }
    public bool silent;

    protected override void Awake()
    {
        base.Awake();
        transition = Transition.None;
        var n = navigation; n.mode = Navigation.Mode.Automatic; navigation = n;
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        bool f = state == SelectionState.Highlighted || state == SelectionState.Selected || state == SelectionState.Pressed;
        if (state == SelectionState.Selected && Application.isPlaying) onSelected?.Invoke();
        if (f == Focused) return;
        Focused = f;
        if (f && !silent && !instant && Application.isPlaying) UiSound.Move();
        onFocus?.Invoke(f);
    }

    public override void OnMove(AxisEventData e)
    {
        if (onStep != null && IsInteractable() && (e.moveDir == MoveDirection.Left || e.moveDir == MoveDirection.Right))
        {
            onStep(e.moveDir == MoveDirection.Right ? 1 : -1);
            UiSound.Move();
            e.Use();
            return;
        }
        base.OnMove(e);
    }

    public void OnSubmit(BaseEventData e)
    {
        if (!IsInteractable() || onClick == null) return;
        UiSound.Click();
        onClick();
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left || !IsInteractable() || onClick == null) return;
        UiSound.Click();
        onClick();
    }

    public void Refresh() => onFocus?.Invoke(Focused);
}

// Drag / click along a bar to set a value 0..1 (slider tracks).
public class UiTrack : MonoBehaviour, IPointerDownHandler, IDragHandler, IInitializePotentialDragHandler
{
    public Action<float> onSet;
    public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
    public void OnPointerDown(PointerEventData e) => Set(e);
    public void OnDrag(PointerEventData e) => Set(e);
    void Set(PointerEventData e)
    {
        var rt = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out Vector2 p)) return;
        float t = Mathf.InverseLerp(rt.rect.xMin, rt.rect.xMax, p.x);
        onSet?.Invoke(Mathf.Clamp01(t));
    }
}

// Every menu control, styled like the reference screens.
public static class W
{
    public const float RowH = 46f;
    static readonly Color BoxFill = new Color32(17, 21, 25, 235);

    // ---------------------------------------------------------------- buttons
    public class Btn
    {
        public UiSel sel; public RectTransform rt; public TextMeshProUGUI text; public Image bg, frame;
        public bool primary;
        internal string _label;
        public string Label { get => _label; set { _label = value; Paint(); } }
        public bool Enabled { get => sel.interactable; set { sel.interactable = value; Paint(); } }
        public void Paint()
        {
            bool f = sel.Focused && sel.interactable, on = sel.interactable;
            text.text = _label;
            text.color = !on ? Ui.Text3 : f ? Ui.Gold : primary ? Ui.Text : Ui.Text;
            frame.color = !on ? Ui.LineSoft : f ? Ui.Gold : primary ? Ui.GoldDim : Ui.Line;
            bg.color = f ? Ui.GoldFill : primary && on ? new Color32(54, 50, 38, 220) : new Color32(20, 25, 30, 200);
        }
    }

    /// <summary>Outlined button (bottom bars: RESET TO DEFAULT, CANCEL, SAVE & APPLY).</summary>
    public static Btn Button(RectTransform parent, string label, Action click, bool primary = false, float size = 21f)
    {
        var b = new Btn { primary = primary };
        b.rt = Ui.Rect("Button " + label, parent);
        b.bg = b.rt.gameObject.AddComponent<Image>(); b.bg.sprite = null;
        b.frame = Ui.Frame(b.rt, Ui.Line);
        b.text = Ui.Label(b.rt, label, size, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
        Ui.Fill(b.text.rectTransform, 10, 0, 10, 0);
        b.text.characterSpacing = 2f;
        b.sel = b.rt.gameObject.AddComponent<UiSel>();
        b.sel.targetGraphic = b.bg;
        b.sel.onClick = click;
        b.sel.onFocus = _ => b.Paint();
        b._label = label;
        b.Paint();
        return b;
    }

    /// <summary>Main-menu list item: plain text on a dark band; focus: gold frame and "[ TEXT ]".</summary>
    public static Btn MenuItem(RectTransform parent, string label, Action click)
    {
        var b = new Btn();
        b.rt = Ui.Rect("Item " + label, parent);
        b.bg = b.rt.gameObject.AddComponent<Image>();
        b.frame = Ui.Frame(b.rt, Color.clear);
        b.text = Ui.Label(b.rt, label, 27f, Ui.Medium, Ui.Text, TextAlignmentOptions.Center);
        Ui.Fill(b.text.rectTransform);
        b.text.characterSpacing = 2.5f;
        b.sel = b.rt.gameObject.AddComponent<UiSel>();
        b.sel.targetGraphic = b.bg;
        b.sel.onClick = click;
        b._label = label;
        void Paint()
        {
            bool f = b.sel.Focused && b.sel.interactable;
            b.text.text = f ? "<color=#D0BA80>[</color>  " + b._label + "  <color=#D0BA80>]</color>" : b._label;
            b.text.color = !b.sel.interactable ? Ui.Text3 : f ? Ui.Gold : Ui.Text;
            b.text.fontStyle = FontStyles.Normal;
            b.bg.color = f ? new Color32(38, 36, 28, 225) : new Color32(14, 17, 20, 150);
            b.frame.color = f ? Ui.Gold : Color.clear;
        }
        b.sel.onFocus = _ => Paint();
        Paint();
        return b;
    }

    // ---------------------------------------------------------------- tabs
    public class Tabs
    {
        public RectTransform rt;
        public readonly List<UiSel> items = new List<UiSel>();
        readonly List<TextMeshProUGUI> _texts = new List<TextMeshProUGUI>();
        readonly List<Image> _bgs = new List<Image>();
        readonly List<GameObject> _marks = new List<GameObject>();
        public int Current { get; private set; } = -1;
        public Action<int> onChange;
        public bool small;

        public void Set(int i, bool notify = true)
        {
            if (i < 0 || i >= items.Count) return;
            bool changed = i != Current;
            Current = i;
            for (int k = 0; k < items.Count; k++) Paint(k);
            if (changed && notify) onChange?.Invoke(i);
        }
        public void Step(int d) { int n = items.Count; Set(((Current + d) % n + n) % n); UiSound.Move(); }
        public void Paint(int k)
        {
            bool on = k == Current, f = items[k].Focused;
            _texts[k].color = on ? Ui.Gold : f ? Ui.Text : Ui.Text2;
            _bgs[k].color = on ? (small ? new Color32(40, 38, 30, 230) : new Color32(44, 41, 31, 235)) : f ? new Color32(36, 42, 48, 230) : new Color(0, 0, 0, 0);
            _marks[k].SetActive(on);
        }
        public void Add(TextMeshProUGUI t, Image bg, GameObject mark, UiSel s) { _texts.Add(t); _bgs.Add(bg); _marks.Add(mark); items.Add(s); }
    }

    /// <summary>Tab bar: equal cells with thin dividers; the chosen one gets gold brackets "[ GRAPHICS ]".</summary>
    public static Tabs TabBar(RectTransform parent, string[] names, float x, float y, float w, float h, bool small = false)
    {
        var t = new Tabs { small = small };
        t.rt = Ui.At(Ui.Rect(small ? "SubTabs" : "Tabs", parent), x, y, w, h);
        if (!small)
        {
            Ui.Fill(Ui.Img(t.rt, new Color32(16, 20, 24, 215), null, "Bg").rectTransform);
            Ui.Frame(t.rt, Ui.LineSoft);
        }
        float cw = w / names.Length;
        if (small)
        {
            // sub-tabs: as wide as their text
            float total = 0; var widths = new float[names.Length];
            for (int i = 0; i < names.Length; i++) { widths[i] = names[i].Length * 10.5f + 44f; total += widths[i]; }
            float sx = (w - total) * 0.5f;
            for (int i = 0; i < names.Length; i++) { MakeTab(t, names[i], i, sx, widths[i], h, true); sx += widths[i]; }
        }
        else
            for (int i = 0; i < names.Length; i++)
            {
                MakeTab(t, names[i], i, i * cw, cw, h, false);
                if (i > 0) Ui.At(Ui.Img(t.rt, Ui.LineSoft, null, "Div").rectTransform, i * cw, 9, 1, h - 18);
            }
        // tabs move with LB / RB (or Q / E); arrows inside the bar move too
        foreach (var s in t.items) { var n = s.navigation; n.mode = Navigation.Mode.Horizontal; s.navigation = n; }
        return t;
    }

    static void MakeTab(Tabs t, string name, int i, float x, float w, float h, bool small)
    {
        var cell = Ui.At(Ui.Rect("Tab " + name, t.rt), x, 0, w, h);
        var bg = cell.gameObject.AddComponent<Image>();
        var mark = Ui.Rect("Brackets", cell).gameObject;
        Ui.Fill((RectTransform)mark.transform, small ? 2 : 4, small ? 2 : 4, small ? 2 : 4, small ? 2 : 4);
        Brackets((RectTransform)mark.transform, Ui.Gold, small ? 6f : 9f, small ? 1.5f : 2f);
        var tx = Ui.Label(cell, name, small ? 17f : 23f, small ? Ui.Medium : Ui.Semi, Ui.Text2, TextAlignmentOptions.Center);
        Ui.Fill(tx.rectTransform);
        tx.characterSpacing = small ? 1.5f : 2.5f;
        var s = cell.gameObject.AddComponent<UiSel>();
        s.targetGraphic = bg;
        int k = i;
        s.onClick = () => t.Set(k);
        s.onFocus = _ => t.Paint(k);
        t.Add(tx, bg, mark, s);
    }

    /// <summary>Tall thin "[ ]" brackets at the left and right edges of a box.</summary>
    public static void Brackets(RectTransform box, Color c, float arm = 9f, float th = 2f)
    {
        foreach (int side in new[] { 0, 1 })
        {
            var v = Ui.Img(box, c, null, "BrV").rectTransform;
            v.anchorMin = new Vector2(side, 0); v.anchorMax = new Vector2(side, 1); v.pivot = new Vector2(side, 0.5f);
            v.offsetMin = new Vector2(side == 0 ? 0 : -th, 0); v.offsetMax = new Vector2(side == 0 ? th : 0, 0);
            foreach (int end in new[] { 0, 1 })
            {
                var hb = Ui.Img(box, c, null, "BrH").rectTransform;
                hb.anchorMin = hb.anchorMax = new Vector2(side, end); hb.pivot = new Vector2(side, end);
                hb.anchoredPosition = Vector2.zero; hb.sizeDelta = new Vector2(arm, th);
            }
        }
    }

    // ---------------------------------------------------------------- rows
    public class Row
    {
        public UiSel sel; public RectTransform rt, right; public TextMeshProUGUI label, value; public Image bg, frame, bar;
        public bool alt;
        public Action paint;
        public Func<string> help;              // shown in the info line when the row has focus
        public void Paint()
        {
            bool f = sel.Focused, on = sel.interactable;
            bg.color = f ? new Color32(52, 49, 37, 235) : alt ? Ui.RowAlt : Ui.Row;
            frame.color = f ? Ui.A(Ui.Gold, 0.55f) : Color.clear;
            bar.enabled = f;
            label.color = on ? (f ? Ui.Text : new Color32(205, 207, 204, 255)) : Ui.Text3;
            paint?.Invoke();
        }
    }

    static int _rowIndex;
    /// <summary>A settings row: label on the left, the control in 'right' (the right part of the row).</summary>
    public static Row RowBase(RectTransform list, string label, float split = 0.5f, float h = RowH)
    {
        var r = new Row();
        r.rt = Ui.Rect("Row " + label, list);
        Ui.Height(r.rt, h);
        r.alt = (_rowIndex++ & 1) == 1;
        r.bg = r.rt.gameObject.AddComponent<Image>();
        r.frame = Ui.Frame(r.rt, Color.clear);
        r.bar = Ui.Img(r.rt, Ui.Gold, null, "Bar");
        var br = r.bar.rectTransform; br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(0, 1); br.pivot = new Vector2(0, 0.5f);
        br.offsetMin = new Vector2(0, 0); br.offsetMax = new Vector2(3, 0);
        r.label = Ui.Label(r.rt, label, 20f, Ui.Regular, Ui.Text);
        r.label.characterSpacing = 0.6f;
        var lr = r.label.rectTransform; lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(split, 1); lr.offsetMin = new Vector2(16, 0); lr.offsetMax = new Vector2(-8, 0);
        r.right = Ui.Rect("Control", r.rt);
        r.right.anchorMin = new Vector2(split, 0); r.right.anchorMax = new Vector2(1, 1); r.right.offsetMin = new Vector2(0, 6); r.right.offsetMax = new Vector2(-10, -6);
        r.sel = r.rt.gameObject.AddComponent<UiSel>();
        r.sel.targetGraphic = r.bg;
        r.sel.onFocus = _ => r.Paint();
        r.sel.onSelected = () => KeepVisible(r.rt);
        return r;
    }
    public static void ResetStripes() => _rowIndex = 0;

    /// <summary>Scroll the list so this row is fully in view (keys and controller).</summary>
    public static void KeepVisible(RectTransform row)
    {
        var sr = row.GetComponentInParent<ScrollRect>();
        if (sr == null || sr.content == null) return;
        Canvas.ForceUpdateCanvases();
        var view = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
        Vector3[] rc = new Vector3[4], vc = new Vector3[4];
        row.GetWorldCorners(rc); view.GetWorldCorners(vc);
        float scale = sr.content.lossyScale.y;
        if (scale <= 0f) return;
        float over = 0f;
        if (rc[1].y > vc[1].y) over = rc[1].y - vc[1].y + 6f * scale;            // above the top
        else if (rc[0].y < vc[0].y) over = rc[0].y - vc[0].y - 6f * scale;       // below the bottom
        if (Mathf.Abs(over) < 0.01f) return;
        var p = sr.content.anchoredPosition;
        p.y -= over / scale;
        float max = Mathf.Max(0f, sr.content.rect.height - view.rect.height);
        p.y = Mathf.Clamp(p.y, 0f, max);
        sr.content.anchoredPosition = p;
    }

    /// <summary>Section heading inside a list ("MOVEMENT & STANCE").</summary>
    public static TextMeshProUGUI Heading(RectTransform list, string text, float top = 10f)
    {
        var rt = Ui.Rect("Heading " + text, list);
        Ui.Height(rt, 30f + top);
        var t = Ui.Label(rt, text, 21f, Ui.Semi, Ui.Text);
        t.characterSpacing = 2f;
        var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(2, 0); r.offsetMax = new Vector2(0, -top);
        t.alignment = TextAlignmentOptions.BottomLeft;
        _rowIndex = 0;
        return t;
    }

    public static void Gap(RectTransform list, float h) => Ui.Height(Ui.Rect("Gap", list), h);

    // a dark value box with a 1-px frame (dropdowns, key boxes, ON/OFF)
    static (Image bg, Image frame, TextMeshProUGUI text) Box(RectTransform parent, float anchorX0, float anchorX1, float l, float r, TextAlignmentOptions align, float size = 19f)
    {
        var box = Ui.Rect("Box", parent);
        box.anchorMin = new Vector2(anchorX0, 0); box.anchorMax = new Vector2(anchorX1, 1); box.offsetMin = new Vector2(l, 0); box.offsetMax = new Vector2(-r, 0);
        var bg = box.gameObject.AddComponent<Image>(); bg.color = BoxFill; bg.raycastTarget = false;
        var fr = Ui.Frame(box, Ui.LineSoft);
        var t = Ui.Label(box, "", size, Ui.Medium, Ui.Text, align);
        Ui.Fill(t.rectTransform, 12, 0, 12, 0);
        t.characterSpacing = 1.2f;
        return (bg, fr, t);
    }

    /// <summary>Slider row: thin track, small handle, value on the right ("[ 85% ]" or "80").</summary>
    public static Row Slider(RectTransform list, string label, Func<float> get, Action<float> set, float min, float max, float step,
                             Func<float, string> fmt, float split = 0.5f)
    {
        var r = RowBase(list, label, split);
        var track = Ui.Rect("Track", r.right);
        track.anchorMin = new Vector2(0, 0); track.anchorMax = new Vector2(1, 1); track.offsetMin = new Vector2(8, 0); track.offsetMax = new Vector2(-96, 0);
        var hit = track.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0);
        var line = Ui.Img(track, Ui.LineSoft, null, "Line").rectTransform;
        line.anchorMin = new Vector2(0, 0.5f); line.anchorMax = new Vector2(1, 0.5f); line.sizeDelta = new Vector2(0, 2);
        var fill = Ui.Img(track, Ui.Text2, null, "Fill").rectTransform;
        fill.anchorMin = new Vector2(0, 0.5f); fill.anchorMax = new Vector2(0, 0.5f); fill.pivot = new Vector2(0, 0.5f); fill.sizeDelta = new Vector2(0, 2);
        var handle = Ui.Img(track, Ui.Text, null, "Handle");
        var hr = handle.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0, 0.5f); hr.sizeDelta = new Vector2(7, 18);
        r.value = Ui.Label(r.right, "", 19f, Ui.Medium, Ui.Text, TextAlignmentOptions.MidlineRight);
        var vr = r.value.rectTransform; vr.anchorMin = new Vector2(1, 0); vr.anchorMax = new Vector2(1, 1); vr.pivot = new Vector2(1, 0.5f); vr.sizeDelta = new Vector2(88, 0); vr.anchoredPosition = Vector2.zero;
        float Snap(float v) => Mathf.Clamp(step > 0 ? Mathf.Round(v / step) * step : v, min, max);
        r.paint = () =>
        {
            float v = get(), t = Mathf.InverseLerp(min, max, v);
            float w = ((RectTransform)track).rect.width;
            fill.sizeDelta = new Vector2(w * t, 2);
            hr.anchoredPosition = new Vector2(w * t, 0);
            handle.color = r.sel.Focused ? Ui.Gold : Ui.Text;
            fill.GetComponent<Image>().color = r.sel.Focused ? Ui.GoldDim : Ui.Text2;
            r.value.text = fmt(v);
            r.value.color = r.sel.interactable ? Ui.Text : Ui.Text3;
        };
        track.gameObject.AddComponent<UiTrack>().onSet = t => { if (!r.sel.interactable) return; set(Snap(Mathf.Lerp(min, max, t))); r.Paint(); };
        r.sel.onStep = d => { set(Snap(get() + d * step)); r.Paint(); };
        // the track width is known only after layout: paint again next frame
        track.gameObject.AddComponent<LateRepaint>().row = r;
        r.Paint();
        return r;
    }

    /// <summary>Choice row looking like a dropdown box (PC references); left / right cycles, a click opens the list.</summary>
    public static Row Choice(RectTransform list, string label, Func<string[]> options, Func<int> get, Action<int> set, float split = 0.5f, bool cyclerLook = false)
    {
        var r = RowBase(list, label, split);
        var (bg, fr, t) = Box(r.right, 0, 1, 8, 0, cyclerLook ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
        r.value = t;
        Image chevL = null, chevR = null, chevD = null;
        if (cyclerLook)
        {
            bg.color = new Color(0, 0, 0, 0); fr.color = Color.clear;
            chevL = Ui.Img(bg.rectTransform, Ui.Text2, Art.ChevronLeft, "L");
            Ui.Pin(chevL.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(30, 30));
            chevR = Ui.Img(bg.rectTransform, Ui.Text2, Art.ChevronRight, "R");
            Ui.Pin(chevR.rectTransform, new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(30, 30));
            foreach (var c in new[] { chevL, chevR }) Ui.Frame(c.rectTransform, Ui.LineSoft);
        }
        else
        {
            chevD = Ui.Img(bg.rectTransform, Ui.Text2, Art.ChevronDown, "Chev");
            Ui.Pin(chevD.rectTransform, new Vector2(1, 0.5f), new Vector2(-6, 0), new Vector2(26, 26));
        }
        r.paint = () =>
        {
            var o = options();
            int i = get();
            t.text = o.Length > 0 && i >= 0 && i < o.Length ? o[i] : "—";
            bool f = r.sel.Focused, on = r.sel.interactable;
            t.color = on ? (f ? Ui.Gold : Ui.Text) : Ui.Text3;
            if (!cyclerLook) fr.color = f ? Ui.GoldDim : Ui.LineSoft;
            foreach (var c in new[] { chevL, chevR, chevD }) if (c != null) c.color = on ? (f ? Ui.Gold : Ui.Text2) : Ui.Text3;
        };
        r.sel.onStep = d =>
        {
            int n = options().Length;
            if (n == 0) return;
            set(((get() + d) % n + n) % n);
            r.Paint();
        };
        if (cyclerLook)
        {
            AddClick(chevL.gameObject, () => r.sel.onStep(-1));
            AddClick(chevR.gameObject, () => r.sel.onStep(1));
            r.sel.onClick = () => r.sel.onStep(1);
        }
        else r.sel.onClick = () => Popup.Open(bg.rectTransform, options(), get(), i => { set(i); r.Paint(); });
        r.Paint();
        return r;
    }

    /// <summary>ON / OFF row (a box that reads ON in gold or OFF in grey).</summary>
    public static Row Toggle(RectTransform list, string label, Func<bool> get, Action<bool> set, string on = "ON", string off = "OFF", float split = 0.5f)
    {
        var r = RowBase(list, label, split);
        var (bg, fr, t) = Box(r.right, 0, 1, 8, 0, TextAlignmentOptions.Center);
        r.value = t;
        r.paint = () =>
        {
            bool v = get(), f = r.sel.Focused, en = r.sel.interactable;
            t.text = v ? on : off;
            t.color = !en ? Ui.Text3 : v ? Ui.Gold : Ui.Text2;
            bg.color = v ? new Color32(46, 43, 33, 235) : BoxFill;
            fr.color = f ? Ui.Gold : v ? Ui.A(Ui.Gold, 0.38f) : Ui.LineSoft;
        };
        r.sel.onClick = () => { set(!get()); r.Paint(); };
        r.sel.onStep = d => { set(d > 0); r.Paint(); };
        r.Paint();
        return r;
    }

    /// <summary>A key / button box for rebinding, with an optional HOLD / TOGGLE behaviour box after it.</summary>
    public static Row Key(RectTransform list, string label, Func<string> name, Action rebind, Func<bool> waiting, Func<string> clash,
                          Func<bool> toggle = null, Action<bool> setToggle = null, float split = 0.42f)
    {
        var r = RowBase(list, label, split);
        var (bg, fr, t) = Box(r.right, 0, toggle != null ? 0.48f : 0.6f, 0, 6, TextAlignmentOptions.Center, 18f);
        r.value = t;
        TextMeshProUGUI beh = null, behVal = null; Image behFr = null;
        if (toggle != null)
        {
            beh = Ui.Label(r.right, "Behaviour", 17f, Ui.Regular, Ui.Text2, TextAlignmentOptions.MidlineRight);
            var br = beh.rectTransform; br.anchorMin = new Vector2(0.48f, 0); br.anchorMax = new Vector2(0.66f, 1); br.offsetMin = br.offsetMax = Vector2.zero;
            var b = Box(r.right, 0.68f, 1f, 4, 0, TextAlignmentOptions.MidlineLeft, 17f);
            behVal = b.text; behFr = b.frame;
            var chev = Ui.Img(b.bg.rectTransform, Ui.Text2, Art.ChevronDown, "Chev");
            Ui.Pin(chev.rectTransform, new Vector2(1, 0.5f), new Vector2(-4, 0), new Vector2(22, 22));
            AddClick(b.bg.gameObject, () => { setToggle(!toggle()); r.Paint(); });
            b.bg.raycastTarget = true;
            r.sel.onStep = d => { setToggle(d > 0); r.Paint(); };
        }
        r.paint = () =>
        {
            bool w = waiting(), f = r.sel.Focused;
            string c = clash();
            t.text = w ? "PRESS A KEY" : name();
            t.color = w ? Ui.Gold : c != null ? Ui.Warn : (t.text == "—" ? Ui.Text3 : Ui.Text);
            fr.color = w ? Ui.Gold : f ? Ui.GoldDim : c != null ? Ui.A(Ui.Warn, 0.7f) : Ui.Line;
            bg.color = w ? new Color32(58, 53, 38, 240) : BoxFill;
            if (behVal != null) { behVal.text = toggle() ? "TOGGLE" : "HOLD"; behFr.color = f ? Ui.GoldDim : Ui.LineSoft; behVal.color = f ? Ui.Gold : Ui.Text; }
        };
        r.help = () => clash() is string cl ? "ALSO USED BY: " + cl.ToUpperInvariant() : null;
        bg.raycastTarget = true;
        AddClick(bg.gameObject, rebind);
        r.sel.onClick = rebind;
        r.Paint();
        return r;
    }

    /// <summary>A row that only shows a value (fixed keys, status).</summary>
    public static Row Info(RectTransform list, string label, Func<string> value, float split = 0.5f)
    {
        var r = RowBase(list, label, split);
        r.value = Ui.Label(r.right, "", 19f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineLeft);
        Ui.Fill(r.value.rectTransform, 20, 0, 0, 0);
        r.paint = () => r.value.text = value();
        r.Paint();
        return r;
    }

    /// <summary>Small "X" check box with a label (the switches under the graphics lists).</summary>
    public static UiSel Check(RectTransform parent, string label, Func<bool> get, Action<bool> set, float x, float y, float w)
    {
        var rt = Ui.At(Ui.Rect("Check " + label, parent), x, y, w, 34);
        var bg = rt.gameObject.AddComponent<Image>(); bg.color = new Color(0, 0, 0, 0);
        var box = Ui.At(Ui.Rect("Box", rt), 4, 7, 20, 20);
        var bfill = box.gameObject.AddComponent<Image>(); bfill.color = BoxFill; bfill.raycastTarget = false;
        var bfr = Ui.Frame(box, Ui.Line);
        var x1 = Ui.Img(box, Ui.Gold, Art.Check, "X"); Ui.Fill(x1.rectTransform, 1, 1, 1, 1);
        var t = Ui.Label(rt, label, 19f, Ui.Regular, Ui.Text);
        Ui.Fill(t.rectTransform, 34, 0, 0, 0);
        var s = rt.gameObject.AddComponent<UiSel>();
        s.targetGraphic = bg;
        void Paint()
        {
            bool v = get(), f = s.Focused;
            x1.enabled = v;
            bfr.color = f ? Ui.Gold : v ? Ui.GoldDim : Ui.Line;
            t.color = f ? Ui.Gold : Ui.Text;
        }
        s.onClick = () => { set(!get()); Paint(); };
        s.onFocus = _ => Paint();
        Paint();
        return s;
    }

    public static void AddClick(GameObject go, Action a)
    {
        var img = go.GetComponent<Image>();
        if (img != null) img.raycastTarget = true;
        var c = go.AddComponent<ClickOnly>();
        c.click = a;
    }

    /// <summary>Text field (player name, room name, password).</summary>
    public static TMP_InputField Field(RectTransform parent, string placeholder, int limit, bool password = false)
    {
        var bg = parent.gameObject.AddComponent<Image>(); bg.color = BoxFill;
        var fr = Ui.Frame(parent, Ui.Line);
        var area = Ui.Fill(Ui.Rect("Text Area", parent), 12, 2, 12, 2);
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Ui.Label(area, placeholder, 19f, Ui.Regular, Ui.Text3); Ui.Fill(ph.rectTransform);
        ph.fontStyle = FontStyles.Italic;
        var tx = Ui.Label(area, "", 19f, Ui.Medium, Ui.Text); Ui.Fill(tx.rectTransform);
        tx.overflowMode = TextOverflowModes.Overflow;
        var f = parent.gameObject.AddComponent<TMP_InputField>();
        f.textViewport = area; f.textComponent = tx; f.placeholder = ph; f.characterLimit = limit;
        f.fontAsset = Ui.Medium; f.pointSize = 19f;
        f.caretColor = Ui.Gold; f.customCaretColor = true; f.caretWidth = 2;
        f.selectionColor = Ui.A(Ui.Gold, 0.35f);
        f.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        f.transition = Selectable.Transition.None;
        f.targetGraphic = bg;
        f.onSelect.AddListener(_ => fr.color = Ui.Gold);
        f.onDeselect.AddListener(_ => fr.color = Ui.Line);
        return f;
    }

    /// <summary>A text line has the keyboard: letter keys must not work as shortcuts.</summary>
    public static bool Typing
    {
        get
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            return go != null && go.TryGetComponent(out TMP_InputField f) && f.isFocused;
        }
    }

    // ---------------------------------------------------------------- bottom bar and hints
    /// <summary>Button prompts along the bottom ("[ESC] BACK   [ENTER] SELECT"), shown for the device in use.</summary>
    public static Hints HintBar(RectTransform parent, float y = 0f)
    {
        var rt = Ui.Rect("Hints", parent);
        rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(0.5f, 0); rt.sizeDelta = new Vector2(0, 40); rt.anchoredPosition = new Vector2(0, y);
        var h = rt.gameObject.AddComponent<Hints>();
        return h;
    }

    public class LateRepaint : MonoBehaviour
    {
        public Row row; float _w = -1;
        void LateUpdate() { float w = ((RectTransform)transform).rect.width; if (Mathf.Abs(w - _w) > 0.5f) { _w = w; row.Paint(); } }
    }
}

public class ClickOnly : MonoBehaviour, IPointerClickHandler
{
    public Action click;
    public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { UiSound.Click(); click?.Invoke(); e.Use(); } }
}

// The prompts at the bottom of a screen. Items: (keyboard text, controller button, label); refreshed when the device changes.
public class Hints : MonoBehaviour
{
    public struct Item { public string key; public string pad; public string label; public Action click; }
    readonly List<Item> _items = new List<Item>();
    bool _dirty = true, _pad;
    public TextAlignmentOptions align = TextAlignmentOptions.MidlineRight;

    public Hints Add(string key, string pad, string label, Action click = null) { _items.Add(new Item { key = key, pad = pad, label = label, click = click }); _dirty = true; return this; }
    public void Clear() { _items.Clear(); _dirty = true; }

    void Update()
    {
        if (_pad != GameInput.UsingPad) { _pad = GameInput.UsingPad; _dirty = true; }
        if (!_dirty) return;
        _dirty = false;
        foreach (Transform c in transform) Destroy(c.gameObject);
        float x = 0;
        var built = new List<RectTransform>();
        foreach (var it in _items)
        {
            var g = Ui.Rect("Hint", transform);
            g.anchorMin = g.anchorMax = new Vector2(0, 0.5f); g.pivot = new Vector2(0, 0.5f);
            float w = Glyphs.Make(g, _pad ? it.pad : it.key, 26f, 0f);
            var t = Ui.Label(g, it.label, 18f, Ui.Medium, Ui.Text2);
            t.characterSpacing = 1.5f;
            var tr = t.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0, 0.5f); tr.pivot = new Vector2(0, 0.5f);
            t.ForceMeshUpdate();
            float tw = t.preferredWidth + 2f;
            tr.sizeDelta = new Vector2(tw, 30); tr.anchoredPosition = new Vector2(w + 8f, 0);
            g.sizeDelta = new Vector2(w + 8f + tw, 32);
            if (it.click != null) { var img = g.gameObject.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0); W.AddClick(g.gameObject, it.click); }
            built.Add(g);
            x += g.sizeDelta.x + 34f;
        }
        float total = Mathf.Max(0, x - 34f), width = ((RectTransform)transform).rect.width;
        float sx = align == TextAlignmentOptions.MidlineLeft ? 0 : align == TextAlignmentOptions.Center ? (width - total) * 0.5f : width - total;
        foreach (var g in built) { g.anchoredPosition = new Vector2(sx, 0); sx += g.sizeDelta.x + 34f; }
    }
}

// A drop-down list over everything (opened by a choice row). Mouse, keys and controller.
public class Popup : MonoBehaviour
{
    static Popup _open;
    Action<int> _pick;
    readonly List<UiSel> _items = new List<UiSel>();
    GameObject _returnTo;
    public static bool IsOpen => _open != null;

    public static void Open(RectTransform under, string[] options, int current, Action<int> pick)
    {
        Close();
        var root = MenuRoot.I.Canvas;
        var blocker = Ui.Fill(Ui.Rect("Popup", root));
        var bimg = blocker.gameObject.AddComponent<Image>(); bimg.color = new Color(0, 0, 0, 0.001f);
        var p = blocker.gameObject.AddComponent<Popup>();
        _open = p;
        p._pick = pick;
        p._returnTo = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        W.AddClick(blocker.gameObject, Close);

        // place under the box (or above it when there is no room)
        Vector3[] c = new Vector3[4]; under.GetWorldCorners(c);
        Vector2 bl = root.InverseTransformPoint(c[0]), tr = root.InverseTransformPoint(c[2]);
        float rowH = 36f, h = Mathf.Min(options.Length, 10) * rowH + 8f, w = Mathf.Max(tr.x - bl.x, 200f);
        var size = root.rect.size;
        float x = bl.x + size.x * 0.5f, yTop = size.y * 0.5f - bl.y;          // from the top-left
        if (yTop + h > size.y - 20f) yTop = size.y * 0.5f - tr.y - h;
        var box = Ui.At(Ui.Rect("List", blocker), x, yTop + 2f, w, h);
        Ui.Fill(Ui.Img(box, new Color32(14, 18, 22, 250), null, "Bg").rectTransform);
        Ui.Frame(box, Ui.GoldDim);
        var list = Ui.List(box, 4f, 0f);
        UiSel cur = null;
        for (int i = 0; i < options.Length; i++)
        {
            var it = Ui.Rect("Opt", list);
            Ui.Height(it, rowH);
            var bg = it.gameObject.AddComponent<Image>();
            var t = Ui.Label(it, options[i], 18f, Ui.Medium, Ui.Text); Ui.Fill(t.rectTransform, 12, 0, 8, 0);
            var s = it.gameObject.AddComponent<UiSel>();
            s.targetGraphic = bg;
            int k = i; bool chosen = i == current;
            void Paint() { bg.color = s.Focused ? new Color32(58, 53, 38, 255) : chosen ? new Color32(30, 34, 38, 255) : new Color(0, 0, 0, 0); t.color = s.Focused || chosen ? Ui.Gold : Ui.Text; }
            s.onFocus = _ => Paint();
            s.onClick = () => { var pk = p._pick; Close(); pk?.Invoke(k); };
            var nav = s.navigation; nav.mode = Navigation.Mode.Vertical; s.navigation = nav;
            Paint();
            p._items.Add(s);
            if (chosen) cur = s;
        }
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject((cur ?? (p._items.Count > 0 ? p._items[0] : null))?.gameObject);
        // scroll the chosen one into view
        if (current > 8) list.anchoredPosition = new Vector2(0, Mathf.Min((current - 4) * rowH, options.Length * rowH - h + 8f));
    }

    public static void Close()
    {
        if (_open == null) return;
        var p = _open; _open = null;
        if (EventSystem.current != null && p._returnTo != null) EventSystem.current.SetSelectedGameObject(p._returnTo);
        Destroy(p.gameObject);
    }

    int _openFrame;
    void Awake() => _openFrame = Time.frameCount;
    void Update()
    {
        if (GameInput.BackPressed && _openFrame != Time.frameCount) { MenuRoot.BackUsed = Time.frameCount; Close(); }
    }
}

// Yes / no and message boxes.
public class Dialog : MonoBehaviour
{
    static Dialog _open;
    public static bool IsOpen => _open != null;
    Action _no;
    GameObject _returnTo;

    TextMeshProUGUI _body;
    Action _back;
    public static void SetBody(string s) { if (_open != null) _open._body.text = s; }

    /// <summary>onBack: what Esc / B does (default: the same as the no button).</summary>
    public static void Ask(string title, string body, string yes, Action onYes, string no = "CANCEL", Action onNo = null, Action onBack = null, bool backStays = false)
    {
        Close();
        var root = MenuRoot.I.Canvas;
        var shade = Ui.Fill(Ui.Rect("Dialog", root));
        var si = shade.gameObject.AddComponent<Image>(); si.color = new Color(0.02f, 0.03f, 0.04f, 0.72f);
        var d = shade.gameObject.AddComponent<Dialog>();
        _open = d; d._no = onNo; d._back = backStays ? (Action)(() => { }) : onBack ?? onNo; d._stay = backStays;
        d._returnTo = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        float w = 720f, h = 300f;
        var box = Ui.Pin(Ui.Rect("Box", shade), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
        Ui.Fill(Ui.Img(box, new Color32(20, 25, 30, 250), null, "Bg").rectTransform);
        Ui.Frame(box, Ui.GoldDim);
        var head = Ui.At(Ui.Rect("Head", box), 1, 1, w - 2, 52);
        Ui.Fill(Ui.Img(head, Ui.PanelHead, null, "Bg").rectTransform);
        var t = Ui.Label(head, title, 25f, Ui.Semi, Ui.Gold); Ui.Fill(t.rectTransform, 24, 0, 16, 0); t.characterSpacing = 2f;
        var b = Ui.Label(box, body, 20f, Ui.Regular, Ui.Text, TextAlignmentOptions.TopLeft);
        d._body = b;
        b.textWrappingMode = TextWrappingModes.Normal; b.overflowMode = TextOverflowModes.Overflow;
        Ui.At(b.rectTransform, 24, 72, w - 48, h - 150);
        UiSel first = null;
        if (!string.IsNullOrEmpty(no))
        {
            var bn = W.Button(box, no, () => { var a = d._no; Close(); a?.Invoke(); });
            Ui.At(bn.rt, w - 24 - 200 - 12 - 200, h - 70, 200, 48);
        }
        var by = W.Button(box, yes, () => { Close(); onYes?.Invoke(); }, true);
        Ui.At(by.rt, w - 24 - 200, h - 70, 200, 48);
        first = by.sel;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
    }

    bool _stay;
    int _openFrame;
    void Awake() => _openFrame = Time.frameCount;

    public static void Message(string title, string body) => Ask(title, body, "OK", null, null);

    /// <summary>A box with one text line (room password, room ID). Enter in the line = the yes button.</summary>
    public static TMP_InputField AskText(string title, string body, string placeholder, bool password, string yes, Action<string> onYes, string start = "")
    {
        TMP_InputField f = null;
        Ask(title, body, yes, () => onYes?.Invoke(f != null ? f.text : ""));
        var box = (RectTransform)_open.transform.Find("Box");
        _open._body.rectTransform.sizeDelta = new Vector2(_open._body.rectTransform.sizeDelta.x, 60f);
        var holder = Ui.At(Ui.Rect("Field", box), 24, 140, 720 - 48, 48);
        f = W.Field(holder, placeholder, 60, password);
        f.text = start ?? "";
        var d = _open;
        f.onSubmit.AddListener(_ => { if (_open == d) { Close(); onYes?.Invoke(f.text); } });
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(f.gameObject);
        f.ActivateInputField();
        return f;
    }

    /// <summary>A box that only waits (creating / joining a room) with one button to give up.</summary>
    public static void Wait(string title, string body, string cancel, Action onCancel) => Ask(title, body, cancel, onCancel, null, onBack: onCancel);

    public static void Close()
    {
        if (_open == null) return;
        var d = _open; _open = null;
        if (EventSystem.current != null && d._returnTo != null) EventSystem.current.SetSelectedGameObject(d._returnTo);
        Destroy(d.gameObject);
    }

    void Update()
    {
        if (GameInput.BackPressed && _openFrame != Time.frameCount)
        {
            MenuRoot.BackUsed = Time.frameCount;
            var a = _back; Close(); a?.Invoke();
        }
    }
}
