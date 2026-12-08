using System.Collections;
using System.IO;
using UnityEngine;

// Test-only: lines soldiers up in poses (idle, walk, sprint, crouch, reload, shoot, dead...) with guns, then writes
// screenshots to Library/MansLandCmd so the armory can be checked without playing. Only exists in the scene the
// armory "Showcase" menu creates; never in the game scenes.
public class ArmoryShowcase : MonoBehaviour
{
    public enum Pose { Idle, Walk, Run, Sprint, Strafe, Back, Crouch, CrouchWalk, Reload, Shoot, Throw, Dead, AimUp, AimDown, FirstPerson, FirstPersonDown, FirstPersonWalk, FirstPersonAds }

    [System.Serializable]
    public class Entry { public int team, variant; public WeaponData weapon; public Pose pose; }

    public Entry[] entries;
    public float spacing = 30f;   // far apart along Z: neighbours never in frame
    public float waitSeconds = 2.2f;
    public string outPrefix = "showcase";
    public int cell = 512;

    readonly System.Collections.Generic.List<SoldierBody> _bodies = new System.Collections.Generic.List<SoldierBody>();
    readonly System.Collections.Generic.Dictionary<int, Transform> _eyes = new System.Collections.Generic.Dictionary<int, Transform>();
    readonly System.Collections.Generic.Dictionary<int, GunModel> _fpGuns = new System.Collections.Generic.Dictionary<int, GunModel>();

    static bool IsFp(Pose p) => p == Pose.FirstPerson || p == Pose.FirstPersonDown || p == Pose.FirstPersonWalk || p == Pose.FirstPersonAds;

    void Awake() { Application.runInBackground = true; } // keep ticking while the editor is unfocused (as Mirror does)

    IEnumerator Start()
    {
        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            var go = new GameObject("Soldier_" + i + "_" + e.pose);
            go.transform.position = new Vector3(0f, 0f, i * spacing);
            go.SetActive(false);
            var sb = go.AddComponent<SoldierBody>();
            sb.standalone = true; sb.team = e.team; sb.variant = e.variant; sb.weapon = e.weapon;
            switch (e.pose)
            {
                case Pose.Walk: sb.testVelocity = new Vector3(0, 0, 1.6f); break;
                case Pose.Run: sb.testVelocity = new Vector3(0, 0, 4.2f); break;
                case Pose.Sprint: sb.testVelocity = new Vector3(0, 0, 6.8f); break;
                case Pose.Strafe: sb.testVelocity = new Vector3(3.5f, 0, 0); break;
                case Pose.Back: sb.testVelocity = new Vector3(0, 0, -3f); break;
                case Pose.Crouch: sb.testCrouch = true; break;
                case Pose.CrouchWalk: sb.testCrouch = true; sb.testVelocity = new Vector3(0, 0, 2.2f); break;
                case Pose.Dead: sb.testDead = true; break;
                case Pose.AimUp: sb.testPitch = 35f; break;
                case Pose.AimDown: sb.testPitch = -30f; break;
                case Pose.FirstPersonWalk: sb.testVelocity = new Vector3(0, 0, 1.8f); break;
            }
            if (IsFp(e.pose) && e.weapon != null && e.weapon.Gun != null)
            {
                sb.firstPerson = true;
                var eye = new GameObject("Eye").transform;
                eye.SetParent(go.transform, false);
                eye.localPosition = new Vector3(0f, 1.6f, 0f);
                var g = Instantiate(e.weapon.Gun, eye);
                var gm = g.GetComponent<GunModel>();
                if (gm != null) { gm.Fit(Gunsmith.Parse("")); sb.fpGun = gm; _fpGuns[i] = gm; }
                sb.fpEye = eye;
                _eyes[i] = eye;
            }
            go.SetActive(true);
            _bodies.Add(sb);
        }
        float t0 = 0f;
        while (t0 < 0.6f) { PoseFirstPerson(); t0 += Time.deltaTime; yield return null; }
        for (int i = 0; i < entries.Length; i++)
        {
            var sb = _bodies[i];
            switch (entries[i].pose)
            {
                case Pose.Reload: sb.Reload(2.4f); break;
                case Pose.Throw: sb.Throw(); break;
            }
        }
        float t = 0f;
        while (t < waitSeconds)
        {
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].pose == Pose.Shoot && Time.frameCount % 6 == 0) _bodies[i].Shot();
            PoseFirstPerson();
            t += Time.deltaTime;
            yield return null;
        }
        yield return null; // (WaitForEndOfFrame never fires when the Game view is not repainting)
        foreach (var kv in _eyes)
        {
            var an = _bodies[kv.Key].Anim; if (an == null) continue;
            var nk = an.GetBoneTransform(HumanBodyBones.Neck); var hd = an.GetBoneTransform(HumanBodyBones.Head);
            var eyeT = kv.Value; _fpGuns.TryGetValue(kv.Key, out var fg);
            var rh = an.GetBoneTransform(HumanBodyBones.RightHand); var lh = an.GetBoneTransform(HumanBodyBones.LeftHand);
            var rs = an.GetBoneTransform(HumanBodyBones.RightUpperArm); var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            Debug.Log($"[Showcase] fp {kv.Key} eye-space: grip {(fg != null && fg.grip != null ? eyeT.InverseTransformPoint(fg.grip.position).ToString("F2") : "-")} rHand {eyeT.InverseTransformPoint(rh.position):F2} lHand {eyeT.InverseTransformPoint(lh.position):F2} rShoulder {eyeT.InverseTransformPoint(rs.position):F2} hips {eyeT.InverseTransformPoint(hips.position):F2}");
            Debug.Log($"[Showcase] fp {kv.Key} {an.name}: neck {(nk != null ? nk.name + " s" + nk.lossyScale.x.ToString("F4") : "none")} head {(hd != null ? hd.name + " s" + hd.lossyScale.x.ToString("F4") + " d" + (hd.position - kv.Value.position).ToString("F3") : "none")}");
        }
        Capture();
