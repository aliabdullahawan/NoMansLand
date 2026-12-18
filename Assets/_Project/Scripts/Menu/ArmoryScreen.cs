using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// ARMORY, two tabs (LB / RB or Q / E):
//   SOLDIER: which soldier you play (any of the six, for either team, or AUTO = your team's own soldiers), shown turning
//     in the middle; your primary and sidearm with their real numbers and the attachments saved for them.
//   WEAPONS: every gun as a card, the picked one turning in 3D with its stats and build; EQUIP puts it in your loadout,
//     MODIFY opens the gunsmith (GunsmithScreen) for it.
// Everything is saved at once (PlayerPrefs "soldier", "primaryGun", "sidearmGun", "mods_<gun>").
public class ArmoryScreen : MenuScreen
{
    static readonly string[] Names = { "TACTICAL", "VANGUARD", "MARKSMAN", "H5 OPERATOR", "H5 OPERATOR (F)", "FINAL ECHO" };

    /// <summary>The soldier's name for the menus (-1 = AUTO).</summary>
    public static string SoldierName(int skin)
    {
        if (skin < 0) return "AUTO (TEAM KIT)";
        if (skin < Names.Length) return Names[skin];
        var cat = WeaponCatalog.I;
        var p = cat != null ? cat.SoldierAt(skin) : null;
        return p != null ? p.name.Replace("SOL_", "").ToUpperInvariant() : "SOLDIER " + (skin + 1);
    }

    /// <summary>The saved choices, read once at the start of the game.</summary>
    public static void LoadPrefs()
    {
        try
        {
            var cat = WeaponCatalog.I;
            int n = cat != null ? cat.SoldierCount : Names.Length;
            int s = PlayerPrefs.GetInt("soldier", -1);
            RoomSettings.Skin = s >= 0 && s < n ? s : -1;
        }
        catch { RoomSettings.Skin = -1; }
    }

    readonly List<Tile> _tiles = new List<Tile>();
    SoldierBooth _booth;
    RawImage _view;
    TextMeshProUGUI _name, _kit, _note;
    GunPanel _loadPanel, _viewPanel;
    W.Row _primary, _sidearm;
    bool _showSide;

