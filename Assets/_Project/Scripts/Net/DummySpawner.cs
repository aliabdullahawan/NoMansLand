using UnityEngine;
using Mirror;

public class DummySpawner : NetworkBehaviour
{
    [SerializeField] GameObject _dummyPrefab;
    [SerializeField] Transform[] _spawnPoints;
    [SerializeField] Vector3 _spawnPosition = new Vector3(0f, 1f, 8f);
    [SerializeField] int _count = 1;
    [Tooltip("Optional: [0] full map, [1..5] Forest, Old Town, Port, Trenches, Snow Pass. Used instead of _spawnPoints.")]
    [SerializeField] Transform[] _perSector;

    // the sectors of the battle plan -> the spots saved in the scene
    static int SpotOf(int sector) => sector == 2 ? 3 : sector == 3 ? 2 : sector == 4 ? 1 : sector == 5 ? 5 : 0;

    public override void OnStartServer()
    {
        return;                         // testing is over: no training dummy in any match
#pragma warning disable CS0162
        if (_dummyPrefab == null) return;

        for (int i = 0; i < _count; i++)
        {
            Vector3 pos = _spawnPosition + new Vector3(i * 2.5f, 0f, 0f);
            Quaternion rot = Quaternion.identity;

            int si = SpotOf(MapSector.Active);
            if (BattleMap.Available && (MapSector.Active == 0 || MapSector.Active == 1))
            {
                // the trenches and the oasis: a spot inside the sector's border
                pos = BattleMap.Ground(MapSector.Active == 0 ? -20f : 118f, MapSector.Active == 0 ? -150f : -98f) + Vector3.up + new Vector3(i * 2.5f, 0f, 0f);
                rot = Quaternion.Euler(0f, 90f, 0f);
            }
            else if (_perSector != null && si < _perSector.Length && _perSector[si] != null)
            {
                Transform t = _perSector[si];
                pos = t.position + t.right * (i * 2.5f); rot = t.rotation;
            }
            else if (_spawnPoints != null && _spawnPoints.Length > 0)
            {
                Transform t = _spawnPoints[i % _spawnPoints.Length];
                if (t != null) { pos = t.position; rot = t.rotation; }
            }

            GameObject dummy = Instantiate(_dummyPrefab, pos, rot);
            NetworkServer.Spawn(dummy);
        }
#pragma warning restore CS0162
    }
}
