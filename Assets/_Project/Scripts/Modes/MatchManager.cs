using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct MatchStateMsg : NetworkMessage
{
    public double remaining;
    public bool over;
    public int winner;
    public int team0;
    public int team1;
    public string feed;
    public int feedSeq;
    public int sector;   // MapSector.Active
    public int tod;      // TimeOfDayApplier.Current
    public int fog;      // Weather.FogLevel (0..100)
}

public class MatchManager : MonoBehaviour
{
    public static MatchManager Instance;
    public static int NextTeam;

    public double RemainingTime = 300;
    public bool MatchOver;
    public int WinnerTeam = -1;
    public string KillFeed = "";
    public float FeedUntil;

    float _nextBroadcast;
    int _feedSeq;

    void Awake() { Instance = this; }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    void OnSceneLoaded(Scene s, LoadSceneMode mode)
    {
        if (!NetworkServer.active) return;
        MapSector.SetActive(MapSector.FromName(RoomSettings.Sector));
        TimeOfDayApplier.Set(TimeOfDayApplier.FromName(RoomSettings.TimeOfDay));
        Weather.FogLevel = UnityEngine.Mathf.Clamp(RoomSettings.Fog, 0, 100);
        NextTeam = 0;
        RemainingTime = 300;
        MatchOver = false;
        WinnerTeam = -1;
        KillFeed = "";
        _feedSeq++;
        Broadcast();
    }

    void Update()
    {
        if (!NetworkServer.active) return;

        if (!MatchOver)
        {
            RemainingTime -= Time.deltaTime;
            if (RemainingTime <= 0)
            {
                RemainingTime = 0;
                MatchOver = true;
                WinnerTeam = TeamKills(0) == TeamKills(1) ? -1 : (TeamKills(0) > TeamKills(1) ? 0 : 1);
                _nextBroadcast = 0f;
            }
        }

        if (Time.time >= _nextBroadcast)
        {
            _nextBroadcast = Time.time + 1f;
            Broadcast();
        }
    }

    int TeamKills(int team)
    {
        int total = 0;
        foreach (var s in FindObjectsByType<PlayerScore>())
            if (s.Team == team) total += s.Kills;
        return total;
    }

    void Broadcast()
    {
        NetworkServer.SendToAll(new MatchStateMsg
        {
            remaining = RemainingTime,
            over = MatchOver,
            winner = WinnerTeam,
            team0 = TeamKills(0),
            team1 = TeamKills(1),
            feed = KillFeed,
            feedSeq = _feedSeq,
            sector = MapSector.Active,
            tod = TimeOfDayApplier.Current,
            fog = Weather.FogLevel
        });
    }

    public void ServerRegisterKill(NetworkIdentity killer, NetworkIdentity victim)
    {
        if (!NetworkServer.active) return;

        var vs = victim != null ? victim.GetComponent<PlayerScore>() : null;
        if (vs != null) vs.Deaths++;

        string kname = "World";
        if (killer != null)
        {
            var ks = killer.GetComponent<PlayerScore>();
            if (ks != null) { ks.Kills++; kname = ks.DisplayName; }
        }

        KillFeed = kname + "  >  " + (vs != null ? vs.DisplayName : "?");
        _feedSeq++;
        Broadcast();
    }

    public void ServerRestart()
    {
        if (!NetworkServer.active) return;
        var nm = NetworkManager.singleton;
        if (nm == null) return;
        nm.ServerChangeScene(nm.onlineScene);
    }
}
