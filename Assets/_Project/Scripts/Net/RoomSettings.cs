using System.Collections.Generic;
using Epic.OnlineServices.Lobby;

public static class RoomSettings
{
    public const string KeyName = "roomName";
    public const string KeyMode = "mode";
    public const string KeySector = "sector";
    public const string KeyTimeOfDay = "tod";
    public const string KeyBots = "bots";
    public const string KeyMaxHumans = "maxHumans";
    public const string KeyHasPassword = "hasPassword";
    public const string KeyFog = "fog";
    public const string KeyRules = "rules";

    public static string RoomName = "My Room";
    public static string Mode = "TDM";
    public static string Sector = "Trenches";   // a sector name, "Random" or "Full Map"
    public static string TimeOfDay = "Noon";
    public static int Fog = 20;           // 0 = clear air .. 100 = thick fog (host slider)
    public static bool Bots = true;
    public static int MaxHumans = 10;     // players in the match (people + bots), see Choices()
    public static string Password = "";
    public static int PreferredTeam = 0;
    public static string PlayerName = "";
    /// <summary>The soldier picked in the Armory (WeaponCatalog.SoldierAt), -1 = the team's own soldiers.</summary>
    public static int Skin = -1;
    public const string KeyState = "state";            // "waiting" / "playing" (room list)

    // Must match WeaponController._primaries order on PF_Player.
    // Names of every primary in the weapon catalog (Resources/WeaponCatalog), in catalog order.
    static readonly string[] FallbackNames = { "M4", "M249", "SKS", "Kar98", "S686", "MP5", "AWM" };
    static string[] _names;
    public static string[] PrimaryNames
    {
        get
        {
            if (_names != null) return _names;
            var cat = WeaponCatalog.I;
            if (cat == null || cat.primaries == null || cat.primaries.Length == 0) return FallbackNames;
            _names = new string[cat.primaries.Length];
            for (int i = 0; i < _names.Length; i++) _names[i] = cat.primaries[i] != null ? cat.primaries[i].displayName : "-";
            return _names;
        }
    }
    public static int PrimaryIndex = 0; // first gun by default
    public static int SidearmIndex = 0;

    public static string CleanName(string raw)
    {
        raw = (raw ?? "").Trim().Replace(",", "").Replace("|", "");
        if (raw.Length > 16) raw = raw.Substring(0, 16);
        return raw;
    }

    public const string KeyBotDifficulty = "botDiff";
    public static readonly string[] DifficultyNames = { "Easy", "Normal", "Hard" };
    public static int BotDifficulty = 1;  // 0 Easy, 1 Normal, 2 Hard
    public static int BotCount = -1;      // -1 = fill every free slot; otherwise a cap

    // Map + match options picked by the host.
    public static readonly string[] MapNames = { "Man's Land", "Greybox (test)" };
    public static readonly string[] MapScenes = { "Assets/_Project/Scenes/Man's Land.unity", "Assets/_Project/Scenes/Map_Greybox.unity" };
    public static int MapIndex = 0;
    public static readonly string[] ModeNames = { "TDM", "DM", "Capture", "Warfare" };    // MatchMode order
    public static readonly string[] ModeHelp =
    {
        "Two teams. First team to the kill limit wins.",
        "Everyone against everyone. First player to the kill limit wins.",
        "Take the points: +1 per kill, +1 per second while capturing. A captured point gives no more score.",
        "RED attacks 6 sectors one after the other: all points of a sector before its time is up, or RED loses.",
    };
    static readonly int[] PointPlayers = { 10, 20, 32 }, KillPlayers = { 10, 16, 20 };
    /// <summary>How many can play a mode (ModeNames order): TDM / DM 5v5, 8v8, 10v10; Capture and Warfare 10, 20, 32.</summary>
    public static int[] Choices(int mode) => mode < 2 ? KillPlayers : PointPlayers;
    public static readonly int[] ScoreChoices = { 1000, 1500, 2000, 2500, 3000, 3500 };
    public static readonly int[] TimeChoices = { 0, 5, 10, 15, 20, 25, 30 };      // minutes, 0 = no limit
    public const int MinKills = 25, MaxKills = 100, KillStep = 5;
    public static int ScoreLimit = 1000;  // Capture
    public static int KillLimit = 50;     // TDM / DM
    public static int TimeLimit = 10;     // minutes, 0 = none (Warfare has its own time for every sector: Match.SectorMinutes)
    public static int TeamSize => UnityEngine.Mathf.Max(1, MaxHumans / 2);

    // Makes the choices fit together: TDM / DM are 10, 16 or 20 players in one sector, 32 players and Warfare need the full map,
    // the test map only has TDM / DM.
    public static void Normalize()
    {
        bool plan = MapIndex == 0;
        int mode = System.Array.IndexOf(ModeNames, Mode);
        if (mode < 0 || (!plan && mode > 1)) mode = 0;
        Mode = ModeNames[mode];
        if (System.Array.IndexOf(Choices(mode), MaxHumans) < 0) MaxHumans = mode < 2 && MaxHumans > 20 ? 20 : 10;
        if (!plan || mode == 3 || (mode == 2 && MaxHumans == 32)) Sector = MapSector.FullMap;
        else if (mode < 2 && Sector == MapSector.FullMap) Sector = MapSector.RandomSector;
        else if (Sector != MapSector.FullMap && Sector != MapSector.RandomSector && System.Array.IndexOf(MapSector.Names, Sector) < 0) Sector = MapSector.RandomSector;
        KillLimit = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(KillLimit / (float)KillStep) * KillStep, MinKills, MaxKills);
        if (System.Array.IndexOf(ScoreChoices, ScoreLimit) < 0) ScoreLimit = ScoreChoices[0];
        TimeLimit = UnityEngine.Mathf.Clamp(TimeLimit, 0, 30);
        var nm = Mirror.NetworkManager.singleton;
        if (nm != null) nm.maxConnections = MaxHumans;
    }

    /// <summary>"50 kills, 10 min" / "1000 points, no time limit" / "5 to 10 min per sector" (room list, lobby).</summary>
    public static string RulesText()
    {
        if (Mode == ModeNames[3]) return UnityEngine.Mathf.Min(Match.SectorMinutes) + " to " + UnityEngine.Mathf.Max(Match.SectorMinutes) + " min per sector";
        string time = TimeLimit > 0 ? TimeLimit + " min" : "no time limit";
        return (Mode == ModeNames[2] ? ScoreLimit + " points, " : KillLimit + " kills, ") + time;
    }


    public static List<AttributeData> Build()
    {
        return new List<AttributeData>
        {
            new AttributeData { Key = KeyName, Value = RoomName },
            new AttributeData { Key = KeyMode, Value = Mode },
            new AttributeData { Key = KeySector, Value = Sector },
            new AttributeData { Key = KeyRules, Value = RulesText() },
            new AttributeData { Key = KeyTimeOfDay, Value = TimeOfDay },
            new AttributeData { Key = KeyBots, Value = Bots },
            new AttributeData { Key = KeyMaxHumans, Value = (long)MaxHumans },
            new AttributeData { Key = KeyHasPassword, Value = !string.IsNullOrEmpty(Password) },
            new AttributeData { Key = KeyFog, Value = (long)UnityEngine.Mathf.Clamp(Fog, 0, 100) },
            new AttributeData { Key = KeyBotDifficulty, Value = DifficultyNames[UnityEngine.Mathf.Clamp(BotDifficulty, 0, 2)] },
            new AttributeData { Key = KeyState, Value = RoomFlow.Active && !RoomFlow.Started ? "waiting" : "playing" },
        };
    }
}
