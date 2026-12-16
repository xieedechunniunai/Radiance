using HarmonyLib;
using Radiance.Managers;
using Radiance.Tools;

namespace Radiance.Patches;

/// <summary>
/// 场景切换补丁
/// 1. 入场拦截：当 TransitionPoint 触发 BeginSceneTransition 且目标为 GG_Radiance 时，
///    阻止原版加载（GG_Radiance 不在 Addressables Catalog 中），转为 AssetBundle 加载
/// 2. 出场清理：当处于自定义场景时，在任何 BeginSceneTransition 触发前执行 MOD 状态清理，
///    但不修改目标场景，让引擎走原版的场景转换/复活逻辑
/// </summary>
[HarmonyPatch]
internal static class SceneTransitionPatches
{
    // 这是独立挑战。BossSceneController.Awake 早于 activeSceneChanged，要用来访对象所属场景判断。
    // 不触发原版连战续读，也不动其他房间或玩家的连战数据。
    [HarmonyPrefix]
    [HarmonyPatch(typeof(BossSequenceController), nameof(BossSequenceController.CheckLoadSequence))]
    private static bool ShouldLoadSequence(UnityEngine.MonoBehaviour __0)
    {
        return RadianceSceneManager.Challenge == null || __0 == null ||
               __0 is not BossSceneController || __0.gameObject.scene.name != RadianceChallenge.Room;
    }

    /// <summary>
    /// Prefix 拦截 GameManager.BeginSceneTransition
    /// </summary>
    /// <returns>
    /// true  — 让原版 BeginSceneTransition 继续执行
    /// false — 阻止原版执行（入场拦截：由 AssetBundle 加载替代）
    /// </returns>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameManager), "BeginSceneTransition")]
    private static bool InterceptSceneTransition(GameManager.SceneLoadInfo info)
    {
        // 即使在开门途中关闭模组，也不能把未登记在 Addressables 的目标交给原版加载。
        if (info.SceneName == RadianceChallenge.Room)
        {
            var manager = RadianceSceneManager.Instance;
            // 同名外部场景不归我们接管。原版门在调用本方法前已触发 OnDoorEnter。
            if (manager == null || RadianceSceneManager.Challenge == null) return true;
            if (!RadianceSceneManager.IsInCustomScene) manager.EnterViaTransitionPoint();
            return false;
        }

        // === 出场清理 ===
        // 玩家已在自定义场景中（死亡、手动退出等）触发的转换
        if (RadianceSceneManager.IsInCustomScene)
        {
            var rsm = RadianceSceneManager.Instance;
            if (rsm != null)
            {
                Log.Info(
                    $"[SceneTransitionPatch] 自定义场景内场景转换: {info.SceneName}，执行清理"
                );

                // 仅执行状态清理，不修改 info.SceneName
                rsm.CleanupCustomScene();
            }
        }

        return true; // 让原版 BeginSceneTransition 继续
    }
}
