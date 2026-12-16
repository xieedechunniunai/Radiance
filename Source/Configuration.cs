using BepInEx.Configuration;

namespace Radiance;

/// <summary>
/// Runtime configuration entries for Radiance.
/// </summary>
internal static class Configuration
{
    public static bool IsInitialized { get; private set; }

    // Button 1: mod master switch
    public static ConfigEntry<bool> EnableMod { get; private set; } = null!;

    // Button 2: language
    public static ConfigEntry<bool> UseEnglish { get; private set; } = null!;

    // Button 3: enable ImmortalLight content
    public static ConfigEntry<bool> EnableImmortalLight { get; private set; } = null!;

    // Button 4: fix vanilla Radiance
    public static ConfigEntry<bool> EnableVanillaRadianceFix { get; private set; } = null!;

    // Compatibility: shader remap pass (disable = use original HK1 shaders, may break on Mac)
    public static ConfigEntry<bool> EnableShaderCompatFix { get; private set; } = null!;

    // Compatibility: namespace tk2d collection names in GG_Radiance (for Patchwork skin mod)
    public static ConfigEntry<bool> EnableCollectionNamespace { get; private set; } = null!;

    // Compatibility: enable verbose compatibility diagnostics
    public static ConfigEntry<bool> EnableCompatDiagnostics { get; private set; } = null!;

    // UI: config panel toggle key
    public static ConfigEntry<string> ConfigPanelKey { get; private set; } = null!;

    internal static bool AllowEntry => IsInitialized && EnableMod.Value;
    public static bool IsModEnabled => Managers.RadianceSceneManager.Challenge != null || AllowEntry;
    public static bool IsImmortalLightEnabled => Managers.RadianceSceneManager.Challenge?.ImmortalLight
        ?? (AllowEntry && EnableImmortalLight.Value);
    public static bool IsVanillaRadianceFixEnabled => Managers.RadianceSceneManager.Challenge?.VanillaFix
        ?? (AllowEntry && EnableVanillaRadianceFix.Value);
    public static bool IsShaderCompatEnabled => IsModEnabled && EnableShaderCompatFix.Value;
    public static bool IsCollectionNamespaceEnabled => IsModEnabled && EnableCollectionNamespace.Value;
    public static bool IsCompatDiagnosticsEnabled => IsModEnabled && EnableCompatDiagnostics.Value;

    public static void Init(ConfigFile config)
    {
        if (IsInitialized)
        {
            return;
        }

        EnableMod = config.Bind(
            "General",
            "EnableMod",
            true,
            "[EN] Enable the entrance. Combat settings apply to the next challenge.\n[中] 控制挑战入口。战斗中调整选项将于下次挑战生效。"
        );

        EnableImmortalLight = config.Bind(
            "Features",
            "EnableImmortalLight",
            false,
            "[EN] Enable ImmortalLight content: Belltown entry point and custom GG_Radiance story flow.\n[中] 永恒之光内容：从 Belltown 进入入口及自定义剧情流程。"
        );

        EnableVanillaRadianceFix = config.Bind(
            "Features",
            "EnableVanillaRadianceFix",
            true,
            "[EN] Fix vanilla Absolute Radiance bugs: orphan orb damage after dissipate, getting hit during Death Ready→Final Impact transition.\n[中] 修复原版无上辐光 bug：Orb 消散后仍造成伤害、Death Ready 到 Final Impact 过渡期受伤等。"
        );

        EnableShaderCompatFix = config.Bind(
            "Compatibility",
            "EnableShaderCompatFix",
            true,
            "[EN] Runtime shader compatibility for HK1 assets. Disable to use original shaders (may break on Mac).\n[中] HK1 资源的运行时 shader 兼容。关闭则使用原版 shader（Mac 可能失效）。"
        );

        EnableCollectionNamespace = config.Bind(
            "Compatibility",
            "EnableCollectionNamespace",
            true,
            "[EN] Rename tk2d collections with (HK1) suffix for Patchwork skin mod compatibility.\n[中] 为 tk2d 图集添加 (HK1) 后缀，以兼容 Patchwork 皮肤 mod。"
        );

        EnableCompatDiagnostics = config.Bind(
            "Compatibility",
            "EnableCompatDiagnostics",
            false,
            "[EN] Emit verbose logs for shader and skin compatibility (for debugging).\n[中] 输出 shader/皮肤兼容相关的详细日志（用于调试）。"
        );

        ConfigPanelKey = config.Bind(
            "UI",
            "ConfigPanelKey",
            "F6",
            "[EN] Hotkey to open/close the in-game config panel.\n[中] 打开/关闭配置面板的快捷键。"
        );

        UseEnglish = config.Bind(
            "UI",
            "UseEnglish",
            false,
            "[EN] Use English in the in-game config panel.\n[中] 配置面板使用英文显示。"
        );

        IsInitialized = true;
    }

    public static void ResetToDefaults()
    {
        if (!IsInitialized)
        {
            return;
        }

        EnableMod.Value = (bool)EnableMod.DefaultValue;
        UseEnglish.Value = (bool)UseEnglish.DefaultValue;
        EnableImmortalLight.Value = (bool)EnableImmortalLight.DefaultValue;
        EnableVanillaRadianceFix.Value = (bool)EnableVanillaRadianceFix.DefaultValue;
        EnableShaderCompatFix.Value = (bool)EnableShaderCompatFix.DefaultValue;
        EnableCollectionNamespace.Value = (bool)EnableCollectionNamespace.DefaultValue;
        EnableCompatDiagnostics.Value = (bool)EnableCompatDiagnostics.DefaultValue;
        ConfigPanelKey.Value = (string)ConfigPanelKey.DefaultValue;
    }

    /// <summary>
    /// 解析配置面板快捷键，解析失败返回 KeyCode.F6
    /// </summary>
    public static UnityEngine.KeyCode GetConfigPanelKeyCode()
    {
        if (!IsInitialized || string.IsNullOrWhiteSpace(ConfigPanelKey.Value))
            return UnityEngine.KeyCode.F6;
        if (System.Enum.TryParse<UnityEngine.KeyCode>(ConfigPanelKey.Value.Trim(), true, out var key))
            return key;
        return UnityEngine.KeyCode.F6;
    }
}

