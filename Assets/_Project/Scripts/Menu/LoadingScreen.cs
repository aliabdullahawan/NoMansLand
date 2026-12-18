using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Shown while a match loads (reference: the loading picture): a picture of the sector, the wordmark, one field
// briefing tip, and the real progress: the map loading, joining the match, our soldier being made. Closes itself when
// our soldier is in the world (then the HUD takes over).
public class LoadingScreen : MenuScreen
{
    struct Tip { public string title, body; }

    TextMeshProUGUI _deploy, _pct, _sub, _tipTitle, _tipBody;
    TextMeshProUGUI[] _steps = new TextMeshProUGUI[3];
    Image _bar, _spin;
    RawImage _photo;
    float _shown, _doneAt = -1f, _sceneAt = -1f, _nextTip;
    int _tip;
    Tip[] _tips;

    public override bool CanBack => _room != null;

    // also shown while an online room is made or joined (instead of a "please wait" box): Esc / B cancels
    static string _roomNext;
    string _room;               // null = loading a match; "MAKING" / "JOINING" = a room on the online service
    float _roomAt;
    /// <summary>The loading screen for making ("MAKING") or joining ("JOINING") a room.</summary>
    public static void ForRoom(MenuRoot root, string what)
    {
        if (root.Top is LoadingScreen) return;
        _roomNext = what;
        root.Push<LoadingScreen>();
    }
    public override void Back()
    {
        if (_room == null) return;
        Lobby.Leave();
        Root.Pop();
    }

