using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Thermal scopes 1x, 2x, 3x, 4x, 6x, 8x in two versions: grey (white-hot picture) and red (the normal world with warm
// bodies and fire in red, "Thermal 4x Scope (Red)", red power light). Crafted from scopes we already have: each is a prefab variant of a pack scope
// with a dark gunmetal body, a battery / processor housing on the right, a gold-brown germanium objective lens on the
// front and a small amber power light at the back. Their attachment data copies the base scope's fit (anchor, eye point,
// lens size, window shape) and adds thermal = true; they go at the end of the catalog's attachment list, so builds the
// players saved in the Gunsmith (stored by list position) stay the same.
public static class ThermalScopes
{
    const string PrefabDir = "Assets/_Project/Prefabs/Attachments/Thermal";
    const string MatDir = "Assets/_Project/Materials/Thermal";
    const string DataDir = "Assets/_Project/Data/Attachments";

    // magnification, base scope, ADS field of view (0 = the gun's own)
    static readonly (int mag, string baseAsset, float zoom)[] Scopes =
    {
        (1, "AT_Optic_S", 0f),
        (2, "AT_Optic_U", 30f),
        (3, "AT_Optic_C", 20f),
        (4, "AT_Optic_J", 15f),
        (6, "AT_Optic_N", 10f),
        (8, "AT_Optic_Recon_B", 7.5f),
    };

    [MenuItem("Tools/NoMansLand/Armory/Build Thermal Scopes")]
    public static void Build()
    {
        Folder(PrefabDir); Folder(MatDir);
        var cat = ArmoryBuild.Catalog();
        cat.thermalView = Mat("M_ThermalView", Shader.Find("NoMansLand/ThermalView"), null);
        cat.thermalViewRed = Mat("M_ThermalViewRed", Shader.Find("NoMansLand/ThermalView"), m => m.SetFloat("_Red", 1f));
        cat.thermalHeat = Mat("M_ThermalHeat", Shader.Find("NoMansLand/ThermalHeat"), null);
        cat.thermalHeatFlame = Mat("M_ThermalHeatFlame", Shader.Find("NoMansLand/ThermalHeatParticle"), null);
        var housing = Mat("M_Thermal_Housing", Shader.Find("Universal Render Pipeline/Lit"), m =>
        { Base(m, new Color(0.075f, 0.08f, 0.075f)); m.SetFloat("_Metallic", 0.25f); m.SetFloat("_Smoothness", 0.32f); });
        var germanium = Mat("M_Thermal_Germanium", Shader.Find("Universal Render Pipeline/Lit"), m =>
        { Base(m, new Color(0.24f, 0.17f, 0.1f)); m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 0.93f); });
        var led = Mat("M_Thermal_Led", Shader.Find("Universal Render Pipeline/Lit"), m =>
        {
            Base(m, new Color(1f, 0.55f, 0.1f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.45f, 0.05f) * 3f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        });
        var ledRed = Mat("M_Thermal_LedRed", Shader.Find("Universal Render Pipeline/Lit"), m =>
        {
            Base(m, new Color(1f, 0.1f, 0.06f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.05f, 0.02f) * 3.5f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        });

        var made = new List<AttachmentData>();
        for (int palette = 0; palette < 2; palette++)
        foreach (var (mag, baseAsset, zoom) in Scopes)
        {
            string suffix = palette == 1 ? "_Red" : "";
            var src = AssetDatabase.LoadAssetAtPath<AttachmentData>($"{DataDir}/{baseAsset}.asset");
            if (src == null || src.prefab == null) { Debug.LogError($"[Thermal] base scope {baseAsset} missing"); continue; }
            var prefab = Craft(src, $"{mag}x{suffix}", housing, germanium, palette == 1 ? ledRed : led);
            if (prefab == null) continue;

            var d = Object.Instantiate(src);
            d.name = $"AT_Thermal_{mag}x{suffix}";
            d.displayName = $"Thermal {mag}x Scope{(palette == 1 ? " (Red)" : "")}";
            d.thermalPalette = palette;
            d.prefab = prefab;
            d.reticle = 3;
            d.magnification = mag;
            d.zoom = zoom;
            d.thermal = true;
            d.adsTime = Mathf.Max(1f, src.adsTime) * 1.06f;   // heavier than the plain scope
            string path = $"{DataDir}/{d.name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<AttachmentData>(path);
            if (old != null) { EditorUtility.CopySerialized(d, old); Object.DestroyImmediate(d); d = old; EditorUtility.SetDirty(d); }
            else AssetDatabase.CreateAsset(d, path);
            made.Add(d);
        }

        cat.attachments = WithThermal(cat.attachments);
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Thermal] built {made.Count} thermal scopes: {string.Join(", ", made.Select(a => a.displayName))}; catalog attachments {cat.attachments.Length}");
    }

    /// <summary>The attachment list with the thermal scopes (if built) moved to / added at its end: grey 1x .. 8x, then red.</summary>
    public static AttachmentData[] WithThermal(AttachmentData[] list)
    {
        var rest = (list ?? new AttachmentData[0]).Where(a => a != null && !a.thermal).ToList();
        foreach (var suffix in new[] { "", "_Red" })
        foreach (var (mag, _, _) in Scopes)
        {
            var t = AssetDatabase.LoadAssetAtPath<AttachmentData>($"{DataDir}/AT_Thermal_{mag}x{suffix}.asset");
            if (t != null) rest.Add(t);
        }
        return rest.ToArray();
    }

    // prefab variant of the base scope with the thermal parts on it
    static GameObject Craft(AttachmentData src, string tag, Material housing, Material germanium, Material led)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src.prefab);
        try
        {
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            inst.transform.localScale = Vector3.one;
            // gunmetal body (textures kept, darker); the glass stays as it is (the gun hides it when aiming)
            var tinted = new Dictionary<Material, Material>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || IsGlass(m)) continue;
                    if (!tinted.TryGetValue(m, out var t)) tinted[m] = t = Tint(m);
                    mats[i] = t; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }

            var b = Bounds(inst);
            var root = new GameObject("ThermalParts").transform;
            root.SetParent(inst.transform, false);
            float len = b.size.z, wid = b.size.x, hgt = b.size.y;
            float tube = Mathf.Min(wid, hgt);
            // battery / processor housing on the right side, a little behind the middle
            var box = Part(PrimitiveType.Cube, "ThermalCore", root, housing);
            var bs = new Vector3(tube * 0.55f, tube * 0.62f, Mathf.Max(len * 0.38f, 0.03f));
            box.localScale = bs;
            box.localPosition = new Vector3(b.max.x + bs.x * 0.5f - tube * 0.04f, b.center.y - hgt * 0.05f, b.center.z - len * 0.08f);
            // battery cap on its front
            var cap = Part(PrimitiveType.Cylinder, "BatteryCap", root, housing);
            cap.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cap.localScale = new Vector3(bs.x * 0.8f, bs.z * 0.08f, bs.y * 0.8f);
            cap.localPosition = box.localPosition + new Vector3(0f, 0f, bs.z * 0.5f + bs.z * 0.07f);
            // germanium objective lens on the front of the scope
            var lens = Part(PrimitiveType.Cylinder, "GermaniumLens", root, germanium);
            lens.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float lr = tube * 0.78f;
            lens.localScale = new Vector3(lr, 0.0015f, lr);
            lens.localPosition = new Vector3(b.center.x, b.center.y + hgt * 0.08f, b.max.z + 0.001f);
            // amber power light on the back of the housing
            var light = Part(PrimitiveType.Sphere, "PowerLed", root, led);
            float ls = Mathf.Max(tube * 0.08f, 0.002f);
            light.localScale = Vector3.one * ls;
            light.localPosition = box.localPosition + new Vector3(0f, bs.y * 0.25f, -bs.z * 0.5f);

            string path = $"{PrefabDir}/PF_Thermal_{tag}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
            return saved;
        }
        finally { Object.DestroyImmediate(inst); }
    }

    static Transform Part(PrimitiveType type, string name, Transform parent, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    // same test the gun uses to find lens glass
    static bool IsGlass(Material m) =>
        m.name.IndexOf("Lens", System.StringComparison.OrdinalIgnoreCase) >= 0 || m.name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) >= 0;

    static Material Tint(Material src)
    {
        string path = $"{MatDir}/M_Thermal_{San(src.name)}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
        else { m.shader = src.shader; m.CopyPropertiesFromMaterial(src); }
        var k = new Color(0.34f, 0.35f, 0.33f, 1f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * k);
        if (m.HasProperty("_Color")) m.SetColor("_Color", m.GetColor("_Color") * k);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Bounds Bounds(GameObject go)
    {
        var b = new Bounds(); bool any = false;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var mx = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = mx.MultiplyPoint3x4(c);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        foreach (var sr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (sr.sharedMesh == null) continue;
            var c = go.transform.InverseTransformPoint(sr.bounds.center);
            if (!any) { b = new Bounds(c, sr.bounds.size); any = true; } else b.Encapsulate(new Bounds(c, sr.bounds.size));
        }
        return b;
    }

    static Material Mat(string name, Shader shader, System.Action<Material> setup)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else if (m.shader != shader) m.shader = shader;
        setup?.Invoke(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Base(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    static string San(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        Folder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
