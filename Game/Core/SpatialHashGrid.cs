using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// 基于二维网格的空间哈希索引，用于高效查询半径范围内的实体下标。
/// </summary>
public sealed class SpatialHashGrid
{
    private readonly float _inverseCellSize;
    private readonly Dictionary<long, List<int>> _cells = new(256);
    private readonly List<List<int>> _bucketPool = new(256);
    private readonly List<long> _activeKeys = new(256);

    public SpatialHashGrid(float cellSize = 60f)
    {
        _inverseCellSize = 1f / cellSize;
    }

    /// <summary>
    /// 清空本帧所有网格单元并把列表实例归还对象池以复用内存。
    /// </summary>
    public void Clear()
    {
        for (int i = 0; i < _activeKeys.Count; i++)
        {
            long key = _activeKeys[i];
            List<int> bucket = _cells[key];
            bucket.Clear();
            _bucketPool.Add(bucket);
        }

        _cells.Clear();
        _activeKeys.Clear();
    }

    /// <summary>
    /// 将指定实体下标写入对应世界坐标所属的网格单元。
    /// </summary>
    public void Insert(int entityIndex, Vector2 position)
    {
        int cellX = Mathf.FloorToInt(position.X * _inverseCellSize);
        int cellY = Mathf.FloorToInt(position.Y * _inverseCellSize);
        long cellKey = PackCellKey(cellX, cellY);

        if (!_cells.TryGetValue(cellKey, out List<int>? bucket))
        {
            bucket = RentBucket();
            _cells[cellKey] = bucket;
            _activeKeys.Add(cellKey);
        }

        bucket.Add(entityIndex);
    }

    /// <summary>
    /// 查询覆盖指定圆域的所有网格单元，并将候选实体下标写入结果列表。
    /// </summary>
    public void Query(Vector2 center, float radius, List<int> results)
    {
        results.Clear();

        int minCellX = Mathf.FloorToInt((center.X - radius) * _inverseCellSize);
        int maxCellX = Mathf.FloorToInt((center.X + radius) * _inverseCellSize);
        int minCellY = Mathf.FloorToInt((center.Y - radius) * _inverseCellSize);
        int maxCellY = Mathf.FloorToInt((center.Y + radius) * _inverseCellSize);

        for (int cellY = minCellY; cellY <= maxCellY; cellY++)
        {
            for (int cellX = minCellX; cellX <= maxCellX; cellX++)
            {
                long key = PackCellKey(cellX, cellY);
                if (!_cells.TryGetValue(key, out List<int>? bucket))
                {
                    continue;
                }

                for (int i = 0; i < bucket.Count; i++)
                {
                    results.Add(bucket[i]);
                }
            }
        }
    }

    private List<int> RentBucket()
    {
        if (_bucketPool.Count == 0)
        {
            return new List<int>(16);
        }

        int lastIndex = _bucketPool.Count - 1;
        List<int> recycled = _bucketPool[lastIndex];
        _bucketPool.RemoveAt(lastIndex);
        return recycled;
    }

    private static long PackCellKey(int cellX, int cellY)
    {
        return ((long)cellX << 32) | (uint)cellY;
    }
}
