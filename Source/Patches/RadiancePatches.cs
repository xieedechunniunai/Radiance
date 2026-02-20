using System;
using System.Collections.Generic;
using HarmonyLib;
using HutongGames.PlayMaker;
using Radiance.Behaviours.Common;
using Radiance.Behaviours.Fixed;
using Radiance.Behaviours.ImmortalLight;
using Radiance.Tools;
using UnityEngine;

namespace Radiance.Patches;

/// <summary>
/// Radiance 核心补丁
/// 在 Absolute Radiance 的各个 FSM 启动时挂载自定义 MonoBehaviour
/// </summary>
[HarmonyPatch]
internal static class RadiancePatches
{
    private const string TargetGameObjectName = "Absolute Radiance";
    private const string TargetControlFsmName = "Control";

    /// <summary>
    /// FSM 处理器委托
    /// </summary>
    /// <param name="fsm">目标 PlayMakerFSM</param>
    public delegate void FsmHandler(PlayMakerFSM fsm);

    /// <summary>
    /// FSM 名称 -> 处理器映射表
    /// </summary>
    private static readonly Dictionary<string, FsmHandler> FsmHandlers = new()
    {
        // Control FSM - 主控制逻辑
        { TargetControlFsmName, HandleControlFsm },
        
        // 后续可在此添加其他 FSM 的处理器
        // { "Attack Control", HandleAttackControlFsm },
        // { "Phase Control", HandlePhaseControlFsm },
    };

    /// <summary>
    /// 在 PlayMakerFSM.Start 前挂载自定义组件
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayMakerFSM), "Start")]
    private static void MountRadianceBehaviours(PlayMakerFSM __instance)
    {
        if (!Configuration.IsModEnabled)
            return;

        if (__instance == null)
            return;

        // 匹配目标 GameObject
        if (__instance.gameObject.name != TargetGameObjectName)
            return;


        // 查找对应 FSM 的处理器
        if (!FsmHandlers.TryGetValue(__instance.FsmName, out var handler))
            return;

        Log.Info($"[RadiancePatch] 发现目标 FSM: {TargetGameObjectName}/{__instance.FsmName}");

        try
        {
            handler(__instance);
        }
        catch (Exception ex)
        {
            Log.Error($"[RadiancePatch] 处理 FSM [{__instance.FsmName}] 失败: {ex.Message}");
        }
    }

    #region FSM Handlers

    /// <summary>
    /// Control FSM 处理器
    /// </summary>
    private static void HandleControlFsm(PlayMakerFSM fsm)
    {
        SyncImmortalLightBehaviour(fsm);
        SyncVanillaRadianceFixBehaviour(fsm);

        // 挂载返回行为组件
        MountBehaviour<RadianceReturnOnDialogueBehavior>(fsm, b => b.Initialize(fsm));
    }

    // 后续可添加其他 FSM 处理器
    // private static void HandleAttackControlFsm(PlayMakerFSM fsm) { }
    // private static void HandlePhaseControlFsm(PlayMakerFSM fsm) { }

    #endregion

    #region Helper Methods

    /// <summary>
    /// 通用组件挂载方法
    /// </summary>
    /// <typeparam name="T">MonoBehaviour 类型</typeparam>
    /// <param name="fsm">目标 FSM</param>
    /// <param name="initializer">初始化回调（可选）</param>
    /// <returns>挂载的组件实例</returns>
    private static T MountBehaviour<T>(PlayMakerFSM fsm, Action<T>? initializer = null) where T : UnityEngine.MonoBehaviour
    {
        var component = fsm.gameObject.GetComponent<T>();
        if (component == null)
        {
            component = fsm.gameObject.AddComponent<T>();
            Log.Info($"[RadiancePatch] 已挂载 {typeof(T).Name} 组件");
        }

        initializer?.Invoke(component);
        return component;
    }

    private static void UnmountBehaviour<T>(PlayMakerFSM fsm) where T : UnityEngine.MonoBehaviour
    {
        var component = fsm.gameObject.GetComponent<T>();
        if (component == null)
        {
            return;
        }

        UnityEngine.Object.Destroy(component);
        Log.Info($"[RadiancePatch] 已卸载 {typeof(T).Name} 组件");
    }

    private static void SyncImmortalLightBehaviour(PlayMakerFSM fsm)
    {
        if (Configuration.IsImmortalLightEnabled)
        {
            MountBehaviour<RadianceImmortalLightBehavior>(fsm, b => b.Initialize(fsm));
            return;
        }

        UnmountBehaviour<RadianceImmortalLightBehavior>(fsm);
    }

    /// <summary>
    /// “修复原版辐光”配置项对应的占位 Behavior 挂载逻辑。
    /// </summary>
    private static void SyncVanillaRadianceFixBehaviour(PlayMakerFSM fsm)
    {
        if (Configuration.IsModEnabled && Configuration.EnableVanillaRadianceFix.Value)
        {
            MountBehaviour<RadianceVanillaFixPlaceholderBehavior>(fsm, b => b.Initialize(fsm));
            return;
        }

        UnmountBehaviour<RadianceVanillaFixPlaceholderBehavior>(fsm);
    }

    /// <summary>
    /// 根据当前配置刷新场景内 Absolute Radiance/Control 的功能行为挂载状态。
    /// </summary>
    public static void RefreshFeatureBehavioursInScene()
    {
        var fsms = UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        foreach (var fsm in fsms)
        {
            if (fsm == null)
            {
                continue;
            }

            if (fsm.gameObject.name != TargetGameObjectName || fsm.FsmName != TargetControlFsmName)
            {
                continue;
            }

            SyncImmortalLightBehaviour(fsm);
            SyncVanillaRadianceFixBehaviour(fsm);
        }
    }

    /// <summary>
    /// 向后兼容：保留旧方法名，内部统一走功能刷新入口。
    /// </summary>
    public static void RefreshImmortalLightBehavioursInScene()
    {
        RefreshFeatureBehavioursInScene();
    }

    /// <summary>
    /// 运行时注册 FSM 处理器（供外部模块扩展）
    /// </summary>
    /// <param name="fsmName">FSM 名称</param>
    /// <param name="handler">处理器</param>
    public static void RegisterFsmHandler(string fsmName, FsmHandler handler)
    {
        if (FsmHandlers.ContainsKey(fsmName))
        {
            Log.Warn($"[RadiancePatch] FSM 处理器 [{fsmName}] 已存在，将被覆盖");
        }
        FsmHandlers[fsmName] = handler;
        Log.Info($"[RadiancePatch] 已注册 FSM 处理器: {fsmName}");
    }

    /// <summary>
    /// 运行时注销 FSM 处理器
    /// </summary>
    /// <param name="fsmName">FSM 名称</param>
    public static void UnregisterFsmHandler(string fsmName)
    {
        if (FsmHandlers.Remove(fsmName))
        {
            Log.Info($"[RadiancePatch] 已注销 FSM 处理器: {fsmName}");
        }
    }

    #endregion
}
