using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Armory builder, part 3: the WeaponCatalog (Resources), effects / grenade / casings / sounds, the network
// prefabs (soldier body, first-person view model, grenades) and preview captures.
[InitializeOnLoad]
public static class ArmoryBuild
{
    public const string CatPath = "Assets/_Project/Resources/WeaponCatalog.asset";
    public const string FxDir = "Assets/_Project/Prefabs/FX";
    const string Store = ArmoryGuns.Store;
    const string Cmd = "Library/MansLandCmd";

    static ArmoryBuild()
    {
        // An unfocused editor does not tick play mode; keep the showcase capture running while it is open.
        EditorApplication.update += () =>
        {
            if (EditorApplication.isPlaying && !EditorApplication.isPaused && EditorPrefs.HasKey("ArmoryShowcaseReturn"))
                EditorApplication.QueuePlayerLoopUpdate();
        };
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            string back = EditorPrefs.GetString("ArmoryShowcaseReturn", "");
            if (string.IsNullOrEmpty(back)) return;
            EditorPrefs.DeleteKey("ArmoryShowcaseReturn");
            EditorApplication.delayCall += () => { if (File.Exists(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single); };
        };
    }

    public static WeaponCatalog Catalog()
    {
        if (!AssetDatabase.IsValidFolder("Assets/_Project/Resources")) AssetDatabase.CreateFolder("Assets/_Project", "Resources");
        var cat = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatPath);
        if (cat == null) { cat = ScriptableObject.CreateInstance<WeaponCatalog>(); AssetDatabase.CreateAsset(cat, CatPath); }
        return cat;
    }

    [MenuItem("Tools/NoMansLand/Armory/Build All")]
    public static void BuildAll()
    {
        var t0 = System.DateTime.Now;
        var cat = Catalog();
        Step("guns", () => ArmoryGuns.Build(cat));
        AnimatorController ctrl = null;
        Step("animator", () => ctrl = ArmorySoldiers.BuildAnimator(cat));
        Step("soldiers", () => { if (ctrl != null) ArmorySoldiers.BuildSoldiers(cat, ctrl); });
        Step("fp arms", () => ArmoryArms.Build(cat));
        Step("fx", () => BuildFX(cat));
        Step("prefabs", PatchPrefabs);
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] BUILD ALL finished in {(System.DateTime.Now - t0).TotalSeconds:F0}s");
    }

    static void Step(string name, System.Action a)
    {
        try { a(); }
        catch (System.Exception e) { Debug.LogError($"[Armory] step '{name}' failed: {e}"); }
    }

    [MenuItem("Tools/NoMansLand/Armory/Step 1 - Guns + Attachments")] public static void M1() { ArmoryGuns.Build(Catalog()); }
    [MenuItem("Tools/NoMansLand/Armory/Step 2 - Animator")] public static void M2() { ArmorySoldiers.BuildAnimator(Catalog()); }
    [MenuItem("Tools/NoMansLand/Armory/Step 3 - Soldiers")]
    public static void M3()
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ArmorySoldiers.ControllerPath);
        if (ctrl == null) ctrl = ArmorySoldiers.BuildAnimator(Catalog());
        ArmorySoldiers.BuildSoldiers(Catalog(), ctrl);
    }
    [MenuItem("Tools/NoMansLand/Armory/Step 4 - FX + Sounds")] public static void M4() { BuildFX(Catalog()); }
    [MenuItem("Tools/NoMansLand/Armory/Step 5 - Network Prefabs")] public static void M5() { PatchPrefabs(); }

    // ------------------------------------------------------------------ FX / grenade / casings
    static GameObject FindPrefab(string folder, string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Prefab", new[] { folder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }
        Debug.LogWarning("[Armory] prefab not found: " + name);
        return null;
    }

    static void Strip(GameObject go, bool keepParticles)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
                if (keepParticles && (c is ParticleSystem || c is ParticleSystemRenderer)) continue;
                Object.DestroyImmediate(c);
            }
        }
    }

    // A clean model wrapper: no scripts / physics / lights / trails / LODs, centred, scaled to size (0 = keep).
    public static GameObject Wrap(GameObject src, string name, float size, bool keepLargestOnly = false)
    {
        if (src == null) return null;
        Directory.CreateDirectory(FxDir);
        var inst = Object.Instantiate(src);
        inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
        foreach (var t in inst.GetComponentsInChildren<Transform>(true).ToArray())
            if (t != null && t != inst.transform && (t.name.Contains("_LOD1") || t.name.Contains("_LOD2") || t.name.Contains("_LOD3") || t.GetComponent<Light>() != null))
                Object.DestroyImmediate(t.gameObject);
        Strip(inst, false);
        if (keepLargestOnly)
        {
            var rs = inst.GetComponentsInChildren<Renderer>(true);
            var big = rs.OrderByDescending(r => r.bounds.size.x * r.bounds.size.y * r.bounds.size.z).FirstOrDefault();
            foreach (var r in rs) if (r != big) { var mf = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); if (mf != null) Object.DestroyImmediate(mf); }
        }
        var b = ArmorySoldiers.WorldBounds(inst);
        if (size > 0f)
        {
            float k = size / Mathf.Max(1e-4f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            inst.transform.localScale *= k;
            b = ArmorySoldiers.WorldBounds(inst);
        }
        var root = new GameObject(name);
        inst.name = "Model";
        inst.transform.SetParent(root.transform, true);
        inst.transform.position -= b.center;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var pf = PrefabUtility.SaveAsPrefabAsset(root, FxDir + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
        return pf;
    }

    static AudioClip A(string rel) => AssetDatabase.LoadAssetAtPath<AudioClip>(Store + "/" + rel);

    public static void BuildFX(WeaponCatalog cat)
    {
        ArmoryMat.ConvertStandard(new[] { Store + "/Grenades testing" });
        cat.grenadeModel = Wrap(AssetDatabase.LoadAssetAtPath<GameObject>(Store + "/Grenades testing/Prefabs/Hi-Ex Grenade Thrown.prefab"), "FX_Grenade", 0.115f);
        cat.launcherRound = Wrap(ArmoryGuns.FindPack("Grenade_E"), "FX_LauncherRound", 0f);
        cat.casingRifle = Wrap(ArmoryGuns.FindPack("Bullet_A"), "FX_CasingRifle", 0f, true);
        cat.casingPistol = Wrap(ArmoryGuns.FindPack("Bullet_Pistol_A"), "FX_CasingPistol", 0f, true);
        cat.casingShell = Wrap(ArmoryGuns.FindPack("Bullet_ShotGun_A"), "FX_CasingShell", 0f, true);

        string wfx = Store + "/JMO Assets/WarFX/_Effects";
        cat.muzzleFlashes = new[] { "WFX_MF FPS RIFLE1", "WFX_MF FPS RIFLE2", "WFX_MF FPS RIFLE3" }.Select(n => FindPrefab(wfx, n)).Where(p => p != null).ToArray();
        cat.muzzleFlashes3P = new[] { "WFX_MF 4P RIFLE1", "WFX_MF 4P RIFLE2", "WFX_MF 4P RIFLE3" }.Select(n => FindPrefab(wfx, n)).Where(p => p != null).ToArray();
        cat.impactConcrete = FindPrefab(wfx, "WFX_BImpact Concrete + Hole Unlit");
        cat.impactWood = FindPrefab(wfx, "WFX_BImpact Wood + Hole Unlit");
        cat.impactMetal = FindPrefab(wfx, "WFX_BImpact Metal + Hole Unlit");
        cat.impactDirt = FindPrefab(wfx, "WFX_BImpact Dirt + Hole");
        cat.impactSand = FindPrefab(wfx, "WFX_BImpact Sand + Hole");
        cat.impactSoft = FindPrefab(wfx, "WFX_BImpact SoftBody + Hole");
        cat.explosion = FindPrefab(wfx, "WFX_Explosion");
        cat.explosionGround = FindPrefab(wfx, "WFX_ExplosiveSmokeGround");
        cat.launcherExplosion = FindPrefab(wfx, "WFX_Explosion Small");
        string blood = Store + "/Vefects/Free Blood VFX/VFX/Particles/Once";
        cat.bloodHit = FindPrefab(blood, "VFX_Splat_Directional_01_Floor_Once");
        cat.bloodSplat = FindPrefab(blood, "VFX_Splat_01_Floor_Rot_Once");

        cat.explosionClips = new[] { A("Grenades testing/Audio/Explosion1.wav"), A("Grenades testing/Audio/Explosion2.wav"), A("Grenades testing/Audio/Explosion3.wav"), A("FreeWeaponSFX_v1.1/GrenadeLauncher/sfx_wpn_gl_explosion.wav") }
            .Concat(ArmoryGuns.NewExplosions.Select(ArmoryGuns.O)).Where(c => c != null).ToArray();
        cat.grenadeThrow = A("Grenades testing/Audio/Throw.wav");
        cat.grenadeBounce = A("Grenades testing/Audio/Impact.wav");
        cat.grenadePin = A("Grenades testing/Audio/Pickup.wav");
        string ks = "Weapons of Choice FREE - Komposite Sound/BULLETS/";
        cat.casingDrop = new[] { A(ks + "Shell/Shell_Short_01_SFX.wav"), A(ks + "Shell/Shell_Short_02_SFX.wav") }.Where(c => c != null).ToArray();
        cat.ricochet = new[] { A(ks + "Ricochets/Ricochet_01_SFX.wav"), A(ks + "Ricochets/Ricochet_02_SFX.wav") }.Where(c => c != null).ToArray();
        // 3D gun sounds: decompress on load is wasteful for long tails; keep short shots in memory
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log("[Armory] FX: flashes " + cat.muzzleFlashes.Length + "/" + cat.muzzleFlashes3P.Length + ", grenade " + (cat.grenadeModel != null) + ", blood " + (cat.bloodHit != null));
    }

    // ------------------------------------------------------------------ network prefabs
    public static void PatchPrefabs()
    {
        Patch("Assets/_Project/Prefabs/PF_Player.prefab", typeof(SoldierBody), typeof(ViewModel), typeof(GrenadeThrower));
        Patch("Assets/_Project/Prefabs/PF_Bot.prefab", typeof(SoldierBody), typeof(GrenadeThrower));
        Patch("Assets/_Project/Prefabs/PF_Dummy.prefab", typeof(SoldierBody));
    }

    static readonly string[] Removed = { "CoverSystem" };

    static void Patch(string path, params System.Type[] types)
    {
        if (!File.Exists(path)) { Debug.LogWarning("[Armory] missing " + path); return; }
        var root = PrefabUtility.LoadPrefabContents(path);
        var added = new List<string>();
        foreach (var t in types)
            if (root.GetComponent(t) == null) { root.AddComponent(t); added.Add(t.Name); }
        // components that were removed from the game (by class name, so the script can be deleted afterwards)
        foreach (var c in root.GetComponents<Component>())
            if (c != null && System.Array.IndexOf(Removed, c.GetType().Name) >= 0) { added.Add("-" + c.GetType().Name); Object.DestroyImmediate(c, true); }
        if (added.Count > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[Armory] {Path.GetFileName(path)}: added {(added.Count > 0 ? string.Join(", ", added) : "nothing (already there)")}");
    }

    // ------------------------------------------------------------------ previews
    static Material Unlit(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", c);
        return m;
    }

    // Renders the first-person sight picture (same eye maths as ViewModel) for every kind of sight, with the
    // reticle / scope overlay composited, into Library/MansLandCmd/sights.png.
    [MenuItem("Tools/NoMansLand/Armory/Capture Sights")]
    public static void CaptureSights()
    {
        var cat = Catalog();
        var rifle = (cat.primaries ?? new WeaponData[0]).FirstOrDefault(w => w != null && w.Gun != null && w.Gun.GetComponent<GunModel>().allowOptic && w.weaponClass == WeaponClass.AR);
        var cases = new List<(WeaponData w, AttachmentData a, string label)>();
        foreach (int kind in new[] { 0, 1, 2, 3 })
            foreach (var a in cat.attachments.Where(x => x != null && x.slot == AttachSlot.Optic && x.reticle == kind && x.fits.Contains("Rifle")).Take(kind == 3 ? 4 : 2))
                cases.Add((rifle, a, a.displayName));
        foreach (var w in cat.primaries.Where(w => w != null && w.Gun != null && (w.Gun.GetComponent<GunModel>().builtInScope || w.Gun.GetComponent<GunModel>().builtInHolo))) cases.Add((w, null, w.displayName + " (built-in)"));
        foreach (var w in cat.primaries.Concat(cat.sidearms).Where(w => w != null && w.Gun != null && !w.Gun.GetComponent<GunModel>().builtInScope && !w.Gun.GetComponent<GunModel>().builtInHolo)) cases.Add((w, null, w.displayName + " irons"));

        var scene = EditorSceneManager.NewPreviewScene();
        var camGo = new GameObject("Cam"); SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.72f, 0.82f);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = 200f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lg = new GameObject("Sun"); SceneManager.MoveGameObjectToScene(lg, scene);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.5f; lg.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
        // a target on the line of sight, 25 m out
        var tgt = GameObject.CreatePrimitive(PrimitiveType.Cube); SceneManager.MoveGameObjectToScene(tgt, scene);
        tgt.transform.localScale = new Vector3(0.6f, 1.8f, 0.1f);
        tgt.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.85f, 0.85f, 0.8f));

        const int W = 320, H = 180, COLS = 6;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        int rows = (cases.Count + COLS - 1) / COLS;
        var sheet = new Texture2D(W * COLS, H * rows, TextureFormat.RGB24, false);
        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        for (int i = 0; i < cases.Count; i++)
        {
            var (w, a, label) = cases[i];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(w.Gun, scene);
            var gm = go.GetComponent<GunModel>();
            var mods = new AttachmentData[Gunsmith.Slots];
            if (a != null) mods[(int)a.slot] = a;
            gm.Fit(mods);
            foreach (var lr in gm.Lenses) if (lr != null) lr.enabled = false;
            var kind = gm.SightKind;
            Transform eye = gm.Eye;
            float eyeDist = kind == ScopeOverlay.Kind.Scope ? 0.07f : gm.HasOptic || gm.builtInHolo ? 0.11f : w.IsPistol ? 0.30f : 0.13f;
            Vector3 eyeP = eye != null ? eye.position : go.transform.position + Vector3.up * 0.08f;
            Quaternion eyeR = eye != null ? eye.rotation : go.transform.rotation;
            camGo.transform.SetPositionAndRotation(eyeP - eyeR * Vector3.forward * eyeDist, eyeR);
            tgt.transform.position = camGo.transform.position + eyeR * Vector3.forward * 25f;
            float fov = a != null && a.zoom > 1f ? Mathf.Min(w.adsFov, a.zoom) : w.adsFov;
            bool scoped = kind == ScopeOverlay.Kind.Scope;
            cam.fieldOfView = 44f;
            cam.Render();
            RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, W, H), 0, 0); cell.Apply(); RenderTexture.active = null;
            var px = cell.GetPixels();
            Vector3 sc = cam.WorldToScreenPoint(eyeP), se = cam.WorldToScreenPoint(eyeP + eyeR * Vector3.up * gm.LensRadius);
            float dPx = Mathf.Clamp(Mathf.Abs(se.y - sc.y) * 2f, H * 0.15f, H * 0.9f);
            float pipFov = 0f;
            if (scoped)
            {
                // same maths as ScopeOverlay: the circle shows (its screen angle / magnification) of the world
                float ang = 2f * Mathf.Atan(dPx / H * Mathf.Tan(22f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
                pipFov = ang / Mathf.Max(1f, 60f / fov);
                go.SetActive(false);
                cam.fieldOfView = pipFov;
                cam.Render();
                var zoom = new Texture2D(W, H, TextureFormat.RGB24, false);
                RenderTexture.active = rt; zoom.ReadPixels(new Rect(0, 0, W, H), 0, 0); zoom.Apply(); RenderTexture.active = null;
                var ret = ScopeOverlay.ScopeTex();
                float rad = dPx * 0.5f;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float dx = x - sc.x, dy = y - sc.y;
                        if (dx * dx + dy * dy > rad * rad) continue;
                        float u = 0.5f + dx / dPx, v = 0.5f + dy / dPx;    // circle -> centre square of the zoom image
                        Color z = zoom.GetPixelBilinear(0.5f + (u - 0.5f) * H / W, v);
                        Color rc = ret.GetPixelBilinear(u, v);
                        px[y * W + x] = Color.Lerp(z, new Color(rc.r, rc.g, rc.b), rc.a);
                    }
                Object.DestroyImmediate(zoom);
            }
            else if (kind == ScopeOverlay.Kind.Dot) Composite(px, W, H, ScopeOverlay.DotTex(), 14, 14);
            else if (kind == ScopeOverlay.Kind.Holo) Composite(px, W, H, ScopeOverlay.HoloTex(), (int)(H * 0.075f), (int)(H * 0.075f));
            int col = i % COLS, row = rows - 1 - i / COLS;
            sheet.SetPixels(col * W, row * H, W, H, px);
            log.AppendLine($"{i}: {label} kind {kind} zoom {fov:F0} pip {pipFov:F1} circle {dPx:F0}px eye {(eye != null ? go.transform.InverseTransformPoint(eyeP).ToString("F3") : "-")}");
            Object.DestroyImmediate(go);
        }
        sheet.Apply();
        File.WriteAllBytes($"{Cmd}/sights.png", sheet.EncodeToPNG());
        File.WriteAllText($"{Cmd}/sights.txt", log.ToString());
        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet); Object.DestroyImmediate(cell);
        EditorSceneManager.ClosePreviewScene(scene);
    }

    static void Composite(Color[] px, int W, int H, Texture2D tex, int w, int h)
    {
        int x0 = (W - w) / 2, y0 = (H - h) / 2;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                Color c;
                if (x < x0 || x >= x0 + w || y < y0 || y >= y0 + h) { if (w >= H) px[i] = Color.black; continue; }
                c = tex.GetPixelBilinear((x - x0 + 0.5f) / w, (y - y0 + 0.5f) / h);
                px[i] = Color.Lerp(px[i], new Color(c.r, c.g, c.b), c.a);
            }
    }

    [MenuItem("Tools/NoMansLand/Armory/Capture Guns")]
    public static void CaptureGuns()
    {
        var cat = Catalog();
        var guns = (cat.primaries ?? new WeaponData[0]).Concat(cat.sidearms ?? new WeaponData[0]).Where(w => w != null && w.Gun != null).ToList();
        var scene = EditorSceneManager.NewPreviewScene();
        var camGo = new GameObject("Cam"); SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.58f, 0.62f);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = 10f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lg = new GameObject("Sun"); SceneManager.MoveGameObjectToScene(lg, scene);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.6f; lg.transform.rotation = Quaternion.Euler(35f, -60f, 0f);
        var lg2 = new GameObject("Fill"); SceneManager.MoveGameObjectToScene(lg2, scene);
        var fill = lg2.AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = 0.8f; lg2.transform.rotation = Quaternion.Euler(20f, 120f, 0f);

        const int W = 480, H = 240, PER = 10;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        var cols = new Dictionary<string, Color> { { "Grip", Color.red }, { "ForeGrip", Color.blue }, { "Muzzle", Color.yellow }, { "Sight", Color.green }, { "Stock", Color.magenta }, { "Ejection", Color.cyan } };
        var mats = cols.ToDictionary(k => k.Key, k => Unlit(k.Value));
        var mountMat = Unlit(Color.white);
        int sheets = (guns.Count + PER - 1) / PER;
        for (int s = 0; s < sheets; s++)
        {
            var sheet = new Texture2D(W * 2, H * PER, TextureFormat.RGB24, false);
            for (int k = 0; k < PER; k++)
            {
                int i = s * PER + k;
                if (i >= guns.Count) break;
                var w = guns[i];
                for (int col = 0; col < 2; col++)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(w.Gun, scene);
                    var gm = go.GetComponent<GunModel>();
                    if (col == 1 && w.defaultMods != null)
                    {
                        var mods = new AttachmentData[Gunsmith.Slots];
                        foreach (var n in w.defaultMods) { var a = cat.attachments.FirstOrDefault(x => x != null && x.name == n); if (a != null) mods[(int)a.slot] = a; }
                        gm.Fit(mods);
                    }
                    if (col == 0)
                    {
                        foreach (var kv in cols)
                        {
                            var t = go.transform.Find(kv.Key);
                            if (t == null) continue;
                            var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.DestroyImmediate(sp.GetComponent<Collider>());
                            SceneManager.MoveGameObjectToScene(sp, scene);
                            sp.transform.SetParent(go.transform, false); sp.transform.position = t.position + Vector3.right * 0.06f; sp.transform.localScale = Vector3.one * 0.022f;
                            sp.GetComponent<Renderer>().sharedMaterial = mats[kv.Key];
                        }
                        foreach (var mt in new[] { gm.opticMount, gm.underMount, gm.sideMount, gm.lightMount })
                        {
                            if (mt == null) continue;
                            var sp = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(sp.GetComponent<Collider>());
                            SceneManager.MoveGameObjectToScene(sp, scene);
                            sp.transform.SetParent(go.transform, false); sp.transform.position = mt.position + Vector3.right * 0.07f; sp.transform.localScale = Vector3.one * 0.012f;
                            sp.GetComponent<Renderer>().sharedMaterial = mountMat;
                        }
                    }
                    var b = ArmorySoldiers.WorldBounds(go);
                    cam.orthographicSize = Mathf.Max(b.extents.y * 1.25f, b.extents.z * 1.25f * H / W) + 0.02f;
                    camGo.transform.position = b.center + Vector3.right * 2f;
                    camGo.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
                    cam.Render();
                    RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, W, H), 0, 0); cell.Apply(); RenderTexture.active = null;
                    sheet.SetPixels(col * W, (PER - 1 - k) * H, W, H, cell.GetPixels());
                    if (col == 0)
                        log.AppendLine($"#{i} {w.name} '{w.displayName}' {w.Gun.name} len {gm.length:F2} size {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} grip {V(gm.grip)} fore {V(gm.foregrip)} muzzle {V(gm.muzzle)} sight {V(gm.sight)} stock {V(gm.stock)} mods [{string.Join(",", w.defaultMods ?? new string[0])}]");
                    Object.DestroyImmediate(go);
                }
            }
            sheet.Apply();
            File.WriteAllBytes($"{Cmd}/guns_{s}.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }
        File.WriteAllText($"{Cmd}/guns.txt", log.ToString());
        cam.targetTexture = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(cell);
        EditorSceneManager.ClosePreviewScene(scene);
        Debug.Log($"[Armory] captured {guns.Count} guns into {sheets} sheets");
    }

    // Renders frames across animation clips on a soldier (side + front), to see what a clip contains.
    [MenuItem("Tools/NoMansLand/Armory/Capture Clip Frames")]
    public static void CaptureClipFrames()
    {
        var clips = new List<AnimationClip>();
        foreach (var d in (EditorPrefs.GetString("ArmoryClipDirs", "03,06")).Split(','))
        {
            var c = ArmorySoldiers.ImportActorCoreLoop(d.Trim());
            if (c != null) clips.Add(c);
        }
        var cat = Catalog();
        var soldiers = cat.team0Soldiers.Concat(cat.team1Soldiers).Where(x => x != null).ToList();
        bool all = EditorPrefs.GetBool("ArmoryClipAllSoldiers", false);
        var prefab = soldiers.FirstOrDefault();
        if (prefab == null || clips.Count == 0) { Debug.LogError("[Armory] clip frames: nothing to show"); return; }
        var scene = EditorSceneManager.NewPreviewScene();
        var camGo = new GameObject("Cam"); SceneManager.MoveGameObjectToScene(camGo, scene);
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.6f, 0.66f);
        cam.orthographic = true; cam.orthographicSize = 1.15f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 20f;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;
        var lg = new GameObject("Sun"); SceneManager.MoveGameObjectToScene(lg, scene);
        var sun = lg.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.5f; lg.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); SceneManager.MoveGameObjectToScene(wall, scene);
        wall.transform.localScale = new Vector3(4f, 0.02f, 4f); wall.transform.position = new Vector3(0f, -0.01f, 0f);
        wall.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.35f, 0.36f, 0.33f));

        const int N = 12, W = 220, H = 280;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var cell = new Texture2D(W, H, TextureFormat.RGB24, false);
        int rowsTotal = all ? soldiers.Count : clips.Count * 2;
        var sheet = new Texture2D(W * N, H * rowsTotal, TextureFormat.RGB24, false);
        var log = new StringBuilder();
        int jobs = all ? soldiers.Count : clips.Count;
        for (int ci = 0; ci < jobs; ci++)
        {
            var clip = all ? clips[0] : clips[ci];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(all ? soldiers[ci] : prefab, scene);
            var anim = go.GetComponent<Animator>();
            log.AppendLine("soldier " + go.name);
            log.AppendLine($"{clip.name}: {clip.length:F2}s loop {clip.isLooping} human {clip.humanMotion}");
            for (int i = 0; i < N; i++)
            {
                float t = clip.length * i / (N - 1f) * 0.999f;
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
                clip.SampleAnimation(go, t);
                var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                Vector3 c = hips != null ? new Vector3(hips.position.x, 0.95f, hips.position.z) : Vector3.up;
                log.AppendLine($"  t {t:F2}: hips {(hips ? hips.position.ToString("F2") : "-")} head {(head ? head.position.ToString("F2") : "-")} fwd {go.transform.forward.ToString("F2")} hipsFwd {(hips ? hips.forward.ToString("F2") : "-")}");
                for (int v = 0; v < (all ? 1 : 2); v++)
                {
                    Vector3 dir = v == 0 ? Vector3.right : Vector3.forward;
                    camGo.transform.SetPositionAndRotation(c + dir * 5f, Quaternion.LookRotation(-dir));
                    cam.Render();
                    RenderTexture.active = rt; cell.ReadPixels(new Rect(0, 0, W, H), 0, 0); cell.Apply(); RenderTexture.active = null;
                    int row = rowsTotal - 1 - (all ? ci : ci * 2 + v);
                    sheet.SetPixels(i * W, row * H, W, H, cell.GetPixels());
                }
            }
            Object.DestroyImmediate(go);
        }
        sheet.Apply();
        File.WriteAllBytes($"{Cmd}/clipframes.png", sheet.EncodeToPNG());
        File.WriteAllText($"{Cmd}/clipframes.txt", log.ToString());
        cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet); Object.DestroyImmediate(cell);
        EditorSceneManager.ClosePreviewScene(scene);
    }

    [MenuItem("Tools/NoMansLand/Armory/Capture Clip Frames (all soldiers)")]
    public static void CaptureClipFramesAll()
    {
        string dirs = EditorPrefs.GetString("ArmoryClipDirs", "03,06");
        EditorPrefs.SetBool("ArmoryClipAllSoldiers", true);
        EditorPrefs.SetString("ArmoryClipDirs", File.Exists($"{Cmd}/clipdirs.txt") ? File.ReadAllText($"{Cmd}/clipdirs.txt").Trim() : "06");
        try { CaptureClipFrames(); }
        finally { EditorPrefs.SetBool("ArmoryClipAllSoldiers", false); EditorPrefs.SetString("ArmoryClipDirs", dirs); }
    }

    [MenuItem("Tools/NoMansLand/Armory/Measure Soldiers")]
    public static void MeasureSoldiers()
    {
        var cat = Catalog();
        var sb = new StringBuilder();
        foreach (var p in (cat.team0Soldiers ?? new GameObject[0]).Concat(cat.team1Soldiers ?? new GameObject[0]))
        {
            if (p == null) continue;
            var go = Object.Instantiate(p);
            var an = go.GetComponent<Animator>();
            var b = ArmorySoldiers.WorldBounds(go);
            Transform head = an != null ? an.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform le = an != null ? an.GetBoneTransform(HumanBodyBones.LeftEye) : null;
            Transform hips = an != null ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform foot = an != null ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            sb.AppendLine($"{p.name}: bounds min.y {b.min.y:F3} max.y {b.max.y:F3} h {b.size.y:F3} | head {(head ? head.position.y.ToString("F3") : "-")} eye {(le ? le.position.y.ToString("F3") : "-")} hips {(hips ? hips.position.y.ToString("F3") : "-")} foot {(foot ? foot.position.y.ToString("F3") : "-")} scale {go.transform.localScale.y:F3} avatarHuman {(an != null && an.avatar != null && an.avatar.isHuman)}");
            Object.DestroyImmediate(go);
        }
        File.WriteAllText($"{Cmd}/soldier_sizes.txt", sb.ToString());
    }

    [MenuItem("Tools/NoMansLand/Armory/Probe Play")]
    public static void ProbePlay()
    {
        var sc = Object.FindFirstObjectByType<ArmoryShowcase>();
        File.WriteAllText($"{Cmd}/probe.txt", $"playing {EditorApplication.isPlaying} paused {EditorApplication.isPaused} time {Time.time:F2} frame {Time.frameCount} scale {Time.timeScale} showcase {(sc != null ? sc.enabled.ToString() : "none")}");
    }

    [MenuItem("Tools/NoMansLand/Armory/Inspect Clips")]
    public static void InspectClips()
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ArmorySoldiers.Anims }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp == null) continue;
            var av = AssetDatabase.LoadAllAssetsAtPath(p).OfType<Avatar>().FirstOrDefault();
            sb.Append($"{Path.GetFileName(Path.GetDirectoryName(p))}/{Path.GetFileName(p)} type {imp.animationType} setup {imp.avatarSetup} avatar {(av != null ? (av.isHuman ? "human" : "generic") + (av.isValid ? "" : " INVALID") : "-")}");
            foreach (var t in imp.importedTakeInfos) sb.Append($" | take '{t.name}' {t.startTime:F2}-{t.stopTime:F2} rate {t.sampleRate}");
            foreach (var c in imp.clipAnimations) sb.Append($" | clip '{c.name}' f{c.firstFrame}-{c.lastFrame}");
            foreach (var c in AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")))
                sb.Append($" || {c.name} len {c.length:F2} human {c.humanMotion} avgSpeed {c.averageSpeed}");
            sb.AppendLine();
        }
        File.WriteAllText($"{Cmd}/clips.txt", sb.ToString());
    }

    [MenuItem("Tools/NoMansLand/Armory/Inspect UVs")]
    public static void InspectUVs()
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { ArmorySoldiers.Src + "/Guns" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            sb.AppendLine("### " + p);
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(p).OfType<Mesh>())
            {
                var uv = m.uv; var uv2 = m.uv2;
                Vector2 mn = Vector2.one * 1e9f, mx = -Vector2.one * 1e9f;
                foreach (var u in uv) { mn = Vector2.Min(mn, u); mx = Vector2.Max(mx, u); }
                sb.AppendLine($"  {m.name} v{m.vertexCount} uv{uv.Length} uv2:{uv2.Length} sub{m.subMeshCount} range {mn}-{mx}");
            }
        }
        File.WriteAllText($"{Cmd}/uvs.txt", sb.ToString());
    }

    static string V(Transform t) => t == null ? "-" : $"({t.localPosition.x:F3},{t.localPosition.y:F3},{t.localPosition.z:F3})";

    [MenuItem("Tools/NoMansLand/Armory/Showcase First Person (play)")]
    public static void ShowcaseFirstPerson()
    {
        _showcasePoses = new[] { ArmoryShowcase.Pose.FirstPerson, ArmoryShowcase.Pose.FirstPersonDown, ArmoryShowcase.Pose.FirstPersonWalk, ArmoryShowcase.Pose.FirstPersonAds };
        try { Showcase(); } finally { _showcasePoses = null; }
    }
    static ArmoryShowcase.Pose[] _showcasePoses;

    [MenuItem("Tools/NoMansLand/Armory/Showcase Soldiers (play)")]
    public static void Showcase()
    {
        var cat = Catalog();
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) { Debug.LogError("[Armory] showcase: save the open scene first"); return; }
        EditorPrefs.SetString("ArmoryShowcaseReturn", active.path);
        if (File.Exists($"{Cmd}/showcase_done.txt")) File.Delete($"{Cmd}/showcase_done.txt");
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var cam = Camera.main; if (cam != null) cam.transform.position = new Vector3(0, 30, -30);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = new Vector3(4f, 1f, 80f);
        ground.transform.position = new Vector3(0f, 0f, 380f);
        var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.32f, 0.33f, 0.3f));
        ground.GetComponent<Renderer>().sharedMaterial = gm;
        var go = new GameObject("Showcase");
        var sc = go.AddComponent<ArmoryShowcase>();
        WeaponData W(int i) => cat.primaries != null && cat.primaries.Length > 0 ? cat.primaries[i % cat.primaries.Length] : null;
        var pistol = cat.sidearms != null && cat.sidearms.Length > 0 ? cat.sidearms[0] : null;
        var list = new List<ArmoryShowcase.Entry>();
        int n0 = cat.team0Soldiers != null ? cat.team0Soldiers.Length : 0, n1 = cat.team1Soldiers != null ? cat.team1Soldiers.Length : 0;
        if (_showcasePoses != null)
        {
            // every pose on two soldiers (one per team), rifle; one pistol first-person view
            foreach (var p in _showcasePoses) list.Add(new ArmoryShowcase.Entry { team = 0, variant = 0, weapon = W(0), pose = p });
            list.Add(new ArmoryShowcase.Entry { team = 1, variant = 1, weapon = W(7), pose = ArmoryShowcase.Pose.FirstPersonDown });
            list.Add(new ArmoryShowcase.Entry { team = 1, variant = 0, weapon = pistol, pose = ArmoryShowcase.Pose.FirstPerson });
            sc.entries = list.ToArray();
            sc.cell = 384;
            EditorApplication.isPlaying = true;
            return;
        }
        for (int v = 0; v < n0; v++) list.Add(new ArmoryShowcase.Entry { team = 0, variant = v, weapon = W(v), pose = ArmoryShowcase.Pose.Idle });
        for (int v = 0; v < n1; v++) list.Add(new ArmoryShowcase.Entry { team = 1, variant = v, weapon = W(v + 7), pose = ArmoryShowcase.Pose.Idle });
        var poses = new[] { ArmoryShowcase.Pose.Walk, ArmoryShowcase.Pose.Run, ArmoryShowcase.Pose.Sprint, ArmoryShowcase.Pose.Strafe, ArmoryShowcase.Pose.Back, ArmoryShowcase.Pose.Crouch,
                            ArmoryShowcase.Pose.CrouchWalk, ArmoryShowcase.Pose.Reload, ArmoryShowcase.Pose.Shoot, ArmoryShowcase.Pose.Throw, ArmoryShowcase.Pose.Dead, ArmoryShowcase.Pose.AimUp };
        foreach (var p in poses) list.Add(new ArmoryShowcase.Entry { team = 0, variant = 0, weapon = W(0), pose = p });
        list.Add(new ArmoryShowcase.Entry { team = 1, variant = 0, weapon = pistol, pose = ArmoryShowcase.Pose.Idle });
        sc.entries = list.ToArray();
        sc.cell = 384;
        EditorApplication.isPlaying = true;
    }
}
