using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Radiance.Tools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Radiance.Managers;

/// <summary>
/// 资源管理器：
/// - 从嵌入式 AssetBundle 加载 GG_Radiance 场景（Scene bundle）
///
/// 说明：场景 bundle 与 Prefab bundle 不同，必须先确保 AssetBundle 已加载，再 LoadScene。
/// </summary>
internal sealed class AssetManager : MonoBehaviour
{
    private const string EmbeddedBundleName = "Radiance.Asset.radiance.bundle";
    private const string EmbeddedBundleSuffix = ".radiance.bundle";

    public bool IsBundleLoaded => _bundle != null;

    public bool IsPreloaded => _bundle != null && !string.IsNullOrEmpty(_scenePathInBundle);

    private AssetBundle? _bundle;
    private string? _scenePathInBundle;
    private bool _isPreloading;

    private void Awake()
    {
        Log.Info("[AssetManager] 已初始化（Scene bundle 模式）");
    }

    /// <summary>
    /// 预加载：确保 AssetBundle 已就绪
    /// </summary>
    public IEnumerator PreloadAllAssets()
    {
        if (IsPreloaded || _isPreloading) yield break;
        _isPreloading = true;
        try
        {
            if (_bundle == null)
            {
                var request = BeginBundleLoad();
                if (request == null) yield break;
                yield return request;
                _bundle = request.assetBundle;
            }
            if (_bundle != null) ResolveScenePath();
            if (!IsPreloaded) Log.Error("[AssetManager] GG_Radiance 预加载失败。");
        }
        finally { _isPreloading = false; }
    }

    private static AssetBundleCreateRequest? BeginBundleLoad()
    {
        try
        {
            // 字节数组只在加载时使用。常驻管理器只需持有 Unity 的 AssetBundle。
            var bytes = GetEmbeddedBundleBytes();
            return bytes == null ? null : AssetBundle.LoadFromMemoryAsync(bytes);
        }
        catch (Exception ex)
        {
            Log.Error($"[AssetManager] 无法加载内嵌资源。{ex}");
            return null;
        }
    }

    public IEnumerator LoadRadianceSceneSingleAsync()
    {
        if (!IsPreloaded && !_isPreloading) StartCoroutine(PreloadAllAssets());
        float deadline = Time.realtimeSinceStartup + 20f;
        while (_isPreloading && Time.realtimeSinceStartup < deadline) yield return null;
        if (!IsPreloaded || RadianceSceneManager.Challenge?.IsCurrentPlayer != true) yield break;

        // Unity 开始场景激活后无法安全取消，只有预加载等待可以超时回退。
        AsyncOperation? op = null;
        try { op = SceneManager.LoadSceneAsync(_scenePathInBundle, LoadSceneMode.Single); }
        catch (Exception ex) { Log.Error($"[AssetManager] 打开挑战场景失败。{ex}"); }
        if (op != null) yield return op;
    }

    private void ResolveScenePath()
    {
        if (_bundle == null)
            return;

        var scenePaths = _bundle.GetAllScenePaths();
        if (scenePaths == null || scenePaths.Length == 0)
        {
            Log.Error(
                "[AssetManager] radiance.bundle 内没有 Scene。请确认打包的是 Scene bundle（包含 GG_Radiance.unity）"
            );
            return;
        }

        _scenePathInBundle = scenePaths.FirstOrDefault(p => string.Equals(
            Path.GetFileNameWithoutExtension(p), RadianceChallenge.Room, StringComparison.OrdinalIgnoreCase));
        Log.Info($"[AssetManager] ScenePaths: {string.Join(", ", scenePaths)}");
        Log.Info($"[AssetManager] 选用 scenePath: {_scenePathInBundle}");
    }

    private static byte[]? GetEmbeddedBundleBytes()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();

            Stream? stream = asm.GetManifestResourceStream(EmbeddedBundleName);

            if (stream == null)
            {
                var names = asm.GetManifestResourceNames();
                var candidate = names.FirstOrDefault(n =>
                    n.EndsWith(EmbeddedBundleSuffix, StringComparison.OrdinalIgnoreCase)
                );
                if (!string.IsNullOrEmpty(candidate))
                {
                    stream = asm.GetManifestResourceStream(candidate);
                    Log.Warn(
                        $"[AssetManager] EmbeddedBundleName 不匹配，使用兜底资源名：{candidate}"
                    );
                }
                else
                {
                    Log.Error(
                        $"[AssetManager] 未找到嵌入资源：{EmbeddedBundleName}（也没有匹配 {EmbeddedBundleSuffix} 的资源）"
                    );
                    Log.Debug($"[AssetManager] 可用嵌入资源：{string.Join(", ", names)}");
                    return null;
                }
            }

            using (stream)
            {
                var bytes = new byte[checked((int)stream.Length)];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
                return bytes;
            }
        }
        catch (Exception e)
        {
            Log.Error($"[AssetManager] 读取嵌入 bundle 失败：{e.Message}");
            return null;
        }
    }

    private void OnDestroy()
    {
        if (_bundle != null)
        {
            _bundle.Unload(unloadAllLoadedObjects: false);
            _bundle = null;
        }

        _scenePathInBundle = null;
    }
}
