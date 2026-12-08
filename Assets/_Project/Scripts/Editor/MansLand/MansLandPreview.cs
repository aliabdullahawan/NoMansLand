using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Tools > NoMansLand > Mans Land > Capture Previews
// Renders a set of shots (overview, each sector from the air and at eye height) to Logs/MansLandPreview/.
public static class MansLandPreview
{
    struct Shot { public string name; public Vector3 pos; public Vector3 look; public float fov; }

    static Shot S(string n, Vector3 p, Vector3 l, float fov = 60f) => new Shot { name = n, pos = p, look = l, fov = fov };

    [MenuItem("Tools/NoMansLand/Mans Land/Capture Previews")]
    public static void Capture()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MansLandPreview"));
        Directory.CreateDirectory(dir);
        var shots = new[]
        {
            S("00_overview", new Vector3(-280f, 200f, -300f), new Vector3(0f, 0f, 0f), 50f),
            S("01_top", new Vector3(0f, 560f, 0.1f), new Vector3(0f, 0f, 0f), 46f),
            S("02_overview_north", new Vector3(60f, 150f, -260f), new Vector3(-20f, 30f, 120f), 55f),
            S("10_forest_air", new Vector3(-200f, 45f, 20f), new Vector3(-90f, 0f, 100f)),
            S("11_forest_eye", new Vector3(-120f, 0f, 60f), new Vector3(-150f, 0f, 75f)),
            S("12_lake", new Vector3(-95f, 3f, 58f), new Vector3(-95f, 0f, 100f)),
            S("13_viking_camp", new Vector3(-62f, 6f, 94f), new Vector3(-44f, 1f, 112f)),
            S("20_oldtown_air", new Vector3(-200f, 40f, -70f), new Vector3(-100f, 0f, 0f)),
            S("21_main_street", new Vector3(-180f, 0f, -12f), new Vector3(-120f, 0f, -12f)),
            S("22_square", new Vector3(-115f, 0f, -18f), new Vector3(-95f, 1f, -2f)),
            S("23_church_farm", new Vector3(-120f, 0f, -30f), new Vector3(-150f, 3f, -48f)),
            S("30_port_air", new Vector3(30f, 55f, -80f), new Vector3(110f, 0f, 20f)),
            S("31_port_eye", new Vector3(30f, 0f, 10f), new Vector3(130f, 0f, 10f)),
            S("32_quay", new Vector3(158f, 0f, -26f), new Vector3(172f, 8f, 30f)),
            S("40_trenches_air", new Vector3(-170f, 45f, -60f), new Vector3(-20f, 0f, -130f)),
            S("41_in_trench", new Vector3(-40f, 0f, -90f), new Vector3(0f, 0f, -90f)),
            S("42_no_mans_land", new Vector3(0f, 0f, -84f), new Vector3(0f, 0f, -160f)),
            S("43_hq", new Vector3(5f, 0f, -152f), new Vector3(0f, 0f, -180f)),
            S("50_desert_air", new Vector3(90f, 35f, -190f), new Vector3(150f, 0f, -125f)),
            S("51_oasis", new Vector3(128f, 0f, -140f), new Vector3(152f, 1f, -126f)),
            S("60_snowpass_air", new Vector3(40f, 50f, 60f), new Vector3(100f, 15f, 125f)),
            S("61_outpost_gate", new Vector3(96f, 0f, 84f), new Vector3(96f, 4f, 110f)),
            S("63_snow_pines", new Vector3(30f, 22f, 70f), new Vector3(75f, 12f, 120f)),
            S("62_mountains", new Vector3(-40f, 0f, 120f), new Vector3(-20f, 40f, 220f)),
        };

