using UnityEngine;

// The burning rag of a molotov (on FX_Molotov's "Flame" ball). In play it hides the ball - a bright sphere that bloomed
// into a white disc right in front of the camera - and lights a small flame in its place: the particle pack's animated
// TinyFlame (EnvCatalog fireSmall "Env_TinyFlames") at rag size, simulated in the bottle's own space so it stays on the
// rag in the hand and in flight; the bottle's "Glow" light flickers with it. Without the pack the ball stays.
[DisallowMultipleComponent]
public class RagFlame : MonoBehaviour
{
    [Tooltip("Size of the flame sprites in metres (the flame fills about two thirds of a sprite)")]
    public float size = 0.085f;

    const float PackSize = 0.625f;        // the pack's flames are 0.5 - 0.75 m
    static Material _mat;                 // the pack's flame material without soft particles (no depth on the first-person camera)

    Light _glow;
    float _glowBase, _seed;

    void Start()
    {
        _seed = Random.value * 100f;
        var root = transform.parent != null ? transform.parent : transform;
        _glow = root.GetComponentInChildren<Light>(true);
        if (_glow != null) _glowBase = _glow.intensity;

        var prefab = Pick();
        if (prefab == null || prefab.GetComponentInChildren<ParticleSystem>(true) == null) return;
        var ball = GetComponent<Renderer>();
        if (ball != null) ball.enabled = false;

        var fx = Instantiate(prefab, root, false);
        fx.name = "RagFlameFX";
        foreach (var t in fx.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;   // the first-person layer in the hand
        foreach (var au in fx.GetComponentsInChildren<AudioSource>(true)) Destroy(au);
        foreach (var l in fx.GetComponentsInChildren<Light>(true)) Destroy(l);
        var tr = fx.transform;
        tr.localPosition = transform.localPosition - Vector3.up * (transform.localScale.y * 0.3f);   // the flame's foot in the rag
        tr.localRotation = Quaternion.Euler(-90f, 0f, 0f);                                              // the pack's emitter circle lies flat
        float k = Mathf.Max(1e-4f, Mathf.Abs(root.lossyScale.y));
        tr.localScale = Vector3.one * (size / PackSize / k);

        foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;      // world space would leave flames hanging in the air
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var shape = ps.shape;
            if (shape.enabled) shape.radius = Mathf.Min(shape.radius, 0.08f);  // a rag, not a ground fire
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (r.sharedMaterial != null)
                {
                    if (_mat == null)
                    {
                        _mat = new Material(r.sharedMaterial) { name = r.sharedMaterial.name + " (rag)" };
                        _mat.DisableKeyword("_SOFTPARTICLES_ON");
                        if (_mat.HasProperty("_SoftParticlesEnabled")) _mat.SetFloat("_SoftParticlesEnabled", 0f);
                    }
                    r.sharedMaterial = _mat;
                }
            }
            ps.Play(true);
        }
    }

    static GameObject Pick()
    {
        var ec = EnvCatalog.I;
        if (ec == null || ec.fireSmall == null) return null;
        foreach (var p in ec.fireSmall) if (p != null && p.name.Contains("TinyFlame")) return p;
        return null;
    }

    void Update()
    {
        if (_glow == null) return;
        _glow.intensity = _glowBase * (0.7f + 0.6f * Mathf.PerlinNoise(_seed, Time.time * 9f));
    }
}
