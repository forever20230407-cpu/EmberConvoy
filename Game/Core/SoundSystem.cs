using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace ConvoyArena.Core;

public partial class SoundSystem : Node2D
{
    private const int VoiceCount = 8, Rate = 22050;
    private readonly AudioStreamPlayer2D[] _voices = new AudioStreamPlayer2D[VoiceCount];
    private readonly double[] _voiceTimes = new double[VoiceCount];
    private AudioStreamPlayer _uiVoice = null!;
    private readonly List<AudioStream> _ramLight = new(), _ramHeavy = new(), _splat = new(), _shockwave = new();
    private AudioStreamWav? _mechSwitch, _dockLatch, _railSlide, _conveyorReroll, _dismantle, _fusionWeld, _errorBuzz, _launchIgnition, _waveClear;
    private double _clock, _lastRam = -10.0, _lastSplat = -10.0, _lastShock = -10.0;

    public bool Muted { get; set; }

    public void Initialize()
    {
        for (int i = 0; i < VoiceCount; i++)
        {
            var p = new AudioStreamPlayer2D { Name = $"Voice_{i}", MaxDistance = 1800f, Attenuation = 0.45f, MaxPolyphony = 1 };
            AddChild(p); _voices[i] = p; _voiceTimes[i] = -100.0;
        }
        AddChild(_uiVoice = new() { Name = "UiVoice", MaxPolyphony = 4 });
        LoadPool(_ramLight, "ram_launch_01", "ram_launch_02", "ram_launch_03", "ram_launch_04");
        LoadPool(_ramHeavy, "ram_launch_heavy_01", "ram_launch_heavy_02", "ram_launch_heavy_03");
        LoadPool(_splat, "ram_kill_splat_01", "ram_kill_splat_02");
        LoadPool(_shockwave, "shockwave_launch_01", "shockwave_launch_02");
        BuildUiClips();
    }

    public override void _Process(double delta) => _clock += delta;

    public void PlayRamHit(Vector2 pos, bool heavy, bool fatal)
    {
        if (Muted || _clock - _lastRam < 0.055) return;
        _lastRam = _clock;
        var pool = heavy && _ramHeavy.Count > 0 ? _ramHeavy : _ramLight;
        if (pool.Count > 0) PlayWorld(pool[(int)(GD.Randi() % (uint)pool.Count)], pos, heavy ? -4f : -7f, (float)GD.RandRange(0.92, 1.12));
        if (fatal && _splat.Count > 0 && _clock - _lastSplat >= 0.08)
        {
            _lastSplat = _clock;
            PlayWorld(_splat[(int)(GD.Randi() % (uint)_splat.Count)], pos, -8f, (float)GD.RandRange(0.95, 1.15));
        }
    }

    public void PlayShockwave(Vector2 pos)
    {
        if (Muted || _shockwave.Count == 0 || _clock - _lastShock < 0.12) return;
        _lastShock = _clock;
        PlayWorld(_shockwave[(int)(GD.Randi() % (uint)_shockwave.Count)], pos, -4f, (float)GD.RandRange(0.94, 1.08));
    }