    /// <summary>The tab the Armory opens on (0 soldier, 1 weapons).</summary>
    public static int StartTab;
    /// <summary>Opened in a match with [H] (InMatchArmory): only the WEAPONS tab, picks go to your soldier at once.</summary>
    public static bool InMatch => Mirror.NetworkClient.isConnected && MenuFlow.IsMap(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
    bool _match;
    W.Tabs _tabs;
    RectTransform _soldierPage, _weaponPage;
    // weapons tab
    W.Tabs _kind;
    RectTransform _gunList;
    readonly List<(Tile tile, WeaponData gun, int index)> _gunTiles = new List<(Tile, WeaponData, int)>();
    bool _wSide;
    WeaponData _viewGun;
    GunBooth _gunBooth;
    RawImage _gunView;
    TextMeshProUGUI _wName, _wLine, _wState;
    W.Btn _equip, _modify;

    protected override void Build()
    {
        _match = InMatch;
        if (_match) StartTab = 1;
        MenuStage.Show(MenuStage.View.Armory);
        Ui.Backdrop(Full, _match ? 0.86f : 0.94f);
        R.SetAsLastSibling();
        Ui.Header(R, "ARMORY", Back);
        _tabs = W.TabBar(R, new[] { "SOLDIER", "WEAPONS" }, 1276, 40, 548, 52);
        _tabs.onChange = ShowTab;
        var lb = Ui.At(Ui.Rect("LB", R), 1232, 50, 40, 32); lb.gameObject.AddComponent<PadOnly>().Set("<Gamepad>/leftShoulder", "Q");
        var rb = Ui.At(Ui.Rect("RB", R), 1830, 50, 40, 32); rb.gameObject.AddComponent<PadOnly>().Set("<Gamepad>/rightShoulder", "E");
        _soldierPage = Ui.At(Ui.Rect("SoldierPage", R), 0, 0, 1920, 1080);
        _weaponPage = Ui.At(Ui.Rect("WeaponPage", R), 0, 0, 1920, 1080);

        // ---- soldiers
        var left = Ui.Section(_soldierPage, "SOLDIER", 96, 120, 440, 800);
        int count = WeaponCatalog.I != null ? WeaponCatalog.I.SoldierCount : Names.Length;
        int red = WeaponCatalog.I != null && WeaponCatalog.I.team0Soldiers != null ? WeaponCatalog.I.team0Soldiers.Length : 3;
        for (int i = -1; i < count; i++)
        {
            int k = i;
            string sub = k < 0 ? "Your team's own soldiers: RED or BLUE kit." : (k < red ? "RED kit" : "BLUE kit") + ", playable on both teams.";
            var t = Tile.Make(left, SoldierName(k), sub, 14, 14 + (k + 1) * 102, 412, 94, () => PickSoldier(k), 24f, true);
            t.chosen = () => RoomSettings.Skin == k;
            _tiles.Add(t);
        }

        // ---- the soldier
        var mid = Ui.At(Ui.Rect("Preview", _soldierPage), 556, 120, 700, 800);
        var glow = Ui.Img(mid, new Color(0.16f, 0.17f, 0.16f, 0.5f), Art.Vignette, "Glow");
        Ui.Fill(glow.rectTransform);
        glow.color = new Color(0.25f, 0.24f, 0.2f, 0.35f);
        var floor = Ui.Img(mid, new Color(0f, 0f, 0f, 0.5f), Art.Disc, "Shadow");
        Ui.At(floor.rectTransform, 210, 668, 280, 54);
        _view = Ui.Fill(Ui.Rect("Soldier", mid)).gameObject.AddComponent<RawImage>();
        _view.color = Color.white;
        _view.gameObject.AddComponent<DragSpin>().spin = d => { if (_booth != null) _booth.Spin(-d * 0.45f); };
        W.Brackets(mid, Ui.A(Ui.Gold, 0.5f), 18f, 2f);
        _name = Ui.Label(mid, "", 46f, Ui.Bold, Ui.Text);
        _name.characterSpacing = 3f;
        Ui.At(_name.rectTransform, 30, 702, 640, 56);
        _kit = Ui.Label(mid, "", 19f, Ui.Medium, Ui.Text2);
        _kit.characterSpacing = 2f;
        Ui.At(_kit.rectTransform, 32, 752, 640, 28);
        var turn = Ui.Label(mid, "", 17f, Ui.Medium, Ui.Text3, TextAlignmentOptions.TopRight);
        turn.characterSpacing = 2f;
        Ui.At(turn.rectTransform, 300, 22, 376, 26);
        turn.gameObject.AddComponent<Ticker>().tick = () => turn.text = GameInput.UsingPad ? "RIGHT STICK  TURN" : "DRAG  TURN";

        // ---- loadout
        var right = Ui.Section(_soldierPage, "LOADOUT", 1276, 120, 548, 800);
        var cat = WeaponCatalog.I;
        _primary = W.Choice(Ui.At(Ui.Rect("PrimaryRow", right), 12, 12, 524, 48), "Primary",
            () => GunNames(cat != null ? cat.primaries : null), () => RoomSettings.PrimaryIndex, v => SetGun(false, v), 0.3f, true);
        Ui.Fill(_primary.rt);
        _sidearm = W.Choice(Ui.At(Ui.Rect("SidearmRow", right), 12, 64, 524, 48), "Sidearm",
            () => GunNames(cat != null ? cat.sidearms : null), () => RoomSettings.SidearmIndex, v => SetGun(true, v), 0.3f, true);
        Ui.Fill(_sidearm.rt);
        _primary.sel.onSelected += () => { _showSide = false; ShowGun(); };
        _sidearm.sel.onSelected += () => { _showSide = true; ShowGun(); };

        _loadPanel = new GunPanel(right, 124);
        _note = Ui.Label(right, "", 16f, Ui.Regular, Ui.Text3, TextAlignmentOptions.TopLeft);
        _note.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_note.rectTransform, 16, 718, 516, 44);
        _note.gameObject.AddComponent<Ticker>().tick = () =>
            _note.text = "Change attachments in the WEAPONS tab (MODIFY), or in a match in the armory (" + GameInput.Prompt(Act.WeaponMenu).ToUpperInvariant() + ", in the first seconds after you die). Your build is kept for each gun.";

        W.HintBar(R, 4).Add("<Keyboard>/escape", "<Gamepad>/buttonEast", "BACK")
                       .Add("<Keyboard>/f", "<Gamepad>/rightStickPress", "FACE FRONT", () => { if (_booth != null) _booth.Face(); });

        // keys and controller: soldier list | loadout rows
        var sels = new List<Selectable>();
        foreach (var t in _tiles) sels.Add(t.sel);
        Nav.Column(sels);
        foreach (var s in sels) Nav.Set(s, right: _primary.sel);
        Nav.Column(new List<Selectable> { _primary.sel, _sidearm.sel });
        Nav.Set(_primary.sel, left: sels[Mathf.Clamp(RoomSettings.Skin + 1, 0, sels.Count - 1)]);
        Nav.Set(_sidearm.sel, left: sels[Mathf.Clamp(RoomSettings.Skin + 1, 0, sels.Count - 1)]);

        BuildWeapons();
        _tabs.Set(Mathf.Clamp(StartTab, 0, 1), false);
        StartTab = 0;
        if (_match)
        {
            // in a match: no soldier change (your body is in the world); the game goes on behind this screen
            _tabs.rt.gameObject.SetActive(false); lb.gameObject.SetActive(false); rb.gameObject.SetActive(false);
            var live = Ui.Label(R, "", 18f, Ui.Medium, Ui.Warn, TextAlignmentOptions.MidlineRight);
            live.characterSpacing = 2f;
            Ui.At(live.rectTransform, 1100, 50, 724, 32);
            live.gameObject.AddComponent<Ticker>().tick = () => live.text = InMatchArmory.StatusText;
        }
        ShowTab(_tabs.Current);
    }

