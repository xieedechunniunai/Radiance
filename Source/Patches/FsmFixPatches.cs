using System.Runtime.CompilerServices;
using Radiance.Managers;
using HarmonyLib;
using HutongGames.PlayMaker;
using Radiance.Tools;

namespace Radiance.Patches;

/// <summary>
/// FSM 修复补丁
/// 修复从 AssetBundle 加载的场景中 FSM 事件处理组件缺失的问题
/// </summary>
[HarmonyPatch]
internal static class FsmFixPatches
{
    // 对象池反复启用同一个 FSM 时，无需重跑所有 Action 的预处理。弱键不保留已卸载场景。
    private static readonly ConditionalWeakTable<Fsm, object> Prepared = new();

    /// <summary>
    /// 修复初始禁用的 GameObject 激活后 FSM 事件处理组件缺失的问题
    /// 原因：物体禁用时预处理，某些 Action 的 OnPreprocess 无法正确初始化
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayMakerFSM), "OnEnable")]
    private static void FixFsmEventHandlersOnEnable(PlayMakerFSM __instance)
    {
        // OnEnable 可能早于 activeSceneChanged，检查对象所属场景。
        if (RadianceSceneManager.Challenge == null || __instance == null ||
            __instance.gameObject.scene.name != RadianceChallenge.Room) return;

        try
        {
            var fsm = __instance.Fsm;
            if (fsm == null || fsm.States == null || Prepared.TryGetValue(fsm, out _))
                return;

            foreach (var state in fsm.States)
            {
                if (state?.Actions == null)
                    continue;

                foreach (var action in state.Actions)
                {
                    if (action == null)
                        continue;

                    try
                    {
                        action.OnPreprocess();
                    }
                    catch
                    {
                        // 忽略预处理错误
                    }
                }
            }

            __instance.AddEventHandlerComponents();
            Prepared.Add(fsm, new object());
        }
        catch (System.Exception ex)
        {
            Log.Debug(
                $"[FsmFixPatch] 修复 FSM 事件处理组件失败: {__instance.gameObject.name}/{__instance.FsmName} - {ex.Message}"
            );
        }
    }
}
