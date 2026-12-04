using System.Collections.Generic;
using Mirror;
using UnityEngine;

public class RoomAuthenticator : NetworkAuthenticator
{
    public struct AuthRequest : NetworkMessage { public string password; public int team; public string name; }
    public struct AuthResponse : NetworkMessage { public byte code; public string message; }

    public static readonly Dictionary<NetworkConnectionToClient, int> TeamChoice =
        new Dictionary<NetworkConnectionToClient, int>();
    public static readonly Dictionary<NetworkConnectionToClient, string> NameChoice =
        new Dictionary<NetworkConnectionToClient, string>();

    public override void OnStartServer()
    {
        NetworkServer.RegisterHandler<AuthRequest>(OnAuthRequest, false);
    }

    public override void OnStopServer()
    {
        NetworkServer.UnregisterHandler<AuthRequest>();
        TeamChoice.Clear();
        NameChoice.Clear();
    }

    void OnAuthRequest(NetworkConnectionToClient conn, AuthRequest msg)
    {
        string expected = RoomSettings.Password ?? "";
        bool ok = string.IsNullOrEmpty(expected) || msg.password == expected;

        if (ok)
        {
            TeamChoice[conn] = msg.team;
            NameChoice[conn] = RoomSettings.CleanName(msg.name);
        }

        conn.Send(new AuthResponse { code = (byte)(ok ? 0 : 1), message = ok ? "ok" : "wrong password" });

        if (ok) ServerAccept(conn);
        else conn.Disconnect();
    }

    public override void OnStartClient()
    {
        NetworkClient.RegisterHandler<AuthResponse>(OnAuthResponse, false);
    }

    public override void OnStopClient()
    {
        NetworkClient.UnregisterHandler<AuthResponse>();
    }

    public override void OnClientAuthenticate()
    {
        NetworkClient.Send(new AuthRequest
        {
            password = RoomSettings.Password ?? "",
            team = RoomSettings.PreferredTeam,
            name = RoomSettings.PlayerName ?? ""
        });
    }

    void OnAuthResponse(AuthResponse msg)
    {
        if (msg.code == 0) { ClientAccept(); return; }
        Debug.LogWarning("[Auth] rejected: " + msg.message);
        NetworkClient.Disconnect();
    }
}
