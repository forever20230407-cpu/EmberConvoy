using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Arena;

/// <summary>
/// 矩形竞技场边界工具：负责坐标裁剪、越界判断、墙面碰撞法线计算以及周边刷怪采样。
/// </summary>
public sealed class ArenaBounds
{
    public float HalfSize { get; }

    public Rect2 Rect => new(-HalfSize, -HalfSize, HalfSize * 2f, HalfSize * 2f);

    public ArenaBounds(float halfSize = GameConfig.ArenaHalfSize)
    {
        HalfSize = halfSize;
    }

    /// <summary>
    /// 将坐标限制在扣除边距后的竞技场内部区域。
    /// </summary>
    public Vector2 ClampPoint(Vector2 position, float margin)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);
        return new Vector2(
            Mathf.Clamp(position.X, -limit, limit),
            Mathf.Clamp(position.Y, -limit, limit));
    }

    /// <summary>
    /// 判断坐标是否超出了带边距的竞技场边界。
    /// </summary>
    public bool IsOutside(Vector2 position, float margin = 0f)
    {
        float limit = HalfSize - margin;
        return position.X < -limit || position.X > limit || position.Y < -limit || position.Y > limit;
    }

    /// <summary>
    /// 检测点是否撞墙；若撞墙则输出裁剪后的坐标及指向场内的单位法线。
    /// </summary>
    public bool TryResolveWallHit(Vector2 position, float margin, out Vector2 clampedPos, out Vector2 inwardNormal)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);

        float normalX = position.X < -limit ? 1f : position.X > limit ? -1f : 0f;
        float normalY = position.Y < -limit ? 1f : position.Y > limit ? -1f : 0f;
        var rawNormal = new Vector2(normalX, normalY);

        if (rawNormal == Vector2.Zero)
        {
            clampedPos = position;
            inwardNormal = Vector2.Zero;
            return false;
        }

        clampedPos = new Vector2(
            Mathf.Clamp(position.X, -limit, limit),
            Mathf.Clamp(position.Y, -limit, limit));
        inwardNormal = rawNormal.Normalized();
        return true;
    }

    /// <summary>
    /// 在竞技场四周边缘内带随机采样出生点，尽量远离车头避免贴脸刷怪。
    /// </summary>
    public Vector2 SamplePerimeterSpawn(Vector2 avoidPosition, float minDistance = 280f)
    {
        const float edgePadding = 26f;
        const float bandWidth = 95f;

        float minDistSq = minDistance * minDistance;
        float bestDistSq = -1f;
        Vector2 bestCandidate = Vector2.Zero;

        for (int attempt = 0; attempt < 12; attempt++)
        {
            float alongEdge = (float)GD.RandRange(-(HalfSize - edgePadding), HalfSize - edgePadding);
            float depthFromWall = (float)GD.RandRange(edgePadding, edgePadding + bandWidth);

            Vector2 candidate = (GD.Randi() % 4u) switch
            {
                0 => new Vector2(alongEdge, -HalfSize + depthFromWall),
                1 => new Vector2(alongEdge, HalfSize - depthFromWall),
                2 => new Vector2(-HalfSize + depthFromWall, alongEdge),
                _ => new Vector2(HalfSize - depthFromWall, alongEdge)
            };

            float distanceSq = candidate.DistanceSquaredTo(avoidPosition);
            if (distanceSq >= minDistSq)
            {
                return candidate;
            }

            if (distanceSq > bestDistSq)
            {
                bestDistSq = distanceSq;
                bestCandidate = candidate;
            }
        }

        return bestCandidate;
    }
}
