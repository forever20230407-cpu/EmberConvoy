using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Arena;

public sealed class ArenaBounds(float halfSize = GameConfig.ArenaHalfSize)
{
    public float HalfSize { get; } = halfSize;
    public Rect2 Rect => new(-HalfSize, -HalfSize, HalfSize * 2f, HalfSize * 2f);

    public Vector2 ClampPoint(Vector2 pos, float margin)
    {
        float lim = Mathf.Max(16f, HalfSize - margin);
        return new(Mathf.Clamp(pos.X, -lim, lim), Mathf.Clamp(pos.Y, -lim, lim));
    }

    public bool IsOutside(Vector2 pos, float margin = 0f)
    {
        float lim = HalfSize - margin;
        return pos.X < -lim || pos.X > lim || pos.Y < -lim || pos.Y > lim;
    }

    public bool TryResolveWallHit(Vector2 pos, float margin, out Vector2 clampedPos, out Vector2 inwardNormal)
    {
        float lim = Mathf.Max(16f, HalfSize - margin);
        Vector2 n = new(pos.X < -lim ? 1f : pos.X > lim ? -1f : 0f, pos.Y < -lim ? 1f : pos.Y > lim ? -1f : 0f);
        if (n == Vector2.Zero) { clampedPos = pos; inwardNormal = Vector2.Zero; return false; }
        clampedPos = new(Mathf.Clamp(pos.X, -lim, lim), Mathf.Clamp(pos.Y, -lim, lim));
        inwardNormal = n.Normalized();
        return true;
    }

    public Vector2 SamplePerimeterSpawn(Vector2 avoidPos, float minDist = 280f)
    {
        const float edge = 26f, band = 95f;
        float minSq = minDist * minDist, bestSq = -1f;
        Vector2 best = Vector2.Zero;
        for (int i = 0; i < 12; i++)
        {
            float along = (float)GD.RandRange(-(HalfSize - edge), HalfSize - edge), depth = (float)GD.RandRange(edge, edge + band);
            Vector2 cand = (GD.Randi() % 4u) switch
            {
                0 => new(along, -HalfSize + depth), 1 => new(along, HalfSize - depth),
                2 => new(-HalfSize + depth, along), _ => new(HalfSize - depth, along)
            };
            float d2 = cand.DistanceSquaredTo(avoidPos);
            if (d2 >= minSq) return cand;
            if (d2 > bestSq) { bestSq = d2; best = cand; }
        }
        return best;
    }
}
