using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// PLAY (reference: the custom room setup picture). Three pages:
//   CREATE ROOM   - game mode | map, sector, time of day, fog | players, bots, limits; room name, password, network
//   ROOM BROWSER  - the online rooms (Epic Online Services), join one or join by room ID
//   LAN / DIRECT  - join a room on this network by address; how to host one
// The host opens it again from the waiting room ("ROOM SETTINGS"): then it changes the room instead of making one.
public class PlayScreen : MenuScreen
{
    /// <summary>Opened by the host from the waiting room: change the room instead of creating one.</summary>
    public static bool EditMode;
    static int _lastTab;
    static bool _lan;

    W.Tabs _tabs;
    RectTransform _page;
    readonly List<Tile> _tiles = new List<Tile>();
    readonly List<W.Row> _rows = new List<W.Row>();
    float _repaint;
    bool _edit;
    int _builtMode = -1;

    // create page parts
    RawImage _photo; RectTransform _boxes; TextMeshProUGUI _mapTitle, _mapInfo;
    RectTransform _rules; W.Btn _create;
    TMP_InputField _roomName, _password;
    readonly List<Selectable> _modeSel = new List<Selectable>(), _sectorSel = new List<Selectable>(), _skySel = new List<Selectable>(), _ruleSel = new List<Selectable>();
    Selectable _mapRow, _fogRow, _netBtn, _cancel;

    // browser page parts
    RectTransform _roomList; TextMeshProUGUI _browserInfo; TMP_InputField _joinId; float _nextFind;
    int _shownVersion = -1;

    // LAN page
    TMP_InputField _lanAddr, _lanPort, _lanPass;

