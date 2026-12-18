using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// GUNSMITH (from the Armory's MODIFY): the seven attachment slots on the left, the gun turning in the middle with the
// choices for the picked slot below it, and the stats on the right: a light bar for the gun as it is, green for what a
// change gains and red for what it costs. SAVE BUILD keeps it for this gun (the same build the in-match gunsmith uses).
public class GunsmithScreen : MenuScreen
{
    /// <summary>The gun to modify (set before Push).</summary>
    public static WeaponData Gun;

    static readonly string[] SlotNames = { "OPTIC", "MUZZLE", "UNDERBARREL", "LASER", "LIGHT", "MAGAZINE", "STOCK" };
    static readonly string[] StatNames = { "DAMAGE", "FIRE RATE", "RANGE", "ACCURACY", "CONTROL", "HANDLING", "MOBILITY", "MAGAZINE", "RELOAD" };

    WeaponData _w;
    GunModel _model;
    AttachmentData[] _saved, _work;
    int _slot;
    GunBooth _booth;
    RawImage _view;
    readonly List<Tile> _slots = new List<Tile>();
    RectTransform _optSection, _optList;
    TextMeshProUGUI _optTitle, _flags, _changed;
    readonly List<W.Row> _opts = new List<W.Row>();
    readonly List<(Image baseBar, Image gain, Image loss, TextMeshProUGUI val)> _bars = new List<(Image, Image, Image, TextMeshProUGUI)>();
    W.Btn _save, _strip;

