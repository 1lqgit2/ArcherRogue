using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 珊瑚主题换肤：外部替换 PNG 内容后，用这里强制重新导入（保留 .meta 与引用）
/// </summary>
public static class CoralReskin
{
    static readonly string[] PATHS =
    {
        "Assets/The Archer/Sprites/UI/Generic/ui_archer_logo.png",
        "Assets/The Archer/Sprites/UI/Generic/ui_game_icon.png",
        "Assets/The Archer/Sprites/UI/Generic/ui_symbol_round.png",
        "Assets/The Archer/Sprites/UI/Main Menu/ui_background_blue.png",
        "Assets/The Archer/Sprites/UI/Main Menu/ui_stage_1_preview.png",
        "Assets/The Archer/Sprites/UI/Main Menu/ui_stage_2_preview.png",
        "Assets/The Archer/Sprites/UI/Main Menu/ui_stage_locked_preview.png",
        "Assets/The Archer/Textures/Environments/env_temple_background.png",
        "Assets/The Archer/Textures/Environments/env_chamber_background.png",
        "Assets/The Archer/Textures/Environments/env_chamber_background_frozen.png",
        "Assets/AdSDK/AdSDK/Resources/侧边栏底板.png",
        "Assets/AdSDK/AdSDK/Resources/logo.png",
        "Assets/The Archer/Sprites/UI/Game/Ability Selector/ui_background_gradient.png",
    };

    [MenuItem("Tools/珊瑚主题/重新导入换肤贴图", false, 1)]
    public static void ReimportAll()
    {
        int n = 0;
        AssetDatabase.StartAssetEditing();
        foreach (var p in PATHS)
        {
            if (!File.Exists(p)) { Debug.LogWarning("[珊瑚主题] 缺失：" + p); continue; }
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            n++;
        }
        AssetDatabase.StopAssetEditing();
        AssetDatabase.Refresh();
        Debug.Log($"[珊瑚主题] 已重新导入 {n} 张贴图。");
    }
}
