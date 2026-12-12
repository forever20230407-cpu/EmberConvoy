using Godot;

namespace ConvoyArena.Rendering;

/// <summary>
/// 预渲染 2.5D 序列帧图集资产，描述底盘与独立炮塔的帧尺寸、朝向数及透视偏移参数。
/// </summary>
public sealed class PrerenderSpriteAsset
{
    public Texture2D ChassisTexture { get; init; } = null!;
    public Texture2D? TurretTexture { get; init; }

    public int ChassisFrameW { get; init; }
    public int ChassisFrameH { get; init; }
    public int TurretFrameW { get; init; }
    public int TurretFrameH { get; init; }

    public int Directions { get; init; } = 32;
    public int AnimFrames { get; init; } = 1;
    public int Cols { get; init; } = 8;

    public float ChassisOrthoScale { get; init; } = 6.2f;
    public float TurretPivotX { get; init; }
    public float TurretPivotY { get; init; }
    public float TurretPivotZ { get; init; }
    public float WalkCycleDistance { get; init; }
    public float CameraTiltDeg { get; init; } = 38f;
    public float WorldScale { get; init; } = 0.528f;
    public bool PixelArt { get; init; } = true;

    public int Tiers { get; init; } = 1;
    public float HitchX { get; init; }
    public float HitchZ { get; init; }
    public float OutletX { get; init; }
    public float OutletZ { get; init; }

    public bool HasTurret => TurretTexture != null;

    public int AngleToDirIndex(float radians)
    {
        if (Directions <= 1)
        {
            return 0;
        }

        float wrappedFraction = Mathf.PosMod(radians, Mathf.Tau) / Mathf.Tau;
        return Mathf.RoundToInt(wrappedFraction * Directions) % Directions;
    }

    public float DirIndexToAngle(int dirIndex)
    {
        if (Directions <= 1)
        {
            return 0f;
        }

        return dirIndex / (float)Directions * Mathf.Tau;
    }

    public Rect2 GetTurretSrcRect(int dirIndex, int tier = 1)
    {
        dirIndex += (Mathf.Clamp(tier, 1, Tiers) - 1) * Directions;
        float srcX = (dirIndex % Cols) * TurretFrameW;
        float srcY = (dirIndex / Cols) * TurretFrameH;
        return new Rect2(srcX, srcY, TurretFrameW, TurretFrameH);
    }

    public Vector2 ComputeTurretDrawSize(float extraScale = 1f)
    {
        return new Vector2(TurretFrameW, TurretFrameH) * (WorldScale * extraScale);
    }

    public Rect2 GetChassisSrcRect(int dirIndex, int animFrame = 0, int tier = 1)
    {
        int frameIndex = AnimFrames > 1
            ? Mathf.PosMod(animFrame, AnimFrames) * Directions + dirIndex
            : dirIndex;

        frameIndex += (Mathf.Clamp(tier, 1, Tiers) - 1) * Directions * AnimFrames;
        float srcX = (frameIndex % Cols) * ChassisFrameW;
        float srcY = (frameIndex / Cols) * ChassisFrameH;
        return new Rect2(srcX, srcY, ChassisFrameW, ChassisFrameH);
    }

    /// <summary>
    /// 将三维炮塔枢轴坐标按相机俯角投影为二维屏幕偏移，并叠加开火后坐力位移。
    /// </summary>
    public Vector2 ComputeTurretOffset(
        float snappedBodyAngle,
        float turretWorldAngle,
        float recoilPx,
        float extraScale = 1f)
    {
        return ComputeSocketOffset(
            TurretPivotX,
            TurretPivotY,
            TurretPivotZ,
            snappedBodyAngle,
            turretWorldAngle,
            recoilPx,
            extraScale);
    }

    /// <summary>
    /// 将任意局部三维挂点坐标按相机俯角投影为二维屏幕偏移（支持多装载位车厢与主车零件拼装）。
    /// </summary>
    public Vector2 ComputeSocketOffset(
        float localX,
        float localY,
        float localZ,
        float snappedBodyAngle,
        float aimWorldAngle,
        float recoilPx,
        float extraScale = 1f)
    {
        float drawScale = WorldScale * extraScale;
        float pixelsPerMeter = ChassisFrameW / Mathf.Max(0.01f, ChassisOrthoScale);
        float tiltRadians = Mathf.DegToRad(CameraTiltDeg);

        float cosBody = Mathf.Cos(snappedBodyAngle);
        float sinBody = Mathf.Sin(snappedBodyAngle);

        float pivotPixelX = (localX * cosBody + localY * sinBody) * pixelsPerMeter;
        float pivotDepthY = localX * sinBody - localY * cosBody;
        float pivotPixelY = (pivotDepthY * Mathf.Cos(tiltRadians) - localZ * Mathf.Sin(tiltRadians)) * pixelsPerMeter;

        if (PixelArt)
        {
            pivotPixelX = Mathf.Round(pivotPixelX);
            pivotPixelY = Mathf.Round(pivotPixelY);
        }

        var offset = new Vector2(pivotPixelX * drawScale, pivotPixelY * drawScale);

        if (recoilPx > 0.01f)
        {
            var recoilDir = new Vector2(
                -Mathf.Cos(aimWorldAngle),
                -Mathf.Sin(aimWorldAngle) * Mathf.Cos(tiltRadians));
            offset += recoilDir * recoilPx;
        }

        return offset;
    }

    /// <summary>
    /// 计算局部三维挂点在当前旋转朝向下的屏幕深度值（用于 38° 俯视下同车多零件的遮挡排序）。
    /// </summary>
    public float ComputeSocketDepthY(float localX, float localY, float snappedBodyAngle)
    {
        return localX * Mathf.Sin(snappedBodyAngle) - localY * Mathf.Cos(snappedBodyAngle);
    }
}
