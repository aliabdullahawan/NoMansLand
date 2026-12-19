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
// Also: the map's looping effects (fires, smoke, dust, water spray) only run while near or in view, and tiny /
// small props stop casting sun shadows at the lower shadow levels (the shadow pass was half of all triangles).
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
    int _view = 3, _fx = 2, _shadows = 3;
    bool _mobile, _top;
    // map effects: one sphere each; run while near, or while in view inside the far distance
    readonly List<ParticleSystem> _fxSystems = new List<ParticleSystem>();
    readonly List<ParticleSystemRenderer[]> _fxRenderers = new List<ParticleSystemRenderer[]>();
    readonly List<bool> _fxOn = new List<bool>();
    CullingGroup _fxGroup;
    BoundingSphere[] _fxSpheres;
    readonly float[] _fxBands = new float[2];
    static readonly float[] FxFar = { 45f, 70f, 100f, 150f };     // by Effects level
    // props whose sun shadow is dropped: radius under this (by Shadow level, 0 = none dropped)
    readonly List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode mode)> _shadowProps = new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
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
        c._fx = Mathf.Clamp(d.effects, 0, 3);
        c._shadows = Mathf.Clamp(d.shadows, 0, 4);
        c._top = GraphicsLevels.IsTop(d);
        c._mobile = GraphicsLevels.Mobile && !c._top;
        c.Distances();
        c.Shadows();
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
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(false))
                {
                    if (!ps.main.loop || ps.transform.parent != null && ps.transform.parent.GetComponentInParent<ParticleSystem>() != null) continue;   // top-level looping only
                    if (ps.GetComponentInParent<NetworkIdentity>() != null || ps.GetComponentInParent<Rigidbody>() != null) continue;
                    _fxSystems.Add(ps);
                    _fxRenderers.Add(ps.GetComponentsInChildren<ParticleSystemRenderer>(true));
                    _fxOn.Add(true);
                }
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
                    if (k <= 1 && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                        _shadowProps.Add((r, r.shadowCastingMode));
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
        // effects: sphere around where the particles are (the emitter plus the spread)
        _fxSpheres = new BoundingSphere[Mathf.Max(1, _fxSystems.Count)];
        for (int i = 0; i < _fxSystems.Count; i++)
        {
            var ps = _fxSystems[i];
            float rad = 3f;
            foreach (var pr in _fxRenderers[i]) if (pr != null) rad = Mathf.Max(rad, pr.bounds.extents.magnitude);
            _fxSpheres[i] = new BoundingSphere(ps.transform.position, Mathf.Min(rad * 1.5f + 2f, 40f));
        }
        _fxGroup = new CullingGroup();
        _fxGroup.SetBoundingSpheres(_fxSpheres);
        _fxGroup.SetBoundingSphereCount(_fxSystems.Count);
        _fxGroup.SetDistanceReferencePoint(transform);
        _fxGroup.onStateChanged = FxChanged;
        _cam = null;
        Distances();
        Shadows();
    }

    void FxChanged(CullingGroupEvent e)
    {
        if (e.index >= _fxSystems.Count) return;
        bool run = e.currentDistance == 0 || e.currentDistance == 1 && e.isVisible;
        SetFx(e.index, run);
    }

    void SetFx(int i, bool run)
    {
        var ps = _fxSystems[i];
        if (ps == null || _fxOn[i] == run) return;
        _fxOn[i] = run;
        foreach (var pr in _fxRenderers[i]) if (pr != null) pr.enabled = run;
        if (run) ps.Play(true); else ps.Pause(true);
    }

    /// <summary>Effects running now / map effects watched (tests).</summary>
    public static string FxState { get { if (_i == null) return "-"; int on = 0; foreach (var b in _i._fxOn) if (b) on++; return on + "/" + _i._fxOn.Count; } }

    void Shadows()
    {
        // VERY LOW..NORMAL have few or no shadows anyway; BALANCED and HIGH drop the tiny props (phones also the small ones),
        // VERY HIGH and up keep every shadow
        float limit = _shadows >= 4 ? 0f : _shadows == 3 ? (_mobile ? Radius[1] : Radius[0]) : Radius[1];
        foreach (var (r, mode) in _shadowProps)
        {
            if (r == null) continue;
            float rad = r.bounds.extents.magnitude;
            r.shadowCastingMode = rad < limit ? UnityEngine.Rendering.ShadowCastingMode.Off : mode;
        }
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
        if (_fxGroup != null)
        {
            // ULTRA and up: map effects run at any distance; they only pause while out of view
            float far = _top ? 5000f : FxFar[_fx] * (_mobile ? 0.8f : 1f);
            _fxBands[0] = Mathf.Min(18f, far * 0.5f); _fxBands[1] = far * Mathf.Min(_zoom, 2f);
            _fxGroup.SetBoundingDistances(_fxBands);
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
            if (_fxGroup != null) _fxGroup.targetCamera = _cam;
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
        for (int i = 0; i < _fxSystems.Count; i++) SetFx(i, true);
        _fxSystems.Clear(); _fxRenderers.Clear(); _fxOn.Clear();
        if (_fxGroup != null) { _fxGroup.onStateChanged = null; _fxGroup.Dispose(); _fxGroup = null; }
        foreach (var (r, mode) in _shadowProps) if (r != null) r.shadowCastingMode = mode;
        _shadowProps.Clear();
    }

    void OnDestroy()
    {
        Release();
        if (_i == this) _i = null;
    }
}
