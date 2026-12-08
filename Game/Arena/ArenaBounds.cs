using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Arena;

/// <summary>
/// Pure square combat arena with zero obstacles.
/// Centered at (0, 0) spanning [-HalfSize, +HalfSize] on both X and Y axes.
/// </summary>
public sealed class ArenaBounds
{
    public float HalfSize { get; }
    public Rect2 Rect => new(-HalfSize, -HalfSize, HalfSize * 2f, HalfSize * 2f);

    public ArenaBounds(float halfSize = GameConfig.ArenaHalfSize)
    {
        HalfSize = halfSize;
    }

    public Vector2 ClampPoint(Vector2 pos, float margin)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);
        return new Vector2(
            Mathf.Clamp(pos.X, -limit, limit),
            Mathf.Clamp(pos.Y, -limit, limit));
    }

    public bool IsOutside(Vector2 pos, float margin = 0f)
    {
        float limit = HalfSize - margin;
        return pos.X < -limit || pos.X > limit || pos.Y < -limit || pos.Y > limit;
    }

    /// <summary>
    /// Checks whether a circle of radius `margin` penetrates any of the 4 square perimeter walls.
    /// Returns the summed inward normal and maximum penetration depth for smooth wall-sliding.
    /// </summary>
    public bool TryResolveWallHit(
        Vector2 pos,
        float margin,
        out Vector2 clampedPos,
        out Vector2 inwardNormal,
        out float penetration)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);
        Vector2 n = Vector2.Zero;
        float pen = 0f;

        if (pos.X < -limit)
        {
            n.X += 1f;
            pen = Mathf.Max(pen, -limit - pos.X);
        }
        else if (pos.X > limit)
        {
            n.X -= 1f;
            pen = Mathf.Max(pen, pos.X - limit);
        }

        if (pos.Y < -limit)
        {
            n.Y += 1f;
            pen = Mathf.Max(pen, -limit - pos.Y);
        }
        else if (pos.Y > limit)
        {
            n.Y -= 1f;
            pen = Mathf.Max(pen, pos.Y - limit);
        }

        if (pen <= 0f)
        {
            clampedPos = pos;
            inwardNormal = Vector2.Zero;
            penetration = 0f;
            return false;
        }

        clampedPos = new Vector2(
            Mathf.Clamp(pos.X, -limit, limit),
            Mathf.Clamp(pos.Y, -limit, limit));
        inwardNormal = n.Normalized();
        penetration = pen;
        return true;
    }

    /// <summary>
    /// Samples an enemy spawn point along the inner perimeter band of the square arena,
    /// keeping a safe minimum distance away from the player's convoy lead.
    /// </summary>
    public Vector2 SamplePerimeterSpawn(Vector2 avoidPos, float minDistFromAvoid = 280f)
    {
        float edgeMargin = 26f;
        float bandDepth = 95f;
        float minDistSq = minDistFromAvoid * minDistFromAvoid;

        Vector2 best = Vector2.Zero;
        float bestDistSq = -1f;

        for (int attempt = 0; attempt < 12; attempt++)
        {
            int side = (int)(GD.Randi() % 4u);
            float along = (float)GD.RandRange(-(HalfSize - edgeMargin), HalfSize - edgeMargin);
            float depth = (float)GD.RandRange(edgeMargin, edgeMargin + bandDepth);

            Vector2 cand = side switch
            {
                0 => new Vector2(along, -HalfSize + depth), // North wall
                1 => new Vector2(along, HalfSize - depth),  // South wall
                2 => new Vector2(-HalfSize + depth, along), // West wall
                _ => new Vector2(HalfSize - depth, along)   // East wall
            };

            float d2 = cand.DistanceSquaredTo(avoidPos);
            if (d2 >= minDistSq)
            {
                return cand;
            }
            if (d2 > bestDistSq)
            {
                bestDistSq = d2;
                best = cand;
            }
        }

        return best;
    }
}
