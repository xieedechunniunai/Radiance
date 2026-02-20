using HutongGames.PlayMaker;
using Radiance.Tools;
using UnityEngine;

namespace Radiance.Behaviours.Fixed;

/// <summary>
/// Placeholder behavior for future vanilla Absolute Radiance fix logic.
/// Controlled by Configuration.EnableVanillaRadianceFix.
/// </summary>
public sealed class RadianceVanillaFixPlaceholderBehavior : MonoBehaviour
{
    private bool _isInitialized;
    private PlayMakerFSM? _fsm;

    public void Initialize(PlayMakerFSM fsm)
    {
        if (_isInitialized)
        {
            return;
        }

        _fsm = fsm;
        _isInitialized = true;
        Log.Info(
            $"[RadianceVanillaFixPlaceholderBehavior] Mounted on {_fsm.gameObject.name}/{_fsm.FsmName}. This is a placeholder."
        );
    }
}
