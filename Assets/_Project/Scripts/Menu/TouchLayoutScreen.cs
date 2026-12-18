using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Settings > Touch > Edit Layout: the touch buttons drawn where they sit in a match. Drag one to move it, tap it to
// pick it, then set its own size and see-through, or hide it. Sizes and see-through for all buttons at once below.
// SAVE writes the layout into the settings being edited (Settings' SAVE & APPLY keeps it).
public class TouchLayoutScreen : MenuScreen
{
    /// <summary>The settings being edited (the Settings screen's copy).</summary>
    public static SettingsData Target;

    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "move", "MOVE STICK" }, { "fire_r", "FIRE (RIGHT)" }, { "fire_l", "FIRE (LEFT)" }, { "aim", "AIM" }, { "jump", "JUMP" },
        { "crouch", "CROUCH" }, { "reload", "RELOAD" }, { "nade", "THROW GRENADE" }, { "nade_next", "NEXT GRENADE" }, { "use", "USE / DOORS" },
        { "swap", "SWAP WEAPON" }, { "sprint", "SPRINT" }, { "weapons", "WEAPON MENU" }, { "gunsmith", "GUNSMITH" }, { "map", "MAP / DEPLOY" },
        { "board", "SCOREBOARD (HOLD)" }, { "pause", "MENU" },
    };

    TouchInput.Layout _layout;
    float _scale0, _alpha0;
    RectTransform _panel, _buttons;
    TextMeshProUGUI _title;
    readonly List<W.Row> _rows = new List<W.Row>();
    readonly List<W.Row> _itemRows = new List<W.Row>();
    int _drag = -1; Vector2 _grab; bool _wasDown;

    TouchInput.Item Sel => TouchHud.Selected >= 0 ? _layout.Get(TouchInput.Defs[TouchHud.Selected].id) : null;

    protected override void Build()
    {
        if (Target == null) Target = GameSettings.Data.Copy();
        _layout = TouchInput.Load(Target.touchLayout);
        foreach (var d in TouchInput.Defs) _layout.Get(d.id);
        _scale0 = Target.touchScale; _alpha0 = Target.touchOpacity;
        TouchHud.EditLayout = _layout;
        TouchHud.Preview = true;
        TouchHud.Selected = -1;
        SettingsApply.Preview(Target);

        // a light shade only: the buttons are drawn over everything (TouchHud), the game behind stays visible
        var shade = Ui.Img(Full, new Color(0.03f, 0.04f, 0.05f, 0.55f), null, "Shade");
        Ui.Fill(shade.rectTransform);
        var grid = Ui.Img(Full, new Color(1f, 1f, 1f, 0.05f), Art.Grid, "Grid");
        grid.type = Image.Type.Tiled; Ui.Fill(grid.rectTransform);
        R.SetAsLastSibling();

        // the panel sits in the empty middle-left, between the stick and the right-thumb buttons
        _panel = Ui.Section(R, "TOUCH LAYOUT", 430, 250, 640, 430);
        var list = Ui.List(_panel, 12f, 4f);
        _title = W.Heading(list, "TAP OR DRAG A BUTTON", 4f);
        _itemRows.Add(Add(W.Slider(list, "Size", () => Sel != null ? Sel.size : 1f, v => { if (Sel != null) Sel.size = v; }, 0.5f, 2f, 0.05f, Ui.Pct, 0.4f)));
        _itemRows.Add(Add(W.Slider(list, "See-Through", () => Sel != null ? 1f - Sel.alpha : 0f, v => { if (Sel != null) Sel.alpha = 1f - v; }, 0f, 0.9f, 0.05f, Ui.Pct, 0.4f)));
        _itemRows.Add(Add(W.Toggle(list, "Show Button", () => Sel == null || !Sel.hidden, v => { if (Sel != null) Sel.hidden = !v; }, "SHOWN", "HIDDEN", 0.4f)));
        W.Heading(list, "ALL BUTTONS");
        Add(W.Slider(list, "Size", () => Target.touchScale, v => { Target.touchScale = v; SettingsApply.Preview(Target); }, 0.6f, 1.5f, 0.05f, Ui.Pct, 0.4f));
        Add(W.Slider(list, "Opacity", () => Target.touchOpacity, v => { Target.touchOpacity = v; SettingsApply.Preview(Target); }, 0.1f, 1f, 0.05f, Ui.Pct, 0.4f));

        _buttons = Ui.At(Ui.Rect("Buttons", R), 430, 692, 640, 46);
        var reset = W.Button(_buttons, "RESET LAYOUT", ResetLayout); Ui.At(reset.rt, 0, 0, 210, 46);
        var cancel = W.Button(_buttons, "CANCEL", Back); Ui.At(cancel.rt, 220, 0, 200, 46);
        var save = W.Button(_buttons, "SAVE", Save, true); Ui.At(save.rt, 430, 0, 210, 46);
        Nav.Column(_rowsSel(), null, save.sel);
        Paint();
    }

    W.Row Add(W.Row r) { _rows.Add(r); return r; }
    List<Selectable> _rowsSel() { var l = new List<Selectable>(); foreach (var r in _rows) l.Add(r.sel); return l; }

    void Paint()
    {
        var sel = Sel;
        _title.text = sel != null ? Names[sel.id] : "TAP OR DRAG A BUTTON";
        foreach (var r in _itemRows) { r.sel.interactable = sel != null; r.Paint(); }
        foreach (var r in _rows) r.Paint();
    }

    protected override void Update()
    {
        base.Update();
        var p = Pointer.current;
        if (p == null) return;
        Vector2 pos = p.position.ReadValue();
        bool down = p.press.isPressed;
        if (down && !_wasDown)
        {
            // the panel and the buttons below it are menu controls; anywhere else picks a touch button
            if (!RectTransformUtility.RectangleContainsScreenPoint(_panel, pos, null) && !RectTransformUtility.RectangleContainsScreenPoint(_buttons, pos, null))
            {
                int best = -1; float bestD = float.MaxValue;
                for (int i = 0; i < TouchInput.Defs.Length; i++)
                {
                    float r = TouchInput.Defs[i].size * 0.5f * TouchHud.PixelScale * TouchHud.SizeOf(i) + 8f;
                    float d = Vector2.Distance(pos, TouchHud.ScreenPos(i));
                    if (d <= r && d < bestD) { bestD = d; best = i; }
                }
                if (best >= 0) { _drag = best; _grab = pos - TouchHud.ScreenPos(best); }
                if (TouchHud.Selected != best) { TouchHud.Selected = best; Paint(); }
            }
        }
        else if (down && _drag >= 0)
        {
            var s = Screen.safeArea;
            Vector2 c = pos - _grab;
            var it = _layout.Get(TouchInput.Defs[_drag].id);
            it.x = Mathf.Clamp((c.x - s.xMin) / Mathf.Max(1f, s.width), 0.03f, 0.97f);
            it.y = Mathf.Clamp((c.y - s.yMin) / Mathf.Max(1f, s.height), 0.04f, 0.96f);
        }
        if (!down) _drag = -1;
        _wasDown = down;
    }

    void ResetLayout()
    {
        Dialog.Ask("RESET LAYOUT", "Put every touch button back in its first place, size and see-through?", "RESET", () =>
        {
            _layout = new TouchInput.Layout();
            foreach (var d in TouchInput.Defs) _layout.Get(d.id);
            TouchHud.EditLayout = _layout;
            Target.touchScale = 1f; Target.touchOpacity = 0.6f;
            SettingsApply.Preview(Target);
            TouchHud.Selected = -1;
            Paint();
        });
    }

    void Save()
    {
        Target.touchLayout = JsonUtility.ToJson(_layout);
        _saved = true;
        Root.Pop();
    }

    bool _saved;

    public override void Back()
    {
        if (!_saved) { Target.touchScale = _scale0; Target.touchOpacity = _alpha0; }
        Root.Pop();
    }

    void OnDestroy()
    {
        TouchHud.Preview = false;
        TouchHud.EditLayout = null;
        TouchHud.Selected = -1;
        if (Target != null) SettingsApply.Preview(Target);
    }
}
