using Godot;

namespace ConvoyArena.Rendering;

/// <summary>
/// 地面持久痕迹图层：以环形缓冲管理车辙印、漂移焦痕与僵尸血渍/焦坑，并随时间渐隐。
/// </summary>
public partial class GroundDecalLayer : Node2D
{
    private struct TrackDecal
    {
        public Vector2 StartPos;
        public Vector2 EndPos;
        public Color Color;
        public float Width;
        public bool Hot;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct SplatDecal
    {
        public Vector2 Position;
        public Color Color;
        public float Radius;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct CraterDecal
    {
        public Vector2 Position;
        public float Radius;
        public float Seed;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private readonly TrackDecal[] _tracks = new TrackDecal[1200];
    private readonly SplatDecal[] _splats = new SplatDecal[360];
    private readonly CraterDecal[] _craters = new CraterDecal[64];
    private readonly CraterDecal[] _bossScorches = new CraterDecal[4];
    private Texture2D _atlas = null!;
    private Texture2D _siegeScorch = null!;
    private int _trackHead;
    private int _splatHead;
    private int _craterHead;
    private int _bossScorchHead;

    public void Initialize()
    {
        ZIndex = -50;
        TextureFilter = TextureFilterEnum.Nearest;
        _atlas = GD.Load<Texture2D>(BattleFxAtlas.Path);
        _siegeScorch = GD.Load<Texture2D>("res://Assets/Sprites/FX/siege_scorch.png");
    }

    public void ClearAll()
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            _tracks[i].Active = false;
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            _splats[i].Active = false;
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            _craters[i].Active = false;
        }

        for (int i = 0; i < _bossScorches.Length; i++)
        {
            _bossScorches[i].Active = false;
        }

        _trackHead = 0;
        _splatHead = 0;
        _craterHead = 0;
        _bossScorchHead = 0;
        QueueRedraw();
    }

    public void AddTireTrack(Vector2 startPos, Vector2 endPos, bool isDrifting, bool isNitroActive)
    {
        Color color;
        if (isNitroActive)
        {
            color = new Color(.10f, .08f, .08f, .39f);
        }
        else if (isDrifting)
        {
            color = new Color(0.09f, 0.08f, 0.07f, 0.50f);
        }
        else
        {
            color = new Color(0.14f, 0.12f, 0.10f, 0.24f);
        }

        _tracks[_trackHead] = new TrackDecal
        {
            StartPos = startPos,
            EndPos = endPos,
            Color = color,
            Width = isDrifting ? 2.9f : 2.2f,
            Hot = isNitroActive,
            Age = 0f,
            MaxAge = isDrifting ? 10f : 6f,
            Active = true
        };

        _trackHead = (_trackHead + 1) % _tracks.Length;
    }