    static string[] GunNames(WeaponData[] list)
    {
        if (list == null || list.Length == 0) return new[] { "-" };
        var r = new string[list.Length];
        for (int i = 0; i < r.Length; i++) r[i] = list[i] != null ? list[i].displayName.ToUpperInvariant() : "-";
        return r;
    }

    protected override Selectable First => _tiles.Count > 0 ? _tiles[Mathf.Clamp(RoomSettings.Skin + 1, 0, _tiles.Count - 1)].sel : null;

    void PickSoldier(int k)
    {
        RoomSettings.Skin = k;
        try { PlayerPrefs.SetInt("soldier", k); PlayerPrefs.Save(); } catch { }
        MenuStage.SoldierChanged();
        Refresh();
    }

    void SetGun(bool side, int v)
    {
        var cat = WeaponCatalog.I;
        var list = cat == null ? null : side ? cat.sidearms : cat.primaries;
        if (list == null || v < 0 || v >= list.Length) return;
        if (side) { RoomSettings.SidearmIndex = v; try { PlayerPrefs.SetInt("sidearmGun", v); } catch { } }
        else { RoomSettings.PrimaryIndex = v; try { PlayerPrefs.SetInt("primaryGun", v); } catch { } }
        if (_match) InMatchArmory.Equip(side, v);
        try { PlayerPrefs.Save(); } catch { }
        _showSide = side;
        MenuStage.SoldierChanged();
        Refresh();
    }

    void Refresh()
    {
        foreach (var t in _tiles) t.Paint();
        _primary.Paint(); _sidearm.Paint();
        int skin = RoomSettings.Skin;
        _name.text = SoldierName(skin);
        var cat = WeaponCatalog.I;
        int red = cat != null && cat.team0Soldiers != null ? cat.team0Soldiers.Length : 3;
        _kit.text = skin < 0 ? (RoomSettings.PreferredTeam == 0 ? "SHOWN: RED KIT" : "SHOWN: BLUE KIT") + "  •  CHANGES WITH YOUR TEAM"
                             : (skin < red ? "RED KIT" : "BLUE KIT") + "  •  PLAYS ON BOTH TEAMS";
        if (_booth != null) _booth.Show(skin, RoomSettings.PreferredTeam, Gun(false));
        ShowGun();
        PaintWeapons();
    }

