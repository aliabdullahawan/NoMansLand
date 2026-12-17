using System.Collections.Generic;
using UnityEngine;

// The shine of a soldier follows his life: a living soldier has the light of NoMansLand/Soldier on him, a dead body does
// not stand out any more and its lights are off. The colours are the original ones in both cases.
// The dead version of a material is made once and shared, so bodies still draw in batches.
public static class SoldierLook
{
    static readonly int PRim = Shader.PropertyToID("_Rim"), PGlint = Shader.PropertyToID("_Glint"), PFill = Shader.PropertyToID("_Fill"),
        PAir = Shader.PropertyToID("_ClearAir"), PEmission = Shader.PropertyToID("_EmissionColor");
    static readonly Dictionary<Material, Material> _dead = new Dictionary<Material, Material>(), _alive = new Dictionary<Material, Material>();
    static readonly List<Material> _tmp = new List<Material>();
    static Shader _shader;

    public static void Dress(GameObject model, bool dead)
    {
        if (model == null) return;
        if (_shader == null) _shader = Shader.Find("NoMansLand/Soldier");
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.GetSharedMaterials(_tmp);
            bool change = false;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var m = Version(_tmp[i], dead);
                if (m != _tmp[i]) { _tmp[i] = m; change = true; }
            }
            if (change) r.SetSharedMaterials(_tmp);
        }
    }

    static Material Version(Material m, bool dead)
    {
        if (m == null || m.shader != _shader) return m;
        if (!dead) return _alive.TryGetValue(m, out var a) && a != null ? a : m;
        if (_alive.ContainsKey(m)) return m;
        if (_dead.TryGetValue(m, out var d) && d != null) return d;
        d = new Material(m) { name = m.name + " dead" };
        d.SetFloat(PRim, 0f); d.SetFloat(PGlint, m.GetFloat(PGlint) * 0.2f); d.SetFloat(PFill, m.GetFloat(PFill) * 0.5f); d.SetFloat(PAir, 0f);
        d.SetColor(PEmission, Color.black);
        _dead[m] = d; _alive[d] = m;
        return d;
    }
}
