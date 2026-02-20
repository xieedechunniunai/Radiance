using System;
using System.Collections.Generic;
using Radiance.Tools;
using UnityEngine;

namespace Radiance;

/// <summary>
/// Minimal in-game config panel (F2).
/// </summary>
internal sealed class ConfigUI : MonoBehaviour
{
    private const KeyCode ToggleKey = KeyCode.F2;

    private bool _showGui;
    private Rect _windowRect = new(20f, 20f, 460f, 320f);

    private readonly Dictionary<string, string> _texts = new()
    {
        { "window_title_cn", "Radiance 配置面板" },
        { "window_title_en", "Radiance Config Panel" },

        { "language_cn", "语言" },
        { "language_en", "Language" },

        { "enable_mod_cn", "Mod 总开关" },
        { "enable_mod_en", "Enable Mod" },

        { "enable_immortal_cn", "是否启用永恒之光" },
        { "enable_immortal_en", "Enable ImmortalLight" },

        { "enable_vanilla_fix_cn", "是否修复原版辐光" },
        { "enable_vanilla_fix_en", "Fix Vanilla Radiance" },

        { "apply_cn", "应用并保存" },
        { "apply_en", "Apply & Save" },

        { "reset_cn", "恢复默认值" },
        { "reset_en", "Reset Defaults" },

        { "close_cn", "关闭面板" },
        { "close_en", "Close Panel" },

        { "tip_cn", "F2 打开/关闭" },
        { "tip_en", "F2 to open/close" },
    };

    private void Update()
    {
        if (Input.GetKeyDown(ToggleKey))
        {
            _showGui = !_showGui;
        }
    }

    private void OnGUI()
    {
        if (!_showGui || !Configuration.IsInitialized)
        {
            return;
        }

        _windowRect = GUI.Window(GetInstanceID(), _windowRect, DrawWindow, GetText("window_title"));
    }

    private void DrawWindow(int windowId)
    {
        DrawLanguageSwitch();
        GUILayout.Space(8f);

        DrawToggleRow(GetText("enable_mod"), Configuration.EnableMod);
        DrawToggleRow(GetText("enable_immortal"), Configuration.EnableImmortalLight);
        DrawToggleRow(GetText("enable_vanilla_fix"), Configuration.EnableVanillaRadianceFix);

        GUILayout.Space(10f);
        GUILayout.Label(GetText("tip"));

        GUILayout.Space(10f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(GetText("apply")))
        {
            ApplyAndSave();
        }

        if (GUILayout.Button(GetText("reset")))
        {
            ResetToDefaults();
        }

        if (GUILayout.Button(GetText("close")))
        {
            _showGui = false;
        }
        GUILayout.EndHorizontal();

        GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
    }

    private void DrawLanguageSwitch()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(GetText("language"), GUILayout.Width(80f));

        bool isEnglish = Configuration.UseEnglish.Value;
        if (GUILayout.Button("中文", isEnglish ? GUI.skin.button : GUI.skin.box))
        {
            Configuration.UseEnglish.Value = false;
        }

        if (GUILayout.Button("ENGLISH", isEnglish ? GUI.skin.box : GUI.skin.button))
        {
            Configuration.UseEnglish.Value = true;
        }

        GUILayout.EndHorizontal();
    }

    private static void DrawToggleRow(string label, BepInEx.Configuration.ConfigEntry<bool> entry)
    {
        bool next = GUILayout.Toggle(entry.Value, label);
        if (next != entry.Value)
        {
            entry.Value = next;
        }
    }

    private void ApplyAndSave()
    {
        try
        {
            RadiancePlugin.Instance?.Config.Save();
            Log.Info("[ConfigUI] Applied and saved configuration.");
        }
        catch (Exception ex)
        {
            Log.Error($"[ConfigUI] Failed to apply config: {ex.Message}");
        }
    }

    private void ResetToDefaults()
    {
        try
        {
            Configuration.ResetToDefaults();
            RadiancePlugin.Instance?.Config.Save();
            Log.Info("[ConfigUI] Reset configuration to defaults.");
        }
        catch (Exception ex)
        {
            Log.Error($"[ConfigUI] Failed to reset config: {ex.Message}");
        }
    }

    private string GetText(string key)
    {
        string suffix = Configuration.UseEnglish.Value ? "_en" : "_cn";
        return _texts.TryGetValue(key + suffix, out string? text) ? text : key;
    }
}

