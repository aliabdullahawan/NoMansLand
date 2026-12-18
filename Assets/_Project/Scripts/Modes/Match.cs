using System;
using UnityEngine;

public enum MatchMode { TDM = 0, DM = 1, Capture = 2, Warfare = 3 }

// What every screen knows about the running match. The server (MatchManager) writes it, clients get it in
// MatchStateMsg / CaptureMsg. Team 0 = RED, team 1 = BLUE.
public static class Match
{
    public static MatchMode Mode = MatchMode.TDM;
    public static int Stage;                // Warfare: sector being attacked (0..5)
    public static int Limit;                // kills or score to win (0 = none)
    public static bool Timed;
    public static double Remaining, Elapsed;
    public static bool Over;
    public static int Winner = -1;          // team, or -1 for a draw (DM: WinnerName)
    public static string WinnerName = "";
    public static readonly int[] Score = new int[2];

    // The start of a match (only when the menus run the game): everybody roams for a while (no damage, no shooting),
    // the camera flies over the battle area, a 3-2-1 count (nobody moves), then the clock runs.
    public const int WarmUp = 0, Flyover = 1, Count = 2, Playing = 3;
    public const float WarmUpTime = 10f, FlyoverTime = 7f, CountTime = 3f;
    public static int Phase = Playing;
    /// <summary>Seconds left in this phase (counted down on every screen between the server's messages).</summary>
    public static float PhaseLeft;
    public static bool Live => Phase >= Playing;
    /// <summary>Soldiers can walk (warm-up and the match itself, not during the flyover and the count).</summary>
    public static bool CanMove => Phase == WarmUp || Phase >= Playing;
    public static string PhaseName => Phase == WarmUp ? "warm-up" : Phase == Flyover ? "flyover" : Phase == Count ? "count" : "live";

    public const int Attackers = 0;         // Warfare: RED attacks, BLUE defends
    // Warfare: minutes the attackers have for sector 1..6
    public static readonly int[] SectorMinutes = { 10, 5, 8, 6, 6, 5 };
    public static float SectorTime(int stage) => 60f * SectorMinutes[Mathf.Clamp(stage, 0, SectorMinutes.Length - 1)];

    public static bool FFA => Mode == MatchMode.DM;
    /// <summary>Modes with points to take (Capture and Warfare).</summary>
    public static bool HasPoints => (Mode == MatchMode.Capture || Mode == MatchMode.Warfare) && BattleMap.Available;
    public static bool Warfare => Mode == MatchMode.Warfare;

    public static bool Enemies(PlayerScore a, PlayerScore b) => a != null && b != null && a != b && (FFA || a.Team != b.Team);

    // The spawn zone (0..6 = SP1..SP7) a team comes from right now.
    public static int BaseOf(int team)
    {
        if (Warfare) return team == Attackers ? Stage : Stage + 1;
        int s = MapSector.Active;
        if (s < 0) return team == 0 ? 0 : 6;
        return team == 0 ? s : s + 1;
    }

    /// <summary>May this team deploy in spawn zone i (0..6 = SP1..SP7)? Capture: every zone on the open ground, for both
    /// teams (all seven on the full map, the two beside a single sector). Other modes: only their own.</summary>
    public static bool BaseOpen(int i, int team)
    {
        if (i < 0 || i > 6) return false;
        if (Mode != MatchMode.Capture) return i == BaseOf(team);
        int s = MapSector.Active;
        return s < 0 || i == s || i == s + 1;
    }
    /// <summary>What CmdDeploy calls spawn zone i (0.. = a capture point, -1 = the team's own zone).</summary>
    public const int BasePick = 100;

    // The points in play: one sector's, or all 19 on the open full map.
    public static void ActivePoints(out int from, out int to)
    {
        int s = Warfare ? Stage : MapSector.Active;
        if (s < 0) { from = 0; to = BattleMap.Points.Length; }
        else { from = BattleMap.First[s]; to = BattleMap.First[s + 1]; }
    }

    public static string Letter(int point)
    {
        ActivePoints(out int from, out _);
        return ((char)('A' + Mathf.Clamp(point - from, 0, 25))).ToString();
    }

    public static MatchMode ModeFromName(string n)
    {
        int i = Array.IndexOf(RoomSettings.ModeNames, n);
        return i < 0 ? MatchMode.TDM : (MatchMode)i;
    }
}

// The capture points. Hold runs from +1 (RED has it all) over 0 (nobody) to -1 (BLUE has it all).
// 30 seconds bring an empty point to one team, so an enemy point takes 30 s to empty plus 30 s to fill.
public static class Capture
{
    public static readonly int Count = BattleMap.Points.Length;
    public const float Seconds = 30f;
    public const float SpawnHold = 0.25f;    // you can deploy at a point once your team has more than this

    public static readonly float[] Hold = new float[Count];
    public static readonly int[] Owner = new int[Count];       // -1 nobody, 0 RED, 1 BLUE
    public static readonly int[] Red = new int[Count], Blue = new int[Count];   // players inside the circle

    public static void Clear()
    {
        for (int i = 0; i < Count; i++) { Hold[i] = 0f; Owner[i] = -1; Red[i] = Blue[i] = 0; }
    }

    public static float HoldOf(int point, int team) => Mathf.Max(0f, team == 0 ? Hold[point] : -Hold[point]);

    public static bool CanDeploy(int point, int team)
    {
        if (!Match.HasPoints || point < 0 || point >= Count) return false;
        Match.ActivePoints(out int from, out int to);
        if (point < from || point >= to) return false;
        return HoldOf(point, team) > SpawnHold;
    }

    /// <summary>How fast the bigger side works: 4 against 3 = 75 % slower, equal numbers = it stops.</summary>
    public static float Speed(int red, int blue)
    {
        int big = Mathf.Max(red, blue), small = Mathf.Min(red, blue);
        return big == 0 ? 0f : 1f - small / (float)big;
    }

    /// <summary>The point whose circle this position is in, or -1.</summary>
    public static int At(Vector3 p)
    {
        if (!Match.HasPoints) return -1;
        Match.ActivePoints(out int from, out int to);
        for (int i = from; i < to; i++) if (BattleMap.Inside(i, p)) return i;
        return -1;
    }

    // One server step for one point. Adds the score it is worth: one for every second of capture work. Once the
    // point is captured the score stops (the enemy has to take it away first).
    public static void Step(int i, float dt, float[] score)
    {
        float speed = Speed(Red[i], Blue[i]);
        if (speed > 0f)
        {
            int team = Red[i] > Blue[i] ? 0 : 1;
            float dir = team == 0 ? 1f : -1f, before = Hold[i];
            Hold[i] = Mathf.Clamp(before + dir * speed * dt / Seconds, -1f, 1f);
            if (Owner[i] != team) score[team] += Mathf.Abs(Hold[i] - before) * Seconds;
            if (Owner[i] >= 0 && Owner[i] != team && Hold[i] * dir >= 0f) Owner[i] = -1;       // taken away
            if (Hold[i] * dir >= 1f) Owner[i] = team;
        }
        else if (Red[i] == 0 && Owner[i] >= 0)
            Hold[i] = Mathf.MoveTowards(Hold[i], Owner[i] == 0 ? 1f : -1f, dt / Seconds);      // attackers left: it recovers
    }
}
