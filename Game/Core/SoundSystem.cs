using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Core;

/// <summary>
/// 音频系统：管理场景音效声道池、重型牵引车动态引擎声、车载炮火发射音效以及 UI 机械音效。
/// </summary>
public partial class SoundSystem : Node2D
{
    private const float StarterCatchSeconds = 0.40f;
    private const int WorldVoiceCount = 16;
    private const int RapidFireVoiceCount = 8;
    private const int SynthSampleRate = 22050;
    private const int HighQualitySampleRate = 44100;

    private readonly AudioStreamPlayer2D[] _worldVoices = new AudioStreamPlayer2D[WorldVoiceCount];
    private readonly double[] _voiceStartTimes = new double[WorldVoiceCount];
    private readonly AudioStreamPlayer2D[] _rapidFireVoices = new AudioStreamPlayer2D[RapidFireVoiceCount];
    private readonly double[] _rapidFireVoiceStartTimes = new double[RapidFireVoiceCount];
    private AudioStreamPlayer _uiVoice = null!;

    private AudioStreamPlayer _engineCorePlayer = null!;
    private AudioStreamPlayer2D _engineRoarPlayer = null!;
    private AudioStreamPlayer2D _engineOneShotPlayer = null!;

    private readonly List<AudioStream> _ramLightClips = new();
    private readonly List<AudioStream> _ramHeavyClips = new();
    private readonly List<AudioStream> _splatClips = new();
    private readonly List<AudioStream> _shockwaveClips = new();
    private readonly List<AudioStream> _machineGunClips = new();
    private readonly List<AudioStream> _gatlingClips = new();

    private AudioStreamWav? _mechSwitchClip;
    private AudioStreamWav? _dockLatchClip;
    private AudioStreamWav? _railSlideClip;
    private AudioStreamWav? _conveyorRerollClip;
    private AudioStreamWav? _dismantleClip;
    private AudioStreamWav? _fusionWeldClip;
    private AudioStreamWav? _errorBuzzClip;
    private AudioStreamWav? _launchIgnitionClip;
    private AudioStreamWav? _waveClearClip;
    private AudioStreamWav? _bossSirenClip;
    private AudioStream? _manualCannonClip;
    private AudioStreamWav? _artilleryExplosionClip;
    private AudioStreamWav? _artilleryHitCrunchClip;
    private AudioStreamWav? _chargerWindupClip;
    private AudioStreamWav? _chargerDashClip;
    private AudioStreamWav? _chargerWallSlamClip;

    private AudioStreamWav? _engineLoopClip;
    private AudioStreamWav? _engineNitroLoopClip;
    private AudioStreamWav? _nitroBoostClip;
    private AudioStreamWav? _flakCannonClip;
    private AudioStreamWav? _heavyFlakClip;
    private AudioStreamWav? _mortarLaunchClip;
    private AudioStreamWav? _laserMissileClip;
    private AudioStreamWav? _arcZapClip;
    private AudioStreamWav? _energyBeamClip;
    private AudioStreamWav? _projectileSplashClip;

    private double _elapsedSeconds;
    private double _lastRamTime = -10.0;
    private double _lastSplatTime = -10.0;
    private double _lastShockwaveTime = -10.0;
    private double _lastManualCannonTime = -10.0;
    private double _lastArtilleryBoomTime = -10.0;
    private double _lastChargerWindupTime = -10.0;
    private double _lastChargerDashTime = -10.0;
    private double _lastChargerWallSlamTime = -10.0;
    private double _lastTractorFlakTime = -10.0;
    private double _lastFollowerFlakTime = -10.0;
    private double _lastMortarLaunchTime = -10.0;
    private double _lastMachineGunTime = -10.0;
    private double _lastGatlingTime = -10.0;
    private double _lastLaserMissileTime = -10.0;
    private double _lastArcZapTime = -10.0;
    private double _lastEnergyBeamTime = -10.0;
    private double _lastProjectileSplashTime = -10.0;
    private double _lastNitroBoostTime = -10.0;

