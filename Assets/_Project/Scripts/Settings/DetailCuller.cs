using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

// Stops drawing small things far away. Unity already skips what is outside the view (frustum) and what is behind
// walls and hills (occlusion culling, baked per map); this adds a draw distance by size, set by View Distance:
// a bottle stops drawing at 25-100 m, a crate at 50-200 m, a car or a hut at 110-400 m. Big things (houses,
// rocks, terrain, water) are only cut by the far plane. Objects with LOD levels are left to their LOD group.
// Through a scope the distances grow with the zoom, so far targets keep their cover.
// Uses Unity's CullingGroup: the distance test runs in native code for thousands of objects.
public class DetailCuller : MonoBehaviour
{
    //                                           view distance:  0     1     2     3     4
    static readonly float[][] Dist =
    {
        new[] { 25f, 35f, 50f, 70f, 100f },     // tiny   (radius under 0.5 m)
        new[] { 50f, 70f, 100f, 140f, 200f },   // small  (under 1.6 m)
        new[] { 110f, 150f, 210f, 290f, 400f }, // medium (under 5 m)
    };
    static readonly float[] Radius = { 0.5f, 1.6f, 5f };

    static DetailCuller _i;
    readonly CullingGroup[] _groups = new CullingGroup[3];
    readonly List<Renderer>[] _renderers = { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
    readonly BoundingSphere[][] _spheres = new BoundingSphere[3][];
    readonly float[] _band = new float[1];
    int _view = 3;
    float _zoom = 1f, _nextZoom;
    Camera _cam;

    /// <summary>How many objects are watched (Settings shows it).</summary>
    public static int Watched => _i == null ? 0 : _i._renderers[0].Count + _i._renderers[1].Count + _i._renderers[2].Count;

    static DetailCuller Get()
    {
        if (_i != null) return _i;
        var go = new GameObject("DetailCuller");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<DetailCuller>();
        _i.Collect();
        return _i;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { _i = null; }

    public static void Apply(SettingsData d)
    {
        if (!Application.isPlaying) return;
        var c = Get();
        c._view = Mathf.Clamp(d.viewDistance, 0, 4);
        c.Distances();
    }

    /// <summary>A scene was loaded: gather its objects again.</summary>
    public static void Rebuild()
    {
        if (!Application.isPlaying) return;
        Get().Collect();
    }

    void Collect()
    {
        Release();
        var inLod = new HashSet<Renderer>();
        var list = new List<Renderer>(4096);
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            var scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
                    foreach (var lod in g.GetLODs())
                        foreach (var r in lod.renderers) if (r != null) inLod.Add(r);
                list.Clear();
                root.GetComponentsInChildren(false, list);
                foreach (var r in list)
                {
                    if (!(r is MeshRenderer) || !r.enabled || inLod.Contains(r) || r.forceRenderingOff) continue;
                    if (r.gameObject.layer == 5) continue;                                         // UI
                    if (r.GetComponentInParent<Rigidbody>() != null || r.GetComponentInParent<NetworkIdentity>() != null) continue;   // moves
                    var b = r.bounds;
                    float rad = b.extents.magnitude;
                    int k = rad < Radius[0] ? 0 : rad < Radius[1] ? 1 : rad < Radius[2] ? 2 : -1;
                    if (k < 0) continue;
                    _renderers[k].Add(r);
                }
            }
        }
        for (int k = 0; k < 3; k++)
        {
            var rs = _renderers[k];
            var sp = new BoundingSphere[Mathf.Max(1, rs.Count)];
            for (int i = 0; i < rs.Count; i++) { var b = rs[i].bounds; sp[i] = new BoundingSphere(b.center, b.extents.magnitude); }
            _spheres[k] = sp;
            var g = new CullingGroup();
            g.SetBoundingSpheres(sp);
            g.SetBoundingSphereCount(rs.Count);
            g.SetDistanceReferencePoint(transform);
            int kk = k;
            g.onStateChanged = e => Changed(kk, e);
            _groups[k] = g;
        }
        _cam = null;
        Distances();
    }

    void Changed(int k, CullingGroupEvent e)
    {
        var rs = _renderers[k];
        if (e.index >= rs.Count) return;
        var r = rs[e.index];
        if (r != null) r.forceRenderingOff = e.currentDistance > 0;
    }

    void Distances()
    {
        for (int k = 0; k < 3; k++)
        {
            if (_groups[k] == null) continue;
            _band[0] = Dist[k][_view] * _zoom;
            _groups[k].SetBoundingDistances(_band);
        }
    }

    void LateUpdate()
    {
        // follow the camera that draws the world (the player's, or the menu set's)
        if (_cam == null || !_cam.isActiveAndEnabled)
        {
            _cam = Camera.main;
            if (_cam == null || !_cam.isActiveAndEnabled)
                foreach (var c in Camera.allCameras) if (c.cameraType == CameraType.Game && c.targetTexture == null && c.farClipPlane > 150f) { _cam = c; break; }
            for (int k = 0; k < 3; k++) if (_groups[k] != null) _groups[k].targetCamera = _cam;
        }
        if (_cam != null) transform.position = _cam.transform.position;

        // scopes: the narrowest world camera sets the zoom
        if (Time.unscaledTime < _nextZoom) return;
        _nextZoom = Time.unscaledTime + 0.2f;
        float fov = 60f;
        foreach (var c in Camera.allCameras)
            if (c.cameraType == CameraType.Game && c.farClipPlane > 150f) fov = Mathf.Min(fov, c.fieldOfView);
        float zoom = Mathf.Clamp(60f / Mathf.Max(1f, fov), 1f, 6f);
        if (Mathf.Abs(zoom - _zoom) > 0.1f * _zoom) { _zoom = zoom; Distances(); }
    }

    void Release()
    {
        for (int k = 0; k < 3; k++)
        {
            foreach (var r in _renderers[k]) if (r != null) r.forceRenderingOff = false;
            _renderers[k].Clear();
            if (_groups[k] != null) { _groups[k].onStateChanged = null; _groups[k].Dispose(); _groups[k] = null; }
        }
    }

    void OnDestroy()
    {
        Release();
        if (_i == this) _i = null;
    }
}
