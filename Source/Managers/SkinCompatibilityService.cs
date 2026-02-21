using System;
using System.Collections.Generic;
using Radiance.Tools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Radiance.Managers;

/// <summary>
/// Runtime tk2d collection namespace service for GG_Radiance.
/// Uses a scene-local whitelist to avoid touching unrelated collections.
/// </summary>
internal static class SkinCompatibilityService
{
    private const string TargetSceneName = "GG_Radiance";
    private const string DefaultSuffix = "(HK1)";

    private static readonly HashSet<int> ProcessedCollectionIds = new();
    private static readonly HashSet<string> SceneCollectionWhitelist = new(StringComparer.OrdinalIgnoreCase);

    private static bool _whitelistSeeded;

    internal static void ResetSession()
    {
        ProcessedCollectionIds.Clear();
        SceneCollectionWhitelist.Clear();
        _whitelistSeeded = false;
    }

    internal static void RunForActiveScene(string passTag)
    {
        if (!Configuration.IsCollectionNamespaceEnabled)
        {
            if (Configuration.IsCompatDiagnosticsEnabled)
            {
                Log.Info($"[SkinCompat] Skip pass={passTag}: disabled by config");
            }
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != TargetSceneName)
        {
            return;
        }

        EnsureWhitelistForScene(scene);

        int scanned = 0;
        int renamed = 0;
        int alreadyNamespaced = 0;
        int alreadyProcessed = 0;
        int skippedByWhitelist = 0;
        int missingName = 0;

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root == null)
            {
                continue;
            }

