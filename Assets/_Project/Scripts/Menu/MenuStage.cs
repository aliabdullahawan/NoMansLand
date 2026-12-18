using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// What is behind the menus in the MainMenu scene.
//   MenuSet (made by Tools > NoMansLand > UI > Build Menu Set): a real corner of the island with the soldier standing in it;
//     the camera moves between one view per screen. Graphics levels below Normal show its photo (MenuArt/MenuStill) instead.
//   no set: the screens draw their own dark backdrop.
// The Armory shows the soldier on its own in a small "booth" (SoldierBooth), on every graphics level.
public static class MenuStage
{
    public enum View { Main, Armory, Lobby }
    public static View Current { get; private set; }

    /// <summary>The live 3D set is shown (a set exists and the graphics level is Normal or more).</summary>
    public static bool Has3D => MenuSet.I != null && SettingsApply.MenuRich;

    public static void Show(View v)
    {
        Current = v;
        var set = MenuSet.I;
        if (set != null) set.Go(v, Has3D);
    }

    /// <summary>The soldier in the set follows the Armory choice.</summary>
    public static void SoldierChanged()
    {
        if (MenuSet.I != null) MenuSet.I.Refresh();
    }
}

// A soldier alone in front of a camera that draws into a texture (Armory). Far below the world, with its own lights.
public class SoldierBooth : MonoBehaviour
{
    static readonly Vector3 Origin = new Vector3(0f, -600f, 0f);
    static SoldierBooth _i;

    Camera _cam;
    RenderTexture _rt;
    Transform _turn;
    SoldierBody _body;
    int _skin = -99, _team = -1;
    WeaponData _gun;
    // 0 faces the camera; a little negative turns the soldier towards the right of the picture
    const float FrontYaw = -20f;
    float _yaw = FrontYaw, _yawGoal = FrontYaw;

    public static RenderTexture Texture => _i != null ? _i._rt : null;

    /// <summary>Make the booth (if needed) with a picture of this size in pixels.</summary>
    public static SoldierBooth Open(int w, int h)
    {
        if (_i == null)
        {
            var go = new GameObject("SoldierBooth");
            go.transform.position = Origin;
            _i = go.AddComponent<SoldierBooth>();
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
        camGo.transform.localPosition = new Vector3(0f, 1.32f, 4.6f);
        camGo.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 1.18f, 0f) - camGo.transform.localPosition);
        _cam = camGo.AddComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cam.fieldOfView = 30f;
        _cam.nearClipPlane = 0.2f; _cam.farClipPlane = 30f;
        _cam.allowHDR = false;
        var data = _cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.antialiasing = AntialiasingMode.None;
        data.renderShadows = false;
        data.requiresDepthTexture = false; data.requiresColorTexture = false;

        Light(new Vector3(-2.2f, 3.0f, 3.2f), 9f, 38f, new Color(1f, 0.95f, 0.86f));     // key, front left
        Light(new Vector3(2.6f, 1.6f, 2.4f), 3.2f, 45f, new Color(0.78f, 0.84f, 0.95f)); // fill, front right
        Light(new Vector3(0.6f, 2.8f, -2.8f), 8f, 40f, new Color(1f, 0.9f, 0.7f));       // rim, behind
    }

    void Light(Vector3 p, float intensity, float angle, Color c)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = p;
        go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 1.1f, 0f) - p);
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot; l.spotAngle = angle; l.innerSpotAngle = angle * 0.6f;
        l.range = 12f; l.intensity = intensity; l.color = c; l.shadows = LightShadows.None;
    }

    void Size(int w, int h)
    {
        // smaller texture on the lowest levels
        float scale = GameSettings.Data.preset <= 1 ? 0.6f : 1f;
        int tw = Mathf.Max(64, Mathf.RoundToInt(w * scale)), th = Mathf.Max(64, Mathf.RoundToInt(h * scale));
        if (_rt != null && _rt.width == tw && _rt.height == th) return;
        if (_rt != null) { _cam.targetTexture = null; _rt.Release(); Destroy(_rt); }
        _rt = new RenderTexture(tw, th, 24, RenderTextureFormat.ARGB32) { name = "SoldierBooth", antiAliasing = GameSettings.Data.preset <= 1 ? 1 : 4 };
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

    /// <summary>Show this soldier (-1 = the team's own soldiers) holding this gun.</summary>
    public void Show(int skin, int team, WeaponData gun)
    {
        if (_body != null && skin == _skin && team == _team && gun == _gun) return;
        if (_body != null) Destroy(_body.gameObject);
        _skin = skin; _team = team; _gun = gun;
        _body = MakeBody(_turn, skin, team, gun);
    }

    /// <summary>Turn the soldier (degrees; drag or right stick).</summary>
    public void Spin(float degrees) => _yawGoal += degrees;
    public void Face() => _yawGoal = FrontYaw + Mathf.Round((_yawGoal - FrontYaw) / 360f) * 360f;

    void Update()
    {
        _yaw = Mathf.Lerp(_yaw, _yawGoal, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
        _turn.localRotation = Quaternion.Euler(0f, _yaw, 0f);
    }

    /// <summary>A standing soldier (no network) under 'parent'.</summary>
    public static SoldierBody MakeBody(Transform parent, int skin, int team, WeaponData gun)
    {
        var go = new GameObject("Soldier");
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        var sb = go.AddComponent<SoldierBody>();
        sb.standalone = true;
        sb.skin = skin;
        sb.team = Mathf.Clamp(team, 0, 1);
        sb.variant = 0;
        sb.weapon = gun;
        sb.lowReady = 1f;          // at rest, rifle held low, as a soldier stands for a photo
        go.SetActive(true);
        return sb;
    }
}
