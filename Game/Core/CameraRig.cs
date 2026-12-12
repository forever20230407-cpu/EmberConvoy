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
    private Vector2 _basePosition;
    private Vector2 _punchOffset;
    private float _baseZoom = 1.95f;
    private float _zoomPunch;
    private bool _initialized;

    public bool ShakeEnabled { get; set; } = true;

    public float CurrentZoomScalar => Zoom.X;
    public Vector2 BasePosition => _basePosition;
    public float BaseZoom => _baseZoom;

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
        _trauma = Mathf.Max(_trauma, Mathf.Clamp(combined, 0f, 1f));
    }

    /// <summary>
    /// 注入超越常规上限的首领级强烈震屏创伤（如首领终结巨型爆炸）。
    /// </summary>
    public void AddMassiveShake(float trauma)
    {
        if (!ShakeEnabled || trauma <= 0f)
        {
            return;
        }

        _trauma = Mathf.Clamp(Mathf.Max(_trauma, trauma), 0f, 1.55f);
    }

    /// <summary>
    /// 注入定向冲击位移与瞬间微缩放冲击，强化重炮落地与爆炸的物理打击感。
    /// </summary>
    public void AddImpactPunch(Vector2 worldOrigin, float pushStrength, float zoomPunch = 0f)
    {
        if (!ShakeEnabled)
        {
            return;
        }

        Vector2 delta = _basePosition - worldOrigin;
        Vector2 dir = delta.LengthSquared() > 4f ? delta.Normalized() : Vector2.Down;
        _punchOffset = (_punchOffset + dir * pushStrength).LimitLength(11f);
        _zoomPunch = Mathf.Clamp(_zoomPunch + zoomPunch, 0f, 0.08f);
    }

    /// <summary>
    /// 在顿帧期间持续推进相机抖动与回弹，让命中瞬间具备更强的震动张力。
    /// </summary>
    public void StepFreezeShake(float deltaTime)
    {
        if (!_initialized)
        {
            return;
        }

        Vector2 shakeOffset = ComputeShakeOffset(deltaTime);
        _punchOffset *= Mathf.Exp(-14f * deltaTime);
        _zoomPunch *= Mathf.Exp(-12f * deltaTime);

        float zoom = Mathf.Clamp(_baseZoom + _zoomPunch, 1.18f, 2.25f);
        Zoom = new Vector2(zoom, zoom);
        GlobalPosition = _basePosition + _punchOffset + shakeOffset;
    }

    /// <summary>
    /// 立即将相机定位到指定世界坐标和缩放倍率，跳过平滑插值。
    /// </summary>
    public void SnapTo(Vector2 position, float zoom = 1.95f)
    {
        _smoothPosition = position;
        _basePosition = position;
        _baseZoom = zoom;
        _punchOffset = Vector2.Zero;
        _zoomPunch = 0f;
        _trauma = 0f;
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
        _basePosition = clampedPosition;

        Vector2 shakeOffset = ComputeShakeOffset(deltaTime);
        _punchOffset *= Mathf.Exp(-14f * deltaTime);
        _zoomPunch *= Mathf.Exp(-12f * deltaTime);

        float finalZoom = Mathf.Clamp(zoomScalar + _zoomPunch, 1.18f, 2.25f);
        Zoom = new Vector2(finalZoom, finalZoom);
        GlobalPosition = clampedPosition + _punchOffset + shakeOffset;
    }

    /// <summary>
    /// 计算常规战斗下车队对应的目标相机中心与缩放值（供演出镜头无缝归位使用）。
    /// </summary>
    public (Vector2 Position, float Zoom) ComputeDesiredPose(
        Vector2 leadPosition,
        Vector2 convoyCentroid,
        Vector2 leadVelocity,
        int unitCount,
        int maxTier,
        bool nitroActive,
        float arenaHalfSize)
    {
        Vector2 focusTarget = leadPosition.Lerp(convoyCentroid, 0.35f) + leadVelocity * 0.22f;
        float desiredZoom = ComputeDesiredZoom(unitCount, maxTier, nitroActive);
        Vector2 clampedPosition = ClampToArenaBounds(focusTarget, desiredZoom, arenaHalfSize);
        return (clampedPosition, desiredZoom);
    }

    /// <summary>
    /// 横向停靠时让车轴落在整备区。留出两端车身和车灯的空间，短车队以美术像素的约两倍显示。
    /// </summary>
    public (Vector2 Position, float Zoom) ComputeShopPose(Vector2 lead, Vector2 tail)
    {
        Vector2 viewport = GetViewportRect().Size;
        float span = Mathf.Abs(lead.X - tail.X) + 42f;
        float zoom = Mathf.Clamp((viewport.X - 140f) / span, .5f, 6.4f);
        float axleY = 235f + (viewport.Y - 720f) * .45f;
        Vector2 center = (lead + tail) * .5f + Vector2.Down * ((viewport.Y * .5f - axleY) / zoom);
        return (center, zoom);
    }

    /// <summary>
    /// 以演出机位直接驱动相机基准位置与缩放，同时保留并推进屏幕震动与定向冲击。
    /// </summary>
    public void ApplyCinematicPose(Vector2 basePosition, float baseZoom, float deltaTime)
    {
        _smoothPosition = basePosition;
        _basePosition = basePosition;
        _baseZoom = baseZoom;
        _initialized = true;

        Vector2 shakeOffset = ComputeShakeOffset(deltaTime);
        _punchOffset *= Mathf.Exp(-14f * deltaTime);
        _zoomPunch *= Mathf.Exp(-12f * deltaTime);

        float finalZoom = Mathf.Clamp(_baseZoom + _zoomPunch, 1.18f, 2.35f);
        Zoom = new Vector2(finalZoom, finalZoom);
        GlobalPosition = _basePosition + _punchOffset + shakeOffset;
    }

    private static float ComputeDesiredZoom(int unitCount, int maxTier, bool nitroActive)
    {
        float nitroZoomPenalty = nitroActive ? 0.08f : 0f;
        float rawZoom = 2.05f - (unitCount - 1) * 0.075f - (maxTier - 1) * 0.12f - nitroZoomPenalty;
        return Mathf.Clamp(rawZoom, 1.22f, 2.15f);
    }

    private float UpdateZoom(int unitCount, int maxTier, bool nitroActive, float deltaTime)
    {
        float desiredZoom = ComputeDesiredZoom(unitCount, maxTier, nitroActive);

        float zoomBlend = 1f - Mathf.Exp(-3.5f * deltaTime);
        _baseZoom = Mathf.Lerp(_baseZoom, desiredZoom, zoomBlend);
        return _baseZoom;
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
        float amplitude = _trauma * _trauma * 12.5f;
        float offsetX = (Mathf.Sin(_shakeTime * 64f) * 0.72f + Mathf.Cos(_shakeTime * 107f) * 0.28f) * amplitude;
        float offsetY = (Mathf.Cos(_shakeTime * 59f) * 0.72f + Mathf.Sin(_shakeTime * 97f) * 0.28f) * amplitude;

        _trauma = Mathf.Max(0f, _trauma - 2.65f * deltaTime);
        return new Vector2(offsetX, offsetY);
    }
}