    protected override void Build()
    {
        _edit = EditMode;
        EditMode = false;
        Ui.Backdrop(Full, MenuStage.Has3D ? 0.86f : 0.93f);
        R.SetAsLastSibling();
        Ui.Header(R, _edit ? "ROOM SETTINGS" : "PLAY", Back);
        var status = Ui.Label(R, "", 18f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
        status.characterSpacing = 2f;
        Ui.At(status.rectTransform, 1224, 40, 600, 26);
        status.gameObject.AddComponent<Ticker>().tick = () => status.text = Lobby.Online
            ? "<color=#80C474>•</color>  ONLINE SERVICES: SIGNED IN" : "<color=#D9A55A>•</color>  OFFLINE: LAN / DIRECT ONLY";
        if (_edit) { BuildCreate(); return; }
        _tabs = W.TabBar(R, new[] { "CREATE ROOM", "ROOM BROWSER", "LAN / DIRECT" }, 96, 104, 1728, 56);
        _tabs.onChange = Page;
        _tabs.Set(Mathf.Clamp(_lastTab, 0, 2));
        Lobby.Listed += OnListed;
    }

    void OnDestroy() => Lobby.Listed -= OnListed;
    void OnListed() => _shownVersion = -1;

    void Page(int k)
    {
        _lastTab = k;
        if (_page != null) Destroy(_page.gameObject);
        _tiles.Clear(); _rows.Clear();
        _modeSel.Clear(); _sectorSel.Clear(); _skySel.Clear(); _ruleSel.Clear();
        _photo = null; _roomList = null; _create = null;
        if (k == 0) BuildCreate();
        else if (k == 1) BuildBrowser();
        else BuildLan();
        Focus(null);
    }

    RectTransform NewPage()
    {
        _page = Ui.Fill(Ui.Rect("Page", R));
        return _page;
    }

    // ================================================================= CREATE ROOM
    static readonly string[] ModeTitles = { "TEAM DEATHMATCH", "DEATHMATCH  (FREE-FOR-ALL)", "CAPTURE  (POINTS)", "WARFARE  (SECTOR ATTACK)" };
    static readonly string[] ModeShort = { "TEAM DEATHMATCH", "DEATHMATCH", "CAPTURE", "WARFARE" };
    static readonly string[] ModeSizes = { "5 v 5, 8 v 8 or 10 v 10 in one sector.", "10, 16 or 20 players in one sector.", "10, 20 or 32 players; one sector or the whole island.", "10, 20 or 32 players on the whole island." };

    int ModeIndex => Mathf.Max(0, System.Array.IndexOf(RoomSettings.ModeNames, RoomSettings.Mode));
    bool MainMap => RoomSettings.MapIndex == 0;

    void BuildCreate()
    {
        var p = NewPage();
        float top = _edit ? 120 : 186, h = _edit ? 820 : 760;
        // 1: game mode
        var c1 = Ui.Section(p, "SELECT GAME MODE", 96, top, 520, h);
        for (int i = 0; i < 4; i++)
        {
            int m = i;
            var t = Tile.Make(c1, ModeTitles[i], RoomSettings.ModeHelp[i] + "\n<color=#8A949B>" + ModeSizes[i] + "</color>", 14, 14 + i * 168, 492, 156,
                              () => SetMode(m), 23f, true);
            t.chosen = () => ModeIndex == m;
            t.enabled = () => MainMap || m < 2;
            _tiles.Add(t); _modeSel.Add(t.sel);
        }
        Connector(p, 616, top + 300);
        Connector(p, 1280, top + 300);

        // 2: map and sector
        var c2 = Ui.Section(p, "MAP, SECTOR & SKY", 660, top, 620, h);
        var mapList = Ui.At(Ui.Rect("MapRow", c2), 14, 10, 592, 46);
        var mr = W.Choice(mapList, "Map", () => UpperAll(RoomSettings.MapNames), () => RoomSettings.MapIndex, v => { RoomSettings.MapIndex = v; Changed(); }, 0.3f, true);
        Ui.Fill(mr.rt);
        _rows.Add(mr); _mapRow = mr.sel;

        var pbox = Ui.At(Ui.Rect("Photo", c2), 14, 66, 270, 270);
        _photo = pbox.gameObject.AddComponent<RawImage>();
        _photo.raycastTarget = false;
        Ui.Frame(pbox, Ui.GoldDim);
        _boxes = Ui.Fill(Ui.Rect("Boxes", pbox));
        _mapTitle = Ui.Label(c2, "", 26f, Ui.Semi, Ui.Text, TextAlignmentOptions.TopLeft);
        _mapTitle.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_mapTitle.rectTransform, 300, 66, 306, 64);
        _mapInfo = Ui.Label(c2, "", 18f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
        _mapInfo.textWrappingMode = TextWrappingModes.Normal; _mapInfo.lineSpacing = 6f;
        Ui.At(_mapInfo.rectTransform, 300, 132, 306, 204);

        Small(c2, "SECTOR", 14, 350);
        var names = new List<string>(MapSector.Names) { MapSector.RandomSector, MapSector.FullMap };
        for (int i = 0; i < names.Count; i++)
        {
            string n = names[i];
            int s = i < MapSector.Names.Length ? i : -1;
            float x = 14 + (i % 4) * 149, y = 374 + (i / 4) * 62;
            var t = Tile.Make(c2, n.ToUpperInvariant(), null, x, y, 143, 56, () => { RoomSettings.Sector = n; Changed(); }, 17f);
            // a small cut of the photo behind the name
            if (s >= 0 || n == MapSector.FullMap)
            {
                var th = Ui.Fill(Ui.Rect("Thumb", t.rt), 2, 2, 2, 2);
                var ri = th.gameObject.AddComponent<RawImage>(); ri.raycastTarget = false; ri.color = new Color(1, 1, 1, 0.55f);
                SectorPhoto.Apply(ri, SectorPhoto.View(s, 139f / 52f));
                th.SetSiblingIndex(0);
            }
            t.title.rectTransform.anchorMin = new Vector2(0, 0); t.title.rectTransform.anchorMax = new Vector2(1, 0);
            t.title.rectTransform.pivot = new Vector2(0.5f, 0); t.title.rectTransform.anchoredPosition = new Vector2(0, 2); t.title.rectTransform.sizeDelta = new Vector2(-12, 22);
            t.title.alignment = TextAlignmentOptions.BottomLeft;
            t.title.outlineWidth = 0.2f; t.title.outlineColor = new Color32(0, 0, 0, 200);
            t.chosen = () => RoomSettings.Sector == n;
            t.enabled = () => SectorAllowed(n);
            _tiles.Add(t); _sectorSel.Add(t.sel);
        }

        Small(c2, "TIME OF DAY", 14, 506);
        for (int i = 0; i < TimeOfDayApplier.Names.Length; i++)
        {
            string n = TimeOfDayApplier.Names[i];
            var t = Tile.Make(c2, n.ToUpperInvariant(), null, 14 + (i % 4) * 149, 530 + (i / 4) * 42, 143, 36, () => { RoomSettings.TimeOfDay = n; Changed(); }, 17f);
            t.title.alignment = TextAlignmentOptions.Center; Ui.Fill(t.title.rectTransform);
            t.chosen = () => string.Equals(RoomSettings.TimeOfDay, n, System.StringComparison.OrdinalIgnoreCase);
            _tiles.Add(t); _skySel.Add(t.sel);
        }
        var fogHolder = Ui.At(Ui.Rect("FogRow", c2), 14, 622, 592, 46);
        var fr = W.Slider(fogHolder, "Fog", () => RoomSettings.Fog, v => { RoomSettings.Fog = Mathf.RoundToInt(v); try { PlayerPrefs.SetInt("fog", RoomSettings.Fog); } catch { } Changed(false); },
                          0f, 100f, 5f, v => v <= 0 ? "CLEAR" : v >= 70 ? Mathf.RoundToInt(v) + "%  THICK" : Mathf.RoundToInt(v) + "%", 0.3f);
        Ui.Fill(fr.rt);
        _rows.Add(fr); _fogRow = fr.sel;

        // 3: match parameters
        var c3 = Ui.Section(p, "MATCH PARAMETERS & BOTS", 1324, top, 500, h);
        _rules = c3;
        BuildRules();

        // bottom bar
        float by = _edit ? 966 : 966;
        Small(p, "ROOM NAME", 96, by - 4);
        var nameBox = Ui.At(Ui.Rect("RoomName", p), 96, by + 18, 380, 48);
        _roomName = W.Field(nameBox, "My Room", 24);
        _roomName.text = RoomSettings.RoomName;
        _roomName.onEndEdit.AddListener(v => { RoomSettings.RoomName = string.IsNullOrWhiteSpace(v) ? "My Room" : v.Trim(); });
        Small(p, "PASSWORD (EMPTY = OPEN ROOM)", 496, by - 4);
        var passBox = Ui.At(Ui.Rect("Password", p), 496, by + 18, 300, 48);
        _password = W.Field(passBox, "No password", 32, true);
        _password.text = RoomSettings.Password ?? "";
        _password.onEndEdit.AddListener(v => RoomSettings.Password = v ?? "");
        if (!_edit)
        {
            Small(p, "NETWORK", 816, by - 4);
            var nb = W.Button(p, "", null, false, 19f);
            Ui.At(nb.rt, 816, by + 18, 300, 48);
            nb.sel.onClick = () => { _lan = !_lan; nb.Label = NetLabel(); };
            nb.sel.onStep = d => { _lan = !_lan; nb.Label = NetLabel(); };
            nb.Label = NetLabel();
            _netBtn = nb.sel;
        }
        var cancel = W.Button(p, _edit ? "BACK" : "CANCEL", Back);
        Ui.At(cancel.rt, 1290, by + 18, 220, 48);
        _cancel = cancel.sel;
        _create = W.Button(p, _edit ? "APPLY CHANGES" : "CREATE ROOM  [ENTER]", Create, true, 21f);
        Ui.At(_create.rt, 1530, by + 18, 294, 48);
        NoticeScreen.Filled(_create);
        Wire();
        Changed(false);
    }

    static string NetLabel() => _lan ? "LAN  (THIS NETWORK)" : "ONLINE  (EPIC)";
    static string[] UpperAll(string[] a) { var r = new string[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i].ToUpperInvariant(); return r; }

    void Small(RectTransform parent, string text, float x, float y)
    {
        var t = Ui.Label(parent, text, 16f, Ui.Semi, Ui.Text3);
        t.characterSpacing = 2.5f;
        Ui.At(t.rectTransform, x, y, 500, 22);
    }

    void Connector(RectTransform p, float x, float y)
    {
        var l = Ui.Img(p, Ui.LineSoft, null, "Link"); Ui.At(l.rectTransform, x + 4, y, 36, 2);
        var c = Ui.Img(p, Ui.GoldDim, Art.ChevronRight, "Arrow"); Ui.At(c.rectTransform, x + 22, y - 12, 26, 26);
    }

    void BuildRules()
    {
        foreach (Transform c in _rules) if (c.name == "Rules") Destroy(c.gameObject);
        _builtMode = ModeIndex;
        _rows.RemoveAll(r => r.rt == null || r.rt.IsChildOf(_rules));
        _ruleSel.Clear();
        var holder = Ui.Fill(Ui.Rect("Rules", _rules));
        var list = Ui.List(holder, 12f, 4f);
        W.ResetStripes();
        int mode = ModeIndex;
        W.Heading(list, "PLAYERS", 4f);
        string[] sizes = System.Array.ConvertAll(RoomSettings.Choices(mode), n => mode == 1 ? n + " PLAYERS" : (n / 2) + " v " + (n / 2) + "   (" + n + ")");
        if (_edit && !Lobby.Lan)
            Add(W.Info(list, "Room Size", () => RoomSettings.MaxHumans + " PLAYERS  (FIXED)", 0.45f));     // an online room keeps the size it was made with
        else
            Add(W.Choice(list, "Room Size", () => sizes, () => Mathf.Max(0, System.Array.IndexOf(RoomSettings.Choices(mode), RoomSettings.MaxHumans)),
                         v => { RoomSettings.MaxHumans = RoomSettings.Choices(mode)[v]; Changed(); }, 0.45f));
        if (!_edit && mode != 1)
            Add(W.Choice(list, "Your Team", () => new[] { "RED", "BLUE" }, () => RoomSettings.PreferredTeam, v => RoomSettings.PreferredTeam = v, 0.45f));
        W.Heading(list, "AI BOTS");
        Add(W.Toggle(list, "Fill Free Places", () => RoomSettings.Bots, v => { RoomSettings.Bots = v; Changed(false); }, "ON", "OFF", 0.45f));
        var diff = Add(W.Choice(list, "Bot Difficulty", () => UpperAll(RoomSettings.DifficultyNames), () => RoomSettings.BotDifficulty, v => { RoomSettings.BotDifficulty = v; Changed(false); }, 0.45f));
        diff.rt.gameObject.AddComponent<Ticker>().tick = () => { bool on = RoomSettings.Bots; if (diff.sel.interactable != on) { diff.sel.interactable = on; diff.Paint(); } };
        W.Heading(list, "MATCH RULES");
        if (mode == 3)
        {
            Add(W.Info(list, "Time per Sector", () => string.Join(", ", System.Array.ConvertAll(Match.SectorMinutes, m => m.ToString())) + " MIN", 0.45f));
            Add(W.Info(list, "Attackers", () => "RED", 0.45f));
        }
        else
        {
            if (mode == 2)
                Add(W.Choice(list, "Score Limit", () => System.Array.ConvertAll(RoomSettings.ScoreChoices, n => n + " POINTS"),
                             () => Mathf.Max(0, System.Array.IndexOf(RoomSettings.ScoreChoices, RoomSettings.ScoreLimit)), v => { RoomSettings.ScoreLimit = RoomSettings.ScoreChoices[v]; Changed(false); }, 0.45f));
            else
                Add(W.Slider(list, "Kill Limit", () => RoomSettings.KillLimit, v => { RoomSettings.KillLimit = Mathf.RoundToInt(v); Changed(false); },
                             RoomSettings.MinKills, RoomSettings.MaxKills, RoomSettings.KillStep, v => Mathf.RoundToInt(v) + " KILLS", 0.45f));
            Add(W.Choice(list, "Time Limit", () => System.Array.ConvertAll(RoomSettings.TimeChoices, n => n == 0 ? "NONE" : n + " MINUTES"),
                         () => Mathf.Max(0, System.Array.IndexOf(RoomSettings.TimeChoices, RoomSettings.TimeLimit)), v => { RoomSettings.TimeLimit = RoomSettings.TimeChoices[v]; Changed(false); }, 0.45f));
        }
        var help = Ui.Label(holder, "", 17f, Ui.Regular, Ui.Text3, TextAlignmentOptions.BottomLeft);
        help.textWrappingMode = TextWrappingModes.Normal;
        Ui.Fill(help.rectTransform, 18, 0, 18, 16);
        help.rectTransform.anchorMin = new Vector2(0, 0); help.rectTransform.anchorMax = new Vector2(1, 0); help.rectTransform.pivot = new Vector2(0.5f, 0);
        help.rectTransform.sizeDelta = new Vector2(-36, 90); help.rectTransform.anchoredPosition = new Vector2(0, 14);
        help.gameObject.AddComponent<Ticker>().tick = () => help.text = RoomSettings.Bots
            ? "Bots take every place nobody is in, and step aside when a player joins."
            : "Without bots the match is only the players in the room.";
    }

    W.Row Add(W.Row r) { _rows.Add(r); _ruleSel.Add(r.sel); return r; }

    // controller / keys: modes  <->  map column  <->  rules, bottom bar under everything
    void Wire()
    {
        var bottom = new List<Selectable> { _netBtn, _cancel, _create.sel };
        bottom.RemoveAll(s => s == null);
        Nav.Row(bottom);
        Nav.Column(_modeSel, null, bottom[0]);
        var mid = new List<Selectable> { _mapRow };
        mid.AddRange(_sectorSel); mid.AddRange(_skySel); mid.Add(_fogRow);
        // grids: 4 per row
        for (int i = 0; i < _sectorSel.Count; i++)
        {
            Selectable up = i < 4 ? _mapRow : _sectorSel[i - 4], down = i + 4 < _sectorSel.Count ? _sectorSel[i + 4] : _skySel[Mathf.Min(i % 4, _skySel.Count - 1)];
            Selectable left = i % 4 > 0 ? _sectorSel[i - 1] : _modeSel[Mathf.Min(i / 4 + 1, _modeSel.Count - 1)];
            Selectable right = i % 4 < 3 && i + 1 < _sectorSel.Count ? _sectorSel[i + 1] : (_ruleSel.Count > 0 ? _ruleSel[0] : null);
            SetNav(_sectorSel[i], up, down, left, right);
        }
        for (int i = 0; i < _skySel.Count; i++)
        {
            Selectable up = i < 4 ? _sectorSel[Mathf.Min(4 + i, _sectorSel.Count - 1)] : _skySel[i - 4], down = i + 4 < _skySel.Count ? _skySel[i + 4] : _fogRow;
            Selectable left = i % 4 > 0 ? _skySel[i - 1] : _modeSel[_modeSel.Count - 1];
            Selectable right = i % 4 < 3 && i + 1 < _skySel.Count ? _skySel[i + 1] : (_ruleSel.Count > 0 ? _ruleSel[_ruleSel.Count - 1] : null);
            SetNav(_skySel[i], up, down, left, right);
        }
        SetNav(_mapRow, null, _sectorSel.Count > 0 ? _sectorSel[0] : _skySel[0], _modeSel[0], _ruleSel.Count > 0 ? _ruleSel[0] : null);
        SetNav(_fogRow, _skySel[Mathf.Max(0, _skySel.Count - 4)], bottom[0], _modeSel[_modeSel.Count - 1], null);
        Nav.Column(_ruleSel, null, _create.sel);
        foreach (var r in _ruleSel) { var n = r.navigation; n.selectOnLeft = _mapRow; r.navigation = n; }
        foreach (var m in _modeSel) { var n = m.navigation; n.selectOnRight = _mapRow; m.navigation = n; }
        foreach (var b in bottom) { var n = b.navigation; n.selectOnUp = _fogRow; b.navigation = n; }
    }

    static void SetNav(Selectable s, Selectable up, Selectable down, Selectable left, Selectable right)
    {
        if (s == null) return;
        var n = s.navigation; n.mode = Navigation.Mode.Explicit;
        n.selectOnUp = up; n.selectOnDown = down; n.selectOnLeft = left; n.selectOnRight = right;
        s.navigation = n;
    }

    bool SectorAllowed(string n)
    {
        if (!MainMap) return false;
        int mode = ModeIndex;
        bool full = n == MapSector.FullMap;
        if (mode == 3) return full;
        if (mode < 2) return !full;
        if (RoomSettings.MaxHumans == 32) return full;
        return true;
    }

    void SetMode(int m)
    {
        if (m > 1 && !MainMap) return;
        RoomSettings.Mode = RoomSettings.ModeNames[m];
        Changed();
    }

    /// <summary>A choice changed: make the choices fit together (RoomSettings.Normalize), redraw.</summary>
    void Changed(bool rules = true)
    {
        RoomSettings.Normalize();
        if (_photo == null) return;
        if (rules && _rules != null && _builtMode != ModeIndex) { BuildRules(); Wire(); }
        foreach (var t in _tiles) t.Paint();
        foreach (var r in _rows) r.Paint();
        DrawMap();
    }

    void DrawMap()
    {
        foreach (Transform c in _boxes) Destroy(c.gameObject);
        bool main = MainMap;
        int s = main && RoomSettings.Sector != MapSector.RandomSector ? MapSector.FromName(RoomSettings.Sector) : -1;   // FromName picks at random for "Random"
        var view = SectorPhoto.View(s);
        if (main) SectorPhoto.Apply(_photo, view);
        else { _photo.texture = null; _photo.color = new Color32(24, 28, 32, 255); }
        if (main)
        {
            var size = new Vector2(270, 270);
            for (int i = 0; i < BattleMap.SectorBox.Length; i++)
            {
                if (s >= 0 && i != s) continue;
                var r = SectorPhoto.Box(BattleMap.SectorBox[i], view, size);
                var f = Ui.Img(_boxes, i == s ? Ui.Gold : Ui.A(Ui.Cream, 0.7f), Art.Frame, "Box");
                Ui.At(f.rectTransform, r.x, r.y, r.width, r.height);
            }
        }
        string sector = !main ? "TEST MAP" : RoomSettings.Sector == MapSector.FullMap ? "WHOLE ISLAND" : RoomSettings.Sector == MapSector.RandomSector ? "RANDOM SECTOR" : RoomSettings.Sector.ToUpperInvariant();
        _mapTitle.text = RoomSettings.MapNames[Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapNames.Length - 1)].ToUpperInvariant() + "\n<size=80%><color=#D0BA80>" + sector + "</color></size>";
        var sb = new System.Text.StringBuilder();
        if (main && s >= 0)
        {
            var b = BattleMap.SectorBox[s];
            int pts = BattleMap.First[s + 1] - BattleMap.First[s];
            sb.Append("SIZE: ").Append(Mathf.RoundToInt(b.width)).Append(" x ").Append(Mathf.RoundToInt(b.height)).Append(" M\n");
            sb.Append("CAPTURE POINTS: ").Append(pts).Append('\n');
            sb.Append("SPAWN ZONES: SP").Append(s + 1).Append(", SP").Append(s + 2).Append('\n');
        }
        else if (main)
        {
            sb.Append("SIX SECTORS, 19 CAPTURE POINTS\n");
            sb.Append(RoomSettings.Sector == MapSector.RandomSector ? "A SECTOR IS PICKED WHEN THE MATCH STARTS\n" : "SPAWN ZONES SP1 TO SP7\n");
        }
        else sb.Append("A SMALL BOX MAP FOR TESTS\nTDM AND DEATHMATCH ONLY\n");
        sb.Append("MODE: ").Append(ModeShort[ModeIndex]).Append('\n');
        sb.Append("MAX PLAYERS: ").Append(RoomSettings.MaxHumans).Append('\n');
        sb.Append("RULES: ").Append(RoomSettings.RulesText().ToUpperInvariant());
        _mapInfo.text = sb.ToString();
    }

