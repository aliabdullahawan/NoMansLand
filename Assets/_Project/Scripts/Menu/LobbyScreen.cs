using System.Collections.Generic;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The waiting room: both teams (or everybody in Deathmatch) with who is the host, who is ready and who you are; the
// match settings; "now playing" with the track list; switch team, ready, and for the host ROOM SETTINGS and START MATCH
// (three-second countdown, everybody loads the map together). Leaving closes the room for everyone if you are the host.
public class LobbyScreen : MenuScreen
{
    RectTransform _red, _blue, _info;
    TextMeshProUGUI _redHead, _blueHead, _redFoot, _blueFoot, _status, _id, _count;
    W.Btn _switch, _ready, _start, _leave, _edit, _copy;
    RectTransform _countBand;
    MusicWidget _music;
    int _shown = -1;
    readonly List<W.Row> _infoRows = new List<W.Row>();

    public override bool CanBack => true;

    protected override void Build()
    {
        MenuStage.Show(MenuStage.View.Lobby);
        Ui.Backdrop(Full, MenuStage.Has3D ? 0.84f : 0.93f);
        R.SetAsLastSibling();
        Ui.Header(R, "WAITING ROOM", Back);
        _id = Ui.Label(R, "", 18f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
        _id.characterSpacing = 1.5f;
        Ui.At(_id.rectTransform, 1020, 40, 664, 26);
        _copy = W.Button(R, "COPY ID", CopyId, false, 16f);
        Ui.At(_copy.rt, 1696, 34, 128, 38);

        _red = Team(96, out _redHead, out _redFoot);
        _blue = Team(680, out _blueHead, out _blueFoot);

        var info = Ui.Section(R, "MATCH", 1264, 120, 560, 470);
        var list = Ui.List(info, 10f, 3f);
        W.ResetStripes();
        var st = RoomFlow.State;
        Info(list, "Mode", () => ModeName(RoomFlow.State.mode));
        Info(list, "Map", () => Up(RoomFlow.State.map));
        Info(list, "Sector", () => Up(RoomFlow.State.sector == MapSector.FullMap ? "Whole island" : RoomFlow.State.sector));
        Info(list, "Rules", () => Up(RoomFlow.State.rules));
        Info(list, "Time of Day", () => Up(RoomFlow.State.tod));
        Info(list, "Fog", () => RoomFlow.State.fog <= 0 ? "CLEAR" : RoomFlow.State.fog + "%");
        Info(list, "Room Size", () => RoomFlow.State.max + " PLAYERS");
        Info(list, "Bots", () => !RoomFlow.State.bots ? "OFF" : "ON  •  " + Up(RoomSettings.DifficultyNames[Mathf.Clamp(RoomFlow.State.botDiff, 0, 2)]));
        Info(list, "Password", () => RoomFlow.State.locked ? "YES" : "NO");
        _info = info;

        _music = MusicWidget.Make(R, 1264, 610, 560);

        _status = Ui.Label(R, "", 22f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineLeft);
        _status.characterSpacing = 1.5f;
        Ui.At(_status.rectTransform, 96, 916, 1150, 34);

        float by = 966;
        _leave = W.Button(R, "LEAVE ROOM", Back);
        Ui.At(_leave.rt, 96, by, 240, 52);
        _switch = W.Button(R, "SWITCH TEAM", SwitchTeam);
        Ui.At(_switch.rt, 356, by, 260, 52);
        _ready = W.Button(R, "READY", ToggleReady);
        Ui.At(_ready.rt, 636, by, 260, 52);
        _edit = W.Button(R, "ROOM SETTINGS", () => { PlayScreen.EditMode = true; Root.Push<PlayScreen>(); });
        Ui.At(_edit.rt, 1264, by, 260, 52);
        _start = W.Button(R, "START MATCH", StartMatch, true, 22f);
        Ui.At(_start.rt, 1544, by, 280, 52);
        NoticeScreen.Filled(_start);

        // the countdown band across the middle
        _countBand = Ui.Pin(Ui.Rect("Countdown", Full), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000f, 170f));
        Ui.Fill(Ui.Img(_countBand, new Color(0.03f, 0.04f, 0.05f, 0.9f), null, "Bg").rectTransform);
        var cl = Ui.Img(_countBand, Ui.GoldDim, null, "Top"); cl.rectTransform.anchorMin = new Vector2(0, 1); cl.rectTransform.anchorMax = Vector2.one; cl.rectTransform.sizeDelta = new Vector2(0, 2);
        var cl2 = Ui.Img(_countBand, Ui.GoldDim, null, "Bottom"); cl2.rectTransform.anchorMin = Vector2.zero; cl2.rectTransform.anchorMax = new Vector2(1, 0); cl2.rectTransform.sizeDelta = new Vector2(0, 2);
        _count = Ui.Label(_countBand, "", 64f, Ui.Bold, Ui.Cream, TextAlignmentOptions.Center);
        Ui.Fill(_count.rectTransform);
        _count.characterSpacing = 3f;
        _countBand.gameObject.SetActive(false);

        W.HintBar(R, 4).Add("<Keyboard>/escape", "<Gamepad>/buttonEast", "LEAVE")
                       .Add("<Keyboard>/t", "<Gamepad>/buttonWest", "SWITCH TEAM")
                       .Add("<Keyboard>/r", "<Gamepad>/buttonNorth", "READY");
        Wire();
    }

