using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Lives in the MainMenu scene. views / spots are in View order (Main, Armory, Lobby).
public class MenuSet : MonoBehaviour
{
    public static MenuSet I { get; private set; }
    public Camera cam;
    public Transform[] views = new Transform[3];
    public Transform soldierSpot;
    public GameObject live;                 // the 3D part (terrain, props, lights): off on the lowest levels
    public Texture2D still;                 // photo of the main view for the lowest levels
    public Light sun;                       // the island's sun (copied)
    public int sky = -1;                    // TimeOfDayApplier preset for the menu
    public Material skyMaterial;            // that preset's sky
    Material _skyCopy;

    SoldierBody _body;
    int _skin = -99;
    WeaponData _gun;
    Vector3 _pos, _vel;
    Quaternion _rot;
    int _view;
    RawImage _stillImg;
    int _mask = int.MinValue; CameraClearFlags _clear; bool _post;
    Canvas _stillCanvas;

    void Awake()
    {
        I = this;
        if (still == null) still = Resources.Load<Texture2D>("MenuArt/MenuStill");
        ApplySky();
    }
    void OnDestroy()
    {
        if (I == this) I = null;
        if (_stillCanvas != null) Destroy(_stillCanvas.gameObject);
        if (_skyCopy != null) Destroy(_skyCopy);
    }

    // the island's look for one sky preset (as TimeOfDayApplier does in a match), without touching the match's sky
    void ApplySky()
    {
        if (sky < 0 || sky >= TimeOfDayApplier.Presets.Length) return;
        var p = TimeOfDayApplier.Presets[sky];
        if (skyMaterial != null)
        {
            _skyCopy = new Material(skyMaterial) { name = skyMaterial.name + " (menu)" };
            if (_skyCopy.HasProperty("_Exposure")) _skyCopy.SetFloat("_Exposure", p.skyExposure);
            if (_skyCopy.HasProperty("_Rotation")) _skyCopy.SetFloat("_Rotation", p.skyRotation);
            if (_skyCopy.HasProperty("_Tint")) _skyCopy.SetColor("_Tint", p.skyTint * 0.5f);
            RenderSettings.skybox = _skyCopy;
        }
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(p.sunPitch, p.sunYaw, 0f);
            sun.color = p.sunColor;
            sun.intensity = p.sunIntensity;
            sun.shadowStrength = Mathf.Min(1f, p.shadowStrength + 0.2f);
        }
        float fill = Mathf.Lerp(0.78f, 1f, p.darkness);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = p.ambientSky * fill;
        RenderSettings.ambientEquatorColor = p.ambientEquator * fill;
        RenderSettings.ambientGroundColor = p.ambientGround * fill;
        RenderSettings.reflectionIntensity = p.reflections;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = p.fogColor;
        RenderSettings.fogStartDistance = p.fogStart;
        RenderSettings.fogEndDistance = p.fogEnd;
        SettingsApply.Fog();
        DynamicGI.UpdateEnvironment();
    }

    public void Go(MenuStage.View v, bool live3d)
    {
        _view = (int)v;
        if (live != null && live.activeSelf != live3d) live.SetActive(live3d);
        if (cam != null)
        {
            // the camera always stays on (no camera = an uncleared screen behind the menus, and the editor's
            // "No cameras rendering"); on the photo levels it only clears to black and draws nothing
            if (_mask == int.MinValue) { _mask = cam.cullingMask; _clear = cam.clearFlags; _post = cam.GetUniversalAdditionalCameraData().renderPostProcessing; }
            cam.enabled = true;
            cam.cullingMask = live3d ? _mask : 0;
            cam.clearFlags = live3d ? _clear : CameraClearFlags.SolidColor;
            if (!live3d) cam.backgroundColor = Color.black;
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = live3d && _post;
            d.renderShadows = live3d;
        }
        ShowStill(!live3d);
        if (live3d) Refresh();
    }

    public void Refresh()
    {
        if (soldierSpot == null || !isActiveAndEnabled) return;
        var cat = WeaponCatalog.I;
        WeaponData gun = null;
        if (cat != null && cat.primaries != null && cat.primaries.Length > 0)
            gun = cat.primaries[Mathf.Clamp(RoomSettings.PrimaryIndex, 0, cat.primaries.Length - 1)];
        if (_body != null && _skin == RoomSettings.Skin && _gun == gun) return;
        if (_body != null) Destroy(_body.gameObject);
        _skin = RoomSettings.Skin; _gun = gun;
        _body = SoldierBooth.MakeBody(soldierSpot, _skin, RoomSettings.PreferredTeam, gun);
    }

    void LateUpdate()
    {
        if (cam == null || !cam.enabled || cam.cullingMask == 0 || views == null || _view >= views.Length || views[_view] == null) return;
        var t = views[_view];
        if (_pos == Vector3.zero) { _pos = t.position; _rot = t.rotation; }
        float k = SettingsApply.Motion ? 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3.2f) : 1f;
        _pos = Vector3.SmoothDamp(_pos, t.position, ref _vel, SettingsApply.Motion ? 0.55f : 0f, Mathf.Infinity, Time.unscaledDeltaTime);
        _rot = Quaternion.Slerp(_rot, t.rotation, k);
        // a slow drift so the picture is alive
        float s = Time.unscaledTime;
        var drift = SettingsApply.Motion ? new Vector3(Mathf.Sin(s * 0.21f), Mathf.Sin(s * 0.17f) * 0.5f, 0f) * 0.06f : Vector3.zero;
        cam.transform.SetPositionAndRotation(_pos + _rot * drift, _rot);
    }

    void ShowStill(bool on)
    {
        if (!on || still == null)
        {
            if (_stillCanvas != null) _stillCanvas.gameObject.SetActive(false);
            return;
        }
        if (_stillCanvas == null)
        {
            var go = new GameObject("MenuStill", typeof(RectTransform));
            go.layer = 5;
            _stillCanvas = go.AddComponent<Canvas>();
            _stillCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _stillCanvas.sortingOrder = -50;            // under the menus (500), over the empty camera picture
            var img = Ui.Fill(Ui.Rect("Photo", go.transform));
            _stillImg = img.gameObject.AddComponent<RawImage>();
            _stillImg.texture = still; _stillImg.raycastTarget = false;
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = still.width / (float)Mathf.Max(1, still.height);
        }
        _stillCanvas.gameObject.SetActive(true);
    }
}
