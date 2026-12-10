using System.Text;
using UnityEngine;

// Effective numbers of one gun with its attachments fitted. Everything that fires, aims or reloads reads these
// instead of the raw WeaponData, so the gunsmith really changes handling.
public struct GunStats
{
    public float hipSpread, adsSpread, moveSpread;
    public float recoil;          // multiplier on the aim kick
    public float adsTime, adsFov;
    public int magSize;
    public float reloadTime;
    public float falloffStart, falloffEnd;
    public bool suppressed, hidesFlash, bipod, flashlight, laser;
    public float mobility;        // 1 = base walk speed
}

// Attachment codec (network / PlayerPrefs) + stat maths. Mods travel as "i0,i1,...,i6": one catalog attachment index
// per slot (AttachSlot order), -1 = empty.
public static class Gunsmith
{
    public const int Slots = 7;

    public static AttachmentData[] Parse(string code)
    {
        var res = new AttachmentData[Slots];
        var cat = WeaponCatalog.I;
        if (string.IsNullOrEmpty(code) || cat == null || cat.attachments == null) return res;
        var parts = code.Split(',');
        for (int s = 0; s < Slots && s < parts.Length; s++)
        {
            if (!int.TryParse(parts[s], out int i) || i < 0 || i >= cat.attachments.Length) continue;
            var a = cat.attachments[i];
            if (a != null && (int)a.slot == s) res[s] = a;
        }
        return res;
    }

    public static string Encode(AttachmentData[] mods)
    {
        var cat = WeaponCatalog.I;
        var sb = new StringBuilder();
        for (int s = 0; s < Slots; s++)
        {
            if (s > 0) sb.Append(',');
            int idx = -1;
            if (mods != null && s < mods.Length && mods[s] != null && cat != null && cat.attachments != null)
                idx = System.Array.IndexOf(cat.attachments, mods[s]);
            sb.Append(idx);
        }
        return sb.ToString();
    }

    // Drops anything that does not fit this gun (server check, and after a gun swap).
    public static string Sanitize(WeaponData w, string code)
    {
        var mods = Parse(code);
        var gun = w != null && w.Gun != null ? w.Gun.GetComponent<GunModel>() : null;
        for (int s = 0; s < Slots; s++)
            if (mods[s] != null && (!mods[s].Fits(w) || gun == null || !gun.Allows(mods[s].slot))) mods[s] = null;
        return Encode(mods);
    }

    /// <summary>Aim view through open sights (iron sights, red dots, holo, 1x scopes): about 1.2x, the natural
    /// "lean into the sights" zoom. Guns whose own aim view is wider (pistols, shotguns, SMGs) keep theirs.</summary>
    public const float OpenSightFov = 50f;

    /// <summary>Aim field of view set by the sight actually on the gun: a fitted magnified scope gives its own zoom
    /// (60 / magnification), a fitted 1x sight or bare iron sights give open-sight zoom, and a gun whose model has its
    /// own scope (no rail) zooms by that scope's magnification. A sniper with iron sights no longer aims like a scope.</summary>
    public static float SightFov(WeaponData w, AttachmentData optic)
    {
        if (w == null) return 60f;
        float open = Mathf.Max(w.adsFov, OpenSightFov);
        if (optic != null)
        {
            if (optic.reticle == 3 && optic.magnification > 1.01f) return optic.zoom > 1f ? optic.zoom : 60f / optic.magnification;
            return open;
        }
        var gm = w.Gun != null ? w.Gun.GetComponent<GunModel>() : null;
        if (gm != null && gm.builtInScope) return 60f / gm.Magnification;   // the model's own scope (4x)
        return open;
    }

    public static GunStats Compute(WeaponData w, AttachmentData[] mods)
    {
        var s = new GunStats();
        if (w == null) return s;
        s.hipSpread = w.hipSpread; s.adsSpread = 1f; s.moveSpread = w.moveSpreadAdd;   // adsSpread: attachment multiplier first
        s.recoil = 1f; s.adsTime = w.adsTime;
        AttachmentData optic = null;
        if (mods != null) foreach (var a in mods) if (a != null && a.slot == AttachSlot.Optic && a.Fits(w)) optic = a;
        s.adsFov = SightFov(w, optic);
        s.magSize = w.magSize; s.reloadTime = w.reloadTime;
        s.falloffStart = w.falloffStart; s.falloffEnd = w.falloffEnd;
        s.mobility = 1f;
        if (mods != null) foreach (var a in mods)
        {
            if (a == null || !a.Fits(w)) continue;
            s.hipSpread *= a.hipSpread; s.adsSpread *= a.adsSpread; s.moveSpread *= a.moveSpread;
            s.recoil *= a.recoil; s.adsTime *= a.adsTime;
            s.falloffStart *= a.range; s.falloffEnd *= a.range;
            s.reloadTime *= a.reload;
            s.magSize = Mathf.Max(1, s.magSize + a.magBonus);
            s.suppressed |= a.suppressed; s.hidesFlash |= a.hidesFlash | a.suppressed;
            s.bipod |= a.bipod; s.flashlight |= a.flashlight; s.laser |= a.laserBeam;
            // heavier handling slows the soldier a little
            s.mobility *= Mathf.Lerp(1f, 0.97f, Mathf.Clamp01((a.adsTime - 1f) * 4f));
        }
        // aimed cone from the gun's class accuracy (WeaponData.AdsCone); barrel / muzzle parts still nudge it,
        // shotguns follow their (choked) hip cone instead
        bool shotgun = w.weaponClass == WeaponClass.Shotgun;
        s.adsSpread = w.AdsCone(s.hipSpread) * (shotgun ? 1f : s.adsSpread);
        return s;
    }

