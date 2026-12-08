using Godot;

namespace ConvoyArena.Rendering;

/// <summary>
/// Runtime descriptor for a 3D pre-rendered multi-direction pixel-art sprite atlas.
/// Supports vehicles/carriages (chassis + orthographic-aligned independent turret),
/// walking/static zombies, and scrap pickups.
/// </summary>
public sealed class PrerenderSpriteAsset
{
    public string Key { get; init; } = "";
    public Texture2D ChassisTexture { get; init; } = null!;
    public int ChassisFrameW { get; init; }
    public int ChassisFrameH { get; init; }
    public float ChassisOrthoScale { get; init; } = 6.2f;

    public Texture2D? TurretTexture { get; init; }
    public int TurretFrameW { get; init; }
    public int TurretFrameH { get; init; }
    public float TurretOrthoScale { get; init; } = 3.875f;
    public float TurretPivotX { get; init; }
    public float TurretPivotY { get; init; }
    public float TurretPivotZ { get; init; }

    public int Directions { get; init; } = 32;
    public int AnimFrames { get; init; } = 1;
    public float WalkCycleDistance { get; init; }
    public int Cols { get; init; } = 8;
    public int Rows { get; init; } = 4;
    public float CameraTiltDeg { get; init; } = 38f;
    public float WorldScale { get; init; } = 0.528f;
    public bool PixelArt { get; init; } = true;

    public bool HasTurret => TurretTexture != null;

    public int AngleToDirIndex(float angleRad)
    {
        if (Directions <= 1) return 0;
        float norm = Mathf.PosMod(angleRad, Mathf.Tau) / Mathf.Tau;
        return Mathf.RoundToInt(norm * Directions) % Directions;
    }

    public float DirIndexToAngle(int dirIdx)
    {
        if (Directions <= 1) return 0f;
        return (dirIdx / (float)Directions) * Mathf.Tau;
    }

    public Rect2 GetChassisSrcRect(int dirIdx, int animFrame = 0)
    {
        int frameIdx = AnimFrames > 1
            ? (Mathf.PosMod(animFrame, AnimFrames) * Directions + dirIdx)
            : dirIdx;
        int col = frameIdx % Cols;
        int row = frameIdx / Cols;
        return new Rect2(col * ChassisFrameW, row * ChassisFrameH, ChassisFrameW, ChassisFrameH);
    }

    public Rect2 GetTurretSrcRect(int dirIdx)
    {
        int col = dirIdx % Cols;
        int row = dirIdx / Cols;
        return new Rect2(col * TurretFrameW, row * TurretFrameH, TurretFrameW, TurretFrameH);
    }

    /// <summary>
    /// Computes exact orthographic screen-space offset of the turret pivot relative to the chassis origin
    /// using the quantized chassis direction so the turret never drifts off its mount ring.
    /// </summary>
    public Vector2 ComputeTurretOffset(float snappedBodyAngle, float turretWorldAngle, float turretRecoilPx, float extraScale = 1f)
    {
        float drawScale = WorldScale * extraScale;
        float pxPerMeter = ChassisFrameW / Mathf.Max(0.01f, ChassisOrthoScale);
        float tiltRad = Mathf.DegToRad(CameraTiltDeg);

        float cosB = Mathf.Cos(snappedBodyAngle);
        float sinB = Mathf.Sin(snappedBodyAngle);
        float screenX = TurretPivotX * cosB + TurretPivotY * sinB;
        float screenGroundY = TurretPivotX * sinB - TurretPivotY * cosB;

        float pxX = screenX * pxPerMeter;
        float pxY = (screenGroundY * Mathf.Cos(tiltRad) - TurretPivotZ * Mathf.Sin(tiltRad)) * pxPerMeter;

        if (PixelArt)
        {
            pxX = Mathf.Round(pxX);
            pxY = Mathf.Round(pxY);
        }

        Vector2 offset = new(pxX * drawScale, pxY * drawScale);

        if (turretRecoilPx > 0.01f)
        {
            Vector2 recoilDir = new(-Mathf.Cos(turretWorldAngle), -Mathf.Sin(turretWorldAngle) * Mathf.Cos(tiltRad));
            offset += recoilDir * turretRecoilPx;
        }

        return offset;
    }

    public Vector2 ComputeTurretDrawSize(float extraScale = 1f)
    {
        float drawScale = WorldScale * extraScale;
        return new Vector2(TurretFrameW, TurretFrameH) * drawScale;
    }
}
