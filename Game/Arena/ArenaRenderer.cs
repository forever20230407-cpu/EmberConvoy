using Godot;

namespace ConvoyArena.Arena;

/// <summary>
/// 绘制竞技场地面纹理、参考网格、中心准星标记、金属围墙、警示条纹及四角掩体。
/// </summary>
public partial class ArenaRenderer : Node2D
{
    private const float OuterSandPadding = 900f;
    private const float WallThickness = 16f;

    private ArenaBounds _bounds = null!;
    private Texture2D? _floorTile;
    private Texture2D? _outerTile;

    public void Initialize(ArenaBounds bounds, Texture2D? floorTile, Texture2D? outerTile)
    {
        _bounds = bounds;
        _floorTile = floorTile;
        _outerTile = outerTile;

        TextureFilter = TextureFilterEnum.Nearest;
        TextureRepeat = TextureRepeatEnum.Enabled;
        ZIndex = -100;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_bounds == null)
        {
            return;
        }

        float halfSize = _bounds.HalfSize;
        float arenaSize = halfSize * 2f;

        DrawBackgroundAndFloor(halfSize, arenaSize);
        DrawFloorGrid(halfSize);
        DrawCenterCrosshair();
        DrawBoundaryWallsAndHazards(halfSize, arenaSize);
        DrawCornerBunkers(halfSize);
    }

    private void DrawBackgroundAndFloor(float halfSize, float arenaSize)
    {
        var outerRect = new Rect2(
            -halfSize - OuterSandPadding,
            -halfSize - OuterSandPadding,
            arenaSize + OuterSandPadding * 2f,
            arenaSize + OuterSandPadding * 2f);

        if (_outerTile != null)
        {
            DrawTextureRect(_outerTile, outerRect, true, new Color(0.28f, 0.24f, 0.20f, 1f));
        }
        else
        {
            DrawRect(outerRect, new Color(0.11f, 0.10f, 0.09f, 1f));
        }

        Rect2 arenaRect = _bounds.Rect;
        if (_floorTile != null)
        {
            DrawTextureRect(_floorTile, arenaRect, true, new Color(0.84f, 0.80f, 0.74f, 1f));
        }
        else
        {
            DrawRect(arenaRect, new Color(0.26f, 0.24f, 0.21f, 1f));
        }
    }

    private void DrawFloorGrid(float halfSize)
    {
        var gridColor = new Color(0.14f, 0.13f, 0.12f, 0.28f);
        for (float pos = -halfSize + 136f; pos < halfSize; pos += 136f)
        {
            DrawLine(new Vector2(pos, -halfSize), new Vector2(pos, halfSize), gridColor, 1.5f);
            DrawLine(new Vector2(-halfSize, pos), new Vector2(halfSize, pos), gridColor, 1.5f);
        }
    }

    private void DrawCenterCrosshair()
    {
        var markingColor = new Color(0.95f, 0.72f, 0.26f, 0.22f);
        DrawArc(Vector2.Zero, 78f, 0f, Mathf.Tau, 48, markingColor, 2.5f);
        DrawArc(Vector2.Zero, 16f, 0f, Mathf.Tau, 24, markingColor, 2.0f);

        foreach (float sign in new[] { -1f, 1f })
        {
            DrawLine(new Vector2(sign * 24f, 0f), new Vector2(sign * 104f, 0f), markingColor, 2.0f);
            DrawLine(new Vector2(0f, sign * 24f), new Vector2(0f, sign * 104f), markingColor, 2.0f);
        }
    }

    private void DrawBoundaryWallsAndHazards(float halfSize, float arenaSize)
    {
        // 内侧墙角投影
        DrawRect(new Rect2(-halfSize, -halfSize, arenaSize, 12f), new Color(0.05f, 0.04f, 0.04f, 0.42f));
        DrawRect(new Rect2(-halfSize, -halfSize, 12f, arenaSize), new Color(0.05f, 0.04f, 0.04f, 0.34f));

        // 四周金属防撞墙体
        var wallColor = new Color(0.20f, 0.22f, 0.25f, 1f);
        DrawRect(new Rect2(-halfSize - WallThickness, -halfSize - WallThickness, arenaSize + WallThickness * 2f, WallThickness), wallColor);
        DrawRect(new Rect2(-halfSize - WallThickness, halfSize, arenaSize + WallThickness * 2f, WallThickness), wallColor);
        DrawRect(new Rect2(-halfSize - WallThickness, -halfSize, WallThickness, arenaSize), wallColor);
        DrawRect(new Rect2(halfSize, -halfSize, WallThickness, arenaSize), wallColor);

        // 间断式黄黑安全警示带
        var hazardYellow = new Color(0.96f, 0.70f, 0.16f, 0.78f);
        for (float pos = -halfSize; pos < halfSize; pos += 34f)
        {
            float stripeLength = Mathf.Min(18f, halfSize - pos);
            DrawRect(new Rect2(pos, -halfSize - 4f, stripeLength, 4f), hazardYellow);
            DrawRect(new Rect2(pos, halfSize, stripeLength, 4f), hazardYellow);
            DrawRect(new Rect2(-halfSize - 4f, pos, 4f, stripeLength), hazardYellow);
            DrawRect(new Rect2(halfSize, pos, 4f, stripeLength), hazardYellow);
        }

        // 内外轮廓描边
        DrawRect(_bounds.Rect, new Color(0.14f, 0.12f, 0.10f, 0.88f), false, 2.5f);
        DrawRect(
            new Rect2(-halfSize - WallThickness, -halfSize - WallThickness, arenaSize + WallThickness * 2f, arenaSize + WallThickness * 2f),
            new Color(0.46f, 0.50f, 0.56f, 0.95f),
            false,
            2.5f);
    }

    private void DrawCornerBunkers(float halfSize)
    {
        float cornerOffset = halfSize + WallThickness * 0.5f;
        Vector2[] cornerCenters =
        {
            new(-cornerOffset, -cornerOffset),
            new(cornerOffset, -cornerOffset),
            new(-cornerOffset, cornerOffset),
            new(cornerOffset, cornerOffset)
        };

        var hazardYellow = new Color(0.96f, 0.70f, 0.16f, 0.78f);
        var bunkerFill = new Color(0.28f, 0.30f, 0.34f, 1f);
        var beaconColor = new Color(1.0f, 0.40f, 0.18f, 0.92f);

        foreach (Vector2 center in cornerCenters)
        {
            var bunkerRect = new Rect2(center - new Vector2(11f, 11f), new Vector2(22f, 22f));
            DrawRect(bunkerRect, bunkerFill);
            DrawRect(bunkerRect, hazardYellow, false, 2.0f);
            DrawCircle(center, 3.5f, beaconColor);
        }
    }
}
