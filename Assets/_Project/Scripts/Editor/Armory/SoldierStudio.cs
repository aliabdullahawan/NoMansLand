using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// A photo studio for the soldier prefabs (edit mode): every soldier from the front, from behind and his head from close
// up, in neutral light, high above the map. Library/MansLandCmd/studio_<soldier>.jpg
public static class SoldierStudio
{
    const string Dir = "Library/MansLandCmd/";

    [MenuItem("Tools/NoMansLand/Armory/Soldier Studio")]
    public static void Run()
    {
        var cat = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:WeaponCatalog").First()));
        var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional && l.enabled);
        bool fog = RenderSettings.fog; var mode = RenderSettings.ambientMode; var amb = RenderSettings.ambientLight;
        var aS = RenderSettings.ambientSkyColor; var aE = RenderSettings.ambientEquatorColor; var aG = RenderSettings.ambientGroundColor; var probe = RenderSettings.ambientProbe;
        Quaternion rot = Quaternion.identity; Color col = Color.white; float inten = 1f, shadow = 1f;
        if (sun != null) { rot = sun.transform.rotation; col = sun.color; inten = sun.intensity; shadow = sun.shadowStrength; }
        GameObject camGo = null;
        try
        {
            RenderSettings.fog = false;
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(Color.white * 0.75f);
            RenderSettings.ambientProbe = sh;
            if (sun != null) { sun.color = Color.white; sun.intensity = 1.6f; sun.shadowStrength = 0.4f; }
            camGo = new GameObject("StudioCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.45f, 0.48f); cam.nearClipPlane = 0.05f; cam.farClipPlane = 40f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            // the first picture of a new camera is not lit properly yet: throw one away
            cam.transform.position = new Vector3(0f, 2000f, -4f); Put(new Texture2D(64, 64), cam, 0, 0, 64, 64);
            foreach (var p in cat.team0Soldiers.Concat(cat.team1Soldiers)) if (p != null) Shoot(p, cam, sun);
        }
        finally
        {
            if (camGo != null) Object.DestroyImmediate(camGo);
            RenderSettings.fog = fog; RenderSettings.ambientMode = mode; RenderSettings.ambientLight = amb;
            RenderSettings.ambientSkyColor = aS; RenderSettings.ambientEquatorColor = aE; RenderSettings.ambientGroundColor = aG; RenderSettings.ambientProbe = probe;
            if (sun != null) { sun.transform.rotation = rot; sun.color = col; sun.intensity = inten; sun.shadowStrength = shadow; }
        }
    }

    // Bones, bind poses and weights of the two soldiers that come out of Blender, to compare before / after a new export.
    [MenuItem("Tools/NoMansLand/Armory/Dump Soldier Rigs")]
    public static void DumpRigs()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var n in new[] { "Tactical", "Vanguard" })
        {
            var a = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Soldiers/Soldier_" + n + ".fbx");
            var sb = new System.Text.StringBuilder();
            foreach (var t in a.GetComponentsInChildren<Transform>(true))
                sb.AppendLine(string.Format(inv, "T {0} < {1} p {2:F4} {3:F4} {4:F4} r {5:F4} {6:F4} {7:F4} {8:F4} s {9:F4} {10:F4} {11:F4}", t.name, t.parent != null ? t.parent.name : "-", t.localPosition.x, t.localPosition.y, t.localPosition.z,
                    t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w, t.localScale.x, t.localScale.y, t.localScale.z));
            foreach (var r in a.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = r.sharedMesh;
                sb.AppendLine(string.Format(inv, "M {0} verts {1} tris {2} subs {3} bounds {4} size {5} bones {6} root {7} mats {8}", m.name, m.vertexCount, m.triangles.Length / 3, m.subMeshCount, m.bounds.center.ToString("F4"), m.bounds.size.ToString("F4"),
                    string.Join(",", r.bones.Select(b => b != null ? b.name : "null")), r.rootBone != null ? r.rootBone.name : "-", string.Join(",", r.sharedMaterials.Select(x => x != null ? x.name : "null"))));
                for (int i = 0; i < m.bindposes.Length; i++) sb.AppendLine("B " + (r.bones[i] != null ? r.bones[i].name : "null") + " " + m.bindposes[i].ToString("F4").Replace("\n", " ").Replace("\t", " "));
            }
            var av = AssetDatabase.LoadAllAssetsAtPath("Assets/_Project/Art/Soldiers/Soldier_" + n + ".fbx").OfType<Avatar>().FirstOrDefault();
            sb.AppendLine("AVATAR " + (av != null ? av.isValid + " human " + av.isHuman : "none"));
            string f = Dir + "rig_" + n + (File.Exists(Dir + "rig_" + n + "_before.txt") ? "_now.txt" : "_before.txt");
            File.WriteAllText(f, sb.ToString());
        }
    }

    static void Shoot(GameObject prefab, Camera cam, Light sun)
    {
        var go = Object.Instantiate(prefab); go.hideFlags = HideFlags.HideAndDontSave;
        go.transform.position = new Vector3(0f, 2000f, 0f); go.transform.rotation = Quaternion.identity;
        var an = go.GetComponent<Animator>();
        if (an != null) { an.Rebind(); an.Update(0.05f); an.Update(0.3f); }
        go.transform.position = new Vector3(0f, 2000f, 0f);
        const int W = 620, H = 1000, C = 900;
        var sheet = new Texture2D(W * 3 + C, H, TextureFormat.RGB24, false);
        Vector3 c = go.transform.position + Vector3.up * 0.98f;
        for (int i = 0; i < 3; i++)      // front, side, back
        {
            Vector3 d = Quaternion.Euler(0f, new[] { 20f, 100f, 200f }[i], 0f) * go.transform.forward;
            if (sun != null) sun.transform.rotation = Quaternion.LookRotation(-(d + Vector3.up * 0.8f + Vector3.Cross(Vector3.up, d) * 0.5f));
            cam.fieldOfView = 30f; cam.transform.position = c + d * 4.2f + Vector3.up * 0.1f; cam.transform.LookAt(c);
            Put(sheet, cam, i * W, 0, W, H);
        }
        var head = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
        Vector3 hp = (head != null ? head.position : c + Vector3.up * 0.65f) + Vector3.up * 0.05f;
        Vector3 f = Quaternion.Euler(0f, 18f, 0f) * go.transform.forward;
        if (sun != null) sun.transform.rotation = Quaternion.LookRotation(-(f + Vector3.up * 0.7f + Vector3.Cross(Vector3.up, f) * 0.5f));
        cam.fieldOfView = 30f; cam.transform.position = hp + f * 1.25f; cam.transform.LookAt(hp - Vector3.up * 0.04f);
        Put(sheet, cam, W * 3, 50, C, C);
        sheet.Apply();
        File.WriteAllBytes(Dir + "studio_" + prefab.name + ".jpg", sheet.EncodeToJPG(90));
        Object.DestroyImmediate(sheet); Object.DestroyImmediate(go);
    }

    static void Put(Texture2D sheet, Camera cam, int x, int y, int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt; cam.aspect = w / (float)h; cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        sheet.ReadPixels(new Rect(0, 0, w, h), x, y);
        RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
    }
}
