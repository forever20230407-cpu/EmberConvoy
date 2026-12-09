using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// 音频系统：管理场景撞击音效的声道池，并程序化合成商店与 UI 机械音效。
/// </summary>
public partial class SoundSystem : Node2D
{
    private const int WorldVoiceCount = 8;
    private const int SynthSampleRate = 22050;

    private readonly AudioStreamPlayer2D[] _worldVoices = new AudioStreamPlayer2D[WorldVoiceCount];
    private readonly double[] _voiceStartTimes = new double[WorldVoiceCount];
    private AudioStreamPlayer _uiVoice = null!;

    private readonly List<AudioStream> _ramLightClips = new();
    private readonly List<AudioStream> _ramHeavyClips = new();
    private readonly List<AudioStream> _splatClips = new();
    private readonly List<AudioStream> _shockwaveClips = new();

    private AudioStreamWav? _mechSwitchClip;
    private AudioStreamWav? _dockLatchClip;
    private AudioStreamWav? _railSlideClip;
    private AudioStreamWav? _conveyorRerollClip;
    private AudioStreamWav? _dismantleClip;
    private AudioStreamWav? _fusionWeldClip;
    private AudioStreamWav? _errorBuzzClip;
    private AudioStreamWav? _launchIgnitionClip;
    private AudioStreamWav? _waveClearClip;

    private double _elapsedSeconds;
    private double _lastRamTime = -10.0;
    private double _lastSplatTime = -10.0;
    private double _lastShockwaveTime = -10.0;

    public bool Muted { get; set; }

    /// <summary>
    /// 创建声道节点、加载磁盘 WAV 素材并预合成所有 UI 音效。
    /// </summary>
    public void Initialize()
    {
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

        _uiVoice = new AudioStreamPlayer
        {
            Name = "UiVoice",
            MaxPolyphony = 4
        };
        AddChild(_uiVoice);

        LoadAudioPool(_ramLightClips, "ram_launch_01", "ram_launch_02", "ram_launch_03", "ram_launch_04");
        LoadAudioPool(_ramHeavyClips, "ram_launch_heavy_01", "ram_launch_heavy_02", "ram_launch_heavy_03");
        LoadAudioPool(_splatClips, "ram_kill_splat_01", "ram_kill_splat_02");
        LoadAudioPool(_shockwaveClips, "shockwave_launch_01", "shockwave_launch_02");

        BuildAllUiClips();
    }

    public override void _Process(double delta)
    {
        _elapsedSeconds += delta;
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

    public void PlayMechSwitch() => PlayUiClip(_mechSwitchClip, -6f, (float)GD.RandRange(0.95, 1.07));
    public void PlayDockLatch() => PlayUiClip(_dockLatchClip, -3.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayRailSlide() => PlayUiClip(_railSlideClip, -5f, (float)GD.RandRange(0.96, 1.06));
    public void PlayConveyorReroll() => PlayUiClip(_conveyorRerollClip, -4.5f, (float)GD.RandRange(0.95, 1.04));
    public void PlayDismantle() => PlayUiClip(_dismantleClip, -4.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayFusionWeld() => PlayUiClip(_fusionWeldClip, -2.0f, 1.0f);
    public void PlayErrorBuzz() => PlayUiClip(_errorBuzzClip, -6f, (float)GD.RandRange(0.96, 1.03));
    public void PlayLaunchIgnition() => PlayUiClip(_launchIgnitionClip, -2.5f, 1.0f);
    public void PlayWaveClear() => PlayUiClip(_waveClearClip, -4f, 1.0f);

    private static AudioStream PickRandomClip(List<AudioStream> pool)
    {
        int index = (int)(GD.Randi() % (uint)pool.Count);
        return pool[index];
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
        // 优先寻找空闲声道；若全部占用则抢占最早触发的一路。
        int selectedSlot = 0;
        double oldestStartTime = double.MaxValue;

        for (int i = 0; i < WorldVoiceCount; i++)
        {
            if (!_worldVoices[i].Playing)
            {
                selectedSlot = i;
                break;
            }

            if (_voiceStartTimes[i] < oldestStartTime)
            {
                oldestStartTime = _voiceStartTimes[i];
                selectedSlot = i;
            }
        }

        AudioStreamPlayer2D voice = _worldVoices[selectedSlot];
        voice.GlobalPosition = position;
        voice.Stream = clip;
        voice.VolumeDb = volumeDb;
        voice.PitchScale = pitchScale;
        voice.Play();

        _voiceStartTimes[selectedSlot] = _elapsedSeconds;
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
        double phase = 0.0;

        return SynthesizePcmClip(0.36f, (i, t) =>
        {
            float instantFreq = 75f + 165f * (1f - Mathf.Exp(-t * 6.5f));
            phase += Math.Tau * instantFreq / SynthSampleRate;

            float latch = Mathf.Exp(-t * 45f) * (SineWave(920, t) * 0.35f + DeterministicNoise(i, 97) * 0.35f);
            float engineEnvelope = Mathf.Clamp(t / 0.04f, 0f, 1f) * Mathf.Exp(-t * 4.2f);
            float engineBody = (float)Math.Sin(phase) * 0.55f
                + (float)Math.Sin(phase * 2.0) * 0.25f
                + DeterministicNoise(i, 103) * 0.18f;

            return (latch + engineEnvelope * engineBody) * 0.50f;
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
}