    static WeaponData Gun(bool side)
    {
        var cat = WeaponCatalog.I;
        var list = cat == null ? null : side ? cat.sidearms : cat.primaries;
        if (list == null || list.Length == 0) return null;
        return list[Mathf.Clamp(side ? RoomSettings.SidearmIndex : RoomSettings.PrimaryIndex, 0, list.Length - 1)];
    }

    void ShowGun() => _loadPanel.Show(Gun(_showSide));

    public static string ModeName(WeaponData w) => w.fireMode == FireMode.Auto ? "AUTO" : w.fireMode == FireMode.Semi ? "SEMI" : "BOLT";

    public static string ClassName(WeaponClass c)
    {
        switch (c)
        {
            case WeaponClass.AR: return "ASSAULT RIFLE";
            case WeaponClass.SMG: return "SMG";
            case WeaponClass.LMG: return "LIGHT MACHINE GUN";
            case WeaponClass.SR: return "SNIPER RIFLE";
            case WeaponClass.MR: return "MARKSMAN RIFLE";
            case WeaponClass.Shotgun: return "SHOTGUN";
            case WeaponClass.Pistol: return "PISTOL";
            case WeaponClass.OldRifle: return "BOLT RIFLE";
            case WeaponClass.Launcher: return "LAUNCHER";
        }
        return c.ToString().ToUpperInvariant();
    }

    protected override void Update()
    {
        base.Update();
        if (Dialog.IsOpen || Popup.IsOpen || W.Typing || Root.Top != this) return;
        var kb = Keyboard.current; var gp = Gamepad.current;
        if (!_match && ((gp != null && gp.leftShoulder.wasPressedThisFrame) || (kb != null && kb.qKey.wasPressedThisFrame))) { _tabs.Step(-1); return; }
        if (!_match && ((gp != null && gp.rightShoulder.wasPressedThisFrame) || (kb != null && kb.eKey.wasPressedThisFrame))) { _tabs.Step(1); return; }
        if (_tabs.Current == 1)
        {
            if (_gunView != null && _gunView.texture != GunBooth.Texture) _gunView.texture = GunBooth.Texture;
            if (gp != null)
            {
                if (gp.leftTrigger.wasPressedThisFrame) _kind.Step(-1);
                else if (gp.rightTrigger.wasPressedThisFrame) _kind.Step(1);
                Vector2 r = gp.rightStick.ReadValue();
                if (_gunBooth != null && r.sqrMagnitude > 0.03f) _gunBooth.Spin(-r.x * 150f * Time.unscaledDeltaTime, -r.y * 80f * Time.unscaledDeltaTime);
                if (_gunBooth != null && gp.rightStickButton.wasPressedThisFrame) _gunBooth.Face();
            }
            if (_gunBooth != null && kb != null && kb.fKey.wasPressedThisFrame) _gunBooth.Face();
            return;
        }
        if (_booth == null) return;
        if (_view.texture != SoldierBooth.Texture) _view.texture = SoldierBooth.Texture;
        var g = Gamepad.current;
        if (g != null)
        {
            float x = g.rightStick.ReadValue().x;
            if (Mathf.Abs(x) > 0.15f) _booth.Spin(-x * 160f * Time.unscaledDeltaTime);
            if (g.rightStickButton.wasPressedThisFrame) _booth.Face();
        }
        var k = Keyboard.current;
        if (k != null && k.fKey.wasPressedThisFrame && !W.Typing) _booth.Face();
    }