#if UNITY_EDITOR
        File.WriteAllText("Library/MansLandCmd/" + outPrefix + "_done.txt", System.DateTime.Now.ToString("HH:mm:ss"));
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    // first-person entries: the eye follows the body's animated head height, the gun sits where the ViewModel puts it
    void PoseFirstPerson()
    {
        foreach (var kv in _eyes)
        {
            var sb = _bodies[kv.Key]; var eye = kv.Value; var pose = entries[kv.Key].pose;
            float h = sb.EyeHeight > 0.3f ? sb.EyeHeight : 1.6f;
            eye.localPosition = new Vector3(0f, h, 0f);
            float pitch = pose == Pose.FirstPersonDown ? 84f : pose == Pose.FirstPersonWalk ? 70f : 8f;
            eye.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            sb.testPitch = -pitch;
            if (!_fpGuns.TryGetValue(kv.Key, out var gun) || gun == null) continue;
            bool pistol = entries[kv.Key].weapon != null && entries[kv.Key].weapon.IsPistol;
            ViewModel.BasePose(gun, pistol, pose == Pose.FirstPersonAds ? 1f : 0f, out Vector3 pos, out Quaternion rot, out _, out _);
            gun.transform.localPosition = pos; gun.transform.localRotation = rot;
        }
    }

    void Capture()
    {
        var camGo = new GameObject("ShowcaseCam");
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 30f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 100f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.36f, 0.4f, 0.45f);
        var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        int n = entries.Length, cols = Mathf.Min(n, 6), rows = (n + cols - 1) / cols;
        // two views per soldier: 3/4 front-right and side (left)
        for (int view = 0; view < 2; view++)
        {
            var sheet = new Texture2D(cell * cols, cell * rows, TextureFormat.RGB24, false);
            var px = new Texture2D(cell, cell, TextureFormat.RGB24, false);
            for (int i = 0; i < n; i++)
            {
                Vector3 c = _bodies[i].transform.position + Vector3.up * (entries[i].pose == Pose.Dead ? 0.4f : 1.0f);
                Vector3 dir = view == 0 ? new Vector3(0.7f, 0.25f, 1f).normalized : new Vector3(-1f, 0.12f, 0.05f).normalized;
                camGo.transform.position = c + dir * 4.6f;
                camGo.transform.LookAt(c);
                cam.fieldOfView = 30f; cam.nearClipPlane = 0.05f;
                if (view == 0 && _eyes.TryGetValue(i, out var eye))
                {
                    camGo.transform.SetPositionAndRotation(eye.position, eye.rotation);
                    cam.fieldOfView = 60f; cam.nearClipPlane = 0.03f;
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
        cam.targetTexture = null;
        Destroy(rt);
    }
}
