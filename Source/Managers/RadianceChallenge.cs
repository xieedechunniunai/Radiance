using GlobalEnums;
using Radiance.Tools;
using UnityEngine.SceneManagement;

namespace Radiance.Managers;

/// <summary>一次挑战只绑定开门时的 PlayerData。离场后不得将保护或资源应用到其他档。</summary>
internal sealed class RadianceChallenge
{
    internal const string Room = "GG_Radiance";
    private readonly PlayerData _player;
    private readonly bool _steel;
    private readonly bool _wasInvincible;
    private readonly bool _pauseDisabled;
    private readonly int _silkParts;
    private bool _doorRestored;
    private bool _hasSnapshot;

    internal bool ImmortalLight { get; }
    internal bool VanillaFix { get; }
    internal bool IsCurrentPlayer => ReferenceEquals(_player, PlayerData.instance);
    internal bool InRoom => IsCurrentPlayer && SceneManager.GetActiveScene().name == Room;

    internal RadianceChallenge(PlayerData player)
    {
        _player = player;
        _steel = player.permadeathMode == PermadeathModes.On;
        _wasInvincible = player.isInvincible;
        _pauseDisabled = player.disablePause;
        _silkParts = player.silkParts;
        // 已注入的 FSM 不能靠移除 MonoBehaviour 还原。选项延迟到下一场应用。
        ImmortalLight = Configuration.EnableImmortalLight.Value;
        VanillaFix = Configuration.EnableVanillaRadianceFix.Value;
    }

    internal void RestoreDoorFlags()
    {
        if (_doorRestored || !IsCurrentPlayer) return;
        _doorRestored = true;
        _player.disablePause = _pauseDisabled;
        _player.isInvincible = _wasInvincible;
    }

    internal bool RecordMemory()
    {
        var hero = HeroController.instance;
        if (hero == null || !IsCurrentPlayer || !ReferenceEquals(hero.playerData, _player)) return false;
        // 同原版 EnteredNewMapZone。先保存全部丝，再由房间限制挑战可用丝量。
        if (!_player.HasStoredMemoryState)
        {
            hero.SuppressRefillSound(2);
            _player.PreMemoryState = HeroItemsState.Record(hero);
            _player.HasStoredMemoryState = true;
            _player.CaptureToolAmountsOverride();
            EventRegister.SendEvent("END FOLLOWERS INSTANT");
            hero.MaxHealthKeepBlue();
        }
        _hasSnapshot = _player.PreMemoryState.IsRecorded;
        return _hasSnapshot;
    }

    internal void ProtectSteel()
    {
        // 只允许修正本次挑战内 On -> Dead 的异常变化。绝不把原有死亡档改成生存档。
        if (!_steel || !InRoom || _player.permadeathMode != PermadeathModes.Dead) return;
        _player.permadeathMode = PermadeathModes.On;
        Log.Warn("[Radiance] 已在保存或复活判定前拦截挑战中的钢魂死亡标志。");
    }

    internal void FinishReturn()
    {
        if (!_hasSnapshot || !IsCurrentPlayer || InRoom) return;
        var hero = HeroController.instance;
        if (hero == null || !ReferenceEquals(hero.playerData, _player)) return;

        // 普通转场已由游戏恢复。仅当其他转场跳过 EnteredNewMapZone 时补做一次。
        if (_player.HasStoredMemoryState)
        {
            if (GameManager.instance.IsMemoryScene()) return;
            hero.SuppressRefillSound(2);
            hero.ClearEffectsInstant();
            _player.PreMemoryState.Apply(hero);
            _player.HasStoredMemoryState = false;
            hero.UpdateBlueHealth();
            EventRegister.SendEvent(EventRegisterEvents.HealthUpdate);
            _player.ClearToolAmountsOverride();
            EventRegister.SendEvent("END FOLLOWERS INSTANT");
        }
        // 非序列化的碎丝不在 HeroItemsState 里，仅同一局补回。
        _player.silkParts = _silkParts;
        _hasSnapshot = false;
        var cameras = GameCameras.instance;
        if (cameras != null && cameras.silkSpool != null) cameras.silkSpool.RefreshSilk();
    }
}
