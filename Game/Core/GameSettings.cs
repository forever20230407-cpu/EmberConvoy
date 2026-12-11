using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// 跨场景共享的基础游戏设置（静音、音乐音量、屏幕震动），用于主菜单与正式游戏场景保持一致。
/// </summary>
public static class GameSettings
{
    private static bool _muted;
    private static float _musicVolume = 0.75f;
    private static bool _shakeEnabled = true;

    public static bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            ApplyAudioBuses();
        }
    }

    public static float MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Mathf.Clamp(value, 0f, 1f);
            ApplyAudioBuses();
        }
    }

    public static bool ShakeEnabled
    {
        get => _shakeEnabled;
        set => _shakeEnabled = value;
    }

    public static void ApplyAudioBuses()
    {
        SetBusMute("Combat", _muted);
        SetBusMute("UI", _muted);
        SetBusMute("Music", _muted || _musicVolume <= 0.001f);

        int musicIdx = AudioServer.GetBusIndex("Music");
        if (musicIdx >= 0)
        {
            float db = _musicVolume <= 0.001f ? -80f : Mathf.LinearToDb(_musicVolume);
            AudioServer.SetBusVolumeDb(musicIdx, db);
        }
    }

    private static void SetBusMute(string busName, bool muted)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx >= 0)
        {
            AudioServer.SetBusMute(idx, muted);
        }
    }
}