    RectTransform Team(float x, out TextMeshProUGUI head, out TextMeshProUGUI foot)
    {
        var box = Ui.At(Ui.Rect("Team", R), x, 120, 560, 780);
        Ui.Fill(Ui.Img(box, Ui.Panel, null, "Bg").rectTransform);
        Ui.Frame(box, Ui.LineSoft);
        var strip = Ui.At(Ui.Rect("Head", box), 1, 1, 558, 56);
        Ui.Fill(Ui.Img(strip, Ui.PanelHead, null, "Bg").rectTransform);
        var mark = Ui.Img(strip, Color.white, null, "Mark"); mark.name = "Mark";
        Ui.At(mark.rectTransform, 0, 0, 5, 56);
        head = Ui.Label(strip, "", 27f, Ui.Semi, Ui.Text);
        Ui.Fill(head.rectTransform, 22, 0, 16, 0);
        head.characterSpacing = 2f;
        var rows = Ui.At(Ui.Rect("Rows", box), 12, 66, 536, 650);
        var vl = rows.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 4; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
        vl.childAlignment = TextAnchor.UpperLeft;
        foot = Ui.Label(box, "", 18f, Ui.Regular, Ui.Text3, TextAlignmentOptions.BottomLeft);
        foot.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(foot.rectTransform, 20, 722, 520, 44);
        return rows;
    }

    void Info(RectTransform list, string label, System.Func<string> value)
    {
        var r = W.Info(list, label, value, 0.42f);
        _infoRows.Add(r);
        var n = r.sel.navigation; n.mode = Navigation.Mode.None; r.sel.navigation = n;
    }

    static string Up(string s) => string.IsNullOrEmpty(s) ? "-" : s.ToUpperInvariant();
    static string ModeName(string m)
    {
        switch (m)
        {
            case "TDM": return "TEAM DEATHMATCH";
            case "DM": return "DEATHMATCH";
            case "Capture": return "CAPTURE";
            case "Warfare": return "WARFARE";
        }
        return Up(m);
    }

    void Wire()
    {
        var bottom = new List<Selectable> { _leave.sel, _switch.sel, _ready.sel, _edit.sel, _start.sel };
        Nav.Row(bottom);
        foreach (var b in bottom) Nav.Set(b, up: _music.prev);
        _music.LinkUp(null);
        foreach (var m in new Selectable[] { _music.prev, _music.next, _music.list }) Nav.Set(m, down: _start.sel, up: _copy.sel);
        Nav.Set(_copy.sel, down: _music.list);
    }

    protected override Selectable First => NetworkServer.active ? _start.sel : _ready.sel;

    // ---------------------------------------------------------------- actions
    /// <summary>Your own line in the room (before the first update: your wished team, not ready).</summary>
    static RoomFlow.Entry Mine()
    {
        var s = RoomFlow.State;
        if (s.entries != null) foreach (var e in s.entries) if (e.conn == s.you) return e;
        return new RoomFlow.Entry { team = RoomSettings.PreferredTeam };
    }

    void SwitchTeam()
    {
        if (RoomFlow.State.mode == "DM") return;
        var m = Mine();
        RoomFlow.SetChoice(1 - m.team, false);
    }

    void ToggleReady()
    {
        if (NetworkServer.active) return;
        var m = Mine();
        RoomFlow.SetChoice(m.team, !m.ready);
    }

