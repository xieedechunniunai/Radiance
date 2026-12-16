using HarmonyLib;
using Radiance.Managers;

namespace Radiance.Patches;

/// <summary>
/// 自定义场景中禁用 Godfinder 图标相关 Action，避免空引用
/// </summary>
[HarmonyPatch]
internal static class GodfinderIconPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(ShowGodfinderIcon), "OnEnter")]
    private static bool SkipShowGodfinderIcon(ShowGodfinderIcon __instance)
    {
        if (RadianceSceneManager.Challenge?.InRoom != true) return true;
        // 跳过一代图标显示时也要结束动作，避免阻塞 FINISHED。
        __instance.Finish();
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GodfinderIcon), "Show")]
    private static bool SkipHideGodfinderIcon(ref System.Collections.IEnumerator __result)
    {
        if (RadianceSceneManager.Challenge?.InRoom != true) return true;
        __result = SkipDisplay();
        return false;
    }

    private static System.Collections.IEnumerator SkipDisplay() { yield break; }
}
