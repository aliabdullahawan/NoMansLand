using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The main menu (reference: the main-menu picture): the wordmark and the top bar, your callsign and soldier at the top
// right, the title and the list in the middle, the early-access note bottom left and "now playing" bottom right. Your
// soldier stands on the left in the 3D scene behind (MenuStage); at the lowest graphics levels a still picture instead.
public class MainMenuScreen : MenuScreen
{
    public override bool CanBack => false;
    W.Btn _play;
    TextMeshProUGUI _name, _soldier, _status;
    readonly System.Collections.Generic.List<UiSel> _list = new System.Collections.Generic.List<UiSel>();

    protected override void Build()
    {
        MenuStage.Show(MenuStage.View.Main);
        // readable over any 3D view: darker at the top, the bottom and the right half, the soldier stays clear on the left
        var top = Ui.Img(Full, new Color(0.03f, 0.04f, 0.05f, 0.85f), Art.FadeUp, "TopShade");
        top.rectTransform.anchorMin = new Vector2(0, 0.72f); top.rectTransform.anchorMax = Vector2.one;
        top.rectTransform.offsetMin = top.rectTransform.offsetMax = Vector2.zero; top.rectTransform.localScale = new Vector3(1, -1, 1);
        var bottom = Ui.Img(Full, new Color(0.03f, 0.04f, 0.05f, 0.8f), Art.FadeUp, "BottomShade");
        bottom.rectTransform.anchorMin = Vector2.zero; bottom.rectTransform.anchorMax = new Vector2(1, 0.32f);
        bottom.rectTransform.offsetMin = bottom.rectTransform.offsetMax = Vector2.zero;
        var right = Ui.Img(Full, new Color(0.03f, 0.04f, 0.05f, 0.55f), Art.FadeRight, "RightShade");
        right.rectTransform.anchorMin = new Vector2(0.35f, 0); right.rectTransform.anchorMax = Vector2.one;
        right.rectTransform.offsetMin = right.rectTransform.offsetMax = Vector2.zero; right.rectTransform.localScale = new Vector3(-1, 1, 1);
        if (!MenuStage.Has3D) Ui.Backdrop(Full, 0.55f);
        R.SetAsLastSibling();

        // your callsign and soldier (click to rename)
        var card = Ui.At(Ui.Rect("Card", R), 1360, 44, 512, 86);
        _name = Ui.Label(card, "", 34f, Ui.Semi, Ui.Text, TextAlignmentOptions.MidlineRight);
        Ui.At(_name.rectTransform, 0, 0, 512, 44);
        _name.raycastTarget = true;
        W.AddClick(_name.gameObject, Rename);
        _soldier = Ui.Label(card, "", 21f, Ui.Medium, Ui.Gold, TextAlignmentOptions.MidlineRight);
        _soldier.characterSpacing = 2f;
        Ui.At(_soldier.rectTransform, 0, 46, 512, 28);

        // title and list
        var title = Ui.Label(R, "NO MAN'S LAND", 150f, Ui.Bold, Ui.Cream, TextAlignmentOptions.Center);
        title.characterSpacing = 1f;
        Ui.At(title.rectTransform, 700, 330, 1000, 160);
        float y = 520;
        _play = Item("PLAY", OpenPlay, ref y);
        Item("ARMORY", OpenArmory, ref y);
        Item("SETTINGS", OpenSettings, ref y);
        Item("EXIT GAME", AskExit, ref y);
        _status = Ui.Label(R, "", 19f, Ui.Medium, Ui.Text2, TextAlignmentOptions.Center);
        _status.characterSpacing = 1.5f;
        Ui.At(_status.rectTransform, 700, y + 10, 1000, 26);

        // early access note
        var note = Ui.At(Ui.Rect("Note", R), 52, 806, 640, 98);
        Ui.Fill(Ui.Img(note, new Color32(18, 22, 26, 225), null, "Bg").rectTransform);
        Ui.Frame(note, Ui.LineSoft);
        var mark = Ui.Img(note, Ui.Gold, null, "Mark");
        Ui.At(mark.rectTransform, 16, 14, 24, 24);
        var ex = Ui.Label(mark.rectTransform, "!", 21f, Ui.Bold, Ui.Ink, TextAlignmentOptions.Center); Ui.Fill(ex.rectTransform);
        var nh = Ui.Label(note, "<color=#D0BA80>ATTENTION!</color>  EARLY ACCESS BUILD v" + Ui.Version + "  —  NO MAN'S LAND", 21f, Ui.Semi, Ui.Text);
        Ui.At(nh.rectTransform, 52, 12, 580, 28);
        var nb = Ui.Label(note, "The game is still being made: maps, weapons and balance will change, and you may meet bugs. See you on the front line.", 18f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
        nb.textWrappingMode = TextWrappingModes.Normal;
        Ui.At(nb.rectTransform, 18, 46, 610, 50);

        var music = MusicWidget.Make(R, 1412, 806, 460);
        music.LinkUp(_list[_list.Count - 1]);
        var last = _list[_list.Count - 1].navigation; last.selectOnDown = music.prev; _list[_list.Count - 1].navigation = last;

        W.HintBar(R, 30).Add("<Keyboard>/enter", "<Gamepad>/buttonSouth", "SELECT");
    }

    W.Btn Item(string label, System.Action a, ref float y)
    {
        var b = W.MenuItem(R, label, a);
        Ui.At(b.rt, 1008, y, 384, 58);
        y += 66;
        if (_list.Count > 0)
        {
            var p = _list[_list.Count - 1];
            var n1 = p.navigation; n1.mode = Navigation.Mode.Explicit; n1.selectOnDown = b.sel; p.navigation = n1;
            var n2 = b.sel.navigation; n2.mode = Navigation.Mode.Explicit; n2.selectOnUp = p; b.sel.navigation = n2;
        }
        else { var n = b.sel.navigation; n.mode = Navigation.Mode.Explicit; b.sel.navigation = n; }
        _list.Add(b.sel);
        return b;
    }

    protected override Selectable First => _play?.sel;

    void OpenPlay() => Root.Push<PlayScreen>();
    void OpenArmory() => Root.Push<ArmoryScreen>();
    void OpenSettings() { SettingsScreen.StartTab = 0; Root.Push<SettingsScreen>(); }

    void AskExit() => Dialog.Ask("EXIT GAME", "Close No Man's Land and go back to the desktop?", "EXIT", Quit);

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public static void AskCallsign(System.Action after = null)
    {
        Dialog.AskText("CALLSIGN", "The name everybody in your room sees. Up to 16 letters and numbers.", "Callsign", false, "SAVE", s =>
        {
            s = RoomSettings.CleanName(s);
            if (s.Length == 0) return;
            RoomSettings.PlayerName = s;
            try { PlayerPrefs.SetString("playerName", s); PlayerPrefs.Save(); } catch { }
            after?.Invoke();
        }, RoomSettings.PlayerName);
    }

    void Rename() => AskCallsign(null);

    public override void Show() { base.Show(); MenuStage.Show(MenuStage.View.Main); }

    protected override void Update()
    {
        base.Update();
        _name.text = (RoomSettings.PlayerName ?? "PLAYER").ToUpperInvariant() + "  <size=70%><color=#6A7278>EDIT</color></size>";
        _soldier.text = "SOLDIER  •  " + ArmoryScreen.SoldierName(RoomSettings.Skin);
        string online = Lobby.Online ? "ONLINE SERVICES: SIGNED IN" : "OFFLINE: LOCAL NETWORK (LAN) ONLY";
        string pad = GameInput.Pad == PadKind.None ? "" : "   |   CONTROLLER: " + (GameInput.Pad == PadKind.PlayStation ? "PLAYSTATION" : GameInput.Pad == PadKind.Xbox ? "XBOX" : "CONNECTED");
        _status.text = online + pad;
    }
}
