using Godot;

namespace ConvoyArena.Convoy;

/// <summary>
/// 环形路径面包屑记录器：记录主车头行驶轨迹，供后续车厢按车距精确循迹。
/// </summary>
public sealed class BreadcrumbTrail
{
    private readonly record struct TrailSample(Vector2 Position, float Angle, float CumulativeDistance);

    private readonly TrailSample[] _samples;
    private readonly float _recordStepPx;
    private int _headIndex;
    private int _sampleCount;

    public BreadcrumbTrail(int capacity = 2048, float recordStepPx = 3.5f)
    {
        _samples = new TrailSample[capacity];
        _recordStepPx = recordStepPx;
    }

    /// <summary>
    /// 清空历史轨迹，并从起点朝车尾反方向预填充一段直线轨迹以便车厢列队起步。
    /// </summary>
    public void Reset(Vector2 startPosition, float startAngle, float prefillLength = 480f)
    {
        _headIndex = 0;
        _sampleCount = 0;

        Vector2 backwardDir = -Vector2.FromAngle(startAngle);
        int stepCount = Mathf.CeilToInt(prefillLength / _recordStepPx);

        for (int i = stepCount; i >= 0; i--)
        {
            Vector2 samplePos = startPosition + backwardDir * (i * _recordStepPx);
            float sampleDist = (stepCount - i) * _recordStepPx;
            PushSample(samplePos, startAngle, sampleDist);
        }
    }

    /// <summary>
    /// 记录主车头的新位置；若位移跨越多个采样步长，则自动线性插值补齐中间节点。
    /// </summary>
    public void Record(Vector2 position, float angle)
    {
        if (_sampleCount == 0)
        {
            PushSample(position, angle, 0f);
            return;
        }

        TrailSample latest = _samples[_headIndex];
        float movedDistance = latest.Position.DistanceTo(position);
        if (movedDistance < _recordStepPx)
        {
            return;
        }

        int segmentCount = Mathf.Max(1, Mathf.FloorToInt(movedDistance / _recordStepPx));
        for (int segment = 1; segment <= segmentCount; segment++)
        {
            float t = (float)segment / segmentCount;
            Vector2 interpolatedPos = latest.Position.Lerp(position, t);
            float interpolatedAngle = Mathf.LerpAngle(latest.Angle, angle, t);
            float cumulativeDist = latest.CumulativeDistance + movedDistance * t;
            PushSample(interpolatedPos, interpolatedAngle, cumulativeDist);
        }
    }

    /// <summary>
    /// 从当前主车头实时位置向后回溯指定距离，插值得到该处的位置与车体朝向角。
    /// </summary>
    public void SampleAtDistanceBack(
        float distanceBack,
        Vector2 liveHeadPos,
        float liveHeadAngle,
        out Vector2 sampledPos,
        out float sampledAngle)
    {
        if (_sampleCount == 0)
        {
            sampledPos = liveHeadPos;
            sampledAngle = liveHeadAngle;
            return;
        }

        TrailSample headSample = _samples[_headIndex];
        float liveSegmentLength = headSample.Position.DistanceTo(liveHeadPos);

        // 目标距离落在本帧实时车头与最近采样点之间时，直接在此区间内插值。
        if (distanceBack <= liveSegmentLength && liveSegmentLength > 0.001f)
        {
            float t = 1f - distanceBack / liveSegmentLength;
            sampledPos = headSample.Position.Lerp(liveHeadPos, t);
            sampledAngle = Mathf.LerpAngle(headSample.Angle, liveHeadAngle, t);
            return;
        }

        float targetDistance = headSample.CumulativeDistance + liveSegmentLength - distanceBack;
        SampleStoredTrail(targetDistance, out sampledPos, out sampledAngle);
    }

    private void SampleStoredTrail(float targetDistance, out Vector2 sampledPos, out float sampledAngle)
    {
        int capacity = _samples.Length;
        int currentIndex = _headIndex;

        for (int i = 1; i < _sampleCount; i++)
        {
            int olderIndex = (currentIndex - 1 + capacity) % capacity;
            TrailSample newer = _samples[currentIndex];
            TrailSample older = _samples[olderIndex];

            if (older.CumulativeDistance <= targetDistance)
            {
                float span = newer.CumulativeDistance - older.CumulativeDistance;
                float t = span > 0.0001f
                    ? Mathf.Clamp((targetDistance - older.CumulativeDistance) / span, 0f, 1f)
                    : 0f;

                sampledPos = older.Position.Lerp(newer.Position, t);
                sampledAngle = Mathf.LerpAngle(older.Angle, newer.Angle, t);
                return;
            }

            currentIndex = olderIndex;
        }

        sampledPos = _samples[currentIndex].Position;
        sampledAngle = _samples[currentIndex].Angle;
    }

    private void PushSample(Vector2 position, float angle, float cumulativeDistance)
    {
        if (_sampleCount == 0)
        {
            _headIndex = 0;
            _sampleCount = 1;
        }
        else
        {
            _headIndex = (_headIndex + 1) % _samples.Length;
            if (_sampleCount < _samples.Length)
            {
                _sampleCount++;
            }
        }

        _samples[_headIndex] = new TrailSample(position, angle, cumulativeDistance);
    }
}