    void StartMatch()
    {
        if (!NetworkServer.active) return;
        if (RoomFlow.State.countdown > 0f) { RoomFlow.CancelStart(); return; }
        int notReady = 0;
        if (RoomFlow.State.entries != null) foreach (var e in RoomFlow.State.entries) if (!e.ready) notReady++;
        if (notReady > 0)
            Dialog.Ask("START NOW?", notReady + (notReady == 1 ? " player is" : " players are") + " not ready yet. Start the match anyway?", "START", () => RoomFlow.StartMatch());
        else RoomFlow.StartMatch();
    }

    void CopyId()
    {
        string id = Lobby.Lan ? LanText() : Lobby.RoomId;
        if (string.IsNullOrEmpty(id)) return;
        GUIUtility.systemCopyBuffer = id;
        _copy.Label = "COPIED";
        _copyBack = Time.unscaledTime + 1.5f;
    }
    float _copyBack;

    static string LanText() => "port " + (RoomFlow.State.port > 0 ? RoomFlow.State.port : TransportSelector.Port);

    public override void Back()
    {
        string body = NetworkServer.active ? "You are the host: leaving closes the room for everybody in it." : "Leave this room and go back to the main menu?";
        Dialog.Ask("LEAVE ROOM", body, "LEAVE", () => { Lobby.Leave(); Root.Pop(); });
    }

    public override void Show() { base.Show(); MenuStage.Show(MenuStage.View.Lobby); _shown = -1; }

    // ---------------------------------------------------------------- per frame
    protected override void Update()
    {
        base.Update();
        if (!RoomFlow.InRoom && !Lobby.Working)
        {
            // the room is gone (Lobby shows why): back to the main menu
            if (Root.Top == this) Root.Pop();
            return;
        }
        var s = RoomFlow.State;
        bool host = NetworkServer.active, dm = s.mode == "DM", war = s.mode == "Warfare";
        if (RoomFlow.StateVersion != _shown) { _shown = RoomFlow.StateVersion; Fill(s, dm, war); }

        var me = Mine();
        _switch.Enabled = !dm && s.countdown <= 0f;
        _ready.Enabled = !host && s.countdown <= 0f;
        _ready.Label = host ? "HOST" : me.ready ? "NOT READY" : "READY";
        _edit.Enabled = host && s.countdown <= 0f;
        _start.Enabled = host;
        _start.Label = !host ? "WAITING FOR HOST" : s.countdown > 0f ? "CANCEL START" : "START MATCH";
        if (_copyBack > 0f && Time.unscaledTime > _copyBack) { _copyBack = 0f; _copy.Label = Lobby.Lan ? "COPY PORT" : "COPY ID"; }
        _copy.rt.gameObject.SetActive(Lobby.Lan || !string.IsNullOrEmpty(Lobby.RoomId));
        _id.text = Lobby.Lan ? "LAN ROOM  •  " + LanText().ToUpperInvariant() : string.IsNullOrEmpty(Lobby.RoomId) ? "" : "ROOM ID  <color=#E4E2DB>" + Lobby.RoomId + "</color>";

        int people = s.entries != null ? s.entries.Length : 0, ready = 0;
        if (s.entries != null) foreach (var e in s.entries) if (e.ready) ready++;
        _status.text = s.started ? "THE MATCH IS LOADING..."
                     : s.countdown > 0f ? "THE MATCH STARTS IN " + Mathf.CeilToInt(s.countdown) + "..."
                     : host ? ready + " OF " + people + " READY  •  START WHEN EVERYBODY IS IN"
                     : me.ready ? "YOU ARE READY  •  WAITING FOR THE HOST TO START" : "PRESS READY WHEN YOU ARE SET";

        bool counting = s.countdown > 0f && !s.started;
        if (_countBand.gameObject.activeSelf != counting) _countBand.gameObject.SetActive(counting);
        if (counting) _count.text = "MATCH STARTS IN  " + Mathf.CeilToInt(s.countdown);

        if (Dialog.IsOpen || Popup.IsOpen || W.Typing) return;
        var k = Keyboard.current; var g = Gamepad.current;
        if ((k != null && k.tKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame)) { UiSound.Click(); SwitchTeam(); }
        if ((k != null && k.rKey.wasPressedThisFrame) || (g != null && g.buttonNorth.wasPressedThisFrame)) { UiSound.Click(); ToggleReady(); }
    }