    void Create()
    {
        if (_roomName != null) RoomSettings.RoomName = string.IsNullOrWhiteSpace(_roomName.text) ? "My Room" : _roomName.text.Trim();
        if (_password != null) RoomSettings.Password = _password.text ?? "";
        RoomSettings.Normalize();
        if (_edit)
        {
            RoomFlow.MapScene = RoomSettings.MapScenes[Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapScenes.Length - 1)];
            Lobby.PushSettings();
            Root.Pop();
            return;
        }
        if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) { MainMenuScreen.AskCallsign(Create); return; }
        if (!_lan && !Lobby.Online)
        {
            // not signed in to the online service: say so (before, the button just did nothing) and offer the local network
            Dialog.Ask("NOT SIGNED IN TO ONLINE PLAY",
                "The game could not sign in to Epic Online Services, so an online room cannot be made right now. Check the internet connection and restart the game.\n\nYou can still make a room on the local network (LAN): players on the same Wi-Fi can join it, and bots fill the rest.",
                "MAKE A LAN ROOM", () => { _lan = true; Create(); }, "BACK");
            return;
        }
        Lobby.Create(_lan);
        if (Lobby.Working) LoadingScreen.ForRoom(Root, "MAKING");
    }

    // ================================================================= ROOM BROWSER
    void BuildBrowser()
    {
        var p = NewPage();
        var sec = Ui.Section(p, "ROOMS", 96, 186, 1728, 700);
        var head = Ui.At(Ui.Rect("Columns", sec), 0, 0, 1728, 40);
        Ui.Fill(Ui.Img(head, new Color32(24, 29, 34, 255), null, "Bg").rectTransform);
        string[] cols = { "ROOM", "MODE", "SECTOR", "RED", "BLUE", "BOTS", "STATE", "" };
        float[] xs = { 20, 560, 800, 1040, 1140, 1240, 1380, 1600 };
        for (int i = 0; i < cols.Length; i++) { var t = Ui.Label(head, cols[i], 16f, Ui.Semi, Ui.Text3); t.characterSpacing = 2f; Ui.At(t.rectTransform, xs[i], 8, 220, 24); }
        var listHolder = Ui.At(Ui.Rect("Rows", sec), 0, 40, 1728, 610);
        _roomList = Ui.List(listHolder, 8f, 4f);
        _browserInfo = Ui.Label(sec, "", 18f, Ui.Medium, Ui.Text2);
        Ui.At(_browserInfo.rectTransform, 20, 654, 1000, 30);

        var refresh = W.Button(p, "REFRESH", () => { Lobby.Find(); _shownVersion = -1; });
        Ui.At(refresh.rt, 96, 920, 220, 52);
        Small(p, "ROOM ID", 380, 900);
        var idBox = Ui.At(Ui.Rect("RoomId", p), 380, 922, 560, 48);
        _joinId = W.Field(idBox, "Paste a room ID", 64);
        var join = W.Button(p, "JOIN BY ID", () => AskPassword(_joinId.text, true));
        Ui.At(join.rt, 960, 920, 240, 52);
        var back = W.Button(p, "BACK", Back);
        Ui.At(back.rt, 1604, 920, 220, 52);
        Nav.Row(new List<Selectable> { refresh.sel, _joinId, join.sel, back.sel });
        _cancel = refresh.sel;
        Lobby.Find();
        _nextFind = Time.unscaledTime + 20f;
    }

    void FillRooms()
    {
        foreach (Transform c in _roomList) Destroy(c.gameObject);
        W.ResetStripes();
        var sels = new List<Selectable>();
        if (Lobby.Rooms.Count == 0)
        {
            var e = Ui.Label(_roomList, !Lobby.Online ? "Not signed in to the online service, so the room list is empty. Use LAN / DIRECT to play on this network."
                                      : Lobby.Searching ? "Looking for rooms..." : "No rooms right now. Make one in CREATE ROOM, or press REFRESH.", 21f, Ui.Regular, Ui.Text2, TextAlignmentOptions.Center);
            Ui.Height(e, 120);
        }
        foreach (var room in Lobby.Rooms)
        {
            var r = W.RowBase(_roomList, (room.Locked ? "<color=#D0BA80>LOCKED</color>   " : "") + room.Name, 0.3f, 52f);
            float[] xs = { 560, 800, 1040, 1140, 1240, 1380 };
            string[] vals = { room.Mode, string.IsNullOrEmpty(room.Sector) ? "-" : room.Sector, room.Red.ToString(), room.Blue.ToString(), room.Bots,
                              room.Playing ? "IN MATCH" : "WAITING" };
            for (int i = 0; i < vals.Length; i++)
            {
                var t = Ui.Label(r.rt, (vals[i] ?? "-").ToUpperInvariant(), 19f, Ui.Medium, i == 5 && room.Playing ? Ui.Warn : Ui.Text);
                Ui.At(t.rectTransform, xs[i] - 8, 0, 230, 52);
            }
            var jl = Ui.Label(r.rt, "JOIN", 19f, Ui.Semi, Ui.Gold, TextAlignmentOptions.MidlineRight);
            Ui.At(jl.rectTransform, 1500, 0, 196, 52);
            var rr = room;
            r.sel.onClick = () => { if (rr.Locked) AskPassword(rr.Id, false, rr); else Lobby.Join(rr, ""); ShowWorking(); };
            r.Paint();
            sels.Add(r.sel);
        }
        Nav.Column(sels, null, _cancel);
        if (sels.Count > 0) Nav.Set(_cancel, up: sels[sels.Count - 1]);
        _browserInfo.text = Lobby.Searching ? "SEARCHING..." : Lobby.Rooms.Count + (Lobby.Rooms.Count == 1 ? " ROOM" : " ROOMS") +
                            (Lobby.SearchedAt > 0 ? "  •  UPDATED " + Mathf.RoundToInt(Time.unscaledTime - Lobby.SearchedAt) + " S AGO" : "");
    }

    void AskPassword(string id, bool byId, Lobby.Room room = default)
    {
        if (string.IsNullOrWhiteSpace(id)) { Dialog.Message("JOIN BY ID", "Paste the room ID first. The host sees it in the waiting room."); return; }
        string body = byId ? "If the room has a password, type it. Leave it empty for an open room." : "This room is locked. Type its password.";
        Dialog.AskText(byId ? "JOIN ROOM" : "LOCKED ROOM", body, "Password", true, "JOIN", pass =>
        {
            if (byId) Lobby.JoinId(id, pass);
            else Lobby.Join(room, pass);
            ShowWorking();
        });
    }

    void ShowWorking()
    {
        if (Lobby.Working) LoadingScreen.ForRoom(Root, "JOINING");
    }

    // ================================================================= LAN / DIRECT
    void BuildLan()
    {
        var p = NewPage();
        var host = Ui.Section(p, "HOST ON THIS NETWORK", 96, 186, 840, 560);
        var t = Ui.Label(host, "", 21f, Ui.Regular, Ui.Text, TextAlignmentOptions.TopLeft);
        t.textWrappingMode = TextWrappingModes.Normal; t.lineSpacing = 8f;
        Ui.At(t.rectTransform, 24, 20, 792, 380);
        t.text = "No account or internet needed: everybody must be on the same network (the same router or Wi-Fi).\n\n" +
                 "1.  In CREATE ROOM set NETWORK to <color=#D0BA80>LAN</color> and press CREATE ROOM.\n" +
                 "2.  The others open this page and type your address:\n\n" +
                 "<size=120%><color=#D0BA80>" + LocalAddresses() + "</color></size>\n" +
                 "<color=#8A949B>Port 7900 (UDP), unless the host's waiting room shows another one.</color>";
        var go = W.Button(host, "CREATE A LAN ROOM", () => { _lan = true; _tabs.Set(0); }, true);
        Ui.At(go.rt, 24, 470, 320, 52);

        var join = Ui.Section(p, "JOIN BY ADDRESS", 984, 186, 840, 560);
        Small(join, "ADDRESS", 24, 20);
        _lanAddr = W.Field(Ui.At(Ui.Rect("Addr", join), 24, 44, 520, 48), "192.168.1.20", 64);
        _lanAddr.text = Lobby.LanAddress;
        Small(join, "PORT", 568, 20);
        _lanPort = W.Field(Ui.At(Ui.Rect("Port", join), 568, 44, 248, 48), "7900", 5);
        _lanPort.text = Lobby.LanPort.ToString();
        _lanPort.contentType = TMP_InputField.ContentType.IntegerNumber;
        Small(join, "PASSWORD (IF THE ROOM HAS ONE)", 24, 112);
        _lanPass = W.Field(Ui.At(Ui.Rect("Pass", join), 24, 136, 520, 48), "No password", 32, true);
        var jb = W.Button(join, "JOIN", JoinLan, true);
        Ui.At(jb.rt, 24, 210, 240, 52);
        NoticeScreen.Filled(jb);
        var note = Ui.Label(join, "On this computer (two game windows) use 127.0.0.1.", 18f, Ui.Regular, Ui.Text3, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(note.rectTransform, 24, 280, 792, 60);
        var back = W.Button(p, "BACK", Back);
        Ui.At(back.rt, 1604, 920, 220, 52);
        Nav.Column(new List<Selectable> { _lanAddr, _lanPass, jb.sel, back.sel });
        Nav.Set(_lanAddr, right: _lanPort); Nav.Set(_lanPort, left: _lanAddr, down: _lanPass);
        Nav.Set(go.sel, right: _lanAddr, down: back.sel);
        Nav.Set(_lanAddr, left: go.sel);
    }

    void JoinLan()
    {
        if (string.IsNullOrWhiteSpace(RoomSettings.PlayerName)) { MainMenuScreen.AskCallsign(JoinLan); return; }
        int port = int.TryParse(_lanPort.text, out int pp) && pp > 0 && pp < 65536 ? pp : 7900;
        Lobby.JoinLan(_lanAddr.text, port, _lanPass.text);
        ShowWorking();
    }

    static string LocalAddresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) list.Add(a.Address.ToString());
            }
        }
        catch { }
        return list.Count == 0 ? "(no network found)" : string.Join("   or   ", list);
    }

    // ================================================================= per frame
    protected override void Update()
    {
        base.Update();
        // in a room now (made or joined): the waiting room
        if (!_edit && RoomFlow.InRoom && !Lobby.Working)
        {
            Dialog.Close();
            Root.Pop();
            Root.Push<LobbyScreen>();
            return;
        }
        if (Time.unscaledTime > _repaint)
        {
            _repaint = Time.unscaledTime + 0.25f;
            foreach (var t in _tiles) t.Paint();
            if (_roomList != null && (_shownVersion != Lobby.Rooms.Count * 1000 + (Lobby.Searching ? 1 : 0) || Time.unscaledTime - Lobby.SearchedAt < 0.3f))
            {
                _shownVersion = Lobby.Rooms.Count * 1000 + (Lobby.Searching ? 1 : 0);
                FillRooms();
            }
            if (_roomList != null && _browserInfo != null && !Lobby.Searching && Lobby.SearchedAt > 0)
                _browserInfo.text = Lobby.Rooms.Count + (Lobby.Rooms.Count == 1 ? " ROOM" : " ROOMS") + "  •  UPDATED " + Mathf.RoundToInt(Time.unscaledTime - Lobby.SearchedAt) + " S AGO";
        }
        if (_roomList != null && Time.unscaledTime > _nextFind && !Dialog.IsOpen) { _nextFind = Time.unscaledTime + 20f; Lobby.Find(); }

        if (Dialog.IsOpen || Popup.IsOpen || W.Typing) return;
        // tabs: Q / E, LB / RB
        if (_tabs != null)
        {
            var k = Keyboard.current; var g = Gamepad.current;
            if ((k != null && k.qKey.wasPressedThisFrame) || (g != null && g.leftShoulder.wasPressedThisFrame)) _tabs.Step(-1);
            else if ((k != null && k.eKey.wasPressedThisFrame) || (g != null && g.rightShoulder.wasPressedThisFrame)) _tabs.Step(1);
        }
        var kb = Keyboard.current;
        if (_create != null && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && OpenedFrame != Time.frameCount) { UiSound.Click(); Create(); }
    }

    protected override Selectable First => _modeSel.Count > 0 ? _modeSel[Mathf.Clamp(ModeIndex, 0, _modeSel.Count - 1)] : _cancel;
}
