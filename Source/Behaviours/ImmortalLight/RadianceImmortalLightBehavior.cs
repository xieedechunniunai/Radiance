using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using Radiance.Managers;
using Radiance.Tools;
using Satchel;
using Satchel.Futils;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace Radiance.Behaviours.ImmortalLight;

/// <summary>
/// ImmortalLight-style combat FSM tweaks for Absolute Radiance in GG_Radiance.
/// </summary>
public class RadianceImmortalLightBehavior : MonoBehaviour
{
    private const string TargetSceneName = "GG_Radiance";
    private const string ControlFsmName = "Control";
    private const string AttackChoicesFsmName = "Attack Choices";
    private const string AttackCommandsFsmName = "Attack Commands";
    private const string PhaseControlFsmName = "Phase Control";
    private const int OrbPoolSize = 73;

    private const int ImmortalInitHp = 5000;
    private const int P2SpikeWaves = 4000;
    private const int P3A1Rage = 3000;
    private const int P4Stun1 = 2500;
    private const int P5Acend = 1000;
    private const int ScreamHp = 2000;
    private const float ZoomOutTarget = 0.8f;
    private const float ZoomInTarget = 0.9f;
    private const float ZoomSpeed = 0.4f;

    private PlayMakerFSM? _controlFsm;
    private PlayMakerFSM? _attackChoicesFsm;
    private PlayMakerFSM? _attackCommandsFsm;
    private PlayMakerFSM? _phaseControlFsm;
    private HealthManager? _healthManager;

    private bool _isInitialized;
    private bool _hasAppliedBaseTweaks;
    private bool _hasAppliedClimbPlatsTweaks;
    private bool _hasAppliedTendrilsTweaks;
    private bool _hasAppliedRuntimeCombatTweaks;
    private bool _hasAppliedPlatsPhaseCombatTweaks;
    private bool _hasLoggedMissingFsms;
    private bool _hasSetupOrbPool;
    private bool _hasResolvedBeamPrefab;
    private bool _hasLoggedHeroGlobalRepair;
    private bool _inFinalPhase;
    private bool _finalSet1;
    private bool _finalSet2;

    private float _ascendGap = 0.5f;
    private float _ascendGapNow;
    private float _ascendHeight = 70f;
    private float _finalGap = 5f;
    private float _finalGapNow;

    private GameObject? _knight;
    private GameObject? _orbBeamPrefab;
    private AudioClip? _beamAnticClip;
    private AudioClip? _beamFireClip;
    private AudioClip? _orbSpawnClip;
    private AudioClip? _clockTickClip;
    private AudioMixerGroup? _beamMixerGroup;
    private bool _hasLoggedMissingBeamPrefab;

    private readonly List<GameObject> _orbList = new();
    private readonly List<GameObject> _pooledOrbs = new();
    private readonly List<GameObject> _phaseBeams = new();

    private GameObject? _clockRoot;
    private GameObject? _clockHourHand;
    private GameObject? _clockMinuteHand;
    private GameObject? _clockSecondHand;
    private float _clockHourAngle = (90f - DateTime.Now.Hour * 30f) % 360f;
    private float _clockMinuteAngle = (90f - DateTime.Now.Minute * 6f) % 360f;
    private float _clockSecondAngle = (90f - DateTime.Now.Second * 6f) % 360f;
    private float _clockTickGap = 0.2f;
    private float _clockTickNow;
    private Coroutine? _zoomCoroutine;
    private bool _isCameraZoomAdjusted;
    private bool _hasCapturedCameraZoom;
    private float _capturedCameraZoom = 1f;
    private float _rageEyesKickCooldown;

    public void Initialize(PlayMakerFSM fsm)
    {
        _controlFsm = fsm;
        _isInitialized = true;
        TryApplyBaseTweaks();
    }

    private void Update()
    {
        TryResolveHeroObject();

        if (_isCameraZoomAdjusted && !IsTargetSceneContext())
        {
            RestoreCameraZoom();
        }

        if (!_isInitialized || !Configuration.IsImmortalLightEnabled)
        {
            return;
        }

        EnsureGlobalHeroReference();

        if (!_hasAppliedBaseTweaks)
        {
            TryApplyBaseTweaks();
            return;
        }

        if (!_hasAppliedRuntimeCombatTweaks)
        {
            TryApplyRuntimeCombatTweaks();
        }

        TryResolveBeamPrefab();
        TryApplyPhaseRuntimeTweaks();
        TryApplyPlatsPhaseFallbackTweaks();
        TryEnsureRageEyesLoop();
        RunAscendCastRuntimeLoop();
        RunFinalPlatformRuntimeLoop();
    }

    private void TryApplyPlatsPhaseFallbackTweaks()
    {
        if (_hasAppliedTendrilsTweaks && _hasAppliedPlatsPhaseCombatTweaks)
        {
            return;
        }

        if (_controlFsm == null || _attackChoicesFsm == null || _attackCommandsFsm == null)
        {
            return;
        }

        string controlState = _controlFsm.ActiveStateName ?? string.Empty;
        string commandsState = _attackCommandsFsm.ActiveStateName ?? string.Empty;
        int arena = _attackChoicesFsm.GetVariable<FsmInt>("Arena")?.Value ?? 1;

        // Some ports change the Control state names; use multiple signals to decide we're in the plats phase.
        bool looksLikePlatsPhase =
            arena != 1
            || controlState.IndexOf("Tendrils", StringComparison.OrdinalIgnoreCase) >= 0
            || string.Equals(commandsState, "Eb Extra Wait", StringComparison.Ordinal);

        if (!looksLikePlatsPhase)
        {
            return;
        }

        if (!_hasAppliedTendrilsTweaks)
        {
            ApplyTendrilsTweaks();
        }

        if (!_hasAppliedPlatsPhaseCombatTweaks)
        {
            ApplyPlatsPhaseCombatTweaks();
        }
    }

    private void TryEnsureRageEyesLoop()
    {
        if (_controlFsm == null || _attackCommandsFsm == null)
        {
            return;
        }

        string controlState = _controlFsm.ActiveStateName ?? string.Empty;
        bool inRage = controlState.StartsWith("Rage", StringComparison.Ordinal);
        if (!inRage)
        {
            _rageEyesKickCooldown = 0f;
            return;
        }

        // Avoid triggering during the teleport/antic windup.
        if (string.Equals(controlState, "Rage1 Tele", StringComparison.Ordinal)
            || string.Equals(controlState, "Rage1 Antic", StringComparison.Ordinal))
        {
            return;
        }

        string commandsState = _attackCommandsFsm.ActiveStateName ?? string.Empty;
        bool isInRageEyeLoop =
            string.Equals(commandsState, "NF Glow 2", StringComparison.Ordinal)
            || string.Equals(commandsState, "EB 4", StringComparison.Ordinal)
            || string.Equals(commandsState, "EB 5", StringComparison.Ordinal)
            || string.Equals(commandsState, "EB 6", StringComparison.Ordinal);

        if (isInRageEyeLoop)
        {
            return;
        }

        if (_rageEyesKickCooldown > 0f)
        {
            _rageEyesKickCooldown -= Time.deltaTime;
            return;
        }

        _attackCommandsFsm.SendEvent("RAGE EYES");
        _rageEyesKickCooldown = 0.75f;
        Log.Info("[RadianceImmortalLightBehavior] Forced RAGE EYES event (Rage phase fallback).");
    }


    private static IEnumerable<string> GetTransitionTargets(PlayMakerFSM? fsm, string stateName, string eventName)
    {
        if (fsm == null)
        {
            yield break;
        }

        var state = FindState(fsm, stateName);
        if (state?.Transitions == null)
        {
            yield break;
        }

        foreach (var transition in state.Transitions)
        {
            if (transition?.FsmEvent?.Name == eventName)
            {
                yield return transition.ToState ?? string.Empty;
            }
        }
    }
    private void OnDisable()
    {
        RestoreCameraZoom();
    }

    private void OnDestroy()
    {
        _isInitialized = false;
        RestoreCameraZoom();

        foreach (var orb in _orbList)
        {
            if (orb != null)
            {
                Destroy(orb);
            }
        }
        _orbList.Clear();

        foreach (var orb in _pooledOrbs)
        {
            if (orb != null)
            {
                Destroy(orb);
            }
        }
        _pooledOrbs.Clear();

        foreach (var beam in _phaseBeams)
        {
            if (beam != null)
            {
                Destroy(beam);
            }
        }
        _phaseBeams.Clear();

        DestroyClockVisual();
        _hasSetupOrbPool = false;
        _hasResolvedBeamPrefab = false;
        _inFinalPhase = false;
        _finalSet1 = false;
        _finalSet2 = false;
        _ascendGapNow = 0f;
        _finalGapNow = 0f;
        _hasLoggedHeroGlobalRepair = false;
    }

    private void TryApplyBaseTweaks()
    {
        if (_hasAppliedBaseTweaks || !Configuration.IsImmortalLightEnabled)
        {
            return;
        }

        if (!IsTargetSceneContext())
        {
            return;
        }

        if (!TryCacheFsms())
        {
            if (!_hasLoggedMissingFsms)
            {
                _hasLoggedMissingFsms = true;
                Log.Warn("[RadianceImmortalLightBehavior] Missing required FSMs, waiting.");
            }

            return;
        }

        var changedFsms = new HashSet<PlayMakerFSM>();
        int changedCount = 0;
        changedCount += PatchRadianceStats(changedFsms);
        changedCount += PatchBeamSweeperWeights(changedFsms);
        changedCount += PatchRageBase(changedFsms);
        changedCount += PatchOrbBase(changedFsms);
        changedCount += PatchEyeBeamBase(changedFsms);
        changedCount += PatchNailWallBase(changedFsms);
        changedCount += PatchNailFanBase(changedFsms);
        changedCount += PatchAscendAndFinalBase(changedFsms);
        changedCount += PatchPhaseEntryHooks(changedFsms);

        foreach (var fsm in changedFsms)
        {
            ReinitializeFsm(fsm);
        }

        _hasAppliedBaseTweaks = true;
        Log.Info($"[RadianceImmortalLightBehavior] Applied base combat FSM tweaks: {changedCount}");
    }

    private void TryApplyPhaseRuntimeTweaks()
    {
        if (_controlFsm == null)
        {
            return;
        }

        string activeState = _controlFsm.ActiveStateName;
        if (!_hasAppliedClimbPlatsTweaks && string.Equals(activeState, "Climb Plats1", StringComparison.Ordinal))
        {
            ApplyClimbPlatsTweaks();
        }

        if (!_hasAppliedTendrilsTweaks && string.Equals(activeState, "Tendrils1", StringComparison.Ordinal))
        {
            ApplyTendrilsTweaks();
        }

        if (!_hasAppliedPlatsPhaseCombatTweaks && string.Equals(activeState, "Tendrils1", StringComparison.Ordinal))
        {
            ApplyPlatsPhaseCombatTweaks();
        }
    }