    void Fill(RoomFlow.StateMsg s, bool dm, bool war)
    {
        foreach (Transform c in _red) Destroy(c.gameObject);
        foreach (Transform c in _blue) Destroy(c.gameObject);
        var reds = new List<RoomFlow.Entry>(); var blues = new List<RoomFlow.Entry>();
        if (s.entries != null)
            for (int i = 0; i < s.entries.Length; i++)
            {
                var e = s.entries[i];
                if (dm) (i % 2 == 0 ? reds : blues).Add(e);       // Deathmatch: one list in two columns
                else (e.team == 0 ? reds : blues).Add(e);
            }
        int cap = Mathf.Max(1, s.max / 2);
        SetHead(_red, _redHead, dm ? "PLAYERS" : war ? "RED  •  ATTACKERS" : "RED", dm ? Ui.Gold : (Color)Ui.Red, dm ? (s.entries?.Length ?? 0) + " / " + s.max : reds.Count + " / " + cap);
        SetHead(_blue, _blueHead, dm ? "" : war ? "BLUE  •  DEFENDERS" : "BLUE", dm ? Ui.Gold : (Color)Ui.Blue, dm ? "" : blues.Count + " / " + cap);
        foreach (var e in reds) Row(_red, e, s.you);
        foreach (var e in blues) Row(_blue, e, s.you);
        int freeRed = dm ? 0 : Mathf.Max(0, cap - reds.Count), freeBlue = dm ? 0 : Mathf.Max(0, cap - blues.Count);
        int freeAll = dm ? Mathf.Max(0, s.max - (s.entries?.Length ?? 0)) : 0;
        Open(_red, Mathf.Min(dm ? (freeAll + 1) / 2 : freeRed, 12));
        Open(_blue, Mathf.Min(dm ? freeAll / 2 : freeBlue, 12));
        string bots(int n) => !s.bots || n <= 0 ? "" : "+ " + n + (n == 1 ? " BOT TAKES THE FREE PLACE" : " BOTS TAKE THE FREE PLACES");
        _redFoot.text = dm ? bots(freeAll) : bots(freeRed);
        _blueFoot.text = dm ? "" : bots(freeBlue);
        foreach (var r in _infoRows) r.Paint();
    }

    void SetHead(RectTransform rows, TextMeshProUGUI head, string title, Color c, string count)
    {
        head.text = title + (count.Length > 0 ? "  <color=#6A7278><size=80%>" + count + "</size></color>" : "");
        var mark = rows.parent.Find("Head/Mark");
        if (mark != null) mark.GetComponent<Image>().color = c;
    }

    void Row(RectTransform rows, RoomFlow.Entry e, int you)
    {
        var rt = Ui.Rect("Player", rows);
        Ui.Height(rt, 50);
        bool me = e.conn == you;
        Ui.Fill(Ui.Img(rt, me ? new Color32(46, 43, 33, 235) : new Color32(29, 35, 41, 225), null, "Bg").rectTransform);
        if (me) Ui.Frame(rt, Ui.A(Ui.Gold, 0.55f));
        var n = Ui.Label(rt, RoomSettings.CleanName(e.name).ToUpperInvariant(), 23f, Ui.Semi, me ? Ui.Gold : Ui.Text);
        Ui.Fill(n.rectTransform, 18, 0, 200, 0);
        string tags = (e.host ? "HOST   " : "") + (me ? "YOU   " : "");
        var t = Ui.Label(rt, tags, 15f, Ui.Semi, Ui.Text3, TextAlignmentOptions.MidlineRight);
        t.characterSpacing = 2f;
        Ui.Fill(t.rectTransform, 0, 0, 130, 0);
        var r = Ui.Label(rt, e.ready ? "READY" : "NOT READY", 17f, Ui.Semi, e.ready ? Ui.Good : Ui.Text3, TextAlignmentOptions.MidlineRight);
        r.characterSpacing = 2f;
        Ui.Fill(r.rectTransform, 0, 0, 16, 0);
    }

    void Open(RectTransform rows, int n)
    {
        for (int i = 0; i < n; i++)
        {
            var rt = Ui.Rect("Open", rows);
            Ui.Height(rt, 50);
            Ui.Fill(Ui.Img(rt, new Color32(22, 27, 32, 150), null, "Bg").rectTransform);
            Ui.Frame(rt, new Color32(40, 47, 54, 255));
            var t = Ui.Label(rt, "OPEN SLOT", 18f, Ui.Medium, new Color32(78, 86, 92, 255));
            t.characterSpacing = 2f;
            Ui.Fill(t.rectTransform, 18, 0, 10, 0);
        }
    }
}
