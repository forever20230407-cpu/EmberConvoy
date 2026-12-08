using Godot;

namespace ConvoyArena.Rendering;

/// <summary>
/// Ring-buffer ground decals for twin tire tracks, drift skidmarks, and zombie splats.
/// </summary>
public partial class GroundDecalLayer : Node2D
{
    private struct TrackSegment
    {
        public Vector2 A;
        public Vector2 B;
        public Color Color;
        public float Width;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct SplatDecal
    {
        public Vector2 Pos;
        public float Radius;
        public Color Color;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private readonly TrackSegment[] _tracks = new TrackSegment[1200];
    private int _trackHead;

    private readonly SplatDecal[] _splats = new SplatDecal[360];
    private int _splatHead;

    public void Initialize()
    {
        ZIndex = -50;
    }

    public void ClearAll()
    {
        for (int i = 0; i < _tracks.Length; i++) _tracks[i].Active = false;
        for (int i = 0; i < _splats.Length; i++) _splats[i].Active = false;
        _trackHead = 0;
        _splatHead = 0;
        QueueRedraw();
    }

    public void AddTireTrack(Vector2 a, Vector2 b, bool drifting, bool nitro)
    {
        Color col = nitro
            ? new Color(0.95f, 0.48f, 0.14f, 0.42f)
            : drifting
                ? new Color(0.09f, 0.08f, 0.07f, 0.50f)
                : new Color(0.14f, 0.12f, 0.10f, 0.24f);

        _tracks[_trackHead] = new TrackSegment
        {
            A = a,
            B = b,
            Color = col,
            Width = drifting ? 2.5f : 1.7f,
            Age = 0f,
            MaxAge = drifting ? 10f : 6f,
            Active = true
        };
        _trackHead = (_trackHead + 1) % _tracks.Length;
    }

    public void AddSplat(Vector2 pos, float radius, Color color, float maxAge = 14f)
    {
        _splats[_splatHead] = new SplatDecal
        {
            Pos = pos,
            Radius = radius,
            Color = color,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };
        _splatHead = (_splatHead + 1) % _splats.Length;
    }

    public void Step(float dt)
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            if (!_tracks[i].Active) continue;
            _tracks[i].Age += dt;
            if (_tracks[i].Age >= _tracks[i].MaxAge) _tracks[i].Active = false;
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            if (!_splats[i].Active) continue;
            _splats[i].Age += dt;
            if (_splats[i].Age >= _splats[i].MaxAge) _splats[i].Active = false;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _splats.Length; i++)
        {
            ref var s = ref _splats[i];
            if (!s.Active) continue;
            float fade = 1f - Mathf.Clamp((s.Age - s.MaxAge * 0.6f) / (s.MaxAge * 0.4f), 0f, 1f);
            Color c = s.Color;
            c.A *= fade;
            DrawCircle(s.Pos, s.Radius, c);
        }

        for (int i = 0; i < _tracks.Length; i++)
        {
            ref var t = ref _tracks[i];
            if (!t.Active) continue;
            float fade = 1f - Mathf.Clamp((t.Age - t.MaxAge * 0.55f) / (t.MaxAge * 0.45f), 0f, 1f);
            Color c = t.Color;
            c.A *= fade;
            DrawLine(t.A, t.B, c, t.Width);
        }
    }
}
