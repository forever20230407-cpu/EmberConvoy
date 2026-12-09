using Godot;

namespace ConvoyArena.Convoy;

public sealed class BreadcrumbTrail(int capacity = 2048, float recordStepPx = 3.5f)
{
    private readonly record struct Sample(Vector2 Pos, float Angle, float Dist);

    private readonly Sample[] _buf = new Sample[capacity];
    private readonly float _step = recordStepPx;
    private int _head, _count;

    public void Reset(Vector2 startPos, float startAngle, float prefillLength = 480f)
    {
        _head = _count = 0;
        Vector2 back = -Vector2.FromAngle(startAngle);
        int steps = Mathf.CeilToInt(prefillLength / _step);
        for (int i = steps; i >= 0; i--)
            Push(startPos + back * (i * _step), startAngle, (steps - i) * _step);
    }

    public void Record(Vector2 pos, float angle)
    {
        if (_count == 0) { Push(pos, angle, 0f); return; }
        Sample prev = _buf[_head];
        float dist = prev.Pos.DistanceTo(pos);
        if (dist < _step) return;
        int segs = Mathf.Max(1, Mathf.FloorToInt(dist / _step));
        for (int s = 1; s <= segs; s++)
        {
            float t = (float)s / segs;
            Push(prev.Pos.Lerp(pos, t), Mathf.LerpAngle(prev.Angle, angle, t), prev.Dist + dist * t);
        }
    }

    public void SampleAtDistanceBack(float distanceBack, Vector2 liveHeadPos, float liveHeadAngle, out Vector2 pos, out float angle)
    {
        if (_count == 0) { pos = liveHeadPos; angle = liveHeadAngle; return; }
        Sample head = _buf[_head];
        float liveExtra = head.Pos.DistanceTo(liveHeadPos);
        if (distanceBack <= liveExtra && liveExtra > 0.001f)
        {
            float t = 1f - distanceBack / liveExtra;
            pos = head.Pos.Lerp(liveHeadPos, t);
            angle = Mathf.LerpAngle(head.Angle, liveHeadAngle, t);
            return;
        }

        float targetDist = head.Dist + liveExtra - distanceBack;
        int cap = _buf.Length, curr = _head;
        for (int i = 1; i < _count; i++)
        {
            int prev = (curr - 1 + cap) % cap;
            Sample newer = _buf[curr], older = _buf[prev];
            if (older.Dist <= targetDist)
            {
                float span = newer.Dist - older.Dist;
                float t = span > 0.0001f ? Mathf.Clamp((targetDist - older.Dist) / span, 0f, 1f) : 0f;
                pos = older.Pos.Lerp(newer.Pos, t);
                angle = Mathf.LerpAngle(older.Angle, newer.Angle, t);
                return;
            }
            curr = prev;
        }
        pos = _buf[curr].Pos;
        angle = _buf[curr].Angle;
    }

    private void Push(Vector2 pos, float angle, float dist)
    {
        if (_count == 0) { _head = 0; _count = 1; }
        else { _head = (_head + 1) % _buf.Length; if (_count < _buf.Length) _count++; }
        _buf[_head] = new(pos, angle, dist);
    }
}
