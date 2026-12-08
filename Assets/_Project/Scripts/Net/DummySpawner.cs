using UnityEngine;
using Mirror;

public class DummySpawner : NetworkBehaviour
{
    [SerializeField] GameObject _dummyPrefab;
    [SerializeField] Transform[] _spawnPoints;
    [SerializeField] Vector3 _spawnPosition = new Vector3(0f, 1f, 8f);
    [SerializeField] int _count = 1;
    [Tooltip("Optional: [0] full map, [1..4] Forest/Village/Port/Trenches. Used instead of _spawnPoints.")]
    [SerializeField] Transform[] _perSector;

    public override void OnStartServer()
    {
        if (_dummyPrefab == null) return;

        for (int i = 0; i < _count; i++)
        {
            Vector3 pos = _spawnPosition + new Vector3(i * 2.5f, 0f, 0f);
            Quaternion rot = Quaternion.identity;

            int si = MapSector.Active + 1;
            if (_perSector != null && si < _perSector.Length && _perSector[si] != null)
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
    }
}