    // ---- 0..1 ratings for the gunsmith bars (and the weapon menu)
    public static float RateDamage(WeaponData w) => Mathf.Clamp01(w.damage * Mathf.Max(1, w.pellets) * 0.55f / 100f + 0.1f);
    public static float RateFireRate(WeaponData w) => Mathf.Clamp01(w.rpm / 1000f);
    public static float RateRange(GunStats s) => Mathf.Clamp01(s.falloffEnd / 160f);
    public static float RateAccuracy(GunStats s) => Mathf.Clamp01(1f - (s.hipSpread * 0.6f + s.adsSpread * 2f) / 6f);
    public static float RateControl(WeaponData w, GunStats s)
    {
        float k = w.fireMode == FireMode.Auto ? 1f : 1.4f;
        float baseKick = w.weaponClass == WeaponClass.SMG ? 0.7f : w.weaponClass == WeaponClass.LMG ? 1.15f : w.weaponClass == WeaponClass.Shotgun || w.weaponClass == WeaponClass.SR || w.weaponClass == WeaponClass.OldRifle ? 1.6f : 1f;
        return Mathf.Clamp01(1.25f - baseKick * k * s.recoil * 0.55f);
    }
    public static float RateHandling(GunStats s) => Mathf.Clamp01(1.15f - s.adsTime * 2.2f);
    public static float RateMobility(WeaponData w, GunStats s) => Mathf.Clamp01((w.IsPistol ? 0.95f : w.weaponClass == WeaponClass.LMG ? 0.45f : w.weaponClass == WeaponClass.SMG ? 0.85f : 0.7f) * s.mobility);
    public static float RateMag(GunStats s) => Mathf.Clamp01(s.magSize / 100f);
    public static float RateReload(GunStats s) => Mathf.Clamp01(1.2f - s.reloadTime / 4.5f);

    // ---- saved builds (per gun, by attachment asset name so a rebuilt catalog keeps them)
    public static string LoadSaved(WeaponData w)
    {
        var cat = WeaponCatalog.I;
        if (w == null || cat == null || cat.attachments == null) return "";
        string raw = null;
        try { if (PlayerPrefs.HasKey("mods_" + w.name)) raw = PlayerPrefs.GetString("mods_" + w.name, ""); } catch { }
        if (raw == null) raw = w.defaultMods != null ? string.Join("|", w.defaultMods) : "";
        var mods = new AttachmentData[Slots];
        foreach (var n in raw.Split('|'))
        {
            if (string.IsNullOrEmpty(n)) continue;
            foreach (var a in cat.attachments)
                if (a != null && a.name == n) { mods[(int)a.slot] = a; break; }
        }
        return Sanitize(w, Encode(mods));
    }

    public static void Save(WeaponData w, AttachmentData[] mods)
    {
        if (w == null) return;
        var sb = new StringBuilder();
        if (mods != null) foreach (var a in mods) if (a != null) { if (sb.Length > 0) sb.Append('|'); sb.Append(a.name); }
        try { PlayerPrefs.SetString("mods_" + w.name, sb.ToString()); PlayerPrefs.Save(); } catch { }
    }

    // Bots: a believable random build (visual + their sound).
    public static string RandomBuild(WeaponData w, System.Random rng)
    {
        var cat = WeaponCatalog.I;
        if (w == null || cat == null || cat.attachments == null) return "";
        var gun = w.Gun != null ? w.Gun.GetComponent<GunModel>() : null;
        if (gun == null) return "";
        var mods = new AttachmentData[Slots];
        for (int s = 0; s < Slots; s++)
        {
            if (s == (int)AttachSlot.Mag || s == (int)AttachSlot.Stock) continue;
            if (rng.NextDouble() > (s == (int)AttachSlot.Optic ? 0.6 : 0.3)) continue;
            var options = new System.Collections.Generic.List<AttachmentData>();
            foreach (var a in cat.attachments)
                if (a != null && (int)a.slot == s && a.Fits(w) && gun.Allows(a.slot) && !a.suppressed) options.Add(a);
            if (options.Count > 0) mods[s] = options[rng.Next(options.Count)];
        }
        return Encode(mods);
    }
}