    public override void Show()
    {
        base.Show();
        MenuStage.Show(MenuStage.View.Armory);
        if (_tabs != null) ShowTab(_tabs.Current);      // back from the gunsmith: the build may have changed
    }
    public override void Close() { SoldierBooth.Close(); GunBooth.Close(); MenuStage.Show(MenuStage.View.Main); base.Close(); }
    void OnDestroy() { SoldierBooth.Close(); GunBooth.Close(); }

    // ---------------------------------------------------------------- tabs
    void ShowTab(int i)
    {
        bool weapons = i == 1;
        _soldierPage.gameObject.SetActive(!weapons);
        _weaponPage.gameObject.SetActive(weapons);
        // only the booth on show draws
        if (weapons)
        {
            SoldierBooth.Close(); _booth = null;
            _gunBooth = GunBooth.Open(700, 560);
            _gunView.texture = GunBooth.Texture;
            if (_viewGun == null) _viewGun = Gun(_wSide);
            FillGuns();
            ViewGun(_viewGun);
            var t = _gunTiles.Find(x => x.gun == _viewGun);
            Focus(t.tile != null ? t.tile.sel.gameObject : _equip.sel.gameObject);
        }
        else
        {
            GunBooth.Close(); _gunBooth = null;
            _booth = SoldierBooth.Open(700, 800);
            _view.texture = SoldierBooth.Texture;
            Refresh();
            Focus(First != null ? First.gameObject : null);
        }
    }

