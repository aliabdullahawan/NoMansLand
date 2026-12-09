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

    public static string RoomName = "My Room";
    public static string Mode = "TDM";
    public static string Sector = "Forest";
    public static string TimeOfDay = "Noon";
    public static int Fog = 20;           // 0 = clear air .. 100 = thick fog (host slider)
    public static bool Bots = true;
    public static int MaxHumans = 8;
    public static string Password = "";
    public static int PreferredTeam = 0;
    public static string PlayerName = "";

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
    public static readonly string[] ModeNames = { "TDM", "DM" };


    public static List<AttributeData> Build()
    {
        return new List<AttributeData>
        {
            new AttributeData { Key = KeyName, Value = RoomName },
            new AttributeData { Key = KeyMode, Value = Mode },
            new AttributeData { Key = KeySector, Value = Sector },
            new AttributeData { Key = KeyTimeOfDay, Value = TimeOfDay },
            new AttributeData { Key = KeyBots, Value = Bots },
            new AttributeData { Key = KeyMaxHumans, Value = (long)MaxHumans },
            new AttributeData { Key = KeyHasPassword, Value = !string.IsNullOrEmpty(Password) },
            new AttributeData { Key = KeyFog, Value = (long)UnityEngine.Mathf.Clamp(Fog, 0, 100) },
            new AttributeData { Key = KeyBotDifficulty, Value = DifficultyNames[UnityEngine.Mathf.Clamp(BotDifficulty, 0, 2)] },
        };
    }
}
