using System;
using HarmonyLib;
using Radiance.Managers;

namespace Radiance.Patches;

/// <summary>
/// 死亡照常播放演出、保存并通过 ReadyForRespawn 离开挑战。保护不依赖总开关，
/// 也不使用已在 BeginSceneTransition 清空的 IsInCustomScene 判断最后一帧。
/// </summary>
[HarmonyPatch]
internal static class MemoryScenePatches
{
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(GameManager), "IsMemoryScene", new Type[0])]
    private static void ForceMemoryInCustomScene(ref bool __result)
    {
        if (RadianceSceneManager.Challenge?.InRoom == true) __result = true;
    }

    // Die 是迭代器。创建迭代器时写入第一个参数，避免只依赖稍后执行的区域查询。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(HeroController), "Die")]
    private static void ForceNonLethal(ref bool __0)
    {
        if (RadianceSceneManager.Challenge?.InRoom == true) __0 = true;
    }

    // PlayerDead 会在存档之前读取 Dead 来决定是否进入 PermaDeath 场景。
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    [HarmonyPatch(typeof(GameManager), "PlayerDead")]
    private static void BeforeRespawnDecision() => RadianceSceneManager.Challenge?.ProtectSteel();

    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(GameManager), "PreparePlayerDataForSave")]
    private static void BeforeSave() => RadianceSceneManager.Challenge?.ProtectSteel();
}