    public void PlayMechSwitch() => PlayUi(_mechSwitch, -6f, (float)GD.RandRange(0.95, 1.07));
    public void PlayDockLatch() => PlayUi(_dockLatch, -3.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayRailSlide() => PlayUi(_railSlide, -5f, (float)GD.RandRange(0.96, 1.06));
    public void PlayConveyorReroll() => PlayUi(_conveyorReroll, -4.5f, (float)GD.RandRange(0.95, 1.04));
    public void PlayDismantle() => PlayUi(_dismantle, -4.5f, (float)GD.RandRange(0.94, 1.06));
    public void PlayFusionWeld() => PlayUi(_fusionWeld, -2.0f, 1.0f);
    public void PlayErrorBuzz() => PlayUi(_errorBuzz, -6f, (float)GD.RandRange(0.96, 1.03));
    public void PlayLaunchIgnition() => PlayUi(_launchIgnition, -2.5f, 1.0f);
    public void PlayWaveClear() => PlayUi(_waveClear, -4f, 1.0f);

    private void PlayUi(AudioStreamWav? clip, float db, float pitch)
    {
        if (Muted || clip == null) return;
        _uiVoice.Stream = clip; _uiVoice.VolumeDb = db; _uiVoice.PitchScale = pitch; _uiVoice.Play();
    }

    private void PlayWorld(AudioStream clip, Vector2 pos, float db, float pitch)
    {
        int slot = 0; double oldest = double.MaxValue;
        for (int i = 0; i < VoiceCount; i++)
        {
            if (!_voices[i].Playing) { slot = i; break; }
            if (_voiceTimes[i] < oldest) { oldest = _voiceTimes[i]; slot = i; }
        }
        var v = _voices[slot];
        v.GlobalPosition = pos; v.Stream = clip; v.VolumeDb = db; v.PitchScale = pitch; v.Play();
        _voiceTimes[slot] = _clock;
    }

    private static void LoadPool(List<AudioStream> target, params string[] names)
    {
        foreach (var name in names) if (LoadWavSafe($"res://Assets/Audio/Sfx/{name}.wav") is { } c) target.Add(c);
    }

    private static AudioStream? LoadWavSafe(string resPath)
    {
        if (ResourceLoader.Exists(resPath) && ResourceLoader.Load<AudioStream>(resPath) is { } res) return res;
        string abs = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(abs)) return null;
        try { return ParsePcmWav(File.ReadAllBytes(abs)); } catch { return null; }
    }

