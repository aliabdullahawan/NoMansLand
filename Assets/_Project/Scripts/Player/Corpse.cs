using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A body left where a soldier fell. When a soldier respawns somewhere else, SoldierBody hands its dead model over:
// every skinned mesh is baked in its death pose into a plain mesh (no animation or skinning cost), the model itself
// is removed. The body stays Lifetime seconds, then sinks into the ground. Every client makes its own from the synced
// death and respawn, so everyone in the lobby sees the same bodies; nothing extra goes over the network.
public class Corpse : MonoBehaviour
{
    /// <summary>How long a body stays on the ground, seconds.</summary>
    public static float Lifetime = 60f;
    /// <summary>Most bodies at once: past this the oldest sinks early.</summary>
    public static int Max = 24;
    const float SinkTime = 4f, SinkDepth = 0.9f;

    static readonly List<Corpse> _all = new List<Corpse>();
    readonly List<Mesh> _baked = new List<Mesh>();
    float _sinkStart = -1f;
    Vector3 _pos0;

    public static int Count => _all.Count;
    /// <summary>Every body on the ground now.</summary>
    public static List<Corpse> Bodies => _all;
    /// <summary>netId of the soldier this body was (0 = unknown) and when it was left.</summary>
    public uint Of; public float Made;

    public static Corpse Make(GameObject model)
    {
        var root = new GameObject("Corpse");
        root.transform.SetPositionAndRotation(model.transform.position, model.transform.rotation);
        var c = root.AddComponent<Corpse>();
        c.enabled = false;
        c.Made = Time.time;

        // models with levels of detail: only the full-detail meshes
        HashSet<Renderer> only = null;
        var lodg = model.GetComponentInChildren<LODGroup>();
        if (lodg != null && lodg.lodCount > 0)
        {
            only = new HashSet<Renderer>();
            foreach (var r in lodg.GetLODs()[0].renderers) if (r != null) only.Add(r);
        }

        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr.enabled || smr.sharedMesh == null || (only != null && !only.Contains(smr))) continue;
            var m = new Mesh { name = smr.sharedMesh.name + "_Dead" };
            smr.BakeMesh(m, true);          // in the renderer's own space (its scale is given back to the copy)
            Vector3 scale = smr.transform.lossyScale;
            // guard against the two BakeMesh scale conventions: the copy must come out the size of the body
            float baked = m.bounds.size.magnitude * scale.magnitude / 1.732f, live = smr.bounds.size.magnitude;
            if (live > 0.01f && (baked > live * 3f || baked < live * 0.33f)) scale = Vector3.one;
            c._baked.Add(m);
            c.Part(smr.transform, m, smr.sharedMaterials, scale);
        }
        foreach (var mr in model.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (!mr.enabled || mf == null || mf.sharedMesh == null || (only != null && !only.Contains(mr))) continue;
            c.Part(mr.transform, mf.sharedMesh, mr.sharedMaterials, mr.transform.lossyScale);
        }
        // the dead model goes now (inactive at once, so its animator and IK stop this very frame)
        model.SetActive(false);
        Destroy(model);

        _all.Add(c);
        if (_all.Count > Max) _all[0].Sink();
        c.Invoke(nameof(Sink), Lifetime);
        return c;
    }

    void Part(Transform src, Mesh mesh, Material[] mats, Vector3 scale)
    {
        var go = new GameObject(src.name);
        go.layer = 2;   // nothing aims at, collides with or lands on a body
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(src.position, src.rotation);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        r.shadowCastingMode = ShadowCastingMode.On;
        r.receiveShadows = true;
    }

    void Sink()
    {
        if (_sinkStart >= 0f) return;
        _sinkStart = Time.time;
        _pos0 = transform.position;
        enabled = true;
    }

    void Update()
    {
        if (_sinkStart < 0f) { enabled = false; return; }
        float t = Mathf.Clamp01((Time.time - _sinkStart) / SinkTime);
        transform.position = _pos0 + Vector3.down * (SinkDepth * t * t);
        if (t >= 1f) Destroy(gameObject);
    }

    void OnDestroy()
    {
        _all.Remove(this);
        foreach (var m in _baked) if (m != null) Destroy(m);
    }
}
