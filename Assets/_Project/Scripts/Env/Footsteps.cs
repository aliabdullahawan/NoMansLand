using System.Collections.Generic;
using UnityEngine;

// Footsteps of every soldier (players, bots, the dummy), on every client. SoldierBody calls Tick each frame with what
// it already knows (feet, speed, crouch, sprint, grounded). A step sounds each step-length walked:
//  * surface: the terrain paint under the feet (grass, forest floor, soil, gravel, rock, sand, snow), or what the
//    object under the feet is made of (wood, metal, concrete, stone); wading in water / puddles after rain;
//  * loudness: sprint loud and far, walk normal, crouch very quiet; our own steps are 2D, everybody else's 3D
//    through CombatFX (direction, walls, floors), so you can hear someone coming round the corner or upstairs.
//  * jumping and landing sound on the ground's own surface too (push-off; both feet coming down, heavier the longer
//    the fall, with the body and kit thumping on hard floors). Only walking and running steps get WalkRunBoost.
public static class Footsteps
{
    public static float Volume = 1f;
    /// <summary>Walking and running steps (not crouching) are this much louder than the clips' base level.</summary>
    public const float WalkRunBoost = 1.25f;

    public enum Surface { Grass, Dirt, Forest, Gravel, Stone, Concrete, Wood, Metal, Sand, Snow, Water, Puddle, Foliage, Mud }

    /// <summary>The last step heard (surface and clip), for tests.</summary>
    public static Surface LastSurface; public static AudioClip LastClip; public static float LastVolume; public static int Jumps, Landings, Steps;

    public struct State { public float dist, air, jumpAt; public bool known; }

    const int Mask = ~((1 << 2) | (1 << 30));

    public static void Tick(ref State s, Vector3 feet, float speed, bool crouch, bool sprint, bool grounded, bool takeoff, bool dead, bool local, float dt)
    {
        if (dead) { s.dist = 0f; s.air = 0f; s.known = false; return; }
        if (!s.known) { s.known = true; s.dist = 0f; s.air = 0f; s.jumpAt = -99f; }
        if (takeoff) { Jump(feet, crouch, local); s.jumpAt = Time.time; }
        if (!grounded) { s.air += dt; return; }
        // back down: after a jump (any height), or after falling off something for a while
        if ((Time.time - s.jumpAt < 2.5f && s.air > 0.04f) || s.air > 0.45f) { Land(feet, crouch, local, s.air + 0.15f); s.dist = 0f; s.jumpAt = -99f; }
        s.air = 0f;
        if (speed < 0.5f) { s.dist = Mathf.Min(s.dist, 0.6f); return; }
        float len = (crouch ? 1.3f : sprint || speed > 5.2f ? 2.35f : speed > 2.8f ? 1.85f : 1.25f) * SoldierBody.Size;
        s.dist += speed * dt;
        if (s.dist >= len)
        {
            s.dist -= len;
            Step(feet, crouch, sprint || speed > 5.2f, local, 1f);
        }
    }

    /// <summary>A walking / running / crouching step on whatever is under the feet (walk and run get WalkRunBoost).</summary>
    public static void Step(Vector3 feet, bool crouch, bool sprint, bool local, float weight)
    {
        var cat = EnvCatalog.I;
        if (cat == null || !Near(feet, local, 45f)) return;
        Surface surf = Under(feet, out float depth);
        float vol = (crouch ? 0.2f : (sprint ? 0.78f : 0.52f) * WalkRunBoost) * weight * Volume;
        float pitch = Random.Range(0.9f, 1.08f) * (crouch ? 0.95f : 1f);
        if (Play(cat, surf, depth, feet, vol, pitch, crouch ? 9f : sprint ? 40f : 26f, 0f, local) && local) Steps++;
    }

    // the feet push off: the ground's own sound (grass, snow, rock, wood, metal, sand, mud, water), no boost
    static void Jump(Vector3 feet, bool crouch, bool local)
    {
        var cat = EnvCatalog.I;
        if (cat == null || !Near(feet, local, 40f)) return;
        Surface surf = Under(feet, out float depth);
        float vol = (crouch ? 0.35f : 0.62f) * Volume;
        if (Play(cat, surf, depth, feet, vol, Random.Range(0.98f, 1.1f), 30f, 0f, local)) Jumps++;
    }

    // back on the ground: both feet on the ground's own sound, heavier the longer the fall; on hard floors the body
    // and kit thump down as well
    static void Land(Vector3 feet, bool crouch, bool local, float air)
    {
        var cat = EnvCatalog.I;
        if (cat == null || !Near(feet, local, 45f)) return;
        Surface surf = Under(feet, out float depth);
        float k = Mathf.InverseLerp(0.2f, 1.3f, air);
        float vol = Mathf.Lerp(0.8f, 1.15f, k) * (crouch ? 0.6f : 1f) * Volume, pitch = Random.Range(0.86f, 0.96f);
        if (!Play(cat, surf, depth, feet, vol, pitch, 40f, 0f, local)) return;
        Play(cat, surf, depth, feet, vol * 0.7f, pitch * 1.05f, 40f, Random.Range(0.05f, 0.09f), local);
        Landings++;
        bool hard = surf == Surface.Wood || surf == Surface.Concrete || surf == Surface.Stone || surf == Surface.Metal;
        var thud = hard ? EnvCatalog.Pick(cat.landThud) : null;
        if (thud != null) Out(thud, feet, vol * Mathf.Lerp(0.25f, 0.45f, k), Random.Range(0.92f, 1.04f), 30f, 0f, local);
    }

