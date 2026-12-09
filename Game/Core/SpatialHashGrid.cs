using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Core;

public sealed class SpatialHashGrid(float cellSize = 60f)
{
    private readonly float _inv = 1f / cellSize;
    private readonly Dictionary<long, List<int>> _cells = new(256);
    private readonly List<List<int>> _pool = new(256);
    private readonly List<long> _keys = new(256);

    public void Clear()
    {
        for (int i = 0; i < _keys.Count; i++) { var l = _cells[_keys[i]]; l.Clear(); _pool.Add(l); }
        _cells.Clear();
        _keys.Clear();
    }

    public void Insert(int entityIndex, Vector2 pos)
    {
        long key = Pack(Mathf.FloorToInt(pos.X * _inv), Mathf.FloorToInt(pos.Y * _inv));
        if (!_cells.TryGetValue(key, out var bucket))
        {
            bucket = _pool.Count > 0 ? PopPool() : new(16);
            _cells[key] = bucket;
            _keys.Add(key);
        }
        bucket.Add(entityIndex);
    }

    public void Query(Vector2 center, float radius, List<int> results)
    {
        results.Clear();
        int x0 = Mathf.FloorToInt((center.X - radius) * _inv), x1 = Mathf.FloorToInt((center.X + radius) * _inv);
        int y0 = Mathf.FloorToInt((center.Y - radius) * _inv), y1 = Mathf.FloorToInt((center.Y + radius) * _inv);
        for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
                if (_cells.TryGetValue(Pack(cx, cy), out var b))
                    for (int i = 0; i < b.Count; i++) results.Add(b[i]);
    }

    private List<int> PopPool() { var l = _pool[^1]; _pool.RemoveAt(_pool.Count - 1); return l; }
    private static long Pack(int x, int y) => ((long)x << 32) | (uint)y;
}
