using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// 跟随车队重心、动态缩放视野并叠加创伤式屏幕震动的相机控制器。
/// </summary>
public partial class CameraRig : Camera2D
{
    private float _trauma;
    private float _shakeTime;
    private Vector2 _smoothPosition;
    private bool _initialized;

    public bool ShakeEnabled { get; set; } = true;

    public float CurrentZoomScalar => Zoom.X;

    /// <summary>
    /// 注入屏幕震动创伤值，多次触发会按叠加衰减规则增强震感。
    /// </summary>
    public void AddShake(float amount)
    {
        if (!ShakeEnabled || amount <= 0f)
        {
            return;
        }

        float clamped = Mathf.Clamp(amount, 0f, 1f);
        float combined = Mathf.Max(_trauma, clamped) + Mathf.Min(_trauma, clamped) * 0.25f;
        _trauma = Mathf.Clamp(combined, 0f, 1f);
    }

    /// <summary>
    /// 立即将相机定位到指定世界坐标和缩放倍率，跳过平滑插值。
    /// </summary>
    public void SnapTo(Vector2 position, float zoom = 1.95f)
    {
        _smoothPosition = position;
        _initialized = true;
        Zoom = new Vector2(zoom, zoom);
        GlobalPosition = position;
    }

    /// <summary>
    /// 每帧更新相机平滑跟随、车队规模自适应缩放、边界裁剪与震动偏移。
    /// </summary>
    public void UpdateCamera(
        Vector2 leadPosition,
        Vector2 convoyCentroid,
        Vector2 leadVelocity,
        int unitCount,
        int maxTier,
        bool nitroActive,
        float arenaHalfSize,
        float deltaTime)
    {
        Vector2 focusTarget = leadPosition.Lerp(convoyCentroid, 0.35f) + leadVelocity * 0.22f;
        if (_initialized)
        {
            float followBlend = 1f - Mathf.Exp(-7.5f * deltaTime);
            _smoothPosition = _smoothPosition.Lerp(focusTarget, followBlend);
        }
        else
        {
            _smoothPosition = focusTarget;
            _initialized = true;
        }

        float zoomScalar = UpdateZoom(unitCount, maxTier, nitroActive, deltaTime);
        Vector2 clampedPosition = ClampToArenaBounds(_smoothPosition, zoomScalar, arenaHalfSize);
        Vector2 shakeOffset = ComputeShakeOffset(deltaTime);

        GlobalPosition = clampedPosition + shakeOffset;
    }

    private float UpdateZoom(int unitCount, int maxTier, bool nitroActive, float deltaTime)
    {
        float nitroZoomPenalty = nitroActive ? 0.08f : 0f;
        float rawZoom = 2.05f - (unitCount - 1) * 0.075f - (maxTier - 1) * 0.12f - nitroZoomPenalty;
        float desiredZoom = Mathf.Clamp(rawZoom, 1.22f, 2.15f);

        float zoomBlend = 1f - Mathf.Exp(-3.5f * deltaTime);
        float newZoom = Mathf.Lerp(Zoom.X, desiredZoom, zoomBlend);
        Zoom = new Vector2(newZoom, newZoom);
        return newZoom;
    }

    private Vector2 ClampToArenaBounds(Vector2 targetPos, float zoomScalar, float arenaHalfSize)
    {
        Vector2 viewportHalfSize = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, zoomScalar);
        float maxOffsetX = Mathf.Max(0f, arenaHalfSize + 95f - viewportHalfSize.X);
        float maxOffsetY = Mathf.Max(0f, arenaHalfSize + 95f - viewportHalfSize.Y);

        return new Vector2(
            Mathf.Clamp(targetPos.X, -maxOffsetX, maxOffsetX),
            Mathf.Clamp(targetPos.Y, -maxOffsetY, maxOffsetY));
    }

    private Vector2 ComputeShakeOffset(float deltaTime)
    {
        if (!ShakeEnabled)
        {
            _trauma = 0f;
            return Vector2.Zero;
        }

        if (_trauma <= 0.001f)
        {
            return Vector2.Zero;
        }

        _shakeTime += deltaTime;
        float amplitude = _trauma * _trauma * 7.5f;
        float offsetX = (Mathf.Sin(_shakeTime * 52f) * 0.75f + Mathf.Cos(_shakeTime * 83f) * 0.25f) * amplitude;
        float offsetY = (Mathf.Cos(_shakeTime * 47f) * 0.75f + Mathf.Sin(_shakeTime * 79f) * 0.25f) * amplitude;

        _trauma = Mathf.Max(0f, _trauma - 3.4f * deltaTime);
        return new Vector2(offsetX, offsetY);
    }
}
