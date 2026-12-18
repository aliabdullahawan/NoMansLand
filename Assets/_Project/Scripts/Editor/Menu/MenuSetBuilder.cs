using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Tools > NoMansLand > UI > Build Menu Set
// Puts a real corner of the island behind the main menu: the Old Town main street (houses, lamps, the church at the end)
// is copied from "Man's Land" into MainMenu.unity with the terrain, the coast and the water, as plain scenery: every
// game script, collider, sound and lamp light is taken off the copies. The sun and the post effects are the island's
// own (Overcast), the camera views and the spot where your soldier stands are made, and the MenuSet component ties it
// together (MenuStage). Run it again after the island changes; the old set is replaced.
public static class MenuSetBuilder
{
    const string MenuPath = "Assets/_Project/Scenes/MainMenu.unity";
    const string MapPath = "Assets/_Project/Scenes/Man's Land.unity";
    const string Sky = "Overcast";
    const float Keep = 320f, KeepBehind = 45f;

    // the main street from its west end, looking east (MansLandPreview "21_main_street")
    static readonly Vector3 CamXZ = new Vector3(-178f, 0f, -12.5f);
    static readonly Vector3 LookXZ = new Vector3(-120f, 0f, -13.5f);

    static readonly string[] Groups = { "Terrain", "Sector_2_OldTown", "Sector_1_Forest", "Sector_4_Trenches", "Sector_3_Port", "Sector_5_SnowPass", "Coast", "Outskirts", "ZipLines" };
    static readonly string[] WaterKeep = { "sea", "sea_skirt", "water_Lake", "water_MillPond", "water_MillStream", "water_Oasis", "water_PortCanal" };

    [MenuItem("Tools/NoMansLand/UI/Build Menu Set")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[MenuSet] stop play mode first"); return; }
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) { Debug.LogWarning("[MenuSet] an open scene has unsaved changes: save it first"); return; }

