using BepInEx;
using System;
using HarmonyLib;
using Radiance.Managers;
using Radiance.Patches;
using Radiance.Tools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Radiance;

[BepInAutoPlugin(id: "io.github.xieedechunniunai.radiance")]
public partial class RadiancePlugin : BaseUnityPlugin
{
    public static RadiancePlugin? Instance { get; private set; }

    private Harmony? _harmony;
    private GameObject? _radianceManager;
    private bool _refreshEntrance;

    private void Awake()
    {
        Instance = this;
        Log.Init(Logger);
        Configuration.Init(Config);

        _harmony = new Harmony(Id);
        _harmony.PatchAll(typeof(FsmFixPatches));
        _harmony.PatchAll(typeof(GodfinderIconPatches));
        _harmony.PatchAll(typeof(RadiancePatches));
        _harmony.PatchAll(typeof(MemoryScenePatches));
        _harmony.PatchAll(typeof(SceneTransitionPatches));
        _harmony.PatchAll(typeof(Tk2dCollectionPatches));
        _harmony.PatchAll(typeof(RadiantOrbFixPatches));
        Log.Info("Harmony patches applied");

        Configuration.EnableMod.SettingChanged += OnRuntimeFeatureSettingChanged;

        SceneManager.activeSceneChanged += OnSceneChange;

        Log.InfoAlways($"Plugin {Name} ({Id}) has loaded!");
    }

    private void OnRuntimeFeatureSettingChanged(object sender, EventArgs e) => _refreshEntrance = true;

    private void LateUpdate()
    {
        if (!_refreshEntrance) return;
        _refreshEntrance = false;
        RadianceSceneManager.Instance?.RefreshEntrance();
    }

    private void OnSceneChange(Scene oldScene, Scene newScene)
    {
        if (oldScene.name == "Menu_Title" || (newScene.name == "Belltown" && _radianceManager == null))
        {
            CreateManager();
        }
    }

    private void CreateManager()
    {
        _radianceManager = GameObject.Find("RadianceManager");
        if (_radianceManager == null)
        {
            _radianceManager = new GameObject("RadianceManager");
            UnityEngine.Object.DontDestroyOnLoad(_radianceManager);

            var assetManager = _radianceManager.AddComponent<AssetManager>();
            _radianceManager.AddComponent<RadianceSceneManager>();
            _radianceManager.AddComponent<ConfigUI>();

            Log.Info("Created persistent RadianceManager");

            assetManager.StartCoroutine(assetManager.PreloadAllAssets());
            RadianceSceneManager.Instance?.RefreshEntrance();
        }
        else
        {
            Log.Info("Found existing persistent RadianceManager");
        }
    }

    private void OnDestroy()
    {
        if (Configuration.IsInitialized)
        {
            Configuration.EnableMod.SettingChanged -= OnRuntimeFeatureSettingChanged;
        }

        SceneManager.activeSceneChanged -= OnSceneChange;
        if (_radianceManager != null) Destroy(_radianceManager);
        _harmony?.UnpatchSelf();
        Instance = null;
    }
}

