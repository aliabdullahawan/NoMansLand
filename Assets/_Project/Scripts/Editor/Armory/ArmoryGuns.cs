using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Armory builder, part 2: gun prefabs (GUN_<id>, canonical space: +Z barrel, +Y up, origin = right-hand grip)
// with GunModel markers, every attachment of the weapon packs as AttachmentData, and the WeaponData assets.
public static class ArmoryGuns
{
    public const string Store = "Assets/ThirdParty/StoreUsed";
    public const string AR3 = Store + "/Low Poly AR Weapon Pack 3";
    public const string SG2 = Store + "/Low Poly ShotGun Weapon Pack 2";
    public const string MW1 = Store + "/Low Poly Weapon Pack 4_MW_1";
    public const string SV1 = Store + "/Low Poly Weapon Series V 1";
    public static readonly string[] Packs = { AR3, SG2, MW1, SV1 };
    public const string GunDir = "Assets/_Project/Prefabs/Guns";
    public const string AttDir = "Assets/_Project/Data/Attachments";
    public const string DataDir = "Assets/_Project/Data";
    const string Sk = ArmorySoldiers.Src + "/Guns";

    // ------------------------------------------------------------------ roster
    public class Def
    {
        public string id, display, asset;             // asset = WeaponData asset name
        public WeaponClass cls; public FireMode mode;
        public string basePath, presetPath;           // store guns
        public bool sketch; public string fbx; public float len;
        public float uGrip, uFore, uSight, uEject, uMag, fixPitch; public bool scope, holo; public string[] hide; public string magPart, scopePart;
        public float[] st;   // damage, rpm, mag, reload, hip, ads, move, recoilScale, falloffStart, falloffEnd, adsFov, adsTime, pellets, head
        public bool allowMag, allowStock, allowOptic = true, keepStats, revolver;
    }

    static Def S(string id, string display, WeaponClass c, FireMode m, string pack, string sub, string preSub, float[] st, bool mag = false, bool stock = false)
    {
        string b = pack + "/Prefabs/" + sub + "/" + id + ".prefab";
        string pre = preSub == null ? null : pack + "/Prefabs/" + sub + "/" + preSub + "/" + id + "_PreSet.prefab";
        return new Def { id = id, display = display, asset = "WD_" + id, cls = c, mode = m, basePath = b, presetPath = pre, st = st, allowMag = mag, allowStock = stock };
    }

    public static List<Def> Roster()
    {
        var A = WeaponClass.AR; var auto = FireMode.Auto; var semi = FireMode.Semi; var bolt = FireMode.Bolt;
        var l = new List<Def>
        {
            // ---- existing weapons (stats kept) on the realistic models
            new Def { id = "M4", asset = "WD_AR_M4", cls = A, mode = auto, sketch = true, fbx = Sk + "/M4/source/m4_commando.fbx", len = 0.78f,
                      uGrip = 0.37f, uFore = 0.66f, uSight = 0.43f, uEject = 0.47f, uMag = 0.47f, scope = true, holo = true, hide = new[] { "mag", "mag4" }, magPart = "mag1", keepStats = true },   // EOTech on the flat-top rail: an optic replaces it (GunRails)
            new Def { id = "M249", asset = "WD_LMG_M249", cls = WeaponClass.LMG, mode = auto, sketch = true, fbx = Sk + "/m249/source/model.fbx", len = 1.04f,
                      uGrip = 0.33f, uFore = 0.7f, uSight = 0.42f, uEject = 0.42f, uMag = 0.42f, scope = true, hide = new[] { "m249_diy_mod_2" }, fixPitch = 10.5f, keepStats = true, allowOptic = false },   // EOTech + inline magnifier on the model: aimed through the magnifier
            new Def { id = "AR_X", display = "Harrier DMR", asset = "WD_MR_SKS", cls = WeaponClass.MR, mode = semi, keepStats = true },
            new Def { id = "Kar98", asset = "WD_OR_Kar98", cls = WeaponClass.OldRifle, mode = bolt, sketch = true, fbx = Sk + "/Kar98/source/Kar98.fbx", len = 1.11f,
                      uGrip = 0.27f, uFore = 0.55f, uSight = 0.46f, uEject = 0.4f, uMag = 0.37f, keepStats = true, allowOptic = false },   // iron sights (no scope on the model)
            new Def { id = "S1897", display = "M1897 Trench", asset = "WD_SG_S686", cls = WeaponClass.Shotgun, mode = bolt, sketch = true, fbx = Sk + "/S1897/source/Shotgun.fbx", len = 1.0f,
                      uGrip = 0.3f, uFore = 0.62f, uSight = 0.42f, uEject = 0.45f, uMag = 0.5f, keepStats = true, allowOptic = false },
            new Def { id = "MP5", asset = "WD_SMG_MP5", cls = WeaponClass.SMG, mode = auto, sketch = true, fbx = Sk + "/MP5/MP5_glb.fbx", len = 0.68f,
                      uGrip = 0.49f, uFore = 0.86f, uSight = 0.43f, uEject = 0.55f, uMag = 0.6f, keepStats = true },   // its own mini red dot on a top rail (GunRails)
            new Def { id = "AWM", asset = "WD_SR_AWM", cls = WeaponClass.SR, mode = bolt, sketch = true, fbx = Sk + "/AWM/source/AWM.fbx", len = 1.2f,
                      uGrip = 0.3f, uFore = 0.56f, uSight = 0.4f, uEject = 0.45f, uMag = 0.4f, scope = true, keepStats = true, allowOptic = false },
            new Def { id = "Colt1911", asset = "WD_PT_M1911", cls = WeaponClass.Pistol, mode = semi, sketch = true, fbx = Sk + "/Colt1911/source/Colt1911_LP.fbx", len = 0.216f,
                      uGrip = 0.24f, uFore = 0.24f, uSight = 0.12f, uEject = 0.55f, uMag = 0.2f, keepStats = true, allowOptic = false },
        };
        //                                                                                                                dmg   rpm  mag  rel  hip  ads  move rec  fs   fe   fov  adsT pel head
        l.Add(S("AR_L", "VK-12", A, auto, AR3, "Weapons", "AR_PreSet", new float[] { 28, 680, 30, 2.4f, 2.6f, 0.18f, 1.5f, 1.05f, 35, 90, 50, 0.21f, 1, 2 }, true, true));
        l.Add(S("AR_M", "Kestrel C8", A, auto, AR3, "Weapons", "AR_PreSet", new float[] { 25, 760, 30, 2.2f, 2.4f, 0.16f, 1.4f, 0.95f, 32, 85, 50, 0.19f, 1, 2 }, true, true));
        l.Add(S("AR_N", "Bulwark LSW", WeaponClass.LMG, auto, AR3, "Weapons", "AR_PreSet", new float[] { 27, 640, 75, 4.6f, 3.4f, 0.22f, 2.2f, 1.0f, 38, 95, 52, 0.3f, 1, 2 }));
        l.Add(S("AR_O", "Talon Bullpup", A, auto, AR3, "Weapons", "AR_PreSet", new float[] { 26, 800, 30, 2.6f, 2.3f, 0.17f, 1.3f, 1.0f, 32, 85, 50, 0.2f, 1, 2 }));
        l.Add(S("AR_P", "Wasp PDW", WeaponClass.SMG, auto, AR3, "Weapons", "AR_PreSet", new float[] { 20, 920, 35, 1.9f, 2.0f, 0.2f, 0.9f, 0.8f, 18, 45, 56, 0.16f, 1, 1.8f }, true, true));
        l.Add(S("AR_T", "Ranger MK2", WeaponClass.MR, semi, MW1, "Weapons", "Weapons_PreSet", new float[] { 46, 340, 15, 2.5f, 3.0f, 0.08f, 2.0f, 1.4f, 55, 130, 40, 0.24f, 1, 2.2f }, true, true));
        l.Add(S("AR_U", "Strix AR", A, auto, MW1, "Weapons", "Weapons_PreSet", new float[] { 24, 820, 30, 2.1f, 2.3f, 0.17f, 1.3f, 0.9f, 30, 80, 50, 0.18f, 1, 2 }, true, true));
        l.Add(S("AR_W", "Grizzly BR", A, auto, SV1, "New/Weapons", "Weapon_PreSet", new float[] { 34, 560, 20, 2.5f, 2.8f, 0.15f, 1.7f, 1.25f, 42, 110, 48, 0.23f, 1, 2 }, true, true));
        l.Add(S("Recon_P", "Longbow SR", WeaponClass.SR, bolt, MW1, "Weapons", "Weapons_PreSet", new float[] { 105, 42, 5, 3.4f, 6f, 0.02f, 4f, 1.8f, 90, 250, 20, 0.34f, 1, 2.5f }));
        l.Add(S("SMG_P", "Viper SMG", WeaponClass.SMG, auto, MW1, "Weapons", "Weapons_PreSet", new float[] { 22, 860, 30, 2.0f, 2.1f, 0.22f, 0.9f, 0.85f, 20, 50, 56, 0.16f, 1, 1.8f }, false, true));
        l.Add(S("ShotGun_F", "Breacher 12", WeaponClass.Shotgun, bolt, SG2, "Weapons", null, new float[] { 15, 72, 6, 3.6f, 5.5f, 3.2f, 1.5f, 1.4f, 10, 30, 58, 0.22f, 9, 1.5f }));
        l.Add(S("ShotGun_G", "Hound SG", WeaponClass.Shotgun, bolt, SG2, "Weapons", null, new float[] { 17, 66, 5, 3.4f, 5.8f, 3.4f, 1.5f, 1.5f, 11, 32, 58, 0.22f, 8, 1.5f }));
        l.Add(S("ShotGun_H", "Riot-9", WeaponClass.Shotgun, semi, SG2, "Weapons", null, new float[] { 13, 190, 7, 3.8f, 5.0f, 3.0f, 1.4f, 1.3f, 9, 28, 58, 0.22f, 9, 1.5f }));
        l.Add(S("ShotGun_I", "Maul Auto", WeaponClass.Shotgun, auto, SG2, "Weapons", null, new float[] { 12, 300, 8, 3.2f, 5.4f, 3.4f, 1.6f, 1.25f, 8, 26, 58, 0.24f, 8, 1.5f }));
        l.Add(S("ShotGun_J", "Warden Pump", WeaponClass.Shotgun, bolt, SG2, "Weapons", null, new float[] { 16, 70, 7, 3.8f, 5.6f, 3.2f, 1.5f, 1.45f, 10, 30, 58, 0.22f, 9, 1.5f }));
        l.Add(S("ShotGun_P", "Tracker SPAS", WeaponClass.Shotgun, semi, SV1, "New/Weapons", "Weapon_PreSet", new float[] { 14, 160, 8, 3.6f, 5.2f, 3.0f, 1.5f, 1.3f, 10, 30, 58, 0.23f, 9, 1.5f }));
        l.Add(S("Launcher_G", "Thumper GL", WeaponClass.Launcher, semi, SV1, "New/Weapons", "Weapon_PreSet", new float[] { 30, 55, 6, 4.2f, 2.0f, 0.5f, 1.5f, 1.6f, 20, 60, 50, 0.3f, 1, 1 }));
        l.Add(S("Pistol_P", "P-22", WeaponClass.Pistol, semi, MW1, "Weapons", "Weapons_PreSet", new float[] { 26, 420, 15, 1.5f, 1.8f, 0.3f, 1.0f, 0.8f, 15, 40, 60, 0.15f, 1, 2 }));
        var rev = S("Pistol_R", "Kodiak .45", WeaponClass.Pistol, semi, SV1, "New/Weapons", "Weapon_PreSet", new float[] { 50, 170, 6, 2.6f, 2.4f, 0.25f, 1.2f, 1.5f, 20, 50, 58, 0.17f, 1, 2 });
        rev.revolver = true; rev.allowOptic = false;
        l.Add(rev);
        // AR_X is an existing asset with a store model
        var x = l.First(d => d.id == "AR_X");
        x.basePath = SV1 + "/Prefabs/New/Weapons/AR_X.prefab"; x.presetPath = SV1 + "/Prefabs/New/Weapons/Weapon_PreSet/AR_X_PreSet.prefab"; x.allowMag = true; x.allowStock = true;
        return l;
    }

