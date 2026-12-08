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
    [SyncVar(hook = nameof(OnTeamChanged))] public int Team;
    [SyncVar] public string DisplayName = "Player";

    public bool IsBot => GetComponent<BotBrain>() != null;
    public static Color TeamColor(int team) => team == 0 ? RedColor : BlueColor;

    public override void OnStartServer()
    {
        Kills = 0;
        Deaths = 0;

        if (IsBot) return; // BotManager assigns team and name right after spawning

        Team = 0;
        if (connectionToClient != null &&
            RoomAuthenticator.TeamChoice.TryGetValue(connectionToClient, out int chosen))
            Team = Mathf.Clamp(chosen, 0, 1);

        DisplayName = "P" + netId;
        if (connectionToClient != null &&
            RoomAuthenticator.NameChoice.TryGetValue(connectionToClient, out string n) &&
            !string.IsNullOrEmpty(n))
            DisplayName = n;

        // Move the new player to their team's side once their client has the object.
        Invoke(nameof(ServerSpawnOnTeamSide), 0.4f);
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