        var go = new GameObject("PreviewCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.farClipPlane = 1200f;
        cam.nearClipPlane = 0.1f;
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var terrain = Terrain.activeTerrain;

        bool fog = RenderSettings.fog;
        DynamicGI.UpdateEnvironment();
        foreach (var p in Object.FindObjectsByType<ReflectionProbe>())
            if (p.mode == UnityEngine.Rendering.ReflectionProbeMode.Realtime) p.RenderProbe();
        foreach (var s in shots)
        {
            RenderSettings.fog = fog && s.pos.y < 100f; // far overview shots would only show fog
            Vector3 p = s.pos, l = s.look;
            if (terrain != null)
            {
                float gy = terrain.SampleHeight(p) + terrain.transform.position.y;
                if (s.pos.y < 5f) p.y = gy + 1.65f + s.pos.y;
                else p.y = Mathf.Max(p.y, gy + 5f);
                if (l.y < 5f) l.y += terrain.SampleHeight(l) + terrain.transform.position.y + 1.4f;
            }
            go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(l - p));
            cam.fieldOfView = s.fov;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, s.name + ".png"), tex.EncodeToPNG());
        }
        RenderSettings.fog = fog;

        // dawn + night versions of a few shots (TimeOfDayApplier normally runs in play mode)
        var tod = Object.FindAnyObjectByType<TimeOfDayApplier>();
        var apply = typeof(TimeOfDayApplier).GetMethod("Apply", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (tod != null && apply != null)
        {
            var skyBefore = RenderSettings.skybox;
            var sunT = RenderSettings.sun != null ? RenderSettings.sun.transform.rotation : Quaternion.identity;
            var lights = Object.FindObjectsByType<MapLight>();
            var todShots = new[] { shots[6], shots[8], shots[9], shots[13], shots[15], shots[19], shots[21] };
            var todSet = new[] { 0, 6, 7 };   // dawn, dusk, night
            foreach (int t in todSet)
            {
                apply.Invoke(tod, new object[] { t });
                float dark = TimeOfDayApplier.Presets[t].darkness;
                foreach (var ml in lights)
                {
                    var l = ml.GetComponent<Light>();
                    float f = MapLight.Factor(ml.kind, dark);
                    l.enabled = f > 0.01f;
                    l.intensity = ml.baseIntensity * f;
                    if (ml.glow != null) ml.glow.enabled = l.enabled;
                }
                foreach (var p in Object.FindObjectsByType<ReflectionProbe>()) p.RenderProbe();
                foreach (var s in todShots)
                {
                    Vector3 p = s.pos, l = s.look;
                    if (terrain != null)
                    {
                        float gy = terrain.SampleHeight(p) + terrain.transform.position.y;
                        if (s.pos.y < 5f) p.y = gy + 1.65f + s.pos.y; else p.y = Mathf.Max(p.y, gy + 5f);
                        if (l.y < 5f) l.y += terrain.SampleHeight(l) + terrain.transform.position.y + 1.4f;
                    }
                    go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(l - p));
                    // like MapLight at runtime: the nearest lights cast soft shadows
                    var near = new System.Collections.Generic.List<MapLight>(lights);
                    near.Sort((a, b) => (a.transform.position - p).sqrMagnitude.CompareTo((b.transform.position - p).sqrMagnitude));
                    for (int i = 0; i < near.Count; i++)
                        near[i].GetComponent<Light>().shadows = i < MapLight.ShadowBudget && (near[i].transform.position - p).magnitude < MapLight.ShadowMaxDistance ? LightShadows.Soft : LightShadows.None;
                    cam.fieldOfView = s.fov;
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, TimeOfDayApplier.Presets[t].name.ToLower() + "_" + s.name + ".png"), tex.EncodeToPNG());
                }
            }
            apply.Invoke(tod, new object[] { TimeOfDayApplier.DefaultIndex });
            foreach (var ml in lights) { var l = ml.GetComponent<Light>(); l.intensity = ml.baseIntensity; l.enabled = true; l.shadows = LightShadows.None; if (ml.glow != null) ml.glow.enabled = true; }
            RenderSettings.skybox = skyBefore;
            if (RenderSettings.sun != null) RenderSettings.sun.transform.rotation = sunT;
            foreach (var v in Object.FindObjectsByType<UnityEngine.Rendering.Volume>())
                v.weight = v.name.EndsWith(TimeOfDayApplier.Names[TimeOfDayApplier.DefaultIndex]) ? 1f : 0f;
            foreach (var p in Object.FindObjectsByType<ReflectionProbe>()) p.RenderProbe();
        }
        cam.targetTexture = null;
        Object.DestroyImmediate(go);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("[MansLand] Previews saved to " + dir);
    }
}
