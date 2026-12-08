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

    private AudioStreamWav? _uiClickClip;
    private AudioStreamWav? _mergeClip;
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
            MaxPolyphony = 2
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

        _uiClickClip = BuildToneClip(520f, 760f, 0.08f, 0.25f);
        _mergeClip = BuildChordClip(new[] { 440f, 554.37f, 659.25f, 880f }, 0.34f, 0.28f);
        _waveClearClip = BuildChordClip(new[] { 392f, 493.88f, 587.33f }, 0.30f, 0.25f);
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

    public void PlayUiClick()
    {
        if (Muted || _uiClickClip == null) return;
        _uiVoice.Stream = _uiClickClip;
        _uiVoice.VolumeDb = -6f;
        _uiVoice.PitchScale = (float)GD.RandRange(0.96, 1.06);
        _uiVoice.Play();
    }

    public void PlayMergeFanfare()
    {
        if (Muted || _mergeClip == null) return;
        _uiVoice.Stream = _mergeClip;
        _uiVoice.VolumeDb = -3f;
        _uiVoice.PitchScale = 1.0f;
        _uiVoice.Play();
    }

    public void PlayWaveClear()
    {
        if (Muted || _waveClearClip == null) return;
        _uiVoice.Stream = _waveClearClip;
        _uiVoice.VolumeDb = -4f;
        _uiVoice.PitchScale = 1.0f;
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

    private static AudioStreamWav BuildToneClip(float f0, float f1, float duration, float amp)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
        byte[] data = new byte[samples * 2];
        double phase = 0.0;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / samples;
            float env = Mathf.Sin(t * Mathf.Pi) * (1f - t * 0.4f);
            float freq = Mathf.Lerp(f0, f1, t);
            phase += Math.Tau * freq / rate;
            short s = (short)Mathf.Clamp((float)(Math.Sin(phase) * amp * env * 32767f), -32767f, 32767f);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = false,
            Data = data
        };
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

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = false,
            Data = data
        };
    }
}
