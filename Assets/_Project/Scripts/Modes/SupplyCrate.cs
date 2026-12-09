using System.Collections.Generic;
using UnityEngine;

// One ammo supply spot, placed by the map builder. SupplyNet decides on the server which spots are open
// and tells every client; the crate's visual is hidden while its spot is closed or used up.
public class SupplyCrate : MonoBehaviour
{
    public int index;
    public int sector = -1;     // MapSector index (SupplyNet keeps a few open in every sector)
    public GameObject visual;

    public static readonly List<SupplyCrate> All = new List<SupplyCrate>();

    public bool Up { get; private set; }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        SetUp(SupplyNet.IsUp(index));
    }

    void OnDisable() => All.Remove(this);

    public void SetUp(bool up)
    {
        Up = up;
        if (visual != null && visual.activeSelf != up) visual.SetActive(up);
    }
}
