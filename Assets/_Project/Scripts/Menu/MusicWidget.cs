using TMPro;
using UnityEngine;
using UnityEngine.UI;

// "NOW PLAYING" box of the main menu and the waiting room: track, artist, time, previous / next and the track list
// (SHUFFLE ALL or one track on repeat - the same choice as Settings > Audio, saved).
public class MusicWidget : MonoBehaviour
{
    TextMeshProUGUI _title, _artist, _time, _mode;
    Image _bar;
    public UiSel prev, next, list;
    RectTransform _rt;

    public static MusicWidget Make(RectTransform parent, float x, float y, float w = 460f)
    {
        var rt = Ui.At(Ui.Rect("Music", parent), x, y, w, 118);
        Ui.Fill(Ui.Img(rt, Ui.Panel, null, "Bg").rectTransform);
        Ui.Frame(rt, Ui.LineSoft);
        var m = rt.gameObject.AddComponent<MusicWidget>();
        m._rt = rt;
        var head = Ui.Label(rt, "NOW PLAYING", 15f, Ui.Semi, Ui.Gold);
        head.characterSpacing = 3f;
        Ui.At(head.rectTransform, 16, 10, 200, 20);
        m._mode = Ui.Label(rt, "", 15f, Ui.Medium, Ui.Text3, TextAlignmentOptions.MidlineRight);
        m._mode.characterSpacing = 2f;
        Ui.At(m._mode.rectTransform, w - 216, 10, 200, 20);
        m._title = Ui.Label(rt, "", 25f, Ui.Semi, Ui.Text);
        Ui.At(m._title.rectTransform, 16, 31, w - 170, 32);
        m._title.overflowMode = TextOverflowModes.Ellipsis;
        m._artist = Ui.Label(rt, "", 18f, Ui.Regular, Ui.Text2);
        Ui.At(m._artist.rectTransform, 16, 62, w - 170, 24);
        m._artist.overflowMode = TextOverflowModes.Ellipsis;
        var track = Ui.At(Ui.Rect("Track", rt), 16, 96, w - 124, 4);
        Ui.Fill(Ui.Img(track, Ui.LineSoft, null, "Bg").rectTransform);
        m._bar = Ui.Img(track, Ui.GoldDim, null, "Fill");
        m._bar.rectTransform.anchorMin = Vector2.zero; m._bar.rectTransform.anchorMax = new Vector2(0f, 1f);
        m._bar.rectTransform.offsetMin = m._bar.rectTransform.offsetMax = Vector2.zero;
        m._time = Ui.Label(rt, "", 15f, Ui.Medium, Ui.Text3, TextAlignmentOptions.MidlineRight);
        Ui.At(m._time.rectTransform, w - 104, 88, 90, 20);

        m.prev = Small(rt, Art.ChevronLeft, w - 148, 38, () => { MenuMusic.Step(-1); });
        m.next = Small(rt, Art.ChevronRight, w - 104, 38, () => { MenuMusic.Step(1); });
        var lb = W.Button(rt, "LIST", null, false, 16f);
        Ui.At(lb.rt, w - 60, 38, 46, 40);
        m.list = lb.sel;
        lb.sel.onClick = () => m.OpenList();
        Chain(m.prev, m.next, m.list);
        return m;
    }

    static UiSel Small(RectTransform parent, Sprite icon, float x, float y, System.Action click)
    {
        var rt = Ui.At(Ui.Rect("Btn", parent), x, y, 40, 40);
        var bg = rt.gameObject.AddComponent<Image>(); bg.color = new Color32(20, 25, 30, 200);
        var fr = Ui.Frame(rt, Ui.Line);
        var ic = Ui.Img(rt, Ui.Text, icon, "Icon"); Ui.Fill(ic.rectTransform, 6, 6, 6, 6);
        var s = rt.gameObject.AddComponent<UiSel>();
        s.targetGraphic = bg;
        s.onClick = click;
        s.onFocus = f => { fr.color = f ? Ui.Gold : Ui.Line; ic.color = f ? Ui.Gold : Ui.Text; bg.color = f ? (Color)Ui.GoldFill : new Color32(20, 25, 30, 200); };
        return s;
    }

    static void Chain(params UiSel[] s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            var n = s[i].navigation; n.mode = Navigation.Mode.Explicit;
            n.selectOnLeft = i > 0 ? s[i - 1] : null;
            n.selectOnRight = i < s.Length - 1 ? s[i + 1] : null;
            s[i].navigation = n;
        }
    }

    /// <summary>Up from the three buttons goes to this (the screen's last item).</summary>
    public void LinkUp(Selectable up)
    {
        foreach (var s in new[] { prev, next, list }) { var n = s.navigation; n.selectOnUp = up; s.navigation = n; }
    }

    void OpenList()
    {
        int n = MenuMusic.Names.Length;
        var opts = new string[n + 1];
        opts[0] = "SHUFFLE ALL TRACKS";
        for (int i = 0; i < n; i++) opts[i + 1] = MenuMusic.Names[i] + (MenuMusic.Artists[i].Length > 0 ? "  —  " + MenuMusic.Artists[i] : "");
        Popup.Open((RectTransform)list.transform, opts, GameSettings.Data.musicTrack + 1, k => MenuMusic.Choose(k - 1));
    }

    void Update()
    {
        int c = MenuMusic.Current;
        bool off = GameSettings.Data.music <= 0.001f;
        if (off) { _title.text = "MUSIC IS OFF"; _artist.text = "Turn it up in Settings > Audio"; }
        else if (c < 0 || c >= MenuMusic.Names.Length) { _title.text = MenuMusic.Names.Length == 0 ? "NO MUSIC FOUND" : "STARTING..."; _artist.text = ""; }
        else { _title.text = MenuMusic.Names[c]; _artist.text = MenuMusic.Artists[c]; }
        _mode.text = GameSettings.Data.musicTrack < 0 ? "SHUFFLE" : "REPEAT ONE";
        float len = MenuMusic.Length, pos = MenuMusic.Position;
        _bar.rectTransform.anchorMax = new Vector2(len > 0f ? Mathf.Clamp01(pos / len) : 0f, 1f);
        _time.text = len > 0f ? Clock(pos) + " / " + Clock(len) : "";
    }

    static string Clock(float s) { int t = Mathf.Max(0, Mathf.FloorToInt(s)); return t / 60 + ":" + (t % 60).ToString("00"); }
}
