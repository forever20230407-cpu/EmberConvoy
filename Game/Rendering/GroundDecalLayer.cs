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

    private readonly TrackDecal[] _tracks = new TrackDecal[1200];
    private readonly SplatDecal[] _splats = new SplatDecal[360];
    private int _trackHead;
    private int _splatHead;

    public void Initialize()
    {
        ZIndex = -50;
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

        _trackHead = 0;
        _splatHead = 0;
        QueueRedraw();
    }

    public void AddTireTrack(Vector2 startPos, Vector2 endPos, bool isDrifting, bool isNitroActive)
    {
        Color color;
        if (isNitroActive)
        {
            color = new Color(0.95f, 0.48f, 0.14f, 0.42f);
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
            Width = isDrifting ? 2.5f : 1.7f,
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

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _splats.Length; i++)
        {
            ref SplatDecal splat = ref _splats[i];
            if (!splat.Active)
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((splat.Age - splat.MaxAge * 0.6f) / (splat.MaxAge * 0.4f), 0f, 1f);
            Color drawColor = splat.Color;
            drawColor.A *= 1f - fadeProgress;
            DrawCircle(splat.Position, splat.Radius, drawColor);
        }

        for (int i = 0; i < _tracks.Length; i++)
        {
            ref TrackDecal track = ref _tracks[i];
            if (!track.Active)
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((track.Age - track.MaxAge * 0.55f) / (track.MaxAge * 0.45f), 0f, 1f);
            Color drawColor = track.Color;
            drawColor.A *= 1f - fadeProgress;
            DrawLine(track.StartPos, track.EndPos, drawColor, track.Width);
        }
    }
}
