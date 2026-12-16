using System;
using System.Collections.Generic;
using System.Reflection;
using Radiance.Tools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Radiance.Managers;

/// <summary>
/// Runtime shader compatibility service for GG_Radiance.
/// Rebinds unsupported/HK1-prefixed shaders to supported in-game shaders.
/// </summary>
internal static class ShaderCompatibilityService
{
    private const string TargetSceneName = "GG_Radiance";

    /// <summary>
    /// 显式映射：HK1 源名 -> 游戏内目标名。仅用于无法通过“去 HK1 后精确匹配”覆盖的少数情况。
    /// 大部分 HK1/xxx 可直接通过归一化名精确匹配，无需在此维护。
    /// </summary>
    private static readonly Dictionary<string, string> ExplicitShaderMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { "HK1/Sprites/Default", "Sprites/Default" },
        { "HK1/Unlit/Texture", "Unlit/Texture" },
        { "HK1/Sprite-Lit-Default", "Sprite-Lit-Default" },
        { "HK1/tk2d/BlendVertexColor", "tk2d/BlendVertexColor" },
        { "HK1/UI/BlendModes/Overlay", "UI/BlendModes/Overlay" },
    };

    private static readonly string[] IncompatiblePrefixes =
    {
        "HK1",
        "HK1/",
        "HK1_",
    };

    private static readonly string[] FallbackCandidates =
    {
        "tk2d/BlendVertexColor",
        "Sprites/Default",
        "Sprites/Lit",
        "Unlit/Texture",
        "UI/BlendModes/Screen",
    };

    private static readonly BindingFlags FieldFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo? Tk2dCachedRendererField =
        typeof(tk2dBaseSprite).GetField("_cachedRenderer", FieldFlags);

    private static readonly HashSet<int> ProcessedMaterialIds = new();
    private static readonly Dictionary<string, Shader> SupportedShadersByExactName = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Shader> SupportedShadersByNormalizedName =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<Shader> SupportedShaders = new();

    private static bool _shaderCacheReady;

    internal static void ResetSession()
    {
        ProcessedMaterialIds.Clear();
    }

    internal static void RunForActiveScene(string passTag)
    {
        if (!Configuration.IsShaderCompatEnabled)
        {
            if (Configuration.IsCompatDiagnosticsEnabled)
            {
                Log.Info(
                    $"[ShaderCompat] Skip pass={passTag}: disabled by config"
                );
            }
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != TargetSceneName)
        {
            return;
        }

        EnsureShaderCache();

        var renderers = CollectRenderers(scene);
        int materialScanCount = 0;
        int alreadyProcessedCount = 0;
        int replacedCount = 0;
        int unresolvedCount = 0;
        int mapHitCount = 0;
        int normalizedHitCount = 0;
        int fuzzyHitCount = 0;
        int fallbackHitCount = 0;
        int noNeedFixCount = 0;
        int detailLogBudget = Configuration.IsCompatDiagnosticsEnabled ? 24 : 0;

        var seenMaterialIdsThisPass = new HashSet<int>();

        foreach (var renderer in renderers)
        {
            if (renderer == null)
            {
                continue;
            }

            var materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
            {
                continue;
            }

            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null)
                {
                    continue;
                }

                int materialId = material.GetInstanceID();
                if (!seenMaterialIdsThisPass.Add(materialId))
                {
                    continue;
                }

                materialScanCount++;

                if (ProcessedMaterialIds.Contains(materialId))
                {
                    alreadyProcessedCount++;
                    continue;
                }

                Shader? sourceShader = material.shader;
                string sourceShaderName = sourceShader == null ? "<null>" : sourceShader.name;

                if (!NeedsRemap(sourceShader))
                {
                    noNeedFixCount++;
                    ProcessedMaterialIds.Add(materialId);
                    continue;
                }

                var resolveResult = ResolveTargetShader(sourceShaderName);
                var targetShader = resolveResult.shader;

                // 所有 HK1/不支持 shader 一律嫁接：匹配不到则强制兜底，确保 Mac 等平台可玩
                if (targetShader == null)
                {
                    targetShader = FindFallbackShader();
                    if (targetShader != null)
                    {
                        resolveResult = new ShaderResolveResult(targetShader, "fallback");
                    }
                }

                if (targetShader == null || sourceShader == targetShader)
                {
                    unresolvedCount++;
                    ProcessedMaterialIds.Add(materialId);

                    if (detailLogBudget > 0)
                    {
                        detailLogBudget--;
                        Log.Warn(
                            $"[ShaderCompat] pass={passTag} unresolved material={material.name} shader={sourceShaderName} renderer={renderer.gameObject.name}"
                        );
                    }
                    continue;
                }

                material.shader = targetShader;
                ProcessedMaterialIds.Add(materialId);
                replacedCount++;

                if (resolveResult.strategy == "map")
                {
                    mapHitCount++;
                }
                else if (resolveResult.strategy == "normalized")
                {
                    normalizedHitCount++;
                }
                else if (resolveResult.strategy == "fuzzy")
                {
                    fuzzyHitCount++;
                }
                else if (resolveResult.strategy == "fallback")
                {
                    fallbackHitCount++;
                }

                if (detailLogBudget > 0)
                {
                    detailLogBudget--;
                    Log.Info(
                        $"[ShaderCompat] pass={passTag} replaced material={material.name} shader={sourceShaderName} -> {targetShader.name} strategy={resolveResult.strategy}"
                    );
                }
            }
        }

        Log.Info(
            $"[ShaderCompat] pass={passTag} renderers={renderers.Count} materials={materialScanCount} replaced={replacedCount} unresolved={unresolvedCount} alreadyProcessed={alreadyProcessedCount} noNeedFix={noNeedFixCount} mapHits={mapHitCount} normalizedHits={normalizedHitCount} fuzzyHits={fuzzyHitCount} fallbackHits={fallbackHitCount}"
        );
    }

    private static HashSet<Renderer> CollectRenderers(Scene scene)
    {
        var result = new HashSet<Renderer>();
        var roots = scene.GetRootGameObjects();
        foreach (var root in roots)
        {
            if (root == null)
            {
                continue;
            }

            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null)
                {
                    result.Add(renderer);
                }
            }

            foreach (var sprite in root.GetComponentsInChildren<tk2dSprite>(true))
            {
                if (sprite == null || Tk2dCachedRendererField == null)
                {
                    continue;
                }

                if (Tk2dCachedRendererField.GetValue(sprite) is Renderer cachedRenderer && cachedRenderer != null)
                {
                    result.Add(cachedRenderer);
                }
            }
        }

        return result;
    }

    private static bool NeedsRemap(Shader? shader)
    {
        if (shader == null)
        {
            return true;
        }

        if (!shader.isSupported)
        {
            return true;
        }

        string name = shader.name ?? string.Empty;
        for (int i = 0; i < IncompatiblePrefixes.Length; i++)
        {
            if (name.StartsWith(IncompatiblePrefixes[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void EnsureShaderCache()
    {
        if (_shaderCacheReady)
        {
            return;
        }

        SupportedShadersByExactName.Clear();
        SupportedShadersByNormalizedName.Clear();
        SupportedShaders.Clear();

        var shaders = Resources.FindObjectsOfTypeAll<Shader>();
        foreach (var shader in shaders)
        {
            if (shader == null || !shader.isSupported || string.IsNullOrWhiteSpace(shader.name))
            {
                continue;
            }

            if (!SupportedShadersByExactName.ContainsKey(shader.name))
            {
                SupportedShadersByExactName.Add(shader.name, shader);
            }

            string normalized = NormalizeShaderName(shader.name);
            if (!string.IsNullOrEmpty(normalized) && !SupportedShadersByNormalizedName.ContainsKey(normalized))
            {
                SupportedShadersByNormalizedName.Add(normalized, shader);
            }

            SupportedShaders.Add(shader);
        }

        _shaderCacheReady = true;

        if (Configuration.IsCompatDiagnosticsEnabled)
        {
            Log.Info($"[ShaderCompat] shader cache ready: supported={SupportedShaders.Count}");
        }
    }

    private static ShaderResolveResult ResolveTargetShader(string sourceShaderName)
    {
        if (string.IsNullOrWhiteSpace(sourceShaderName))
        {
            return ShaderResolveResult.Empty;
        }

        if (TryResolveByExplicitMap(sourceShaderName, out var mapped))
        {
            return new ShaderResolveResult(mapped, "map");
        }

        string normalized = NormalizeShaderName(sourceShaderName);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            if (SupportedShadersByNormalizedName.TryGetValue(normalized, out var normalizedHit))
            {
                return new ShaderResolveResult(normalizedHit, "normalized");
            }
        }

        var fuzzyHit = ResolveByFuzzyMatch(normalized);
        if (fuzzyHit != null)
        {
            return new ShaderResolveResult(fuzzyHit, "fuzzy");
        }

        return ShaderResolveResult.Empty;
    }

    private static bool TryResolveByExplicitMap(string sourceShaderName, out Shader shader)
    {
        shader = null!;

        if (!ExplicitShaderMap.TryGetValue(sourceShaderName, out string? mappedName))
        {
            string normalizedSource = NormalizeShaderName(sourceShaderName);
            if (!ExplicitShaderMap.TryGetValue(normalizedSource, out mappedName))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(mappedName) && SupportedShadersByExactName.TryGetValue(mappedName, out shader))
        {
            return true;
        }

        return false;
    }

    private static Shader? ResolveByFuzzyMatch(string normalizedSourceName)
    {
        if (string.IsNullOrWhiteSpace(normalizedSourceName))
        {
            return null;
        }

        Shader? best = null;
        int bestScore = -1;

        foreach (var pair in SupportedShadersByNormalizedName)
        {
            string candidate = pair.Key;
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            bool contains = normalizedSourceName.Contains(candidate, StringComparison.OrdinalIgnoreCase)
                || candidate.Contains(normalizedSourceName, StringComparison.OrdinalIgnoreCase);

            if (!contains)
            {
                continue;
            }

            int score = Math.Min(normalizedSourceName.Length, candidate.Length);
            if (score > bestScore)
            {
                bestScore = score;
                best = pair.Value;
            }
        }

        return best;
    }

    private static Shader? FindFallbackShader()
    {
        for (int i = 0; i < FallbackCandidates.Length; i++)
        {
            if (SupportedShadersByExactName.TryGetValue(FallbackCandidates[i], out var shader))
            {
                return shader;
            }
        }

        return SupportedShaders.Count > 0 ? SupportedShaders[0] : null;
    }

    private static string NormalizeShaderName(string shaderName)
    {
        if (string.IsNullOrWhiteSpace(shaderName))
        {
            return string.Empty;
        }

        string normalized = shaderName.Trim();
        if (normalized.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^"(Clone)".Length].Trim();
        }

        normalized = normalized.Replace("\\", "/");

        // 统一去掉 HK1 前缀，支持 HK1/、HK1_、HK1 空格、以及无分隔符的 HK1xxx
        if (normalized.StartsWith("HK1/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["HK1/".Length..];
        }
        else if (normalized.StartsWith("HK1_", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["HK1_".Length..];
        }
        else if (normalized.StartsWith("HK1 ", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["HK1 ".Length..];
        }
        else if (normalized.StartsWith("HK1", StringComparison.OrdinalIgnoreCase) && normalized.Length > 3)
        {
            normalized = normalized["HK1".Length..];
        }

        return normalized.Trim();
    }

    private readonly struct ShaderResolveResult
    {
        internal static readonly ShaderResolveResult Empty = new(null, "none");

        internal readonly Shader? shader;
        internal readonly string strategy;

        internal ShaderResolveResult(Shader? shader, string strategy)
        {
            this.shader = shader;
            this.strategy = strategy;
        }
    }
}
