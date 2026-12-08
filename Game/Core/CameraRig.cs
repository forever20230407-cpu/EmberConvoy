using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// Smooth convoy camera for the square arena:
/// - Tracks lead vehicle + slight forward look-ahead and convoy centroid
/// - Zooms out smoothly as the convoy grows or reaches higher tiers
/// - Clamps view subtly near arena perimeter so walls stay nicely framed
/// - Trauma-based impact screen shake
/// </summary>
public partial class CameraRig : Camera2D
{
    private float _trauma;
    private float _shakeTime;
    private Vector2 _smoothPos;
    private bool _initialized;

    public bool ShakeEnabled { get; set; } = true;
    public float CurrentZoomScalar => Zoom.X;

    public void AddShake(float amount)
    {
        if (!ShakeEnabled || amount <= 0f) return;
        float clamped = Mathf.Clamp(amount, 0f, 1f);
        _trauma = Mathf.Clamp(Mathf.Max(_trauma, clamped) + Mathf.Min(_trauma, clamped) * 0.25f, 0f, 1f);
    }

    public void SnapTo(Vector2 pos, float zoom = 1.95f)
    {
        _smoothPos = pos;
        _initialized = true;
        Zoom = new Vector2(zoom, zoom);
        GlobalPosition = pos;
    }

    public void UpdateCamera(
        Vector2 leadPos,
        Vector2 convoyCentroid,
        Vector2 leadVel,
        int unitCount,
        int maxTier,
        bool nitroActive,
        float arenaHalfSize,
        float dt)
    {
        Vector2 focus = leadPos.Lerp(convoyCentroid, 0.35f) + leadVel * 0.22f;

        if (!_initialized)
        {
            _smoothPos = focus;
            _initialized = true;
        }
        else
        {
            _smoothPos = _smoothPos.Lerp(focus, 1f - Mathf.Exp(-7.5f * dt));
        }

        float desiredZoom = 2.05f - (unitCount - 1) * 0.075f - (maxTier - 1) * 0.12f - (nitroActive ? 0.08f : 0f);
        desiredZoom = Mathf.Clamp(desiredZoom, 1.22f, 2.15f);
        float z = Mathf.Lerp(Zoom.X, desiredZoom, 1f - Mathf.Exp(-3.5f * dt));
        Zoom = new Vector2(z, z);

        // Softly clamp camera center so we don't stare mostly into empty void past arena borders
        Vector2 vpHalfWorld = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, z);
        float maxOffsetX = Mathf.Max(0f, arenaHalfSize + 95f - vpHalfWorld.X);
        float maxOffsetY = Mathf.Max(0f, arenaHalfSize + 95f - vpHalfWorld.Y);
        Vector2 clamped = new(
            Mathf.Clamp(_smoothPos.X, -maxOffsetX, maxOffsetX),
            Mathf.Clamp(_smoothPos.Y, -maxOffsetY, maxOffsetY));

        Vector2 shakeOffset = Vector2.Zero;
        if (!ShakeEnabled)
        {
            _trauma = 0f;
        }
        else if (_trauma > 0.001f)
        {
            _shakeTime += dt;
            float s = _trauma * _trauma * 7.5f;
            float ox = Mathf.Sin(_shakeTime * 52f) * 0.75f + Mathf.Cos(_shakeTime * 83f) * 0.25f;
            float oy = Mathf.Cos(_shakeTime * 47f) * 0.75f + Mathf.Sin(_shakeTime * 79f) * 0.25f;
            shakeOffset = new Vector2(ox * s, oy * s);
            _trauma = Mathf.Max(0f, _trauma - 3.4f * dt);
        }

        GlobalPosition = clamped + shakeOffset;
    }
}