        var menu = EditorSceneManager.OpenScene(MenuPath, OpenSceneMode.Single);
        var map = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(menu);
        try { Make(menu, map); }
        finally
        {
            EditorSceneManager.CloseScene(map, true);
        }
        EditorSceneManager.MarkSceneDirty(menu);
        EditorSceneManager.SaveScene(menu);
        Debug.Log("[MenuSet] built and saved " + MenuPath);
    }

    static GameObject FindRoot(Scene s, string name)
    {
        foreach (var r in s.GetRootGameObjects()) if (r.name == name) return r;
        return null;
    }

    static void Make(Scene menu, Scene map)
    {
        foreach (var r in menu.GetRootGameObjects()) if (r.name == "MenuSet") Object.DestroyImmediate(r);
        var mapRoot = FindRoot(map, "MansLand");
        if (mapRoot == null) { Debug.LogError("[MenuSet] MansLand root not found"); return; }
        var src = mapRoot.transform;
        var terrain = mapRoot.GetComponentInChildren<Terrain>(true);
        float H(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;

        Vector3 cam = CamXZ; cam.y = H(cam) + 1.55f;
        Vector3 look = LookXZ; look.y = H(look) + 1.7f;
        var camRot = Quaternion.LookRotation(look - cam);

        var set = new GameObject("MenuSet");
        var live = new GameObject("Live");
        live.transform.SetParent(set.transform, false);

        // ---- scenery
        int kept = 0;
        foreach (string g in Groups)
        {
            var t = src.Find(g);
            if (t == null) { Debug.LogWarning("[MenuSet] no group " + g); continue; }
            var copy = Object.Instantiate(t.gameObject, live.transform, true);
            copy.name = g;
            kept += Prune(copy, cam, camRot);
        }
        var water = src.Find("Water");
        if (water != null)
            foreach (string w in WaterKeep)
            {
                var t = water.Find(w);
                if (t == null) continue;
                var copy = Object.Instantiate(t.gameObject, live.transform, true);
                copy.name = w;
                kept += Prune(copy, cam, camRot);
            }
        // the foliage shaders read their wind and colours from this controller: it stays as it is
        var env = src.Find("Environment");
        if (env != null)
            foreach (Transform c in env)
                if (c.name.StartsWith("TobyFoliage")) Object.Instantiate(c.gameObject, live.transform, true).name = c.name;

        // ---- light: the island's sun and post effects for the chosen sky
        var tod = mapRoot.GetComponentInChildren<TimeOfDayApplier>(true);
        int sky = TimeOfDayApplier.FromName(Sky);
        Light sun = null; Material skyMat = null; VolumeProfile profile = null;
        if (tod != null)
        {
            var so = new SerializedObject(tod);
            var sunP = so.FindProperty("_sun");
            if (sunP != null && sunP.objectReferenceValue is Light l)
            {
                var sc = Object.Instantiate(l.gameObject, set.transform, true);
                sc.name = "Sun";
                Strip(sc);
                sun = sc.GetComponent<Light>();
            }
            var skies = so.FindProperty("_skies");
            if (skies != null && sky < skies.arraySize) skyMat = skies.GetArrayElementAtIndex(sky).objectReferenceValue as Material;
            var vols = so.FindProperty("_volumes");
            if (vols != null && sky < vols.arraySize && vols.GetArrayElementAtIndex(sky).objectReferenceValue is Volume v) profile = v.sharedProfile;
        }
        foreach (var r in menu.GetRootGameObjects())
        {
            if (r == set) continue;
            if (r.GetComponent<Light>() != null && r.GetComponent<Light>().type == LightType.Directional && sun != null) Object.DestroyImmediate(r);
        }
        Volume global = null;
        foreach (var r in menu.GetRootGameObjects()) if (r.TryGetComponent(out Volume v) && v.isGlobal) global = v;
        if (global != null && profile != null) global.sharedProfile = profile;

        // ---- camera and the views
        Camera mainCam = null;
        foreach (var r in menu.GetRootGameObjects()) if (r.TryGetComponent(out Camera c)) mainCam = c;
        if (mainCam != null)
        {
            mainCam.transform.SetPositionAndRotation(cam, camRot);
            mainCam.fieldOfView = 44f;
            mainCam.nearClipPlane = 0.1f; mainCam.farClipPlane = 700f;
            var data = mainCam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (data == null) data = mainCam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
        }
        var views = new Transform[3];
        views[0] = Point(set.transform, "View_Main", cam, camRot);
        // the armory looks closer at the soldier, the waiting room turns towards the square
        var fwd = camRot * Vector3.forward; var right = camRot * Vector3.right;
        views[1] = Point(set.transform, "View_Armory", cam + fwd * 1.6f - right * 0.9f, Quaternion.LookRotation(fwd - right * 0.25f));
        var lobbyPos = cam + fwd * 6f + right * 2.5f; lobbyPos.y = H(lobbyPos) + 1.6f;
        views[2] = Point(set.transform, "View_Lobby", lobbyPos, Quaternion.LookRotation(Quaternion.Euler(0f, 24f, 0f) * fwd));

        // the soldier: left third of the picture, four metres out, turned a little towards the middle (negative = to the right)
        var spotPos = cam + fwd * 4.3f - right * 1.75f; spotPos.y = H(spotPos);
        var toCam = cam - spotPos; toCam.y = 0f;
        var spot = Point(set.transform, "SoldierSpot", spotPos, Quaternion.LookRotation(Quaternion.Euler(0f, -28f, 0f) * toCam.normalized));

        var ms = set.AddComponent<MenuSet>();
        ms.cam = mainCam; ms.views = views; ms.soldierSpot = spot; ms.live = live;
        ms.sun = sun; ms.sky = sky; ms.skyMaterial = skyMat;
        ms.still = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Resources/MenuArt/MenuStill.jpg");
        Debug.Log("[MenuSet] kept " + kept + " renderers, sun " + (sun != null) + ", sky " + (skyMat != null ? skyMat.name : "-") + ", profile " + (profile != null ? profile.name : "-"));
    }

    static Transform Point(Transform parent, string name, Vector3 p, Quaternion r)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(p, r);
        return t;
    }

    // keep what can be seen from the views; take every game part off
    static int Prune(GameObject root, Vector3 cam, Quaternion camRot)
    {
        var fwd = camRot * Vector3.forward;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is TrailRenderer || r is LineRenderer) { Object.DestroyImmediate(r); continue; }
            var b = r.bounds;
            var d = b.center - cam; d.y = 0f;
            float dist = Mathf.Max(0f, d.magnitude - b.extents.magnitude);
            bool ahead = Vector3.Dot(d.normalized, new Vector3(fwd.x, 0f, fwd.z).normalized) > -0.2f;
            if (dist > (ahead ? Keep : KeepBehind))
            {
                var mf = r.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r);
                if (mf != null) Object.DestroyImmediate(mf);
            }
        }
        Strip(root);
        // empty leftovers out, deepest first
        var all = new List<Transform>(root.GetComponentsInChildren<Transform>(true));
        all.Sort((a, b) => Depth(b).CompareTo(Depth(a)));
        foreach (var t in all)
        {
            if (t == null || t == root.transform) continue;
            if (t.childCount == 0 && t.GetComponents<Component>().Length == 1) Object.DestroyImmediate(t.gameObject);
        }
        foreach (var l in root.GetComponentsInChildren<Light>(true)) l.enabled = false;      // lamp lights: day sky, and cheaper
        return root.GetComponentsInChildren<Renderer>(true).Length;
    }

    static int Depth(Transform t) { int d = 0; while (t.parent != null) { d++; t = t.parent; } return d; }

    // scripts, colliders, bodies, sounds, navigation and network parts off (render and light parts stay)
    static void Strip(GameObject root)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            bool left = false;
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform) continue;
                if (!Remove(c)) continue;
                try { Object.DestroyImmediate(c); }
                catch { left = true; }
                if (c != null) left = true;
            }
            if (!left) break;
        }
    }

    static bool Remove(Component c)
    {
        if (c is Collider || c is Rigidbody || c is Joint || c is AudioSource || c is AudioReverbZone || c is AudioLowPassFilter) return true;
        if (c is TerrainCollider) return true;
        var ns = c.GetType().Namespace ?? "";
        if (ns.StartsWith("UnityEngine.AI")) return true;
        if (c is MonoBehaviour)
        {
            if (ns.StartsWith("UnityEngine")) return false;          // URP light / camera data, volumes
            return true;                                              // game scripts, network, sound emitters
        }
        return false;
    }
}
