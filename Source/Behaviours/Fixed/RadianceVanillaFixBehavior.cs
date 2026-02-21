using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using Radiance.Managers;
using Radiance.Tools;
using Satchel;
using Satchel.Futils;
using UnityEngine;

namespace Radiance.Behaviours.Fixed;

/// <summary>
/// 修复原版辐光相关 bug，由 Configuration.EnableVanillaRadianceFix 控制。
/// - Final Impact 开始时强制玩家无敌，避免 Death Ready 到 Final Impact 过渡期间 Orbs 清理不及时导致受伤
/// - 退出场景时恢复不无敌
/// </summary>
public sealed class RadianceVanillaFixBehavior : MonoBehaviour
{
    private const string FinalImpactStateName = "Final Impact";

    private static bool _invincibleSetByUs;
    private static readonly HashSet<PlayMakerFSM> InjectedFsms = new();

    private bool _isInitialized;
    private PlayMakerFSM? _fsm;

    public void Initialize(PlayMakerFSM fsm)
    {
        if (_isInitialized)
            return;

        _fsm = fsm;
        InjectFinalImpactInvincibility(fsm);
        _isInitialized = true;
        Log.Info($"[RadianceVanillaFixBehavior] 已挂载于 {fsm.gameObject.name}/{fsm.FsmName}");
    }

    /// <summary>
    /// 在 Final Impact 状态最开头注入强制无敌
    /// </summary>
    private void InjectFinalImpactInvincibility(PlayMakerFSM fsm)
    {
        if (InjectedFsms.Contains(fsm))
        {
            Log.Debug("[RadianceVanillaFixBehavior] Final Impact 无敌注入已存在，跳过");
            return;
        }

        var state = fsm.FsmStates?.FirstOrDefault(s => s.Name == FinalImpactStateName);
        if (state == null)
        {
            Log.Warn($"[RadianceVanillaFixBehavior] 未找到状态: {FinalImpactStateName}");
            return;
        }

        fsm.InsertCustomAction(FinalImpactStateName, SetInvincibleForFinalImpact, 0);
        fsm.Fsm.InitData();
        InjectedFsms.Add(fsm);
        Log.Info("[RadianceVanillaFixBehavior] 已在 Final Impact 状态开头注入强制无敌");
    }

    /// <summary>
    /// Final Impact 进入时调用：强制玩家无敌
    /// </summary>
    private void SetInvincibleForFinalImpact()
    {
        if (PlayerData.instance == null)
            return;

        PlayerData.instance.isInvincible = true;
        _invincibleSetByUs = true;
        Log.Info("[RadianceVanillaFixBehavior] 已设置玩家无敌（Final Impact）");
    }

    /// <summary>
    /// 退出自定义场景时调用，恢复玩家不无敌。由 RadianceSceneManager.CleanupCustomScene 调用。
    /// </summary>
    public static void RestoreInvincibilityOnExit()
    {
        if (!_invincibleSetByUs)
            return;

        _invincibleSetByUs = false;
        if (PlayerData.instance != null)
        {
            PlayerData.instance.isInvincible = false;
            Log.Info("[RadianceVanillaFixBehavior] 已恢复玩家不无敌");
        }
    }

    private void OnDestroy()
    {
        RestoreInvincibilityOnExit();
    }
}
