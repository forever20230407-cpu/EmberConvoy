using System.Collections.Generic;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Core;

public enum SoundCue
{
    LightGun, HeavyGun, Cannon, Missile, Energy, Electric,
    ManualCannon, ManualGatling, ManualMissile, ManualNova, NitroBoost,
    HeavyImpact, LargeExplosion, MainTractorDestroyed, ChargerWindup, ChargerDash, ChargerWallSlam,
    BossCannon, BossSiren, BossFatalHit, BossGiantExplosion, BossDefeated,
    WaveClear, ShopBuy, ShopSell, ShopFuse, ShopRefresh, UiInteract, UiError
}

public partial class SoundSystem : Node2D
{
    private const ulong AutoFireGapMs = 160;
    private readonly Dictionary<SoundCue, Clip> _clips = new();
    private readonly AudioStreamPlayer2D[] _combatPlayers = new AudioStreamPlayer2D[8];
    private readonly AudioStreamPlayer2D[] _autoPlayers = new AudioStreamPlayer2D[2];
    private AudioStreamPlayer _uiPlayer = null!;
    private AudioStreamPlayer _musicPlayer = null!;
    private ulong _nextAutoFireAt;
    private bool _muted;

    private sealed record Clip(AudioStream Stream, float VolumeDb, ulong IntervalMs)
    {
        public ulong NextPlayAt { get; set; }
    }

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            GameSettings.Muted = value;
            if (!value)
            {
                return;
            }