    // ---------------------------------------------------------------- WEAPONS tab
    void BuildWeapons()
    {
        var P = _weaponPage;
        var left = Ui.Section(P, "WEAPONS", 96, 120, 440, 800);
        _kind = W.TabBar(left, new[] { "PRIMARY", "SIDEARM" }, 14, 10, 412, 40, true);
        _kind.onChange = k => { _wSide = k == 1; _viewGun = Gun(_wSide); FillGuns(); ViewGun(_viewGun); if (_gunTiles.Count > 0) Focus(_gunTiles.Find(x => x.gun == _viewGun).tile?.sel.gameObject ?? _gunTiles[0].tile.sel.gameObject); };
        _kind.Set(0, false);
        var holder = Ui.At(Ui.Rect("Guns", left), 0, 58, 440, 740);
        _gunList = Ui.List(holder, 10f, 6f);

        var mid = Ui.At(Ui.Rect("GunView", P), 556, 120, 700, 800);
        Ui.Fill(Ui.Img(mid, new Color32(12, 15, 18, 236), null, "Bg").rectTransform);
        var glow = Ui.Img(mid, new Color(0.25f, 0.24f, 0.2f, 0.32f), Art.Vignette, "Glow");
        Ui.At(glow.rectTransform, 0, 0, 700, 560);
        _gunView = Ui.At(Ui.Rect("Gun", mid), 0, 0, 700, 560).gameObject.AddComponent<RawImage>();
        _gunView.gameObject.AddComponent<DragSpin>().spin = d => { if (_gunBooth != null) _gunBooth.Spin(-d * 0.4f); };
        _gunView.gameObject.AddComponent<WheelZoom>().zoom = d => { if (_gunBooth != null) _gunBooth.Zoom(-d * 0.08f); };
        W.Brackets(mid, Ui.A(Ui.Gold, 0.5f), 18f, 2f);
        var turn = Ui.Label(mid, "", 16f, Ui.Medium, Ui.Text3, TextAlignmentOptions.TopRight);
        turn.characterSpacing = 2f;
        Ui.At(turn.rectTransform, 300, 20, 380, 24);
        turn.gameObject.AddComponent<Ticker>().tick = () => turn.text = GameInput.UsingPad ? "RIGHT STICK  TURN" : "DRAG  TURN   •   WHEEL  ZOOM";
        Ui.At(Ui.Img(mid, Ui.LineSoft, null, "Rule").rectTransform, 24, 566, 652, 1);
        _wName = Ui.Label(mid, "", 44f, Ui.Bold, Ui.Text);
        _wName.characterSpacing = 3f;
        Ui.At(_wName.rectTransform, 24, 580, 652, 54);
        _wLine = Ui.Label(mid, "", 19f, Ui.Medium, Ui.Text2);
        _wLine.characterSpacing = 2f;
        Ui.At(_wLine.rectTransform, 26, 632, 652, 28);
        _wState = Ui.Label(mid, "", 18f, Ui.Semi, Ui.Gold);
        _wState.characterSpacing = 2f;
        Ui.At(_wState.rectTransform, 26, 664, 652, 26);
        _equip = W.Button(mid, "EQUIP", Equip);
        Ui.At(_equip.rt, 24, 718, 316, 56);
        _modify = W.Button(mid, "MODIFY", Modify, true);
        Ui.At(_modify.rt, 360, 718, 316, 56);

        var right = Ui.Section(P, "STATS & BUILD", 1276, 120, 548, 800);
        _viewPanel = new GunPanel(right, 12);
        var note = Ui.Label(right, "MODIFY: fit optics, muzzles, grips, lasers, lights, magazines and stocks. The build is kept for this gun in every match.", 16f, Ui.Regular, Ui.Text3, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(note.rectTransform, 16, 610, 516, 60);
    }

    static readonly WeaponClass[] ClassOrder = { WeaponClass.AR, WeaponClass.SMG, WeaponClass.LMG, WeaponClass.MR, WeaponClass.SR, WeaponClass.Shotgun, WeaponClass.OldRifle, WeaponClass.Launcher, WeaponClass.Pistol };

    static string Plural(WeaponClass c)
    {
        switch (c)
        {
            case WeaponClass.AR: return "ASSAULT RIFLES";
            case WeaponClass.SMG: return "SUBMACHINE GUNS";
            case WeaponClass.LMG: return "LIGHT MACHINE GUNS";
            case WeaponClass.MR: return "MARKSMAN RIFLES";
            case WeaponClass.SR: return "SNIPER RIFLES";
            case WeaponClass.Shotgun: return "SHOTGUNS";
            case WeaponClass.OldRifle: return "BOLT RIFLES";
            case WeaponClass.Launcher: return "LAUNCHERS";
            case WeaponClass.Pistol: return "PISTOLS";
        }
        return c.ToString().ToUpperInvariant();
    }

    // the cards: one heading per class, then the guns of that class
    void FillGuns()
    {
        foreach (Transform c in _gunList) Destroy(c.gameObject);
        _gunTiles.Clear();
        var cat = WeaponCatalog.I;
        var list = cat == null ? null : _wSide ? cat.sidearms : cat.primaries;
        if (list == null) return;
        foreach (var cls in ClassOrder)
        {
            bool head = false;
            for (int i = 0; i < list.Length; i++)
            {
                var w = list[i];
                if (w == null || w.weaponClass != cls) continue;
                if (!head) { W.Heading(_gunList, Plural(cls), _gunTiles.Count == 0 ? 2f : 12f); head = true; }
                int idx = i;
                var t = Tile.Make(_gunList, w.displayName.ToUpperInvariant(), "", 0, 0, 420, 78, () => { ViewGun(w); Focus(_equip.sel.gameObject); }, 23f);
                Ui.Height(t.rt, 78);
                Ui.At(t.title.rectTransform, 14, 10, 230, 30);
                t.sub = Ui.Label(t.rt, "", 16f, Ui.Medium, Ui.Text2, TextAlignmentOptions.TopLeft);
                Ui.At(t.sub.rectTransform, 14, 42, 230, 26);
                var pic = Ui.Img(t.rt, Color.white, w.hudIcon, "Pic");
                pic.preserveAspect = true; pic.raycastTarget = false;
                Ui.At(pic.rectTransform, 250, 8, 158, 62);
                pic.enabled = w.hudIcon != null;
                t.chosen = () => _viewGun == w;
                t.sel.onSelected += () => ViewGun(w);
                _gunTiles.Add((t, w, idx));
            }
        }
        var sels = new List<Selectable>();
        foreach (var g in _gunTiles) sels.Add(g.tile.sel);
        Nav.Column(sels);
        foreach (var s in sels) Nav.Set(s, right: _equip.sel);
        PaintWeapons();
    }

    void ViewGun(WeaponData w)
    {
        if (w == null) return;
        _viewGun = w;
        _wName.text = w.displayName.ToUpperInvariant();
        _wLine.text = ClassName(w.weaponClass) + "  •  " + ModeName(w) + "  •  " + Mathf.RoundToInt(w.rpm) + " RPM  •  " + w.magSize + " ROUNDS";
        _viewPanel.Show(w);
        if (_gunBooth != null) _gunBooth.Show(w, Gunsmith.Parse(Gunsmith.LoadSaved(w)));
        PaintWeapons();
    }

    int EquippedIndex(bool side) => side ? RoomSettings.SidearmIndex : RoomSettings.PrimaryIndex;

    void PaintWeapons()
    {
        if (_weaponPage == null || !_weaponPage.gameObject.activeSelf) return;
        foreach (var g in _gunTiles)
        {
            bool eq = g.index == EquippedIndex(_wSide);
            int n = 0;
            foreach (var a in Gunsmith.Parse(Gunsmith.LoadSaved(g.gun)) ?? new AttachmentData[0]) if (a != null) n++;
            g.tile.sub.text = (eq ? "<color=#D0BA80>EQUIPPED</color>   " : "") + (n > 0 ? n + (n == 1 ? " ATTACHMENT" : " ATTACHMENTS") : "<color=#6A7278>STOCK</color>");
            g.tile.Paint();
        }
        var v = _gunTiles.Find(x => x.gun == _viewGun);
        bool on = v.tile != null && v.index == EquippedIndex(_wSide);
        _wState.text = on ? (_wSide ? "EQUIPPED AS SIDEARM" : "EQUIPPED AS PRIMARY") : "";
        _equip.text.text = on ? "EQUIPPED" : "EQUIP";
        var en = _equip.sel.navigation; en.mode = Navigation.Mode.Explicit; en.selectOnRight = _modify.sel;
        en.selectOnLeft = v.tile != null ? v.tile.sel : null; _equip.sel.navigation = en;
        var mn = _modify.sel.navigation; mn.mode = Navigation.Mode.Explicit; mn.selectOnLeft = _equip.sel; _modify.sel.navigation = mn;
    }

    void Equip()
    {
        var v = _gunTiles.Find(x => x.gun == _viewGun);
        if (v.tile == null) return;
        SetGun(_wSide, v.index);
        PaintWeapons();
    }

    void Modify()
    {
        if (_viewGun == null) return;
        GunsmithScreen.Gun = _viewGun;
        Root.Push<GunsmithScreen>();
    }
}

/// <summary>A gun's picture, name, numbers and saved attachments (Armory: loadout and weapons tab).</summary>
public class GunPanel
{
    static readonly string[] StatNames = { "DAMAGE", "FIRE RATE", "RANGE", "ACCURACY", "CONTROL", "HANDLING", "MOBILITY" };
    readonly TextMeshProUGUI _name, _line;
    readonly Image _pic;
    readonly List<(Image bar, TextMeshProUGUI val)> _stats = new List<(Image, TextMeshProUGUI)>();
    readonly List<TextMeshProUGUI> _mods = new List<TextMeshProUGUI>();