    // ------------------------------------------------------------------ attachments
    static string Pretty(string n)
    {
        foreach (var p in new[] { "Muzzle_Pistol_", "Muzzle_ShotGun_", "Muzzle_Recon_", "Muzzle_", "Optic_Pistol_", "Optic_Recon_", "Optic_", "Laser_Pistol_", "Light_Pistol_" })
            if (n.StartsWith(p)) { n = n.Substring(p.Length); break; }
        n = n.Replace("_Right", "").Replace("_Left", "").Replace("Suppresor", "Suppressor").Replace("Shoke", "Choke").Replace("_Sand", " (Sand)").Replace('_', ' ');
        return n.Trim();
    }

    public static bool Classify(string n, out AttachSlot slot, out string fits)
    {
        slot = AttachSlot.Optic; fits = "Rifle";
        if (n.Contains("Lens") || n.StartsWith("Optic_Back") || n.StartsWith("Optic_Front") || n.Contains("PreSet")) return false;
        if (n.StartsWith("Optic_Pistol_")) { fits = "Pistol"; return true; }
        if (n.StartsWith("Optic_Recon_")) { fits = "Rifle,Launcher"; return true; }
        if (n.StartsWith("WWII_Optic")) { fits = "Rifle"; return true; }
        if (n.StartsWith("Optic_")) { fits = "Rifle,Shotgun,Launcher"; return true; }
        slot = AttachSlot.Muzzle;
        if (n.StartsWith("Muzzle_Pistol")) { fits = "Pistol"; return true; }
        if (n.StartsWith("Muzzle_ShotGun")) { fits = "Shotgun"; return true; }
        if (n.StartsWith("Muzzle_Recon")) { fits = "Rifle,Launcher"; return true; }
        if (n.StartsWith("Muzzle_")) { fits = "Rifle"; return true; }
        slot = AttachSlot.Underbarrel;
        if (n.StartsWith("ForwardGrip_")) { fits = "Rifle,Shotgun"; return true; }
        if (n.StartsWith("Bipod_") || (n.StartsWith("GrenadeLauncher_") && !n.StartsWith("GrenadeLauncher_C"))) { fits = "Rifle"; return true; }
        slot = AttachSlot.Laser;
        if (n.StartsWith("Laser_Pistol_") || n.StartsWith("Light_Pistol_")) { fits = "Pistol"; return true; }
        if (n.StartsWith("Laser_") && n.EndsWith("_Right")) { fits = "Rifle,Shotgun"; return true; }
        slot = AttachSlot.Light;
        if (n.StartsWith("Light_") && n.EndsWith("_Left")) { fits = "Rifle,Shotgun"; return true; }
        slot = AttachSlot.Mag;
        if (n.StartsWith("Mag_") || n.StartsWith("MagKit_")) { fits = "Rifle"; return true; }
        slot = AttachSlot.Stock;
        if (n.StartsWith("Stock_")) { fits = "Rifle"; return true; }
        return false;
    }

