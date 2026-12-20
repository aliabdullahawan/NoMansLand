using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Esc / Start in a match. The match keeps running (it is online), so the world stays visible behind a light wash.
public class PauseScreen : MenuScreen
{
    TextMeshProUGUI _score, _time;
    W.Btn _resume;

    protected override void Build()
    {
        Ui.Backdrop(Full, 0.72f);
        R.SetAsLastSibling();
        // left: the menu
        var col = Ui.At(Ui.Rect("Menu", R), 120, 250, 520, 560);
        var small = Ui.Label(col, "MATCH PAUSED  •  " + ModeName(), 20f, Ui.Semi, Ui.Gold);
        small.characterSpacing = 3f;
        Ui.At(small.rectTransform, 0, 0, 520, 28);
        var big = Ui.Label(col, "NO MAN'S LAND", 64f, Ui.Bold, Ui.Text);
        big.characterSpacing = 2f;
        Ui.At(big.rectTransform, 0, 30, 620, 76);
        var map = Ui.Label(col, MapName().ToUpperInvariant(), 20f, Ui.Medium, Ui.Text2);
        map.characterSpacing = 2f;
        Ui.At(map.rectTransform, 2, 104, 520, 26);

        float y = 160;
        _resume = Item(col, "RESUME", () => PauseMenu.Close(), ref y);
        Item(col, "SETTINGS", () => { SettingsScreen.StartTab = 0; Root.Push<SettingsScreen>(); }, ref y);
        Item(col, GameInput.UsingPad ? "CONTROLLER" : "CONTROLS", () => { SettingsScreen.StartTab = GameInput.UsingPad ? 3 : 2; Root.Push<SettingsScreen>(); }, ref y);
        Item(col, NetworkServer.active ? "END MATCH & LEAVE" : "LEAVE MATCH", AskLeave, ref y);

        // right: the state of the match
        var info = Ui.Section(R, "MATCH STATUS", 1250, 250, 550, 300);
        _score = Ui.Label(info, "", 26f, Ui.Semi, Ui.Text, TextAlignmentOptions.TopLeft);
        Ui.At(_score.rectTransform, 24, 20, 500, 120);
        _score.textWrappingMode = TextWrappingModes.Normal;
        _time = Ui.Label(info, "", 20f, Ui.Medium, Ui.Text2, TextAlignmentOptions.TopLeft);
        Ui.At(_time.rectTransform, 24, 150, 500, 80);
        _time.textWrappingMode = TextWrappingModes.Normal;
        var warn = Ui.Label(R, "THE MATCH KEEPS RUNNING WHILE THIS MENU IS OPEN.", 18f, Ui.Medium, Ui.Warn);
        warn.characterSpacing = 2f;
        Ui.At(warn.rectTransform, 1250, 562, 560, 26);

        W.HintBar(R, 34).Add("<Keyboard>/escape", "<Gamepad>/start", "RESUME", () => PauseMenu.Close())
                        .Add("<Keyboard>/enter", "<Gamepad>/buttonSouth", "SELECT");
    }

    W.Btn Item(RectTransform col, string label, System.Action a, ref float y)
    {
        var b = W.MenuItem(col, label, a);
        Ui.At(b.rt, 0, y, 440, 56);
        b.text.alignment = TextAlignmentOptions.MidlineLeft;
        b.text.rectTransform.offsetMin = new Vector2(24, 0);
        y += 64;
        return b;
    }

    protected override Selectable First => _resume?.sel;

    internal static string ModeName()
    {
        switch (Match.Mode)
        {
            case MatchMode.TDM: return "TEAM DEATHMATCH";
            case MatchMode.DM: return "DEATHMATCH";
            case MatchMode.Capture: return "CAPTURE";
            case MatchMode.Warfare: return "WARFARE";
        }
        return Match.Mode.ToString().ToUpperInvariant();
    }

    internal static string MapName()
    {
        string s = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        for (int i = 0; i < RoomSettings.MapScenes.Length; i++) if (RoomSettings.MapScenes[i] == s) return RoomSettings.MapNames[i];
        return s;
    }

    void AskLeave()
    {
        bool host = NetworkServer.active;
        Dialog.Ask(host ? "END THE MATCH?" : "LEAVE THE MATCH?",
            host ? "You are the host. Leaving closes the room and sends every player back to the menu."
                 : "You will go back to the main menu. You can join again from the room list while the match runs.",
            host ? "END & LEAVE" : "LEAVE", () => { PauseMenu.Close(); EosLobbyHUD.LeaveMatch(); });
    }

    public override void Back() => PauseMenu.Close();

    protected override void Update()
    {
        base.Update();
        if (_score == null) return;
        if (Match.FFA) _score.text = "<color=#E4E2DB>FREE FOR ALL</color>\nFIRST TO " + (Match.Limit > 0 ? Match.Limit.ToString() : "—") + " ELIMINATIONS";
        else _score.text = "<color=#C44A3E>RED  " + Match.Score[0] + "</color>     <color=#4E80C4>" + Match.Score[1] + "  BLUE</color>";
        double t = Match.Timed ? Match.Remaining : Match.Elapsed;
        int m = Mathf.Max(0, (int)(t / 60)), s = Mathf.Max(0, (int)(t % 60));
        _time.text = (Match.Timed ? "TIME LEFT  " : "TIME PLAYED  ") + m.ToString("00") + ":" + s.ToString("00")
                   + (Match.Warfare ? "\nSECTOR " + (Match.Stage + 1) + " OF 6" : "") + (Match.Over ? "\nMATCH OVER" : "");
        // Start also closes it (Esc is handled as Back)
        var gp = UnityEngine.InputSystem.Gamepad.current;
        if (gp != null && gp.startButton.wasPressedThisFrame && OpenedFrame != Time.frameCount && !Dialog.IsOpen) PauseMenu.Close();
    }
}
