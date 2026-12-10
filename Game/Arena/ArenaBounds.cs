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
    /// 检测点是否撞墙；若撞墙则输出裁剪后的坐标及每个接触轴指向场内的法线分量。
    /// </summary>
    public bool TryResolveWallHit(Vector2 position, float margin, out Vector2 clampedPos, out Vector2 inwardNormals)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);

        clampedPos = new Vector2(
            Mathf.Clamp(position.X, -limit, limit),
            Mathf.Clamp(position.Y, -limit, limit));
        if (position == clampedPos)
        {
            inwardNormals = Vector2.Zero;
            return false;
        }

        // 另一个轴即使没有越界，只要裁剪后贴在边界，也参与墙角约束。
        inwardNormals = new Vector2(
            clampedPos.X == -limit ? 1f : clampedPos.X == limit ? -1f : 0f,
            clampedPos.Y == -limit ? 1f : clampedPos.Y == limit ? -1f : 0f);
        return true;
    }

    /// <summary>
    /// 从起点沿指定方向投射射线至多 maxDistance，并裁剪到扣除边距后的竞技场边界内。
    /// </summary>
    public Vector2 RaycastSegmentToBounds(Vector2 origin, Vector2 direction, float maxDistance, float margin)
    {
        float limit = Mathf.Max(16f, HalfSize - margin);
        Vector2 start = ClampPoint(origin, margin);
        if (direction.LengthSquared() < 0.0001f || maxDistance <= 0f)
        {
            return start;
        }

        Vector2 dir = direction.Normalized();
        float maxT = maxDistance;

        if (Mathf.Abs(dir.X) > 0.0001f)
        {
            float boundX = dir.X > 0f ? limit : -limit;
            float tX = (boundX - start.X) / dir.X;
            if (tX >= 0f)
            {
                maxT = Mathf.Min(maxT, tX);
            }
        }

        if (Mathf.Abs(dir.Y) > 0.0001f)
        {
            float boundY = dir.Y > 0f ? limit : -limit;
            float tY = (boundY - start.Y) / dir.Y;
            if (tY >= 0f)
            {
                maxT = Mathf.Min(maxT, tY);
            }
        }

        return ClampPoint(start + dir * Mathf.Max(0f, maxT), margin);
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
