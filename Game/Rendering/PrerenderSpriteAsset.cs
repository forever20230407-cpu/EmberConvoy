using Godot;

namespace ConvoyArena.Rendering;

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
    public bool HasTurret => TurretTexture != null;

    public int AngleToDirIndex(float rad) => Directions <= 1 ? 0 : Mathf.RoundToInt(Mathf.PosMod(rad, Mathf.Tau) / Mathf.Tau * Directions) % Directions;
    public float DirIndexToAngle(int dir) => Directions <= 1 ? 0f : dir / (float)Directions * Mathf.Tau;
    public Rect2 GetTurretSrcRect(int dir) => new(dir % Cols * TurretFrameW, dir / Cols * TurretFrameH, TurretFrameW, TurretFrameH);
    public Vector2 ComputeTurretDrawSize(float extraScale = 1f) => new Vector2(TurretFrameW, TurretFrameH) * (WorldScale * extraScale);

    public Rect2 GetChassisSrcRect(int dir, int anim = 0)
    {
        int idx = AnimFrames > 1 ? Mathf.PosMod(anim, AnimFrames) * Directions + dir : dir;
        return new(idx % Cols * ChassisFrameW, idx / Cols * ChassisFrameH, ChassisFrameW, ChassisFrameH);
    }

    public Vector2 ComputeTurretOffset(float snappedBodyAngle, float turretWorldAngle, float recoilPx, float extraScale = 1f)
    {
        float drawScale = WorldScale * extraScale, pxPerM = ChassisFrameW / Mathf.Max(0.01f, ChassisOrthoScale), tilt = Mathf.DegToRad(CameraTiltDeg);
        float c = Mathf.Cos(snappedBodyAngle), s = Mathf.Sin(snappedBodyAngle);
        float pxX = (TurretPivotX * c + TurretPivotY * s) * pxPerM;
        float pxY = ((TurretPivotX * s - TurretPivotY * c) * Mathf.Cos(tilt) - TurretPivotZ * Mathf.Sin(tilt)) * pxPerM;
        if (PixelArt) { pxX = Mathf.Round(pxX); pxY = Mathf.Round(pxY); }
        Vector2 off = new(pxX * drawScale, pxY * drawScale);
        if (recoilPx > 0.01f) off += new Vector2(-Mathf.Cos(turretWorldAngle), -Mathf.Sin(turretWorldAngle) * Mathf.Cos(tilt)) * recoilPx;
        return off;
    }
}
