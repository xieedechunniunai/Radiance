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

    public static bool IsModEnabled => IsInitialized && EnableMod.Value;
    public static bool IsImmortalLightEnabled => IsModEnabled && EnableImmortalLight.Value;
    public static bool IsVanillaRadianceFixEnabled => IsModEnabled && EnableVanillaRadianceFix.Value;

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
            "Master switch for this mod."
        );

        EnableImmortalLight = config.Bind(
            "Features",
            "EnableImmortalLight",
            true,
            "Enable ImmortalLight content (Belltown entry and custom GG_Radiance flow)."
        );

        EnableVanillaRadianceFix = config.Bind(
            "Features",
            "EnableVanillaRadianceFix",
            true,
            "Enable compatibility fixes for vanilla Absolute Radiance."
        );

        UseEnglish = config.Bind(
            "UI",
            "UseEnglish",
            false,
            "Use English in the in-game config panel."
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
    }
}

