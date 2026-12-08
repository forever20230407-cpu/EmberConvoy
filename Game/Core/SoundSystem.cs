using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// Lightweight pooled SFX player for ram impacts, shockwaves, and shop actions.
/// Includes a direct PCM WAV loader fallback so audio plays immediately before editor re-import.
/// </summary>
public partial class SoundSystem : Node2D
{
    private const int VoiceCount = 8;
    private readonly AudioStreamPlayer2D[] _voices = new AudioStreamPlayer2D[VoiceCount];
    private readonly double[] _voiceTimes = new double[VoiceCount];
    private AudioStreamPlayer _uiVoice = null!;

    private readonly List<AudioStream> _ramLight = new();
    private readonly List<AudioStream> _ramHeavy = new();
    private readonly List<AudioStream> _splat = new();
    private readonly List<AudioStream> _shockwave = new();

    private AudioStreamWav? _mechSwitchClip;
    private AudioStreamWav? _dockLatchClip;
    private AudioStreamWav? _railSlideClip;
    private AudioStreamWav? _conveyorRerollClip;
    private AudioStreamWav? _dismantleClip;
    private AudioStreamWav? _fusionWeldClip;
    private AudioStreamWav? _errorBuzzClip;
    private AudioStreamWav? _launchIgnitionClip;
    private AudioStreamWav? _waveClearClip;

    private double _clock;
    private double _lastRamTime = -10.0;
    private double _lastSplatTime = -10.0;
    private double _lastShockTime = -10.0;

    public bool Muted { get; set; }

    public void Initialize()
    {
        for (int i = 0; i < VoiceCount; i++)
        {
            var p = new AudioStreamPlayer2D
            {
                Name = $"Voice_{i}",
                MaxDistance = 1800f,
                Attenuation = 0.45f,
                MaxPolyphony = 1
            };
            AddChild(p);
            _voices[i] = p;
            _voiceTimes[i] = -100.0;
        }

        _uiVoice = new AudioStreamPlayer
        {
            Name = "UiVoice",
            MaxPolyphony = 4
        };
        AddChild(_uiVoice);

        LoadPool(_ramLight,
            "res://Assets/Audio/Sfx/ram_launch_01.wav",
            "res://Assets/Audio/Sfx/ram_launch_02.wav",
            "res://Assets/Audio/Sfx/ram_launch_03.wav",
            "res://Assets/Audio/Sfx/ram_launch_04.wav");

        LoadPool(_ramHeavy,
            "res://Assets/Audio/Sfx/ram_launch_heavy_01.wav",
            "res://Assets/Audio/Sfx/ram_launch_heavy_02.wav",
            "res://Assets/Audio/Sfx/ram_launch_heavy_03.wav");

        LoadPool(_splat,
            "res://Assets/Audio/Sfx/ram_kill_splat_01.wav",
            "res://Assets/Audio/Sfx/ram_kill_splat_02.wav");

        LoadPool(_shockwave,
            "res://Assets/Audio/Sfx/shockwave_launch_01.wav",
            "res://Assets/Audio/Sfx/shockwave_launch_02.wav");

        _mechSwitchClip = BuildMechSwitchClip();
        _dockLatchClip = BuildDockLatchClip();
        _railSlideClip = BuildRailSlideClip();
        _conveyorRerollClip = BuildConveyorRerollClip();
        _dismantleClip = BuildDismantleClip();
        _fusionWeldClip = BuildFusionWeldClip();
        _errorBuzzClip = BuildErrorBuzzClip();
        _launchIgnitionClip = BuildLaunchIgnitionClip();
        _waveClearClip = BuildChordClip(new[] { 392f, 493.88f, 587.33f, 783.99f }, 0.34f, 0.24f);
    }

    public override void _Process(double delta)
    {
        _clock += delta;
    }

    public void PlayRamHit(Vector2 pos, bool heavy, bool fatal)
    {
        if (Muted || _clock - _lastRamTime < 0.055) return;
        _lastRamTime = _clock;

        var pool = heavy && _ramHeavy.Count > 0 ? _ramHeavy : _ramLight;
        if (pool.Count > 0)
        {
            PlayWorld(pool[(int)(GD.Randi() % (uint)pool.Count)], pos, heavy ? -4f : -7f, (float)GD.RandRange(0.92, 1.12));
        }

        if (fatal && _splat.Count > 0 && _clock - _lastSplatTime >= 0.08)
        {
            _lastSplatTime = _clock;
            PlayWorld(_splat[(int)(GD.Randi() % (uint)_splat.Count)], pos, -8f, (float)GD.RandRange(0.95, 1.15));
        }
    }

