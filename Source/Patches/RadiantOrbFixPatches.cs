using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using Radiance.Behaviours.Fixed;
using UnityEngine;

namespace Radiance.Patches;

/// <summary>
/// 修复 Radiant Orb 在空中自然消散后仍保留碰撞箱并伤害玩家的原版 bug。
/// 在 SpawnObjectFromGlobalPool 生成 Radiant Orb 时挂载 RadiantOrbDissipateFixBehavior。
/// </summary>
[HarmonyPatch]
internal static class RadiantOrbFixPatches
{
    private const string RadiantOrbName = "Radiant Orb";

    [HarmonyPostfix]
    [HarmonyPatch(typeof(SpawnObjectFromGlobalPool), nameof(SpawnObjectFromGlobalPool.OnEnter))]
    private static void OnRadiantOrbSpawned(SpawnObjectFromGlobalPool __instance)
    {
        if (Managers.RadianceSceneManager.Challenge?.InRoom != true || !Configuration.IsVanillaRadianceFixEnabled)
            return;

        var spawned = __instance.storeObject?.Value;
        if (spawned == null)
            return;

        if (!spawned.name.Contains(RadiantOrbName))
            return;

        if (spawned.GetComponent<RadiantOrbDissipateFixBehavior>() != null)
            return;

        spawned.AddComponent<RadiantOrbDissipateFixBehavior>();
    }
}