    protected override void Build()
    {
        _room = _roomNext; _roomNext = null; _roomAt = Time.unscaledTime;
        _tips = Tips();
        _tip = Random.Range(0, _tips.Length);
        // the sector: its photo if there is one (MenuArt/Sector_<name>), else the deploy map photo of it
        Ui.Fill(Ui.Img(Full, new Color32(8, 10, 12, 255), null, "Black").rectTransform);
        var holder = Ui.Fill(Ui.Rect("Photo", Full));
        _photo = holder.gameObject.AddComponent<RawImage>();
        _photo.raycastTarget = false;
        SetPhoto();
        var shade = Ui.Img(Full, new Color(0, 0, 0, 0.75f), Art.Vignette, "Vignette");
        Ui.Fill(shade.rectTransform);
        var low = Ui.Img(Full, new Color(0.02f, 0.03f, 0.04f, 0.85f), Art.FadeUp, "Bottom");
        low.rectTransform.anchorMin = Vector2.zero; low.rectTransform.anchorMax = new Vector2(1, 0); low.rectTransform.pivot = new Vector2(0.5f, 0);
        low.rectTransform.sizeDelta = new Vector2(0, 420);
        R.SetAsLastSibling();

        // thin frame lines with corner ticks, like a scope housing
        var frame = Ui.Img(R, Ui.A(Ui.Line, 0.45f), Art.Frame, "Frame");
        Ui.At(frame.rectTransform, 70, 60, 1780, 960);
        foreach (var c in new[] { new Vector2(70, 60), new Vector2(1850, 60), new Vector2(70, 1020), new Vector2(1850, 1020) })
        {
            var t = Ui.Img(R, Ui.A(Ui.Gold, 0.7f), Art.Corner, "Tick");
            Ui.At(t.rectTransform, c.x - 12, c.y - 12, 24, 24);
        }

        // wordmark
        var word = Ui.Label(R, "NO MAN'S LAND", 88f, Ui.Bold, Ui.Cream);
        word.characterSpacing = 2f;
        Ui.At(word.rectTransform, 100, 80, 900, 100);
        _sub = Ui.Label(R, "", 18f, Ui.Medium, Ui.Text2);
        _sub.characterSpacing = 2.5f;
        Ui.At(_sub.rectTransform, 104, 178, 1000, 26);

        // field briefing (right)
        var tip = Ui.At(Ui.Rect("Briefing", R), 1222, 640, 600, 158);
        Ui.Fill(Ui.Img(tip, new Color32(10, 13, 15, 225), null, "Bg").rectTransform);
        Ui.Frame(tip, Ui.A(Ui.Line, 0.8f));
        var edge = Ui.Img(tip, Ui.Gold, null, "Edge");
        Ui.At(edge.rectTransform, 0, 0, 4, 158);
        _tipTitle = Ui.Label(tip, "", 26f, Ui.Semi, Ui.Text);
        _tipTitle.characterSpacing = 1.5f;
        Ui.At(_tipTitle.rectTransform, 24, 14, 560, 34);
        _tipBody = Ui.Label(tip, "", 20f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
        _tipBody.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(_tipBody.rectTransform, 24, 54, 556, 96);
        var hatch = Ui.Label(tip, "<color=#D0BA80>/ / /</color>", 14f, Ui.Bold, Ui.Gold, TextAlignmentOptions.BottomRight);
        Ui.At(hatch.rectTransform, 520, 130, 70, 22);
        ShowTip();

        // progress
        _deploy = Ui.Label(R, "", 30f, Ui.Semi, Ui.Text, TextAlignmentOptions.Center);
        _deploy.characterSpacing = 1.5f;
        Ui.At(_deploy.rectTransform, 360, 830, 1200, 40);
        var track = Ui.At(Ui.Rect("Track", R), 340, 878, 1240, 22);
        Ui.Fill(Ui.Img(track, new Color32(14, 17, 20, 230), null, "Bg").rectTransform);
        Ui.Frame(track, Ui.Line);
        _bar = Ui.Img(track, Ui.Gold, Art.White, "Fill");
        Ui.Fill(_bar.rectTransform, 2, 2, 2, 2);
        _bar.type = Image.Type.Filled; _bar.fillMethod = Image.FillMethod.Horizontal; _bar.fillAmount = 0f;
        _pct = Ui.Label(track, "", 16f, Ui.Semi, Ui.Ink, TextAlignmentOptions.Center);
        Ui.Fill(_pct.rectTransform);
        string[] names = { "LOADING THE MAP", "JOINING THE MATCH", "PREPARING YOUR SOLDIER" };
        for (int i = 0; i < 3; i++)
        {
            _steps[i] = Ui.Label(R, names[i], 18f, Ui.Medium, Ui.Text3, TextAlignmentOptions.Center);
            _steps[i].characterSpacing = 2f;
            Ui.At(_steps[i].rectTransform, 560, 912 + i * 26, 800, 26);
        }

        // room line (bottom left) and the turning ring (bottom right)
        var room = Ui.Label(R, "", 16f, Ui.Medium, Ui.Text3);
        room.characterSpacing = 2f;
        Ui.At(room.rectTransform, 100, 984, 900, 24);
        var st = RoomFlow.State;
        string mode = RoomFlow.Active ? st.mode : RoomSettings.Mode;
        room.text = (RoomFlow.Active && !string.IsNullOrEmpty(st.room) ? "ROOM: " + st.room.ToUpperInvariant() + "   •   " : "") + ModeName(mode) +
                    (RoomFlow.Active ? "   •   " + (st.tod ?? "").ToUpperInvariant() : "");
        var ring = Ui.Img(R, Ui.A(Ui.Line, 0.9f), Art.Ring, "Ring");
        Ui.At(ring.rectTransform, 1716, 900, 84, 84);
        _spin = Ui.Img(R, Ui.Gold, Art.Ring, "Spin");
        Ui.At(_spin.rectTransform, 1716, 900, 84, 84);
        _spin.type = Image.Type.Filled; _spin.fillMethod = Image.FillMethod.Radial360; _spin.fillAmount = 0.22f;
        var dot = Ui.Img(R, Ui.A(Ui.Gold, 0.8f), Art.Dot, "Dot");
        Ui.At(dot.rectTransform, 1748, 932, 20, 20);

        _shown = Time.unscaledTime;
        if (_room != null)
        {
            var cancel = Ui.Label(R, "", 17f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
            cancel.characterSpacing = 2f;
            Ui.At(cancel.rectTransform, 1100, 990, 580, 26);
            cancel.gameObject.AddComponent<Ticker>().tick = () => cancel.text = (GameInput.UsingPad ? "B" : "ESC") + "   CANCEL";
            return;                      // the menus keep the cursor
        }
        Cursor.visible = false;          // the game locks it when our soldier starts (PlayerLook)
    }

    static string ModeName(string m) => m == "TDM" ? "TEAM DEATHMATCH" : m == "DM" ? "DEATHMATCH" : (m ?? "").ToUpperInvariant();

    string SectorText()
    {
        if (MapSector.Active >= 0 && MapSector.Active < MapSector.Names.Length) return MapSector.Names[MapSector.Active].ToUpperInvariant();
        string s = RoomFlow.Active ? RoomFlow.State.sector : RoomSettings.Sector;
        string map = RoomFlow.Active ? RoomFlow.State.map : RoomSettings.MapNames[Mathf.Clamp(RoomSettings.MapIndex, 0, RoomSettings.MapNames.Length - 1)];
        if (!string.IsNullOrEmpty(map) && map.StartsWith("Greybox")) return "TEST MAP";
        if (s == MapSector.FullMap) return "THE WHOLE ISLAND";
        if (s == MapSector.RandomSector || string.IsNullOrEmpty(s)) return "A RANDOM SECTOR";
        return s.ToUpperInvariant();
    }

    int _photoFor = -2;
    void SetPhoto()
    {
        int s = MapSector.Active;
        if (s < 0)
        {
            string n = RoomFlow.Active ? RoomFlow.State.sector : RoomSettings.Sector;
            for (int i = 0; i < MapSector.Names.Length; i++) if (string.Equals(MapSector.Names[i], n, System.StringComparison.OrdinalIgnoreCase)) s = i;
        }
        if (s == _photoFor) return;
        _photoFor = s;
        var pic = s >= 0 ? Resources.Load<Texture2D>("MenuArt/Sector_" + MapSector.Names[s].Replace(" ", "")) : Resources.Load<Texture2D>("MenuArt/Sector_Island");
        if (pic != null)
        {
            _photo.texture = pic; _photo.uvRect = new Rect(0, 0, 1, 1); _photo.color = Color.white;
            var fit = _photo.GetComponent<AspectRatioFitter>() ?? _photo.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = pic.width / (float)Mathf.Max(1, pic.height);
        }
        else
        {
            // the deploy map photo of the sector, dimmed (until sector photos are made)
            SectorPhoto.Apply(_photo, SectorPhoto.View(s, 16f / 9f));
            _photo.color = new Color(0.55f, 0.56f, 0.55f, 1f);
        }
    }

    void ShowTip()
    {
        var t = _tips[_tip % _tips.Length];
        _tipTitle.text = "FIELD BRIEFING: " + t.title;
        _tipBody.text = t.body;
        _nextTip = Time.unscaledTime + 9f;
    }

    // only what is true in this game
    static Tip[] Tips()
    {
        string K(Act a) => "[" + GameInput.Prompt(a).ToUpperInvariant() + "]";
        return new[]
        {
            new Tip { title = "RED DOT", body = "An enemy shows a small red dot only when you look straight at them from close range. Far away, you must spot them yourself." },
            new Tip { title = "CAPTURE POINTS", body = "Standing on a point scores +1 every second. Once the point is yours it scores nothing more, so move on to the next one." },
            new Tip { title = "WARFARE", body = "RED attacks the six sectors one after the other. Every sector has its own time: take all its points before it runs out." },
            new Tip { title = "ARMORY", body = "Just died? Press " + K(Act.WeaponMenu) + " in the first five seconds to change your guns and attachments. Your build is saved for every gun." },
            new Tip { title = "SUPPRESSORS", body = "A suppressor hides your muzzle flash, so enemies far away have a harder time finding where the shots come from." },
            new Tip { title = "AIM BEFORE YOU SHOOT", body = "Aiming " + K(Act.Aim) + " pulls the shots together. Running and jumping spread them out." },
            new Tip { title = "SMOKE", body = "Throw smoke before crossing open ground. It blocks sight for both sides, so use it to move, not to fight." },
            new Tip { title = "GRENADES", body = "Pick a grenade with " + K(Act.NextGrenade) + " and throw it with " + K(Act.Grenade) + ". Flash and stun stop a room before you go in." },
            new Tip { title = "DEPLOY", body = "In Capture and Warfare open the deploy map " + K(Act.Deploy) + " to choose where you spawn." },
            new Tip { title = "FOG", body = "Thick fog hides you at range, and hides them too. Listen for steps and shots." },
            new Tip { title = "RELOAD IN COVER", body = "Reload " + K(Act.Reload) + " behind cover. Your sidearm " + K(Act.Sidearm) + " is faster than a reload when someone is close." },
            new Tip { title = "BOTS", body = "Bots fill the free places in a room and step aside when a player joins." },
        };
    }

    protected override void Update()
    {
        base.Update();
        if (Time.unscaledTime > _nextTip) { _tip++; ShowTip(); }
        _spin.rectTransform.localRotation = Quaternion.Euler(0, 0, -Time.unscaledTime * 220f);
        SetPhoto();

        if (_room != null) { RoomUpdate(); return; }
        var op = NetworkManager.loadingSceneAsync;
        var active = SceneManager.GetActiveScene();
        bool mapIn = MenuFlow.IsMap(active.path) && op == null;
        if (mapIn && _sceneAt < 0f) _sceneAt = Time.unscaledTime;
        bool joined = mapIn && NetworkClient.ready;
        bool soldier = joined && NetworkClient.localPlayer != null;

        float p;
        if (!mapIn) p = op != null ? Mathf.Clamp01(op.progress / 0.9f) * 0.75f : Mathf.Min(0.1f, (Time.unscaledTime - _shown) * 0.05f);
        else if (!joined) p = 0.8f;
        else if (!soldier) p = 0.9f;
        else p = 1f;
        _bar.fillAmount = Mathf.MoveTowards(_bar.fillAmount, p, Time.unscaledDeltaTime * 1.5f);
        int pc = Mathf.RoundToInt(_bar.fillAmount * 100f);
        _pct.text = pc + "%";
        _pct.color = _bar.fillAmount > 0.5f ? Ui.Ink : Ui.Text2;
        _deploy.text = "DEPLOYING TO " + SectorText() + "...  (" + pc + "%)";
        string map = RoomFlow.Active && !string.IsNullOrEmpty(RoomFlow.State.map) ? RoomFlow.State.map : RoomSettings.MapNames[Mathf.Clamp(RoomSettings.MapIndex, 0, 1)];
        _sub.text = map.ToUpperInvariant() + "   //   SECTOR: " + SectorText() + "   //   BUILD v" + Ui.Version;
        Step(0, mapIn, true);
        Step(1, joined, mapIn);
        Step(2, soldier, joined);

        // in: the HUD takes over (a short beat at 100% so the bar is seen full)
        if (soldier && _bar.fillAmount >= 0.999f)
        {
            if (_doneAt < 0f) _doneAt = Time.unscaledTime;
            if (Time.unscaledTime - _doneAt > 0.35f) { Root.Clear(); return; }
        }
        // safety: never stuck on this screen once the map is in (spectators, a slow host)
        if (mapIn && Time.unscaledTime - _sceneAt > 30f) Root.Clear();
        // the connection dropped while loading: Mirror goes back to the main menu by itself (offline scene)
    }

    // making / joining a room: the service, the room, the waiting room
    void RoomUpdate()
    {
        bool joining = _room == "JOINING";
        bool netUp = NetworkServer.active || NetworkClient.active;
        bool inRoom = RoomFlow.InRoom && !Lobby.Working;
        float t = Time.unscaledTime - _roomAt;
        float p = inRoom ? 1f : netUp ? 0.8f : Mathf.Min(0.7f, 0.08f + t * 0.12f);
        _bar.fillAmount = Mathf.MoveTowards(_bar.fillAmount, p, Time.unscaledDeltaTime * 1.5f);
        int pc = Mathf.RoundToInt(_bar.fillAmount * 100f);
        _pct.text = pc + "%";
        _pct.color = _bar.fillAmount > 0.5f ? Ui.Ink : Ui.Text2;
        _deploy.text = (joining ? "JOINING THE ROOM" : "MAKING YOUR ROOM") + "...  (" + pc + "%)";
        _sub.text = (Lobby.Lan ? "LOCAL NETWORK" : "ONLINE") + "   //   " + ModeName(RoomSettings.Mode) + "   //   BUILD v" + Ui.Version;
        string[] names = joining ? new[] { "FINDING THE ROOM", "CONNECTING TO THE HOST", "OPENING THE WAITING ROOM" }
                                 : new[] { "CONTACTING THE ONLINE SERVICE", "MAKING THE ROOM", "OPENING THE WAITING ROOM" };
        bool[] done = { t > 0.6f || netUp, netUp, inRoom };
        for (int i = 0; i < 3; i++)
        {
            bool started = i == 0 || done[i - 1];
            _steps[i].text = names[i] + (done[i] ? "  <color=#80C474>DONE</color>" : started ? "..." : "");
            _steps[i].color = done[i] ? Ui.Text2 : started ? Ui.Text : Ui.Text3;
        }
        if (inRoom && _bar.fillAmount >= 0.999f)
        {
            if (_doneAt < 0f) _doneAt = Time.unscaledTime;
            if (Time.unscaledTime - _doneAt > 0.3f) Root.Pop();          // the play screen opens the waiting room
            return;
        }
        // it failed (the menus show why) or was cancelled
        if (!Lobby.Working && !netUp && t > 0.5f) Root.Pop();
    }

    void Step(int i, bool done, bool started)
    {
        string baseName = i == 0 ? "LOADING THE MAP" : i == 1 ? "JOINING THE MATCH" : "PREPARING YOUR SOLDIER";
        _steps[i].text = baseName + (done ? "  <color=#80C474>DONE</color>" : started ? "..." : "");
        _steps[i].color = done ? Ui.Text2 : started ? Ui.Text : Ui.Text3;
    }

}