    public void PlayShockwave(Vector2 pos)
    {
        if (Muted || _shockwave.Count == 0 || _clock - _lastShockTime < 0.12) return;
        _lastShockTime = _clock;
        PlayWorld(_shockwave[(int)(GD.Randi() % (uint)_shockwave.Count)], pos, -4f, (float)GD.RandRange(0.94, 1.08));
    }

    public void PlayUiClick() => PlayMechSwitch();

    public void PlayMechSwitch() => PlayUiClip(_mechSwitchClip, -6f, (float)GD.RandRange(0.95, 1.07));
    public void PlayDockLatch() => PlayUiClip(_dockLatchClip, -3.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayRailSlide() => PlayUiClip(_railSlideClip, -5f, (float)GD.RandRange(0.96, 1.06));
    public void PlayConveyorReroll() => PlayUiClip(_conveyorRerollClip, -4.5f, (float)GD.RandRange(0.95, 1.04));
    public void PlayDismantle() => PlayUiClip(_dismantleClip, -4.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayFusionWeld() => PlayUiClip(_fusionWeldClip, -2.0f, 1.0f);
    public void PlayErrorBuzz() => PlayUiClip(_errorBuzzClip, -6f, (float)GD.RandRange(0.96, 1.03));
    public void PlayLaunchIgnition() => PlayUiClip(_launchIgnitionClip, -2.5f, 1.0f);

    public void PlayMergeFanfare() => PlayFusionWeld();

    public void PlayWaveClear() => PlayUiClip(_waveClearClip, -4f, 1.0f);

    private void PlayUiClip(AudioStreamWav? clip, float volumeDb, float pitch)
    {
        if (Muted || clip == null) return;
        _uiVoice.Stream = clip;
        _uiVoice.VolumeDb = volumeDb;
        _uiVoice.PitchScale = pitch;
        _uiVoice.Play();
    }

    private void PlayWorld(AudioStream clip, Vector2 pos, float volumeDb, float pitch)
    {
        int slot = 0;
        double oldest = double.MaxValue;
        for (int i = 0; i < VoiceCount; i++)
        {
            if (!_voices[i].Playing)
            {
                slot = i;
                break;
            }
            if (_voiceTimes[i] < oldest)
            {
                oldest = _voiceTimes[i];
                slot = i;
            }
        }

        var v = _voices[slot];
        v.GlobalPosition = pos;
        v.Stream = clip;
        v.VolumeDb = volumeDb;
        v.PitchScale = pitch;
        v.Play();
        _voiceTimes[slot] = _clock;
    }

    private static void LoadPool(List<AudioStream> target, params string[] paths)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            var clip = LoadWavSafe(paths[i]);
            if (clip != null) target.Add(clip);
        }
    }

