using System.Collections.Generic;
using Mirror;
using UnityEngine;

public class RoomAuthenticator : NetworkAuthenticator
{
    public struct AuthRequest : NetworkMessage { public string password; public int team; public string name; public int skin; }
    public struct AuthResponse : NetworkMessage { public byte code; public string message; }

    public static readonly Dictionary<NetworkConnectionToClient, int> TeamChoice =
        new Dictionary<NetworkConnectionToClient, int>();
    public static readonly Dictionary<NetworkConnectionToClient, string> NameChoice =
        new Dictionary<NetworkConnectionToClient, string>();
    /// <summary>The soldier each player picked in the Armory (-1 = by team).</summary>
    public static readonly Dictionary<NetworkConnectionToClient, int> SkinChoice =
        new Dictionary<NetworkConnectionToClient, int>();

    public override void OnStartServer()
    {
        NetworkServer.RegisterHandler<AuthRequest>(OnAuthRequest, false);
    }

    public override void OnStopServer()
    {
        NetworkServer.UnregisterHandler<AuthRequest>();
        TeamChoice.Clear();
        NameChoice.Clear();
        SkinChoice.Clear();
    }

    static void Trace(string s) => Debug.Log("[Auth] " + s + " (frame " + Time.frameCount + ")");

    void OnAuthRequest(NetworkConnectionToClient conn, AuthRequest msg)
    {
        Trace("server got login of connection " + conn.connectionId);
        if (conn.isAuthenticated)
        {
            // a repeated login (ClientReadyGuard resends when no answer came): just answer again, accept only once
            conn.Send(new AuthResponse { code = 0, message = "ok" });
            return;
        }
        string expected = RoomSettings.Password ?? "";
        bool ok = string.IsNullOrEmpty(expected) || msg.password == expected;

        if (ok)
        {
            TeamChoice[conn] = msg.team;
            NameChoice[conn] = RoomSettings.CleanName(msg.name);
            SkinChoice[conn] = msg.skin;
        }

        conn.Send(new AuthResponse { code = (byte)(ok ? 0 : 1), message = ok ? "ok" : "wrong password" });

        if (ok) ServerAccept(conn);
        else conn.Disconnect();
    }

    public override void OnStartClient()
    {
        Trace("client start");
        NetworkClient.RegisterHandler<AuthResponse>(OnAuthResponse, false);
    }

    public override void OnStopClient()
    {
        Trace("client stop");
        NetworkClient.UnregisterHandler<AuthResponse>();
    }

    public override void OnClientAuthenticate()
    {
        Trace("client sends login");
        NetworkClient.Send(new AuthRequest
        {
            password = RoomSettings.Password ?? "",
            team = RoomSettings.PreferredTeam,
            name = RoomSettings.PlayerName ?? "",
            skin = RoomSettings.Skin,
        });
    }

    void OnAuthResponse(AuthResponse msg)
    {
        Trace("client got answer " + msg.code);
        if (msg.code == 0)
        {
            if (NetworkClient.connection != null && NetworkClient.connection.isAuthenticated) return;   // a second answer to a resent login
            ClientAccept();
            return;
        }
        Debug.LogWarning("[Auth] rejected: " + msg.message);
        NetworkClient.Disconnect();
    }
}