    public GunPanel(RectTransform right, float y0)
    {
        var card = Ui.At(Ui.Rect("Card", right), 12, y0, 524, 168);
        Ui.Fill(Ui.Img(card, new Color32(14, 18, 21, 220), null, "Bg").rectTransform);
        Ui.Frame(card, Ui.LineSoft);
        _pic = Ui.Img(card, Color.white, null, "Gun");
        _pic.preserveAspect = true;
        Ui.At(_pic.rectTransform, 20, 8, 484, 110);
        _name = Ui.Label(card, "", 26f, Ui.Semi, Ui.Text);
        Ui.At(_name.rectTransform, 16, 118, 300, 30);
        _line = Ui.Label(card, "", 17f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
        _line.characterSpacing = 1.5f;
        Ui.At(_line.rectTransform, 220, 118, 290, 30);

        float top = y0 + 180;
        for (int i = 0; i < StatNames.Length + 2; i++)
        {
            float y = top + i * 29;
            var l = Ui.Label(right, i < StatNames.Length ? StatNames[i] : i == StatNames.Length ? "MAGAZINE" : "RELOAD", 18f, Ui.Medium, Ui.Text2);
            l.characterSpacing = 2f;
            Ui.At(l.rectTransform, 16, y, 150, 26);
            Image bar = null;
            if (i < StatNames.Length)
            {
                var track = Ui.Img(right, new Color32(44, 51, 57, 255), null, "Track");
                Ui.At(track.rectTransform, 170, y + 11, 280, 5);
                bar = Ui.Img(right, Ui.Gold, null, "Bar");
                Ui.At(bar.rectTransform, 170, y + 11, 280, 5);
                bar.type = Image.Type.Filled; bar.fillMethod = Image.FillMethod.Horizontal; bar.sprite = Art.White;
            }
            var v = Ui.Label(right, "", 18f, Ui.Semi, Ui.Text, TextAlignmentOptions.MidlineRight);
            Ui.At(v.rectTransform, i < StatNames.Length ? 456 : 170, y, i < StatNames.Length ? 76 : 362, 26);
            _stats.Add((bar, v));
        }
        float my = top + 270;
        var mh = Ui.Label(right, "ATTACHMENTS", 16f, Ui.Semi, Ui.Text3);
        mh.characterSpacing = 2.5f;
        Ui.At(mh.rectTransform, 16, my, 300, 22);
        Ui.At(Ui.Img(right, Ui.LineSoft, null, "Rule").rectTransform, 16, my + 24, 516, 1);
        for (int i = 0; i < Gunsmith.Slots; i++)
        {
            float x = 16 + (i % 2) * 262, y = my + 32 + (i / 2) * 26;
            var t = Ui.Label(right, "", 17f, Ui.Regular, Ui.Text2);
            Ui.At(t.rectTransform, x, y, 254, 24);
            _mods.Add(t);
        }
    }

    public void Show(WeaponData w)
    {
        if (w == null) { _name.text = "-"; return; }
        _pic.sprite = w.hudIcon;
        _pic.enabled = w.hudIcon != null;
        _name.text = w.displayName.ToUpperInvariant();
        _line.text = ArmoryScreen.ClassName(w.weaponClass) + "  •  " + ArmoryScreen.ModeName(w) + "  •  " + Mathf.RoundToInt(w.rpm) + " RPM";
        var mods = Gunsmith.Parse(Gunsmith.LoadSaved(w));
        var s = Gunsmith.Compute(w, mods);
        float[] v =
        {
            Gunsmith.RateDamage(w), Gunsmith.RateFireRate(w), Gunsmith.RateRange(s), Gunsmith.RateAccuracy(s),
            Gunsmith.RateControl(w, s), Gunsmith.RateHandling(s), Gunsmith.RateMobility(w, s)
        };
        for (int i = 0; i < v.Length; i++)
        {
            _stats[i].bar.fillAmount = v[i];
            _stats[i].val.text = Mathf.RoundToInt(v[i] * 100f).ToString();
        }
        _stats[v.Length].val.text = s.magSize + " ROUNDS";
        _stats[v.Length + 1].val.text = s.reloadTime.ToString("0.0") + " S";
        for (int i = 0; i < _mods.Count; i++)
        {
            var a = mods != null && i < mods.Length ? mods[i] : null;
            string slot = ((AttachSlot)i).ToString().ToUpperInvariant();
            _mods[i].text = "<color=#6A7278>" + slot + "</color>  " + (a != null && a.Fits(w) ? a.displayName.ToUpperInvariant() : "<color=#4E565C>NONE</color>");
        }
    }
}

/// <summary>Drag across it with the mouse (or a finger) to turn something.</summary>
public class DragSpin : MonoBehaviour, IDragHandler, IBeginDragHandler
{
    public System.Action<float> spin;
    public void OnBeginDrag(PointerEventData e) { }
    public void OnDrag(PointerEventData e) => spin?.Invoke(e.delta.x);
}
