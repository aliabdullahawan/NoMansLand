using UnityEngine;

// One blood decal (Gore): a pool spreads from its deepest point over `grow` seconds, stays, then dries away from its
// edges over the last few seconds and is removed. Done with the material's alpha cut-off (the texture's alpha is the
// blood's depth): no extra textures, no transparency sorting.
public class BloodDecal : MonoBehaviour
{
    const float DryTime = 4f;
    static readonly int CutoffId = Shader.PropertyToID("_Cutoff");

    MeshRenderer _r;
    MaterialPropertyBlock _mpb;
    float _born, _life, _grow;

    public void Init(MeshRenderer r, float life, float grow)
    {
        _r = r; _life = Mathf.Max(1f, life); _grow = Mathf.Max(0f, grow);
        _born = Time.time;
        _mpb = new MaterialPropertyBlock();
        Cut(_grow > 0f ? 0.97f : 0.5f);
        // nothing to animate between spreading and drying
        if (_grow <= 0f) { enabled = false; Invoke(nameof(Dry), _life); }
    }

    void Dry() { enabled = true; }

    void Update()
    {
        float age = Time.time - _born;
        if (age < _grow)
        {
            // spreads fast at first, then slows (blood soaking out)
            float t = 1f - (1f - age / _grow) * (1f - age / _grow);
            Cut(Mathf.Lerp(0.97f, 0.5f, t));
            return;
        }
        if (age < _life)
        {
            Cut(0.5f);
            enabled = false;
            Invoke(nameof(Dry), _life - age);
            return;
        }
        float d = (age - _life) / DryTime;
        if (d >= 1f) { Destroy(gameObject); return; }
        Cut(Mathf.Lerp(0.5f, 1f, d));
    }

    void Cut(float c)
    {
        if (_r == null) return;
        _mpb.SetFloat(CutoffId, c);
        _r.SetPropertyBlock(_mpb);
    }
}
