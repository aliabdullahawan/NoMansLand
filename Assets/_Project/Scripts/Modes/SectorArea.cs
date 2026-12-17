using System.Collections.Generic;
using UnityEngine;

// Index -1: the invisible walls round the whole island (always on, on the Ignore Raycast layer so bullets pass).
// Index 0..4: the old five-sector walls saved in the scene. They stay off: BattleZone now builds the border of the
// sector being played.
public class SectorArea : MonoBehaviour
{
    public int Index = -1;
    public Vector3 Size = new Vector3(240f, 60f, 70f);

    static readonly List<SectorArea> All = new List<SectorArea>();

    void OnEnable() { All.Add(this); Apply(); }
    void OnDisable() { All.Remove(this); }

    public static SectorArea Get(int index)
    {
        foreach (var a in All) if (a != null && a.Index == index) return a;
        return null;
    }

    public static void ApplyAll() { foreach (var a in All) if (a != null) a.Apply(); }

    void Apply()
    {
        bool on = Index == -1;
        foreach (Transform c in transform) c.gameObject.SetActive(on);
    }

    public bool Contains(Vector3 p)
    {
        Vector3 d = p - transform.position;
        return Mathf.Abs(d.x) <= Size.x * 0.5f && Mathf.Abs(d.z) <= Size.z * 0.5f;
    }

    public Vector3 ClampInside(Vector3 p, float margin = 3f)
    {
        Vector3 c = transform.position;
        p.x = Mathf.Clamp(p.x, c.x - Size.x * 0.5f + margin, c.x + Size.x * 0.5f - margin);
        p.z = Mathf.Clamp(p.z, c.z - Size.z * 0.5f + margin, c.z + Size.z * 0.5f - margin);
        return p;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Index < 0 ? new Color(1f, 1f, 1f, 0.6f) : new Color(1f, 0.85f, 0.2f, 0.8f);
        Gizmos.DrawWireCube(transform.position + Vector3.up * 5f, new Vector3(Size.x, 10f, Size.z));
    }
}
