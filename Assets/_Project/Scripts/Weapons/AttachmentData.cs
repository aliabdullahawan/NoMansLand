using UnityEngine;

public enum AttachSlot { Optic, Muzzle, Underbarrel, Laser, Light, Mag, Stock }

// One attachment from the weapon packs (built by the Armory builder). Multipliers are 1 = no change.
[CreateAssetMenu(menuName = "NoMansLand/Attachment", fileName = "AT_New")]
public class AttachmentData : ScriptableObject
{
    public string displayName = "Attachment";
    public AttachSlot slot;
    public GameObject prefab;
    [Tooltip("Gun families it fits: Rifle, Shotgun, Pistol, Launcher (comma separated)")]
    public string fits = "Rifle";
    [Tooltip("Point of the prefab (its own space) that sits on the gun's mount")]
    public Vector3 anchor;
    [Tooltip("Optics: eye point (prefab space) used when aiming down sights")]
    public Vector3 eye;

    [Header("Stats (1 = unchanged)")]
    public float hipSpread = 1f;
    public float adsSpread = 1f;
    public float moveSpread = 1f;
    public float recoil = 1f;
    public float adsTime = 1f;
    public float range = 1f;
    public float reload = 1f;
    public int magBonus;
    [Tooltip("Optics: 0 iron / none, 1 red dot, 2 holo, 3 magnified scope (full-screen scope view when aimed)")]
    public int reticle;
    [Tooltip("Optics: radius of the rear lens (prefab space, metres); sizes the scope picture")]
    public float lensRadius;
    [Tooltip("Optics: shape the scope picture is cut to (0 round eyepiece, 1 rectangular window)")]
    public int window;
    [Tooltip("Optics: window width / height (rectangular windows)")]
    public float windowAspect = 1f;
    [Tooltip("Optics: magnification (1 = red dot / holo); zoom = 60 / magnification")]
    public float magnification = 1f;
    [Tooltip("1x tube sights: distance from the eye point back to the tube's rear opening (prefab space, metres). " +
             "The view through the tube is drawn instead of its inside. 0 = open sight")]
    public float tubeDepth;
    public float zoom;               // optics: ADS field of view (0 = keep the gun's)
    [Tooltip("Optics: thermal scope (white-hot picture: soldiers, bots and fresh bodies glow, the world goes cold grey)")]
    public bool thermal;
    [Tooltip("Thermal scopes: 0 white-hot grey picture, 1 normal colours with warm bodies and fire in red")]
    public int thermalPalette;
    public bool suppressed;          // quieter, no flash
    public bool hidesFlash;
    public bool bipod;               // big recoil cut while crouched
    public bool laserBeam;           // draws a laser dot / beam
    public bool flashlight;          // adds a spot light

    public bool Fits(WeaponData w)
    {
        if (w == null) return false;
        string fam = Family(w);
        foreach (var f in fits.Split(',')) if (f.Trim() == fam) return true;
        return false;
    }

    public static string Family(WeaponData w)
    {
        switch (w.weaponClass)
        {
            case WeaponClass.Pistol: return "Pistol";
            case WeaponClass.Shotgun: return "Shotgun";
            case WeaponClass.Launcher: return "Launcher";
            default: return "Rifle";
        }
    }
}
