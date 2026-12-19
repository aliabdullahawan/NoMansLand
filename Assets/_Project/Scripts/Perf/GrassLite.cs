using System.Collections.Generic;
using UnityEngine;

// Lighter versions of the heaviest terrain grass / plant meshes (the maker's own LOD1 where there is one, else
// Unity's mesh simplifier: about half the triangles). Phones and the lower PC levels draw these: grass was a third
// of the whole frame on a phone. Made by Tools/NoMansLand/Perf/Make Lite Grass.
[CreateAssetMenu(menuName = "No Man's Land/Grass Lite")]
public class GrassLite : ScriptableObject
{
    public List<GameObject> full = new List<GameObject>();
    public List<GameObject> lite = new List<GameObject>();

    static GrassLite _i;
    static bool _loaded;
    public static GrassLite I { get { if (!_loaded) { _loaded = true; _i = Resources.Load<GrassLite>("GrassLite"); } return _i; } }

    // the prototypes as the map was made, per terrain data (put back when the full grass is wanted, and when play stops)
    static readonly Dictionary<TerrainData, GameObject[]> _orig = new Dictionary<TerrainData, GameObject[]>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _orig.Clear(); _loaded = false; _i = null; }

    /// <summary>Use the light grass (true) or the full grass on this terrain.</summary>
    public static void Use(Terrain t, bool light)
    {
        var lib = I;
        if (t == null || t.terrainData == null || lib == null) return;
        var td = t.terrainData;
        var protos = td.detailPrototypes;
        if (!_orig.TryGetValue(td, out var orig))
        {
            orig = new GameObject[protos.Length];
            for (int i = 0; i < protos.Length; i++) orig[i] = protos[i].prototype;
            _orig[td] = orig;
#if UNITY_EDITOR
            // in the editor the terrain data is the asset on disk: always put it back when play stops
            UnityEditor.EditorApplication.playModeStateChanged -= Restore;
            UnityEditor.EditorApplication.playModeStateChanged += Restore;
#endif
        }
        bool changed = false;
        for (int i = 0; i < protos.Length && i < orig.Length; i++)
        {
            if (orig[i] == null) continue;
            int k = lib.full.IndexOf(orig[i]);
            var want = light && k >= 0 && k < lib.lite.Count && lib.lite[k] != null ? lib.lite[k] : orig[i];
            if (protos[i].prototype == want) continue;
            protos[i].prototype = want;
            changed = true;
        }
        if (changed) td.detailPrototypes = protos;
    }

#if UNITY_EDITOR
    static void Restore(UnityEditor.PlayModeStateChange s)
    {
        if (s != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
        foreach (var kv in _orig)
        {
            var td = kv.Key;
            if (td == null) continue;
            var protos = td.detailPrototypes;
            for (int i = 0; i < protos.Length && i < kv.Value.Length; i++) if (kv.Value[i] != null) protos[i].prototype = kv.Value[i];
            td.detailPrototypes = protos;
        }
        _orig.Clear();
    }
#endif
}