    static Bounds LocalBounds(GameObject prefab, out Bounds lens, out bool hasLens)
    {
        var inst = Object.Instantiate(prefab);
        inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
        var b = ArmorySoldiers.WorldBounds(inst);
        lens = new Bounds(); hasLens = false;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            bool isLens = r.name.Contains("Lens") || r.sharedMaterials.Any(m => m != null && m.name.Contains("Lens"));
            if (!isLens) continue;
            if (!hasLens) { lens = r.bounds; hasLens = true; } else lens.Encapsulate(r.bounds);
        }
        Object.DestroyImmediate(inst);
        return b;
    }

    public static Dictionary<string, AttachmentData> BuildAttachments()
    {
        Directory.CreateDirectory(AttDir);
        var found = new Dictionary<string, string>();
        foreach (var g in AssetDatabase.FindAssets("t:Prefab", Packs))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (p.Contains("/Weapons/") || p.Contains("PreSet")) continue;
            string n = Path.GetFileNameWithoutExtension(p);
            if (!Classify(n, out _, out _)) continue;
            if (!found.ContainsKey(n) || (found[n].Contains("/Previous/") && !p.Contains("/Previous/"))) found[n] = p;
        }
        var res = new Dictionary<string, AttachmentData>();
        foreach (var kv in found.OrderBy(k => k.Key))
        {
            string n = kv.Key;
            Classify(n, out var slot, out var fits);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(kv.Value);
            if (prefab == null) continue;
            string ap = AttDir + "/AT_" + n + ".asset";
            var a = AssetDatabase.LoadAssetAtPath<AttachmentData>(ap);
            if (a == null) { a = ScriptableObject.CreateInstance<AttachmentData>(); AssetDatabase.CreateAsset(a, ap); }
            a.slot = slot; a.prefab = prefab; a.fits = fits; a.anchor = Vector3.zero; a.eye = Vector3.zero;
            a.hipSpread = a.adsSpread = a.moveSpread = a.recoil = a.adsTime = a.range = a.reload = 1f;
            a.magBonus = 0; a.zoom = 0f; a.reticle = 0; a.lensRadius = 0f; a.suppressed = a.hidesFlash = a.bipod = a.laserBeam = a.flashlight = false;
            var b = LocalBounds(prefab, out var lens, out bool hasLens);
            float L = b.size.z;
            string label = Pretty(n);
            int h = Mathf.Abs(n.GetHashCode());
            float jitter = (h % 7) / 100f;   // small per-item differences so every part feels a bit different
            switch (slot)
            {
                case AttachSlot.Optic:
                    a.eye = hasLens ? new Vector3(0f, lens.center.y, lens.center.z) : new Vector3(0f, b.min.y + b.size.y * 0.85f, b.center.z);
                    bool iron = !hasLens || n == "Optic_AA" || n == "Optic_AB" || n == "Optic_AC" || n == "Optic_G" || n == "Optic_G_2";
                    if (n.StartsWith("Optic_Recon_") || (L > 0.2f && !iron)) { a.zoom = Mathf.Lerp(26f, 14f, Mathf.InverseLerp(0.2f, 0.36f, L)); a.adsTime = 1.18f; a.adsSpread = 0.75f; a.moveSpread = 1.1f; a.reticle = 3; label = "Scope " + label; }
                    else if (L > 0.13f && !iron) { a.zoom = 32f; a.adsTime = 1.1f; a.adsSpread = 0.85f; a.reticle = 3; label = "Magnified " + label; }
                    else if (L > 0.085f && hasLens) { a.zoom = 44f; a.adsTime = 1.03f; a.adsSpread = 0.92f; a.reticle = 2; label = "Holo " + label; }
                    else if (iron) { a.adsTime = 0.97f; label = "Iron " + label; }
                    else { a.adsTime = 0.98f; a.adsSpread = 0.95f; a.reticle = 1; label = "Red Dot " + label; }
                    if (fits == "Pistol") { a.zoom = 0f; a.adsSpread = 0.85f; a.adsTime = 1.02f; a.reticle = 1; label = "Pistol Dot " + Pretty(n); }
                    // scopes: eye on the rear lens so the camera never ends up inside the tube while aiming in
                    if (a.reticle == 3 && hasLens) a.eye = new Vector3(0f, lens.center.y, lens.min.z);
                    if (hasLens) a.lensRadius = Mathf.Min(lens.size.x, lens.size.y) * 0.5f * 0.92f;
                    break;
                case AttachSlot.Muzzle:
                    if (n.Contains("Suppres")) { a.suppressed = true; a.hidesFlash = true; a.range = 0.9f - jitter; a.recoil = 0.92f; a.adsTime = 1.04f + L * 0.2f; label = "Suppressor " + label.Replace("Suppressor", "").Trim(); }
                    else if (n.Contains("Brake")) { a.recoil = 0.84f - jitter; a.hipSpread = 1.05f; label = "Muzzle Brake " + label.Replace("Brake", "").Trim(); }
                    else if (n.Contains("Flash Hider")) { a.hidesFlash = true; a.recoil = 0.95f - jitter * 0.5f; label = "Flash Hider " + label.Replace("Flash Hider", "").Trim(); }
                    else if (n.Contains("Shoke") || n.Contains("Choke")) { a.hipSpread = 0.72f - jitter; a.adsSpread = 0.75f; a.range = 1.18f; label = "Choke " + label.Replace("Choke", "").Trim(); }
                    else { a.recoil = 0.9f - jitter; a.moveSpread = 0.95f; label = "Compensator " + label.Replace("Device", "").Trim(); }
                    break;
                case AttachSlot.Underbarrel:
                    a.anchor = new Vector3(0f, b.max.y, 0f);   // its top sits on the rail
                    if (n.StartsWith("Bipod_")) { a.bipod = true; a.adsTime = 1.1f; a.moveSpread = 1.1f; label = "Bipod " + n.Substring(6); }
                    else if (n.StartsWith("GrenadeLauncher_")) { a.adsTime = 1.15f; a.recoil = 0.9f; a.hipSpread = 1.05f; label = "Launcher Rail " + Pretty(n.Substring(16)); }
                    else { float sz = Mathf.InverseLerp(0.03f, 0.1f, b.size.y); a.recoil = Mathf.Lerp(0.93f, 0.85f, sz) - jitter * 0.3f; a.hipSpread = Mathf.Lerp(0.95f, 0.9f, sz); a.adsTime = Mathf.Lerp(1.0f, 1.05f, sz); label = "Grip " + n.Substring(12).Replace('_', ' '); }
                    break;
                case AttachSlot.Laser:
                    bool torch = n.StartsWith("Light_Pistol_");
                    a.laserBeam = !torch; a.flashlight = torch;
                    a.hipSpread = torch ? 0.95f : 0.72f - jitter; a.adsTime = 1.01f;
                    label = (torch ? "Pistol Light " : n.StartsWith("Laser_Pistol_") ? "Pistol Laser " : "Laser ") + label.Replace("Laser", "").Trim();
                    break;
                case AttachSlot.Light:
                    a.flashlight = true; a.hipSpread = 0.96f; label = "Flashlight " + label.Replace("Light", "").Trim();
                    break;
                case AttachSlot.Mag:
                    if (n.StartsWith("MagKit_")) { a.reload = 0.78f; a.adsTime = 1.04f; label = "Dual Mag " + n.Substring(7); }
                    else { int tier = n.Contains("_C") ? 2 : n.Contains("_B") ? 1 : 0; a.magBonus = 10 + tier * 5; a.reload = 1.08f + tier * 0.05f; a.adsTime = 1.03f + tier * 0.02f; label = "Extended Mag " + label.Replace("Mag", "").Trim(); }
                    break;
                case AttachSlot.Stock:
                    float lg = Mathf.InverseLerp(0.15f, 0.35f, b.size.z);
                    a.recoil = Mathf.Lerp(0.95f, 0.86f, lg); a.adsTime = Mathf.Lerp(0.95f, 1.05f, lg); a.moveSpread = Mathf.Lerp(0.92f, 1f, lg);
                    label = (lg > 0.5f ? "Heavy Stock " : "Light Stock ") + label.Replace("Stock", "").Trim();
                    break;
            }
            a.displayName = label.Replace("  ", " ").Trim();
            EditorUtility.SetDirty(a);
            res[n] = a;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] attachments: {res.Count}");
        return res;
    }

    // ------------------------------------------------------------------ store guns
    static Dictionary<string, Transform> Parts(Transform model, string id)
    {
        var res = new Dictionary<string, Transform>();
        string pre = id.Replace(" ", "") + "_";
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.Replace(" ", "");
            if (!n.StartsWith(pre)) continue;
            string k = n.Substring(pre.Length);
            if (!res.ContainsKey(k)) res[k] = t;
        }
        return res;
    }

    static Bounds PartBounds(Transform part, Transform root)
    {
        var b = new Bounds(root.InverseTransformPoint(part.position), Vector3.zero); bool any = false;
        foreach (var r in part.GetComponentsInChildren<Renderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = root.InverseTransformPoint(r.transform.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    static Transform Marker(Transform root, string name, Vector3 p)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        t.localPosition = p; t.localRotation = Quaternion.identity;
        return t;
    }

    class Preset { public Dictionary<AttachSlot, (string name, Vector3 pos)> mods = new Dictionary<AttachSlot, (string, Vector3)>(); public Dictionary<string, Vector3> rails = new Dictionary<string, Vector3>(); }

    static Preset ReadPreset(string path, string id)
    {
        var pr = new Preset();
        if (string.IsNullOrEmpty(path)) return pr;
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (pf == null) { Debug.LogWarning("[Armory] preset missing " + path); return pr; }
        var inst = Object.Instantiate(pf);
        inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
        {
            if (t == inst.transform) continue;
            string n = t.name.Replace("(Clone)", "").Trim();
            int sp = n.IndexOf(" (");
            if (sp > 0) n = n.Substring(0, sp);
            Vector3 p = inst.transform.InverseTransformPoint(t.position);
            if (n.StartsWith("Rail_A_")) { pr.rails[n] = p; continue; }
            if (n.StartsWith("Light_") && !n.StartsWith("Light_Pistol") && n.EndsWith("_Right")) { pr.mods[AttachSlot.Light] = (n.Replace("_Right", "_Left"), new Vector3(-p.x, p.y, p.z)); continue; }
            if (!Classify(n, out var slot, out _)) continue;
            if (!pr.mods.ContainsKey(slot)) pr.mods[slot] = (n, p);
        }
        // a preset with a right-side light and no laser: the laser goes where the light was
        Object.DestroyImmediate(inst);
        return pr;
    }

    static GameObject BuildStoreGun(Def d, Dictionary<string, AttachmentData> atts, out string[] defaults)
    {
        defaults = new string[0];
        var basePf = AssetDatabase.LoadAssetAtPath<GameObject>(d.basePath);
        if (basePf == null) { Debug.LogError("[Armory] gun prefab missing " + d.basePath); return null; }
        var root = new GameObject("GUN_" + d.id);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(basePf);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity; model.transform.localScale = Vector3.one;
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var parts = Parts(model.transform, d.id);
        var all = ArmoryInspect.Bounds(model.transform, out _);
        Transform P(string k) => parts.TryGetValue(k, out var t) ? t : null;
        bool pistol = d.cls == WeaponClass.Pistol;

        var barrel = P("Barrel");
        float bore = barrel != null ? barrel.localPosition.y : all.center.y + all.extents.y * 0.4f;
        float muzzleZ = barrel != null ? PartBounds(barrel, root.transform).max.z : all.max.z;
        var pre = ReadPreset(d.presetPath, d.id);
        if (pre.mods.TryGetValue(AttachSlot.Muzzle, out var pm)) { bore = pm.pos.y; muzzleZ = pm.pos.z; }

        var gm = root.AddComponent<GunModel>();
        // grip (right hand)
        Vector3 grip;
        var gp = P("Grip");
        if (gp != null) { var gb = PartBounds(gp, root.transform); grip = new Vector3(0f, gb.max.y - 0.05f, gb.max.z - 0.3f * gb.size.z); }
        else
        {
            var trg = P("Trigger");
            Vector3 tp = trg != null ? trg.localPosition : new Vector3(0f, 0f, 0f);
            grip = new Vector3(0f, tp.y - 0.03f, tp.z - 0.05f);
        }
        if (d.revolver) grip = new Vector3(0f, -0.035f, -0.045f);
        // fore grip (left hand): under the hand guard / pump
        Vector3 fore;
        var guard = P("BarrelGuard") ?? P("Pump") ?? P("BarrelGuard_Part");
        if (pistol) fore = grip + new Vector3(0f, -0.015f, 0.0f);
        else if (guard != null) { var bb = PartBounds(guard, root.transform); fore = new Vector3(0f, bb.min.y + 0.005f, Mathf.Lerp(bb.min.z, bb.max.z, 0.42f)); }
        else if (barrel != null) { var bb = PartBounds(barrel, root.transform); fore = new Vector3(0f, bb.min.y - 0.01f, Mathf.Lerp(bb.min.z, bb.max.z, 0.35f)); }
        else fore = new Vector3(0f, bore - 0.04f, grip.z + all.size.z * 0.35f);
        // iron sight eye point
        var sightPart = P("Sight") ?? P("Sight_Back");
        Vector3 sight;
        if (sightPart != null)
        {
            var sb = PartBounds(sightPart, root.transform);
            sight = new Vector3(0f, sb.max.y - 0.008f, sb.center.z);
            if (!pistol)
            {
                // the line of sight runs over the tip of the front post (works for notch and aperture rear sights):
                // never above the rear sight's top, never far into it
                var pv = PartVerts(sightPart, root.transform);
                bool both = sb.size.z > 0.2f;      // one mesh with the rear sight and the front post
                float rearTop = float.MinValue, rearZ = 0f, front = float.MinValue; int rn = 0;
                foreach (var v in pv) if (v.z < sb.min.z + 0.05f) { rearTop = Mathf.Max(rearTop, v.y); rearZ += v.z; rn++; }
                if (both) { foreach (var v in pv) if (v.z > sb.max.z - 0.06f) front = Mathf.Max(front, v.y); }
                else
                {
                    float len = muzzleZ - all.min.z;
                    foreach (var v in Verts(root.transform, new string[0])) if (v.z > muzzleZ - 0.12f * len && v.z < muzzleZ - 0.005f && Mathf.Abs(v.x) < 0.02f) front = Mathf.Max(front, v.y);
                }
                if (rn > 0 && front > float.MinValue)
                {
                    float y = Mathf.Clamp(front - 0.002f, rearTop - 0.03f, rearTop - 0.004f);
                    Debug.Log($"[Armory] {d.id} sight line: rear top {rearTop:F3} front top {front:F3} -> {y:F3} (was {sight.y:F3})");
                    sight.y = y;
                    if (both) sight.z = rearZ / rn;
                }
            }
        }
        else { var rail = P("Rail") ?? P("Receiver_Up") ?? P("Receiver"); var rb = rail != null ? PartBounds(rail, root.transform) : all; sight = new Vector3(0f, rb.max.y + (pistol ? 0.004f : 0.012f), rb.center.z - rb.extents.z * 0.5f); }
        // stock / shoulder
        var stockPart = P("Stock");
        Vector3 stock;
        if (stockPart != null) { var sb = PartBounds(stockPart, root.transform); stock = new Vector3(0f, Mathf.Lerp(sb.min.y, sb.max.y, 0.6f), Mathf.Min(sb.min.z, all.min.z) + 0.01f); }
        else stock = new Vector3(0f, bore - 0.02f, all.min.z + 0.01f);
        // ejection port
        var ej = P("EjectionPort") ?? P("Bolt");
        Vector3 eject = ej != null ? new Vector3(Mathf.Max(0.02f, PartBounds(ej, root.transform).max.x), bore - 0.005f, PartBounds(ej, root.transform).center.z) : new Vector3(0.025f, bore, grip.z + 0.1f);

        gm.grip = Marker(root.transform, "Grip", grip);
        gm.foregrip = Marker(root.transform, "ForeGrip", fore);
        gm.muzzle = Marker(root.transform, "Muzzle", new Vector3(0f, bore, muzzleZ));
        gm.sight = Marker(root.transform, "Sight", sight);
        gm.stock = pistol ? null : Marker(root.transform, "Stock", stock);
        gm.ejection = Marker(root.transform, "Ejection", eject);
        gm.length = muzzleZ - (pistol ? all.min.z : stock.z);

        // magazine: a marker at the mag part's pivot, the mag mesh under it (drops out in the reload)
        var magPart = P("Mag");
        if (magPart != null)
        {
            gm.mag = Marker(root.transform, "Mag", root.transform.InverseTransformPoint(magPart.position));
            magPart.SetParent(gm.mag, true);
            gm.magParts = magPart.GetComponentsInChildren<Renderer>(true);
        }
        if (stockPart != null && d.allowStock)
        {
            gm.stockMount = Marker(root.transform, "StockMount", root.transform.InverseTransformPoint(stockPart.position));
            gm.stockParts = stockPart.GetComponentsInChildren<Renderer>(true);
        }
        gm.allowMag = d.allowMag && gm.mag != null;
        gm.allowStock = d.allowStock && gm.stockMount != null;
        gm.ironSights = parts.Where(kv => (kv.Key == "Sight" || kv.Key == "Sight_Back" || kv.Key == "Sight_Front") && PartBounds(kv.Value, root.transform).size.z < 0.1f).SelectMany(kv => kv.Value.GetComponentsInChildren<Renderer>(true)).ToArray();

        // attachment mounts: the pack's own preset positions where there are some
        var railTop = P("Rail") ?? P("Receiver_Up") ?? P("Receiver");
        var rtb = railTop != null ? PartBounds(railTop, root.transform) : all;
        Vector3 optic = pre.mods.TryGetValue(AttachSlot.Optic, out var po) && po.pos.y > all.max.y * 0.5f ? po.pos : new Vector3(0f, rtb.max.y, rtb.center.z);
        gm.allowOptic = d.allowOptic;
        gm.opticMount = Marker(root.transform, "OpticMount", optic);
        bool shotgunNoPreset = d.cls == WeaponClass.Shotgun && string.IsNullOrEmpty(d.presetPath);
        if (!pistol && d.cls != WeaponClass.Launcher && !shotgunNoPreset)
        {
            Vector3 under;
            if (pre.rails.TryGetValue("Rail_A_Down", out var rd)) under = new Vector3(0f, rd.y - 0.01f, rd.z);
            else if (pre.mods.TryGetValue(AttachSlot.Underbarrel, out var pu) && (pu.name.StartsWith("ForwardGrip") || pu.name.StartsWith("Bipod"))) under = pu.pos;
            else under = new Vector3(0f, fore.y, fore.z);
            gm.underMount = Marker(root.transform, "UnderMount", under);
        }
        var gb2 = guard != null ? PartBounds(guard, root.transform) : all;
        Vector3 side;
        if (pre.mods.TryGetValue(AttachSlot.Laser, out var pl)) side = pl.pos;
        else if (pre.mods.TryGetValue(AttachSlot.Light, out var pl2)) side = new Vector3(-pl2.pos.x, pl2.pos.y, pl2.pos.z);
        else if (pistol) side = new Vector3(0f, grip.y + 0.02f, barrel != null ? PartBounds(barrel, root.transform).center.z : grip.z + 0.08f);
        else side = new Vector3(gb2.max.x + 0.004f, Mathf.Lerp(gb2.min.y, gb2.max.y, 0.5f), Mathf.Lerp(gb2.min.z, gb2.max.z, 0.55f));
        gm.sideMount = Marker(root.transform, "SideMount", side);
        if (!pistol && d.cls != WeaponClass.Launcher)
        {
            Vector3 light = pre.mods.TryGetValue(AttachSlot.Light, out var pli) ? pli.pos : new Vector3(-side.x, side.y, side.z);
            gm.lightMount = Marker(root.transform, "LightMount", light);
        }
        if (d.cls == WeaponClass.Launcher) gm.sideMount = null;

        // rail plates fitted together with an attachment (from the presets)
        foreach (var r in pre.rails)
        {
            var rp = FindPack(r.Key);
            if (rp == null) continue;
            if (r.Key.EndsWith("_Down")) { gm.underRail = rp; gm.underRailPos = r.Value; }
            else if (r.Key.EndsWith("_Right")) { gm.sideRail = rp; gm.sideRailPos = r.Value; var lp = FindPack("Rail_A_Left"); if (lp != null && gm.lightRail == null) { gm.lightRail = lp; gm.lightRailPos = new Vector3(-r.Value.x, r.Value.y, r.Value.z); } }
            else if (r.Key.EndsWith("_Left")) { gm.lightRail = rp; gm.lightRailPos = r.Value; }
        }

        // shift so the grip is the origin (canonical space)
        Vector3 shift = -grip;
        foreach (Transform c in root.transform) c.localPosition += shift;
        gm.underRailPos += shift; gm.sideRailPos += shift; gm.lightRailPos += shift;

        // the preset's attachments become the gun's default build
        var def = new List<string>();
        foreach (var kv in pre.mods)
        {
            if (kv.Key == AttachSlot.Optic && !(kv.Value.pos.y > all.max.y * 0.5f)) continue;
            if (atts.TryGetValue(kv.Value.name, out var a) && gm.Allows(a.slot)) def.Add(a.name);
        }
        defaults = def.ToArray();
        return root;
    }

    static readonly Dictionary<string, GameObject> _packCache = new Dictionary<string, GameObject>();
    public static GameObject FindPack(string name)
    {
        if (_packCache.TryGetValue(name, out var g) && g != null) return g;
        foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab", Packs))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(p) == name) { g = AssetDatabase.LoadAssetAtPath<GameObject>(p); _packCache[name] = g; return g; }
        }
        return null;
    }

    // ------------------------------------------------------------------ sketchfab guns (single meshes, arbitrary axes and units)
    static List<Vector3> PartVerts(Transform part, Transform root)
    {
        var res = new List<Vector3>();
        foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var mx = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) res.Add(mx.MultiplyPoint3x4(v));
        }
        return res;
    }

    static List<Vector3> Verts(Transform root, ICollection<string> skip)
    {
        var res = new List<Vector3>();
        void Add(Mesh m, Transform t)
        {
            if (m == null) return;
            var vs = m.vertices;
            int step = Mathf.Max(1, vs.Length / 40000);
            var mx = root.worldToLocalMatrix * t.localToWorldMatrix;
            for (int i = 0; i < vs.Length; i += step) res.Add(mx.MultiplyPoint3x4(vs[i]));
        }
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (!skip.Contains(mf.name)) Add(mf.sharedMesh, mf.transform);
        foreach (var sm in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (!skip.Contains(sm.name)) Add(sm.sharedMesh, sm.transform);
        return res;
    }

    static void Slice(List<Vector3> vs, int axis, float from, float to, int hAxis, out float min, out float max, out float cx, int xAxis = -1)
    {
        min = float.MaxValue; max = float.MinValue; float sx = 0; int n = 0;
        foreach (var v in vs)
        {
            if (v[axis] < from || v[axis] > to) continue;
            min = Mathf.Min(min, v[hAxis]); max = Mathf.Max(max, v[hAxis]);
            if (xAxis >= 0) sx += v[xAxis];
            n++;
        }
        cx = n > 0 ? sx / n : 0f;
        if (n == 0) { min = max = 0f; }
    }

    static Material SkMat(string id, string matName)
    {
        string d = Sk;
        switch (id)
        {
            case "AWM": return ArmoryMat.Lit("GUN_AWM", ArmoryMat.FindTex(d + "/AWM/textures", "BaseColor"), ArmoryMat.FindTex(d + "/AWM/textures", "Normal"), ArmoryMat.FindTex(d + "/AWM/textures", "Metallic"), ArmoryMat.FindTex(d + "/AWM/textures", "Roughness"), null, null);
            case "Colt1911": return ArmoryMat.Lit("GUN_Colt1911", ArmoryMat.FindTex(d + "/Colt1911/textures", "BaseColor"), ArmoryMat.FindTex(d + "/Colt1911/textures", "Normal"), ArmoryMat.FindTex(d + "/Colt1911/textures", "Metallic"), ArmoryMat.FindTex(d + "/Colt1911/textures", "Roughness"), ArmoryMat.FindTex(d + "/Colt1911/textures", "ambient_occlusion"), null);
            case "Kar98": return ArmoryMat.Lit("GUN_Kar98", ArmoryMat.FindTex(d + "/Kar98/textures", "Object019"), null, null, null, null, null, Color.white, 0.35f);
            case "M249": return ArmoryMat.Lit("GUN_M249", ArmoryMat.FindTex(d + "/m249/textures", "albedo"), ArmoryMat.FindTex(d + "/m249/textures", "normal"), ArmoryMat.FindTex(d + "/m249/textures", "metallic"), ArmoryMat.FindTex(d + "/m249/textures", "roughness"), ArmoryMat.FindTex(d + "/m249/textures", "diy_ao"), null);
            case "MP5": return ArmoryMat.LitGltf("GUN_MP5", ArmoryMat.FindTex(d + "/MP5/textures", "Image_0"), ArmoryMat.FindTex(d + "/MP5/textures", "Image_1"), ArmoryMat.FindTex(d + "/MP5/textures", "Image_2"));
            case "S1897": return ArmoryMat.Lit("GUN_S1897", ArmoryMat.FindTex(d + "/S1897/textures", "_BC"), ArmoryMat.FindTex(d + "/S1897/textures", "_N."), ArmoryMat.FindTex(d + "/S1897/textures", "_M."), ArmoryMat.FindTex(d + "/S1897/textures", "_R."), ArmoryMat.FindTex(d + "/S1897/textures", "_AO"), null);
            case "M4":
                string t = d + "/M4/textures";
                if (matName.StartsWith("M4_handguard")) return ArmoryMat.Lit("GUN_M4_Handguard", ArmoryMat.FindTex(t, "handguard1_BaseColor"), ArmoryMat.FindTex(t, "handguard1_Normal"), ArmoryMat.FindTex(t, "handguard1_Metalness"), ArmoryMat.FindTex(t, "handguard1_Roughness"), null, null);
                if (matName.StartsWith("M4_re")) return ArmoryMat.Lit("GUN_M4_Receiver", ArmoryMat.FindTex(t, "M4_re_BaseColor"), ArmoryMat.FindTex(t, "M4_re_Normal"), ArmoryMat.FindTex(t, "M4_re_Metalness"), ArmoryMat.FindTex(t, "M4_re_Roughness"), null, null);
                if (matName.StartsWith("stock")) return ArmoryMat.Lit("GUN_M4_Stock", ArmoryMat.FindTex(t, "stock_BaseColor"), ArmoryMat.FindTex(t, "stock_Normal"), ArmoryMat.FindTex(t, "stock_Metalness"), ArmoryMat.FindTex(t, "stock_Roughness"), null, null);
                if (matName.StartsWith("mag")) return ArmoryMat.Lit("GUN_M4_Mag", ArmoryMat.FindTex(t, "mag_BaseColor"), ArmoryMat.FindTex(t, "mag_Normal"), ArmoryMat.FindTex(t, "mag_Metalness"), null, null, null, Color.white, 0.35f);
                if (matName.StartsWith("scope")) return ArmoryMat.Lit("GUN_M4_Scope", ArmoryMat.FindTex(t, "scope1_BaseColor"), ArmoryMat.FindTex(t, "scope1_Normal"), ArmoryMat.FindTex(t, "scope1_Metalness"), ArmoryMat.FindTex(t, "scope1_Roughness"), null, ArmoryMat.FindTex(t, "Eotech_EXPS-2_Emissive"));
                return null;
        }
        return null;
    }

    static GameObject BuildSketchGun(Def d)
    {
        var imp = AssetImporter.GetAtPath(d.fbx) as ModelImporter;
        if (imp == null) { Debug.LogError("[Armory] missing " + d.fbx); return null; }
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(d.fbx);
        var names = new HashSet<string>();
        foreach (var r in src.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null) names.Add(m.name);
        bool dirty = false;
        foreach (var n in names)
        {
            var m = SkMat(d.id, n);
            if (m == null) continue;
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), m); dirty = true;
        }
        if (imp.importAnimation || imp.animationType != ModelImporterAnimationType.None) { imp.importAnimation = false; imp.animationType = ModelImporterAnimationType.None; dirty = true; }
        if (dirty) { imp.SaveAndReimport(); src = AssetDatabase.LoadAssetAtPath<GameObject>(d.fbx); }

        var root = new GameObject("GUN_" + d.id);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var skip = new HashSet<string>(d.hide ?? new string[0]);
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (skip.Contains(t.name)) t.gameObject.SetActive(false);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        // 1) axes: long = barrel, thinnest = sideways, the rest = up
        var vs = Verts(root.transform, skip);
        Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
        foreach (var v in vs) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        Vector3 ext = mx - mn;
        int la = ext.x >= ext.y && ext.x >= ext.z ? 0 : ext.y >= ext.z ? 1 : 2;
        int[] others = new[] { 0, 1, 2 }.Where(a => a != la).ToArray();
        int wa = ext[others[0]] <= ext[others[1]] ? others[0] : others[1];
        int ha = others[0] == wa ? others[1] : others[0];
        float L = ext[la], e = L * 0.04f;
        Slice(vs, la, mn[la], mn[la] + e, ha, out float aMin, out float aMax, out _);
        Slice(vs, la, mx[la] - e, mx[la], ha, out float bMin, out float bMax, out _);
        bool frontIsMax = (bMax - bMin) < (aMax - aMin);   // the muzzle end is the thin end
        float frontC = frontIsMax ? (bMin + bMax) * 0.5f : (aMin + aMax) * 0.5f, rearC = frontIsMax ? (aMin + aMax) * 0.5f : (bMin + bMax) * 0.5f;
        bool upIsPlus = frontC >= rearC;                     // the bore sits above the butt
        Vector3 f = Vector3.zero; f[la] = frontIsMax ? 1f : -1f;
        Vector3 u = Vector3.zero; u[ha] = upIsPlus ? 1f : -1f;
        var R = Quaternion.Inverse(Quaternion.LookRotation(f, u));
        model.transform.localPosition = R * model.transform.localPosition;
        model.transform.localRotation = R * model.transform.localRotation;
        if (d.fixPitch != 0f)
        {
            var P = Quaternion.Euler(d.fixPitch, 0f, 0f);
            model.transform.localPosition = P * model.transform.localPosition;
            model.transform.localRotation = P * model.transform.localRotation;
        }
        if (d.id == "S1897") S1897Materials(model);

        // 2) scale to the real length
        vs = Verts(root.transform, skip);
        mn = Vector3.one * float.MaxValue; mx = Vector3.one * float.MinValue;
        foreach (var v in vs) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        float s = d.len / Mathf.Max(1e-5f, mx.z - mn.z);
        model.transform.localScale *= s; model.transform.localPosition *= s;
        vs = Verts(root.transform, skip);
        mn = Vector3.one * float.MaxValue; mx = Vector3.one * float.MinValue;
        foreach (var v in vs) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        float len = mx.z - mn.z, z0 = mn.z;
        float Z(float uu) => z0 + uu * len;
        float SMin(float uu) { Slice(vs, 2, Z(uu) - 0.015f, Z(uu) + 0.015f, 1, out float a, out _, out _); return a; }
        float SMax(float uu) { Slice(vs, 2, Z(uu) - 0.015f, Z(uu) + 0.015f, 1, out _, out float b, out _); return b; }
        Slice(vs, 2, mx.z - len * 0.03f, mx.z, 1, out float fMin, out float fMax, out float boreX, 0);
        float bore = (fMin + fMax) * 0.5f;
        Slice(vs, 2, mn.z, mn.z + len * 0.04f, 1, out float rMin, out float rMax, out _);
        bool pistol = d.cls == WeaponClass.Pistol;

        Vector3 grip = new Vector3(boreX, bore - (pistol ? 0.06f : 0.085f), Z(d.uGrip));
        grip.y = Mathf.Max(grip.y, SMin(d.uGrip) + 0.025f);
        Vector3 fore = pistol ? grip + new Vector3(0f, -0.015f, 0f) : new Vector3(boreX, SMin(d.uFore) + 0.004f, Z(d.uFore));
        Vector3 sight = new Vector3(boreX, SMax(d.uSight) - (d.scope ? 0.024f : 0.006f), Z(d.uSight));
        float scopeR = 0.017f;
        if (d.scope)
        {
            // built-in scope: the eye goes to the back of the tube (walk back while the tube top is still there)
            float tubeTop = SMax(d.uSight), uu = d.uSight;
            while (uu > 0.05f && SMax(uu - 0.005f) > tubeTop - 0.012f) uu -= 0.005f;
            sight.z = Z(uu);
            scopeR = Mathf.Clamp((tubeTop - sight.y) * 0.75f, 0.01f, 0.03f);
        }
        if (!d.scope)
        {
            // iron sights: the sight line runs just over the tallest thing between the eye and the muzzle
            // (the front post), so nothing on the receiver hides the target
            // near parts (receiver, rear sight, feed cover) must sit fully below the line; only a far front post may touch it
            float near = float.MinValue, far = float.MinValue, zEye = Z(d.uSight) - 0.16f;
            for (float uu = Mathf.Max(0f, d.uSight - 0.16f / len); uu <= 0.985f; uu += 0.01f)
            {
                float t = SMax(uu);
                if (Z(uu) - zEye < 0.42f) near = Mathf.Max(near, t); else far = Mathf.Max(far, t);
            }
            sight.y = Mathf.Max(near + 0.004f, far - 0.004f);
        }
        Vector3 muzzle = new Vector3(boreX, bore, mx.z);
        Vector3 stock = new Vector3(boreX, Mathf.Lerp(rMin, rMax, 0.6f), mn.z + 0.01f);
        Vector3 eject = new Vector3(boreX + 0.03f, bore, Z(d.uEject));
        Vector3 mag = new Vector3(boreX, bore - 0.07f, Z(d.uMag));

        var gm = root.AddComponent<GunModel>();
        gm.grip = Marker(root.transform, "Grip", grip);
        gm.foregrip = Marker(root.transform, "ForeGrip", fore);
        gm.muzzle = Marker(root.transform, "Muzzle", muzzle);
        gm.sight = Marker(root.transform, "Sight", sight);
        gm.stock = pistol ? null : Marker(root.transform, "Stock", stock);
        gm.ejection = Marker(root.transform, "Ejection", eject);
        gm.mag = Marker(root.transform, "Mag", mag);
        if (!string.IsNullOrEmpty(d.magPart))
        {
            var mp = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == d.magPart);
            if (mp != null) { gm.mag.position = mp.GetComponentInChildren<Renderer>().bounds.center; mp.SetParent(gm.mag, true); gm.magParts = mp.GetComponentsInChildren<Renderer>(true); }
        }
        gm.length = len;
        gm.allowOptic = false; gm.allowMag = false; gm.allowStock = false;
        gm.builtInScope = d.scope && !d.holo;
        gm.builtInHolo = d.scope && d.holo;   // e.g. the M4's EOTech: 1x, reticle only
        gm.scopeRadius = scopeR;
        foreach (Transform c in root.transform) c.localPosition -= grip;
        string rails = GunRails.Apply(root, gm, d.id);   // top rail for the guns that came without one (M4, MP5)
        if (rails != "no rail work") Debug.Log($"[Armory] {d.id} rails: {rails}");
        return root;
    }

    // The S1897 texture atlas does not match the model's UVs: wood and blued steel cut from the atlas instead.
    static void S1897Materials(GameObject model)
    {
        var bc = ArmoryMat.FindTex(Sk + "/S1897/textures", "_BC");
        var wood = ArmoryMat.Lit("GUN_S1897_Wood", bc, null, null, null, null, null, Color.white, 0.32f);
        wood.SetTextureScale("_BaseMap", new Vector2(0.22f, 0.35f)); wood.SetTextureOffset("_BaseMap", new Vector2(0.08f, 0.58f));
        var steel = ArmoryMat.Lit("GUN_S1897_Steel", bc, null, null, null, null, null, new Color(0.34f, 0.35f, 0.39f), 0.58f);
        steel.SetTextureScale("_BaseMap", new Vector2(0.12f, 0.3f)); steel.SetTextureOffset("_BaseMap", new Vector2(0.02f, 0.1f));
        steel.SetFloat("_Metallic", 0.8f);
        EditorUtility.SetDirty(wood); EditorUtility.SetDirty(steel);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            bool w = r.name.StartsWith("StockWood") || r.name.StartsWith("BarrelPump");
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = w ? wood : steel;
            r.sharedMaterials = mats;
        }
    }

    // ------------------------------------------------------------------ weapon data
    static Vector2[] Pattern(WeaponClass c, FireMode m, int seed)
    {
        var r = new System.Random(seed);
        if (m != FireMode.Auto)
        {
            float k = c == WeaponClass.SR ? 3.4f : c == WeaponClass.OldRifle ? 3.0f : c == WeaponClass.Shotgun ? 2.7f : c == WeaponClass.Launcher ? 2.6f : c == WeaponClass.Pistol ? 1.7f : 1.5f;
            return new[] { new Vector2((float)(r.NextDouble() - 0.5) * 0.5f, k) };
        }
        float b = c == WeaponClass.SMG ? 0.55f : c == WeaponClass.LMG ? 0.72f : c == WeaponClass.Shotgun ? 1.5f : 0.82f;
        var res = new Vector2[30];
        float drift = (float)(r.NextDouble() - 0.5) * 0.6f;
        for (int i = 0; i < res.Length; i++)
        {
            float y = b * (1f + 0.22f * Mathf.Sin(i * 0.7f + seed)) * (i < 4 ? 1.25f : 1f);
            float x = b * (0.35f * Mathf.Sin(i * 0.45f + seed * 0.3f) + drift * 0.4f + (float)(r.NextDouble() - 0.5) * 0.25f);
            res[i] = new Vector2(x, y);
        }
        return res;
    }

    static AudioClip Clip(string rel) => AssetDatabase.LoadAssetAtPath<AudioClip>(Store + "/" + rel);
    static AudioClip[] Clips(params string[] rel) => rel.Select(Clip).Where(c => c != null).ToArray();
    const string FW = "FreeWeaponSFX_v1.1/", KS = "Weapons of Choice FREE - Komposite Sound/";

    // the user's extra recordings (Audio/OtherAudioSamples)
    public const string OAS = "Assets/ThirdParty/AssetsFromThirdpartySites/Audio/OtherAudioSamples/";
    public const string ShotgunBlast = "universfield-shotgun-blast-352038", ShotgunPump = "ivanisms-first-person-pumping-shotgun-variation-b-639572",
        Kar98Bolt = "u_azd0z4ksl5-kar98_rechamber-506178", ClipPing = "u_awm9pwrwxi-m1-garand-clip-ejection-sound-214386",
        GunReload = "freesounds-4u-gun-reload-2-395177", LoadGun = "beetpro-load-gun-sound-effect-5-11003",
        RevolverReload = "freesound_community-clean-revolver-reload-6889", PistolShot = "universfield-pistol-shot-278821",
        PistolHeavy = "universfield-powerful-pistol-gunshot-636239";
    public static readonly string[] NewExplosions = { "dragon-studio-explosion-fx-425453", "soundreality-explosion-fx-343683", "u_xg7ssi08yr-bomb-explosion-1-381972", "u_xg7ssi08yr-bomb-explosion-2-381970" };
    public const string WeaponAudio = "Assets/_Project/Audio/Weapons/";
    // the trimmed copy (no leading silence, mono, even level) when "Apply Weapon Sounds" has made it, else the recording
    public static AudioClip O(string name) => Or(AssetDatabase.LoadAssetAtPath<AudioClip>(WeaponAudio + name + ".wav"), AssetDatabase.LoadAssetAtPath<AudioClip>(OAS + name + ".wav"));

    // longest length (s) and peak level of each trimmed copy: shots and explosions loud, handling quieter
    // (tighten: pauses longer than that are shortened, so the 3.4 s revolver reload fits the gun's 2.6 s)
    static readonly (string name, float len, float peak, float tighten)[] TrimSpec =
    {
        (ShotgunBlast, 2.6f, 0.89f, 0f), (PistolShot, 1.8f, 0.89f, 0f), (PistolHeavy, 1.8f, 0.89f, 0f),
        (ShotgunPump, 1.2f, 0.6f, 0f), (Kar98Bolt, 1.6f, 0.6f, 0f), (ClipPing, 1.0f, 0.5f, 0f), (GunReload, 1.2f, 0.6f, 0f),
        (LoadGun, 0.8f, 0.6f, 0f), (RevolverReload, 3.5f, 0.6f, 0.1f),
        (NewExplosions[0], 7f, 0.89f, 0f), (NewExplosions[1], 7f, 0.89f, 0f), (NewExplosions[2], 7f, 0.89f, 0f), (NewExplosions[3], 7f, 0.89f, 0f),
    };
    static AudioClip[] Plus(AudioClip[] a, params AudioClip[] more) => (a ?? new AudioClip[0]).Concat(more.Where(c => c != null)).ToArray();
    static AudioClip Or(AudioClip a, AudioClip b) => a != null ? a : b;

    static void Sounds(WeaponData w, Def d)
    {
        AudioClip[] indoor = Clips(KS + "GUN/Pistol_01_Room_Tail_SFX.wav", KS + "GUN/Pistol_01_Hallway_Tail_SFX.wav");
        switch (d.cls)
        {
            case WeaponClass.Pistol:
                w.fireClose = d.revolver ? Clips(KS + "GUN/Pistol_01_Fire_01_SFX.wav", KS + "GUN/Pistol_01_Fire_02_SFX.wav", KS + "GUN/Pistol_01_Fire_03_SFX.wav", KS + "GUN/Pistol_01_Fire_04_SFX.wav", KS + "GUN/Pistol_01_Fire_05_SFX.wav")
                                         : Clips(FW + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_01.wav", FW + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_02.wav", FW + "Handgun/Gunshots/sfx_wpn_hgn_gunshot_03.wav");
                w.tailOutdoor = Clips(FW + "Handgun/Gunshots/sfx_wpn_hgn_tail_01.wav", FW + "Handgun/Gunshots/sfx_wpn_hgn_tail_02.wav", KS + "GUN/Pistol_01_Street_Tail_SFX.wav", KS + "GUN/Pistol_01_Mountain_Tail_SFX.wav");
                w.reloadSteps = d.revolver ? Clips(KS + "GUN/Handling_Gun_01_Clip_Out_SFX.wav", KS + "GUN/Handling_Gun_01_Reload_Sq_SFX.wav", KS + "GUN/Handling_Gun_01_Clip_In_SFX.wav", KS + "GUN/Handling_Gun_01_Arming_SFX.wav")
                                           : Clips(FW + "Handgun/Reload/sfx_wpn_hgn_reload_02_magOut.wav", FW + "Handgun/Reload/sfx_wpn_hgn_reload_03_magDraw.wav", FW + "Handgun/Reload/sfx_wpn_hgn_reload_04_magIn.wav", FW + "Handgun/Reload/sfx_wpn_hgn_reload_05_charge.wav");
                w.fireClose = Plus(w.fireClose, d.revolver || d.id == "Colt1911" ? O(PistolHeavy) : O(PistolShot));
                if (d.revolver && O(RevolverReload) != null) w.reloadSteps = new[] { O(RevolverReload) };
                w.equip = Clip(FW + "Handgun/Foley/sfx_wpn_hgn_foley_equip_01.wav");
                w.cycle = null; w.shotPitch = d.revolver ? 0.9f : 1f; w.flashScale = 0.65f;
                break;
            case WeaponClass.Shotgun:
                w.fireClose = Clips(FW + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_01.wav", FW + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_02.wav", FW + "Shotgun/Gunshots/sfx_wpn_sgn_gunshot_03.wav");
                w.tailOutdoor = Clips(FW + "Shotgun/Gunshots/sfx_wpn_sgn_tail_01.wav", FW + "Shotgun/Gunshots/sfx_wpn_sgn_tail_02.wav");
                w.reloadSteps = Clips(FW + "Shotgun/Reload/sfx_wpn_sgn_reload_02_pumpBack.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav",
                                      FW + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_05_pumpForward.wav");
                w.fireClose = Plus(w.fireClose, O(ShotgunBlast));
                if (O(ShotgunPump) != null && d.mode == FireMode.Bolt)      // pump-action: shells in, then rack it
                    w.reloadSteps = Plus(Clips(FW + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav",
                                               FW + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav",
                                               FW + "Shotgun/Reload/sfx_wpn_sgn_reload_03_shellDraw.wav", FW + "Shotgun/Reload/sfx_wpn_sgn_reload_04_chambering.wav"), O(ShotgunPump));
                w.equip = Or(O(ShotgunPump), Clip(FW + "Shotgun/Foley/sfx_wpn_sgn_foley_equip_01.wav"));
                w.cycle = d.mode == FireMode.Bolt ? Or(O(ShotgunPump), Clip(FW + "Shotgun/Reload/sfx_wpn_sgn_reload_01_charge.wav")) : null;
                w.shotPitch = d.mode == FireMode.Auto ? 1.06f : 1f; w.flashScale = 1.3f;
                break;
            case WeaponClass.Launcher:
                w.fireClose = Clips(FW + "GrenadeLauncher/sfx_wpn_gl_fire.wav");
                w.tailOutdoor = Clips(FW + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_02.wav");
                w.reloadSteps = Clips(FW + "GrenadeLauncher/sfx_wpn_gl_reload_01_breechOpen.wav", FW + "GrenadeLauncher/sfx_wpn_gl_reload_02_casingExtract.wav", FW + "GrenadeLauncher/sfx_wpn_gl_reload_03_projectileInsert.wav", FW + "GrenadeLauncher/sfx_wpn_gl_reload_04_breechClose.wav");
                w.equip = Clip(FW + "AssaultRifle/Foley/sfx_wpn_ar_foley_equip_02.wav");
                w.cycle = null; w.shotPitch = 1f; w.flashScale = 1.1f;
                break;
            default:
                w.fireClose = Clips(FW + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_01.wav", FW + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_02.wav", FW + "AssaultRifle/Gunshots/sfx_wpn_ar_gunshot_03.wav");
                w.tailOutdoor = Clips(FW + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_01.wav", FW + "AssaultRifle/Gunshots/sfx_wpn_ar_tail_02.wav");
                w.reloadSteps = Clips(FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_01_magOut.wav", FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_02_magDraw.wav", FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_03_magIn.wav", FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_04_charge.wav");
                w.equip = Or(O(LoadGun), Clip(FW + "AssaultRifle/Foley/sfx_wpn_ar_foley_equip_01.wav"));
                bool bolt = d.mode == FireMode.Bolt;
                w.cycle = bolt ? Or(O(Kar98Bolt), Clip(KS + "GUN/Handling_Gun_01_Arming_SFX.wav")) : null;
                if (d.cls == WeaponClass.OldRifle && O(Kar98Bolt) != null)
                    w.reloadSteps = new[] { O(GunReload), O(ClipPing), O(Kar98Bolt) }.Where(c => c != null).ToArray();   // rounds in, clip away, bolt home
                else if (d.cls == WeaponClass.MR && O(LoadGun) != null)
                    w.reloadSteps = Plus(Clips(FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_01_magOut.wav", FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_02_magDraw.wav", FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_03_magIn.wav"), O(LoadGun));
                else if (d.cls == WeaponClass.SMG && O(GunReload) != null)
                    w.reloadSteps = Plus(new[] { O(GunReload) }, Clip(FW + "AssaultRifle/Reload/sfx_wpn_ar_reload_04_charge.wav"));
                w.shotPitch = d.cls == WeaponClass.SMG ? 1.14f : d.cls == WeaponClass.LMG ? 0.92f : d.cls == WeaponClass.MR ? 0.88f : d.cls == WeaponClass.SR ? 0.74f : d.cls == WeaponClass.OldRifle ? 0.8f : 1f;
                w.shotVolume = d.cls == WeaponClass.SMG ? 0.85f : d.cls == WeaponClass.SR || d.cls == WeaponClass.OldRifle ? 1.15f : 1f;
                w.flashScale = d.cls == WeaponClass.SMG ? 0.8f : d.cls == WeaponClass.LMG ? 1.1f : d.cls == WeaponClass.SR || d.cls == WeaponClass.OldRifle ? 1.3f : 1f;
                break;
        }
        w.tailIndoor = indoor;
        if (w.fireDistant != null && w.fireDistant.Any(c => c == null)) w.fireDistant = w.fireDistant.Where(c => c != null).ToArray();
        w.flashStyle = Mathf.Abs(d.id.GetHashCode()) % 3;
        w.ejectsCases = d.cls != WeaponClass.Launcher && !d.revolver;
    }

    /// <summary>Re-applies the weapon sounds to every gun (and the explosion list); the gun prefabs are not touched.</summary>
    [MenuItem("Tools/NoMansLand/Armory/Apply Weapon Sounds")]
    public static void ApplySounds()
    {
        // trimmed mono copies: the recordings start with up to half a second of silence (a late bolt / a late bang)
        int trimmed = 0;
        foreach (var t in TrimSpec)
            if (EnvPrep.Trim(OAS + t.name + ".wav", WeaponAudio + t.name + ".wav", t.len, t.peak, false, t.tighten)) trimmed++;
            else Debug.LogWarning("[Armory] missing sound " + t.name);
        AssetDatabase.Refresh();
        // FMOD reads decoded samples: every new clip is decompressed on load
        foreach (var t in TrimSpec)
        {
            if (!(AssetImporter.GetAtPath(WeaponAudio + t.name + ".wav") is AudioImporter ai)) continue;
            var s = ai.defaultSampleSettings;
            if (s.loadType == AudioClipLoadType.DecompressOnLoad && ai.forceToMono) continue;
            s.loadType = AudioClipLoadType.DecompressOnLoad; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.8f; s.preloadAudioData = true;
            ai.defaultSampleSettings = s; ai.forceToMono = true; ai.loadInBackground = false;
            EditorUtility.SetDirty(ai); ai.SaveAndReimport();
        }
        int n2 = 0;
        foreach (var d in Roster())
        {
            var w = AssetDatabase.LoadAssetAtPath<WeaponData>(DataDir + "/" + d.asset + ".asset");
            if (w == null) continue;
            Sounds(w, d);
            EditorUtility.SetDirty(w); n2++;
        }
        var cat = AssetDatabase.LoadAssetAtPath<WeaponCatalog>("Assets/_Project/Resources/WeaponCatalog.asset");
        if (cat != null)
        {
            var ex = (cat.explosionClips ?? new AudioClip[0]).Where(c => c != null && !AssetDatabase.GetAssetPath(c).StartsWith(OAS)).ToList();
            foreach (var n in NewExplosions) { var c = O(n); if (c != null && !ex.Contains(c)) ex.Add(c); }
            cat.explosionClips = ex.ToArray();
            EditorUtility.SetDirty(cat);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] weapon sounds applied to {n2} guns ({trimmed} new clips trimmed); {(cat != null ? cat.explosionClips.Length : 0)} explosion sounds");
    }

    /// <summary>Rebuilds one gun's prefab (markers, sights) and relinks its weapon data; nothing else changes.</summary>
    public static void RebuildGun(string id)
    {
        var d = Roster().FirstOrDefault(x => x.id == id);
        if (d == null) { Debug.LogError("[Armory] no gun " + id); return; }
        string[] defaults = new string[0];
        GameObject go = d.sketch ? BuildSketchGun(d) : BuildStoreGun(d, BuildAttachments(), out defaults);
        if (go == null) return;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        var pf = PrefabUtility.SaveAsPrefabAsset(go, GunDir + "/GUN_" + d.id + ".prefab");
        Object.DestroyImmediate(go);
        var w = AssetDatabase.LoadAssetAtPath<WeaponData>(DataDir + "/" + d.asset + ".asset");
        if (w != null) { w.viewModel = pf; w.worldModel = pf; EditorUtility.SetDirty(w); }
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] rebuilt GUN_{d.id}");
    }

    [MenuItem("Tools/NoMansLand/Armory/Rebuild Guns - Sight Fixes")]
    static void RebuildSightFixes()
    {
        foreach (var id in new[] { "M249", "AR_X", "Recon_P" }) RebuildGun(id);
        RebuildKar98();
        // the M249's magnifier: a light zoom through it
        var w = AssetDatabase.LoadAssetAtPath<WeaponData>(DataDir + "/WD_LMG_M249.asset");
        if (w != null && w.adsFov > 45f) { w.adsFov = 40f; EditorUtility.SetDirty(w); AssetDatabase.SaveAssets(); }
    }

    [MenuItem("Tools/NoMansLand/Armory/Rebuild Gun - Kar98")]
    static void RebuildKar98()
    {
        RebuildGun("Kar98");
        var w = AssetDatabase.LoadAssetAtPath<WeaponData>(DataDir + "/WD_OR_Kar98.asset");
        // iron sights: a light zoom (24 was the scope's)
        if (w != null && w.adsFov < 30f) { w.adsFov = 40f; EditorUtility.SetDirty(w); AssetDatabase.SaveAssets(); }
    }

    public static void Build(WeaponCatalog cat)
    {
        Directory.CreateDirectory(GunDir);
        int conv = ArmoryMat.ConvertStandard(Packs.Concat(new[] { Store + "/Grenades testing" }).ToArray());
        Debug.Log($"[Armory] converted {conv} pack materials to URP Lit");
        var atts = BuildAttachments();
        var primaries = new List<WeaponData>(); var sidearms = new List<WeaponData>(); var bots = new List<WeaponData>();
        foreach (var d in Roster())
        {
            string[] defaults = new string[0];
            GameObject go = d.sketch ? BuildSketchGun(d) : BuildStoreGun(d, atts, out defaults);
            if (go == null) continue;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
            var pf = PrefabUtility.SaveAsPrefabAsset(go, GunDir + "/GUN_" + d.id + ".prefab");
            Object.DestroyImmediate(go);

            string ap = DataDir + "/" + d.asset + ".asset";
            var w = AssetDatabase.LoadAssetAtPath<WeaponData>(ap);
            bool fresh = w == null;
            if (fresh) { w = ScriptableObject.CreateInstance<WeaponData>(); AssetDatabase.CreateAsset(w, ap); }
            if (!string.IsNullOrEmpty(d.display)) w.displayName = d.display;
            if ((fresh || !d.keepStats) && d.st != null)
            {
                var s = d.st;
                w.weaponClass = d.cls; w.fireMode = d.mode;
                w.damage = s[0]; w.rpm = s[1]; w.magSize = (int)s[2]; w.reloadTime = s[3]; w.hipSpread = s[4]; w.adsSpread = s[5]; w.moveSpreadAdd = s[6];
                w.recoilScale = s[7]; w.falloffStart = s[8]; w.falloffEnd = s[9]; w.adsFov = s[10]; w.adsTime = s[11]; w.pellets = (int)s[12]; w.headMultiplier = s[13];
                w.adsRecoilScale = 0.7f; w.minDamageScale = d.cls == WeaponClass.Shotgun ? 0.25f : 0.6f;
                w.recoilPattern = Pattern(d.cls, d.mode, Mathf.Abs(d.id.GetHashCode()) % 1000);
                w.launcher = d.cls == WeaponClass.Launcher;
                if (w.launcher) { w.muzzleVelocity = 55f; w.blastRadius = 6f; w.blastDamage = 120f; w.projectile = true; w.gravityScale = 1f; }
            }
            if (d.id == "S1897") { w.weaponClass = WeaponClass.Shotgun; w.fireMode = FireMode.Bolt; w.rpm = 70f; w.magSize = 6; w.reloadTime = 3.6f; w.recoilPattern = Pattern(d.cls, FireMode.Bolt, 42); }
            if (d.id == "AR_X") { w.weaponClass = WeaponClass.MR; }
            w.viewModel = pf; w.worldModel = pf;
            w.defaultMods = defaults;
            Sounds(w, d);
            EditorUtility.SetDirty(w);
            if (w.IsPistol) sidearms.Add(w); else primaries.Add(w);
            if (!w.IsPistol && w.fireMode == FireMode.Auto && (w.weaponClass == WeaponClass.AR || w.weaponClass == WeaponClass.SMG || w.weaponClass == WeaponClass.LMG)) bots.Add(w);
        }
        // the original seven first, then the new guns
        string[] first = { "WD_AR_M4", "WD_LMG_M249", "WD_MR_SKS", "WD_OR_Kar98", "WD_SG_S686", "WD_SMG_MP5", "WD_SR_AWM" };
        cat.primaries = primaries.OrderBy(w => { int i = System.Array.IndexOf(first, w.name); return i < 0 ? 100 : i; }).ToArray();
        cat.sidearms = sidearms.OrderBy(w => w.name == "WD_PT_M1911" ? 0 : 1).ToArray();
        cat.botWeapons = bots.ToArray();
        // the thermal scopes stay at the end of the list (built by ThermalScopes)
        cat.attachments = ThermalScopes.WithThermal(atts.Values.Where(a => !a.thermal).OrderBy(a => (int)a.slot).ThenBy(a => a.name).ToArray());
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] guns: {cat.primaries.Length} primaries, {cat.sidearms.Length} sidearms, {cat.botWeapons.Length} bot guns, {cat.attachments.Length} attachments");
    }
}
