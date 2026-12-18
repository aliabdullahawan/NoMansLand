using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The notice after the boot screen (Settings > Game > Notice at Start turns it off): early access, photosensitivity
// and online play - only what is true for this game. The panel of the user's picture is painted over with a live one;
// its language buttons become the "show at every start" switch (the game is in English only for now).
public class NoticeScreen : MenuScreen
{
    public override bool CanBack => false;
    public System.Action onAccept;
    W.Btn _accept;
    bool _done;

    protected override void Build()
    {
        Ui.Fill(Ui.Img(Full, Color.black, null, "Black").rectTransform);
        bool clean = Resources.Load<Texture2D>("MenuArt/NoticeBackgroundClean") != null;
        var pic = Pic.Make(Full, clean ? "MenuArt/NoticeBackgroundClean" : "MenuArt/NoticeBackground");

        // title box
        var head = Pic.Area(pic, 326, 95, 1020, 151, "Title");
        Ui.Fill(Ui.Img(head, new Color32(22, 24, 24, 255), null, "Bg").rectTransform, -2, -2, -2, -2);
        Ui.Frame(head, Ui.GoldDim, -2);
        var mark = Ui.Img(head, Ui.Gold, null, "Mark");
        Ui.Pin(mark.rectTransform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(34f, 34f));
        var ex = Ui.Label(mark.rectTransform, "!", 30f, Ui.Bold, Ui.Ink, TextAlignmentOptions.Center); Ui.Fill(ex.rectTransform);
        var title = Ui.Label(head, "NO MAN'S LAND  —  NOTICE BEFORE YOU PLAY", 36f, Ui.Semi, Ui.Cream, TextAlignmentOptions.Center);
        Ui.Fill(title.rectTransform, 70, 0, 20, 0);
        title.characterSpacing = 1.5f;

        // body
        var body = Pic.Area(pic, 326, 166, 1020, 576, "Body");
        Ui.Fill(Ui.Img(body, new Color32(17, 19, 19, 255), null, "Bg").rectTransform, -2, -2, -2, -2);
        Ui.Frame(body, Ui.LineSoft, -2);
        var text = Ui.Label(body, Text(), 24f, Ui.Regular, new Color32(214, 212, 204, 255), TextAlignmentOptions.Center);
        Ui.Fill(text.rectTransform, 40, 26, 40, 20);
        text.textWrappingMode = TextWrappingModes.Normal; text.overflowMode = TextOverflowModes.Overflow;
        text.lineSpacing = -4f; text.paragraphSpacing = 14f;
        text.enableAutoSizing = true; text.fontSizeMin = 16f; text.fontSizeMax = 24f;

        // the language row: one switch instead (English only for now)
        var bar = Pic.Area(pic, 340, 594, 1006, 638, "LanguageBar");
        Ui.Fill(Ui.Img(bar, new Color32(17, 19, 19, 255), null, "Bg").rectTransform, -4, -4, -4, -4);
        Ui.Frame(bar, Ui.LineSoft, -4);
        var row = Pic.Area(pic, 536, 600, 812, 632, "Row");
        var chk = W.Check(row, "SHOW THIS NOTICE AT EVERY START", () => GameSettings.Data.notice, v => { GameSettings.Data.notice = v; GameSettings.Save(); }, 0, 0, 0);
        var cr = (RectTransform)chk.transform; Ui.Fill(cr);
        var cl = chk.GetComponentInChildren<TextMeshProUGUI>(); cl.fontSize = 23f; cl.font = Ui.Medium; cl.characterSpacing = 1.5f;

        // accept: a filled button over the painted one
        var ab = Pic.Area(pic, 486, 676, 858, 724, "Accept");
        _accept = W.Button(ab, "ACCEPT & CONTINUE", Accept, true, 30f);
        Ui.Fill(_accept.rt);
        Filled(_accept);

        // the painted corner lines
        if (!clean)
        {
            Pic.Plate(pic, 0, 728, 170, 756, 0.95f);
            Pic.Plate(pic, 1150, 728, 1344, 756, 0.95f);
        }
        Pic.Text(pic, 10, 734, 300, 752, "BUILD v" + Ui.Version + "  //  EARLY ACCESS", 17f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineLeft).characterSpacing = 1.5f;
        var on = Pic.Text(pic, 1000, 734, 1334, 752, "", 17f, Ui.Medium, Ui.Text2, TextAlignmentOptions.MidlineRight);
        on.characterSpacing = 1.5f;
        on.gameObject.AddComponent<Ticker>().tick = () => on.text = Lobby.Online ? "ONLINE: SIGNED IN" : "OFFLINE: LAN ONLY";

        // nav: switch <-> accept
        var a = _accept.sel.navigation; a.mode = Navigation.Mode.Explicit; a.selectOnUp = chk; _accept.sel.navigation = a;
        var c = chk.navigation; c.mode = Navigation.Mode.Explicit; c.selectOnDown = _accept.sel; chk.navigation = c;
    }

    /// <summary>The cream button of the pictures (one per screen: the main action).</summary>
    public static void Filled(W.Btn b)
    {
        void Paint()
        {
            bool f = b.sel.Focused;
            b.bg.color = f ? new Color32(240, 228, 190, 255) : Ui.Cream;
            b.frame.color = f ? Color.white : new Color32(250, 240, 205, 255);
            b.text.color = Ui.Ink;
        }
        b.sel.onFocus = _ => Paint();
        Paint();
    }

    static string Text()
    {
        const string h = "<font-weight=600><color=#E4DCC0>", e = "</color></font-weight>";
        return h + "<size=118%>WELCOME, SOLDIER.</size>\nTHIS IS AN EARLY ACCESS BUILD OF A TACTICAL TEAM SHOOTER." + e + "\n" +
               h + "EARLY ACCESS  v" + Ui.Version + e + "\n" +
               "The game is still being made. Maps, weapons, balance and menus will change, and you may find bugs. " +
               "Your settings and loadout are saved on this device.\n" +
               h + "PHOTOSENSITIVITY WARNING" + e + "\n" +
               "Muzzle flashes, explosions, flash grenades and fast changes of light are part of the game. If you have ever had " +
               "a seizure or epilepsy, ask a doctor before playing. Stop at once if you feel dizzy or unwell.\n" +
               h + "ONLINE PLAY" + e + "\n" +
               "Online rooms run through Epic Online Services. Everybody in your room sees your callsign.";
    }

    protected override Selectable First => _accept?.sel;

    void Accept()
    {
        if (_done) return;
        _done = true;
        var a = onAccept;
        if (a != null) a();
        else MenuFlow.ShowMain();
    }

    protected override void Update()
    {
        base.Update();
        var k = Keyboard.current;
        if (!_done && k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) && OpenedFrame != Time.frameCount)
        {
            UiSound.Click();
            Accept();
        }
    }
}
