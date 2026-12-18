using UnityEngine;
using UnityEngine.Rendering.Universal;

// When no camera draws to the screen (loading between scenes, the map before the player spawns),
// this one clears it to black so the menus never sit on an uncleared picture (smears on some PCs and phones,
// "No cameras rendering" in the editor). It draws nothing, and turns itself off while any other screen camera is on.
public class BackupCamera : MonoBehaviour
{
    static BackupCamera _i;
    static readonly Camera[] _all = new Camera[64];
    Camera _cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("BackupCamera");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<BackupCamera>();
    }

    void Awake()
    {
        _cam = gameObject.AddComponent<Camera>();
        _cam.cullingMask = 0;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = Color.black;
        _cam.depth = -100f;
        _cam.useOcclusionCulling = false;
        _cam.allowHDR = false; _cam.allowMSAA = false;
        var d = _cam.GetUniversalAdditionalCameraData();
        d.renderPostProcessing = false; d.renderShadows = false;
        d.requiresDepthTexture = false; d.requiresColorTexture = false;
        _cam.enabled = false;
    }

    void LateUpdate()
    {
        int n = Camera.GetAllCameras(_all);
        bool other = false;
        for (int i = 0; i < n && i < _all.Length; i++)
        {
            var c = _all[i];
            if (c == null || c == _cam || c.targetTexture != null) continue;
            var d = c.GetUniversalAdditionalCameraData();
            if (d != null && d.renderType == CameraRenderType.Overlay) continue;
            other = true; break;
        }
        if (_cam.enabled == other) _cam.enabled = !other;
        System.Array.Clear(_all, 0, n);
    }
}