    private static AudioStreamWav? ParsePcmWav(byte[] b)
    {
        if (b.Length < 44) return null;
        int ch = BitConverter.ToInt16(b, 22), sr = BitConverter.ToInt32(b, 24), bps = BitConverter.ToInt16(b, 34);
        for (int off = 12; off + 8 <= b.Length;)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, off, 4);
            int sz = BitConverter.ToInt32(b, off + 4); off += 8;
            if (id == "data" && off + sz <= b.Length)
            {
                byte[] pcm = new byte[sz]; Buffer.BlockCopy(b, off, pcm, 0, sz);
                return new() { Format = bps == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits, MixRate = sr, Stereo = ch >= 2, Data = pcm };
            }
            off += sz + (sz & 1);
        }
        return null;
    }

    private static float Sin(double f, float t) => (float)Math.Sin(Math.Tau * f * t);
    private static float Noise(int i, uint seed) { uint x = (uint)i * 374761393u + seed * 668265263u; x = (x ^ (x >> 13)) * 1274126177u; return ((x ^ (x >> 16)) & 0xFFFF) / 32767.5f - 1f; }

    private static AudioStreamWav Synth(float dur, Func<int, float, float> fn)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(Rate * dur));
        byte[] data = new byte[n * 2];
        for (int i = 0; i < n; i++) { short s = (short)Mathf.Clamp(fn(i, (float)i / Rate) * 32767f, -32767f, 32767f); data[i * 2] = (byte)(s & 0xFF); data[i * 2 + 1] = (byte)((s >> 8) & 0xFF); }
        return new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
    }

    private void BuildUiClips()
    {
        _mechSwitch = Synth(0.065f, (i, t) => (Mathf.Exp(-t * 145f) * (Noise(i, 11) * 0.55f + Sin(1680, t) * 0.45f) + Mathf.Exp(-t * 48f) * Sin(420 - t * 1800, t) * 0.35f) * 0.42f);
        float hissLp = 0f;
        _dockLatch = Synth(0.21f, (i, t) =>
        {
            float thud = Mathf.Exp(-t * 36f) * Sin(165 - t * 280, t) * 0.72f;
            float ring = Mathf.Exp(-t * 24f) * (Sin(680, t) * 0.30f + Sin(1140, t) * 0.22f + Sin(2260, t) * 0.14f);
            float t2 = t - 0.068f, raw = Noise(i, 37);
            float snap = t2 > 0f ? Mathf.Exp(-t2 * 95f) * (Sin(1420, t2) * 0.45f + Noise(i, 23) * 0.40f) : 0f;
            hissLp = Mathf.Lerp(hissLp, raw, 0.22f);
            return (thud + ring + snap + (t > 0.045f ? Mathf.Exp(-(t - 0.045f) * 26f) * (raw - hissLp) * 0.32f : 0f)) * 0.46f;
        });
        _railSlide = Synth(0.14f, (i, t) =>
        {
            float slide = Mathf.Clamp(t / 0.02f, 0f, 1f) * Mathf.Exp(-t * 22f) * (Noise(i, 41) * 0.24f + Sin(310 + t * 1400, t) * 0.25f), td = t - 0.075f;
            return (slide + (td > 0f ? Mathf.Exp(-td * 85f) * (Sin(890, td) * 0.55f + Sin(240, td) * 0.45f) : 0f)) * 0.42f;
        });
        _conveyorReroll = Synth(0.23f, (i, t) =>
        {
            float v = Mathf.Sin(Mathf.Clamp(t / 0.23f, 0f, 1f) * Mathf.Pi) * (Sin(120 + t * 380, t) * 0.24f + Noise(i, 53) * 0.08f);
            for (int b = 0; b < 4; b++)
                if (t - (0.03f + b * 0.042f) is > 0f and < 0.04f and var tb)
                    v += Mathf.Exp(-tb * 110f) * (Sin(720 + b * 120, tb) * 0.36f + Noise(i, (uint)(60 + b)) * 0.22f);
            return v * 0.44f;
        });
        _dismantle = Synth(0.20f, (i, t) =>
        {
            float t2 = t - 0.055f, c2 = t2 > 0f ? Mathf.Exp(-t2 * 24f) * (Sin(980, t2) * 0.36f + Sin(1760, t2) * 0.22f) : 0f;
            return (Mathf.Exp(-t * 32f) * Noise(i, 71) * 0.34f + Mathf.Exp(-t * 28f) * Sin(1320, t) * 0.32f + c2) * 0.44f;
        });
        float[] weldChord = { 329.63f, 440f, 554.37f, 659.25f, 880f }, clearFreqs = { 392f, 493.88f, 587.33f, 783.99f };
        _fusionWeld = Synth(0.52f, (i, t) =>
        {
            float wEnv = t < 0.19f ? Mathf.Sin(t / 0.19f * Mathf.Pi) : 0f;
            float v = wEnv * (Noise(i, 89) * (Mathf.Sin(t * 210f) > 0.2f ? 0.52f : 0.18f) + Sin(220 + t * 1900, t) * 0.28f);
            if (t - 0.14f is > 0f and var tL)
            {
                float harm = 0f;
                for (int c = 0; c < weldChord.Length; c++) if (tL - c * 0.025f is > 0f and var dt) harm += Sin(weldChord[c], dt) * 0.16f;
                v += Mathf.Exp(-tL * 28f) * Sin(140 - tL * 180, tL) * 0.65f + harm * Mathf.Clamp(tL / 0.02f, 0f, 1f) * Mathf.Exp(-tL * 4.5f);
            }
            return v * 0.45f;
        });
        _errorBuzz = Synth(0.16f, (_, t) => (t < 0.065f || (t > 0.085f && t < 0.15f) ? 1f : 0f) * (Sin(135, t) * 0.65f + Sin(202, t) * 0.35f) * 0.34f);
        double phase = 0.0;
        _launchIgnition = Synth(0.36f, (i, t) =>
        {
            phase += Math.Tau * (75f + 165f * (1f - Mathf.Exp(-t * 6.5f))) / Rate;
            float latch = Mathf.Exp(-t * 45f) * (Sin(920, t) * 0.35f + Noise(i, 97) * 0.35f);
            float eng = Mathf.Clamp(t / 0.04f, 0f, 1f) * Mathf.Exp(-t * 4.2f) * ((float)Math.Sin(phase) * 0.55f + (float)Math.Sin(phase * 2.0) * 0.25f + Noise(i, 103) * 0.18f);
            return (latch + eng) * 0.50f;
        });
        int clearN = Mathf.RoundToInt(Rate * 0.34f);
        _waveClear = Synth(0.34f, (i, t) =>
        {
            float u = (float)i / clearN, sum = 0f;
            for (int f = 0; f < clearFreqs.Length; f++) if (t - f * 0.045f is >= 0f and var dt) sum += Sin(clearFreqs[f], dt);
            return sum * 0.06f * Mathf.Clamp(u / 0.08f, 0f, 1f) * Mathf.Pow(1f - u, 1.4f);
        });
    }
}
