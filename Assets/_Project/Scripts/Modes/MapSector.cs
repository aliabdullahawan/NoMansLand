using System.Collections.Generic;
using UnityEngine;

// Which part of "Man's Land" the match is played in.
//   -1 = the whole map (attackers north, defenders south)
//    0 = Forest, 1 = Old Town, 2 = Port, 3 = Trenches, 4 = Snow Pass  (TDM / DM inside one sector)
// The server picks it from the lobby settings; clients get it in MatchStateMsg.
public static class MapSector
{
    public static readonly string[] Names = { "Forest", "Old Town", "Port", "Trenches", "Snow Pass" };
    public static readonly string[] Choices = { "Forest", "Old Town", "Port", "Trenches", "Snow Pass", "Full Map" };

    public static int Active { get; private set; } = -1;
    public static event System.Action Changed;

    public static int FromName(string name)
    {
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
        if (changed) Changed?.Invoke();
    }

    // Keeps a point inside the playable area of the active sector (used by bots).
    public static Vector3 Clamp(Vector3 p)
    {
        var a = SectorArea.Get(Active);
        return a != null ? a.ClampInside(p) : p;
    }

    public static bool Inside(Vector3 p)
    {
        var a = SectorArea.Get(Active);
        return a == null || a.Contains(p);
    }
}
