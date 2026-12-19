using System.Collections.Generic;
using UnityEngine;

// The HUD pictures in Resources/HudIcons: the button icons cut from the HUD reference sheets, the glass button bases,
// the move stick, the body figure. Imported as sprites that keep full size at every graphics level (HudIconImport).
public static class HudArt
{
    static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();

    public static Sprite Get(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_cache.TryGetValue(name, out var s) && s != null) return s;
        s = Resources.Load<Sprite>("HudIcons/" + name);
        if (s == null)
        {
            var t = Resources.Load<Texture2D>("HudIcons/" + name);       // imported as a plain texture: make a sprite
            if (t != null) s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 100f);
        }
        _cache[name] = s;
        return s;
    }

    /// <summary>The icon of each throwable (GrenadeType order; the stun grenade is no longer carried).</summary>
    public static readonly string[] Nades = { "frag", "flash", "flash", "smoke", "molotov" };
}