    private static AudioStream? LoadWavSafe(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            var res = ResourceLoader.Load<AudioStream>(resPath);
            if (res != null) return res;
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(abs)) return null;
        try
        {
            return ParsePcmWav(File.ReadAllBytes(abs));
        }
        catch
        {
            return null;
        }
    }

    private static AudioStreamWav? ParsePcmWav(byte[] bytes)
    {
        if (bytes.Length < 44) return null;
        int channels = BitConverter.ToInt16(bytes, 22);
        int sampleRate = BitConverter.ToInt32(bytes, 24);
        int bitsPerSample = BitConverter.ToInt16(bytes, 34);

        int offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            string chunkId = System.Text.Encoding.ASCII.GetString(bytes, offset, 4);
            int chunkSize = BitConverter.ToInt32(bytes, offset + 4);
            offset += 8;
            if (chunkId == "data" && offset + chunkSize <= bytes.Length)
            {
                byte[] pcm = new byte[chunkSize];
                Buffer.BlockCopy(bytes, offset, pcm, 0, chunkSize);
                return new AudioStreamWav
                {
                    Format = bitsPerSample == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
                    MixRate = sampleRate,
                    Stereo = channels >= 2,
                    Data = pcm
                };
            }
            offset += chunkSize + (chunkSize & 1);
        }
        return null;
    }

    private static AudioStreamWav WrapPcm16(byte[] data, int rate = 22050)
    {
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = false,
            Data = data
        };
    }

    private static float HashNoise(int index, uint seed)
    {
        uint x = (uint)index * 374761393u + seed * 668265263u;
        x = (x ^ (x >> 13)) * 1274126177u;
        x ^= x >> 16;
        return (x & 0xFFFF) / 32767.5f - 1f;
    }

    private static AudioStreamWav BuildMechSwitchClip()
    {
        const int rate = 22050;
        const float duration = 0.065f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float click = Mathf.Exp(-t * 145f) * (HashNoise(i, 11) * 0.55f + (float)Math.Sin(Math.Tau * 1680.0 * t) * 0.45f);
            float body = Mathf.Exp(-t * 48f) * (float)Math.Sin(Math.Tau * (420.0 - t * 1800.0) * t) * 0.35f;
            float v = (click + body) * 0.42f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildDockLatchClip()
    {
        const int rate = 22050;
        const float duration = 0.21f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        float hissLp = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            // Heavy steel bolt thud at t=0
            float thud = Mathf.Exp(-t * 36f) * (float)Math.Sin(Math.Tau * (165.0 - t * 280.0) * t) * 0.72f;
            // Metallic clang ring (inharmonic steel partials)
            float ring = Mathf.Exp(-t * 24f) * (
                (float)Math.Sin(Math.Tau * 680.0 * t) * 0.30f +
                (float)Math.Sin(Math.Tau * 1140.0 * t) * 0.22f +
                (float)Math.Sin(Math.Tau * 2260.0 * t) * 0.14f);
            // Secondary latch pin snap at t=0.068s + short hydraulic hiss
            float t2 = t - 0.068f;
            float snap = t2 > 0f ? Mathf.Exp(-t2 * 95f) * ((float)Math.Sin(Math.Tau * 1420.0 * t2) * 0.45f + HashNoise(i, 23) * 0.40f) : 0f;
            float rawNoise = HashNoise(i, 37);
            hissLp = Mathf.Lerp(hissLp, rawNoise, 0.22f);
            float hiss = t > 0.045f ? Mathf.Exp(-(t - 0.045f) * 26f) * (rawNoise - hissLp) * 0.32f : 0f;

            float v = (thud + ring + snap + hiss) * 0.46f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildRailSlideClip()
    {
        const int rate = 22050;
        const float duration = 0.14f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float slideEnv = Mathf.Clamp(t / 0.02f, 0f, 1f) * Mathf.Exp(-t * 22f);
            float slide = slideEnv * (HashNoise(i, 41) * 0.24f + (float)Math.Sin(Math.Tau * (310.0 + t * 1400.0) * t) * 0.25f);
            float td = t - 0.075f;
            float detent = td > 0f ? Mathf.Exp(-td * 85f) * ((float)Math.Sin(Math.Tau * 890.0 * td) * 0.55f + (float)Math.Sin(Math.Tau * 240.0 * td) * 0.45f) : 0f;
            float v = (slide + detent) * 0.42f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildConveyorRerollClip()
    {
        const int rate = 22050;
        const float duration = 0.23f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            // Motor whirr ramping up + 4 staggered relay bay drops
            float motor = Mathf.Sin(Mathf.Clamp(t / duration, 0f, 1f) * Mathf.Pi) *
                          ((float)Math.Sin(Math.Tau * (120.0 + t * 380.0) * t) * 0.24f + HashNoise(i, 53) * 0.08f);
            float clacks = 0f;
            for (int b = 0; b < 4; b++)
            {
                float tb = t - (0.03f + b * 0.042f);
                if (tb > 0f && tb < 0.04f)
                {
                    clacks += Mathf.Exp(-tb * 110f) * ((float)Math.Sin(Math.Tau * (720.0 + b * 120.0) * tb) * 0.36f + HashNoise(i, (uint)(60 + b)) * 0.22f);
                }
            }
            float v = (motor + clacks) * 0.44f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildDismantleClip()
    {
        const int rate = 22050;
        const float duration = 0.20f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            // Pneumatic release puff + metallic scrap clink descending
            float release = Mathf.Exp(-t * 32f) * HashNoise(i, 71) * 0.34f;
            float clink1 = Mathf.Exp(-t * 28f) * (float)Math.Sin(Math.Tau * 1320.0 * t) * 0.32f;
            float t2 = t - 0.055f;
            float clink2 = t2 > 0f ? Mathf.Exp(-t2 * 24f) * ((float)Math.Sin(Math.Tau * 980.0 * t2) * 0.36f + (float)Math.Sin(Math.Tau * 1760.0 * t2) * 0.22f) : 0f;
            float v = (release + clink1 + clink2) * 0.44f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildFusionWeldClip()
    {
        const int rate = 22050;
        const float duration = 0.52f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        float[] chord = { 329.63f, 440f, 554.37f, 659.25f, 880f };
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            // Phase 1 (0..0.16s): electrical plasma weld crackle + rising charge
            float weldEnv = t < 0.19f ? Mathf.Sin((t / 0.19f) * Mathf.Pi) : 0f;
            float crackle = weldEnv * (HashNoise(i, 89) * (Mathf.Sin(t * 210f) > 0.2f ? 0.52f : 0.18f));
            float charge = weldEnv * (float)Math.Sin(Math.Tau * (220.0 + t * 1900.0) * t) * 0.28f;

            // Phase 2 (0.14s): heavy press slam + rich metallic harmonic fanfare
            float tLock = t - 0.14f;
            float slam = tLock > 0f ? Mathf.Exp(-tLock * 28f) * (float)Math.Sin(Math.Tau * (140.0 - tLock * 180.0) * tLock) * 0.65f : 0f;
            float harmonic = 0f;
            if (tLock > 0f)
            {
                float hEnv = Mathf.Clamp(tLock / 0.02f, 0f, 1f) * Mathf.Exp(-tLock * 4.5f);
                for (int c = 0; c < chord.Length; c++)
                {
                    float dt = tLock - c * 0.025f;
                    if (dt > 0f)
                    {
                        harmonic += (float)Math.Sin(Math.Tau * chord[c] * dt) * 0.16f;
                    }
                }
                harmonic *= hEnv;
            }

            float v = (crackle + charge + slam + harmonic) * 0.45f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildErrorBuzzClip()
    {
        const int rate = 22050;
        const float duration = 0.16f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float pulse = (t < 0.065f || (t > 0.085f && t < 0.15f)) ? 1f : 0f;
            float wave = (float)(Math.Sin(Math.Tau * 135.0 * t) * 0.65 + Math.Sin(Math.Tau * 202.0 * t) * 0.35);
            float v = pulse * wave * 0.34f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildLaunchIgnitionClip()
    {
        const int rate = 22050;
        const float duration = 0.36f;
        int samples = Mathf.RoundToInt(rate * duration);
        byte[] data = new byte[samples * 2];
        double phase = 0.0;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / rate;
            float latch = Mathf.Exp(-t * 45f) * ((float)Math.Sin(Math.Tau * 920.0 * t) * 0.35f + HashNoise(i, 97) * 0.35f);
            float freq = 75.0f + 165.0f * (1f - Mathf.Exp(-t * 6.5f));
            phase += Math.Tau * freq / rate;
            float engineEnv = Mathf.Clamp(t / 0.04f, 0f, 1f) * Mathf.Exp(-t * 4.2f);
            float engine = engineEnv * ((float)Math.Sin(phase) * 0.55f + (float)Math.Sin(phase * 2.0) * 0.25f + HashNoise(i, 103) * 0.18f);
            float v = (latch + engine) * 0.50f;
            short s = (short)Mathf.Clamp(v * 32767f, -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return WrapPcm16(data, rate);
    }

    private static AudioStreamWav BuildChordClip(float[] freqs, float duration, float amp)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
        byte[] data = new byte[samples * 2];
        float invN = 1f / Mathf.Max(1, freqs.Length);

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float time = (float)i / rate;
            float attack = Mathf.Clamp(t / 0.08f, 0f, 1f);
            float decay = Mathf.Pow(1f - t, 1.4f);
            double sum = 0.0;
            for (int f = 0; f < freqs.Length; f++)
            {
                float delay = f * 0.045f;
                if (time >= delay)
                {
                    sum += Math.Sin(Math.Tau * freqs[f] * (time - delay));
                }
            }

            short s = (short)Mathf.Clamp((float)(sum * invN * amp * attack * decay * 32767f), -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        return WrapPcm16(data, rate);
    }
}