    protected override void Build()
    {
        _w = Gun;
        _model = _w != null && _w.Gun != null ? _w.Gun.GetComponent<GunModel>() : null;
        _saved = Gunsmith.Parse(Gunsmith.LoadSaved(_w)) ?? new AttachmentData[Gunsmith.Slots];
        _work = (AttachmentData[])_saved.Clone();

        Ui.Backdrop(Full, 0.95f);
        R.SetAsLastSibling();
        Ui.Header(R, "GUNSMITH", Back);

        // ---- slots
        var left = Ui.Section(R, "ATTACHMENTS", 96, 120, 420, 800);
        for (int i = 0; i < Gunsmith.Slots; i++)
        {
            int s = i;
            var t = Tile.Make(left, SlotNames[s], "", 14, 12 + s * 98, 392, 90, () => PickSlot(s, true), 22f);
            t.sub = Ui.Label(t.rt, "", 18f, Ui.Medium, Ui.Text2, TextAlignmentOptions.TopLeft);
            t.sub.overflowMode = TextOverflowModes.Ellipsis;
            Ui.At(t.sub.rectTransform, 14, 42, 364, 40);
            t.enabled = () => Allowed(s);
            t.chosen = () => _slot == s;
            t.sel.onSelected += () => PickSlot(s, false);
            _slots.Add(t);
        }
        _strip = W.Button(left, "STRIP ALL", Strip);
        Ui.At(_strip.rt, 14, 704, 190, 48);
        _save = W.Button(left, "SAVE BUILD", Save, true);
        Ui.At(_save.rt, 216, 704, 190, 48);

        // ---- the gun
        var mid = Ui.At(Ui.Rect("Preview", R), 536, 120, 840, 470);
        Ui.Fill(Ui.Img(mid, new Color32(12, 15, 18, 238), null, "Bg").rectTransform);
        var glow = Ui.Img(mid, new Color(0.25f, 0.24f, 0.2f, 0.3f), Art.Vignette, "Glow");
        Ui.Fill(glow.rectTransform);
        _view = Ui.Fill(Ui.Rect("Gun", mid)).gameObject.AddComponent<RawImage>();
        var drag = _view.gameObject.AddComponent<DragSpin>();
        drag.spin = d => { if (_booth != null) _booth.Spin(-d * 0.4f); };
        _view.gameObject.AddComponent<WheelZoom>().zoom = d => { if (_booth != null) _booth.Zoom(-d * 0.08f); };
        W.Brackets(mid, Ui.A(Ui.Gold, 0.5f), 18f, 2f);
        var name = Ui.Label(mid, _w != null ? _w.displayName.ToUpperInvariant() : "-", 40f, Ui.Bold, Ui.Text);
        name.characterSpacing = 3f;
        Ui.At(name.rectTransform, 24, 14, 560, 50);
        var line = Ui.Label(mid, _w != null ? ArmoryScreen.ClassName(_w.weaponClass) + "  •  " + ArmoryScreen.ModeName(_w) + "  •  " + Mathf.RoundToInt(_w.rpm) + " RPM" : "", 18f, Ui.Medium, Ui.Text2);
        line.characterSpacing = 2f;
        Ui.At(line.rectTransform, 26, 60, 560, 26);
        var turn = Ui.Label(mid, "", 16f, Ui.Medium, Ui.Text3, TextAlignmentOptions.TopRight);
        turn.characterSpacing = 2f;
        Ui.At(turn.rectTransform, 440, 18, 380, 24);
        turn.gameObject.AddComponent<Ticker>().tick = () => turn.text = GameInput.UsingPad ? "RIGHT STICK  TURN   •   L3 / R3  ZOOM" : "DRAG  TURN   •   WHEEL  ZOOM";

        // ---- choices for the picked slot
        _optSection = Ui.At(Ui.Rect("Options", R), 536, 606, 840, 314);
        Ui.Fill(Ui.Img(_optSection, Ui.Panel, null, "Bg").rectTransform);
        Ui.Frame(_optSection, Ui.LineSoft);
        var head = Ui.At(Ui.Rect("Head", _optSection), 1, 1, 838, 44);
        Ui.Fill(Ui.Img(head, Ui.PanelHead, null, "Bg").rectTransform);
        _optTitle = Ui.Label(head, "", 22f, Ui.Semi, Ui.Text);
        Ui.Fill(_optTitle.rectTransform, 20, 0, 12, 0);
        var body = Ui.At(Ui.Rect("Body", _optSection), 0, 46, 840, 268);
        _optList = Ui.List(body, 8f, 3f);

        // ---- stats
        var right = Ui.Section(R, "STATS", 1396, 120, 428, 800);
        for (int i = 0; i < StatNames.Length; i++)
        {
            float y = 16 + i * 46;
            var l = Ui.Label(right, StatNames[i], 18f, Ui.Medium, Ui.Text2);
            l.characterSpacing = 2f;
            Ui.At(l.rectTransform, 18, y, 200, 24);
            var v = Ui.Label(right, "", 18f, Ui.Semi, Ui.Text, TextAlignmentOptions.MidlineRight);
            Ui.At(v.rectTransform, 200, y, 210, 24);
            var track = Ui.Img(right, new Color32(44, 51, 57, 255), null, "Track");
            Ui.At(track.rectTransform, 18, y + 28, 392, 6);
            var b = Bar(right, new Color32(196, 199, 196, 255), y + 28);
            var g = Bar(right, Ui.Good, y + 28);
            var x = Bar(right, Ui.Bad, y + 28);
            _bars.Add((b, g, x, v));
        }
        var rule = Ui.Img(right, Ui.LineSoft, null, "Rule");
        Ui.At(rule.rectTransform, 18, 434, 392, 1);
        _changed = Ui.Label(right, "", 17f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
        _changed.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_changed.rectTransform, 18, 446, 392, 170);
        _flags = Ui.Label(right, "", 17f, Ui.Medium, Ui.Gold, TextAlignmentOptions.TopLeft);
        _flags.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_flags.rectTransform, 18, 630, 392, 110);

        W.HintBar(R, 4).Add("<Keyboard>/escape", "<Gamepad>/buttonEast", "BACK")
                       .Add("<Keyboard>/x", "<Gamepad>/buttonWest", "STRIP ALL", Strip)
                       .Add("<Keyboard>/enter", "<Gamepad>/start", "SAVE BUILD", Save);

