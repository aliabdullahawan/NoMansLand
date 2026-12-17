using System.Collections.Generic;
using UnityEngine;

// A zip line cable from A to B (world space, cable height). The player grabs it with E (PlayerMotor),
// hangs below it and rides to the far end. Placed by the map builder; no networking needed because the
// player's own movement is already synced by its NetworkTransform.
public class ZipLine : MonoBehaviour
{
    public Vector3 A, B;
    public const float HangDrop = 2.25f;   // cable -> player feet (a 2 m soldier with his hands on the cable)
    public const float GrabRange = 1.7f;   // hand (feet + HangDrop) to cable

    public static readonly List<ZipLine> All = new List<ZipLine>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public float Length => Vector3.Distance(A, B);

    public Vector3 Point(float t) => Vector3.Lerp(A, B, t);

    public float ClosestT(Vector3 p)
    {
        Vector3 ab = B - A;
        return Mathf.Clamp01(Vector3.Dot(p - A, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
    }

    // Best cable near the player's hands; returns the parameter t and the direction (+1 towards B, -1 towards A).
    public static ZipLine Find(Vector3 feet, out float t, out int dir)
    {
        ZipLine best = null; float bestD = GrabRange; t = 0f; dir = 1;
        Vector3 hand = feet + Vector3.up * HangDrop;
        foreach (var z in All)
        {
            if (z == null) continue;
            float tt = z.ClosestT(hand);
            float d = Vector3.Distance(z.Point(tt), hand);
            if (d >= bestD) continue;
            best = z; bestD = d; t = tt;
            float len = z.Length;
            if (tt * len < 3f) dir = 1;                 // at A: ride to B
            else if ((1f - tt) * len < 3f) dir = -1;    // at B: ride to A
            else dir = z.B.y <= z.A.y ? 1 : -1;         // mid-cable: downhill
        }
        return best;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(A, B);
        Gizmos.DrawWireSphere(A, 0.4f);
        Gizmos.DrawWireSphere(B, 0.4f);
    }
}
