using System.Collections;
using System.IO;
using UnityEngine;

// Test-only: first-person arms holding guns, posed exactly as in game (ViewModel.BasePose + HandGrip + FirstPersonArms),
// rendered per entry from the eye and in close-up on each hand, into Library/MansLandCmd/hands_<view>.png.
// Only exists in the scene the armory "Capture FP Hands" menu creates.
public class HandsShowcase : MonoBehaviour
{
    [System.Serializable]
    public class Entry { public WeaponData weapon; public AttachmentData[] mods; public float ads; public GameObject arms; public string label; }

    public Entry[] entries;
    public int cell = 360;
    public float spacing = 20f;
    public string outPrefix = "hands";
    public float eyeFov = 60f;
    public bool sideViews = true;

    class Rig { public Transform eye, holder; public GunModel gun; public FirstPersonArms arms; public bool pistol; }
    Rig[] _rigs;

    void Awake() { Application.runInBackground = true; }

    IEnumerator Start()
    {
        _rigs = new Rig[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            var r = new Rig();
            r.eye = new GameObject("Eye_" + i).transform;
            r.eye.position = new Vector3(i * spacing, 1.6f, 0f);
            r.holder = new GameObject("Holder").transform; r.holder.SetParent(r.eye, false);
            if (e.weapon != null && e.weapon.Gun != null)
            {
                var g = Instantiate(e.weapon.Gun, r.holder);
                r.gun = g.GetComponent<GunModel>();
                if (r.gun != null) r.gun.Fit(e.mods);
                r.pistol = e.weapon.IsPistol;
            }
            r.arms = FirstPersonArms.Create(e.arms, r.holder, 0);
            _rigs[i] = r;
        }
        float t = 0f;
        while (t < 1.2f) { PoseAll(Time.deltaTime); t += Time.deltaTime; yield return null; }
        PoseAll(0.02f);
        var rep = new System.Text.StringBuilder();
        for (int i = 0; i < _rigs.Length; i++)
        {
            var g = _rigs[i].gun;
            string h = g != null && g.sight != null && g.grip != null ? $"sightH {(g.sight.localPosition.y - g.grip.localPosition.y) * 100f:F1}cm style {HandGrip.StyleOf(g, _rigs[i].pistol)} " : "";
            rep.AppendLine($"{i} {entries[i].label}: {h}{(_rigs[i].arms != null ? _rigs[i].arms.Report() : "no arms")}");
        }
        File.WriteAllText("Library/MansLandCmd/" + outPrefix + "_report.txt", rep.ToString());
        Capture();
#if UNITY_EDITOR
        File.WriteAllText("Library/MansLandCmd/" + outPrefix + "_done.txt", System.DateTime.Now.ToString("HH:mm:ss"));
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    void PoseAll(float dt)
    {
        for (int i = 0; i < _rigs.Length; i++)
        {
            var r = _rigs[i];
            if (r.gun == null || r.arms == null) continue;
            ViewModel.BasePose(r.gun, r.pistol, entries[i].ads, out Vector3 pos, out Quaternion rot, out _, out _);
            r.gun.transform.localPosition = pos; r.gun.transform.localRotation = rot;
            var style = HandGrip.StyleOf(r.gun, r.pistol);
            var grip = style == GripStyle.Pistol ? FirstPersonArms.Grip.Pistol : style == GripStyle.Vertical ? FirstPersonArms.Grip.Vertical : FirstPersonArms.Grip.Rifle;
            r.arms.Drive(grip, r.pistol, HandGrip.Right(r.gun, r.pistol).ToWorld(r.gun.transform), 1f, HandGrip.Left(r.gun, style).ToWorld(r.gun.transform), 1f, dt);
        }
    }

    void Capture()
    {
        var camGo = new GameObject("HandsCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.46f, 0.5f);
        var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        int n = entries.Length, cols = Mathf.Min(n, 6), rows = (n + cols - 1) / cols;
        var lines = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++) lines.AppendLine($"{i}: {entries[i].label}");
        File.WriteAllText("Library/MansLandCmd/" + outPrefix + ".txt", lines.ToString());
        // 0 = the player's eye, 1 = right hand from the right, 2 = support hand from below left, 3 = side view of arms + gun,
        // 4 = right hand from the front left (fingers round the grip), 5 = support hand from above right
        for (int view = 0; view < 6; view++)
        {
            var sheet = new Texture2D(cell * cols, cell * rows, TextureFormat.RGB24, false);
            var px = new Texture2D(cell, cell, TextureFormat.RGB24, false);
            for (int i = 0; i < n; i++)
            {
                var r = _rigs[i];
                Transform e = r.eye;
                cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f;
                Vector3 target = r.gun != null ? (r.gun.grip != null ? r.gun.grip.position : r.gun.transform.position) : e.position;
                Transform gt = r.gun != null ? r.gun.transform : e;
                Vector3 f = r.gun != null && r.gun.foregrip != null ? r.gun.foregrip.position : target;
                if (r.pistol) f = target + gt.up * -0.02f;
                switch (view)
                {
                    case 0: camGo.transform.SetPositionAndRotation(e.position, e.rotation); cam.fieldOfView = 60f; break;
                    case 1: camGo.transform.position = target + gt.TransformVector(new Vector3(0.36f, 0.0f, 0.0f)); camGo.transform.LookAt(target, gt.up); break;
                    case 2: camGo.transform.position = f + gt.TransformVector(new Vector3(-0.3f, -0.16f, 0.0f)); camGo.transform.LookAt(f, gt.up); break;
                    case 4: camGo.transform.position = target + gt.TransformVector(new Vector3(-0.22f, -0.08f, 0.24f)); camGo.transform.LookAt(target, gt.up); break;
                    case 5: camGo.transform.position = f + gt.TransformVector(new Vector3(0.24f, 0.2f, 0.06f)); camGo.transform.LookAt(f, gt.up); break;
                    default:
                        Vector3 c = r.gun != null ? r.gun.transform.position + r.gun.transform.forward * 0.1f : e.position;
                        camGo.transform.position = c + e.rotation * new Vector3(1.1f, 0.25f, 0.1f); camGo.transform.LookAt(c + e.rotation * new Vector3(0f, -0.05f, -0.1f)); cam.fieldOfView = 34f; break;
                }
                cam.Render();
                RenderTexture.active = rt;
                px.ReadPixels(new Rect(0, 0, cell, cell), 0, 0); px.Apply();
                RenderTexture.active = null;
                int col = i % cols, row = rows - 1 - i / cols;
                sheet.SetPixels(col * cell, row * cell, cell, cell, px.GetPixels());
            }
            sheet.Apply();
            File.WriteAllBytes("Library/MansLandCmd/" + outPrefix + "_" + view + ".png", sheet.EncodeToPNG());
            Destroy(sheet); Destroy(px);
        }
        // each eye view on its own, larger, as the player sees it (main camera 16:9, 70 degrees)
        var big = new RenderTexture(960, 540, 24) { antiAliasing = 4 };
        var bpx = new Texture2D(960, 540, TextureFormat.RGB24, false);
        cam.targetTexture = big; cam.nearClipPlane = 0.03f;     // as ViewModel sets the main camera
        for (int i = 0; i < n; i++)
        {
            var w = entries[i].weapon; var g = _rigs[i].gun;
            float ads = w != null && w.adsFov > 1f ? w.adsFov : 55f;
            if (g != null && g.SightKind == ScopeOverlay.Kind.Scope) ads = Mathf.Max(ads, eyeFov * 0.88f);
            cam.fieldOfView = Mathf.Lerp(eyeFov, ads, entries[i].ads);
            camGo.transform.SetPositionAndRotation(_rigs[i].eye.position, _rigs[i].eye.rotation);
            cam.Render();
            RenderTexture.active = big; bpx.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); bpx.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Library/MansLandCmd/{outPrefix}_eye{i}.png", bpx.EncodeToPNG());
            if (!sideViews || g == null) continue;
            // side view, gun-aligned: the sight line (eye to the sight marker) is checked against the model
            Transform gt = g.transform;
            Vector3 c = gt.position + gt.forward * (g.length * 0.25f);
            camGo.transform.position = c + gt.right * 1.4f; camGo.transform.LookAt(c, gt.up); cam.fieldOfView = 34f;
            cam.Render();
            RenderTexture.active = big; bpx.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); bpx.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Library/MansLandCmd/{outPrefix}_side{i}.png", bpx.EncodeToPNG());
            // from the left, below: the support arm and its elbow
            camGo.transform.position = c - gt.right * 1.1f - gt.up * 0.45f; camGo.transform.LookAt(c - gt.up * 0.12f, gt.up);
            cam.Render();
            RenderTexture.active = big; bpx.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); bpx.Apply(); RenderTexture.active = null;
            File.WriteAllBytes($"Library/MansLandCmd/{outPrefix}_left{i}.png", bpx.EncodeToPNG());
        }
        Destroy(bpx);
        cam.targetTexture = null;
        Destroy(rt); Destroy(big);
    }
}
