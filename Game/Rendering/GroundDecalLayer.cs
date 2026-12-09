using Godot;

namespace ConvoyArena.Rendering;

public partial class GroundDecalLayer : Node2D
{
    private struct Track { public Vector2 A, B; public Color Color; public float Width, Age, MaxAge; public bool Active; }
    private struct Splat { public Vector2 Pos; public Color Color; public float Radius, Age, MaxAge; public bool Active; }

    private readonly Track[] _tracks = new Track[1200];
    private readonly Splat[] _splats = new Splat[360];
    private int _trackHead, _splatHead;

    public void Initialize() => ZIndex = -50;

    public void ClearAll()
    {
        for (int i = 0; i < _tracks.Length; i++) _tracks[i].Active = false;
        for (int i = 0; i < _splats.Length; i++) _splats[i].Active = false;
        _trackHead = _splatHead = 0;
        QueueRedraw();
    }

    public void AddTireTrack(Vector2 a, Vector2 b, bool drifting, bool nitro)
    {
        Color col = nitro ? new(0.95f, 0.48f, 0.14f, 0.42f) : drifting ? new(0.09f, 0.08f, 0.07f, 0.50f) : new(0.14f, 0.12f, 0.10f, 0.24f);
        _tracks[_trackHead] = new() { A = a, B = b, Color = col, Width = drifting ? 2.5f : 1.7f, MaxAge = drifting ? 10f : 6f, Active = true };
        _trackHead = (_trackHead + 1) % _tracks.Length;
    }

    public void AddSplat(Vector2 pos, float radius, Color color, float maxAge = 14f)
    {
        _splats[_splatHead] = new() { Pos = pos, Radius = radius, Color = color, MaxAge = maxAge, Active = true };
        _splatHead = (_splatHead + 1) % _splats.Length;
    }

    public void Step(float dt)
    {
        for (int i = 0; i < _tracks.Length; i++) if (_tracks[i].Active && (_tracks[i].Age += dt) >= _tracks[i].MaxAge) _tracks[i].Active = false;
        for (int i = 0; i < _splats.Length; i++) if (_splats[i].Active && (_splats[i].Age += dt) >= _splats[i].MaxAge) _splats[i].Active = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _splats.Length; i++)
        {
            ref var s = ref _splats[i];
            if (!s.Active) continue;
            Color c = s.Color; c.A *= 1f - Mathf.Clamp((s.Age - s.MaxAge * 0.6f) / (s.MaxAge * 0.4f), 0f, 1f);
            DrawCircle(s.Pos, s.Radius, c);
        }
        for (int i = 0; i < _tracks.Length; i++)
        {
            ref var t = ref _tracks[i];
            if (!t.Active) continue;
            Color c = t.Color; c.A *= 1f - Mathf.Clamp((t.Age - t.MaxAge * 0.55f) / (t.MaxAge * 0.45f), 0f, 1f);
            DrawLine(t.A, t.B, c, t.Width);
        }
    }
}
