using TMPro;
using UnityEngine;

// What the in-match HUD (GameHUD) is built from: the Stylized FPS UI Lite prefabs, weapon icons and fonts.
// Lives in Resources; filled by "Tools > NoMansLand > UI > Setup HUD".
public class HudCatalog : ScriptableObject
{
    public GameObject hud;          // Prefabs/Panel/Hud: health bar, weapon slots, crosshair, low-health vignette
    public GameObject toast;        // Prefabs/Sample/Toast: a short message that removes itself
    public TMP_FontAsset font;      // Rajdhani SemiBold
    public TMP_FontAsset fontBold;  // Rajdhani Bold
    public Sprite iconRifle, iconShotgun, iconSniper, iconPistol, iconGrenade;
    public Sprite[] grenadeIcons = new Sprite[5];   // pictures of the grenade models, GrenadeType order (Render HUD Icons)

    static HudCatalog _i;
    public static HudCatalog I
    {
        get
        {
            if (_i == null) _i = Resources.Load<HudCatalog>("HudCatalog");
            return _i;
        }
    }
}
