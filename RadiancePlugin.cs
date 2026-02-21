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
        Configuration.EnableImmortalLight.SettingChanged += OnRuntimeFeatureSettingChanged;
        Configuration.EnableVanillaRadianceFix.SettingChanged += OnRuntimeFeatureSettingChanged;

        SceneManager.activeSceneChanged += OnSceneChange;

        Log.InfoAlways($"Plugin {Name} ({Id}) has loaded!");
    }

    private void OnRuntimeFeatureSettingChanged(object sender, EventArgs e)
    {
        RadiancePatches.RefreshFeatureBehavioursInScene();
    }

    private void OnSceneChange(Scene oldScene, Scene newScene)
    {
        if (oldScene.name == "Menu_Title")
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

            StartCoroutine(assetManager.PreloadAllAssets());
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
            Configuration.EnableImmortalLight.SettingChanged -= OnRuntimeFeatureSettingChanged;
            Configuration.EnableVanillaRadianceFix.SettingChanged -= OnRuntimeFeatureSettingChanged;
        }

        SceneManager.activeSceneChanged -= OnSceneChange;
    }
}