            foreach (AudioStreamPlayer2D player in _combatPlayers)
                player.Stop();
            foreach (AudioStreamPlayer2D player in _autoPlayers)
                player.Stop();
            _uiPlayer.Stop();
        }
    }

    public void Initialize()
    {
        CreateCombatPlayers(_combatPlayers);
        CreateCombatPlayers(_autoPlayers);
        _uiPlayer = new AudioStreamPlayer { Name = "UiPlayer", Bus = "UI" };
        AddChild(_uiPlayer);
        _musicPlayer = new AudioStreamPlayer
        {
            Name = "MusicPlayer",
            Bus = "Music",
            Stream = GD.Load<AudioStreamMP3>("res://Sound/Under_the_Siege_Engine.mp3"),
            VolumeDb = -16f
        };
        AddChild(_musicPlayer);

        Load(SoundCue.LightGun, "machine_gun_fire_01", -22f, 520);
        Load(SoundCue.HeavyGun, "gatling_fire_01", -21f, 600);
        Load(SoundCue.Cannon, "mortar_launch", -21f, 700);
        Load(SoundCue.Missile, "missile_launch", -21f, 720);
        Load(SoundCue.Energy, "energy_beam", -24f, 620);
        Load(SoundCue.Electric, "electric_arc", -24f, 620);

        Load(SoundCue.ManualCannon, "cannon_fire_01", -2f, 60);
        Load(SoundCue.ManualGatling, "gatling_fire_01", -5f, 60);
        Load(SoundCue.ManualMissile, "missile_launch", -5f, 60);
        Load(SoundCue.ManualNova, "shockwave_launch_01", -4f, 60);
        Load(SoundCue.NitroBoost, "nitro_boost", -6f, 260);
        Load(SoundCue.HeavyImpact, "ram_launch_heavy_01", -5f, 240);
        Load(SoundCue.LargeExplosion, "artillery_explosion", -3f, 180);
        Load(SoundCue.MainTractorDestroyed, "shockwave_launch_01", -4f);
        Load(SoundCue.ChargerWindup, "charger_windup", -3.5f, 240);
        Load(SoundCue.ChargerDash, "charger_dash", -3f, 200);
        Load(SoundCue.ChargerWallSlam, "charger_wall_slam", -5f, 220);
        Load(SoundCue.BossCannon, "mortar_launch", -8f, 400);
        Load(SoundCue.BossSiren, "boss_siren", -8f);
        Load(SoundCue.BossFatalHit, "boss_fatal_hit", -2f);
        Load(SoundCue.BossGiantExplosion, "boss_giant_explosion", -1f);
        Load(SoundCue.BossDefeated, "boss_defeated", -3.5f);

        Load(SoundCue.WaveClear, "wave_clear", -4f);
        Load(SoundCue.ShopBuy, "shop_buy", -3.5f);
        Load(SoundCue.ShopSell, "shop_sell", -4.5f);
        Load(SoundCue.ShopFuse, "shop_fuse", -3f);
        Load(SoundCue.ShopRefresh, "shop_refresh", -4.5f);
        Load(SoundCue.UiInteract, "ui_interact", -6f, 80);
        Load(SoundCue.UiError, "ui_error", -6f, 150);
    }

    public void PlayBossMusic()
    {
        if (!_musicPlayer.Playing)
            _musicPlayer.Play();
    }

    public void StopBossMusic()
    {
        _musicPlayer.Stop();
        _musicPlayer.StreamPaused = false;
    }

    public void SetMusicPaused(bool paused) => _musicPlayer.StreamPaused = paused;

    // 战斗余响随遮光退去，不动全局音量，也不影响结算声和后续装配音效。
    public void FadeOutCombat()
    {
        void Fade(AudioStreamPlayer2D[] players)
        {
            foreach (var player in players)
            {
                if (!player.Playing) continue;
                var tween = player.CreateTween();
                tween.TweenProperty(player, "volume_db", -60f, .36).SetTrans(Tween.TransitionType.Quad);
                tween.TweenCallback(Callable.From(player.Stop));
            }
        }
        Fade(_autoPlayers);
        Fade(_combatPlayers);
    }

    public void Play(SoundCue cue)
    {
        ulong now = Time.GetTicksMsec();
        Clip clip = _clips[cue];
        if (Muted || now < clip.NextPlayAt)
            return;

        _uiPlayer.Stream = clip.Stream;
        _uiPlayer.VolumeDb = clip.VolumeDb;
        _uiPlayer.Play();
        clip.NextPlayAt = now + clip.IntervalMs;
    }

    public void Play(SoundCue cue, Vector2 position) =>
        PlayWorld(cue, position, _combatPlayers, Time.GetTicksMsec());

    public void PlayAutoWeapon(Vector2 position, WeaponPattern weapon)
    {
        ulong now = Time.GetTicksMsec();
        if (now < _nextAutoFireAt)
            return;

        SoundCue cue = weapon switch
        {
            WeaponPattern.TwinMachineGun => SoundCue.LightGun,
            WeaponPattern.GatlingFan => SoundCue.HeavyGun,
            WeaponPattern.LaserMissile => SoundCue.Missile,
            WeaponPattern.ArcZap or WeaponPattern.EmpPulse or WeaponPattern.InductionCoil => SoundCue.Electric,
            WeaponPattern.PlasmaOverload or WeaponPattern.MedicBeam or WeaponPattern.BurnBeam
                or WeaponPattern.PrismChain => SoundCue.Energy,
            _ => SoundCue.Cannon
        };

        if (PlayWorld(cue, position, _autoPlayers, now))
            _nextAutoFireAt = now + AutoFireGapMs;
    }

    private bool PlayWorld(SoundCue cue, Vector2 position, AudioStreamPlayer2D[] players, ulong now)
    {
        Clip clip = _clips[cue];
        if (Muted || now < clip.NextPlayAt)
            return false;

        // 自动炮台使用独立的少量播放器，高频开火不会占用主炮和预警的播放空间。
        foreach (AudioStreamPlayer2D player in players)
        {
            if (player.Playing)
                continue;

            player.GlobalPosition = position;
            player.Stream = clip.Stream;
            player.VolumeDb = clip.VolumeDb;
            player.Play();
            clip.NextPlayAt = now + clip.IntervalMs;
            return true;
        }

        return false;
    }

    private void Load(SoundCue cue, string fileName, float volumeDb, ulong intervalMs = 0)
    {
        var stream = GD.Load<AudioStream>($"res://Assets/Audio/Sfx/{fileName}.wav");
        _clips.Add(cue, new Clip(stream, volumeDb, intervalMs));
    }

    private void CreateCombatPlayers(AudioStreamPlayer2D[] players)
    {
        for (int i = 0; i < players.Length; i++)
        {
            var player = new AudioStreamPlayer2D
            {
                Bus = "Combat",
                MaxDistance = 1800f,
                Attenuation = 0.45f,
                PanningStrength = 0.55f
            };
            AddChild(player);
            players[i] = player;
        }
    }
}