    private float _engineActivity;
    private float _engineRpm = 0.85f;
    private float _engineLoadBlend;
    private float _engineStartupBlendDelay;
    private float _rapidFireDensity;
    private int _lastMachineGunClipIndex = -1;
    private int _lastGatlingClipIndex = -1;
    private bool _wasNitroActive;
    private bool _muted;

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            if (_muted)
            {
                _rapidFireDensity = 0f;
                StopTractorEngineImmediate();
                StopRapidFireVoicesImmediate();
            }
        }
    }

    /// <summary>
    /// 创建声道节点、加载磁盘 WAV 素材并预合成全部引擎、武器及 UI 音效。
    /// </summary>
    public void Initialize()
    {
        EnsureMasterSafetyLimiter();

        for (int i = 0; i < WorldVoiceCount; i++)
        {
            var player = new AudioStreamPlayer2D
            {
                Name = $"Voice_{i}",
                MaxDistance = 1800f,
                Attenuation = 0.45f,
                MaxPolyphony = 1
            };
            AddChild(player);
            _worldVoices[i] = player;
            _voiceStartTimes[i] = -100.0;
        }

        // 为机枪/转管机炮等高频连射武器建立独立声道池，避免高射速尾音抢占主炮与爆炸声道。
        for (int i = 0; i < RapidFireVoiceCount; i++)
        {
            var player = new AudioStreamPlayer2D
            {
                Name = $"RapidFireVoice_{i}",
                MaxDistance = 1900f,
                Attenuation = 0.40f,
                PanningStrength = 0.55f,
                MaxPolyphony = 1
            };
            AddChild(player);
            _rapidFireVoices[i] = player;
            _rapidFireVoiceStartTimes[i] = -100.0;
        }

        _uiVoice = new AudioStreamPlayer
        {
            Name = "UiVoice",
            MaxPolyphony = 4
        };
        AddChild(_uiVoice);

        _engineCorePlayer = new AudioStreamPlayer
        {
            Name = "TractorEngineCore",
            MaxPolyphony = 1
        };
        AddChild(_engineCorePlayer);

        _engineRoarPlayer = new AudioStreamPlayer2D
        {
            Name = "TractorEngineRoar",
            MaxDistance = 2400f,
            Attenuation = 0.25f,
            PanningStrength = 0.30f,
            MaxPolyphony = 1
        };
        AddChild(_engineRoarPlayer);

        _engineOneShotPlayer = new AudioStreamPlayer2D
        {
            Name = "TractorEngineOneShot",
            MaxDistance = 2200f,
            Attenuation = 0.30f,
            PanningStrength = 0.35f,
            MaxPolyphony = 2
        };
        AddChild(_engineOneShotPlayer);

        LoadAudioPool(_ramLightClips, "ram_launch_01", "ram_launch_02", "ram_launch_03", "ram_launch_04");
        LoadAudioPool(_ramHeavyClips, "ram_launch_heavy_01", "ram_launch_heavy_02", "ram_launch_heavy_03");
        LoadAudioPool(_splatClips, "ram_kill_splat_01", "ram_kill_splat_02");
        LoadAudioPool(_shockwaveClips, "shockwave_launch_01", "shockwave_launch_02");
        LoadAudioPool(_machineGunClips, "machine_gun_fire_01", "machine_gun_fire_02", "machine_gun_fire_03", "machine_gun_fire_04");
        LoadAudioPool(_gatlingClips, "gatling_fire_01", "gatling_fire_02", "gatling_fire_03");
        _manualCannonClip = LoadWavSafe("res://Assets/Audio/Sfx/cannon_fire_01.wav");

        BuildAllUiClips();

        _engineCorePlayer.Stream = _engineLoopClip;
        _engineRoarPlayer.Stream = _engineNitroLoopClip;
    }

    public override void _Process(double delta)
    {
        _elapsedSeconds += delta;

        if (_rapidFireDensity > 0.001f)
        {
            _rapidFireDensity *= MathF.Exp(-(float)delta * 5.2f);
            if (_rapidFireDensity < 0.001f)
            {
                _rapidFireDensity = 0f;
            }
        }
    }

    /// <summary>
    /// 播放车辆撞击敌人时的碰撞声及可选致死溅射声（内置节流防爆音）。
    /// </summary>
    public void PlayRamHit(Vector2 position, bool isHeavyImpact, bool isFatal)
    {
        if (Muted || _elapsedSeconds - _lastRamTime < 0.055)
        {
            return;
        }

        _lastRamTime = _elapsedSeconds;
        List<AudioStream> pool = isHeavyImpact && _ramHeavyClips.Count > 0 ? _ramHeavyClips : _ramLightClips;

        if (pool.Count > 0)
        {
            AudioStream impactClip = PickRandomClip(pool);
            float volumeDb = isHeavyImpact ? -4f : -7f;
            float pitch = (float)GD.RandRange(0.92, 1.12);
            PlayWorldClip(impactClip, position, volumeDb, pitch);
        }

        if (isFatal && _splatClips.Count > 0 && _elapsedSeconds - _lastSplatTime >= 0.08)
        {
            _lastSplatTime = _elapsedSeconds;
            AudioStream splatClip = PickRandomClip(_splatClips);
            float pitch = (float)GD.RandRange(0.95, 1.15);
            PlayWorldClip(splatClip, position, -8f, pitch);
        }
    }

    /// <summary>
    /// 播放爆炸、EMP 或车厢摧毁时发出的冲击波音效。
    /// </summary>
    public void PlayShockwave(Vector2 position)
    {
        if (Muted || _shockwaveClips.Count == 0 || _elapsedSeconds - _lastShockwaveTime < 0.12)
        {
            return;
        }

        _lastShockwaveTime = _elapsedSeconds;
        AudioStream clip = PickRandomClip(_shockwaveClips);
        float pitch = (float)GD.RandRange(0.94, 1.08);
        PlayWorldClip(clip, position, -4f, pitch);
    }

    /// <summary>
    /// 播放主车头手动炮击发射音效。
    /// </summary>
    public void PlayManualCannon(Vector2 position)
    {
        if (Muted || _manualCannonClip == null || _elapsedSeconds - _lastManualCannonTime < 0.06)
        {
            return;
        }

        _lastManualCannonTime = _elapsedSeconds;
        float pitch = (float)GD.RandRange(0.94, 1.06);
        PlayWorldClip(_manualCannonClip, position, -1.8f, pitch);
    }

    /// <summary>
    /// 播放各炮塔与车厢发射炮弹、机炮、导弹及能量光束时的开火音效（按武器分类独立节流防过载）。
    /// </summary>
    public void PlayWeaponFire(Vector2 position, WeaponPattern weapon, bool isMainTractor)
    {
        if (Muted)
        {
            return;
        }

        switch (weapon)
        {
            case WeaponPattern.MainFlak:
                if (_flakCannonClip == null || _elapsedSeconds - _lastTractorFlakTime < 0.065)
                {
                    return;
                }
                _lastTractorFlakTime = _elapsedSeconds;
                PlayWorldClip(_flakCannonClip, position, isMainTractor ? -5.5f : -7.5f, (float)GD.RandRange(0.94, 1.06));
                break;

            case WeaponPattern.SawFlak:
                if (_flakCannonClip == null || _elapsedSeconds - _lastFollowerFlakTime < 0.085)
                {
                    return;
                }
                _lastFollowerFlakTime = _elapsedSeconds;
                PlayWorldClip(_flakCannonClip, position, -7.8f, (float)GD.RandRange(0.90, 1.04));
                break;

            case WeaponPattern.SawShock:
                if (_heavyFlakClip == null || _elapsedSeconds - _lastFollowerFlakTime < 0.085)
                {
                    return;
                }
                _lastFollowerFlakTime = _elapsedSeconds;
                PlayWorldClip(_heavyFlakClip, position, -5.8f, (float)GD.RandRange(0.92, 1.05));
                break;

            case WeaponPattern.SawMortar:
                if (_mortarLaunchClip == null || _elapsedSeconds - _lastMortarLaunchTime < 0.095)
                {
                    return;
                }
                _lastMortarLaunchTime = _elapsedSeconds;
                PlayWorldClip(_mortarLaunchClip, position, -4.5f, (float)GD.RandRange(0.92, 1.06));
                break;

            case WeaponPattern.TwinMachineGun:
                if (_machineGunClips.Count == 0 || _elapsedSeconds - _lastMachineGunTime < 0.062)
                {
                    return;
                }
                _lastMachineGunTime = _elapsedSeconds;
                PlayRapidFireShot(
                    _machineGunClips,
                    ref _lastMachineGunClipIndex,
                    position,
                    baseVolumeDb: isMainTractor ? -6.2f : -6.8f,
                    volumeJitterDb: 0.55f,
                    minPitch: 0.965,
                    maxPitch: 1.035,
                    densityStep: 0.28f);
                break;

            case WeaponPattern.GatlingFan:
                List<AudioStream> gatlingPool = _gatlingClips.Count > 0 ? _gatlingClips : _machineGunClips;
                if (gatlingPool.Count == 0 || _elapsedSeconds - _lastGatlingTime < 0.052)
                {
                    return;
                }
                _lastGatlingTime = _elapsedSeconds;
                PlayRapidFireShot(
                    gatlingPool,
                    ref _lastGatlingClipIndex,
                    position,
                    baseVolumeDb: isMainTractor ? -6.6f : -7.8f,
                    volumeJitterDb: 0.50f,
                    minPitch: isMainTractor ? 0.99 : 1.01,
                    maxPitch: isMainTractor ? 1.055 : 1.075,
                    densityStep: 0.26f);
                break;

            case WeaponPattern.LaserMissile:
                if (_laserMissileClip == null || _elapsedSeconds - _lastLaserMissileTime < 0.105)
                {
                    return;
                }
                _lastLaserMissileTime = _elapsedSeconds;
                PlayWorldClip(_laserMissileClip, position, -6.2f, (float)GD.RandRange(0.94, 1.06));
                break;

            case WeaponPattern.ArcZap:
                if (_arcZapClip == null || _elapsedSeconds - _lastArcZapTime < 0.105)
                {
                    return;
                }
                _lastArcZapTime = _elapsedSeconds;
                PlayWorldClip(_arcZapClip, position, -10.2f, (float)GD.RandRange(0.92, 1.12));
                break;

            case WeaponPattern.MedicBeam:
                if (_energyBeamClip == null || _elapsedSeconds - _lastEnergyBeamTime < 0.12)
                {
                    return;
                }
                _lastEnergyBeamTime = _elapsedSeconds;
                PlayWorldClip(_energyBeamClip, position, -11.8f, (float)GD.RandRange(0.96, 1.08));
                break;

            case WeaponPattern.BurnBeam:
                if (_energyBeamClip == null || _elapsedSeconds - _lastEnergyBeamTime < 0.11)
                {
                    return;
                }
                _lastEnergyBeamTime = _elapsedSeconds;
                PlayWorldClip(_energyBeamClip, position, -10.8f, (float)GD.RandRange(0.86, 0.96));
                break;

            case WeaponPattern.PrismChain:
                if (_energyBeamClip == null || _elapsedSeconds - _lastEnergyBeamTime < 0.11)
                {
                    return;
                }
                _lastEnergyBeamTime = _elapsedSeconds;
                PlayWorldClip(_energyBeamClip, position, -10.2f, (float)GD.RandRange(1.08, 1.20));
                break;
        }
    }

    /// <summary>
    /// 播放爆破霰弹与追踪导弹命中溅射时的紧凑爆炸声。
    /// </summary>
    public void PlayProjectileSplash(Vector2 position, float splashRadius)
    {
        if (Muted || _projectileSplashClip == null || _elapsedSeconds - _lastProjectileSplashTime < 0.075)
        {
            return;
        }

        _lastProjectileSplashTime = _elapsedSeconds;
        float volumeDb = splashRadius >= 40f ? -6.8f : -8.5f;
        float pitch = splashRadius >= 40f
            ? (float)GD.RandRange(0.88, 1.02)
            : (float)GD.RandRange(0.98, 1.14);
        PlayWorldClip(_projectileSplashClip, position, volumeDb, pitch);
    }

    /// <summary>
    /// 每帧根据牵引车行驶状态、车速、氮气与漂移负载动态调制引擎循环声与增压咆哮层。
    /// </summary>
    public void UpdateTractorEngine(
        bool isRunning,
        bool isPaused,
        Vector2 position,
        float speedRatio,
        bool isNitro,
        bool isDrifting,
        float turnIntensity,
        float deltaTime)
    {
        if (_engineCorePlayer == null || _engineRoarPlayer == null)
        {
            return;
        }

        if (_muted)
        {
            StopTractorEngineImmediate();
            return;
        }

        _engineRoarPlayer.GlobalPosition = position;
        _engineOneShotPlayer.GlobalPosition = position;

        if (isRunning)
        {
            if (_engineStartupBlendDelay > 0f)
            {
                _engineStartupBlendDelay = Mathf.Max(0f, _engineStartupBlendDelay - deltaTime);
            }

            bool readyForContinuous = _engineStartupBlendDelay <= 0f;
            float targetActivity = readyForContinuous ? 1f : 0f;
            float activityRate = readyForContinuous ? 4.8f : 12f;
            _engineActivity = Mathf.Lerp(_engineActivity, targetActivity, 1f - Mathf.Exp(-activityRate * deltaTime));

            if (isNitro && !_wasNitroActive && readyForContinuous && _nitroBoostClip != null
                && _elapsedSeconds - _lastNitroBoostTime >= 0.45)
            {
                _lastNitroBoostTime = _elapsedSeconds;
                _engineOneShotPlayer.Stream = _nitroBoostClip;
                _engineOneShotPlayer.VolumeDb = -6.8f;
                _engineOneShotPlayer.PitchScale = (float)GD.RandRange(0.95, 1.06);
                _engineOneShotPlayer.Play();
            }
            _wasNitroActive = isNitro;

            float clampedSpeed = Mathf.Clamp(speedRatio, 0f, 1.75f);
            float baseRpm = 0.74f
                + Mathf.Clamp(clampedSpeed, 0f, 1f) * 0.28f
                + Mathf.Max(0f, clampedSpeed - 1f) * 0.48f;
            float targetRpm = Mathf.Clamp(
                baseRpm + turnIntensity * 0.06f + (isDrifting ? 0.05f : 0f) + (isNitro ? 0.10f : 0f),
                0.72f,
                1.44f);
            float rpmRate = targetRpm > _engineRpm ? 6.5f : 3.2f;
            _engineRpm = Mathf.Lerp(_engineRpm, targetRpm, 1f - Mathf.Exp(-rpmRate * deltaTime));

            float targetLoad = isNitro ? 1.0f : (isDrifting ? 0.30f : turnIntensity * 0.10f);
            float loadRate = targetLoad > _engineLoadBlend ? 8.0f : 3.8f;
            _engineLoadBlend = Mathf.Lerp(_engineLoadBlend, targetLoad, 1f - Mathf.Exp(-loadRate * deltaTime));
        }
        else
        {
            _wasNitroActive = false;
            _engineStartupBlendDelay = 0f;

            float fadeRate = isPaused ? 26f : 5.5f;
            _engineActivity = Mathf.Lerp(_engineActivity, 0f, 1f - Mathf.Exp(-fadeRate * deltaTime));
            _engineLoadBlend = Mathf.Lerp(_engineLoadBlend, 0f, 1f - Mathf.Exp(-8.5f * deltaTime));

            if (!isPaused)
            {
                _engineRpm = Mathf.Lerp(_engineRpm, 0.56f, 1f - Mathf.Exp(-4.2f * deltaTime));
            }
        }

        if (_engineActivity <= 0.015f)
        {
            if (_engineCorePlayer.Playing)
            {
                _engineCorePlayer.Stop();
            }
            if (_engineRoarPlayer.Playing)
            {
                _engineRoarPlayer.Stop();
            }
            return;
        }

        if (!_engineCorePlayer.Playing && _engineLoopClip != null)
        {
            _engineCorePlayer.Stream = _engineLoopClip;
            _engineCorePlayer.Play();
        }

        float speedLoudness = Mathf.Clamp((_engineRpm - 0.70f) / 0.68f, 0f, 1f);
        float coreBaseDb = Mathf.Lerp(-11.5f, -7.5f, speedLoudness);
        _engineCorePlayer.VolumeDb = coreBaseDb + Mathf.LinearToDb(Mathf.Max(0.0001f, _engineActivity));
        _engineCorePlayer.PitchScale = Mathf.Clamp(_engineRpm, 0.52f, 1.50f);

        float roarGain = _engineActivity * _engineLoadBlend;
        if (roarGain <= 0.015f)
        {
            if (_engineRoarPlayer.Playing)
            {
                _engineRoarPlayer.Stop();
            }
        }
        else
        {
            if (!_engineRoarPlayer.Playing && _engineNitroLoopClip != null)
            {
                _engineRoarPlayer.Stream = _engineNitroLoopClip;
                _engineRoarPlayer.Play();
            }
            _engineRoarPlayer.VolumeDb = -10.5f + Mathf.LinearToDb(roarGain);
            _engineRoarPlayer.PitchScale = Mathf.Clamp(0.88f + (_engineRpm - 0.85f) * 0.62f, 0.78f, 1.32f);
        }
    }

    private void StopTractorEngineImmediate()
    {
        _engineActivity = 0f;
        _engineLoadBlend = 0f;
        _engineStartupBlendDelay = 0f;
        _wasNitroActive = false;

        if (_engineCorePlayer != null && _engineCorePlayer.Playing)
        {
            _engineCorePlayer.Stop();
        }
        if (_engineRoarPlayer != null && _engineRoarPlayer.Playing)
        {
            _engineRoarPlayer.Stop();
        }
        if (_engineOneShotPlayer != null && _engineOneShotPlayer.Playing)
        {
            _engineOneShotPlayer.Stop();
        }
    }

    /// <summary>
    /// 播放重炮落地爆炸轰鸣；若命中或击杀敌人则叠加清脆的打击确认声。
    /// </summary>
    public void PlayArtilleryExplosion(Vector2 position, int hitCount, int killCount)
    {
        if (Muted || _artilleryExplosionClip == null || _elapsedSeconds - _lastArtilleryBoomTime < 0.05)
        {
            return;
        }

        _lastArtilleryBoomTime = _elapsedSeconds;
        float pitch = (float)GD.RandRange(0.92, 1.06);
        float boomVolume = hitCount > 0 ? -1.0f : -2.5f;
        PlayWorldClip(_artilleryExplosionClip, position, boomVolume, pitch);

        if (hitCount > 0 && _artilleryHitCrunchClip != null)
        {
            float crunchPitch = (float)GD.RandRange(0.95, 1.12) + Mathf.Min(killCount, 4) * 0.025f;
            PlayWorldClip(_artilleryHitCrunchClip, position, -3.2f, crunchPitch);
        }

        if (killCount > 0 && _splatClips.Count > 0 && _elapsedSeconds - _lastSplatTime >= 0.08)
        {
            _lastSplatTime = _elapsedSeconds;
            AudioStream splatClip = PickRandomClip(_splatClips);
            PlayWorldClip(splatClip, position, -6.5f, (float)GD.RandRange(0.94, 1.14));
        }
    }

    /// <summary>
    /// 播放冲锋者蓄力锁定前的低吼与预警蜂鸣音。
    /// </summary>
    public void PlayChargerWindup(Vector2 position)
    {
        if (Muted || _chargerWindupClip == null || _elapsedSeconds - _lastChargerWindupTime < 0.16)
        {
            return;
        }

        _lastChargerWindupTime = _elapsedSeconds;
        float pitch = (float)GD.RandRange(0.95, 1.06);
        PlayWorldClip(_chargerWindupClip, position, -3.5f, pitch);
    }

    /// <summary>
    /// 播放冲锋者开始沿直线高速冲锋时的爆冲破风音效。
    /// </summary>
    public void PlayChargerDash(Vector2 position)
    {
        if (Muted || _chargerDashClip == null || _elapsedSeconds - _lastChargerDashTime < 0.09)
        {
            return;
        }

        _lastChargerDashTime = _elapsedSeconds;
        float pitch = (float)GD.RandRange(0.94, 1.08);
        PlayWorldClip(_chargerDashClip, position, -2.5f, pitch);
    }

    /// <summary>
    /// 播放冲锋者冲撞竞技场围墙并进入硬直时的沉重闷响。
    /// </summary>
    public void PlayChargerWallSlam(Vector2 position)
    {
        if (Muted || _chargerWallSlamClip == null || _elapsedSeconds - _lastChargerWallSlamTime < 0.10)
        {
            return;
        }

        _lastChargerWallSlamTime = _elapsedSeconds;
        float pitch = (float)GD.RandRange(0.92, 1.06);
        PlayWorldClip(_chargerWallSlamClip, position, -2.0f, pitch);
    }

    public void PlayMechSwitch() => PlayUiClip(_mechSwitchClip, -6f, (float)GD.RandRange(0.95, 1.07));
    public void PlayDockLatch() => PlayUiClip(_dockLatchClip, -3.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayRailSlide() => PlayUiClip(_railSlideClip, -5f, (float)GD.RandRange(0.96, 1.06));
    public void PlayConveyorReroll() => PlayUiClip(_conveyorRerollClip, -4.5f, (float)GD.RandRange(0.95, 1.04));
    public void PlayDismantle() => PlayUiClip(_dismantleClip, -4.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayFusionWeld() => PlayUiClip(_fusionWeldClip, -2.0f, 1.0f);
    public void PlayErrorBuzz() => PlayUiClip(_errorBuzzClip, -6f, (float)GD.RandRange(0.96, 1.03));
    public void PlayLaunchIgnition()
    {
        _engineStartupBlendDelay = StarterCatchSeconds;
        _engineRpm = 0.74f;
        PlayUiClip(_launchIgnitionClip, -7.5f, 1.0f);
    }
    public void PlayBossSiren() => PlayUiClip(_bossSirenClip, -8f, 1f);
    public void PlayWaveClear() => PlayUiClip(_waveClearClip, -4f, 1.0f);

    private static AudioStream PickRandomClip(List<AudioStream> pool)
    {
        int index = (int)(GD.Randi() % (uint)pool.Count);
        return pool[index];
    }

    private static AudioStream PickNonRepeatingClip(List<AudioStream> pool, ref int lastIndex)
    {
        if (pool.Count <= 1)
        {
            lastIndex = 0;
            return pool[0];
        }

        int index = (int)(GD.Randi() % (uint)pool.Count);
        if (index == lastIndex)
        {
            index = (index + 1 + (int)(GD.Randi() % (uint)(pool.Count - 1))) % pool.Count;
        }

        lastIndex = index;
        return pool[index];
    }

    private void PlayRapidFireShot(
        List<AudioStream> pool,
        ref int lastClipIndex,
        Vector2 position,
        float baseVolumeDb,
        float volumeJitterDb,
        double minPitch,
        double maxPitch,
        float densityStep)
    {
        AudioStream clip = PickNonRepeatingClip(pool, ref lastClipIndex);

        // 单挺机枪保持饱满质感；多炮塔密集齐射时动态微压单发增益，防浑浊与听觉疲劳。
        float densityDuckDb = _rapidFireDensity * 3.2f;
        _rapidFireDensity = Mathf.Min(1f, _rapidFireDensity + densityStep);

        float volumeDb = baseVolumeDb - densityDuckDb + (float)GD.RandRange(-volumeJitterDb, volumeJitterDb);
        float pitch = (float)GD.RandRange(minPitch, maxPitch);
        PlayPooledClip(_rapidFireVoices, _rapidFireVoiceStartTimes, clip, position, volumeDb, pitch);
    }

    private void StopRapidFireVoicesImmediate()
    {
        for (int i = 0; i < _rapidFireVoices.Length; i++)
        {
            AudioStreamPlayer2D? voice = _rapidFireVoices[i];
            if (voice != null && voice.Playing)
            {
                voice.Stop();
            }
        }
    }

    private static void EnsureMasterSafetyLimiter()
    {
        const int masterBusIndex = 0;
        int effectCount = AudioServer.GetBusEffectCount(masterBusIndex);
        for (int i = 0; i < effectCount; i++)
        {
            if (AudioServer.GetBusEffect(masterBusIndex, i) is AudioEffectHardLimiter)
            {
                return;
            }
        }

        var limiter = new AudioEffectHardLimiter
        {
            PreGainDb = 0f,
            CeilingDb = -0.3f,
            Release = 0.08f
        };
        AudioServer.AddBusEffect(masterBusIndex, limiter);
    }

    private void PlayUiClip(AudioStreamWav? clip, float volumeDb, float pitchScale)
    {
        if (Muted || clip == null)
        {
            return;
        }

        _uiVoice.Stream = clip;
        _uiVoice.VolumeDb = volumeDb;
        _uiVoice.PitchScale = pitchScale;
        _uiVoice.Play();
    }

    private void PlayWorldClip(AudioStream clip, Vector2 position, float volumeDb, float pitchScale)
    {
        PlayPooledClip(_worldVoices, _voiceStartTimes, clip, position, volumeDb, pitchScale);
    }

    private void PlayPooledClip(
        AudioStreamPlayer2D[] voices,
        double[] startTimes,
        AudioStream clip,
        Vector2 position,
        float volumeDb,
        float pitchScale)
    {
        // 优先寻找空闲声道；若全部占用则抢占最早触发的一路。
        int selectedSlot = 0;
        double oldestStartTime = double.MaxValue;

        for (int i = 0; i < voices.Length; i++)
        {
            if (!voices[i].Playing)
            {
                selectedSlot = i;
                break;
            }

            if (startTimes[i] < oldestStartTime)
            {
                oldestStartTime = startTimes[i];
                selectedSlot = i;
            }
        }

        AudioStreamPlayer2D voice = voices[selectedSlot];
        voice.GlobalPosition = position;
        voice.Stream = clip;
        voice.VolumeDb = volumeDb;
        voice.PitchScale = pitchScale;
        voice.Play();

        startTimes[selectedSlot] = _elapsedSeconds;
    }

    private static void LoadAudioPool(List<AudioStream> target, params string[] fileNames)
    {
        foreach (string name in fileNames)
        {
            AudioStream? stream = LoadWavSafe($"res://Assets/Audio/Sfx/{name}.wav");
            if (stream != null)
            {
                target.Add(stream);
            }
        }
    }

    private static AudioStream? LoadWavSafe(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            AudioStream? loaded = ResourceLoader.Load<AudioStream>(resPath);
            if (loaded != null)
            {
                return loaded;
            }
        }

        string absolutePath = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(absolutePath))
        {
            return null;
        }

        try
        {
            byte[] wavBytes = File.ReadAllBytes(absolutePath);
            return ParsePcmWav(wavBytes);
        }
        catch
        {
            return null;
        }
    }

    private static AudioStreamWav? ParsePcmWav(byte[] wavBytes)
    {
        if (wavBytes.Length < 44)
        {
            return null;
        }

        // 标准 RIFF/WAVE fmt 块头偏移：22 声道数，24 采样率，34 位深。
        int channelCount = BitConverter.ToInt16(wavBytes, 22);
        int sampleRate = BitConverter.ToInt32(wavBytes, 24);
        int bitsPerSample = BitConverter.ToInt16(wavBytes, 34);

        // 从 12 字节 RIFF 头之后顺序扫描块，定位实际的 data 块。
        int offset = 12;
        while (offset + 8 <= wavBytes.Length)
        {
            string chunkId = Encoding.ASCII.GetString(wavBytes, offset, 4);
            int chunkSize = BitConverter.ToInt32(wavBytes, offset + 4);
            offset += 8;

            if (chunkId == "data" && offset + chunkSize <= wavBytes.Length)
            {
                byte[] pcmData = new byte[chunkSize];
                Buffer.BlockCopy(wavBytes, offset, pcmData, 0, chunkSize);

                return new AudioStreamWav
                {
                    Format = bitsPerSample == 8
                        ? AudioStreamWav.FormatEnum.Format8Bits
                        : AudioStreamWav.FormatEnum.Format16Bits,
                    MixRate = sampleRate,
                    Stereo = channelCount >= 2,
                    Data = pcmData
                };
            }

            // RIFF 规范要求奇数字节块后补 1 字节对齐填充。
            offset += chunkSize + (chunkSize & 1);
        }

        return null;
    }

    private static float SineWave(double frequency, float timeSeconds)
    {
        return (float)Math.Sin(Math.Tau * frequency * timeSeconds);
    }

    private static float DeterministicNoise(int sampleIndex, uint seed)
    {
        uint hash = (uint)sampleIndex * 374761393u + seed * 668265263u;
        hash = (hash ^ (hash >> 13)) * 1274126177u;
        uint normalizedBits = (hash ^ (hash >> 16)) & 0xFFFF;
        return normalizedBits / 32767.5f - 1f;
    }

    private static AudioStreamWav SynthesizePcmClip(float durationSec, Func<int, float, float> sampleGenerator)
    {
        int sampleCount = Mathf.Max(1, Mathf.RoundToInt(SynthSampleRate * durationSec));
        byte[] pcmBytes = new byte[sampleCount * 2];

        for (int i = 0; i < sampleCount; i++)
        {
            float timeSeconds = (float)i / SynthSampleRate;
            float amplitude = sampleGenerator(i, timeSeconds);
            short sample16 = (short)Mathf.Clamp(amplitude * 32767f, -32767f, 32767f);

            pcmBytes[i * 2] = (byte)(sample16 & 0xFF);
            pcmBytes[i * 2 + 1] = (byte)((sample16 >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SynthSampleRate,
            Data = pcmBytes
        };
    }

    private static AudioStreamWav BuildWavFromSamples(float[] samples, int sampleRate, bool looping = false)
    {
        int sampleCount = samples.Length;
        byte[] pcmBytes = new byte[sampleCount * 2];

        for (int i = 0; i < sampleCount; i++)
        {
            short sample16 = (short)Mathf.Clamp(samples[i] * 32767f, -32767f, 32767f);
            pcmBytes[i * 2] = (byte)(sample16 & 0xFF);
            pcmBytes[i * 2 + 1] = (byte)((sample16 >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Data = pcmBytes
        };

        if (looping)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = sampleCount;
        }

        return wav;
    }

    private static void NormalizeSamples(float[] samples, float targetPeak, bool removeDc = true, bool applyTailFade = false, int sampleRate = HighQualitySampleRate)
    {
        int n = samples.Length;
        if (n == 0)
        {
            return;
        }

        if (removeDc)
        {
            double mean = 0.0;
            for (int i = 0; i < n; i++)
            {
                mean += samples[i];
            }
            mean /= n;
            for (int i = 0; i < n; i++)
            {
                samples[i] -= (float)mean;
            }
        }

        if (applyTailFade)
        {
            int headFadeSamples = Mathf.Min(n / 4, Mathf.RoundToInt(sampleRate * 0.0015f));
            for (int i = 0; i < headFadeSamples; i++)
            {
                float gain = (float)i / Mathf.Max(1, headFadeSamples);
                samples[i] *= gain;
            }

            int fadeSamples = Mathf.Min(n, Mathf.RoundToInt(sampleRate * 0.008f));
            for (int i = 0; i < fadeSamples; i++)
            {
                float gain = (float)(fadeSamples - 1 - i) / Mathf.Max(1, fadeSamples - 1);
                samples[n - fadeSamples + i] *= gain;
            }
        }

        float peak = 0f;
        for (int i = 0; i < n; i++)
        {
            float abs = MathF.Abs(samples[i]);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        if (peak > 1e-5f)
        {
            float scale = targetPeak / peak;
            for (int i = 0; i < n; i++)
            {
                samples[i] *= scale;
            }
        }
    }

    private static float[] ApplyCircularBiquadLowPass(float[] input, double cutoffHz, double q, int sampleRate)
    {
        int n = input.Length;
        float[] output = new float[n];

        double w0 = Math.Tau * cutoffHz / sampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / (2.0 * q);
        double a0 = 1.0 + alpha;

        double b0 = ((1.0 - cosW0) * 0.5) / a0;
        double b1 = (1.0 - cosW0) / a0;
        double b2 = b0;
        double a1 = (-2.0 * cosW0) / a0;
        double a2 = (1.0 - alpha) / a0;

        double z1 = 0.0;
        double z2 = 0.0;

        // 两遍循环滤波：第一遍预热滤波器状态至稳态，确保首尾零跳变无缝循环。
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                double x = input[i];
                double y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;

                if (pass == 1)
                {
                    output[i] = (float)y;
                }
            }
        }

        return output;
    }

    private static float[] ApplyCircularBandPass(float[] input, double lowHz, double highHz, int sampleRate)
    {
        int n = input.Length;
        float[] output = new float[n];

        double alphaHigh = 1.0 - Math.Exp(-Math.Tau * highHz / sampleRate);
        double alphaLow = 1.0 - Math.Exp(-Math.Tau * lowHz / sampleRate);

        double lpHigh = 0.0;
        double lpLow = 0.0;

        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < n; i++)
            {
                double x = input[i];
                lpHigh += alphaHigh * (x - lpHigh);
                lpLow += alphaLow * (x - lpLow);

                if (pass == 1)
                {
                    output[i] = (float)(lpHigh - lpLow);
                }
            }
        }

        return output;
    }

    private static double OnePoleAlpha(double cutoffHz, int sampleRate)
    {
        return 1.0 - Math.Exp(-Math.Tau * cutoffHz / sampleRate);
    }

    private void BuildAllUiClips()
    {
        _mechSwitchClip = BuildMechSwitchClip();
        _dockLatchClip = BuildDockLatchClip();
        _railSlideClip = BuildRailSlideClip();
        _conveyorRerollClip = BuildConveyorRerollClip();
        _dismantleClip = BuildDismantleClip();
        _fusionWeldClip = BuildFusionWeldClip();
        _errorBuzzClip = BuildErrorBuzzClip();
        _launchIgnitionClip = BuildLaunchIgnitionClip();
        _waveClearClip = BuildWaveClearClip();
        _bossSirenClip = BuildBossSirenClip();
        _artilleryExplosionClip = BuildArtilleryExplosionClip();
        _artilleryHitCrunchClip = BuildArtilleryHitCrunchClip();
        _chargerWindupClip = BuildChargerWindupClip();
        _chargerDashClip = BuildChargerDashClip();
        _chargerWallSlamClip = BuildChargerWallSlamClip();

        _engineLoopClip = BuildWavFromSamples(BuildTractorEngineLoopSamples(), HighQualitySampleRate, looping: true);
        _engineNitroLoopClip = BuildWavFromSamples(BuildTractorNitroLoopSamples(), HighQualitySampleRate, looping: true);
        _nitroBoostClip = BuildWavFromSamples(BuildNitroBoostSamples(), HighQualitySampleRate);
        _flakCannonClip = BuildWavFromSamples(BuildFlakCannonSamples(), HighQualitySampleRate);
        _heavyFlakClip = BuildWavFromSamples(BuildHeavyFlakSamples(), HighQualitySampleRate);
        _mortarLaunchClip = BuildWavFromSamples(BuildMortarLaunchSamples(), HighQualitySampleRate);
        _laserMissileClip = BuildWavFromSamples(BuildLaserMissileSamples(), HighQualitySampleRate);
        _arcZapClip = BuildWavFromSamples(BuildArcZapSamples(), HighQualitySampleRate);
        _energyBeamClip = BuildWavFromSamples(BuildEnergyBeamSamples(), HighQualitySampleRate);
        _projectileSplashClip = BuildWavFromSamples(BuildProjectileSplashSamples(), HighQualitySampleRate);
    }

    private static AudioStreamWav BuildMechSwitchClip()
    {
        return SynthesizePcmClip(0.065f, (i, t) =>
        {
            float click = Mathf.Exp(-t * 145f) * (DeterministicNoise(i, 11) * 0.55f + SineWave(1680, t) * 0.45f);
            float body = Mathf.Exp(-t * 48f) * SineWave(420 - t * 1800, t) * 0.35f;
            return (click + body) * 0.42f;
        });
    }

    private static AudioStreamWav BuildDockLatchClip()
    {
        float hissLowPass = 0f;

        return SynthesizePcmClip(0.21f, (i, t) =>
        {
            float thud = Mathf.Exp(-t * 36f) * SineWave(165 - t * 280, t) * 0.72f;
            float ring = Mathf.Exp(-t * 24f) * (
                SineWave(680, t) * 0.30f +
                SineWave(1140, t) * 0.22f +
                SineWave(2260, t) * 0.14f);

            float snapTime = t - 0.068f;
            float snap = snapTime > 0f
                ? Mathf.Exp(-snapTime * 95f) * (SineWave(1420, snapTime) * 0.45f + DeterministicNoise(i, 23) * 0.40f)
                : 0f;

            float rawNoise = DeterministicNoise(i, 37);
            hissLowPass = Mathf.Lerp(hissLowPass, rawNoise, 0.22f);
            float pneumaticHiss = t > 0.045f
                ? Mathf.Exp(-(t - 0.045f) * 26f) * (rawNoise - hissLowPass) * 0.32f
                : 0f;

            return (thud + ring + snap + pneumaticHiss) * 0.46f;
        });
    }

    private static AudioStreamWav BuildRailSlideClip()
    {
        return SynthesizePcmClip(0.14f, (i, t) =>
        {
            float attack = Mathf.Clamp(t / 0.02f, 0f, 1f);
            float slide = attack * Mathf.Exp(-t * 22f) * (
                DeterministicNoise(i, 41) * 0.24f +
                SineWave(310 + t * 1400, t) * 0.25f);

            float lockTime = t - 0.075f;
            float lockClick = lockTime > 0f
                ? Mathf.Exp(-lockTime * 85f) * (SineWave(890, lockTime) * 0.55f + SineWave(240, lockTime) * 0.45f)
                : 0f;

            return (slide + lockClick) * 0.42f;
        });
    }

    private static AudioStreamWav BuildConveyorRerollClip()
    {
        return SynthesizePcmClip(0.23f, (i, t) =>
        {
            float envelope = Mathf.Sin(Mathf.Clamp(t / 0.23f, 0f, 1f) * Mathf.Pi);
            float sample = envelope * (SineWave(120 + t * 380, t) * 0.24f + DeterministicNoise(i, 53) * 0.08f);

            for (int beat = 0; beat < 4; beat++)
            {
                float tickTime = t - (0.03f + beat * 0.042f);
                if (tickTime > 0f && tickTime < 0.04f)
                {
                    float ratchet = SineWave(720 + beat * 120, tickTime) * 0.36f + DeterministicNoise(i, (uint)(60 + beat)) * 0.22f;
                    sample += Mathf.Exp(-tickTime * 110f) * ratchet;
                }
            }

            return sample * 0.44f;
        });
    }

    private static AudioStreamWav BuildDismantleClip()
    {
        return SynthesizePcmClip(0.20f, (i, t) =>
        {
            float initialScrape = Mathf.Exp(-t * 32f) * DeterministicNoise(i, 71) * 0.34f;
            float initialPing = Mathf.Exp(-t * 28f) * SineWave(1320, t) * 0.32f;

            float clankTime = t - 0.055f;
            float clank = clankTime > 0f
                ? Mathf.Exp(-clankTime * 24f) * (SineWave(980, clankTime) * 0.36f + SineWave(1760, clankTime) * 0.22f)
                : 0f;

            return (initialScrape + initialPing + clank) * 0.44f;
        });
    }

    private static AudioStreamWav BuildFusionWeldClip()
    {
        float[] weldChord = { 329.63f, 440f, 554.37f, 659.25f, 880f };

        return SynthesizePcmClip(0.52f, (i, t) =>
        {
            float weldEnvelope = t < 0.19f ? Mathf.Sin(t / 0.19f * Mathf.Pi) : 0f;
            float crackleGain = Mathf.Sin(t * 210f) > 0.2f ? 0.52f : 0.18f;
            float arcNoise = DeterministicNoise(i, 89) * crackleGain + SineWave(220 + t * 1900, t) * 0.28f;
            float sample = weldEnvelope * arcNoise;

            float latchTime = t - 0.14f;
            if (latchTime > 0f)
            {
                float harmonics = 0f;
                for (int c = 0; c < weldChord.Length; c++)
                {
                    float noteTime = latchTime - c * 0.025f;
                    if (noteTime > 0f)
                    {
                        harmonics += SineWave(weldChord[c], noteTime) * 0.16f;
                    }
                }

                float subThud = Mathf.Exp(-latchTime * 28f) * SineWave(140 - latchTime * 180, latchTime) * 0.65f;
                float chordEnvelope = Mathf.Clamp(latchTime / 0.02f, 0f, 1f) * Mathf.Exp(-latchTime * 4.5f);
                sample += subThud + harmonics * chordEnvelope;
            }

            return sample * 0.45f;
        });
    }

    private static AudioStreamWav BuildErrorBuzzClip()
    {
        return SynthesizePcmClip(0.16f, (_, t) =>
        {
            bool inFirstPulse = t < 0.065f;
            bool inSecondPulse = t > 0.085f && t < 0.15f;
            float gate = (inFirstPulse || inSecondPulse) ? 1f : 0f;

            return gate * (SineWave(135, t) * 0.65f + SineWave(202, t) * 0.35f) * 0.34f;
        });
    }

    private static AudioStreamWav BuildLaunchIgnitionClip()
    {
        return BuildWavFromSamples(BuildLaunchIgnitionSamples(), HighQualitySampleRate);
    }

    /// <summary>
    /// 继电器吸合后马达盘车，着火时由持续引擎声接入。
    /// </summary>
    internal static float[] BuildLaunchIgnitionSamples()
    {
        const int sr = HighQualitySampleRate;
        const double release = 0.20;
        int count = (int)((StarterCatchSeconds + release) * sr);
        float[] samples = new float[count];
        double gearPhase = 0.0;
        double compressionPhase = 0.0;
        double brushLow = 0.0;
        double brushHigh = 0.0;
        double lowAlpha = OnePoleAlpha(420.0, sr);
        double highAlpha = OnePoleAlpha(2400.0, sr);

        for (int i = 0; i < count; i++)
        {
            double t = (double)i / sr;
            double noise = DeterministicNoise(i, 101);
            brushLow += lowAlpha * (noise - brushLow);
            brushHigh += highAlpha * (noise - brushHigh);
            double brush = brushHigh - brushLow;
            double relay = Math.Exp(-t * 160) * (brush + 0.25 * Math.Sin(Math.Tau * 1350 * t));

            double crankTime = Math.Max(0, t - 0.032);
            double spinUp = 1 - Math.Exp(-crankTime * 16);
            compressionPhase += (5 + 5 * spinUp) / sr;
            double compression = 0.5 - 0.5 * Math.Cos(Math.Tau * compressionPhase);
            gearPhase += Math.Tau * (205 + 125 * spinUp - 38 * compression) / sr;
            double gear = Math.Sin(gearPhase) + 0.28 * Math.Sin(2 * gearPhase + 0.6);
            double motor = (0.09 + 0.12 * compression) * gear + (0.4 + compression) * brush;
            double fade = Math.Clamp((StarterCatchSeconds + release - t) / release, 0, 1);
            samples[i] = (float)(relay + spinUp * fade * motor);
        }

        NormalizeSamples(samples, targetPeak: 0.82f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    private static AudioStreamWav BuildBossSirenClip()
    {
        double phase = 0.0;
        return SynthesizePcmClip(1.45f, (_, t) =>
        {
            float rise = 0.5f - Mathf.Cos(t * 5.8f) * 0.5f;
            phase += Math.Tau * (122f + 116f * rise) / SynthSampleRate;
            float envelope = Mathf.Clamp(t / 0.1f, 0f, 1f) * Mathf.Clamp((1.45f - t) / 0.36f, 0f, 1f);
            return envelope * (0.45f * (float)Math.Sin(phase) + 0.16f * (float)Math.Sin(phase * 2.0)
                + 0.06f * (float)Math.Sin(phase * 3.0));
        });
    }

    private static AudioStreamWav BuildWaveClearClip()
    {
        float[] clearFreqs = { 392f, 493.88f, 587.33f, 783.99f };
        int totalSamples = Mathf.RoundToInt(SynthSampleRate * 0.34f);

        return SynthesizePcmClip(0.34f, (i, t) =>
        {
            float progress = (float)i / totalSamples;
            float sum = 0f;

            for (int f = 0; f < clearFreqs.Length; f++)
            {
                float noteTime = t - f * 0.045f;
                if (noteTime >= 0f)
                {
                    sum += SineWave(clearFreqs[f], noteTime);
                }
            }

            float fadeIn = Mathf.Clamp(progress / 0.08f, 0f, 1f);
            float fadeOut = Mathf.Pow(1f - progress, 1.4f);
            return sum * 0.06f * fadeIn * fadeOut;
        });
    }

    /// <summary>
    /// 合成重型牵引车 6 缸柴油引擎无缝循环底噪（2.0s @ 44.1kHz，36Hz 点火脉冲 + 6Hz 缸序脉动 + 排气共振 + 柴油机械颗粒感）。
    /// </summary>
    internal static float[] BuildTractorEngineLoopSamples()
    {
        const int sr = HighQualitySampleRate;
        const double durationSec = 2.0;
        const int n = sr * 2;
        const int totalPulses = 72; // 36.0Hz 爆发脉冲，12 组完整 6 缸循环，严丝合缝整周期

        double[] cylGain = { 1.08, 0.82, 1.04, 0.76, 1.12, 0.86 };
        double[] cylJitter = { 0.00, 0.045, -0.035, 0.055, -0.025, 0.030 };
        double[] cylDecay = { 0.96, 1.14, 1.00, 1.18, 0.90, 1.08 };

        float[] rawCombustion = new float[n];
        float[] pulseEnvArr = new float[n];
        float[] rawClatter = new float[n];
        float[] rawNoise = new float[n];

        for (int i = 0; i < n; i++)
        {
            double u = (double)i / n;
            // 极轻微周期转速呼吸感（1Hz 与 3Hz），保持无缝整周期
            double uMod = u
                + 0.0011 * Math.Sin(Math.Tau * 1.0 * u)
                + 0.0005 * Math.Sin(Math.Tau * 3.0 * u + 0.7);
            double pulseCoord = ((uMod * totalPulses) % totalPulses + totalPulses) % totalPulses;
            int kCenter = (int)Math.Floor(pulseCoord);

            double pulseSum = 0.0;
            double envSum = 0.0;
            double clatterSum = 0.0;

            for (int dk = -1; dk <= 1; dk++)
            {
                int k = kCenter + dk;
                int kWrapped = ((k % totalPulses) + totalPulses) % totalPulses;
                int cyl = kWrapped % 6;

                double pulseOrigin = kWrapped + cylJitter[cyl];
                double dtPulses = pulseCoord - pulseOrigin;
                if (dtPulses < -totalPulses * 0.5) dtPulses += totalPulses;
                if (dtPulses > totalPulses * 0.5) dtPulses -= totalPulses;

                double dtSec = dtPulses / (totalPulses / durationSec);
                if (dtSec >= 0.0 && dtSec < 0.058)
                {
                    double gain = cylGain[cyl];
                    // 快速缸内爆发前沿 + 排气衰减，并叠加排气管腔谐振（180Hz/340Hz）赋予逼真的柴油轰鸣中频
                    double env = (1.0 - Math.Exp(-dtSec * 1250.0)) * Math.Exp(-dtSec * (86.0 * cylDecay[cyl]));
                    double pressureWave = env * (
                        0.50
                        + 0.44 * Math.Sin(Math.Tau * 175.0 * dtSec + 0.25)
                        + 0.28 * Math.Sin(Math.Tau * 340.0 * dtSec + 0.90));
                    pulseSum += pressureWave * gain;
                    envSum += env * gain;

                    // 柴油喷油与气门机械“突突”节拍（在笔记本与耳机上都极具辨识度）
                    double knock = (1.0 - Math.Exp(-dtSec * 2200.0)) * Math.Exp(-dtSec * 520.0)
                        * (0.50 * Math.Sin(Math.Tau * 620.0 * dtSec) + 0.35 * Math.Sin(Math.Tau * 980.0 * dtSec))
                        * gain;
                    clatterSum += knock;
                }
            }

            // 轻度压缩峰值，保留各缸的瞬态。
            double shaped = Math.Tanh(pulseSum * 1.35);
            rawCombustion[i] = (float)shaped;
            pulseEnvArr[i] = (float)Math.Clamp(envSum, 0.0, 1.4);
            rawClatter[i] = (float)(clatterSum * (0.72 + 0.28 * DeterministicNoise(i, 601)));
            rawNoise[i] = DeterministicNoise(i, 613);
        }

        // 双路排气声学共振：低频消声器厚重底盘（165Hz）+ 中低频喉音轰鸣（165~480Hz）+ 机械柴油频带（460~1200Hz）
        float[] mufflerLow = ApplyCircularBiquadLowPass(rawCombustion, cutoffHz: 165.0, q: 1.25, sampleRate: sr);
        float[] exhaustGrowl = ApplyCircularBandPass(rawCombustion, lowHz: 165.0, highHz: 480.0, sampleRate: sr);
        float[] exhaustAir = ApplyCircularBandPass(rawNoise, lowHz: 160.0, highHz: 780.0, sampleRate: sr);
        float[] dieselClatter = ApplyCircularBandPass(rawClatter, lowHz: 460.0, highHz: 1250.0, sampleRate: sr);

        float[] mixed = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sr;
            double lope = 0.80 + 0.20 * Math.Sin(Math.Tau * 6.0 * t + 0.4);
            double subThrob = lope * (
                Math.Sin(Math.Tau * 36.0 * t) * 0.16 +
                Math.Sin(Math.Tau * 72.0 * t + 0.8) * 0.17 +
                Math.Sin(Math.Tau * 108.0 * t + 1.5) * 0.12 +
                Math.Sin(Math.Tau * 144.0 * t + 2.1) * 0.08 +
                Math.Sin(Math.Tau * 18.0 * t + 0.3) * 0.07);

            double airLayer = exhaustAir[i] * (0.28 + 0.72 * pulseEnvArr[i]) * 1.15;
            double total = mufflerLow[i] * 0.90
                + exhaustGrowl[i] * 2.05
                + subThrob
                + airLayer
                + dieselClatter[i] * 1.55;
            mixed[i] = (float)total;
        }

        NormalizeSamples(mixed, targetPeak: 0.84f, removeDc: true);
        return mixed;
    }

    /// <summary>
    /// 合成重型牵引车高负载/氮气加速咆哮循环层（2.0s @ 44.1kHz，高转排气嘶吼 + 涡轮增压啸叫 + 尾焰气流）。
    /// </summary>
    internal static float[] BuildTractorNitroLoopSamples()
    {
        const int sr = HighQualitySampleRate;
        const double durationSec = 2.0;
        const int n = sr * 2;
        const int totalPulses = 108; // 54.0Hz 高转燃烧频率，18 组 6 缸循环

        double[] cylGain = { 1.05, 0.88, 1.08, 0.84, 1.02, 0.92 };
        float[] rawRoar = new float[n];
        float[] rawNoise = new float[n];

        for (int i = 0; i < n; i++)
        {
            double u = (double)i / n;
            double pulseCoord = u * totalPulses;
            int kCenter = (int)Math.Floor(pulseCoord);

            double sum = 0.0;
            for (int dk = -1; dk <= 1; dk++)
            {
                int kWrapped = ((kCenter + dk) % totalPulses + totalPulses) % totalPulses;
                double dtPulses = pulseCoord - kWrapped;
                if (dtPulses < -totalPulses * 0.5) dtPulses += totalPulses;
                if (dtPulses > totalPulses * 0.5) dtPulses -= totalPulses;

                double dtSec = dtPulses / (totalPulses / durationSec);
                if (dtSec >= 0.0 && dtSec < 0.042)
                {
                    double env = (1.0 - Math.Exp(-dtSec * 920.0)) * Math.Exp(-dtSec * 115.0);
                    sum += env * cylGain[kWrapped % 6] * (0.55 + 0.45 * Math.Sin(Math.Tau * 162.0 * dtSec));
                }
            }

            rawRoar[i] = (float)sum;
            rawNoise[i] = DeterministicNoise(i, 647);
        }

        float[] exhaustSnarl = ApplyCircularBandPass(rawRoar, lowHz: 150.0, highHz: 680.0, sampleRate: sr);
        float[] jetRush = ApplyCircularBandPass(rawNoise, lowHz: 260.0, highHz: 1450.0, sampleRate: sr);

        float[] mixed = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sr;
            double flutter = 0.78 + 0.22 * Math.Sin(Math.Tau * 18.0 * t);
            double turboWhine = (Math.Sin(Math.Tau * 560.0 * t) * 0.72 + Math.Sin(Math.Tau * 1120.0 * t) * 0.24)
                * (0.85 + 0.15 * Math.Sin(Math.Tau * 5.0 * t)) * 0.12;

            double total = exhaustSnarl[i] * 1.95 + jetRush[i] * flutter * 0.82 + turboWhine;
            mixed[i] = MathF.Tanh((float)total * 1.48f);
        }

        NormalizeSamples(mixed, targetPeak: 0.82f, removeDc: true);
        return mixed;
    }

    /// <summary>
    /// 合成氮气增压瞬间启动时的涡轮泄压喷射声。
    /// </summary>
    internal static float[] BuildNitroBoostSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.32f);
        float[] samples = new float[n];

        double subPhase = 0.0;
        double turboPhase = 0.0;
        double lpJet = 0.0;
        double hpJet = 0.0;
        double alphaJetHigh = OnePoleAlpha(1900.0, sr);
        double alphaJetLow = OnePoleAlpha(240.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;

            double subFreq = 48.0 + 62.0 * Math.Exp(-t * 16.0);
            subPhase += Math.Tau * subFreq / sr;
            double thump = Math.Clamp(t / 0.008, 0.0, 1.0) * Math.Exp(-t * 13.0) * Math.Sin(subPhase) * 0.52;

            double turboFreq = 380.0 + 440.0 * (1.0 - Math.Exp(-t * 10.0));
            turboPhase += Math.Tau * turboFreq / sr;
            double turboEnv = Math.Clamp(t / 0.025, 0.0, 1.0) * Math.Exp(-t * 8.5);
            double turbo = turboEnv * Math.Sin(turboPhase) * 0.24;

            double noise = DeterministicNoise(i, 673);
            lpJet += alphaJetHigh * (noise - lpJet);
            hpJet += alphaJetLow * (noise - hpJet);
            double jetEnv = Math.Clamp(t / 0.015, 0.0, 1.0) * Math.Exp(-t * 9.5);
            double jet = jetEnv * (lpJet - hpJet) * 1.45;

            samples[i] = MathF.Tanh((float)(thump + turbo + jet) * 1.25f);
        }

        NormalizeSamples(samples, targetPeak: 0.84f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    internal static float[] BuildFlakCannonSamples() =>
        BuildGunshotSamples(701, 0.25f, 0.045, 0.86f, bassGain: 4.2, secondReportDelay: 0.016);

    /// <summary>
    /// 合成重型爆破霰弹炮（T2 履带双锯车）发射音效：更浑厚的炮膛低频与中频爆裂重击。
    /// </summary>
    internal static float[] BuildHeavyFlakSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.26f);
        float[] samples = new float[n];

        double subPhase = 0.0;
        double midPhase = 0.0;
        double lpBlast = 0.0;
        double lpLow = 0.0;
        double hpCrack = 0.0;
        double alphaBlast = OnePoleAlpha(1800.0, sr);
        double alphaLow = OnePoleAlpha(200.0, sr);
        double alphaCrack = OnePoleAlpha(1600.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            double attackGuard = Math.Clamp(t / 0.0012, 0.0, 1.0);

            double subFreq = 40.0 + 125.0 * Math.Exp(-t * 25.0);
            subPhase += Math.Tau * subFreq / sr;
            double sub = attackGuard * Math.Exp(-t * 16.0) * Math.Sin(subPhase) * 0.78;

            double midFreq = 115.0 + 240.0 * Math.Exp(-t * 34.0);
            midPhase += Math.Tau * midFreq / sr;
            double mid = attackGuard * Math.Exp(-t * 24.0) * Math.Sin(midPhase) * 0.54;

            double noise = DeterministicNoise(i, 733);
            lpBlast += alphaBlast * (noise - lpBlast);
            lpLow += alphaLow * (noise - lpLow);
            hpCrack += alphaCrack * (noise - hpCrack);
            double crack = attackGuard * Math.Exp(-t * 145.0) * (noise - hpCrack) * 0.90;
            double blast = attackGuard * Math.Exp(-t * 20.0) * (lpBlast * 0.75 + (lpBlast - lpLow) * 1.35);

            samples[i] = MathF.Tanh((float)(sub + mid + crack + blast) * 1.32f);
        }

        NormalizeSamples(samples, targetPeak: 0.88f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    /// <summary>
    /// 合成重型迫击炮（T3 攻城重锯车）出膛音效：标志性的空心炮管“咚！”闷响与微弱弹道啸音。
    /// </summary>
    internal static float[] BuildMortarLaunchSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.30f);
        float[] samples = new float[n];

        double tubePhase = 0.0;
        double subPhase = 0.0;
        double whistlePhase = 0.0;
        double lpPuff = 0.0;
        double alphaPuff = OnePoleAlpha(1100.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;

            // 空心炮管腔体共振（185Hz -> 122Hz），形成极具辨识度的“THOOMP”
            double tubeFreq = 122.0 + 64.0 * Math.Exp(-t * 20.0);
            tubePhase += Math.Tau * tubeFreq / sr;
            double tubeEnv = Math.Clamp(t / 0.004, 0.0, 1.0) * Math.Exp(-t * 14.5);
            double tube = tubeEnv * (Math.Sin(tubePhase) * 0.82 + Math.Sin(tubePhase * 2.02) * 0.30);

            // 炮底推力低频闷击
            double subFreq = 44.0 + 76.0 * Math.Exp(-t * 24.0);
            subPhase += Math.Tau * subFreq / sr;
            double sub = Math.Clamp(t / 0.002, 0.0, 1.0) * Math.Exp(-t * 13.0) * Math.Sin(subPhase) * 0.72;

            // 高压燃气喷出声
            double noise = DeterministicNoise(i, 761);
            lpPuff += alphaPuff * (noise - lpPuff);
            double puff = Math.Clamp(t / 0.005, 0.0, 1.0) * Math.Exp(-t * 20.0) * lpPuff * 0.88;

            // 曲射炮弹升空尾啸
            double whistleFreq = 780.0 - 300.0 * Math.Clamp(t / 0.28, 0.0, 1.0);
            whistlePhase += Math.Tau * whistleFreq / sr;
            double whistleEnv = Math.Clamp((t - 0.02) / 0.03, 0.0, 1.0) * Math.Exp(-Math.Max(0.0, t - 0.02) * 11.0);
            double whistle = t > 0.02f ? whistleEnv * Math.Sin(whistlePhase) * 0.14 : 0.0;

            samples[i] = MathF.Tanh((float)(tube + sub + puff + whistle) * 1.28f);
        }

        NormalizeSamples(samples, targetPeak: 0.88f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    private static float[] BuildGunshotSamples(uint seed, float duration, double decay, float peak,
        double bassGain = 2.7, double secondReportDelay = 0)
    {
        const int sr = HighQualitySampleRate;
        float[] samples = new float[Mathf.RoundToInt(sr * duration)];
        double bass = 0, mid = 0, treble = 0;
        double bassAlpha = OnePoleAlpha(220, sr);
        double midAlpha = OnePoleAlpha(1900, sr);
        double trebleAlpha = OnePoleAlpha(8200, sr);
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / sr;
            double noise = DeterministicNoise(i, seed);
            bass += bassAlpha * (noise - bass);
            mid += midAlpha * (noise - mid);
            treble += trebleAlpha * (noise - treble);

            // One pressure impulse followed by a short, noisy muzzle blast.
            double phase = t / (decay * 0.075);
            double pressure = (1 - phase) * Math.Exp(-phase);
            double crack = (treble - mid) * Math.Exp(-t / 0.0045);
            double blast = (bassGain * bass + 1.35 * (mid - bass)) * Math.Exp(-t / decay);
            double actionTime = Math.Max(0, t - decay);
            double action = (treble - mid) * (1 - Math.Exp(-actionTime * 1500))
                * Math.Exp(-actionTime * 230) * 0.18;
            double attack = Math.Min(1, t / 0.00045);
            samples[i] = (float)Math.Tanh(attack * (pressure + crack + blast + action));
        }

        if (secondReportDelay > 0)
        {
            int offset = (int)(secondReportDelay * sr);
            // Read backwards so the second barrel adds just one report.
            for (int i = samples.Length - 1; i >= offset; i--)
                samples[i] += 0.78f * samples[i - offset];
        }

        NormalizeSamples(samples, targetPeak: peak, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    /// <summary>
    /// 合成光束导弹联装塔（T3 火力车）发射音效：高能穿透激光束 + 双联追踪导弹点火尾焰呼啸。
    /// </summary>
    internal static float[] BuildLaserMissileSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.32f);
        float[] samples = new float[n];

        double laserPhase = 0.0;
        double lpRocket = 0.0;
        double hpRocket = 0.0;
        double alphaRocketHigh = OnePoleAlpha(2400.0, sr);
        double alphaRocketLow = OnePoleAlpha(420.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            double attackGuard = Math.Clamp(t / 0.0010, 0.0, 1.0);

            // 穿透激光高频扫频（0~120ms）
            double laserFreq = 420.0 + 1580.0 * Math.Exp(-t * 32.0);
            laserPhase += Math.Tau * laserFreq / sr;
            double laserEnv = attackGuard * Math.Exp(-t * 24.0);
            double laser = laserEnv * (Math.Sin(laserPhase) * 0.52 + Math.Sin(laserPhase * 2.0) * 0.20);

            // 导弹发射管弹出声 + 固体火箭发动呼啸（15ms ~ 320ms）
            double rocket = 0.0;
            if (t >= 0.015f)
            {
                float rt = t - 0.015f;
                double pop = Math.Exp(-rt * 72.0) * SineWave(160.0 - rt * 420.0, rt) * 0.45;
                double noise = DeterministicNoise(i, 859);
                lpRocket += alphaRocketHigh * (noise - lpRocket);
                hpRocket += alphaRocketLow * (noise - hpRocket);
                double whooshEnv = Math.Clamp(rt / 0.025, 0.0, 1.0) * Math.Exp(-rt * 9.5);
                double whoosh = whooshEnv * (lpRocket - hpRocket) * 1.25;
                rocket = pop + whoosh;
            }

            samples[i] = MathF.Tanh((float)(laser + rocket) * 1.25f);
        }

        NormalizeSamples(samples, targetPeak: 0.86f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    /// <summary>
    /// 合成高压电弧塔（T1 工程车）放电音效：清脆电火花噼啪与高频电流脉冲。
    /// </summary>
    internal static float[] BuildArcZapSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.14f);
        float[] samples = new float[n];

        double zapPhase = 0.0;
        double lpSpark = 0.0;
        double hpSpark = 0.0;
        double alphaHigh = OnePoleAlpha(3600.0, sr);
        double alphaLow = OnePoleAlpha(1100.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            double attackGuard = Math.Clamp(t / 0.0010, 0.0, 1.0);

            double freq = 260.0 + 460.0 * Math.Exp(-t * 24.0);
            zapPhase += Math.Tau * freq / sr;
            double env = attackGuard * Math.Exp(-t * 24.0);
            double buzz = env * MathF.Tanh((float)(Math.Sin(zapPhase) * 2.2)) * 0.48;

            double noise = DeterministicNoise(i, 887);
            lpSpark += alphaHigh * (noise - lpSpark);
            hpSpark += alphaLow * (noise - hpSpark);
            double crackleGate = Math.Sin(t * 240.0) > -0.15 ? 1.0 : 0.25;
            double spark = attackGuard * Math.Exp(-t * 28.0) * crackleGate * (lpSpark - hpSpark) * 1.25;

            samples[i] = MathF.Tanh((float)(buzz + spark) * 1.2f);
        }

        NormalizeSamples(samples, targetPeak: 0.80f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    /// <summary>
    /// 合成支援型车厢聚焦射线（修理/高热/折射光束）发射音效：柔和清晰的高能光束脉冲。
    /// </summary>
    internal static float[] BuildEnergyBeamSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.15f);
        float[] samples = new float[n];

        double beamPhase = 0.0;
        double lpSizzle = 0.0;
        double hpSizzle = 0.0;
        double alphaHigh = OnePoleAlpha(3600.0, sr);
        double alphaLow = OnePoleAlpha(1200.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;

            double freq = 430.0 + 460.0 * Math.Exp(-t * 22.0);
            beamPhase += Math.Tau * freq / sr;
            double env = Math.Clamp(t / 0.008, 0.0, 1.0) * Math.Exp(-t * 20.0);
            double tone = env * (Math.Sin(beamPhase) * 0.62 + Math.Sin(beamPhase * 1.5) * 0.24);

            double noise = DeterministicNoise(i, 919);
            lpSizzle += alphaHigh * (noise - lpSizzle);
            hpSizzle += alphaLow * (noise - hpSizzle);
            double shimmer = env * (lpSizzle - hpSizzle) * 0.35;

            samples[i] = MathF.Tanh((float)(tone + shimmer) * 1.15f);
        }

        NormalizeSamples(samples, targetPeak: 0.78f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    /// <summary>
    /// 合成爆破霰弹与追踪导弹命中的紧凑爆炸声，与重型主炮大爆炸形成清晰体量区分。
    /// </summary>
    internal static float[] BuildProjectileSplashSamples()
    {
        const int sr = HighQualitySampleRate;
        int n = Mathf.RoundToInt(sr * 0.24f);
        float[] samples = new float[n];

        double subPhase = 0.0;
        double lpRoar = 0.0;
        double lpLow = 0.0;
        double hpSnap = 0.0;
        double alphaRoar = OnePoleAlpha(1300.0, sr);
        double alphaLow = OnePoleAlpha(180.0, sr);
        double alphaSnap = OnePoleAlpha(1800.0, sr);

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            double attackGuard = Math.Clamp(t / 0.0012, 0.0, 1.0);

            double subFreq = 38.0 + 104.0 * Math.Exp(-t * 22.0);
            subPhase += Math.Tau * subFreq / sr;
            double boom = Math.Clamp(t / 0.003, 0.0, 1.0) * Math.Exp(-t * 14.0) * Math.Sin(subPhase) * 0.78;

            double noise = DeterministicNoise(i, 953);
            lpRoar += alphaRoar * (noise - lpRoar);
            lpLow += alphaLow * (noise - lpLow);
            hpSnap += alphaSnap * (noise - hpSnap);
            double snap = attackGuard * Math.Exp(-t * 135.0) * (noise - hpSnap) * 0.85;
            double roar = Math.Clamp(t / 0.007, 0.0, 1.0) * Math.Exp(-t * 14.0) * (lpRoar * 0.72 + (lpRoar - lpLow) * 1.15);

            samples[i] = MathF.Tanh((float)(boom + snap + roar) * 1.28f);
        }

        NormalizeSamples(samples, targetPeak: 0.85f, removeDc: true, applyTailFade: true, sampleRate: sr);
        return samples;
    }

    private static AudioStreamWav BuildArtilleryExplosionClip()
    {
        double subPhase = 0.0;
        double midPhase = 0.0;
        float rumbleLp = 0f;
        float crackHpRef = 0f;

        return SynthesizePcmClip(0.48f, (i, t) =>
        {
            // 1. 瞬态炸裂声（0~25ms）：赋予清晰的第一帧冲击脆度
            float rawNoise = DeterministicNoise(i, 211);
            crackHpRef = Mathf.Lerp(crackHpRef, rawNoise, 0.35f);
            float snap = Mathf.Exp(-t * 135f) * (rawNoise - crackHpRef) * 1.15f;

            // 2. 深沉低频重击（135Hz -> 28Hz）：赋予火炮重量感
            float subFreq = 28f + 108f * Mathf.Exp(-t * 16f);
            subPhase += Math.Tau * subFreq / SynthSampleRate;
            float subEnv = Mathf.Clamp(t / 0.004f, 0f, 1f) * Mathf.Exp(-t * 8.5f);
            float subBoom = subEnv * (float)Math.Sin(subPhase) * 1.05f;

            // 3. 中低频胸腔冲击（210Hz -> 62Hz）
            float midFreq = 62f + 150f * Mathf.Exp(-t * 24f);
            midPhase += Math.Tau * midFreq / SynthSampleRate;
            float midPunch = Mathf.Exp(-t * 18f) * (float)Math.Sin(midPhase) * 0.45f;

            // 4. 滚滚低通爆炸轰鸣与碎石飞溅尾音
            float rumbleNoise = DeterministicNoise(i, 257);
            rumbleLp = Mathf.Lerp(rumbleLp, rumbleNoise, 0.14f);
            float roarEnv = Mathf.Clamp(t / 0.015f, 0f, 1f) * Mathf.Exp(-t * 5.2f);
            float roar = roarEnv * rumbleLp * 0.92f;

            // 碎石破片余响（延迟 45ms 后随机颗粒爆裂）
            float debris = 0f;
            if (t > 0.045f)
            {
                float grit = DeterministicNoise(i, 313);
                float gate = grit > 0.72f ? (grit - 0.72f) * 2.2f : 0f;
                debris = Mathf.Exp(-(t - 0.045f) * 7.5f) * gate * 0.35f;
            }

            float mixed = snap + subBoom + midPunch + roar + debris;
            return MathF.Tanh(mixed * 1.25f) * 0.72f;
        });
    }

    private static AudioStreamWav BuildArtilleryHitCrunchClip()
    {
        double punchPhase = 0.0;

        return SynthesizePcmClip(0.14f, (i, t) =>
        {
            float freq = 95f + 260f * Mathf.Exp(-t * 42f);
            punchPhase += Math.Tau * freq / SynthSampleRate;

            float body = Mathf.Exp(-t * 28f) * (float)Math.Sin(punchPhase) * 0.65f;
            float crunch = Mathf.Exp(-t * 62f) * DeterministicNoise(i, 389) * 0.55f;
            float metallicTick = Mathf.Exp(-t * 90f) * SineWave(1240, t) * 0.25f;
            return MathF.Tanh((body + crunch + metallicTick) * 1.2f) * 0.58f;
        });
    }

    private static AudioStreamWav BuildChargerWindupClip()
    {
        double growlPhase = 0.0;
        double alertPhase = 0.0;
        float snortLp = 0f;

        return SynthesizePcmClip(0.38f, (i, t) =>
        {
            float progress = Mathf.Clamp(t / 0.38f, 0f, 1f);
            float env = Mathf.Clamp(t / 0.03f, 0f, 1f) * Mathf.Exp(-Mathf.Max(0f, t - 0.24f) * 11f);

            // 兽性蓄力低吼（频率爬升增强压迫感）
            float growlFreq = 78f + progress * 92f;
            growlPhase += Math.Tau * growlFreq / SynthSampleRate;
            float growl = ((float)Math.Sin(growlPhase) * 0.65f + (float)Math.Sin(growlPhase * 2.02) * 0.32f) * 0.55f;

            // 粗重喘息喷气噪声
            float rawNoise = DeterministicNoise(i, 419);
            snortLp = Mathf.Lerp(snortLp, rawNoise, 0.16f);
            float snort = snortLp * (0.28f + progress * 0.30f);

            // 清晰的上升预警短音，提醒玩家立刻转向躲避
            float alertFreq = 460f + progress * 420f;
            alertPhase += Math.Tau * alertFreq / SynthSampleRate;
            float alertGate = (t > 0.04f && t < 0.14f) || (t > 0.19f && t < 0.32f) ? 1f : 0f;
            float alertBeep = alertGate * (float)Math.Sin(alertPhase) * 0.24f;

            return MathF.Tanh((env * (growl + snort) + alertBeep) * 1.2f) * 0.52f;
        });
    }

    private static AudioStreamWav BuildChargerDashClip()
    {
        double rushPhase = 0.0;
        float whooshLp = 0f;

        return SynthesizePcmClip(0.28f, (i, t) =>
        {
            float freq = 54f + 145f * Mathf.Exp(-t * 16f);
            rushPhase += Math.Tau * freq / SynthSampleRate;

            float stomp = Mathf.Exp(-t * 14f) * (float)Math.Sin(rushPhase) * 0.85f;
            float rawNoise = DeterministicNoise(i, 463);
            whooshLp = Mathf.Lerp(whooshLp, rawNoise, 0.26f);
            float whooshEnv = Mathf.Clamp(t / 0.015f, 0f, 1f) * Mathf.Exp(-t * 9.5f);
            float whoosh = whooshEnv * (whooshLp * 0.65f + (rawNoise - whooshLp) * 0.48f);

            return MathF.Tanh((stomp + whoosh) * 1.25f) * 0.62f;
        });
    }

    private static AudioStreamWav BuildChargerWallSlamClip()
    {
        double subPhase = 0.0;
        float gritLp = 0f;

        return SynthesizePcmClip(0.26f, (i, t) =>
        {
            float subFreq = 32f + 92f * Mathf.Exp(-t * 22f);
            subPhase += Math.Tau * subFreq / SynthSampleRate;

            float thud = Mathf.Exp(-t * 15f) * (float)Math.Sin(subPhase) * 0.95f;
            float rawNoise = DeterministicNoise(i, 509);
            gritLp = Mathf.Lerp(gritLp, rawNoise, 0.20f);
            float rockCrunch = Mathf.Exp(-t * 26f) * gritLp * 0.72f;

            return MathF.Tanh((thud + rockCrunch) * 1.25f) * 0.65f;
        });
    }
}