        _booth = GunBooth.Open(840, 470);
        _view.texture = GunBooth.Texture;
        _slot = FirstAllowed();
        Options();
        Paint();
    }

    static Image Bar(RectTransform parent, Color c, float y)
    {
        var i = Ui.Img(parent, c, null, "Bar");
        Ui.At(i.rectTransform, 18, y, 0, 6);
        return i;
    }

    protected override Selectable First => _slots.Count > 0 ? _slots[Mathf.Clamp(_slot, 0, _slots.Count - 1)].sel : null;

    bool Allowed(int s)
    {
        if (_model == null || !_model.Allows((AttachSlot)s)) return false;
        var cat = WeaponCatalog.I;
        if (cat == null || cat.attachments == null) return false;
        foreach (var a in cat.attachments) if (a != null && (int)a.slot == s && a.Fits(_w)) return true;
        return false;
    }

    int FirstAllowed()
    {
        for (int s = 0; s < Gunsmith.Slots; s++) if (Allowed(s)) return s;
        return 0;
    }

    void PickSlot(int s, bool click)
    {
        if (!Allowed(s)) return;
        bool changed = s != _slot;
        _slot = s;
        if (changed) Options();
        Paint();
        if (click && _opts.Count > 0) Focus(_opts[Mathf.Max(0, CurrentIndex())].sel.gameObject);
    }

    int CurrentIndex()
    {
        var cur = _work[_slot];
        for (int i = 0; i < _opts.Count; i++) if (_optAtt[i] == cur) return i;
        return 0;
    }

    readonly List<AttachmentData> _optAtt = new List<AttachmentData>();

    // the rows for the picked slot: NONE, then every attachment that fits this gun
    void Options()
    {
        foreach (Transform c in _optList) Destroy(c.gameObject);
        _opts.Clear(); _optAtt.Clear();
        W.ResetStripes();
        var list = new List<AttachmentData> { null };
        var cat = WeaponCatalog.I;
        if (cat != null && cat.attachments != null && Allowed(_slot))
            foreach (var a in cat.attachments) if (a != null && (int)a.slot == _slot && a.Fits(_w)) list.Add(a);
        _optTitle.text = SlotNames[_slot] + "   <color=#6A7278>" + (list.Count - 1) + " FIT THIS GUN</color>";
        foreach (var a in list)
        {
            var att = a;
            var r = W.RowBase(_optList, att == null ? "NONE" : att.displayName.ToUpperInvariant(), 0.42f, 40f);
            var fx = Ui.Label(r.right, att == null ? "<color=#6A7278>STOCK PART</color>" : Effects(att), 16f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
            fx.overflowMode = TextOverflowModes.Ellipsis;
            Ui.Fill(fx.rectTransform, 0, 0, 74, 0);
            var mark = Ui.Label(r.right, "FITTED", 15f, Ui.Semi, Ui.Gold, TextAlignmentOptions.MidlineRight);
            mark.characterSpacing = 2f;
            var mr = mark.rectTransform; mr.anchorMin = new Vector2(1f, 0f); mr.anchorMax = new Vector2(1f, 1f); mr.pivot = new Vector2(1f, 0.5f); mr.sizeDelta = new Vector2(66, 0); mr.anchoredPosition = Vector2.zero;
            r.paint = () =>
            {
                bool on = _work[_slot] == att;
                mark.enabled = on;
                if (on) r.label.color = Ui.Gold;
            };
            r.sel.onClick = () => { _work[_slot] = att; Paint(); };
            r.sel.onSelected += () => W.KeepVisible(r.rt);
            r.Paint();
            _opts.Add(r); _optAtt.Add(att);
        }
        // keys and controller: slots | choices
        var sels = new List<Selectable>();
        foreach (var r in _opts) sels.Add(r.sel);
        Nav.Column(sels);
        foreach (var s in sels) Nav.Set(s, left: _slots[_slot].sel);
        var slotSels = new List<Selectable>();
        foreach (var t in _slots) slotSels.Add(t.sel);
        slotSels.Add(_strip.sel);
        Nav.Column(slotSels);
        foreach (var t in _slots) Nav.Set(t.sel, right: sels.Count > 0 ? sels[0] : null);
        Nav.Set(_strip.sel, right: _save.sel, up: _slots[_slots.Count - 1].sel);
        Nav.Set(_save.sel, left: _strip.sel, up: _slots[_slots.Count - 1].sel);
    }

    void Paint()
    {
        for (int s = 0; s < _slots.Count; s++)
        {
            var t = _slots[s];
            bool ok = Allowed(s);
            var a = _work[s];
            bool changed = a != _saved[s];
            t.sub.text = !ok ? "<color=#4E565C>NOT ON THIS GUN</color>"
                       : a == null ? "<color=#6A7278>NONE</color>" + (changed ? "  <color=#E2AC4E>•</color>" : "")
                       : a.displayName.ToUpperInvariant() + (changed ? "  <color=#E2AC4E>•</color>" : "");
            t.Paint();
        }
        foreach (var r in _opts) r.Paint();
        if (_booth != null) _booth.Show(_w, _work);
        if (_w == null) return;

        var b = Gunsmith.Compute(_w, null);
        var s0 = Gunsmith.Compute(_w, _saved);
        var s1 = Gunsmith.Compute(_w, _work);
        float[] before = Rates(b), now = Rates(s0), after = Rates(s1);
        string[] vals =
        {
            _w.damage.ToString("0") + (_w.pellets > 1 ? " x " + _w.pellets : ""),
            Mathf.RoundToInt(_w.rpm) + " RPM",
            s1.falloffEnd.ToString("0") + " M",
            s1.hipSpread.ToString("0.0") + "° HIP",
            "RECOIL " + Pct(s1.recoil),
            "AIM " + (s1.adsTime * 1000f).ToString("0") + " MS",
            "SPEED " + Pct(s1.mobility),
            s1.magSize + " ROUNDS",
            s1.reloadTime.ToString("0.0") + " S",
        };
        for (int i = 0; i < _bars.Count; i++)
        {
            // light: the saved build; green / red: what the changes in hand add or take away
            float lo = Mathf.Min(now[i], after[i]), hi = Mathf.Max(now[i], after[i]);
            Set(_bars[i].baseBar, 0f, lo);
            Set(_bars[i].gain, lo, after[i] > now[i] ? hi : lo);
            Set(_bars[i].loss, lo, after[i] < now[i] ? hi : lo);
            string d = Mathf.Abs(after[i] - now[i]) < 0.005f ? "" : after[i] > now[i] ? "  <color=#80C474>+" + Mathf.RoundToInt((after[i] - now[i]) * 100f) + "</color>"
                                                                                    : "  <color=#D66252>" + Mathf.RoundToInt((after[i] - now[i]) * 100f) + "</color>";
            _bars[i].val.text = vals[i] + d;
        }
        _ = before;

        // what is different from the saved build
        var sb = new System.Text.StringBuilder();
        int n = 0;
        for (int s = 0; s < Gunsmith.Slots; s++)
        {
            if (_work[s] == _saved[s]) continue;
            n++;
            sb.Append("<color=#6A7278>").Append(SlotNames[s]).Append("</color>  ")
              .Append(_saved[s] != null ? _saved[s].displayName.ToUpperInvariant() : "NONE").Append("  <color=#6A7278>›</color>  ")
              .Append(_work[s] != null ? _work[s].displayName.ToUpperInvariant() : "NONE").Append('\n');
        }
        _changed.text = n == 0 ? "<color=#6A7278>NO CHANGES. PICK A SLOT, THEN AN ATTACHMENT.</color>" : "<color=#E2AC4E>NOT SAVED</color>\n" + sb;
        string flags = (s1.suppressed ? "SUPPRESSED: QUIET, NO FLASH\n" : "") + (s1.hidesFlash && !s1.suppressed ? "FLASH HIDDEN\n" : "")
                     + (s1.bipod ? "BIPOD: LESS RECOIL WHEN CROUCHED\n" : "") + (s1.laser ? "LASER\n" : "") + (s1.flashlight ? "FLASHLIGHT\n" : "")
                     + (s1.adsFov < _w.adsFov - 0.5f ? "ZOOM " + (60f / s1.adsFov).ToString("0.0") + "X\n" : "");
        _flags.text = flags;
        _save.text.text = n > 0 ? "SAVE BUILD" : "SAVED";
    }

    float[] Rates(GunStats s) => new[]
    {
        Gunsmith.RateDamage(_w), Gunsmith.RateFireRate(_w), Gunsmith.RateRange(s), Gunsmith.RateAccuracy(s), Gunsmith.RateControl(_w, s),
        Gunsmith.RateHandling(s), Gunsmith.RateMobility(_w, s), Gunsmith.RateMag(s), Gunsmith.RateReload(s)
    };

    static void Set(Image i, float from, float to)
    {
        var r = i.rectTransform;
        r.anchoredPosition = new Vector2(18f + 392f * from, r.anchoredPosition.y);
        r.sizeDelta = new Vector2(Mathf.Max(0f, 392f * (to - from)), r.sizeDelta.y);
        i.enabled = to - from > 0.001f;
    }

    static string Pct(float m) => (m >= 1f ? "+" : "") + ((m - 1f) * 100f).ToString("0") + "%";

    /// <summary>"RECOIL -12%  AIM TIME +8%" in green (better) and red (worse).</summary>
    public static string Effects(AttachmentData a)
    {
        var sb = new System.Text.StringBuilder();
        void Add(string n, float m, bool lowerIsBetter)
        {
            if (Mathf.Abs(m - 1f) < 0.01f) return;
            bool good = lowerIsBetter ? m < 1f : m > 1f;
            sb.Append(good ? "<color=#80C474>" : "<color=#D66252>").Append(n).Append(' ').Append(Pct(m)).Append("</color>   ");
        }
        Add("RECOIL", a.recoil, true);
        Add("HIP", a.hipSpread, true);
        Add("AIM SPREAD", a.adsSpread, true);
        Add("MOVE SPREAD", a.moveSpread, true);
        Add("AIM TIME", a.adsTime, true);
        Add("RANGE", a.range, false);
        Add("RELOAD", a.reload, true);
        if (a.magBonus != 0) sb.Append(a.magBonus > 0 ? "<color=#80C474>+" : "<color=#D66252>").Append(a.magBonus).Append(" ROUNDS</color>   ");
        if (a.zoom > 1f) sb.Append("ZOOM ").Append((60f / a.zoom).ToString("0.0")).Append("X   ");
        if (a.suppressed) sb.Append("SILENT   ");
        if (a.bipod) sb.Append("BIPOD   ");
        if (a.thermal) sb.Append("THERMAL   ");
        if (sb.Length == 0) sb.Append("<color=#6A7278>LOOKS ONLY</color>");
        return sb.ToString().TrimEnd();
    }

    void Strip()
    {
        if (Dialog.IsOpen || Popup.IsOpen) return;
        _work = new AttachmentData[Gunsmith.Slots];
        Paint();
    }

    void Save()
    {
        if (Dialog.IsOpen || Popup.IsOpen) return;
        Gunsmith.Save(_w, _work);
        if (ArmoryScreen.InMatch) InMatchArmory.Fit(_w, _work);         // in a match: on the gun in your hands now
        _saved = (AttachmentData[])_work.Clone();
        Paint();
        UiSound.Click();
    }

    bool Dirty()
    {
        for (int s = 0; s < Gunsmith.Slots; s++) if (_work[s] != _saved[s]) return true;
        return false;
    }

    public override void Back()
    {
        if (Dialog.IsOpen) return;
        if (!Dirty()) { Root.Pop(); return; }
        Dialog.Ask("SAVE THIS BUILD?", "You changed attachments on the " + (_w != null ? _w.displayName : "gun") + ".", "SAVE",
                   () => { Save(); Root.Pop(); }, "DISCARD", () => Root.Pop(), onBack: () => { });
    }

    protected override void Update()
    {
        base.Update();
        if (_booth == null) return;
        if (_view.texture != GunBooth.Texture) _view.texture = GunBooth.Texture;
        if (Dialog.IsOpen || Popup.IsOpen) return;
        var g = Gamepad.current;
        if (g != null)
        {
            Vector2 r = g.rightStick.ReadValue();
            if (r.sqrMagnitude > 0.03f) _booth.Spin(-r.x * 150f * Time.unscaledDeltaTime, -r.y * 80f * Time.unscaledDeltaTime);
            if (g.leftStickButton.isPressed) _booth.Zoom(Time.unscaledDeltaTime * 0.8f);
            if (g.rightStickButton.isPressed) _booth.Zoom(-Time.unscaledDeltaTime * 0.8f);
        }
    }
}

/// <summary>The mouse wheel over it zooms something.</summary>
public class WheelZoom : MonoBehaviour, UnityEngine.EventSystems.IScrollHandler
{
    public System.Action<float> zoom;
    public void OnScroll(UnityEngine.EventSystems.PointerEventData e) => zoom?.Invoke(e.scrollDelta.y);
}
