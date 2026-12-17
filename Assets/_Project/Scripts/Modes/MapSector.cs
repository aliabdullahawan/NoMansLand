using UnityEngine;

// Which part of "Man's Land" the match is played in: -1 = the whole map, 0..5 = sector 1..6 of the battle plan
// (BattleMap). The server picks it from the lobby settings; clients get it in MatchStateMsg.
public static class MapSector
{
    public const string FullMap = "Full Map", RandomSector = "Random";
    public static string[] Names => BattleMap.SectorNames;

    public static int Active { get; private set; } = -1;
    public static event System.Action Changed;

    public static int FromName(string name)
    {
        if (string.Equals(name, RandomSector, System.StringComparison.OrdinalIgnoreCase)) return Random.Range(0, Names.Length);
        for (int i = 0; i < Names.Length; i++)
            if (string.Equals(Names[i], name, System.StringComparison.OrdinalIgnoreCase)) return i;
        return -1; // "Full Map" or unknown
    }

    public static void SetActive(int sector)
    {
        if (sector < -1 || sector >= Names.Length) sector = -1;
        bool changed = sector != Active;
        Active = sector;
        SectorArea.ApplyAll();
        BattleZone.Apply();
        if (changed) Changed?.Invoke();
    }

    // Keeps a point inside the playable area (used by bots).
    public static Vector3 Clamp(Vector3 p) => BattleZone.Clamp(p);
    public static bool Inside(Vector3 p) => BattleZone.Inside(p, 0f);
}
