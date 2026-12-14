using System;
using UnityEditor;
using UnityEngine;

// Xybrid > Avatar Demo > Build Interface Skin (docs/interface.md): loads or creates the skin asset and points its sprite
// fields at the staged Synty INTERFACE Dark Fantasy HUD sprites (tools/setup_synty_hud.py). Only the sprite fields are
// written; tuning values stay as they are. The asset holds GUID references only, never the art. Batch mode:
// -executeMethod XybridInterfaceSkin.Build.
public static class XybridInterfaceSkin
{
    public const string AssetPath = "Assets/XybridAvatarDemo/Resources/" + GatekeeperSkin.ResourceName + ".asset";
    private const string Sprites = "Assets/Synty/InterfaceDarkFantasyHUD/Sprites/";

    [MenuItem("Xybrid/Avatar Demo/Build Interface Skin")]
    public static void Build()
    {
        Sprite Load(string relative)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Sprites + relative);
            if (sprite == null) throw new InvalidOperationException("Stage the pack first: python3 tools/setup_synty_hud.py --from <pack> (missing " + Sprites + relative + ").");
            return sprite;
        }
        try
        {
            var frame = Load("DarkFantasy/SPR_DarkFantasy_Frame_Box_Medium_12.png");
            var fill = Load("DarkFantasy/SPR_DarkFantasy_Frame_Box_Medium_01_Background.png");
            var barLeft = Load("DarkFantasy/SPR_DarkFantasy_Bar_04_Left.png");
            var barRight = Load("DarkFantasy/SPR_DarkFantasy_Bar_04_Right.png");
            var barBottom = Load("DarkFantasy/SPR_DarkFantasy_Bar_13.png");
            var parchment = Load("HUD/SPR_HUD_DarkFantasy_Bar_Parchment_01.png");
            var skin = AssetDatabase.LoadAssetAtPath<GatekeeperSkin>(AssetPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<GatekeeperSkin>();
                AssetDatabase.CreateAsset(skin, AssetPath);
            }
            Undo.RecordObject(skin, "Build interface skin");
            skin.frame = frame; skin.fill = fill; skin.barLeft = barLeft; skin.barRight = barRight; skin.barBottom = barBottom; skin.parchment = parchment;
            EditorUtility.SetDirty(skin);
            AssetDatabase.SaveAssets();
            Debug.Log("[Interface] Skin built: " + AssetPath + " references the staged Dark Fantasy sprites.");
        }
        catch (InvalidOperationException error)
        {
            Debug.LogWarning("[Interface] " + error.Message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
