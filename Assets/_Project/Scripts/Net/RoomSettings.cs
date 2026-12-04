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

    public static string RoomName = "My Room";
    public static string Mode = "TDM";
    public static string Sector = "Forest";
    public static string TimeOfDay = "Noon";
    public static bool Bots = true;
    public static int MaxHumans = 8;
    public static string Password = "";
    public static int PreferredTeam = 0;
    public static string PlayerName = "";

    // Must match WeaponController._primaries order on PF_Player.
    public static readonly string[] PrimaryNames = { "M4", "M249", "SKS", "Kar98", "S686", "MP5", "AWM" };
    public static int PrimaryIndex = 0; // M4 by default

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
            new AttributeData { Key = KeyBotDifficulty, Value = DifficultyNames[UnityEngine.Mathf.Clamp(BotDifficulty, 0, 2)] },
        };
    }
}
