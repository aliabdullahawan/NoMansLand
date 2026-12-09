using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

// "Tools > NoMansLand > UI > Setup HUD": points Resources/HudCatalog at the Stylized FPS UI Lite parts the
// in-match HUD (GameHUD) builds itself from.
public static class HudSetup
{
    const string Pack = "Assets/ThirdParty/AssetsFromStore/StylizedFPSUI_Lite";
    const string CatPath = "Assets/_Project/Resources/HudCatalog.asset";

    [MenuItem("Tools/NoMansLand/UI/Setup HUD")]
    public static void Setup()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CatPath));
        var cat = AssetDatabase.LoadAssetAtPath<HudCatalog>(CatPath);
        if (cat == null) { cat = ScriptableObject.CreateInstance<HudCatalog>(); AssetDatabase.CreateAsset(cat, CatPath); }
        cat.hud = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "/Prefabs/Panel/Hud.prefab");
        cat.toast = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "/Prefabs/Sample/Toast.prefab");
        cat.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Pack + "/Font/Rajdhani-SemiBold SDF.asset");
        cat.fontBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Pack + "/Font/Rajdhani-Bold SDF.asset");
        Sprite Icon(string n) => AssetDatabase.LoadAssetAtPath<Sprite>(Pack + "/Sprites/Icons/Flat/HUD_Weapons/T_Icon_HudWeapons_" + n + ".png");
        cat.iconRifle = Icon("AssaultRifle");
        cat.iconShotgun = Icon("Shotgun");
        cat.iconSniper = Icon("SniperRifle");
        cat.iconPistol = Icon("Revolver");
        cat.iconGrenade = Icon("Grenade");
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        bool ok = cat.hud != null && cat.toast != null && cat.font != null && cat.iconRifle != null && cat.iconGrenade != null;
        if (ok) Debug.Log("[HudSetup] HudCatalog ready (Stylized FPS UI Lite)");
        else Debug.LogWarning($"[HudSetup] HudCatalog incomplete: hud {cat.hud != null}, toast {cat.toast != null}, font {cat.font != null}, icons {cat.iconRifle != null}/{cat.iconGrenade != null}");
    }
}
