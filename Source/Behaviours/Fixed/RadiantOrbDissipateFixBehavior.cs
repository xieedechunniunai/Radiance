using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace Radiance.Behaviours.Fixed;

/// <summary>
/// 修复 Radiant Orb 在 Dissipate 状态下仍将伤害设为 2 的原版问题。
/// 直接将 Orb Control FSM 中 Dissipate 状态的 SetDamageHeroAmount 改为 0，
/// 保留原 FSM 的其余伤害切换逻辑，避免对象池复用时出现状态残留。
/// </summary>
public sealed class RadiantOrbDissipateFixBehavior : MonoBehaviour
{
    private const string OrbControlFsmName = "Orb Control";
    private const string DissipateStateName = "Dissipate";
    private const int FixedDissipateDamage = 0;

    private bool _hasAppliedFix;

    private void Awake()
    {
        TryApplyFix();
    }

    private void OnEnable()
    {
        TryApplyFix();
    }

    private void TryApplyFix()
    {
        if (_hasAppliedFix)
            return;

        var orbControlFsm = PlayMakerFSM.FindFsmOnGameObject(gameObject, OrbControlFsmName);
        var dissipateState = orbControlFsm?.Fsm?.GetState(DissipateStateName);
        if (dissipateState?.Actions == null)
            return;

        foreach (var action in dissipateState.Actions)
        {
            if (action is not SetDamageHeroAmount setDamageHeroAmount)
                continue;

            setDamageHeroAmount.damageDealt ??= new FsmInt();
            setDamageHeroAmount.damageDealt.Value = FixedDissipateDamage;
            _hasAppliedFix = true;
            return;
        }
    }
}
