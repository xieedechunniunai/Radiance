using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UScene = UnityEngine.SceneManagement.Scene;

namespace Satchel;

/// <summary>
/// Minimal Satchel-compatible GameObject helpers used by ImmortalLight migration.
/// </summary>
public static class GameObjectUtils
{
    public static T GetAddComponent<T>(this GameObject go) where T : Component
    {
        var component = go.GetComponent<T>();
        if (component == null)
        {
            component = go.AddComponent<T>();
        }

        return component;
    }

    public static GameObject? FindGameObjectInChildren(this GameObject gameObject, string name, bool useBaseName = false)
    {
        if (gameObject == null)
        {
            return null;
        }

        foreach (var transform in gameObject.GetComponentsInChildren<Transform>(true))
        {
            if (transform.GetName(useBaseName) == name)
            {
                return transform.gameObject;
            }
        }

        return null;
    }

    public static void FindAllChildren(this GameObject go, List<GameObject> allGoList)
    {
        if (go == null || allGoList == null)
        {
            return;
        }

        for (int i = 0; i < go.transform.childCount; i++)
        {
            var child = go.transform.GetChild(i).gameObject;
            allGoList.Add(child);
        }

        for (int i = 0; i < go.transform.childCount; i++)
        {
            go.transform.GetChild(i).gameObject.FindAllChildren(allGoList);
        }
    }

    public static List<GameObject> GetAllGameObjects(this UScene scene)
    {
        var all = new List<GameObject>();
        foreach (var root in scene.GetRootGameObjects())
        {
            all.Add(root);
            root.FindAllChildren(all);
        }

        return all;
    }

    public static string GetName(this Transform transform, bool useBaseName = false)
    {
        return transform.gameObject.GetName(useBaseName);
    }

    public static string GetName(this GameObject go, bool useBaseName = false)
    {
        string result = go.name;
        if (!useBaseName)
        {
            return result;
        }

        result = result.ToLowerInvariant();
        result = result.Replace("(clone)", string.Empty).Trim();
        result = result.Replace("cln", string.Empty).Trim();
        result = Regex.Replace(result, @"\([0-9+]+\)", string.Empty).Trim();
        result = Regex.Replace(result, @"[0-9+]+$", string.Empty).Trim();
        result = result.Replace("(clone)", string.Empty).Trim();
        return result;
    }
}
