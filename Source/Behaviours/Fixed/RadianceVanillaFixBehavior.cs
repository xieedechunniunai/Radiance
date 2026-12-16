using System.Linq;
using Radiance.Managers;
using Radiance.Tools;
using Satchel;
using Satchel.Futils;
using UnityEngine;

namespace Radiance.Behaviours.Fixed;

/// <summary>终局过场只持有本组件自己的伤害保护，离场或对象被销毁时成对释放。</summary>
public sealed class RadianceVanillaFixBehavior : MonoBehaviour
{
    private static RadianceVanillaFixBehavior? _owner;
    private bool _initialized;

    public void Initialize(PlayMakerFSM fsm)
    {
        if (_initialized) return;
        const string state = "Final Impact";
        if (fsm.FsmStates?.Any(s => s.Name == state) != true)
        {
            Log.Warn("[Radiance] 未找到 Final Impact 状态。");
            return;
        }
        fsm.InsertCustomAction(state, SetInvincibleForFinalImpact, 0);
        _initialized = true;
        fsm.Fsm.InitData();
    }

    private void SetInvincibleForFinalImpact()
    {
        if (_owner != null || RadianceSceneManager.Challenge?.InRoom != true) return;
        // 1.0.29315 和 1.1 均提供按对象登记的接口，不改写其他模组的无敌状态。
        HeroInvincibilitySource.Add(this);
        _owner = this;
    }

    public static void RestoreInvincibilityOnExit()
    {
        var owner = _owner;
        _owner = null;
        if (ReferenceEquals(owner, null)) return;
        HeroInvincibilitySource.Remove(owner);
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(_owner, this)) RestoreInvincibilityOnExit();
    }
}