    static bool Near(Vector3 feet, bool local, float range)
    {
        var ear = CombatFX.Listener;
        return local || ear == null || (ear.position - feet).sqrMagnitude < range * range;
    }

    // one clip of the surface (and a splash on top when wading); our own sounds 2D, everybody else's 3D
    static bool Play(EnvCatalog cat, Surface surf, float depth, Vector3 feet, float vol, float pitch, float range, float delay, bool local)
    {
        AudioClip clip = Clip(cat, surf);
        if (clip == null) return false;
        if (local) { LastSurface = surf; LastClip = clip; LastVolume = Mathf.Clamp01(vol * 0.62f); }
        Out(clip, feet, vol, pitch, range, delay, local);
        if (surf == Surface.Water && depth > 0.35f && cat.stepWater != null && cat.stepWater.Length > 0 && Random.value < 0.5f)
            Out(EnvCatalog.Pick(cat.stepWater), feet, vol * (local ? 0.65f : 0.6f), pitch * 0.9f, 24f, delay + 0.03f, local);
        return true;
    }

    static void Out(AudioClip clip, Vector3 feet, float vol, float pitch, float range, float delay, bool local)
    {
        if (local)
        {
            var ear = CombatFX.Listener;
            CombatFX.PlayAt(clip, ear != null ? ear.position : feet, Mathf.Clamp01(vol * 0.62f), pitch, 1f, 50f, delay, 22000f, 0f);
        }
        else CombatFX.PlayAt(clip, feet + Vector3.up * 0.1f, Mathf.Clamp01(vol), pitch, 1.5f, range, delay);
    }

    static AudioClip Clip(EnvCatalog c, Surface s) => EnvCatalog.Pick(ListFor(c, s));

    static AudioClip[] ListFor(EnvCatalog c, Surface s)
    {
        AudioClip[] list;
        switch (s)
        {
            case Surface.Grass: list = First(c.stepGrass, c.stepFoliage, c.stepDirt); break;
            case Surface.Forest: list = First(c.stepForest, c.stepFoliage, c.stepGrass, c.stepDirt); break;
            case Surface.Gravel: list = First(c.stepGravel, c.stepDirt); break;
            case Surface.Stone: list = First(c.stepStone, c.stepConcrete); break;
            case Surface.Concrete: list = First(c.stepConcrete, c.stepStone); break;
            case Surface.Wood: list = First(c.stepWood, c.stepConcrete); break;
            case Surface.Metal: list = First(c.stepMetal, c.stepConcrete); break;
            case Surface.Sand: list = First(c.stepSand, c.stepDirt); break;
            case Surface.Snow: list = First(c.stepSnow, c.stepGravel, c.stepDirt); break;
            case Surface.Water: list = First(c.stepWater, c.stepPuddle); break;
            case Surface.Puddle: list = First(c.stepPuddle, c.stepWater); break;
            case Surface.Foliage: list = First(c.stepFoliage, c.stepGrass); break;
            case Surface.Mud: list = First(c.stepMud, c.stepDirt); break;
            default: list = First(c.stepDirt, c.stepGrass); break;
        }
        return list;
    }

    static AudioClip[] First(params AudioClip[][] lists)
    {
        foreach (var l in lists) if (l != null && l.Length > 0) return l;
        return null;
    }

    // ------------------------------------------------------------------ what is under the feet
    static readonly Dictionary<int, Surface> _colliderCache = new Dictionary<int, Surface>();
    static TerrainData _layersOf; static Surface[] _layerSurf;

    public static Surface Under(Vector3 feet, out float depth)
    {
        depth = 0f;
        if (WaterBody.SurfaceAt(feet, out float level) && feet.y < level + 0.04f)
        {
            depth = level - feet.y;
            return depth > 0.12f ? Surface.Water : Surface.Puddle;
        }
        Surface s = Surface.Dirt;
        if (Physics.Raycast(feet + Vector3.up * 0.35f, Vector3.down, out var hit, 1.3f, Mask, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider is TerrainCollider tc) s = FromTerrain(tc.GetComponent<Terrain>(), hit.point);
            else s = FromCollider(hit.collider);
        }
        else
        {
            var t = Terrain.activeTerrain;
            if (t != null) s = FromTerrain(t, feet);
        }
        // soil at the water's edge (banks, flooded shell holes) is mud
        if (s == Surface.Dirt || s == Surface.Grass)
            foreach (var w in WaterBody.Bodies)
                if (w != null && w.Inside(feet, s == Surface.Dirt ? 3f : 1.2f, out float lvl) && feet.y < lvl + 1.2f) { s = Surface.Mud; break; }
        // in the rain: the odd puddle on paving and rock, soft soil squelches (only out in the open)
        float rain = Weather.RainAmount;
        if (rain > 0.45f)
        {
            bool hard = s == Surface.Concrete || s == Surface.Stone, soft = s == Surface.Dirt;
            if ((hard && Random.value < 0.2f * rain || soft && Random.value < 0.3f * rain) && !CombatFX.IsIndoors(feet + Vector3.up * 1.6f))
                s = hard ? Surface.Puddle : Surface.Mud;
        }
        return s;
    }

