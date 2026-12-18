using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// A small live view of the game camera inside a menu (graphics and post-FX previews): a second camera at the main
// camera's place renders into a texture while the panel is visible. Nothing is drawn when there is no camera.
public class PreviewView : MonoBehaviour
{
    RawImage _img;
    RenderTexture _rt;
    Camera _cam;
    float _next;
    public bool slowMotion;              // menus at the lowest levels: 10 updates a second

    public static PreviewView Make(RectTransform parent)
    {
        var raw = parent.gameObject.AddComponent<RawImage>();
        raw.color = Color.white;
        raw.raycastTarget = false;
        var v = parent.gameObject.AddComponent<PreviewView>();
        v._img = raw;
        return v;
    }

    Camera Source()
    {
        var m = Camera.main;
        if (m != null && m.isActiveAndEnabled && m.targetTexture == null) return m;
        foreach (var c in Camera.allCameras) if (c != _cam && c.targetTexture == null && c.cameraType == CameraType.Game) return c;
        return null;
    }

    void OnEnable() { _next = 0f; }
    void OnDisable() { if (_cam != null) _cam.enabled = false; }

    void LateUpdate()
    {
        var src = Source();
        if (src == null) { _img.color = new Color(0.08f, 0.1f, 0.12f, 1f); _img.texture = null; return; }
        var r = ((RectTransform)transform).rect;
        int w = Mathf.Clamp(Mathf.RoundToInt(r.width), 64, 1280), h = Mathf.Clamp(Mathf.RoundToInt(r.height), 36, 720);
        if (_rt == null || _rt.width != w || _rt.height != h)
        {
            if (_rt != null) { _rt.Release(); Destroy(_rt); }
            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR) { name = "MenuPreview", antiAliasing = 1 };
            _rt.Create();
        }
        if (_cam == null)
        {
            var go = new GameObject("PreviewCamera");
            go.hideFlags = HideFlags.HideAndDontSave;
            _cam = go.AddComponent<Camera>();
            _cam.enabled = false;
        }
        // the copy renders on its own (URP draws every enabled camera); at the lowest levels only 10 times a second
        if (Time.unscaledTime < _next) { _cam.enabled = false; return; }
        _next = Time.unscaledTime + (slowMotion || !SettingsApply.Motion ? 0.1f : 0f);
        _cam.CopyFrom(src);
        _cam.depth = src.depth - 1f;
        _cam.targetTexture = _rt;
        _cam.aspect = (float)w / h;
        var sd = src.GetUniversalAdditionalCameraData(); var d = _cam.GetUniversalAdditionalCameraData();
        if (sd != null && d != null)
        {
            d.renderPostProcessing = sd.renderPostProcessing; d.antialiasing = sd.antialiasing;
            d.volumeLayerMask = sd.volumeLayerMask; d.renderShadows = sd.renderShadows; d.requiresDepthTexture = sd.requiresDepthTexture;
        }
        _cam.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        _cam.enabled = true;
        _img.texture = _rt;
        _img.color = Color.white;
    }

    void OnDestroy()
    {
        if (_cam != null) Destroy(_cam.gameObject);
        if (_rt != null) { _rt.Release(); Destroy(_rt); }
    }
}
