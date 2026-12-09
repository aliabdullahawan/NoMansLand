using UnityEngine;

public enum WeaponClass { AR, SMG, LMG, SR, MR, Shotgun, Pistol, OldRifle, Launcher }
public enum FireMode { Auto, Semi, Bolt }

[CreateAssetMenu(menuName = "NoMansLand/Weapon Data", fileName = "WD_NewWeapon")]
public class WeaponData : ScriptableObject
{
    [Header("Identity")]
    public string displayName = "New Weapon";
    public WeaponClass weaponClass = WeaponClass.AR;
    public FireMode fireMode = FireMode.Auto;

    [Header("Damage")]
    public float damage = 25f;
    public float headMultiplier = 2f;
    public float falloffStart = 30f;
    public float falloffEnd = 80f;
    [Range(0f, 1f)] public float minDamageScale = 0.6f;

    [Header("Fire")]
    public float rpm = 750f;
    public int magSize = 30;
    public int pellets = 1;
    public float reloadTime = 2.2f;

    [Header("Ballistics")]
    public bool projectile = false;
    public float muzzleVelocity = 800f;
    public float gravityScale = 1f;

    [Header("Accuracy (degrees)")]
    public float hipSpread = 2.5f;
    public float adsSpread = 0.2f;
    public float moveSpreadAdd = 1.5f;

    [Header("Recoil (x = yaw, y = pitch)")]
    public Vector2[] recoilPattern;
    public float recoilScale = 1f;
    public float adsRecoilScale = 0.7f;

    [Header("ADS")]
    public float adsFov = 55f;
    public float adsTime = 0.2f;

    [Header("Presentation")]
    public GameObject viewModel;     // gun prefab (GunModel) shown in first person
    public GameObject worldModel;    // gun prefab (GunModel) held by the third-person soldier
    public Sprite hudIcon;           // picture of the gun for the HUD ("Tools > NoMansLand > UI > Render HUD Icons")
    public AudioClip[] fireClose;
    public AudioClip[] fireDistant;
    public AudioClip reload;

    [Header("Presentation (armory)")]
    public AudioClip[] tailOutdoor;      // echo after the shot in the open
    public AudioClip[] tailIndoor;       // room / hallway echo when there is a roof overhead
    public AudioClip[] reloadSteps;      // played spread over reloadTime (mag out, mag in, charge...)
    public AudioClip equip;
    public AudioClip cycle;              // pump / bolt after each shot
    public float shotPitch = 1f;
    public float shotVolume = 1f;
    public float flashScale = 1f;
    public int flashStyle;               // 0..2 = WFX muzzle flash variant
    public bool ejectsCases = true;
    public string[] defaultMods;          // attachment asset names fitted when the player has no saved build

    [Header("Launcher")]
    public bool launcher;                // fires an explosive round instead of a bullet
    public float blastRadius = 6f;
    public float blastDamage = 110f;

    // Aim-down-sights accuracy = the share of the reference cone (1.5 degrees) that aiming removes:
    // single-shot guns (semi / bolt: snipers, DMRs, pistols) 95 %, automatic rifles and LMGs 90 %, SMGs 85 %.
    // Shotguns only tighten their hip cone by 20 % when aimed; launchers keep their own number.
    public const float AdsReferenceCone = 1.5f;
    public const float ShotgunAdsTighten = 0.8f;
    public float AdsAccuracy => weaponClass == WeaponClass.Shotgun || weaponClass == WeaponClass.Launcher || launcher ? 0f
                              : weaponClass == WeaponClass.SMG ? 0.85f : fireMode == FireMode.Auto ? 0.90f : 0.95f;
    /// <summary>Aimed cone in degrees for a gun whose (modded) hip cone is <paramref name="hipCone"/>.</summary>
    public float AdsCone(float hipCone) => weaponClass == WeaponClass.Launcher || launcher ? adsSpread
                                         : weaponClass == WeaponClass.Shotgun ? hipCone * ShotgunAdsTighten
                                         : (1f - AdsAccuracy) * AdsReferenceCone;

    public float SecondsPerShot => 60f / Mathf.Max(1f, rpm);
    public GameObject Gun => worldModel != null ? worldModel : viewModel;
    public bool IsPistol => weaponClass == WeaponClass.Pistol;
}
