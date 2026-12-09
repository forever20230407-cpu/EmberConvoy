using Godot;

namespace ConvoyArena.Arena;

public partial class ArenaRenderer : Node2D
{
    private ArenaBounds _bounds = null!;
    private Texture2D? _floorTile, _outerTile;

    public void Initialize(ArenaBounds bounds, Texture2D? floorTile, Texture2D? outerTile)
    {
        _bounds = bounds; _floorTile = floorTile; _outerTile = outerTile;
        TextureFilter = TextureFilterEnum.Nearest;
        TextureRepeat = TextureRepeatEnum.Enabled;
        ZIndex = -100;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_bounds == null) return;
        float h = _bounds.HalfSize, size = h * 2f;
        const float outerPad = 900f, wallThick = 16f;

        Rect2 outerRect = new(-h - outerPad, -h - outerPad, size + outerPad * 2f, size + outerPad * 2f);
        if (_outerTile != null) DrawTextureRect(_outerTile, outerRect, true, new(0.28f, 0.24f, 0.20f, 1f));
        else DrawRect(outerRect, new(0.11f, 0.10f, 0.09f, 1f));

        Rect2 arenaRect = _bounds.Rect;
        if (_floorTile != null) DrawTextureRect(_floorTile, arenaRect, true, new(0.84f, 0.80f, 0.74f, 1f));
        else DrawRect(arenaRect, new(0.26f, 0.24f, 0.21f, 1f));

        Color gridLine = new(0.14f, 0.13f, 0.12f, 0.28f);
        for (float p = -h + 136f; p < h; p += 136f)
        {
            DrawLine(new(p, -h), new(p, h), gridLine, 1.5f);
            DrawLine(new(-h, p), new(h, p), gridLine, 1.5f);
        }

        Color centerCol = new(0.95f, 0.72f, 0.26f, 0.22f);
        DrawArc(Vector2.Zero, 78f, 0f, Mathf.Tau, 48, centerCol, 2.5f);
        DrawArc(Vector2.Zero, 16f, 0f, Mathf.Tau, 24, centerCol, 2.0f);
        foreach (float s in new[] { -1f, 1f })
        {
            DrawLine(new(s * 24f, 0f), new(s * 104f, 0f), centerCol, 2.0f);
            DrawLine(new(0f, s * 24f), new(0f, s * 104f), centerCol, 2.0f);
        }

        Color hazardYellow = new(0.96f, 0.70f, 0.16f, 0.78f), wallBase = new(0.20f, 0.22f, 0.25f, 1f);
        DrawRect(new(-h, -h, size, 12f), new(0.05f, 0.04f, 0.04f, 0.42f));
        DrawRect(new(-h, -h, 12f, size), new(0.05f, 0.04f, 0.04f, 0.34f));
        DrawRect(new(-h - wallThick, -h - wallThick, size + wallThick * 2f, wallThick), wallBase);
        DrawRect(new(-h - wallThick, h, size + wallThick * 2f, wallThick), wallBase);
        DrawRect(new(-h - wallThick, -h, wallThick, size), wallBase);
        DrawRect(new(h, -h, wallThick, size), wallBase);

        for (float p = -h; p < h; p += 34f)
        {
            float len = Mathf.Min(18f, h - p);
            DrawRect(new(p, -h - 4f, len, 4f), hazardYellow);
            DrawRect(new(p, h, len, 4f), hazardYellow);
            DrawRect(new(-h - 4f, p, 4f, len), hazardYellow);
            DrawRect(new(h, p, 4f, len), hazardYellow);
        }

        DrawRect(arenaRect, new(0.14f, 0.12f, 0.10f, 0.88f), false, 2.5f);
        DrawRect(new(-h - wallThick, -h - wallThick, size + wallThick * 2f, size + wallThick * 2f), new(0.46f, 0.50f, 0.56f, 0.95f), false, 2.5f);

        float co = h + wallThick * 0.5f;
        foreach (var c in new Vector2[] { new(-co, -co), new(co, -co), new(-co, co), new(co, co) })
        {
            var r = new Rect2(c - new Vector2(11f, 11f), new(22f, 22f));
            DrawRect(r, new(0.28f, 0.30f, 0.34f, 1f));
            DrawRect(r, hazardYellow, false, 2.0f);
            DrawCircle(c, 3.5f, new(1.0f, 0.40f, 0.18f, 0.92f));
        }
    }
}
