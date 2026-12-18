using UnityEngine;

// Everything the armory builder produced, in one Resources asset (Resources/WeaponCatalog):
// guns, soldier models per team, the soldier animator, and the shared combat effects / sounds.
[CreateAssetMenu(menuName = "NoMansLand/Weapon Catalog", fileName = "WeaponCatalog")]
public class WeaponCatalog : ScriptableObject
{
    [Header("Weapons")]
    public WeaponData[] primaries;
    public WeaponData[] sidearms;
    public WeaponData[] botWeapons;
    public AttachmentData[] attachments;

    [Header("Soldiers")]
    public GameObject[] team0Soldiers;    // RED
    public GameObject[] team1Soldiers;    // BLUE
    public RuntimeAnimatorController soldierController;
    public GameObject[] fpArms;           // first-person arms (FPA_<soldier>), built for soldiers with finger bones

    [Header("Grenade")]
    public GameObject grenadeModel;
    public GameObject launcherRound;
    public int grenadesPerLife = 2;
    public float grenadeFuse = 3.2f;
    public float grenadeRadius = 7.5f;
    public float grenadeDamage = 140f;

    [Header("Effects")]
    public Material muzzleFlashMat;        // additive material for the game's own procedural muzzle flash (CombatFX)
    public GameObject[] muzzleFlashes;     // first-person flashes
    public GameObject[] muzzleFlashes3P;   // third-person flashes
    public GameObject impactDirt, impactConcrete, impactWood, impactMetal, impactSand, impactSoft;
    public GameObject bloodHit, bloodSplat;
    [Tooltip("Thermal scopes: the white-hot scope picture (ThermalView) and what warm bodies draw as inside it (ThermalHeat)")]
    public Material thermalView, thermalHeat;
    [Tooltip("Thermal scopes: red-heat picture (ThermalView, red palette) and the flame-particle heat material (ThermalHeatParticle)")]
    public Material thermalViewRed, thermalHeatFlame;
    public Material bloodDecal;            // wet blood decals (Gore): pool shapes bottom row, splat shapes top row
    public GameObject explosion, explosionGround, launcherExplosion;
    public GameObject casingRifle, casingPistol, casingShell;
    public Vector3 flashEuler;             // correction so the flash points out of the barrel
    public Vector3 bloodEuler;             // correction so the blood spray follows the bullet

    [Header("Animation timing (clip lengths, filled by the armory builder)")]
    public float reloadClipSeconds = 2.2f;
    public float crouchReloadClipSeconds = 2.6f;
    public float crouchClipSpeed = 1.3f;
    public float sprintClipSpeed = 6f;

    [Header("Sounds")]
    public AudioClip[] explosionClips;
    public AudioClip grenadeThrow, grenadeBounce, grenadePin;
    public AudioClip[] casingDrop;
    public AudioClip[] ricochet;
    public AudioClip[] bulletImpactDirt;   // optional

    static WeaponCatalog _i;
    public static WeaponCatalog I
    {
        get
        {
            if (_i == null) _i = Resources.Load<WeaponCatalog>("WeaponCatalog");
            return _i;
        }
    }

    /// <summary>Every soldier a player can pick (Armory): RED's three, then BLUE's three. Any of them can fight on either side.</summary>
    public int SoldierCount => (team0Soldiers != null ? team0Soldiers.Length : 0) + (team1Soldiers != null ? team1Soldiers.Length : 0);
    public GameObject SoldierAt(int i)
    {
        int a = team0Soldiers != null ? team0Soldiers.Length : 0;
        if (i < 0) return null;
        if (i < a) return team0Soldiers[i];
        i -= a;
        return team1Soldiers != null && i < team1Soldiers.Length ? team1Soldiers[i] : null;
    }

    public GameObject Soldier(int team, uint seed)
    {
        var list = team == 1 ? team1Soldiers : team0Soldiers;
        if (list == null || list.Length == 0) list = team == 1 ? team0Soldiers : team1Soldiers;
        if (list == null || list.Length == 0) return null;
        return list[(int)(seed % (uint)list.Length)];
    }

    /// <summary>First-person arms for this soldier skin; soldiers without finger bones borrow a team-mate's.</summary>
    public GameObject FpArms(GameObject soldier, int team)
    {
        if (fpArms == null || fpArms.Length == 0) return null;
        GameObject Named(string n) { foreach (var a in fpArms) if (a != null && a.name == n) return a; return null; }
        GameObject g = soldier != null ? Named("FPA_" + soldier.name) : null;
        if (g == null) g = Named(team == 1 ? "FPA_SOL_H5" : "FPA_SOL_Mark");
        if (g == null) foreach (var a in fpArms) if (a != null) { g = a; break; }
        return g;
    }

    public int PrimaryIndexOf(WeaponData w) => System.Array.IndexOf(primaries, w);
}
