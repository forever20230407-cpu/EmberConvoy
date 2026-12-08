using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Core;

/// <summary>
/// Fast 2D Spatial Hash Grid for querying 500+ zombies without per-frame allocations.
/// </summary>
public sealed class SpatialHashGrid
{
    private readonly float _invCellSize;
    private readonly Dictionary<long, List<int>> _cells = new(256);
    private readonly List<List<int>> _pool = new(256);
    private readonly List<long> _activeKeys = new(256);

    public SpatialHashGrid(float cellSize = 60f)
    {
        _invCellSize = 1f / cellSize;
    }

    public void Clear()
    {
        for (int i = 0; i < _activeKeys.Count; i++)
        {
            var list = _cells[_activeKeys[i]];
            list.Clear();
            _pool.Add(list);
        }

        _cells.Clear();
        _activeKeys.Clear();
    }

    public void Insert(int entityIndex, Vector2 pos)
    {
        int cx = Mathf.FloorToInt(pos.X * _invCellSize);
        int cy = Mathf.FloorToInt(pos.Y * _invCellSize);
        long key = Pack(cx, cy);

        if (!_cells.TryGetValue(key, out var bucket))
        {
            if (_pool.Count > 0)
            {
                bucket = _pool[^1];
                _pool.RemoveAt(_pool.Count - 1);
            }
            else
            {
                bucket = new List<int>(16);
            }

            _cells[key] = bucket;
            _activeKeys.Add(key);
        }

        bucket.Add(entityIndex);
    }

    public void Query(Vector2 center, float radius, List<int> results)
    {
        results.Clear();
        int minX = Mathf.FloorToInt((center.X - radius) * _invCellSize);
        int maxX = Mathf.FloorToInt((center.X + radius) * _invCellSize);
        int minY = Mathf.FloorToInt((center.Y - radius) * _invCellSize);
        int maxY = Mathf.FloorToInt((center.Y + radius) * _invCellSize);

        for (int cy = minY; cy <= maxY; cy++)
        {
            for (int cx = minX; cx <= maxX; cx++)
            {
                if (_cells.TryGetValue(Pack(cx, cy), out var bucket))
                {
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        results.Add(bucket[i]);
                    }
                }
            }
        }
    }

    private static long Pack(int x, int y) => ((long)x << 32) | (uint)y;
}
