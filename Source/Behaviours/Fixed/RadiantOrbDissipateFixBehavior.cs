using HutongGames.PlayMaker;
using UnityEngine;

namespace Radiance.Behaviours.Fixed;

/// <summary>
/// 修复 Radiant Orb 在空中自然消散后仍保留碰撞箱并伤害玩家的原版 bug。
/// 当 Orb Control FSM 进入 Dissipate 状态时，禁用该 Orb 上所有 DamageHero 组件。
/// 仅在 Configuration.EnableVanillaRadianceFix 开启时由 SpawnObjectFromGlobalPool 补丁挂载。
/// </summary>
public sealed class RadiantOrbDissipateFixBehavior : MonoBehaviour
{
    private const string OrbControlFsmName = "Orb Control";
    private const string DissipateStateName = "Dissipate";

    private PlayMakerFSM? _orbControlFsm;
    private bool _hasDisabledDamage;

    private void OnEnable()
    {
        _hasDisabledDamage = false;
        enabled = true; // 从池中复用 Orb 时恢复监听
    }

    private void Start()
    {
        _orbControlFsm = PlayMakerFSM.FindFsmOnGameObject(gameObject, OrbControlFsmName);
    }

    private void Update()
    {
        if (_hasDisabledDamage || _orbControlFsm == null)
            return;

        if (_orbControlFsm.ActiveStateName != DissipateStateName)
            return;

        DisableAllDamageHero();
        _hasDisabledDamage = true;
        enabled = false; // 停止 Update 调用，Orb 回池后 OnEnable 会重新启用
    }

    private void DisableAllDamageHero()
    {
        foreach (var dh in GetComponentsInChildren<DamageHero>(includeInactive: true))
        {
            dh.enabled = false;
        }
    }
}
