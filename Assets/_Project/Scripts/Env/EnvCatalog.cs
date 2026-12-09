using UnityEngine;

// Environment content picked from the store packs by "Tools > NoMansLand > Env > Build Env Catalog":
// background sounds per time of day / weather / place, footsteps per surface, rain / fire / explosion / smoke effects
// and the grenade models. Lives in Resources/EnvCatalog. Lists with several entries are picked at random.
[CreateAssetMenu(menuName = "NoMansLand/Env Catalog", fileName = "EnvCatalog")]
public class EnvCatalog : ScriptableObject
{
    [Header("Background beds (looped, long field recordings)")]
    public AudioClip[] dawn;        // birds waking up, village morning
    public AudioClip[] day;         // noon forest wind, leaves, grass
    public AudioClip[] dusk;        // evening insects
    public AudioClip[] night;       // crickets, night forest
    public AudioClip[] wind;        // plain wind (cloudy / overcast / desert)
    public AudioClip[] cold;        // snow / mountain wind
    public AudioClip[] storm;       // strong wind for the storm sky
    public AudioClip[] rain;        // rain loops
    public AudioClip[] ocean;       // waves on the beach
    public AudioClip[] river;       // running water (canals, lake inlet)
    public AudioClip[] fire;        // crackling fire loops (campfires, burning wrecks, molotov)

    [Header("One-shots")]
    public AudioClip[] thunder;
    public AudioClip[] gust;
    public AudioClip[] leaves;

    [Header("Footsteps")]
    public AudioClip[] stepGrass, stepDirt, stepForest, stepGravel, stepStone, stepConcrete, stepWood, stepMetal,
                       stepSand, stepSnow, stepWater, stepPuddle, stepFoliage, stepGlass;
    public AudioClip[] stepMud;         // soft soil after rain (squelch); never on dry ground

    [Header("Body")]
    public AudioClip[] landThud;        // body and kit hitting a hard floor after a jump / fall (on top of the surface steps)
    public AudioClip[] breathRun;       // hard breathing while sprinting (loops)
    public AudioClip[] breathRecover;   // catching the breath after a long sprint

    [Header("Weather")]
    public GameObject[] rainFx;     // rain systems (URP-ready copies); one is picked per match
    public GameObject snowFx;
    public Material boltMat;        // lightning bolt (additive)
    public GameObject fireflies;

    [Header("Fire")]
    public GameObject[] fireSmall, fireMedium, fireFloor;

    [Header("Grenades")]
    public GameObject[] fragModels;
    public GameObject flashModel, stunModel, smokeModel, molotovModel;
    public GameObject[] explosions;     // extra frag explosions (picked at random with the armory ones)
    public GameObject smokeCloud;      // extra plume from the pack (now and then)
    public Material smokeMat;          // the thick grenade cloud
    public GameObject waterSplash;
    public AudioClip[] glassBreak;
    public AudioClip[] bang;            // flash / stun crack
    public AudioClip[] smokeHiss;

    [Header("Weapons / battle")]
    public AudioClip[] dryFire;         // trigger on an empty gun with no spare rounds
    public AudioClip[] battleFar;       // far-off machine-gun bursts over the trenches (ambience)
    public AudioClip[] supplyPickup;    // rounds taken from an ammo supply crate

    static EnvCatalog _i;
    public static EnvCatalog I
    {
        get
        {
            if (_i == null) _i = Resources.Load<EnvCatalog>("EnvCatalog");
            return _i;
        }
    }

    public static AudioClip Pick(AudioClip[] list)
    {
        if (list == null || list.Length == 0) return null;
        return list[Random.Range(0, list.Length)];
    }

    public static GameObject Pick(GameObject[] list)
    {
        if (list == null || list.Length == 0) return null;
        return list[Random.Range(0, list.Length)];
    }

    // stable pick (same on every client for the same key)
    public static T PickBy<T>(T[] list, int key) where T : Object
    {
        if (list == null || list.Length == 0) return null;
        return list[(int)((uint)key % (uint)list.Length)];
    }
}
