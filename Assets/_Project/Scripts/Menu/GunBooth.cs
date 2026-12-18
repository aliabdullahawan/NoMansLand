using UnityEngine;
using UnityEngine.Rendering.Universal;

// A gun alone in front of a camera that draws into a texture (Armory WEAPONS, Gunsmith). Far below the world with its
// own three lights, like the soldier booth. Shows the gun with its attachments; drag to turn, wheel to come closer.
public class GunBooth : MonoBehaviour
{
    static readonly Vector3 Origin = new Vector3(0f, -720f, 0f);
    static GunBooth _i;

    Camera _cam;
    RenderTexture _rt;
    Transform _turn;
    GameObject _gun;
    string _key;
    const float FrontYaw = -90f;            // the muzzle to the right of the picture
    float _yaw = FrontYaw, _yawGoal = FrontYaw, _pitch = 6f, _pitchGoal = 6f, _zoom = 1f, _zoomGoal = 1f;
    float _idle;                             // seconds since the player last turned it (then it drifts slowly)

    public static RenderTexture Texture => _i != null ? _i._rt : null;

    public static GunBooth Open(int w, int h)
    {
        if (_i == null)
        {
            var go = new GameObject("GunBooth");
            go.transform.position = Origin;
            _i = go.AddComponent<GunBooth>();
            _i.Build();
        }
        _i.Size(w, h);
        return _i;
    }

    public static void Close()
    {
        if (_i != null) Destroy(_i.gameObject);
        _i = null;
    }

    void Build()
    {
        _turn = new GameObject("Turntable").transform;
        _turn.SetParent(transform, false);
        var camGo = new GameObject("BoothCamera");
        camGo.transform.SetParent(transform, false);
        _cam = camGo.AddComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cam.fieldOfView = 24f;
        _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 12f;
        _cam.allowHDR = false;
        var data = _cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.antialiasing = AntialiasingMode.None;
        data.renderShadows = false;
        data.requiresDepthTexture = false; data.requiresColorTexture = false;

        Light(new Vector3(-1.4f, 1.6f, -1.6f), 10f, new Color(1f, 0.95f, 0.86f));     // key, front left above
        Light(new Vector3(1.8f, 0.4f, -1.2f), 4f, new Color(0.78f, 0.84f, 0.95f));    // fill, front right
        Light(new Vector3(0.4f, 1.2f, 1.8f), 8f, new Color(1f, 0.9f, 0.72f));         // rim, behind
        Light(new Vector3(0f, -1.4f, -0.8f), 2f, new Color(0.7f, 0.72f, 0.75f));      // bounce from below
    }

    void Light(Vector3 p, float intensity, Color c)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = p;
        go.transform.localRotation = Quaternion.LookRotation(-p);
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot; l.spotAngle = 50f; l.innerSpotAngle = 30f;
        l.range = 8f; l.intensity = intensity; l.color = c; l.shadows = LightShadows.None;
    }

    void Size(int w, int h)
    {
        float scale = GameSettings.Data.preset <= 1 ? 0.6f : 1f;
        int tw = Mathf.Max(64, Mathf.RoundToInt(w * scale)), th = Mathf.Max(64, Mathf.RoundToInt(h * scale));
        if (_rt != null && _rt.width == tw && _rt.height == th) return;
        if (_rt != null) { _cam.targetTexture = null; _rt.Release(); Destroy(_rt); }
        _rt = new RenderTexture(tw, th, 24, RenderTextureFormat.ARGB32) { name = "GunBooth", antiAliasing = GameSettings.Data.preset <= 1 ? 2 : 8 };
        _rt.Create();
        _cam.targetTexture = _rt;
        _cam.aspect = tw / (float)th;
    }

    void OnDestroy()
    {
        if (_cam != null) _cam.targetTexture = null;
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
        if (_i == this) _i = null;
    }

    /// <summary>Show this gun with these attachments (null: none).</summary>
    public void Show(WeaponData w, AttachmentData[] mods)
    {
        string key = (w != null ? w.name : "-") + "|" + Gunsmith.Encode(mods);
        if (key == _key && _gun != null) return;
        bool sameGun = _key != null && _key.Split('|')[0] == (w != null ? w.name : "-");
        _key = key;
        if (_gun != null) Destroy(_gun);
        _gun = null;
        if (w == null || w.Gun == null) return;
        _gun = Instantiate(w.Gun, _turn);
        _gun.name = "Gun";
        foreach (var c in _gun.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var l in _gun.GetComponentsInChildren<Light>(true)) l.enabled = false;            // flashlights: not in the booth
        foreach (var a in _gun.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        var gm = _gun.GetComponent<GunModel>();
        if (gm != null && mods != null) gm.Fit(mods);
        foreach (var l in _gun.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (var lr in _gun.GetComponentsInChildren<LineRenderer>(true)) lr.enabled = false;    // laser beams
        _gun.transform.localPosition = Vector3.zero;
        _gun.transform.localRotation = Quaternion.identity;
        if (!sameGun) { _yawGoal = FrontYaw; _pitchGoal = 6f; _zoomGoal = 1f; _idle = 0f; }
    }

    public void Spin(float yaw, float pitch = 0f)
    {
        _yawGoal += yaw;
        _pitchGoal = Mathf.Clamp(_pitchGoal + pitch, -35f, 45f);
        _idle = 0f;
    }
    public void Zoom(float d) { _zoomGoal = Mathf.Clamp(_zoomGoal + d, 0.5f, 1.4f); _idle = 0f; }
    public void Face() { _yawGoal = FrontYaw + Mathf.Round((_yawGoal - FrontYaw) / 360f) * 360f; _pitchGoal = 6f; _zoomGoal = 1f; }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime, k = 1f - Mathf.Exp(-dt * 10f);
        _idle += dt;
        if (_idle > 6f) _yawGoal += dt * 6f;                  // a slow drift when nobody turns it
        _yaw = Mathf.Lerp(_yaw, _yawGoal, k);
        _pitch = Mathf.Lerp(_pitch, _pitchGoal, k);
        _zoom = Mathf.Lerp(_zoom, _zoomGoal, k);
        if (_gun == null) return;

        // turn about the gun's own middle, then frame it from the front
        _turn.localRotation = Quaternion.identity;
        _gun.transform.localPosition = Vector3.zero;
        var b = Bounds(_gun);
        _gun.transform.localPosition = -_turn.InverseTransformPoint(b.center);
        _turn.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        float size = b.extents.magnitude;
        // the gun is long and thin: frame its length across the picture, not its whole bounding sphere
        float dist = size / Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, _cam.aspect) * 1.18f * _zoom;
        _cam.transform.position = _turn.position + new Vector3(0f, 0f, -dist);
        _cam.transform.rotation = Quaternion.identity;
    }

    static Bounds Bounds(GameObject go)
    {
        var b = new Bounds(go.transform.position, Vector3.zero); bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r is LineRenderer || r is ParticleSystemRenderer || !r.enabled) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
