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
    private bool _showGui;
    private Vector2 _scrollPosition;
    private Rect _windowRect = new(20f, 20f, 480f, 420f);

    private readonly Dictionary<string, string> _texts = new()
    {
        { "window_title_cn", "Radiance 配置面板" },
        { "window_title_en", "Radiance Config Panel" },

        { "language_cn", "语言" },
        { "language_en", "Language" },

        { "enable_mod_cn", "模组总开关" },
        { "enable_mod_en", "Enable Mod" },
        { "enable_mod_desc_cn", "控制挑战入口。战斗设置下次挑战生效" },
        { "enable_mod_desc_en", "Combat changes apply on the next entry" },

        { "enable_immortal_cn", "启用永恒之光" },
        { "enable_immortal_en", "Enable ImmortalLight" },
        { "enable_immortal_desc_cn", "下次进入时挑战永恒之光" },
        { "enable_immortal_desc_en", "Challenge Immortal Light on next entry" },

        { "enable_vanilla_fix_cn", "修复原版辐光" },
        { "enable_vanilla_fix_en", "Fix Vanilla Radiance" },
        { "enable_vanilla_fix_desc_cn", "光球消散后仍造成伤害、P4动画过渡期受伤BUG修复" },
        { "enable_vanilla_fix_desc_en", "Orb damage after dissipate, hit during Final Impact transition, etc." },

        { "enable_shader_compat_cn", "Shader 兼容" },
        { "enable_shader_compat_en", "Shader Compatibility" },
        { "enable_shader_compat_desc_cn", "HK1 资源运行时 shader 修复，关闭 Mac 可能失效" },
        { "enable_shader_compat_desc_en", "Runtime fix for HK1 shaders. Off may break on Mac" },

        { "enable_collection_namespace_cn", "图集命名空间" },
        { "enable_collection_namespace_en", "Collection Namespace" },
        { "enable_collection_namespace_desc_cn", "为 Patchwork 皮肤 mod 隔离 tk2d 图集" },
        { "enable_collection_namespace_desc_en", "Isolate tk2d collections for Patchwork skin mod" },

        { "enable_compat_diagnostics_cn", "兼容诊断日志" },
        { "enable_compat_diagnostics_en", "Compatibility Diagnostics" },
        { "enable_compat_diagnostics_desc_cn", "输出 shader/皮肤兼容详细日志（调试用）" },
        { "enable_compat_diagnostics_desc_en", "Verbose logs for shader/skin compatibility (debug)" },

        { "apply_cn", "应用并保存" },
        { "apply_en", "Apply & Save" },

        { "reset_cn", "恢复默认值" },
        { "reset_en", "Reset Defaults" },

        { "close_cn", "关闭面板" },
        { "close_en", "Close Panel" },

        { "tip_cn", "打开/关闭配置面板" },
        { "tip_en", "Open/close config panel" },
        { "config_key_cn", "快捷键" },
        { "config_key_en", "Hotkey" },
    };

    private void Update()
    {
        if (Configuration.IsInitialized && Input.GetKeyDown(Configuration.GetConfigPanelKeyCode()))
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
        const float scrollHeight = 300f;
        _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, GUILayout.Height(scrollHeight));

        DrawLanguageSwitch();
        GUILayout.Space(8f);

        DrawToggleRow(GetText("enable_mod"), GetText("enable_mod_desc"), Configuration.EnableMod);
        DrawToggleRow(GetText("enable_immortal"), GetText("enable_immortal_desc"), Configuration.EnableImmortalLight);
        DrawToggleRow(GetText("enable_vanilla_fix"), GetText("enable_vanilla_fix_desc"), Configuration.EnableVanillaRadianceFix);
        DrawToggleRow(GetText("enable_shader_compat"), GetText("enable_shader_compat_desc"), Configuration.EnableShaderCompatFix);
        DrawToggleRow(GetText("enable_collection_namespace"), GetText("enable_collection_namespace_desc"), Configuration.EnableCollectionNamespace);
        DrawToggleRow(GetText("enable_compat_diagnostics"), GetText("enable_compat_diagnostics_desc"), Configuration.EnableCompatDiagnostics);

        GUILayout.Space(8f);
        DrawConfigKeyRow();

        GUILayout.Space(10f);
        GUILayout.Label(GetText("tip") + ": " + (Configuration.ConfigPanelKey?.Value ?? "F6"));

        GUILayout.EndScrollView();

        GUILayout.Space(8f);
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

    private static void DrawToggleRow(string label, string? description, BepInEx.Configuration.ConfigEntry<bool> entry)
    {
        bool next = GUILayout.Toggle(entry.Value, label);
        if (next != entry.Value)
        {
            entry.Value = next;
        }
        if (!string.IsNullOrEmpty(description))
        {
            var prevColor = GUI.color;
            GUI.color = new Color(0.7f, 0.7f, 0.7f);
            GUILayout.Label(description, GUI.skin.label);
            GUI.color = prevColor;
        }
    }

    private void DrawConfigKeyRow()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(GetText("config_key"), GUILayout.Width(80f));
        string next = GUILayout.TextField(Configuration.ConfigPanelKey?.Value ?? "F6", GUILayout.Width(80f));
        if (!string.IsNullOrWhiteSpace(next) && !string.Equals(next, Configuration.ConfigPanelKey?.Value, StringComparison.Ordinal))
        {
            Configuration.ConfigPanelKey!.Value = next.Trim();
        }
        GUILayout.EndHorizontal();
    }

    private void ApplyAndSave()
    {
        try
        {
            RadiancePlugin.Instance?.Config.Save();
            Log.InfoAlways("[ConfigUI] Applied and saved configuration.");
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
            Log.InfoAlways("[ConfigUI] Reset configuration to defaults.");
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

