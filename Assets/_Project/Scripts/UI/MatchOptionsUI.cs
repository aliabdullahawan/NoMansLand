using UnityEngine;

// The match options of the host, drawn inside the lobby panel (EOS) and the LAN panel: mode, sector, players, limits.
public static class MatchOptionsUI
{
    static GUIStyle _help, _head, _pick;

    static readonly string[] AllAreas = Join(MapSector.Names, MapSector.RandomSector, MapSector.FullMap);
    static readonly string[] OneSector = Join(MapSector.Names, MapSector.RandomSector);
    static string[] Players(int mode) => _players[mode] ?? (_players[mode] = System.Array.ConvertAll(RoomSettings.Choices(mode), n =>
        mode == 1 ? n + " players" : mode == 0 ? n / 2 + " v " + n / 2 : n + "  (" + n / 2 + " v " + n / 2 + ")"));
    static readonly string[][] _players = new string[4][];
    static readonly string[] Scores = System.Array.ConvertAll(RoomSettings.ScoreChoices, n => n.ToString());
    static readonly string[] Times = System.Array.ConvertAll(RoomSettings.TimeChoices, n => n == 0 ? "None" : n.ToString());

    static string[] Join(string[] a, params string[] b)
    {
        var l = new System.Collections.Generic.List<string>(a);
        l.AddRange(b);
        return l.ToArray();
    }

    static void Styles()
    {
        if (_help != null && _pick.onNormal.background != null) return;
        _help = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
        _head = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 14, normal = { textColor = new Color(1f, 0.8f, 0.25f) } };
        // the chosen value stands out: dark text on gold
        var gold = new Texture2D(16, 16) { hideFlags = HideFlags.HideAndDontSave };
        var px = new Color[256];
        for (int i = 0; i < 256; i++) px[i] = new Color(1f, 0.76f, 0.2f);
        gold.SetPixels(px); gold.Apply();
        _pick = new GUIStyle(GUI.skin.button);
        foreach (var s in new[] { _pick.onNormal, _pick.onHover, _pick.onActive, _pick.onFocused }) { s.background = gold; s.textColor = Color.black; }
    }

    static void Label(string t) => GUILayout.Label(t, GUILayout.Width(52));

    static int Pick(string label, int value, string[] names, int perRow)
    {
        GUILayout.BeginHorizontal();
        Label(label);
        value = GUILayout.SelectionGrid(Mathf.Clamp(value, 0, names.Length - 1), names, perRow, _pick);
        GUILayout.EndHorizontal();
        return value;
    }

    // What wins the match: the score for Capture, the kills for TDM / DM, the clock of every sector for Warfare.
    static void WinRule(int mode)
    {
        GUILayout.BeginVertical(GUI.skin.box);
        if (mode == 2)
        {
            GUILayout.Label("MAX SCORE  -  first team to reach it WINS", _head);
            int i = GUILayout.SelectionGrid(Mathf.Max(0, System.Array.IndexOf(RoomSettings.ScoreChoices, RoomSettings.ScoreLimit)), Scores, 6, _pick, GUILayout.Height(28));
            RoomSettings.ScoreLimit = RoomSettings.ScoreChoices[i];
            GUILayout.Label("The match ends when a team has " + RoomSettings.ScoreLimit + " points.");
        }
        else if (mode < 2)
        {
            GUILayout.Label("MAX KILLS  -  first " + (mode == 0 ? "team" : "player") + " to reach it WINS", _head);
            GUILayout.BeginHorizontal();
            float k = GUILayout.HorizontalSlider(RoomSettings.KillLimit, RoomSettings.MinKills, RoomSettings.MaxKills, GUILayout.MinWidth(160f));
            RoomSettings.KillLimit = Mathf.RoundToInt(k / RoomSettings.KillStep) * RoomSettings.KillStep;
            GUILayout.Label(RoomSettings.KillLimit + " kills", GUILayout.Width(80));
            GUILayout.EndHorizontal();
        }
        else
        {
            GUILayout.Label("TIME FOR EVERY SECTOR", _head);
            string t = "";
            for (int s = 0; s < Match.SectorMinutes.Length; s++)
                t += (s == 0 ? "" : s == 3 ? "\n" : "     ") + (s + 1) + " " + MapSector.Names[s] + ": " + Match.SectorMinutes[s] + " min";
            GUILayout.Label(t);
        }
        GUILayout.EndVertical();
    }

    public static void Draw()
    {
        Styles();
        bool plan = RoomSettings.MapIndex == 0;       // the test map has no capture points
        var modes = plan ? RoomSettings.ModeNames : new[] { RoomSettings.ModeNames[0], RoomSettings.ModeNames[1] };
        int mode = Pick("Mode", System.Array.IndexOf(modes, RoomSettings.Mode), modes, 4);
        RoomSettings.Mode = modes[mode];
        GUILayout.Label(RoomSettings.ModeHelp[mode], _help);
        WinRule(mode);

        RoomSettings.MaxHumans = RoomSettings.Choices(mode)[Pick("Players", System.Array.IndexOf(RoomSettings.Choices(mode), RoomSettings.MaxHumans), Players(mode), 3)];

        if (plan && mode == 2 && RoomSettings.MaxHumans == 32) GUILayout.Label("32 players fight on the full map: all 19 points.");
        else if (plan && mode != 3)
        {
            var areas = mode == 2 ? AllAreas : OneSector;
            RoomSettings.Sector = areas[Pick("Area", System.Array.IndexOf(areas, RoomSettings.Sector), areas, 4)];
        }

        if (mode != 3)
            RoomSettings.TimeLimit = RoomSettings.TimeChoices[Pick("Minutes", System.Array.IndexOf(RoomSettings.TimeChoices, RoomSettings.TimeLimit), Times, 7)];
        RoomSettings.Normalize();
    }
}