    private void TryApplyRuntimeCombatTweaks()
    {
        if (_hasAppliedRuntimeCombatTweaks || !Configuration.IsImmortalLightEnabled)
        {
            return;
        }

        if (!TryCacheFsms() || _controlFsm == null || _attackChoicesFsm == null || _attackCommandsFsm == null)
        {
            return;
        }

        TryResolveHeroObject();
        ResolveBeamAudioClips();
        ResolveClockTickClip();

        int changed = 0;
        changed += ApplySceneCombatTweaks();
        changed += ApplyBeamSweeperCombatTweaks();
        changed += ApplyOrbCombatTweaks();
        changed += ApplyEyeBeamCombatTweaks();
        changed += ApplyNailFanCombatTweaks();
        changed += ApplySpikeCombatTweaks();
        changed += SetupOrbPool();
        changed += ApplyAscendCombatTweaks();
        changed += ApplyFinalCombatTweaks();

        ReinitializeFsm(_attackChoicesFsm);
        ReinitializeFsm(_attackCommandsFsm);
        ReinitializeFsm(_controlFsm);

        _hasAppliedRuntimeCombatTweaks = true;
        Log.Info($"[RadianceImmortalLightBehavior] Applied runtime combat tweaks: {changed}");
    }

    private void TryResolveHeroObject()
    {
        var hero = HeroController.instance?.gameObject;
        if (hero != null)
        {
            _knight = hero;
            return;
        }

        _knight ??= GameObject.Find("Knight");
    }

    private void EnsureGlobalHeroReference()
    {
        if (_knight == null)
        {
            return;
        }

        var globalVariables = HutongGames.PlayMaker.FsmVariables.GlobalVariables;
        var heroVariable = FindFsmGameObject(globalVariables, "Hero");
        if (heroVariable == null || ReferenceEquals(heroVariable.Value, _knight))
        {
            return;
        }

        heroVariable.Value = _knight;
        if (!_hasLoggedHeroGlobalRepair)
        {
            _hasLoggedHeroGlobalRepair = true;
            Log.Warn("[RadianceImmortalLightBehavior] Repaired PlayMaker global Hero reference.");
        }
    }

    private void RetargetChaseActionToBoss(ChaseObjectV2? chaseAction)
    {
        if (chaseAction == null)
        {
            return;
        }

        // Avoid writing through target.Value directly: some ports bind this to
        // the global "Hero" variable, which would hijack final cutscene targets.
        chaseAction.target = new FsmGameObject
        {
            Value = gameObject
        };
    }

    private void ResolveBeamAudioClips()
    {
        if (_attackCommandsFsm == null)
        {
            return;
        }

        var antic = GetTypedAction<AudioPlayerOneShotSingle>(_attackCommandsFsm, "Aim", 1);
        if (antic?.audioClip?.Value is AudioClip anticClip)
        {
            _beamAnticClip = anticClip;
        }

        var fire = GetTypedAction<AudioPlayerOneShotSingle>(_attackCommandsFsm, "Aim", 3);
        if (fire?.audioClip?.Value is AudioClip fireClip)
        {
            _beamFireClip = fireClip;
        }

        if (_beamMixerGroup == null)
        {
            var source = _attackCommandsFsm.GetComponent<AudioSource>()
                ?? _attackCommandsFsm.gameObject
                    .GetComponentsInChildren<AudioSource>(true)
                    .FirstOrDefault(s => s != null && s.outputAudioMixerGroup != null);
            if (source?.outputAudioMixerGroup != null)
            {
                _beamMixerGroup = source.outputAudioMixerGroup;
            }
        }
    }

    private void ResolveOrbSpawnClip(GameObject orbPrefab)
    {
        if (_orbSpawnClip != null || orbPrefab == null)
        {
            return;
        }

        var orbFsm = orbPrefab.LocateMyFSM("Orb Control");
        if (orbFsm == null)
        {
            return;
        }

        var initAudio = GetTypedAction<AudioPlaySimple>(orbFsm, "Init", 0);
        if (initAudio?.oneShotClip?.Value is AudioClip clip)
        {
            _orbSpawnClip = clip;
            return;
        }

        var initAudioPlayer = GetTypedAction<AudioPlayerOneShotSingle>(orbFsm, "Init", 0);
        if (initAudioPlayer?.audioClip?.Value is AudioClip clip2)
        {
            _orbSpawnClip = clip2;
            return;
        }

        _orbSpawnClip = _beamFireClip;
    }

    private void ResolveClockTickClip()
    {
        if (_clockTickClip != null)
        {
            return;
        }

        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var resourceName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("clock.wav", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(resourceName))
            {
                return;
            }

            using var stream = asm.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                return;
            }

            var (samples, sampleRate, numChannels) = LoadWavFromStream(stream);
            if (samples == null || samples.Length == 0)
            {
                return;
            }