    static Surface FromCollider(Collider c)
    {
        int id = c.GetHashCode();
        if (_colliderCache.TryGetValue(id, out var cached)) return cached;
        string n = c.name.ToLowerInvariant();
        var r = c.GetComponent<Renderer>(); if (r == null) r = c.GetComponentInParent<Renderer>();
        if (r != null && r.sharedMaterial != null) n += " " + r.sharedMaterial.name.ToLowerInvariant();
        if (c.transform.parent != null) n += " " + c.transform.parent.name.ToLowerInvariant();
        if (c.sharedMaterial != null) n += " " + c.sharedMaterial.name.ToLowerInvariant();
        Surface s;
        if (Has(n, "metal", "steel", "iron", "container", "pipe", "tank", "barrel", "vehicle", "car", "truck", "crane", "grate", "rail", "ramp", "ship", "barge", "corrugated")) s = Surface.Metal;
        else if (Has(n, "wood", "plank", "crate", "pallet", "bridge_deck", "deck", "floorboard", "log", "bark", "hut", "cabin", "pier", "jetty", "dock", "boardwalk")) s = Surface.Wood;
        else if (Has(n, "sand", "beach", "dune")) s = Surface.Sand;
        else if (Has(n, "snow", "ice")) s = Surface.Snow;
        else if (Has(n, "gravel", "rubble", "debris")) s = Surface.Gravel;
        else if (Has(n, "rock", "cliff", "stone", "boulder", "cobble")) s = Surface.Stone;
        else if (Has(n, "grass", "bush", "foliage", "leaf", "shrub", "hay", "flower")) s = Surface.Foliage;
        else if (Has(n, "mud", "swamp", "bog") || Has(c.name.ToLowerInvariant(), "trench", "crater")) s = Surface.Mud;   // a trench floor (not whatever stands in the trench area)
        else if (Has(n, "dirt", "soil", "ground", "sandbag", "bag")) s = Surface.Dirt;
        else s = Surface.Concrete;
        _colliderCache[id] = s;
        return s;
    }

    static Surface FromTerrain(Terrain t, Vector3 p)
    {
        if (t == null) return Surface.Dirt;
        var d = t.terrainData;
        if (d == null || d.alphamapLayers == 0) return Surface.Dirt;
        if (_layersOf != d) MapLayers(d);
        Vector3 local = p - t.transform.position;
        int x = Mathf.Clamp(Mathf.RoundToInt(local.x / d.size.x * (d.alphamapWidth - 1)), 0, d.alphamapWidth - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt(local.z / d.size.z * (d.alphamapHeight - 1)), 0, d.alphamapHeight - 1);
        var w = d.GetAlphamaps(x, z, 1, 1);
        int best = 0; float bw = -1f;
        for (int i = 0; i < d.alphamapLayers; i++) if (w[0, 0, i] > bw) { bw = w[0, 0, i]; best = i; }
        return best < _layerSurf.Length ? _layerSurf[best] : Surface.Dirt;
    }

    static void MapLayers(TerrainData d)
    {
        _layersOf = d;
        var layers = d.terrainLayers;
        _layerSurf = new Surface[layers != null ? layers.Length : 0];
        for (int i = 0; i < _layerSurf.Length; i++) _layerSurf[i] = LayerSurface(layers[i]);
    }

    /// <summary>The footstep surface for a terrain paint layer (by its name and its texture's name).</summary>
    public static Surface LayerSurface(TerrainLayer layer)
    {
        string n = layer != null ? layer.name.ToLowerInvariant() : "";
        if (layer != null && layer.diffuseTexture != null) n += " " + layer.diffuseTexture.name.ToLowerInvariant();
        if (Has(n, "snow", "ice")) return Surface.Snow;
        if (Has(n, "sand", "beach", "desert", "dune")) return Surface.Sand;
        if (Has(n, "gravel", "pebble")) return Surface.Gravel;
        if (Has(n, "rock", "cliff", "stone")) return Surface.Stone;
        if (Has(n, "grass", "meadow", "lawn")) return Surface.Grass;     // before forest: "grass_moss" is grass
        if (Has(n, "forest", "leaves", "leaf", "moss", "needle")) return Surface.Forest;
        return Surface.Dirt;   // soil, mud, dry ground
    }

    /// <summary>The clips a surface plays (for the editor's footstep survey).</summary>
    public static AudioClip[] ClipsFor(EnvCatalog c, Surface s) => ListFor(c, s);

    static bool Has(string s, params string[] keys)
    {
        foreach (var k in keys) if (s.Contains(k)) return true;
        return false;
    }
}
