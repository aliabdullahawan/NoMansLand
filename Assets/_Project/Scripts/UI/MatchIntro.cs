using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// What every screen shows at the start of a match (Match.Phase, set by the server):
//   warm-up : walk around for 10 s, the world in grey, "WARM-UP 0:08" at the top
//   flyover : the camera flies slowly over the battle area (mode, area and goal written low on the screen)
//   count   : back in your eyes at the start, big 3 - 2 - 1, nobody moves
//   GO      : the grey turns to colour, the clock runs
// The grey is a colour-adjustment volume over everything (where post-processing is off it stays out, nothing breaks).
public class MatchIntro : MonoBehaviour
{
    static MatchIntro _i;
    /// <summary>The flyover camera is on (the HUD hides).</summary>
    public static bool Cinematic { get; private set; }
    /// <summary>How grey the picture is now (0 colour .. 1 grey).</summary>
    public static float Grey { get; private set; }
    public static string PhaseName => Match.PhaseName;

    Canvas _canvas;
    TextMeshProUGUI _top, _topSub, _big, _title, _sub;
    Image _shade;
    Volume _vol;
    VolumeProfile _profile;
    Camera _cam, _player;
    int _playerMask;
    float _flyT, _bigAt = -9f, _goAt = -99f;
    int _lastCount = -1, _lastPhase = -1;
    Camera _layerFor;
    Vector3 _fromPos; Quaternion _fromRot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _i = null; Cinematic = false; Grey = 0f; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (_i != null) return;
        var go = new GameObject("MatchIntro");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        _i = go.AddComponent<MatchIntro>();
    }

    void Awake()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 430;                         // over the HUD, under the touch buttons and the menus
        var sc = gameObject.AddComponent<CanvasScaler>();
        sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920f, 1080f);
        sc.matchWidthOrHeight = 1f;
        var root = (RectTransform)transform;

        // the flyover: dark bands top and bottom (a film look) so the words read over any sky
        _shade = Ui.Img(root, new Color(0f, 0f, 0f, 0f), null, "Bands");
        Ui.Fill(_shade.rectTransform);
        _shade.sprite = null;
        var bandTop = Ui.Img(_shade.transform, new Color(0f, 0f, 0f, 0.85f), null, "Top");
        Ui.Pin(bandTop.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(4000f, 110f));
        var bandLow = Ui.Img(_shade.transform, new Color(0f, 0f, 0f, 0.85f), null, "Low");
        Ui.Pin(bandLow.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(4000f, 110f));

        _top = Ui.Shadow(Ui.Label(root, "", 34f, Ui.Bold, Ui.Text, TextAlignmentOptions.Center, "Top"));
        Ui.Pin(_top.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -132f), new Vector2(900f, 44f));
        _top.characterSpacing = 6f;
        _topSub = Ui.Shadow(Ui.Label(root, "", 20f, Ui.Medium, Ui.Text2, TextAlignmentOptions.Center, "TopSub"));
        Ui.Pin(_topSub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -176f), new Vector2(900f, 28f));
        _topSub.characterSpacing = 2f;

        _big = Ui.Shadow(Ui.Label(root, "", 190f, Ui.Bold, Color.white, TextAlignmentOptions.Center, "Count"), 0.9f);
        Ui.Pin(_big.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(800f, 230f));

        _title = Ui.Shadow(Ui.Label(root, "", 58f, Ui.Bold, Ui.Text, TextAlignmentOptions.BottomLeft, "Title"));
        Ui.Pin(_title.rectTransform, new Vector2(0f, 0f), new Vector2(120f, 190f), new Vector2(1400f, 70f));
        _title.characterSpacing = 4f;
        _sub = Ui.Shadow(Ui.Label(root, "", 24f, Ui.Medium, Ui.Gold, TextAlignmentOptions.TopLeft, "Sub"));
        Ui.Pin(_sub.rectTransform, new Vector2(0f, 0f), new Vector2(122f, 140f), new Vector2(1400f, 50f));
        _sub.characterSpacing = 2f;

        // grey: a colour-adjustment override on top of every other volume
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        var ca = _profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(-100f);
        ca.contrast.Override(8f);
        ca.postExposure.Override(-0.15f);
        var vgo = new GameObject("GreyVolume");
        vgo.transform.SetParent(transform, false);
        _vol = vgo.AddComponent<Volume>();
        _vol.isGlobal = true;
        _vol.priority = 2000f;                              // over the settings volume (1000) and the map's own
        _vol.sharedProfile = _profile;
        _vol.weight = 0f;
        Show(false, false, false, false);
    }

    void OnDestroy()
    {
        if (_profile != null) Destroy(_profile);
        EndFly();
    }

    void Show(bool top, bool big, bool film, bool words)
    {
        _top.enabled = _topSub.enabled = top;
        _big.enabled = big;
        _shade.gameObject.SetActive(film);
        _title.enabled = _sub.enabled = words;
    }

    void Update()
    {
        bool inMatch = NetworkClient.isConnected && NetworkClient.localPlayer != null && MenuFlow.IsMap(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
        if (!inMatch)
        {
            EndFly();
            Grey = 0f; _vol.weight = 0f; _lastPhase = -1; _lastCount = -1;
            if (_canvas.enabled) _canvas.enabled = false;
            return;
        }
        var top = MenuRoot.I != null ? MenuRoot.I.Top : null;
        bool covered = top != null && !(top is ArmoryScreen || top is GunsmithScreen);     // pause, settings: hide; the armory: keep the count
        if (_canvas.enabled == covered) _canvas.enabled = !covered;

        int phase = Match.Over ? Match.Playing : Match.Phase;
        if (phase != _lastPhase)
        {
            if (_lastPhase >= 0 && _lastPhase < Match.Playing && phase == Match.Playing) { _goAt = Time.unscaledTime; _bigAt = Time.unscaledTime; }
            if (phase == Match.Flyover) StartFly();
            if (phase != Match.Flyover) EndFly();
            _lastPhase = phase;
        }

        // the volume must sit on a layer the game camera reads volumes from
        var cam = Camera.main;
        if (cam != null && cam != _layerFor)
        {
            _layerFor = cam;
            var cd = cam.GetUniversalAdditionalCameraData();
            int layer = 0;
            if (cd != null && (cd.volumeLayerMask.value & 1) == 0)
                for (int i = 0; i < 32; i++) if ((cd.volumeLayerMask.value & (1 << i)) != 0) { layer = i; break; }
            _vol.gameObject.layer = layer;
        }

        // grey until GO, then colour over 1.6 s
        float want = phase < Match.Playing ? 1f : 0f;
        Grey = want > 0f ? 1f : Mathf.Clamp01(1f - (Time.unscaledTime - _goAt) / 1.6f);
        _vol.weight = Grey;
        // the grey is a post-processing effect: with post-processing off in the settings it is on only while grey
        if (cam != null)
        {
            var cd = cam.GetUniversalAdditionalCameraData();
            bool post = Grey > 0.001f || GameSettings.Data.postFx;
            if (cd != null && cd.renderPostProcessing != post) cd.renderPostProcessing = post;
        }

        float left = Mathf.Max(0f, Match.PhaseLeft);
        switch (phase)
        {
            case Match.WarmUp:
                Show(true, false, false, false);
                _top.text = "WARM-UP  0:" + Mathf.CeilToInt(left).ToString("00");
                _topSub.text = "LOOK AROUND  •  NO DAMAGE  •  THE MATCH STARTS SOON";
                break;
            case Match.Flyover:
                Show(false, false, true, true);
                _title.text = ModeName() + "  —  " + AreaName();
                _sub.text = Goal();
                Fly();
                break;
            case Match.Count:
                Show(false, true, false, false);
                int n = Mathf.Clamp(Mathf.CeilToInt(left), 1, 3);
                if (n != _lastCount) { _lastCount = n; _bigAt = Time.unscaledTime; }
                _big.text = n.ToString();
                Pop(Ui.Text);
                break;
            default:
                _lastCount = -1;
                float since = Time.unscaledTime - _bigAt;
                bool go = since < 1.1f && !Match.Over;
                Show(false, go, false, false);
                if (go) { _big.text = "GO"; Pop(Ui.Gold); }
                break;
        }
    }

    // the number lands big and settles (and fades out at the end of GO)
    void Pop(Color c)
    {
        float t = Time.unscaledTime - _bigAt;
        float s = Mathf.Lerp(1.35f, 1f, 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.25f), 3f));
        _big.rectTransform.localScale = Vector3.one * s;
        float a = _big.text == "GO" ? (t < 0.75f ? 1f : Mathf.Clamp01(1f - (t - 0.75f) / 0.35f)) : 1f;
        _big.color = new Color(c.r, c.g, c.b, a);
    }

    static string ModeName()
    {
        switch (Match.Mode)
        {
            case MatchMode.TDM: return "TEAM DEATHMATCH";
            case MatchMode.DM: return "DEATHMATCH";
            case MatchMode.Capture: return "CAPTURE";
            case MatchMode.Warfare: return "WARFARE";
        }
        return Match.Mode.ToString().ToUpperInvariant();
    }

    static string AreaName() => MapSector.Active >= 0 && MapSector.Active < MapSector.Names.Length ? MapSector.Names[MapSector.Active].ToUpperInvariant() : "MAN'S LAND";

    static string Goal()
    {
        var me = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.GetComponent<PlayerScore>() : null;
        string team = me == null || Match.FFA ? "" : (me.Team == 0 ? "RED" : "BLUE") + "  •  ";
        string limit = Match.Limit > 0 ? Match.Limit.ToString() : "";
        switch (Match.Mode)
        {
            case MatchMode.TDM: return team + "FIRST TEAM TO " + limit + " KILLS";
            case MatchMode.DM: return "EVERYONE FOR THEMSELVES  •  FIRST TO " + limit + " KILLS";
            case MatchMode.Capture: return team + "HOLD THE POINTS  •  FIRST TO " + limit + " POINTS";
            case MatchMode.Warfare: return team + (me != null && me.Team == Match.Attackers ? "ATTACK: TAKE EVERY POINT OF THE SECTOR" : "DEFEND: HOLD THE POINTS UNTIL THE TIME RUNS OUT");
        }
        return team;
    }

    // ------------------------------------------------------------------ the flyover camera
    Rect Area()
    {
        int s = MapSector.Active;
        if (s >= 0 && s < BattleMap.SectorBox.Length) return BattleMap.SectorBox[s];
        return Rect.MinMaxRect(-190f, -200f, 190f, 160f);
    }

    void StartFly()
    {
        _player = Camera.main;
        if (_player == null) return;
        if (_cam == null)
        {
            var go = new GameObject("FlyoverCamera");
            go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>();
        }
        _cam.CopyFrom(_player);
        _cam.tag = "Untagged";
        _cam.depth = _player.depth + 20f;
        _cam.fieldOfView = 52f;
        _cam.farClipPlane = Mathf.Max(_player.farClipPlane, 600f);
        var pd = _player.GetUniversalAdditionalCameraData();
        var d = _cam.GetUniversalAdditionalCameraData();
        d.renderType = CameraRenderType.Base;
        d.renderPostProcessing = pd.renderPostProcessing;
        d.antialiasing = pd.antialiasing;
        d.renderShadows = pd.renderShadows;
        _cam.enabled = true;
        // the player's camera keeps running (the HUD and others read Camera.main) but draws nothing for now
        _playerMask = _player.cullingMask;
        _player.cullingMask = 0;
        _flyT = 0f;
        Cinematic = true;
        var r = Area();
        Vector3 c = BattleMap.Ground(r.center.x, r.center.y);
        float rad = Mathf.Max(r.width, r.height) * 0.62f + 25f;
        // never further than the fog lets us see (thick fog: a low, close circle)
        float fogEnd = RenderSettings.fog ? RenderSettings.fogEndDistance : 1000f;
        rad = Mathf.Clamp(rad, 30f, Mathf.Max(30f, fogEnd * 0.5f));
        // start on the side away from us, so the camera comes home towards our start
        Vector3 me = _player.transform.position;
        Vector3 away = new Vector3(c.x - me.x, 0f, c.z - me.z);
        if (away.sqrMagnitude < 1f) away = Vector3.forward;
        _a0 = Mathf.Atan2(away.z, away.x) * Mathf.Rad2Deg + 50f;
        _center = c; _radius = rad;
    }

    float _a0, _radius;
    Vector3 _center;

    void Fly()
    {
        if (_cam == null || _player == null) return;
        _flyT += Time.unscaledDeltaTime;
        float T = Match.FlyoverTime;
        float u = Mathf.Clamp01(_flyT / T);
        float e = u * u * (3f - 2f * u);
        // a slow arc round the area, sinking a little, looking at its middle
        float ang = (_a0 - 100f * e) * Mathf.Deg2Rad;
        float rad = Mathf.Lerp(_radius, _radius * 0.7f, e);
        float h = Mathf.Lerp(_radius * 0.45f + 14f, _radius * 0.25f + 10f, e);
        var pos = _center + new Vector3(Mathf.Cos(ang) * rad, h, Mathf.Sin(ang) * rad);
        float ground = BattleMap.Ground(pos.x, pos.z).y;
        pos.y = Mathf.Max(pos.y, ground + 10f);
        var rot = Quaternion.LookRotation(_center + Vector3.up * 4f - pos);
        // the last 1.2 s: glide down into our own eyes
        float blend = Mathf.Clamp01((_flyT - (T - 1.2f)) / 1.2f);
        blend = blend * blend * (3f - 2f * blend);
        var eye = _player.transform;
        pos = Vector3.Lerp(pos, eye.position, blend);
        rot = Quaternion.Slerp(rot, eye.rotation, blend);
        _cam.fieldOfView = Mathf.Lerp(52f, _player.fieldOfView, blend);
        _cam.transform.SetPositionAndRotation(pos, rot);
    }

    void EndFly()
    {
        if (_cam != null) _cam.enabled = false;
        if (_player != null && _player.cullingMask == 0) _player.cullingMask = _playerMask;
        _player = null;
        Cinematic = false;
    }
}
