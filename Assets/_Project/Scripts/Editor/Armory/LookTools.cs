using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Look pass (Dec 2026): every sight gets its real type, magnification, window shape and eye point (from the
// OpticSurvey renders), bloom comes down, and the game's own muzzle flash material is made.
public static class LookTools
{
    // k: d red dot (1x), h holo (1x), s magnified scope, i iron sights (eye fix only), x removed (cannot be aimed
    // through: rangefinders, 45 degree offset dots, the closed thermal scope). win 1 = rectangular window.
    struct Sight { public char k; public float mag; public int win; public float aspect; public bool tube; public Sight(char k, float mag = 1f, int win = 0, float aspect = 1f) { this.k = k; this.mag = mag; this.win = win; this.aspect = aspect; tube = false; } }
    static Sight Tube() => new Sight('d') { tube = true };   // Aimpoint-style tube: the view through it replaces its inside

    static readonly Dictionary<string, Sight> Table = new Dictionary<string, Sight>
    {
        // red dots: tube dots (Aimpoint style), open reflex sights, pistol dots
        ["Optic_A"] = new Sight('d'), ["Optic_AF"] = new Sight('d'), ["Optic_AG"] = Tube(), ["Optic_AI"] = Tube(),
        ["Optic_AK"] = Tube(), ["Optic_AQ"] = Tube(), ["Optic_B"] = new Sight('d'), ["Optic_D"] = new Sight('d'),
        ["Optic_E"] = new Sight('d'), ["Optic_F"] = new Sight('d'), ["Optic_O"] = Tube(), ["Optic_P"] = new Sight('d'),
        ["Optic_Q"] = new Sight('d'), ["Optic_T"] = new Sight('d'), ["WWII_Optic_Close_Range_A"] = new Sight('d'),
        ["Optic_Pistol_A"] = new Sight('d'), ["Optic_Pistol_B"] = Tube(), ["Optic_Pistol_C"] = new Sight('d'),
        ["Optic_Pistol_D"] = new Sight('d'), ["Optic_Pistol_E"] = new Sight('d'), ["Optic_Pistol_G"] = new Sight('d'),
        ["Optic_Pistol_H"] = new Sight('d'), ["Optic_Pistol_I"] = new Sight('d'),
        // holographic box sights (square window, ring + dot)
        ["Optic_AJ"] = new Sight('h'), ["Optic_AN"] = new Sight('h'), ["Optic_AP"] = new Sight('h'), ["Optic_I"] = new Sight('h'),
        ["Optic_I_2"] = new Sight('h'), ["Optic_I_2_Sand"] = new Sight('h'), ["Optic_I_Sand"] = new Sight('h'),
        ["Optic_M"] = new Sight('h'), ["Optic_R"] = new Sight('h'),
        // 2x: box prism and digital sight (rectangular windows), WWII scout scope, long-eye-relief pistol scope
        ["Optic_S"] = new Sight('s', 2f, 1, 1f), ["Optic_U"] = new Sight('s', 2f, 1, 1.45f),
        ["WWII_Optic_Middle_Range_A"] = new Sight('s', 2f), ["Optic_Pistol_F"] = new Sight('s', 2f),
        // 3x: short prisms, holo + magnifier, compact scopes
        ["Optic_H"] = new Sight('s', 3f), ["Optic_W"] = new Sight('s', 3f), ["Optic_L"] = new Sight('s', 3f), ["Optic_L_2"] = new Sight('s', 3f),
        ["Optic_C"] = new Sight('s', 3f), ["Optic_K"] = new Sight('s', 3f), ["Optic_AO"] = new Sight('s', 3f),
        // 4x: combat prisms with piggy-back dots, medium scopes, WWII sniper scope
        ["Optic_AL"] = new Sight('s', 4f), ["Optic_J"] = new Sight('s', 4f), ["Optic_AM"] = new Sight('s', 4f), ["Optic_V"] = new Sight('s', 4f),
        ["Optic_Z"] = new Sight('s', 4f), ["Optic_Recon_E"] = new Sight('s', 4f), ["WWII_Optic_Remote_Range_A"] = new Sight('s', 4f),
        // 6x
        ["Optic_AR"] = new Sight('s', 6f), ["Optic_Recon_U"] = new Sight('s', 6f), ["Optic_Recon_V"] = new Sight('s', 6f),
        ["Optic_Recon_I"] = new Sight('s', 6f), ["Optic_Recon_T"] = new Sight('s', 6f), ["Optic_N"] = new Sight('s', 6f),
        // 8x: long sniper scopes
        ["Optic_Recon_B"] = new Sight('s', 8f), ["Optic_Recon_C"] = new Sight('s', 8f), ["Optic_Recon_D"] = new Sight('s', 8f),
        ["Optic_Recon_F"] = new Sight('s', 8f), ["Optic_Recon_G"] = new Sight('s', 8f), ["Optic_Recon_H"] = new Sight('s', 8f),
        ["Optic_Recon_J"] = new Sight('s', 8f), ["Optic_Recon_K"] = new Sight('s', 8f), ["Optic_Recon_L"] = new Sight('s', 8f),
        ["Optic_Recon_M"] = new Sight('s', 8f), ["Optic_Recon_O"] = new Sight('s', 8f), ["Optic_Recon_R"] = new Sight('s', 8f),
        ["Optic_Recon_S"] = new Sight('s', 8f),
        // sniper iron sights (rear aperture + front post): eye on the rear aperture
        ["Optic_Recon_A"] = new Sight('i'),
        // not aimable
        ["Optic_Recon_Distance Measuring Equipment_A"] = new Sight('x'), ["Optic_Recon_Distance Measuring Equipment_B"] = new Sight('x'),
        ["Optic_X"] = new Sight('x'), ["Optic_Y"] = new Sight('x'), ["Optic_Recon_N"] = new Sight('x'),
    };

    [MenuItem("Tools/NoMansLand/Look/Apply All (optics + bloom + flash)")]
    public static void All() { ApplyOptics(); LowerBloom(); MakeFlashMaterial(); }

    [MenuItem("Tools/NoMansLand/Look/Apply Optic Table")]
    public static void ApplyOptics()
    {
        var cat = ArmoryBuild.Catalog();
        int n = 0, missing = 0;
        var log = new System.Text.StringBuilder();
        foreach (var a in cat.attachments.Where(x => x != null && x.slot == AttachSlot.Optic && x.prefab != null))
        {
            string key = a.name.StartsWith("AT_") ? a.name.Substring(3) : a.name;
            if (!Table.TryGetValue(key, out var s)) { if (a.reticle != 0) { missing++; log.AppendLine("not in table: " + key); } continue; }
            // optic geometry in its own space: whole body + the biggest glass (the main window / eyepiece axis)
            var inst = Object.Instantiate(a.prefab);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); inst.transform.localScale = Vector3.one;
            var rends = inst.GetComponentsInChildren<Renderer>(true);
            Bounds b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
            var lens = rends.Where(IsLens).OrderByDescending(r => r.bounds.size.x * r.bounds.size.y).FirstOrDefault();
            bool hasLens = lens != null;
            Bounds lb = hasLens ? lens.bounds : default;
            // tube sights: the tube's rear rim = the rearmost body point around the sight axis (not the mount below it)
            float tubeRear = float.MaxValue;
            if (s.tube && hasLens)
            {
                float rIn = Mathf.Min(lb.size.x, lb.size.y) * 0.5f;
                foreach (var r in rends)
                {
                    if (IsLens(r) || !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                    foreach (var v in mf.sharedMesh.vertices)
                    {
                        Vector3 w = r.transform.TransformPoint(v);
                        float rad = new Vector2(w.x - lb.center.x, w.y - lb.center.y).magnitude;
                        if (w.z < lb.center.z && rad > rIn * 0.85f && rad < rIn * 1.7f) tubeRear = Mathf.Min(tubeRear, w.z);
                    }
                }
            }
            Object.DestroyImmediate(inst);   // (lens reads as null from here on: use hasLens)

            string suffix = key.Replace("Optic_", "").Replace("_", " ").Trim();
            a.adsSpread = 1f; a.moveSpread = 1f; a.window = s.win; a.windowAspect = s.aspect; a.magnification = s.mag;
            switch (s.k)
            {
                case 'd':
                case 'h':
                    a.reticle = s.k == 'd' ? 1 : 2; a.zoom = 0f; a.magnification = 1f;
                    a.adsTime = s.k == 'd' ? 0.98f : 1.02f;
                    if (hasLens) { a.eye = new Vector3(0f, lb.center.y, lb.center.z); a.lensRadius = Mathf.Min(lb.size.x, lb.size.y) * 0.46f; }
                    a.tubeDepth = s.tube && tubeRear < float.MaxValue ? Mathf.Max(0f, lb.center.z - tubeRear) : 0f;
                    a.displayName = (s.k == 'd' ? "Red Dot " : "Holo ") + suffix;
                    break;
                case 's':
                    a.reticle = 3; a.zoom = 60f / s.mag;
                    a.adsTime = 1f + 0.03f * s.mag;
                    float ey = hasLens ? lb.center.y : a.eye.y;
                    a.eye = new Vector3(0f, ey, b.min.z + 0.004f);   // eyepiece = rear end of the scope
                    a.lensRadius = hasLens ? Mathf.Clamp(Mathf.Min(lb.size.x, lb.size.y) * 0.46f, 0.012f, 0.026f) : 0.012f;
                    if (s.win == 1 && hasLens) a.lensRadius = Mathf.Clamp(lb.size.y * 0.46f, 0.01f, 0.026f);
                    a.displayName = $"{s.mag:0}x Scope {suffix}";
                    break;
                case 'i':
                    a.reticle = 0; a.zoom = 0f; a.magnification = 1f;
                    a.eye = new Vector3(0f, a.eye.y, b.min.z + 0.002f);
                    a.displayName = "Iron Sights " + suffix;
                    break;
                case 'x':
                    a.fits = "";   // fits no gun: hidden from the gunsmith, dropped from saved builds
                    a.displayName = "(unused) " + suffix;
                    break;
            }
            EditorUtility.SetDirty(a);
            if (s.k != 'd' && s.k != 'h') a.tubeDepth = 0f;
            log.AppendLine($"{key}: {s.k} {s.mag}x win{s.win} eye {a.eye.ToString("F3")} lens {a.lensRadius:F3} zoom {a.zoom:F1} tube {a.tubeDepth:F3}");
            n++;
        }
        // built-in scopes: AWM 6x, M249 3x
        SetAdsFov("WD_SR_AWM", 10f); SetAdsFov("WD_LMG_M249", 20f);
        AssetDatabase.SaveAssets();
        System.IO.File.WriteAllText("Library/MansLandCmd/optic_table.txt", log.ToString());
        Debug.Log($"[Look] optic table applied to {n} sights, {missing} not in table");
    }

    static void SetAdsFov(string wd, float fov)
    {
        var w = AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/_Project/Data/{wd}.asset");
        if (w == null) return;
        w.adsFov = fov; EditorUtility.SetDirty(w);
    }

    static bool IsLens(Renderer r)
    {
        var ms = r.sharedMaterials;
        if (ms.Length == 0) return false;
        foreach (var m in ms)
            if (m == null || (m.name.IndexOf("Lens", System.StringComparison.OrdinalIgnoreCase) < 0 && m.name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) < 0)) return false;
        return true;
    }

    // ---------------------------------------------------------------- bloom: about 40 % lower on every sky, lamps dimmer
    static readonly Dictionary<string, Vector2> BloomBySky = new Dictionary<string, Vector2>
    {
        ["Dawn"] = new Vector2(0.42f, 1.05f), ["Morning"] = new Vector2(0.24f, 1.2f), ["Noon"] = new Vector2(0.2f, 1.2f),
        ["Cloudy"] = new Vector2(0.18f, 1.2f), ["Overcast"] = new Vector2(0.15f, 1.2f), ["Storm"] = new Vector2(0.24f, 1.1f),
        ["Dusk"] = new Vector2(0.48f, 1.0f), ["Night"] = new Vector2(0.6f, 0.9f),
    };

    [MenuItem("Tools/NoMansLand/Look/Lower Bloom")]
    public static void LowerBloom()
    {
        int n = 0;
        foreach (var g in AssetDatabase.FindAssets("t:VolumeProfile MansLand_PostFX", new[] { "Assets/_Project" }))
        {
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(AssetDatabase.GUIDToAssetPath(g));
            if (p == null || !p.TryGet<Bloom>(out var bl)) continue;
            string sky = p.name.Replace("MansLand_PostFX", "").Trim('_');
            if (BloomBySky.TryGetValue(sky, out var v)) { bl.intensity.Override(v.x); bl.threshold.Override(v.y); }
            else { bl.intensity.Override(Mathf.Min(bl.intensity.value, 0.2f)); bl.threshold.Override(Mathf.Max(bl.threshold.value, 1.2f)); }
            EditorUtility.SetDirty(p); n++;
        }
        // lamp / fire glow balls: emissive colour about 40 % lower so they stop blooming into big halos
        SetGlow("M_LampGlow", new Color(3.6f, 2.76f, 1.68f));
        SetGlow("M_FireGlow", new Color(3.5f, 1.33f, 0.35f));
        AssetDatabase.SaveAssets();
        Debug.Log($"[Look] bloom lowered on {n} profiles");
    }

    static void SetGlow(string name, Color c)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:Material", new[] { "Assets/_Project" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (m == null || m.name != name) continue;
            m.SetColor("_BaseColor", c); EditorUtility.SetDirty(m);
        }
    }

    // ---------------------------------------------------------------- contact sheet of test snaps
    // Library/MansLandCmd/sheet_args.txt: "<file prefix> <columns> <cell width> <out name>" -> <out name>.jpg
    [MenuItem("Tools/NoMansLand/Look/Contact Sheet")]
    public static void ContactSheet()
    {
        const string D = "Library/MansLandCmd";
        var args = System.IO.File.ReadAllText(D + "/sheet_args.txt").Trim().Split(' ');
        string prefix = args[0]; int cols = int.Parse(args[1]), cw = int.Parse(args[2]); string outName = args[3];
        var files = System.IO.Directory.GetFiles(D, prefix + "*.png").OrderBy(f => f).ToArray();
        if (files.Length == 0) return;
        var first = new Texture2D(2, 2); first.LoadImage(System.IO.File.ReadAllBytes(files[0]));
        int ch = Mathf.RoundToInt(cw * (float)first.height / first.width);
        int rows = (files.Length + cols - 1) / cols;
        var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
        var px = new Color[cw * cols * ch * rows];
        for (int i = 0; i < files.Length; i++)
        {
            var t = new Texture2D(2, 2); t.LoadImage(System.IO.File.ReadAllBytes(files[i]));
            int ox = (i % cols) * cw, oy = (rows - 1 - i / cols) * ch;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                    px[(oy + y) * cw * cols + ox + x] = t.GetPixelBilinear((x + 0.5f) / cw, (y + 0.5f) / ch);
            Object.DestroyImmediate(t);
        }
        sheet.SetPixels(px); sheet.Apply();
        System.IO.File.WriteAllBytes($"{D}/{outName}.jpg", sheet.EncodeToJPG(88));
        Object.DestroyImmediate(sheet); Object.DestroyImmediate(first);
    }

    // ---------------------------------------------------------------- muzzle flash material (additive particles)
    [MenuItem("Tools/NoMansLand/Look/Make Muzzle Flash Material")]
    public static void MakeFlashMaterial()
    {
        const string path = "Assets/_Project/Data/M_MuzzleFlash.mat";
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) { Debug.LogError("[Look] URP Particles/Unlit shader missing"); return; }
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f); m.SetFloat("_Cull", 0f); m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON"); m.DisableKeyword("_ALPHAMODULATE_ON");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetColor("_BaseColor", Color.white);
        EditorUtility.SetDirty(m);
        var cat = ArmoryBuild.Catalog();
        cat.muzzleFlashMat = m; EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log("[Look] muzzle flash material ready");
    }
}
