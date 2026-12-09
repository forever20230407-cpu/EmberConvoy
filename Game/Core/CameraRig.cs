using Godot;

namespace ConvoyArena.Core;

public partial class CameraRig : Camera2D
{
    private float _trauma, _shakeTime;
    private Vector2 _smoothPos;
    private bool _initialized;

    public bool ShakeEnabled { get; set; } = true;
    public float CurrentZoomScalar => Zoom.X;

    public void AddShake(float amount)
    {
        if (!ShakeEnabled || amount <= 0f) return;
        float c = Mathf.Clamp(amount, 0f, 1f);
        _trauma = Mathf.Clamp(Mathf.Max(_trauma, c) + Mathf.Min(_trauma, c) * 0.25f, 0f, 1f);
    }

    public void SnapTo(Vector2 pos, float zoom = 1.95f)
    {
        _smoothPos = pos; _initialized = true;
        Zoom = new(zoom, zoom);
        GlobalPosition = pos;
    }

    public void UpdateCamera(Vector2 leadPos, Vector2 convoyCentroid, Vector2 leadVel, int unitCount, int maxTier, bool nitroActive, float arenaHalfSize, float dt)
    {
        Vector2 focus = leadPos.Lerp(convoyCentroid, 0.35f) + leadVel * 0.22f;
        _smoothPos = _initialized ? _smoothPos.Lerp(focus, 1f - Mathf.Exp(-7.5f * dt)) : focus;
        _initialized = true;

        float desiredZoom = Mathf.Clamp(2.05f - (unitCount - 1) * 0.075f - (maxTier - 1) * 0.12f - (nitroActive ? 0.08f : 0f), 1.22f, 2.15f);
        float z = Mathf.Lerp(Zoom.X, desiredZoom, 1f - Mathf.Exp(-3.5f * dt));
        Zoom = new(z, z);

        Vector2 vpHalf = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, z);
        float maxX = Mathf.Max(0f, arenaHalfSize + 95f - vpHalf.X);
        float maxY = Mathf.Max(0f, arenaHalfSize + 95f - vpHalf.Y);
        Vector2 clamped = new(Mathf.Clamp(_smoothPos.X, -maxX, maxX), Mathf.Clamp(_smoothPos.Y, -maxY, maxY));

        Vector2 shake = Vector2.Zero;
        if (!ShakeEnabled) _trauma = 0f;
        else if (_trauma > 0.001f)
        {
            _shakeTime += dt;
            float s = _trauma * _trauma * 7.5f;
            shake = new(
                (Mathf.Sin(_shakeTime * 52f) * 0.75f + Mathf.Cos(_shakeTime * 83f) * 0.25f) * s,
                (Mathf.Cos(_shakeTime * 47f) * 0.75f + Mathf.Sin(_shakeTime * 79f) * 0.25f) * s);
            _trauma = Mathf.Max(0f, _trauma - 3.4f * dt);
        }
        GlobalPosition = clamped + shake;
    }
}