            var clip = AudioClip.Create(
                "ClockTick",
                samples.Length / numChannels,
                numChannels,
                sampleRate,
                false
            );
            clip.SetData(samples, 0);
            _clockTickClip = clip;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RadianceImmortalLightBehavior] Failed to load clock tick clip: {ex.Message}");
        }
    }

    /// <summary>
    /// 解析 WAV 流，返回 float 样本、采样率、声道数。支持 16-bit PCM。
    /// </summary>
    private static (float[]? samples, int sampleRate, int numChannels) LoadWavFromStream(Stream stream)
    {
        using var br = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (br.ReadUInt32() != 0x46464952) // "RIFF"
        {
            return (null, 0, 0);
        }

        br.ReadUInt32(); // file size - 8
        if (br.ReadUInt32() != 0x45564157) // "WAVE"
        {
            return (null, 0, 0);
        }

        int sampleRate = 0;
        int numChannels = 0;
        int bitsPerSample = 0;
        byte[]? dataBytes = null;

        while (stream.Position < stream.Length)
        {
            var chunkId = br.ReadBytes(4);
            var chunkSize = br.ReadInt32();
            if (chunkSize < 0 || stream.Position + chunkSize > stream.Length)
            {
                break;
            }

            if (chunkId[0] == 'f' && chunkId[1] == 'm' && chunkId[2] == 't' && chunkId[3] == ' ')
            {
                var audioFormat = br.ReadUInt16();
                numChannels = br.ReadUInt16();
                sampleRate = br.ReadInt32();
                br.ReadInt32(); // byte rate
                br.ReadUInt16(); // block align
                bitsPerSample = br.ReadUInt16();
                if (chunkSize > 16)
                {
                    br.ReadBytes(chunkSize - 16);
                }
            }
            else if (chunkId[0] == 'd' && chunkId[1] == 'a' && chunkId[2] == 't' && chunkId[3] == 'a')
            {
                dataBytes = br.ReadBytes(chunkSize);
                break;
            }
            else
            {
                br.ReadBytes(chunkSize);
            }
        }

        if (dataBytes == null || sampleRate <= 0 || numChannels <= 0)
        {
            return (null, 0, 0);
        }

        float[] samples;
        if (bitsPerSample == 16)
        {
            samples = new float[dataBytes.Length / 2];
            for (int i = 0; i < samples.Length; i++)
            {
                var s = (short)(dataBytes[i * 2] | (dataBytes[i * 2 + 1] << 8));
                samples[i] = s / 32768f;
            }
        }
        else if (bitsPerSample == 8)
        {
            samples = new float[dataBytes.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (dataBytes[i] - 128) / 128f;
            }
        }
        else
        {
            return (null, 0, 0);
        }

        return (samples, sampleRate, numChannels);
    }

    private void TryResolveBeamPrefab()
    {
        if (_hasResolvedBeamPrefab || _attackCommandsFsm == null)
        {
            return;
        }

        var beamVar = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Ascend Beam");
        if (beamVar?.Value == null)
        {
            if (!_hasLoggedMissingBeamPrefab && string.Equals(_attackCommandsFsm.ActiveStateName, "Idle", StringComparison.Ordinal))
            {
                _hasLoggedMissingBeamPrefab = true;
                Log.Warn("[RadianceImmortalLightBehavior] Ascend Beam prefab is still null in Idle state.");
            }

            return;
        }

        _orbBeamPrefab = beamVar.Value;
        _hasResolvedBeamPrefab = true;
        _hasLoggedMissingBeamPrefab = false;
        CacheBeamMixerGroupFromGameObject(_orbBeamPrefab);
    }

    private int ApplySceneCombatTweaks()
    {
        int changed = 0;
        var scene = SceneManager.GetActiveScene();
        string[] disabled =
        {
            "GG_scenery_0004_17 (80)",
            "GG_scenery_0004_17 (86)",
            "GG_scenery_0004_17 (87)",
            "GG_scenery_0004_17 (89)",
            "GG_scenery_0004_17 (90)"
        };

        foreach (var go in scene.GetAllGameObjects())
        {
            if (Array.IndexOf(disabled, go.name) < 0 || !go.activeSelf)
            {
                continue;
            }

            go.SetActive(false);
            changed++;
        }

        return changed;
    }

    private int ApplyBeamSweeperCombatTweaks()
    {
        if (_attackChoicesFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Beam Sweep L", 1);
        changed += TryInsertCustomAction(
            _attackChoicesFsm,
            "Beam Sweep L",
            1,
            () => StartCoroutine(BeginSweeperCoroutine(true, 20f))
        );

        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Beam Sweep R", 1);
        changed += TryInsertCustomAction(
            _attackChoicesFsm,
            "Beam Sweep R",
            1,
            () => StartCoroutine(BeginSweeperCoroutine(false, 20f))
        );

        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Beam Sweep L 2", 1);
        changed += TryInsertCustomAction(
            _attackChoicesFsm,
            "Beam Sweep L 2",
            1,
            () => StartCoroutine(BeginSweeperCoroutine(true, 30f))
        );

        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Beam Sweep R 2", 1);
        changed += TryInsertCustomAction(
            _attackChoicesFsm,
            "Beam Sweep R 2",
            1,
            () => StartCoroutine(BeginSweeperCoroutine(false, 30f))
        );

        return changed;
    }

    private int ApplyOrbCombatTweaks()
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        // Clean up any leftover orb-beams from the previous orb attack.
        // IMPORTANT: insert at index 3 so we don't disturb Orb Antic indices used elsewhere.
        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Orb Antic",
            3,
            () =>
            {
                for (int i = _phaseBeams.Count - 1; i >= 0; i--)
                {
                    var beam = _phaseBeams[i];
                    if (beam == null)
                    {
                        _phaseBeams.RemoveAt(i);
                        continue;
                    }

                    Destroy(beam);
                }

                _phaseBeams.Clear();
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Spawn Fireball",
            3,
            () =>
            {
                var projectile = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Projectile")?.Value;
                if (projectile == null)
                {
                    return;
                }

                _orbList.Add(projectile);
                StartCoroutine(BeginBeamsCoroutine(projectile));
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Orb End",
            0,
            () =>
            {
                foreach (var orb in _orbList)
                {
                    if (orb == null)
                    {
                        continue;
                    }

                    var orbFsm = orb.LocateMyFSM("Orb Control");
                    orbFsm?.SendEvent("FIRE");
                }

                _orbList.Clear();

                // Orb-beams are separate Ascend Beam(Clone) objects; ensure they're turned off
                // even if some platform-phase patches didn't run.
                foreach (var beam in _phaseBeams)
                {
                    if (beam == null)
                    {
                        continue;
                    }

                    beam.SetActive(false);
                }
            }
        );

        return changed;
    }

    private int ApplyEyeBeamCombatTweaks()
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "EB 1",
            8,
            () =>
            {
                var burst1 = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Eye Beam Burst1")?.Value;
                var burst2 = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Eye Beam Burst2")?.Value;
                var burst3 = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Eye Beam Burst3")?.Value;
                if (burst1 == null || burst2 == null || burst3 == null)
                {
                    return;
                }

                float rotation = burst1.transform.rotation.eulerAngles.z;
                rotation += UnityEngine.Random.Range(10f, 30f);
                burst2.transform.SetRotation2D(rotation);
                rotation += UnityEngine.Random.Range(10f, 30f);
                burst3.transform.SetRotation2D(rotation);

                SendEventToBurstChildren(burst2, "ANTIC");
                SendEventToBurstChildren(burst3, "ANTIC");
                StartCoroutine(BurstRotateCoroutine(burst1, 40f, 0.5f, false));
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "EB 2",
            8,
            () =>
            {
                var burst2 = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Eye Beam Burst2")?.Value;
                if (burst2 != null)
                {
                    StartCoroutine(BurstRotateCoroutine(burst2, 40f, 0.5f, false));
                }
            }
        );
        // EB 1 已统一发出 ANTIC。不能按位置误删后续的 FIRE 或 END。
        if (GetAction(_attackCommandsFsm, "EB 2", 6) is SendEventByName { sendEvent.Value: "ANTIC" })
            changed += TryRemoveActionAtIndex(_attackCommandsFsm, "EB 2", 6);

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "EB 3",
            8,
            () =>
            {
                var burst3 = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Eye Beam Burst3")?.Value;
                if (burst3 != null)
                {
                    StartCoroutine(BurstRotateCoroutine(burst3, 40f, 0.5f, false));
                }
            }
        );
        // EB 1 已统一发出 ANTIC。不能按位置误删后续的 FIRE 或 END。
        if (GetAction(_attackCommandsFsm, "EB 3", 6) is SendEventByName { sendEvent.Value: "ANTIC" })
            changed += TryRemoveActionAtIndex(_attackCommandsFsm, "EB 3", 6);
        return changed;
    }

    private int ApplyNailFanCombatTweaks()
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryRemoveActionAtIndex(_attackCommandsFsm, "CW Spawn", 4);
        changed += TryInsertAction(
            _attackCommandsFsm,
            "CW Spawn",
            4,
            new Wait
            {
                time = new FsmFloat { Value = 0.07f },
                finishEvent = FsmEvent.Finished
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "CW Msg",
            1,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                if (attackObj == null)
                {
                    return;
                }

                if (UnityEngine.Random.Range(0, 2) == 0)
                {
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 0.4f, "FLY"));
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 2.4f, "NAIL END"));
                }
                else
                {
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 0.4f, "FAN ATTACK CW"));
                }
            }
        );

        changed += TryRemoveActionAtIndex(_attackCommandsFsm, "CCW Spawn", 4);
        changed += TryInsertAction(
            _attackCommandsFsm,
            "CCW Spawn",
            4,
            new Wait
            {
                time = new FsmFloat { Value = 0.07f },
                finishEvent = FsmEvent.Finished
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "CCW Msg",
            1,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                if (attackObj == null)
                {
                    return;
                }

                if (UnityEngine.Random.Range(0, 2) == 0)
                {
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 0.4f, "FLY"));
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 2.4f, "NAIL END"));
                }
                else
                {
                    StartCoroutine(SendEventToNailCoroutine(attackObj, 0.4f, "FAN ATTACK CCW"));
                }
            }
        );

        return changed;
    }

    private int ApplyNailWallCombatTweaks()
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb Top",
            3,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var attackFsm = attackObj?.LocateMyFSM("Control");
                if (attackFsm == null)
                {
                    return;
                }

                var typeVar = attackFsm.GetVariable<FsmInt>("Type");
                if (typeVar != null)
                {
                    typeVar.Value = UnityEngine.Random.Range(1, 6);
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb L",
            3,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var attackFsm = attackObj?.LocateMyFSM("Control");
                if (attackFsm == null)
                {
                    return;
                }

                var typeVar = attackFsm.GetVariable<FsmInt>("Type");
                if (typeVar != null)
                {
                    typeVar.Value = UnityEngine.Random.Range(1, 6);
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb R",
            3,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var attackFsm = attackObj?.LocateMyFSM("Control");
                if (attackFsm == null)
                {
                    return;
                }

                var typeVar = attackFsm.GetVariable<FsmInt>("Type");
                if (typeVar != null)
                {
                    typeVar.Value = UnityEngine.Random.Range(1, 6);
                }
            }
        );

        return changed;
    }

    private int ApplySpikeCombatTweaks()
    {
        var spikeControl = GameObject.Find("Spike Control")?.LocateMyFSM("Control");
        if (spikeControl == null)
        {
            return 0;
        }

        var spikes = new List<GameObject>();
        var baseSpike = GameObject.Find("Radiant Spike");
        if (baseSpike != null)
        {
            spikes.Add(baseSpike);
        }

        for (int i = 1; i <= 24; i++)
        {
            var spike = GameObject.Find($"Radiant Spike ({i})");
            if (spike != null)
            {
                spikes.Add(spike);
            }
        }

        spikes.Sort((a, b) => a.transform.GetPositionX() < b.transform.GetPositionX() ? 1 : -1);

        int changed = 0;
        foreach (var spike in spikes)
        {
            var controlFsm = spike.LocateMyFSM("Control");
            var saverFsm = spike.LocateMyFSM("Hero Saver");
            if (controlFsm == null || saverFsm == null)
            {
                continue;
            }

            changed += TrySetWaitTime(controlFsm, "Floor Antic", 2, 1f);
            changed += TryRemoveActionAtIndex(saverFsm, "Send", 0);
            changed += TryInsertCustomAction(
                saverFsm,
                "Send",
                0,
                () =>
                {
                    int center = spikes.IndexOf(spike);
                    int right = center + 1;
                    int left = center - 1;

                    while (right < spikes.Count)
                    {
                        var rightControl = spikes[right].LocateMyFSM("Control");
                        string activeName = rightControl?.ActiveStateName ?? string.Empty;
                        if (activeName == "Down" || activeName == "Downed")
                        {
                            break;
                        }

                        rightControl?.SendEvent("DOWN");
                        right++;
                    }

                    while (left >= 0)
                    {
                        var leftControl = spikes[left].LocateMyFSM("Control");
                        string activeName = leftControl?.ActiveStateName ?? string.Empty;
                        if (activeName == "Down" || activeName == "Downed")
                        {
                            break;
                        }

                        leftControl?.SendEvent("DOWN");
                        left--;
                    }

                    controlFsm.SendEvent("DOWN");
                }
            );
        }

        for (int i = 2; i <= 6; i++)
        {
            changed += TryRemoveActionAtIndex(spikeControl, "Wave L", 2);
            changed += TryRemoveActionAtIndex(spikeControl, "Wave R", 2);
        }

        changed += TryInsertCustomAction(
            spikeControl,
            "Wave L",
            2,
            () =>
            {
                foreach (var spike in spikes)
                {
                    if (UnityEngine.Random.Range(0, 3) > 0)
                    {
                        spike.LocateMyFSM("Control")?.SendEvent("UP");
                    }
                }
            }
        );

        changed += TryInsertCustomAction(
            spikeControl,
            "Wave R",
            2,
            () =>
            {
                foreach (var spike in spikes)
                {
                    if (UnityEngine.Random.Range(0, 3) > 0)
                    {
                        spike.LocateMyFSM("Control")?.SendEvent("UP");
                    }
                }
            }
        );

        ReinitializeFsm(spikeControl);
        return changed;
    }

    private int SetupOrbPool()
    {
        if (_hasSetupOrbPool || _attackCommandsFsm == null)
        {
            return 0;
        }

        var spawnAction = GetTypedAction<SpawnObjectFromGlobalPool>(_attackCommandsFsm, "Spawn Fireball", 1);
        var orbPrefab = spawnAction?.gameObject?.Value;
        if (orbPrefab == null)
        {
            return 0;
        }

        ResolveOrbSpawnClip(orbPrefab);

        int changed = 0;
        for (int i = 0; i < OrbPoolSize; i++)
        {
            var orb = Instantiate(orbPrefab);
            _pooledOrbs.Add(orb);

            var orbFsm = orb.LocateMyFSM("Orb Control");
            if (orbFsm == null)
            {
                continue;
            }

            changed += TryRemoveTransition(orbFsm, "Stop Particles", "FINISHED");

            var initAudio = GetTypedAction<AudioPlaySimple>(orbFsm, "Init", 0);
            if (initAudio != null)
            {
                initAudio.volume = 0.5f;
                changed++;
            }
        }

        if (_pooledOrbs.Count > 0)
        {
            var firstFsm = _pooledOrbs[0].LocateMyFSM("Orb Control");
            if (firstFsm != null)
            {
                var initDamage = GetTypedAction<SetDamageHeroAmount>(firstFsm, "Init", 5);
                if (initDamage != null)
                {
                    changed += TrySetFsmInt(ref initDamage.damageDealt, 0);
                }

                var dissipateDamage = GetTypedAction<SetDamageHeroAmount>(firstFsm, "Dissipate", 3);
                if (dissipateDamage != null)
                {
                    changed += TrySetFsmInt(ref dissipateDamage.damageDealt, 0);
                }
            }
        }

        foreach (var orb in _pooledOrbs)
        {
            var orbFsm = orb.LocateMyFSM("Orb Control");
            if (orbFsm == null)
            {
                continue;
            }

            changed += TryInsertCustomAction(orbFsm, "Stop Particles", 3, () => orb.SetActive(false));
            orb.SetActive(false);
        }

        _hasSetupOrbPool = true;
        return changed;
    }

    private int ApplyPlatsPhaseCombatTweaks()
    {
        if (_hasAppliedPlatsPhaseCombatTweaks || _attackCommandsFsm == null || _attackChoicesFsm == null || _controlFsm == null)
        {
            return 0;
        }

        int changed = 0;
        // In the original ImmortalLight mod, "Eb Extra Wait" is rerouted to "EB End" so the
        // orb circle replacement doesn't continue into the EB 7/8/9 beam loop.
        changed += FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "Eb Extra Wait", "FINISHED", "EB End");
        changed += TrySetWaitTime(_attackCommandsFsm, "Eb Extra Wait", 0, 3.5f);
        changed += TryInsertCustomAction(
            _controlFsm,
            "Tele Cast?",
            0,
            () =>
            {
                TryResolveBeamPrefab();
                if (_orbBeamPrefab == null || _knight == null)
                {
                    return;
                }

                int lastTelePos = FindFsmInt(_controlFsm.FsmVariables, "Last Tele Pos")?.Value ?? 0;
                if (lastTelePos != 6)
                {
                    float dy = _knight.transform.position.y - 1.5f - transform.position.y;
                    float dx = _knight.transform.position.x - transform.position.x;
                    float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    while (angle < 0f)
                    {
                        angle += 360f;
                    }

                    angle += UnityEngine.Random.Range(-5f, 5f);
                    GameObject beam = Instantiate(_orbBeamPrefab);
                    beam.transform.position = transform.position;
                    beam.transform.SetPositionY(transform.position.y + 1.5f);
                    beam.transform.SetRotation2D(angle);
                    StartCoroutine(BeamFireCoroutine(beam, 1.0f, 0.5f, 0f));
                }
                else
                {
                    GameObject beam = Instantiate(_orbBeamPrefab);
                    beam.transform.position = transform.position;
                    beam.transform.SetPositionY(transform.position.y + 1.5f);
                    beam.transform.SetRotation2D(180f);
                    StartCoroutine(BeamFireCoroutine(beam, 0f, 2f, 0f));
                    StartCoroutine(BurstRotateCoroutine(beam, 90f, 2f, true));
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Eb Extra Wait",
            0,
            () =>
            {
                if (UnityEngine.Random.Range(0, 2) == 0)
                {
                    StartCoroutine(OrbCircleCoroutine(gameObject, true));
                }
                else if (_knight != null)
                {
                    StartCoroutine(OrbCircleCoroutine(_knight, false));
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Final Event",
            0,
            () =>
            {
                if (_phaseBeams.Count == 0)
                {
                    return;
                }

                var audio = _phaseBeams[0].GetAddComponent<AudioSource>();
                ConfigureBeamAudioSource(audio, _phaseBeams[0]);
                PlayBeamOneShot(audio, _beamAnticClip, 0.5f);

                foreach (var beam in _phaseBeams)
                {
                    beam?.LocateMyFSM("Control")?.SendEvent("ANTIC");
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Orb Check",
            0,
            () =>
            {
                if (_phaseBeams.Count == 0)
                {
                    return;
                }

                var audio = _phaseBeams[0].GetAddComponent<AudioSource>();
                ConfigureBeamAudioSource(audio, _phaseBeams[0]);
                PlayBeamOneShot(audio, _beamFireClip, 0.5f);

                foreach (var beam in _phaseBeams)
                {
                    beam?.LocateMyFSM("Control")?.SendEvent("FIRE");
                }

                StartCoroutine(BeamEndAndAnticCoroutine());
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb L 2",
            3,
            () =>
            {
                int type = UnityEngine.Random.Range(6, 9);
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var attackFsm = attackObj?.LocateMyFSM("Control");
                if (attackFsm == null)
                {
                    return;
                }

                var top2Pos = GetTypedAction<SetPosition>(attackFsm, "Top 2", 0);
                if (top2Pos != null)
                {
                    TrySetFsmFloat(ref top2Pos.y, 58f);
                }

                var top2Float = GetTypedAction<SetFloatValue>(attackFsm, "Top 2", 2);
                if (top2Float != null)
                {
                    TrySetFsmFloat(ref top2Float.floatValue, 12f);
                }

                var tween = GetTypedAction<iTweenMoveBy>(attackFsm, "Tween", 0);
                if (tween != null)
                {
                    TrySetFsmVector3(ref tween.vector, new Vector3(0f, 50f, 0f));
                }

                var typeVar = attackFsm.GetVariable<FsmInt>("Type");
                if (typeVar != null)
                {
                    typeVar.Value = type;
                }
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb R 2",
            3,
            () =>
            {
                int type = UnityEngine.Random.Range(6, 9);
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var attackFsm = attackObj?.LocateMyFSM("Control");
                if (attackFsm == null)
                {
                    return;
                }

                var top2Pos = GetTypedAction<SetPosition>(attackFsm, "Top 2", 0);
                if (top2Pos != null)
                {
                    TrySetFsmFloat(ref top2Pos.y, 58f);
                }

                var top2Float = GetTypedAction<SetFloatValue>(attackFsm, "Top 2", 2);
                if (top2Float != null)
                {
                    TrySetFsmFloat(ref top2Float.floatValue, 12f);
                }

                var tween = GetTypedAction<iTweenMoveBy>(attackFsm, "Tween", 0);
                if (tween != null)
                {
                    TrySetFsmVector3(ref tween.vector, new Vector3(0f, 50f, 0f));
                }

                var typeVar = attackFsm.GetVariable<FsmInt>("Type");
                if (typeVar != null)
                {
                    typeVar.Value = type;
                }
            }
        );

        _hasAppliedPlatsPhaseCombatTweaks = true;
        ReinitializeFsm(_attackCommandsFsm);
        ReinitializeFsm(_controlFsm);
        return changed;
    }

    private int ApplyAscendCombatTweaks()
    {
        if (_attackCommandsFsm == null || _controlFsm == null)
        {
            return 0;
        }

        int changed = 0;
        _ascendGap = 0.5f;
        _ascendHeight = 70f;

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Comb Top 2",
            3,
            () =>
            {
                GameObject? nails = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                var nailsFsm = nails?.LocateMyFSM("Control");
                if (nails == null || nailsFsm == null)
                {
                    return;
                }

                if (_ascendHeight < 160f)
                {
                    _ascendHeight += 4.5f;
                }
                else
                {
                    _ascendGap = 1.2f;
                }

                var top2Pos = GetTypedAction<SetPosition>(nailsFsm, "Top 2", 0);
                if (top2Pos != null)
                {
                    TrySetFsmFloat(ref top2Pos.y, _ascendHeight);
                }

                var top2Float = GetTypedAction<SetFloatValue>(nailsFsm, "Top 2", 2);
                if (top2Float != null)
                {
                    TrySetFsmFloat(ref top2Float.floatValue, 8f);
                }

                var tween = GetTypedAction<iTweenMoveBy>(nailsFsm, "Tween", 0);
                if (tween != null)
                {
                    TrySetFsmVector3(ref tween.vector, new Vector3(0f, 150f, 0f));
                }

                TryInsertCustomAction(
                    nailsFsm,
                    "Antic",
                    2,
                    () =>
                    {
                        List<GameObject> nailList = new();
                        var nailsRoot = FindFsmGameObject(nailsFsm.FsmVariables, "Nails")?.Value;
                        nailsRoot?.FindAllChildren(nailList);

                        foreach (var nail in nailList)
                        {
                            if (!nail.name.Contains("Radiant Nail", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            nail.transform.SetPositionY(nail.transform.GetPositionY() + UnityEngine.Random.Range(-3f, 3f));
                            nail.transform.SetPositionX(nail.transform.GetPositionX() + UnityEngine.Random.Range(-0.75f, 0.75f));
                        }

                        TryRemoveActionAtIndex(nailsFsm, "Antic", 2);
                    }
                );
            }
        );

        changed += TryRemoveActionAtIndex(_controlFsm, "Plat Setup", 4);
        changed += TryRemoveActionAtIndex(_controlFsm, "Plat Setup", 2);
        changed += TryInsertCustomAction(
            _controlFsm,
            "Plat Setup",
            2,
            () =>
            {
                GameObject.Find("Radiant Plat Small (11)")?.LocateMyFSM("radiant_plat")?.SendEvent("APPEAR");
                GameObject.Find("Radiant Plat Small (10)")?.LocateMyFSM("radiant_plat")?.SendEvent("APPEAR");
                PlayerData.instance.SetHazardRespawn(new Vector3(59f, 46f, 0f), true);
                SetupClockVisual();
                StartZoomOutForAscend();
            }
        );

        changed += TryInsertCustomAction(
            _controlFsm,
            "Scream",
            8,
            () =>
            {
                var attackObj = FindFsmGameObject(_attackCommandsFsm.FsmVariables, "Attack Obj")?.Value;
                attackObj?.LocateMyFSM("Control")?.SetState("Reset");

                var abyssAscend = GameObject.Find("Abyss Pit")?.LocateMyFSM("Ascend");
                if (abyssAscend != null && _knight != null)
                {
                    abyssAscend.FsmVariables.FindFsmFloat("Hero Y").Value = _knight.transform.position.y;
                    abyssAscend.SendEvent("ASCEND");
                }

                PlayerData.instance.SetHazardRespawn(new Vector3(58f, 153f, 0f), true);
                DestroyClockVisual();
                _inFinalPhase = true;
            }
        );

        return changed;
    }

    private int ApplyFinalCombatTweaks()
    {
        if (_controlFsm == null || _attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryInsertAction(
            _controlFsm,
            "Scream",
            8,
            new Wait
            {
                time = new FsmFloat { Value = 5f },
                realTime = false
            }
        );

        changed += TryInsertCustomAction(
            _controlFsm,
            "Scream",
            2,
            () =>
            {
                StartZoomInForFinal();

                int count = Math.Min(3, _pooledOrbs.Count - 1);
                if (count <= 0)
                {
                    return;
                }

                float distance = 3f;
                for (int i = 1; i <= count; i++)
                {
                    var orb = _pooledOrbs[i];
                    var orbFsm = orb.LocateMyFSM("Orb Control");
                    if (orbFsm == null)
                    {
                        continue;
                    }

                    var chase1 = GetTypedAction<ChaseObjectV2>(orbFsm, "Chase Hero", 3);
                    RetargetChaseActionToBoss(chase1);

                    var chase2 = GetTypedAction<ChaseObjectV2>(orbFsm, "Chase Hero 2", 4);
                    RetargetChaseActionToBoss(chase2);

                    TryRemoveActionAtIndex(orbFsm, "Chase Hero", 2);
                    TryRemoveActionAtIndex(orbFsm, "Chase Hero", 0);
                    TryRemoveActionAtIndex(orbFsm, "Chase Hero 2", 3);
                    TryRemoveActionAtIndex(orbFsm, "Chase Hero 2", 2);
                    TryRemoveActionAtIndex(orbFsm, "Chase Hero 2", 0);

                    orb.transform.position = transform.position + distance * new Vector3(
                        Mathf.Cos(i * (360f / 3f) * Mathf.Deg2Rad),
                        Mathf.Sin(i * (360f / 3f) * Mathf.Deg2Rad),
                        0f
                    );
                    orbFsm.SetState("Init");
                }

                StartCoroutine(FinalShowCoroutine());
            }
        );

        changed += TryInsertCustomAction(
            _attackCommandsFsm,
            "Final Hit",
            0,
            () =>
            {
                int count = Math.Min(3, _pooledOrbs.Count - 1);
                for (int i = 1; i <= count; i++)
                {
                    var orb = _pooledOrbs[i];
                    var orbFsm = orb.LocateMyFSM("Orb Control");
                    orbFsm?.SendEvent("DESTROY");
                    orb.SetActive(false);
                }
            }
        );

        return changed;
    }

    private void RunAscendCastRuntimeLoop()
    {
        if (_controlFsm == null || _attackCommandsFsm == null || !string.Equals(_controlFsm.ActiveStateName, "Ascend Cast", StringComparison.Ordinal))
        {
            return;
        }

        if (_ascendGapNow >= _ascendGap)
        {
            _attackCommandsFsm.SendEvent("COMB TOP2");
            _ascendGapNow = 0f;
        }

        _ascendGapNow += Time.deltaTime;
        RotateClockHands();
    }

    private void RunFinalPlatformRuntimeLoop()
    {
        if (_healthManager == null || !_inFinalPhase)
        {
            return;
        }

        if (transform.position.y > 150f && _healthManager.hp <= 1500 && !_finalSet1)
        {
            _finalSet1 = true;
            var plat10 = GameObject.Find("Radiant Plat Small (10)")?.LocateMyFSM("radiant_plat");
            var plat11 = GameObject.Find("Radiant Plat Small (11)")?.LocateMyFSM("radiant_plat");
            if (plat10 != null && plat11 != null)
            {
                plat10.ChangeTransition("Idle", "SLOW VANISH", "Vanish Antic");
                plat11.ChangeTransition("Idle", "SLOW VANISH", "Vanish Antic");
                TrySetWaitTime(plat10, "Vanish Antic", 1, 1f);
                TrySetWaitTime(plat11, "Vanish Antic", 1, 1f);

                plat10.ChangeTransition("Appear 2", "SLOW VANISH", "Vanish Antic");
                plat11.ChangeTransition("Appear 2", "SLOW VANISH", "Vanish Antic");
                _finalSet2 = UnityEngine.Random.Range(0, 2) == 0;
                ToggleFinalPlatforms(_finalSet2);
            }
        }

        if (!_finalSet1)
        {
            return;
        }

        if (_finalGapNow >= _finalGap)
        {
            _finalGapNow = 0f;
            _finalSet2 = !_finalSet2;
            ToggleFinalPlatforms(_finalSet2);
        }

        _finalGapNow += Time.deltaTime;
    }

    private void ToggleFinalPlatforms(bool useLeft)
    {
        var plat10 = GameObject.Find("Radiant Plat Small (10)")?.LocateMyFSM("radiant_plat");
        var plat11 = GameObject.Find("Radiant Plat Small (11)")?.LocateMyFSM("radiant_plat");
        if (plat10 == null || plat11 == null)
        {
            return;
        }

        if (useLeft)
        {
            plat10.SendEvent("SLOW VANISH");
            plat11.SendEvent("APPEAR");
            PlayerData.instance.SetHazardRespawn(new Vector3(58f, 153f, 0f), true);
        }
        else
        {
            plat11.SendEvent("SLOW VANISH");
            plat10.SendEvent("APPEAR");
            PlayerData.instance.SetHazardRespawn(new Vector3(68f, 153f, 0f), false);
        }
    }

    private IEnumerator BeamFireCoroutine(GameObject beam, float antic, float fire, float end, AudioSource? sharedAudioSource = null)
    {
        var audioSource = sharedAudioSource ?? beam.GetAddComponent<AudioSource>();
        if (sharedAudioSource == null)
        {
            ConfigureBeamAudioSource(audioSource, beam);
        }

        beam.SetActive(true);

        var beamFsm = beam.LocateMyFSM("Control");
        PlayBeamOneShot(audioSource, _beamAnticClip, 0.5f);

        beamFsm?.SendEvent("ANTIC");
        yield return new WaitForSeconds(antic);

        PlayBeamOneShot(audioSource, _beamFireClip, 0.5f);

        beamFsm?.SendEvent("FIRE");
        yield return new WaitForSeconds(fire);
        beamFsm?.SendEvent("END");
        yield return new WaitForSeconds(end);
        yield return new WaitForSeconds(1f);
        Destroy(beam);
    }

    private IEnumerator BeginBeamsCoroutine(GameObject orb)
    {
        TryResolveBeamPrefab();

        if (_orbBeamPrefab == null || _attackChoicesFsm == null || _knight == null)
        {
            yield break;
        }

        GameObject beam = Instantiate(_orbBeamPrefab);
        GameObject beam2 = Instantiate(_orbBeamPrefab);
        beam.transform.SetRotation2D(0f);
        beam2.transform.SetRotation2D(0f);
        beam.transform.position = orb.transform.position;
        beam2.transform.position = orb.transform.position;

        float angle = UnityEngine.Random.Range(0f, 180f);
        int arena = _attackChoicesFsm.GetVariable<FsmInt>("Arena")?.Value ?? 1;
        if (arena != 1)
        {
            float dy = _knight.transform.position.y - orb.transform.position.y;
            float dx = _knight.transform.position.x - orb.transform.position.x;
            angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            while (angle < 0f)
            {
                angle += 360f;
            }
        }

        beam.transform.SetRotation2D(angle);
        beam2.transform.SetRotation2D(180f + angle);
        beam.SetActive(true);
        beam2.SetActive(true);

        if (arena != 1)
        {
            _phaseBeams.Add(beam);
            _phaseBeams.Add(beam2);
        }
        else
        {
            StartCoroutine(BeamFireCoroutine(beam, 1.0f, 0.3f, 0f));
            StartCoroutine(BeamFireCoroutine(beam2, 1.0f, 0.3f, 0f));
        }
    }

    private IEnumerator BeginSweeperCoroutine(bool left, float floor)
    {
        TryResolveBeamPrefab();
        if (_orbBeamPrefab == null)
        {
            yield break;
        }

        float ll;
        float lr;
        float rl;
        float rr;

        if (floor < 30f)
        {
            ll = 43f;
            lr = 45f;
            rl = 78f;
            rr = 80f;
        }
        else
        {
            ll = 32f;
            lr = 34f;
            rl = 83f;
            rr = 85f;
        }

        float le = UnityEngine.Random.Range(ll, lr);
        float ri = UnityEngine.Random.Range(rl, rr);

        if (left)
        {
            for (float x = le; x <= ri; x += 2.5f)
            {
                GameObject beam = Instantiate(_orbBeamPrefab);
                beam.transform.position = new Vector3(x, floor, 0f);
                beam.transform.SetRotation2D(90f);
                StartCoroutine(BeamFireCoroutine(beam, 1.0f, 0.5f, 0f));
                yield return new WaitForSeconds(0.05f);
            }
        }
        else
        {
            for (float x = ri; x >= le; x -= 2.5f)
            {
                GameObject beam = Instantiate(_orbBeamPrefab);
                beam.transform.position = new Vector3(x, floor - 5f, 0f);
                beam.transform.SetRotation2D(90f);
                StartCoroutine(BeamFireCoroutine(beam, 1.0f, 0.5f, 0f));
                yield return new WaitForSeconds(0.05f);
            }
        }
    }

    private IEnumerator SendEventToNailCoroutine(GameObject nail, float delay, string eventName)
    {
        yield return new WaitForSeconds(delay);
        nail.LocateMyFSM("Control")?.SendEvent(eventName);
    }

    private void SendEventToBurstChildren(GameObject go, string eventName)
    {
        if (go == null)
        {
            return;
        }

        List<GameObject> children = new();
        go.FindAllChildren(children);
        foreach (var child in children)
        {
            child.LocateMyFSM("Control")?.SendEvent(eventName);
        }
    }

    private IEnumerator BurstRotateCoroutine(GameObject beamBurst, float speed, float duration, bool forceDirection)
    {
        float timer = 0f;
        bool clockwise = UnityEngine.Random.Range(0, 2) == 0 || forceDirection;
        while (timer <= duration)
        {
            timer += Time.deltaTime;
            float delta = speed * Time.deltaTime;
            beamBurst.transform.Rotate(Vector3.back, clockwise ? -delta : delta, Space.Self);
            yield return null;
        }
    }

    private IEnumerator OrbCircleCoroutine(GameObject centerObject, bool expand)
    {
        if (_pooledOrbs.Count <= 1)
        {
            yield break;
        }

        var halo = GameObject.Find("Halo")?.GetComponent<SpriteRenderer>();
        float originalAlpha = halo != null ? halo.color.a : 1f;
        if (halo != null)
        {
            var color = halo.color;
            color.a = 1f;
            halo.color = color;
        }

        yield return new WaitForSeconds(0.5f);

        const int ringCount = 12;
        float degree = 360f / ringCount;
        float distance = expand ? 3f : 12f;
        int turn = 0;

        // Use 12 orbs per ring (original had 11 due to j < num+turn*num excluding j=12)
        for (int i = 0; i < 9; i++)
        {
            for (int j = 0; j < ringCount; j++)
            {
                int idx = 1 + j + turn * ringCount;
                if (idx >= _pooledOrbs.Count)
                {
                    break;
                }

                Vector3 pos = centerObject.transform.position + new Vector3(
                    Mathf.Cos(j * degree * Mathf.Deg2Rad) * distance,
                    Mathf.Sin(j * degree * Mathf.Deg2Rad) * distance,
                    0f
                );

                var orb = _pooledOrbs[idx];
                orb.transform.position = pos;
                orb.SetActive(true);
                orb.LocateMyFSM("Orb Control")?.SetState("Init");
            }

            // 手动播放 Orb 生成音效（与 phase beams 相同方式：用 boss AudioSource + Mixer）
            if (_orbSpawnClip != null && _attackCommandsFsm != null)
            {
                var audioSource = _attackCommandsFsm.GetComponent<AudioSource>()
                    ?? _attackCommandsFsm.gameObject.GetComponentInChildren<AudioSource>(true);
                if (audioSource != null)
                {
                    ConfigureBeamAudioSource(audioSource, _attackCommandsFsm.gameObject);
                    PlayBeamOneShot(audioSource, _orbSpawnClip, 0.5f);
                }
            }

            distance += expand ? 2f : -1f;
            yield return new WaitForSeconds(0.3f);

            for (int j = 0; j < ringCount; j++)
            {
                int idx = 1 + j + turn * ringCount;
                if (idx >= _pooledOrbs.Count)
                {
                    break;
                }

                _pooledOrbs[idx].LocateMyFSM("Orb Control")?.SendEvent("DESTROY");
            }

            turn = turn + 1 > 4 ? 0 : turn + 1;
        }

        _pooledOrbs[0].LocateMyFSM("Orb Control")?.SendEvent("DESTROY");
        if (halo != null)
        {
            var color = halo.color;
            color.a = originalAlpha;
            halo.color = color;
        }
    }

    private IEnumerator BeamEndAndAnticCoroutine()
    {
        yield return new WaitForSeconds(0.05f);
        foreach (var beam in _phaseBeams)
        {
            beam?.LocateMyFSM("Control")?.SendEvent("END");
        }

        yield return null;
        foreach (var beam in _phaseBeams)
        {
            beam?.LocateMyFSM("Control")?.SendEvent("ANTIC");
        }
    }

    private IEnumerator FinalShowCoroutine()
    {
        if (_pooledOrbs.Count < 2)
        {
            yield break;
        }

        float distance = 5f;
        float delay = 1.5f;
        float speed = 80f;
        float now = 0f;
        int spawnIndex = 1;
        List<GameObject> activeOrbs = new();

        yield return new WaitForSeconds(0.2f);

        _pooledOrbs[1].transform.position = transform.position + new Vector3(0f, distance, 0f);
        var initAudio = GetTypedAction<AudioPlaySimple>(_pooledOrbs[1].LocateMyFSM("Orb Control"), "Init", 0);
        if (initAudio != null)
        {
            initAudio.volume = 0.5f;
        }

        _pooledOrbs[1].SetActive(true);
        activeOrbs.Add(_pooledOrbs[1]);
        spawnIndex = 2;

        while (spawnIndex < 5)
        {
            if (now > delay)
            {
                now = 0f;
                if (spawnIndex < 4 && spawnIndex < _pooledOrbs.Count)
                {
                    _pooledOrbs[spawnIndex].transform.position = transform.position + new Vector3(0f, distance, 0f);
                    var audio = GetTypedAction<AudioPlaySimple>(_pooledOrbs[spawnIndex].LocateMyFSM("Orb Control"), "Init", 0);
                    if (audio != null)
                    {
                        audio.volume = 0.5f;
                    }

                    _pooledOrbs[spawnIndex].SetActive(true);
                    activeOrbs.Add(_pooledOrbs[spawnIndex]);
                }

                spawnIndex++;
            }

            foreach (var orb in activeOrbs)
            {
                orb.transform.RotateAround(transform.position, Vector3.back, speed * Time.deltaTime);
            }

            now += Time.deltaTime;
            yield return null;
        }

        foreach (var orb in activeOrbs)
        {
            orb.LocateMyFSM("Orb Control")?.SendEvent("FIRE");
        }
    }

    private void SetupClockVisual()
    {
        TryResolveBeamPrefab();
        if (_orbBeamPrefab == null || _attackCommandsFsm == null)
        {
            return;
        }

        DestroyClockVisual();

        var spawnAction = GetTypedAction<SpawnObjectFromGlobalPool>(_attackCommandsFsm, "Spawn Fireball", 1);
        if (spawnAction?.gameObject?.Value == null)
        {
            return;
        }

        _clockHourAngle = (90f - DateTime.Now.Hour * 30f) % 360f;
        _clockMinuteAngle = (90f - DateTime.Now.Minute * 6f) % 360f;
        _clockSecondAngle = (90f - DateTime.Now.Second * 6f) % 360f;
        _clockTickNow = 0f;

        _clockRoot = new GameObject("RadianceImmortalClock");
        // Keep the original ImmortalLight fixed clock anchor. Set position first, then add
        // children with SetParent(..., false) so they inherit local (0,0) = world (63, 97.5).
        // Do NOT call SetPosition2D(0,0) on children - that sets world position and would
        // move them to scene origin.
        _clockRoot.transform.SetPosition2D(63f, 97.5f);

        var body = Instantiate(spawnAction.gameObject.Value);
        body.transform.SetParent(_clockRoot.transform, false);
        body.transform.localPosition = new Vector3(0f, 0f, body.transform.localPosition.z);

        _clockHourHand = Instantiate(_orbBeamPrefab);
        _clockHourHand.transform.SetParent(_clockRoot.transform, false);
        _clockHourHand.transform.localScale = new Vector3(5f, 3f, 1f);
        _clockHourHand.transform.localPosition = new Vector3(0f, 0f, _clockHourHand.transform.localPosition.z);
        _clockHourHand.transform.SetRotation2D(_clockHourAngle);

        _clockMinuteHand = Instantiate(_orbBeamPrefab);
        _clockMinuteHand.transform.SetParent(_clockRoot.transform, false);
        _clockMinuteHand.transform.localScale = new Vector3(10f, 2f, 1f);
        _clockMinuteHand.transform.localPosition = new Vector3(0f, 0f, _clockMinuteHand.transform.localPosition.z);
        _clockMinuteHand.transform.SetRotation2D(_clockMinuteAngle);

        _clockSecondHand = Instantiate(_orbBeamPrefab);
        _clockSecondHand.transform.SetParent(_clockRoot.transform, false);
        _clockSecondHand.transform.SetScaleY(1f);
        _clockSecondHand.transform.localPosition = new Vector3(0f, 0f, _clockSecondHand.transform.localPosition.z);
        _clockSecondHand.transform.SetRotation2D(_clockSecondAngle);

        var clockAudioSource = _attackCommandsFsm?.GetComponent<AudioSource>()
            ?? _attackCommandsFsm?.gameObject.GetComponentInChildren<AudioSource>(true);
        if (clockAudioSource != null)
        {
            ConfigureBeamAudioSource(clockAudioSource, _attackCommandsFsm!.gameObject);
        }

        StartCoroutine(BeamFireCoroutine(_clockHourHand, 5f, 9999f, 0f, clockAudioSource));
        StartCoroutine(BeamFireCoroutine(_clockMinuteHand, 5f, 9999f, 0f, clockAudioSource));
        StartCoroutine(BeamFireCoroutine(_clockSecondHand, 5f, 9999f, 0f, clockAudioSource));
    }

    private void RotateClockHands()
    {
        if (_clockHourHand == null || _clockMinuteHand == null || _clockSecondHand == null)
        {
            return;
        }

        _clockTickNow += Time.deltaTime;
        if (_clockTickNow < _clockTickGap)
        {
            return;
        }

        _clockTickNow = 0f;

        // Play clock tick (original: bbgap=0.2s per tick, volume=1.5*soundVolume/10)
        if (_clockTickClip != null && _attackCommandsFsm != null)
        {
            var audioSource = _attackCommandsFsm.GetComponent<AudioSource>()
                ?? _attackCommandsFsm.gameObject.GetComponentInChildren<AudioSource>(true);
            if (audioSource != null)
            {
                ConfigureBeamAudioSource(audioSource, _attackCommandsFsm.gameObject);
                PlayBeamOneShot(audioSource, _clockTickClip, 1.5f);
            }
        }

        _clockSecondAngle -= 6f;
        if (_clockSecondAngle < 0f)
        {
            _clockSecondAngle += 360f;
        }

        _clockSecondHand.transform.SetRotation2D(_clockSecondAngle);
        _clockMinuteHand.transform.SetRotation2D(_clockMinuteAngle);
        _clockHourHand.transform.SetRotation2D(_clockHourAngle);
    }

    private void DestroyClockVisual()
    {
        if (_clockRoot != null)
        {
            Destroy(_clockRoot);
        }

        _clockRoot = null;
        _clockHourHand = null;
        _clockMinuteHand = null;
        _clockSecondHand = null;
        _clockTickNow = 0f;
    }

    private void StartZoomOutForAscend()
    {
        StartCameraZoomRoutine(ZoomOutTarget, 1.5f);
    }

    private void StartZoomInForFinal()
    {
        StartCameraZoomRoutine(ZoomInTarget, 0f);
    }

    private void StartCameraZoomRoutine(float targetZoom, float delay)
    {
        if (_zoomCoroutine != null)
        {
            StopCoroutine(_zoomCoroutine);
        }

        _zoomCoroutine = StartCoroutine(AdjustCameraZoomCoroutine(targetZoom, delay));
    }

    private IEnumerator AdjustCameraZoomCoroutine(float targetZoom, float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSeconds(delay);
        }

        var camera = TryGetMainTk2dCamera();
        if (camera == null)
        {
            _zoomCoroutine = null;
            yield break;
        }

        if (!_hasCapturedCameraZoom)
        {
            _capturedCameraZoom = camera.ZoomFactor;
            _hasCapturedCameraZoom = true;
        }

        _isCameraZoomAdjusted = true;
        while (camera != null && Mathf.Abs(camera.ZoomFactor - targetZoom) > 0.001f)
        {
            camera.ZoomFactor = Mathf.MoveTowards(camera.ZoomFactor, targetZoom, ZoomSpeed * Time.deltaTime);
            yield return null;
        }

        if (camera != null)
        {
            camera.ZoomFactor = targetZoom;
        }

        _zoomCoroutine = null;
    }

    private void RestoreCameraZoom()
    {
        if (!_isCameraZoomAdjusted)
        {
            return;
        }

        if (_zoomCoroutine != null)
        {
            StopCoroutine(_zoomCoroutine);
            _zoomCoroutine = null;
        }

        var camera = TryGetMainTk2dCamera();
        if (camera != null && _hasCapturedCameraZoom)
        {
            camera.ZoomFactor = _capturedCameraZoom;
        }

        _isCameraZoomAdjusted = false;
        _hasCapturedCameraZoom = false;
    }

    private static tk2dCamera? TryGetMainTk2dCamera()
    {
        var cameras = GameCameras.instance;
        if (cameras == null)
        {
            return null;
        }

        var cameraParent = cameras.gameObject.FindGameObjectInChildren("CameraParent");
        if (cameraParent == null)
        {
            return null;
        }

        var tk2dCameraObject = cameraParent.FindGameObjectInChildren("tk2dCamera");
        if (tk2dCameraObject == null)
        {
            return null;
        }

        return tk2dCameraObject.GetComponent<tk2dCamera>();
    }

    private void CacheBeamMixerGroupFromGameObject(GameObject? beamObject)
    {
        if (_beamMixerGroup != null || beamObject == null)
        {
            return;
        }

        var source = beamObject.GetComponent<AudioSource>()
            ?? beamObject.GetComponentInChildren<AudioSource>(true)
            ?? _attackCommandsFsm?.GetComponent<AudioSource>()
            ?? _attackCommandsFsm?.gameObject.GetComponentsInChildren<AudioSource>(true)
                .FirstOrDefault(s => s != null && s.outputAudioMixerGroup != null);

        if (source?.outputAudioMixerGroup != null)
        {
            _beamMixerGroup = source.outputAudioMixerGroup;
        }
    }

    private void ConfigureBeamAudioSource(AudioSource source, GameObject beamObject)
    {
        CacheBeamMixerGroupFromGameObject(beamObject);

        source.playOnAwake = false;
        source.spatialBlend = 0f;

        if (_beamMixerGroup != null)
        {
            source.outputAudioMixerGroup = _beamMixerGroup;
        }
    }

    private static void PlayBeamOneShot(AudioSource source, AudioClip? clip, float volume)
    {
        if (clip == null)
        {
            return;
        }

        source.PlayOneShot(clip, volume * GetGameSoundVolumeScale());
    }

    private static float GetGameSoundVolumeScale()
    {
        var settings = GameManager.instance?.gameSettings;
        if (settings == null)
        {
            return 1f;
        }

        return settings.soundVolume / 10f;
    }

    private void ApplyClimbPlatsTweaks()
    {
        if (_attackCommandsFsm == null)
        {
            return;
        }

        int changed = 0;
        changed += FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "EB 4", "FINISHED", "EB Glow End 2");
        changed += FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "EB 5", "FINISHED", "EB Glow End 2");
        changed += FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "EB 6", "FINISHED", "EB Glow End 2");
        changed += FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "EB Glow End 2", "FINISHED", "Comb Top");
        changed += TrySetFsmGameObjectActive(_attackCommandsFsm, "Eye Beam Glow", false);

        if (changed > 0)
        {
            ReinitializeFsm(_attackCommandsFsm);
            Log.Info($"[RadianceImmortalLightBehavior] Applied Climb Plats tweaks: {changed}");
        }

        _hasAppliedClimbPlatsTweaks = true;
    }

    private void ApplyTendrilsTweaks()
    {
        if (_attackCommandsFsm == null || _attackChoicesFsm == null)
        {
            return;
        }

        int changed = 0;
        bool touchedCommands = false;
        bool touchedChoices = false;
        int c;

        c = TryRemoveTransition(_attackCommandsFsm, "Aim Back", "FINISHED");
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetWaitTime(_attackCommandsFsm, "AB Start", 1, 0.02f);
        changed += c;
        touchedCommands |= c > 0;

        c = FsmStateBuilder.ForceSetTransition(_attackCommandsFsm, "Eb Extra Wait", "FINISHED", "EB End");
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetWaitTime(_attackCommandsFsm, "Eb Extra Wait", 0, 3.5f);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetWaitTime(_attackCommandsFsm, "Orb Pause", 0, 0.75f);
        changed += c;
        touchedCommands |= c > 0;

        c = TryRemoveActionAtIndex(_attackCommandsFsm, "Orb Pos", 7);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetWaitTime(_attackCommandsFsm, "Orb Summon", 2, 0.5f);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetRandomEventWeight(_attackChoicesFsm, "A2 Choice", 1, 2, 0.5f);
        changed += c;
        touchedChoices |= c > 0;

        if (touchedCommands)
        {
            ReinitializeFsm(_attackCommandsFsm);
        }

        if (touchedChoices)
        {
            ReinitializeFsm(_attackChoicesFsm);
        }

        if (changed > 0)
        {
            Log.Info($"[RadianceImmortalLightBehavior] Applied Tendrils tweaks: {changed}");
        }

        _hasAppliedTendrilsTweaks = true;
    }

    private bool TryCacheFsms()
    {
        if (_controlFsm == null)
        {
            return false;
        }

        var allFsms = _controlFsm.gameObject.GetComponents<PlayMakerFSM>();
        _controlFsm = allFsms.FirstOrDefault(f => f != null && f.FsmName == ControlFsmName) ?? _controlFsm;
        _attackChoicesFsm ??= allFsms.FirstOrDefault(f => f != null && f.FsmName == AttackChoicesFsmName);
        _attackCommandsFsm ??= allFsms.FirstOrDefault(f => f != null && f.FsmName == AttackCommandsFsmName);
        _phaseControlFsm ??= allFsms.FirstOrDefault(f => f != null && f.FsmName == PhaseControlFsmName);
        _healthManager ??= _controlFsm.gameObject.GetComponent<HealthManager>();
        return _controlFsm != null && _attackChoicesFsm != null && _attackCommandsFsm != null;
    }

    private bool IsTargetSceneContext()
    {
        if (_controlFsm != null && _controlFsm.gameObject.scene.name == TargetSceneName)
        {
            return true;
        }

        if (SceneManager.GetActiveScene().name == TargetSceneName)
        {
            return true;
        }

        return RadianceSceneManager.IsInCustomScene
            && string.Equals(
                RadianceSceneManager.CurrentCustomSceneName,
                TargetSceneName,
                StringComparison.Ordinal
            );
    }

    private int PatchRadianceStats(HashSet<PlayMakerFSM> changedFsms)
    {
        int changed = 0;
        if (_healthManager != null)
        {
            changed += TrySetHealthManagerHp(_healthManager, ImmortalInitHp);
        }

        if (_phaseControlFsm != null)
        {
            int phaseChanges = 0;
            phaseChanges += TrySetFsmIntVariable(_phaseControlFsm, "P2 Spike Waves", P2SpikeWaves);
            phaseChanges += TrySetFsmIntVariable(_phaseControlFsm, "P3 A1 Rage", P3A1Rage);
            phaseChanges += TrySetFsmIntVariable(_phaseControlFsm, "P4 Stun1", P4Stun1);
            phaseChanges += TrySetFsmIntVariable(_phaseControlFsm, "P5 Acend", P5Acend);
            changed += phaseChanges;
            if (phaseChanges > 0)
            {
                changedFsms.Add(_phaseControlFsm);
            }
        }

        if (_controlFsm != null)
        {
            int c = TrySetSetHpAction(_controlFsm, "Scream", 7, ScreamHp);
            changed += c;
            if (c > 0)
            {
                changedFsms.Add(_controlFsm);
            }
        }

        return changed;
    }

    private int PatchBeamSweeperWeights(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackChoicesFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TrySetRandomEventWeight(_attackChoicesFsm, "A1 Choice", 1, 6, 0.5f);
        changed += TrySetRandomEventWeight(_attackChoicesFsm, "A1 Choice", 1, 7, 0.5f);
        if (changed > 0)
        {
            changedFsms.Add(_attackChoicesFsm);
        }

        return changed;
    }

    private int PatchRageBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_controlFsm == null || _attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        bool touchedControl = false;
        bool touchedCommands = false;
        int c;

        c = FsmStateBuilder.ForceSetTransition(_controlFsm, "Rage1 Start", "FINISHED", "Rage Eyes");
        changed += c;
        touchedControl |= c > 0;

        // Extra safety for ports where the Rage loop still reaches Rage Comb.
        c = FsmStateBuilder.ForceSetTransition(_controlFsm, "Rage Comb", "FINISHED", "Rage Eyes");
        changed += c;
        touchedControl |= c > 0;
        c = FsmStateBuilder.ForceSetTransition(_controlFsm, "Rage1 Loop", "FINISHED", "Rage Eyes");
        changed += c;
        touchedControl |= c > 0;

        // If Rage Comb is entered anyway, prevent Radiant Nail Comb spam.
        c = TryRemoveActionAtIndex(_controlFsm, "Rage Comb", 2);
        changed += c;
        touchedControl |= c > 0;
        c = TryRemoveActionAtIndex(_controlFsm, "Rage Comb", 1);
        changed += c;
        touchedControl |= c > 0;

        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 4", 3, 0.7f);
        changed += c;
        touchedCommands |= c > 0;
        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 4", 4, 1.0f);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 5", 4, 0.7f);
        changed += c;
        touchedCommands |= c > 0;
        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 5", 5, 1.0f);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 6", 4, 0.7f);
        changed += c;
        touchedCommands |= c > 0;
        c = TrySetSendEventDelay(_attackCommandsFsm, "EB 6", 5, 1.0f);
        changed += c;
        touchedCommands |= c > 0;

        c = TryRemoveActionAtIndex(_controlFsm, "Stun1 Start", 12);
        changed += c;
        touchedControl |= c > 0;
        c = TryRemoveActionAtIndex(_controlFsm, "Stun1 Out", 8);
        changed += c;
        touchedControl |= c > 0;

        if (touchedControl)
        {
            changedFsms.Add(_controlFsm);
        }

        if (touchedCommands)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        return changed;
    }

    private int PatchOrbBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TrySetDistancePoint2FromVariable(_attackCommandsFsm, "Orb Pos", 5, "Hero Pos");
        changed += TrySetWaitTime(_attackCommandsFsm, "Orb Pause", 0, 0.10f);
        changed += TrySetWaitTime(_attackCommandsFsm, "Orb Antic", 0, 0.05f);
        changed += TrySetRandomIntMin(_attackCommandsFsm, "Orb Antic", 2, 6);
        changed += TrySetRandomIntMax(_attackCommandsFsm, "Orb Antic", 2, 8);
        changed += TryRemoveActionAtIndex(_attackCommandsFsm, "Spawn Fireball", 3);
        changed += TrySetWaitTime(_attackCommandsFsm, "Orb Summon", 2, 0.03f);

        if (changed > 0)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        return changed;
    }

    private int PatchEyeBeamBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 1", 8, 0.5f);
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 1", 9, 0.8f);
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 2", 8, 0.5f);
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 2", 9, 0.8f);
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 3", 8, 0.5f);
        changed += TrySetSendEventDelay(_attackCommandsFsm, "EB 3", 9, 0.8f);
        if (GetAction(_attackCommandsFsm, "EB 2", 6) is SetRotation)
            changed += TryRemoveActionAtIndex(_attackCommandsFsm, "EB 2", 6);
        if (GetAction(_attackCommandsFsm, "EB 3", 6) is SetRotation)
            changed += TryRemoveActionAtIndex(_attackCommandsFsm, "EB 3", 6);

        if (changed > 0)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        return changed;
    }

    private int PatchNailWallBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackChoicesFsm == null || _attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        bool touchedChoices = false;
        bool touchedCommands = false;
        int c;

        c = TrySetSetFsmIntActionValue(_attackCommandsFsm, "Comb L 2", 1, 1);
        changed += c;
        touchedCommands |= c > 0;
        c = TrySetSetFsmIntActionValue(_attackCommandsFsm, "Comb R 2", 1, 2);
        changed += c;
        touchedCommands |= c > 0;

        c = TrySetSendEventName(_attackChoicesFsm, "Nail Top Sweep", 0, "COMB L2");
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventName(_attackChoicesFsm, "Nail Top Sweep", 1, "COMB R2");
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventName(_attackChoicesFsm, "Nail Top Sweep", 2, "COMB L2");
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventName(_attackChoicesFsm, "Nail Top Sweep", 3, "COMB R2");
        changed += c;
        touchedChoices |= c > 0;

        c = TrySetSendEventName(_attackChoicesFsm, "Nail L Sweep", 1, "COMB R2");
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventDelay(_attackChoicesFsm, "Nail L Sweep", 1, 1.2f);
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventName(_attackChoicesFsm, "Nail L Sweep", 2, "COMB TOP");
        changed += c;
        touchedChoices |= c > 0;

        c = TrySetSendEventName(_attackChoicesFsm, "Nail R Sweep", 1, "COMB L2");
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventDelay(_attackChoicesFsm, "Nail R Sweep", 1, 1.2f);
        changed += c;
        touchedChoices |= c > 0;
        c = TrySetSendEventName(_attackChoicesFsm, "Nail R Sweep", 2, "COMB TOP");
        changed += c;
        touchedChoices |= c > 0;

        if (touchedCommands)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        if (touchedChoices)
        {
            changedFsms.Add(_attackChoicesFsm);
        }

        return changed;
    }

    private int PatchNailSweepCadence(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackChoicesFsm == null)
        {
            return 0;
        }

        int changed = 0;
        // Keep 4 casts for the "L R L R" two-wave feel (do NOT delete actions 2/3).
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail Top Sweep", 0, 0f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail Top Sweep", 1, 0.5f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail Top Sweep", 2, 1.0f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail Top Sweep", 3, 1.5f);
        changed += TrySetWaitTime(_attackChoicesFsm, "Nail Top Sweep", 4, 3.0f);

        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail L Sweep", 0, 0f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail L Sweep", 1, 0.5f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail L Sweep", 2, 3.0f);
        changed += TrySetWaitTime(_attackChoicesFsm, "Nail L Sweep", 3, 3.0f);
        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Nail L Sweep", 2);

        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail R Sweep", 0, 0f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail R Sweep", 1, 0.5f);
        changed += TrySetSendEventDelay(_attackChoicesFsm, "Nail R Sweep", 2, 3.0f);
        changed += TrySetWaitTime(_attackChoicesFsm, "Nail R Sweep", 3, 3.0f);
        changed += TryRemoveActionAtIndex(_attackChoicesFsm, "Nail R Sweep", 2);

        if (changed > 0)
        {
            changedFsms.Add(_attackChoicesFsm);
        }

        return changed;
    }

    private int PatchNailFanBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TrySetWaitTime(_attackCommandsFsm, "Nail Fan", 2, 0.2f);
        changed += TrySetSetIntValueAction(_attackCommandsFsm, "Nail Fan", 4, 24);
        changed += TrySetSetBoolValueAction(_attackCommandsFsm, "Nail Fan", 5, true);
        changed += TrySetFloatAddAmount(_attackCommandsFsm, "CW Spawn", 2, 15f);
        changed += TrySetFloatAddAmount(_attackCommandsFsm, "CCW Spawn", 2, 15f);
        changed += TrySetWaitTime(_attackCommandsFsm, "CW Restart", 1, 0f);
        changed += TrySetWaitTime(_attackCommandsFsm, "CCW Restart", 1, 0f);

        if (changed > 0)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        return changed;
    }

    private int PatchAscendAndFinalBase(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_controlFsm == null || _attackCommandsFsm == null)
        {
            return 0;
        }

        int changed = 0;
        bool touchedControl = false;
        bool touchedCommands = false;
        int c;

        c = TrySetWaitTime(_controlFsm, "Plat Setup", 5, 0.5f);
        changed += c;
        touchedControl |= c > 0;

        c = TrySetSendEventName(_controlFsm, "Ascend Cast", 1, "COMB TOP2");
        changed += c;
        touchedControl |= c > 0;

        c = TryRemoveTransition(_attackCommandsFsm, "Set Final Orbs", "FINISHED");
        changed += c;
        touchedCommands |= c > 0;

        if (touchedControl)
        {
            changedFsms.Add(_controlFsm);
        }

        if (touchedCommands)
        {
            changedFsms.Add(_attackCommandsFsm);
        }

        return changed;
    }

    private int PatchPhaseEntryHooks(HashSet<PlayMakerFSM> changedFsms)
    {
        if (_controlFsm == null)
        {
            return 0;
        }

        int changed = 0;
        changed += TryInsertCustomAction(
            _controlFsm,
            "Climb Plats1",
            0,
            () =>
            {
                ApplyClimbPlatsTweaks();
            }
        );

        changed += TryInsertCustomAction(
            _controlFsm,
            "Tendrils1",
            0,
            () =>
            {
                ApplyTendrilsTweaks();
                ApplyPlatsPhaseCombatTweaks();
            }
        );

        if (changed > 0)
        {
            changedFsms.Add(_controlFsm);
        }

        return changed;
    }

    private static int TrySetHealthManagerHp(HealthManager manager, int value)
    {
        if (manager.hp == value)
        {
            return 0;
        }

        manager.hp = value;
        return 1;
    }

    private static int TrySetFsmIntVariable(PlayMakerFSM fsm, string variableName, int value)
    {
        var variable = FindFsmInt(fsm.FsmVariables, variableName);
        if (variable == null || variable.Value == value)
        {
            return 0;
        }

        variable.Value = value;
        return 1;
    }

    private static int TrySetFsmGameObjectActive(PlayMakerFSM fsm, string variableName, bool active)
    {
        var variable = FindFsmGameObject(fsm.FsmVariables, variableName);
        if (variable?.Value == null || variable.Value.activeSelf == active)
        {
            return 0;
        }

        variable.Value.SetActive(active);
        return 1;
    }

    private static int TrySetDistancePoint2FromVariable(
        PlayMakerFSM fsm,
        string stateName,
        int actionIndex,
        string variableName
    )
    {
        var action = GetTypedAction<DistanceBetweenPoints>(fsm, stateName, actionIndex);
        var sourceVariable = FindFsmVector3(fsm.FsmVariables, variableName);
        if (action == null || sourceVariable == null || ReferenceEquals(action.point2, sourceVariable))
        {
            return 0;
        }

        action.point2 = sourceVariable;
        return 1;
    }

    private static int TrySetRandomEventWeight(
        PlayMakerFSM fsm,
        string stateName,
        int actionIndex,
        int weightIndex,
        float value
    )
    {
        var action = GetTypedAction<SendRandomEventV3>(fsm, stateName, actionIndex);
        if (action?.weights == null || weightIndex < 0 || weightIndex >= action.weights.Length)
        {
            return 0;
        }

        return TrySetFsmFloatArrayElement(action.weights, weightIndex, value);
    }

    private static int TrySetWaitTime(PlayMakerFSM fsm, string stateName, int actionIndex, float value)
    {
        var action = GetTypedAction<Wait>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmFloat(ref action.time, value);
    }

    private static int TrySetRandomIntMin(PlayMakerFSM fsm, string stateName, int actionIndex, int value)
    {
        var action = GetTypedAction<RandomInt>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmInt(ref action.min, value);
    }

    private static int TrySetRandomIntMax(PlayMakerFSM fsm, string stateName, int actionIndex, int value)
    {
        var action = GetTypedAction<RandomInt>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmInt(ref action.max, value);
    }

    private static int TrySetSendEventDelay(PlayMakerFSM fsm, string stateName, int actionIndex, float value)
    {
        var action = GetAction(fsm, stateName, actionIndex);
        return action switch
        {
            SendEventByName a => TrySetFsmFloat(ref a.delay, value),
            SendEventByNameV2 a => TrySetFsmFloat(ref a.delay, value),
            SendEventByNameV3 a => TrySetFsmFloat(ref a.delay, value),
            _ => 0
        };
    }

    private static int TrySetSendEventName(PlayMakerFSM fsm, string stateName, int actionIndex, string value)
    {
        var action = GetAction(fsm, stateName, actionIndex);
        return action switch
        {
            SendEventByName a => TrySetFsmString(ref a.sendEvent, value),
            SendEventByNameV2 a => TrySetFsmString(ref a.sendEvent, value),
            SendEventByNameV3 a => TrySetFsmString(ref a.sendEvent, value),
            _ => 0
        };
    }

    private static int TrySetSetHpAction(PlayMakerFSM fsm, string stateName, int actionIndex, int hpValue)
    {
        var action = GetTypedAction<SetHP>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmInt(ref action.hp, hpValue);
    }

    private static int TrySetSetFsmIntActionValue(
        PlayMakerFSM fsm,
        string stateName,
        int actionIndex,
        int setValue
    )
    {
        var action = GetTypedAction<SetFsmInt>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmInt(ref action.setValue, setValue);
    }

    private static int TrySetSetIntValueAction(PlayMakerFSM fsm, string stateName, int actionIndex, int setValue)
    {
        var action = GetTypedAction<SetIntValue>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmInt(ref action.intValue, setValue);
    }

    private static int TrySetSetBoolValueAction(
        PlayMakerFSM fsm,
        string stateName,
        int actionIndex,
        bool setValue
    )
    {
        var action = GetTypedAction<SetBoolValue>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmBool(ref action.boolValue, setValue);
    }

    private static int TrySetFloatAddAmount(PlayMakerFSM fsm, string stateName, int actionIndex, float addValue)
    {
        var action = GetTypedAction<FloatAdd>(fsm, stateName, actionIndex);
        if (action == null)
        {
            return 0;
        }

        return TrySetFsmFloat(ref action.add, addValue);
    }

    private static int TrySetFsmFloat(ref FsmFloat field, float value)
    {
        if (field == null)
        {
            field = new FsmFloat { Value = value };
            return 1;
        }

        if (Mathf.Approximately(field.Value, value))
        {
            return 0;
        }

        field.Value = value;
        return 1;
    }

    private static int TrySetFsmInt(ref FsmInt field, int value)
    {
        if (field == null)
        {
            field = new FsmInt { Value = value };
            return 1;
        }

        if (field.Value == value)
        {
            return 0;
        }

        field.Value = value;
        return 1;
    }

    private static int TrySetFsmBool(ref FsmBool field, bool value)
    {
        if (field == null)
        {
            field = new FsmBool { Value = value };
            return 1;
        }

        if (field.Value == value)
        {
            return 0;
        }

        field.Value = value;
        return 1;
    }

    private static int TrySetFsmString(ref FsmString field, string value)
    {
        if (field == null)
        {
            field = new FsmString { Value = value };
            return 1;
        }

        if (string.Equals(field.Value, value, StringComparison.Ordinal))
        {
            return 0;
        }

        field.Value = value;
        return 1;
    }

    private static int TrySetFsmVector3(ref FsmVector3 field, Vector3 value)
    {
        if (field == null)
        {
            field = new FsmVector3 { Value = value };
            return 1;
        }

        if (field.Value == value)
        {
            return 0;
        }

        field.Value = value;
        return 1;
    }

    private static int TrySetFsmFloatArrayElement(FsmFloat[] values, int index, float value)
    {
        if (values == null || index < 0 || index >= values.Length)
        {
            return 0;
        }

        if (values[index] == null)
        {
            values[index] = new FsmFloat { Value = value };
            return 1;
        }

        if (Mathf.Approximately(values[index].Value, value))
        {
            return 0;
        }

        values[index].Value = value;
        return 1;
    }

    private static int TryRemoveTransition(PlayMakerFSM fsm, string stateName, string eventName)
    {
        var state = FindState(fsm, stateName);
        if (state?.Transitions == null || state.Transitions.Length == 0)
        {
            return 0;
        }

        var original = state.Transitions;
        var kept = original.Where(t => t?.FsmEvent?.Name != eventName).ToArray();
        if (kept.Length == original.Length)
        {
            return 0;
        }

        state.Transitions = kept;
        return 1;
    }

    private static int TryRemoveActionAtIndex(PlayMakerFSM fsm, string stateName, int actionIndex)
    {
        var state = FindState(fsm, stateName);
        if (state?.Actions == null || actionIndex < 0 || actionIndex >= state.Actions.Length)
        {
            return 0;
        }

        var actions = state.Actions.ToList();
        actions.RemoveAt(actionIndex);
        state.Actions = actions.ToArray();
        return 1;
    }

    private static int TryInsertAction(PlayMakerFSM fsm, string stateName, int actionIndex, FsmStateAction action)
    {
        var state = FindState(fsm, stateName);
        if (state == null || action == null)
        {
            return 0;
        }

        var actions = state.Actions?.ToList() ?? new List<FsmStateAction>();
        int index = Mathf.Clamp(actionIndex, 0, actions.Count);
        actions.Insert(index, action);
        state.Actions = actions.ToArray();
        action.Init(state);
        return 1;
    }

    private static int TryInsertCustomAction(PlayMakerFSM fsm, string stateName, int actionIndex, Action method)
    {
        var state = FindState(fsm, stateName);
        if (state == null)
        {
            return 0;
        }

        if (state.Actions != null && actionIndex >= 0 && actionIndex < state.Actions.Length)
        {
            if (state.Actions[actionIndex] is CustomFsmAction)
            {
                return 0;
            }
        }

        return TryInsertAction(fsm, stateName, actionIndex, new CustomFsmAction { method = method });
    }

    private static TAction? GetTypedAction<TAction>(PlayMakerFSM? fsm, string stateName, int actionIndex)
        where TAction : FsmStateAction
    {
        if (fsm == null)
        {
            return null;
        }

        return GetAction(fsm, stateName, actionIndex) as TAction;
    }

    private static FsmInt? FindFsmInt(HutongGames.PlayMaker.FsmVariables? variables, string variableName)
    {
        return variables?.IntVariables?.FirstOrDefault(v =>
            v != null && string.Equals(v.Name, variableName, StringComparison.Ordinal)
        );
    }

    private static FsmGameObject? FindFsmGameObject(HutongGames.PlayMaker.FsmVariables? variables, string variableName)
    {
        return variables?.GameObjectVariables?.FirstOrDefault(v =>
            v != null && string.Equals(v.Name, variableName, StringComparison.Ordinal)
        );
    }

    private static FsmVector3? FindFsmVector3(HutongGames.PlayMaker.FsmVariables? variables, string variableName)
    {
        return variables?.Vector3Variables?.FirstOrDefault(v =>
            v != null && string.Equals(v.Name, variableName, StringComparison.Ordinal)
        );
    }

    private static FsmStateAction? GetAction(PlayMakerFSM fsm, string stateName, int actionIndex)
    {
        var state = FindState(fsm, stateName);
        if (state?.Actions == null || actionIndex < 0 || actionIndex >= state.Actions.Length)
        {
            return null;
        }

        return state.Actions[actionIndex];
    }

    private static FsmState? FindState(PlayMakerFSM fsm, string stateName)
    {
        return fsm.FsmStates?.FirstOrDefault(s => s != null && s.Name == stateName);
    }

    private static void ReinitializeFsm(PlayMakerFSM fsm)
    {
        try
        {
            fsm.Fsm?.InitData();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RadianceImmortalLightBehavior] InitData failed for {fsm.FsmName}: {ex.Message}");
        }

        try
        {
            fsm.FsmVariables?.Init();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RadianceImmortalLightBehavior] Init vars failed for {fsm.FsmName}: {ex.Message}");
        }
    }
}
