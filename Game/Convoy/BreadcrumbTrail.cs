using Godot;

namespace ConvoyArena.Convoy;

/// <summary>
/// Fixed-step circular trail buffer recording the lead tractor's path.
/// Trailer carriages sample smoothly by arc-length behind the tractor without physics joints.
/// </summary>
public sealed class BreadcrumbTrail
{
    private struct Sample
    {
        public Vector2 Position;
        public float Angle;
        public float Distance;
    }

    private readonly Sample[] _buffer;
    private readonly float _recordStep;
    private int _head;
    private int _count;

    public BreadcrumbTrail(int capacity = 2048, float recordStepPx = 3.5f)
    {
        _buffer = new Sample[capacity];
        _recordStep = recordStepPx;
    }

    public void Reset(Vector2 startPos, float startAngle, float prefillLength = 480f)
    {
        _head = 0;
        _count = 0;
        Vector2 backDir = -Vector2.FromAngle(startAngle);
        int steps = Mathf.CeilToInt(prefillLength / _recordStep);
        for (int i = steps; i >= 0; i--)
        {
            Vector2 p = startPos + backDir * (i * _recordStep);
            PushRaw(p, startAngle, (steps - i) * _recordStep);
        }
    }

    public void Record(Vector2 pos, float angle)
    {
        if (_count == 0)
        {
            PushRaw(pos, angle, 0f);
            return;
        }

        Sample prev = _buffer[_head];
        float dist = prev.Position.DistanceTo(pos);
        if (dist < _recordStep) return;

        int segments = Mathf.Max(1, Mathf.FloorToInt(dist / _recordStep));
        for (int s = 1; s <= segments; s++)
        {
            float t = (float)s / segments;
            Vector2 p = prev.Position.Lerp(pos, t);
            float a = Mathf.LerpAngle(prev.Angle, angle, t);
            float d = prev.Distance + dist * t;
            PushRaw(p, a, d);
        }
    }

    public void SampleAtDistanceBack(
        float distanceBack,
        Vector2 liveHeadPos,
        float liveHeadAngle,
        out Vector2 pos,
        out float angle)
    {
        if (_count == 0)
        {
            pos = liveHeadPos;
            angle = liveHeadAngle;
            return;
        }

        float liveExtra = _buffer[_head].Position.DistanceTo(liveHeadPos);
        float liveTotalDist = _buffer[_head].Distance + liveExtra;

        if (distanceBack <= liveExtra && liveExtra > 0.001f)
        {
            float t = 1f - (distanceBack / liveExtra);
            pos = _buffer[_head].Position.Lerp(liveHeadPos, t);
            angle = Mathf.LerpAngle(_buffer[_head].Angle, liveHeadAngle, t);
            return;
        }

        float targetDist = liveTotalDist - distanceBack;
        int cap = _buffer.Length;
        int currIdx = _head;

        for (int i = 1; i < _count; i++)
        {
            int prevIdx = (currIdx - 1 + cap) % cap;
            Sample newer = _buffer[currIdx];
            Sample older = _buffer[prevIdx];

            if (older.Distance <= targetDist)
            {
                float span = newer.Distance - older.Distance;
                float t = span > 0.0001f ? Mathf.Clamp((targetDist - older.Distance) / span, 0f, 1f) : 0f;
                pos = older.Position.Lerp(newer.Position, t);
                angle = Mathf.LerpAngle(older.Angle, newer.Angle, t);
                return;
            }

            currIdx = prevIdx;
        }

        Sample oldest = _buffer[currIdx];
        pos = oldest.Position;
        angle = oldest.Angle;
    }

    private void PushRaw(Vector2 pos, float angle, float distance)
    {
        if (_count == 0)
        {
            _head = 0;
            _count = 1;
        }
        else
        {
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count++;
        }

        _buffer[_head] = new Sample
        {
            Position = pos,
            Angle = angle,
            Distance = distance
        };
    }
}