            foreach (var collection in root.GetComponentsInChildren<tk2dSpriteCollectionData>(true))
            {
                scanned++;

                var outcome = NamespaceCollection(collection, $"scene-pass:{passTag}", enforceWhitelist: true);
                switch (outcome)
                {
                    case CollectionNamespaceOutcome.Renamed:
                        renamed++;
                        break;
                    case CollectionNamespaceOutcome.AlreadyNamespaced:
                        alreadyNamespaced++;
                        break;
                    case CollectionNamespaceOutcome.AlreadyProcessed:
                        alreadyProcessed++;
                        break;
                    case CollectionNamespaceOutcome.NotWhitelisted:
                        skippedByWhitelist++;
                        break;
                    case CollectionNamespaceOutcome.MissingName:
                        missingName++;
                        break;
                }
            }
        }

        Log.Info(
            $"[SkinCompat] pass={passTag} scanned={scanned} renamed={renamed} alreadyNamespaced={alreadyNamespaced} alreadyProcessed={alreadyProcessed} skippedByWhitelist={skippedByWhitelist} missingName={missingName} whitelistSize={SceneCollectionWhitelist.Count}"
        );
    }

    internal static void TryNamespaceBeforeCollectionInit(tk2dSpriteCollectionData? collection, string sourceTag)
    {
        if (!Configuration.IsCollectionNamespaceEnabled)
        {
            return;
        }

        var activeScene = SceneManager.GetActiveScene();
        bool inTargetScene = activeScene.IsValid() && activeScene.name == TargetSceneName;
        bool inCustomSceneContext = RadianceSceneManager.IsInCustomScene
            && string.Equals(RadianceSceneManager.CurrentCustomSceneName, TargetSceneName, StringComparison.Ordinal);

        if (!inTargetScene && !inCustomSceneContext)
        {
            return;
        }

        if (inTargetScene)
        {
            EnsureWhitelistForScene(activeScene);
        }

        NamespaceCollection(collection, sourceTag, enforceWhitelist: false);
    }

    private static void EnsureWhitelistForScene(Scene scene)
    {
        if (_whitelistSeeded && SceneCollectionWhitelist.Count > 0)
        {
            return;
        }

        SceneCollectionWhitelist.Clear();

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root == null)
            {
                continue;
            }

            foreach (var collection in root.GetComponentsInChildren<tk2dSpriteCollectionData>(true))
            {
                string name = GetPreferredCollectionName(collection);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                SceneCollectionWhitelist.Add(GetBaseCollectionName(name));
            }
        }

        _whitelistSeeded = true;

        if (Configuration.IsCompatDiagnosticsEnabled)
        {
            Log.Info($"[SkinCompat] whitelist seeded for {TargetSceneName}: {SceneCollectionWhitelist.Count}");
            int sampleBudget = 12;
            foreach (var name in SceneCollectionWhitelist)
            {
                Log.Info($"[SkinCompat] whitelist name: {name}");
                sampleBudget--;
                if (sampleBudget <= 0)
                {
                    break;
                }
            }
        }
    }

    private static CollectionNamespaceOutcome NamespaceCollection(
        tk2dSpriteCollectionData? collection,
        string sourceTag,
        bool enforceWhitelist
    )
    {
        if (collection == null)
        {
            return CollectionNamespaceOutcome.NullCollection;
        }

        int collectionId = collection.GetInstanceID();
        if (ProcessedCollectionIds.Contains(collectionId))
        {
            return CollectionNamespaceOutcome.AlreadyProcessed;
        }

        string currentName = GetPreferredCollectionName(collection);
        if (string.IsNullOrWhiteSpace(currentName))
        {
            return CollectionNamespaceOutcome.MissingName;
        }

        string suffix = GetSuffix();
        string baseName = GetBaseCollectionName(currentName);

        if (!IsWhitelistedCollection(collection, baseName, enforceWhitelist))
        {
            return CollectionNamespaceOutcome.NotWhitelisted;
        }

        string namespacedName = baseName + suffix;
        bool alreadyNamespaced = string.Equals(currentName, namespacedName, StringComparison.OrdinalIgnoreCase);

        collection.spriteCollectionName = namespacedName;
        collection.name = namespacedName;
        ProcessedCollectionIds.Add(collectionId);
        SceneCollectionWhitelist.Add(baseName);

        if (alreadyNamespaced)
        {
            return CollectionNamespaceOutcome.AlreadyNamespaced;
        }

        if (Configuration.IsCompatDiagnosticsEnabled)
        {
            Log.Info($"[SkinCompat] {sourceTag} rename: {currentName} -> {namespacedName}");
        }

        return CollectionNamespaceOutcome.Renamed;
    }

    private static bool IsWhitelistedCollection(
        tk2dSpriteCollectionData collection,
        string baseName,
        bool enforceWhitelist
    )
    {
        if (string.IsNullOrWhiteSpace(baseName))
        {
            return false;
        }

        if (IsCollectionOwnedByTargetScene(collection))
        {
            SceneCollectionWhitelist.Add(baseName);
            return true;
        }

        if (SceneCollectionWhitelist.Contains(baseName))
        {
            return true;
        }

        return !enforceWhitelist
            && string.Equals(SceneManager.GetActiveScene().name, TargetSceneName, StringComparison.Ordinal);
    }

    private static bool IsCollectionOwnedByTargetScene(tk2dSpriteCollectionData collection)
    {
        var go = collection.gameObject;
        if (go == null)
        {
            return false;
        }

        var scene = go.scene;
        return scene.IsValid() && string.Equals(scene.name, TargetSceneName, StringComparison.Ordinal);
    }

    private static string GetPreferredCollectionName(tk2dSpriteCollectionData collection)
    {
        if (!string.IsNullOrWhiteSpace(collection.spriteCollectionName))
        {
            return collection.spriteCollectionName;
        }

        return collection.name ?? string.Empty;
    }

    private static string GetBaseCollectionName(string currentName)
    {
        string suffix = GetSuffix();
        if (!string.IsNullOrEmpty(suffix) && currentName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return currentName[..^suffix.Length].Trim();
        }

        return currentName.Trim();
    }

    private static string GetSuffix() => DefaultSuffix;

    private enum CollectionNamespaceOutcome
    {
        Renamed,
        AlreadyNamespaced,
        AlreadyProcessed,
        NotWhitelisted,
        MissingName,
        NullCollection,
    }
}
