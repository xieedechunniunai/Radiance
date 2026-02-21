using BepInEx.Logging;
using System.Reflection;
using Radiance;

namespace Radiance.Tools;

/// <summary>
/// 插件日志工具类。
/// Verbose 仅在启用详细日志时输出；Warn/Error 始终输出。
/// </summary>
internal static class Log
{
    /// <summary>
    /// 日志前缀，包含版本号
    /// </summary>
    private static string LogPrefix => $"[{Assembly.GetExecutingAssembly().GetName().Version}] ";

    /// <summary>
    /// BepInEx 日志源
    /// </summary>
    private static ManualLogSource? _logSource;

    /// <summary>
    /// 初始化日志源
    /// </summary>
    /// <param name="logSource">BepInEx 日志源</param>
    internal static void Init(ManualLogSource logSource)
    {
        _logSource = logSource;
    }

    /// <summary>
    /// 输出调试日志
    /// </summary>
    internal static void Debug(object debug) => _logSource?.LogDebug(LogPrefix + debug);

    /// <summary>
    /// 输出信息日志（仅在启用详细日志时输出）
    /// </summary>
    internal static void Info(object info)
    {
        if (Configuration.IsInitialized && Configuration.IsCompatDiagnosticsEnabled)
        {
            _logSource?.LogInfo(LogPrefix + info);
        }
    }

    /// <summary>
    /// 输出始终显示的信息日志（如插件加载、配置保存等关键流程）
    /// </summary>
    internal static void InfoAlways(object info) => _logSource?.LogInfo(LogPrefix + info);

    /// <summary>
    /// 输出警告日志（始终输出）
    /// </summary>
    internal static void Warn(object warning) => _logSource?.LogWarning(LogPrefix + warning);

    /// <summary>
    /// 输出错误日志（始终输出）
    /// </summary>
    internal static void Error(object error) => _logSource?.LogError(LogPrefix + error);
}
