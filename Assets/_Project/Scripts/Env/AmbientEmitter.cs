using System.Collections.Generic;
using UnityEngine;

// A place that sounds by itself (placed by the map builder): waves on the shore, running water, a fire.
// Ambience plays the nearest ones through a small pool of 3D voices, so they come from the right direction.
public class AmbientEmitter : MonoBehaviour
{
    public enum Kind { Ocean, River, Fire }

    public Kind kind;
    [Tooltip("Heard from this far (metres).")]
    public float range = 60f;
    [Tooltip("Full loudness up to this distance.")]
    public float near = 6f;
    [Range(0f, 1f)] public float volume = 0.6f;
    [Tooltip("Optional: the emitter is silent while this light is off (fires).")]
    public Light onlyWhenLit;

    static readonly List<AmbientEmitter> All = new List<AmbientEmitter>();
    public static IReadOnlyList<AmbientEmitter> Emitters => All;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    public bool Active => isActiveAndEnabled && (onlyWhenLit == null || onlyWhenLit.enabled);

    void OnDrawGizmosSelected()
    {
        Gizmos.color = kind == Kind.Fire ? new Color(1f, 0.5f, 0.1f) : kind == Kind.Ocean ? new Color(0.2f, 0.5f, 1f) : new Color(0.3f, 0.9f, 1f);
        Gizmos.DrawWireSphere(transform.position, near);
        Gizmos.DrawWireSphere(transform.position, range);
    }
}