    public void AddSplat(Vector2 position, float radius, Color color, float maxAge = 14f)
    {
        _splats[_splatHead] = new SplatDecal
        {
            Position = position,
            Radius = radius,
            Color = color,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _splatHead = (_splatHead + 1) % _splats.Length;
    }

    /// <summary>
    /// 添加带放射焦痕与短暂余烬炽热的炮击弹坑贴花。
    /// </summary>
    public void AddCrater(Vector2 position, float radius, float maxAge = 18f)
    {
        _craters[_craterHead] = new CraterDecal
        {
            Position = position,
            Radius = radius,
            Seed = GD.Randf() * Mathf.Tau,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _craterHead = (_craterHead + 1) % _craters.Length;
    }

    /// <summary>
    /// 添加首领毁灭后遗留在地面上的巨型焦痕弹坑（含放射焦裂纹与持续余烬炽光）。
    /// </summary>
    public void AddBossScorch(Vector2 position, float radius, float maxAge = 45f)
    {
        _bossScorches[_bossScorchHead] = new CraterDecal
        {
            Position = position,
            Radius = radius,
            Seed = GD.Randf() * Mathf.Tau,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _bossScorchHead = (_bossScorchHead + 1) % _bossScorches.Length;
    }

    public void Step(float deltaTime)
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            if (!_tracks[i].Active)
            {
                continue;
            }

            _tracks[i].Age += deltaTime;
            if (_tracks[i].Age >= _tracks[i].MaxAge)
            {
                _tracks[i].Active = false;
            }
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            if (!_splats[i].Active)
            {
                continue;
            }

            _splats[i].Age += deltaTime;
            if (_splats[i].Age >= _splats[i].MaxAge)
            {
                _splats[i].Active = false;
            }
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            if (!_craters[i].Active)
            {
                continue;
            }

            _craters[i].Age += deltaTime;
            if (_craters[i].Age >= _craters[i].MaxAge)
            {
                _craters[i].Active = false;
            }
        }

        for (int i = 0; i < _bossScorches.Length; i++)
        {
            if (!_bossScorches[i].Active)
            {
                continue;
            }

            _bossScorches[i].Age += deltaTime;
            if (_bossScorches[i].Age >= _bossScorches[i].MaxAge)
            {
                _bossScorches[i].Active = false;
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        Rect2 view = GetGlobalTransformWithCanvas().AffineInverse() * GetViewportRect();
        Rect2 localView = view.Grow(50f);
        for (int i = 0; i < _bossScorches.Length; i++)
        {
            ref CraterDecal scorch = ref _bossScorches[i];
            if (!scorch.Active || !view.Grow(scorch.Radius * 1.8f).HasPoint(scorch.Position))
            {
                continue;
            }

            DrawCrater(ref scorch, true);
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            ref CraterDecal crater = ref _craters[i];
            if (!crater.Active || !view.Grow(crater.Radius * 1.8f).HasPoint(crater.Position))
            {
                continue;
            }

            DrawCrater(ref crater, false);
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            ref SplatDecal splat = ref _splats[i];
            if (!splat.Active || !localView.HasPoint(splat.Position))
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((splat.Age - splat.MaxAge * 0.6f) / (splat.MaxAge * 0.4f), 0f, 1f);
            Color drawColor = splat.Color;
            drawColor.A *= 1f - fadeProgress;
            Vector2 half = new Vector2(1.78f, 1.35f) * splat.Radius;
            DrawTextureRectRegion(_atlas, new Rect2(splat.Position - half, half * 2f),
                BattleFxAtlas.Region(BattleFxAtlas.Spill, i % BattleFxAtlas.Frames), drawColor);
        }

        for (int i = 0; i < _tracks.Length; i++)
        {
            ref TrackDecal track = ref _tracks[i];
            if (!track.Active || !localView.HasPoint(track.EndPos))
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((track.Age - track.MaxAge * 0.55f) / (track.MaxAge * 0.45f), 0f, 1f);
            Color drawColor = track.Color;
            drawColor.A *= 1f - fadeProgress;
            DrawLine(track.StartPos, track.EndPos, drawColor, track.Width);
            if (track.Hot && track.Age < .27f)
                DrawLine(track.StartPos, track.EndPos, new Color(.99f, .53f, .17f, .52f * (1f - track.Age / .27f)), 1.25f);
        }
    }

    private void DrawCrater(ref CraterDecal crater, bool siege)
    {
        float fade = 1f - Mathf.SmoothStep(crater.MaxAge * .70f, crater.MaxAge, crater.Age);
        Vector2 half = new Vector2(1.75f, 1.43f) * crater.Radius;
        Rect2 dst = new(crater.Position - half, half * 2f);
        int frame = Mathf.Min(BattleFxAtlas.Frames - 1, (int)(crater.Seed / Mathf.Tau * BattleFxAtlas.Frames));
        Texture2D texture = siege ? _siegeScorch : _atlas;
        int side = _siegeScorch.GetHeight();
        Rect2 soil = siege ? new Rect2(0, 0, side, side) : BattleFxAtlas.Region(BattleFxAtlas.Crater, frame);
        DrawTextureRectRegion(texture, dst, soil, new Color(1f, 1f, 1f, fade * .88f));

        float heat = 1f - crater.Age / (siege ? 6.5f : 1.25f);
        if (heat <= 0f) return;
        Rect2 ember = siege ? new Rect2(side, 0, side, side) : BattleFxAtlas.Region(BattleFxAtlas.Ember, frame);
        float glow = heat * heat * (.88f + .12f * Mathf.Sin(crater.Age * 12f + crater.Seed));
        DrawTextureRectRegion(texture, dst, ember, new Color(1f, 1f, 1f, glow));
    }
}
