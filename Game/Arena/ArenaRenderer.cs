using Godot;

namespace ConvoyArena.Arena;

/// <summary>
/// Clean tactical square combat arena renderer:
/// - Dark outer wasteland surround outside the boundary
/// - Tiled industrial concrete/asphalt floor inside the square arena
/// - Crisp grid reference lines, center emblem, caution stripes, and steel perimeter walls
/// </summary>
public partial class ArenaRenderer : Node2D
{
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
        if (_bounds == null) return;

        float h = _bounds.HalfSize;
        float size = h * 2f;
        const float outerPad = 900f;

        // 1. Dark outer void / wasteland outside the square arena walls
        Rect2 outerRect = new(-h - outerPad, -h - outerPad, size + outerPad * 2f, size + outerPad * 2f);
        if (_outerTile != null)
        {
            DrawTextureRect(_outerTile, outerRect, tile: true, modulate: new Color(0.28f, 0.24f, 0.20f, 1f));
        }
        else
        {
            DrawRect(outerRect, new Color(0.11f, 0.10f, 0.09f, 1f));
        }

        // 2. Square Arena Floor (clean, zero obstacles)
        Rect2 arenaRect = _bounds.Rect;
        if (_floorTile != null)
        {
            DrawTextureRect(_floorTile, arenaRect, tile: true, modulate: new Color(0.84f, 0.80f, 0.74f, 1f));
        }
        else
        {
            DrawRect(arenaRect, new Color(0.26f, 0.24f, 0.21f, 1f));
        }

        // 3. Subtle tactical reference grid so driving speed & drifting arcs feel crisp
        const float gridStep = 136f;
        Color gridLine = new(0.14f, 0.13f, 0.12f, 0.28f);
        for (float x = -h + gridStep; x < h; x += gridStep)
        {
            DrawLine(new Vector2(x, -h), new Vector2(x, h), gridLine, 1.5f);
        }
        for (float y = -h + gridStep; y < h; y += gridStep)
        {
            DrawLine(new Vector2(-h, y), new Vector2(h, y), gridLine, 1.5f);
        }

        // Center tactical circle & crosshairs (spawn origin marker)
        Color centerCol = new(0.95f, 0.72f, 0.26f, 0.22f);
        DrawArc(Vector2.Zero, 78f, 0f, Mathf.Tau, 48, centerCol, 2.5f);
        DrawArc(Vector2.Zero, 16f, 0f, Mathf.Tau, 24, centerCol, 2.0f);
        DrawLine(new Vector2(-104f, 0f), new Vector2(-24f, 0f), centerCol, 2.0f);
        DrawLine(new Vector2(24f, 0f), new Vector2(104f, 0f), centerCol, 2.0f);
        DrawLine(new Vector2(0f, -104f), new Vector2(0f, -24f), centerCol, 2.0f);
        DrawLine(new Vector2(0f, 24f), new Vector2(0f, 104f), centerCol, 2.0f);

        // 4. Inner perimeter danger apron & hazard stripes along all 4 square walls
        Color hazardYellow = new(0.96f, 0.70f, 0.16f, 0.78f);
        Color hazardDark = new(0.14f, 0.12f, 0.10f, 0.88f);
        const float wallThick = 16f;

        // Soft dark cast shadow along inner perimeter walls
        DrawRect(new Rect2(-h, -h, size, 12f), new Color(0.05f, 0.04f, 0.04f, 0.42f));
        DrawRect(new Rect2(-h, -h, 12f, size), new Color(0.05f, 0.04f, 0.04f, 0.34f));

        // Heavy steel perimeter walls (N, S, W, E)
        Color wallBase = new(0.20f, 0.22f, 0.25f, 1f);
        Color wallHi = new(0.46f, 0.50f, 0.56f, 0.95f);

        DrawRect(new Rect2(-h - wallThick, -h - wallThick, size + wallThick * 2f, wallThick), wallBase);
        DrawRect(new Rect2(-h - wallThick, h, size + wallThick * 2f, wallThick), wallBase);
        DrawRect(new Rect2(-h - wallThick, -h, wallThick, size), wallBase);
        DrawRect(new Rect2(h, -h, wallThick, size), wallBase);

        // Alternating caution chevrons on the inner lip
        const float stripeStep = 34f;
        for (float p = -h; p < h; p += stripeStep)
        {
            float segLen = Mathf.Min(18f, h - p);
            DrawRect(new Rect2(p, -h - 4f, segLen, 4f), hazardYellow);
            DrawRect(new Rect2(p, h, segLen, 4f), hazardYellow);
            DrawRect(new Rect2(-h - 4f, p, 4f, segLen), hazardYellow);
            DrawRect(new Rect2(h, p, 4f, segLen), hazardYellow);
        }

        // Crisp perimeter framing lines & reinforced corner bollards
        DrawRect(arenaRect, hazardDark, false, 2.5f);
        DrawRect(new Rect2(-h - wallThick, -h - wallThick, size + wallThick * 2f, size + wallThick * 2f), wallHi, false, 2.5f);

        Vector2[] corners =
        {
            new(-h - wallThick * 0.5f, -h - wallThick * 0.5f),
            new(h + wallThick * 0.5f, -h - wallThick * 0.5f),
            new(-h - wallThick * 0.5f, h + wallThick * 0.5f),
            new(h + wallThick * 0.5f, h + wallThick * 0.5f)
        };
        foreach (var c in corners)
        {
            DrawRect(new Rect2(c - new Vector2(11f, 11f), new Vector2(22f, 22f)), new Color(0.28f, 0.30f, 0.34f, 1f));
            DrawRect(new Rect2(c - new Vector2(11f, 11f), new Vector2(22f, 22f)), hazardYellow, false, 2.0f);
            DrawCircle(c, 3.5f, new Color(1.0f, 0.40f, 0.18f, 0.92f));
        }
    }
}
