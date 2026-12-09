using UnityEngine;

// What kind of place a point of the map is (baked by the map builder): snow, forest, town, port, trenches, desert,
// closeness to the open sea and to inland water. Ambience and weather blend by it (e.g. cold wind up in the snow pass,
// waves near the beach, snow instead of rain on the mountains).
public class ZoneMap : MonoBehaviour
{
    public const int Channels = 8;
    public const int Snow = 0, Forest = 1, Town = 2, Port = 3, South = 4, Desert = 5, Sea = 6, Water = 7;

    public float origin = -256f, size = 512f;
    public int res = 64;
    [HideInInspector] public byte[] data = new byte[0];   // res * res * Channels, 0..255

    static ZoneMap _i;
    public static bool Has => _i != null && _i.data != null && _i.data.Length == _i.res * _i.res * Channels;

    void OnEnable() { _i = this; }
    void OnDisable() { if (_i == this) _i = null; }

    public struct Zone
    {
        public float snow, forest, town, port, south, desert, sea, water;
    }

    public static Zone At(Vector3 p)
    {
        var z = new Zone();
        if (!Has) return z;
        var m = _i;
        float fx = Mathf.Clamp((p.x - m.origin) / m.size * m.res - 0.5f, 0f, m.res - 1.001f);
        float fz = Mathf.Clamp((p.z - m.origin) / m.size * m.res - 0.5f, 0f, m.res - 1.001f);
        int x0 = (int)fx, z0 = (int)fz, x1 = Mathf.Min(x0 + 1, m.res - 1), z1 = Mathf.Min(z0 + 1, m.res - 1);
        float tx = fx - x0, tz = fz - z0;
        float S(int c)
        {
            float a = Mathf.Lerp(m.Get(x0, z0, c), m.Get(x1, z0, c), tx);
            float b = Mathf.Lerp(m.Get(x0, z1, c), m.Get(x1, z1, c), tx);
            return Mathf.Lerp(a, b, tz);
        }
        z.snow = S(Snow); z.forest = S(Forest); z.town = S(Town); z.port = S(Port);
        z.south = S(South); z.desert = S(Desert); z.sea = S(Sea); z.water = S(Water);
        return z;
    }

    float Get(int x, int z, int c) => data[(z * res + x) * Channels + c] / 255f;
}
