using System.Collections.Generic;
using Mirror;
using UnityEngine;

// On every combatant: human players (PF_Player) and bots (PF_Bot).
// Team 0 = RED, Team 1 = BLUE. Bodies are tinted with the team colour on every screen.
public class PlayerScore : NetworkBehaviour
{
    public static readonly Color RedColor = new Color(0.75f, 0.22f, 0.2f);
    public static readonly Color BlueColor = new Color(0.22f, 0.38f, 0.8f);

    [SyncVar] public int Kills;
    [SyncVar] public int Deaths;
    [SyncVar] public int Assists;       // hurt an enemy in the 12 s before a team-mate killed them
    [SyncVar] public int Headshots;     // kills with the killing blow on the head
    [SyncVar] public int Points;        // kill 100, headshot kill +25, assist 50, helped capture a point 150

    public const int KillPoints = 100, HeadPoints = 25, AssistPoints = 50, CapturePoints = 150;
    public float KD => Deaths > 0 ? (float)Kills / Deaths : Kills;
    [SyncVar(hook = nameof(OnTeamChanged))] public int Team;
    [SyncVar] public string DisplayName = "Player";
    /// <summary>The soldier the player picked in the Armory (WeaponCatalog.SoldierAt); -1 = by team. Bots: -1.</summary>
    [SyncVar] public int Skin = -1;

    /// <summary>Every combatant in the match, on every peer.</summary>
    public static readonly List<PlayerScore> All = new List<PlayerScore>();
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    bool _looked, _isBot; Health _health;
    void Look() { if (_looked) return; _looked = true; _isBot = GetComponent<BotBrain>() != null; _health = GetComponent<Health>(); }
    public bool IsBot { get { Look(); return _isBot; } }
    public bool Dead { get { Look(); return _health != null && _health.IsDead; } }
    public Health Hp { get { Look(); return _health; } }
    public static Color TeamColor(int team) => team == 0 ? RedColor : BlueColor;

    public override void OnStartServer()
    {
        Kills = 0;
        Deaths = 0;
        Assists = Headshots = Points = 0;

        if (IsBot) return; // BotManager assigns team and name right after spawning

        Team = 0;
        if (connectionToClient != null &&
            RoomAuthenticator.TeamChoice.TryGetValue(connectionToClient, out int chosen))
            Team = Mathf.Clamp(chosen, 0, 1);
        // a full side (5 of 10, 10 of 20, 16 of 32): the other one
        if (Humans(Team) >= RoomSettings.TeamSize && Humans(1 - Team) < RoomSettings.TeamSize) Team = 1 - Team;

        Skin = -1;
        if (connectionToClient != null && RoomAuthenticator.SkinChoice.TryGetValue(connectionToClient, out int skin))
            Skin = WeaponCatalog.I != null && skin >= 0 && skin < WeaponCatalog.I.SoldierCount ? skin : -1;

        DisplayName = "P" + netId;
        if (connectionToClient != null &&
            RoomAuthenticator.NameChoice.TryGetValue(connectionToClient, out string n) &&
            !string.IsNullOrEmpty(n))
            DisplayName = n;

        // Move the new player to their team's side once their client has the object.
        Invoke(nameof(ServerSpawnOnTeamSide), 0.4f);
    }

    int Humans(int team)
    {
        int n = 0;
        foreach (var s in All) if (s != null && s != this && !s.IsBot && s.Team == team) n++;
        return n;
    }

    [Server]
    void ServerSpawnOnTeamSide()
    {
        var h = GetComponent<Health>();
        if (h != null) h.ServerMoveToSpawn();
    }

    public override void OnStartClient() => ApplyTint();
    void OnTeamChanged(int oldTeam, int newTeam) => ApplyTint();

    void ApplyTint()
    {
        var block = new MaterialPropertyBlock();
        Color c = TeamColor(Team);
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            if (r.GetComponentInParent<Canvas>() != null) continue;
            if (r.GetComponent<TextMesh>() != null) continue;
            if (r.GetComponentInParent<SoldierIKRelay>() != null || r.GetComponentInParent<GunModel>() != null) continue; // real soldier / gun textures
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c); // URP Lit
            block.SetColor("_Color", c);     // Built-in fallback
            r.SetPropertyBlock(block);
        }
    }
}
