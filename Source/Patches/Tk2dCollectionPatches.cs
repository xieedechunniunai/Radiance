using HarmonyLib;
using Radiance.Managers;

namespace Radiance.Patches;

/// <summary>
/// Ensures collection names are namespaced before third-party postfix patches (e.g. skin loaders) run.
/// </summary>
[HarmonyPatch]
internal static class Tk2dCollectionPatches
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    [HarmonyPatch(typeof(tk2dSpriteCollectionData), "Init")]
    private static void NamespaceBeforeInit(tk2dSpriteCollectionData __instance)
    {
        if (!Configuration.IsModEnabled)
        {
            return;
        }

        SkinCompatibilityService.TryNamespaceBeforeCollectionInit(__instance, "tk2d.Init.Prefix");
    }
}
