using Godot;

namespace ConvoyArena.Rendering;

/// <summary>
/// 地面持久痕迹图层：以环形缓冲管理车辙印、漂移焦痕与僵尸血渍/焦坑，并随时间渐隐。
/// </summary>
public partial class GroundDecalLayer : Node2D
{
    private struct TrackDecal
    {
        public Vector2 StartPos;
        public Vector2 EndPos;
        public Color Color;
        public float Width;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct SplatDecal
    {
        public Vector2 Position;
        public Color Color;
        public float Radius;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct CraterDecal
    {
        public Vector2 Position;
        public float Radius;
        public float Seed;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private struct BossScorchDecal
    {
        public Vector2 Position;
        public float Radius;
        public float Seed;
        public float Age;
        public float MaxAge;
        public bool Active;
    }

    private readonly TrackDecal[] _tracks = new TrackDecal[1200];
    private readonly SplatDecal[] _splats = new SplatDecal[360];
    private readonly CraterDecal[] _craters = new CraterDecal[64];
    private readonly BossScorchDecal[] _bossScorches = new BossScorchDecal[4];
    private readonly Vector2[] _scorchTri = new Vector2[3];
    private int _trackHead;
    private int _splatHead;
    private int _craterHead;
    private int _bossScorchHead;

    public void Initialize()
    {
        ZIndex = -50;
    }

    public void ClearAll()
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            _tracks[i].Active = false;
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            _splats[i].Active = false;
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            _craters[i].Active = false;
        }

        for (int i = 0; i < _bossScorches.Length; i++)
        {
            _bossScorches[i].Active = false;
        }

        _trackHead = 0;
        _splatHead = 0;
        _craterHead = 0;
        _bossScorchHead = 0;
        QueueRedraw();
    }

    public void AddTireTrack(Vector2 startPos, Vector2 endPos, bool isDrifting, bool isNitroActive)
    {
        Color color;
        if (isNitroActive)
        {
            color = new Color(0.95f, 0.48f, 0.14f, 0.42f);
        }
        else if (isDrifting)
        {
            color = new Color(0.09f, 0.08f, 0.07f, 0.50f);
        }
        else
        {
            color = new Color(0.14f, 0.12f, 0.10f, 0.24f);
        }

        _tracks[_trackHead] = new TrackDecal
        {
            StartPos = startPos,
            EndPos = endPos,
            Color = color,
            Width = isDrifting ? 2.5f : 1.7f,
            Age = 0f,
            MaxAge = isDrifting ? 10f : 6f,
            Active = true
        };

        _trackHead = (_trackHead + 1) % _tracks.Length;
    }

    public void AddSplat(Vector2 position, float radius, Color color, float maxAge = 14f)
    {
        _splats[_splatHead] = new SplatDecal
        {
            Position = position,
            Radius = radius,
            Color = color,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _splatHead = (_splatHead + 1) % _splats.Length;
    }

    /// <summary>
    /// 添加带放射焦痕与短暂余烬炽热的炮击弹坑贴花。
    /// </summary>
    public void AddCrater(Vector2 position, float radius, float maxAge = 18f)
    {
        _craters[_craterHead] = new CraterDecal
        {
            Position = position,
            Radius = radius,
            Seed = GD.Randf() * Mathf.Tau,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _craterHead = (_craterHead + 1) % _craters.Length;
    }

    /// <summary>
    /// 添加首领毁灭后遗留在地面上的巨型焦痕弹坑（含放射焦裂纹与持续余烬炽光）。
    /// </summary>
    public void AddBossScorch(Vector2 position, float radius, float maxAge = 45f)
    {
        _bossScorches[_bossScorchHead] = new BossScorchDecal
        {
            Position = position,
            Radius = radius,
            Seed = GD.Randf() * Mathf.Tau,
            Age = 0f,
            MaxAge = maxAge,
            Active = true
        };

        _bossScorchHead = (_bossScorchHead + 1) % _bossScorches.Length;
    }

    public void Step(float deltaTime)
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            if (!_tracks[i].Active)
            {
                continue;
            }

            _tracks[i].Age += deltaTime;
            if (_tracks[i].Age >= _tracks[i].MaxAge)
            {
                _tracks[i].Active = false;
            }
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            if (!_splats[i].Active)
            {
                continue;
            }

            _splats[i].Age += deltaTime;
            if (_splats[i].Age >= _splats[i].MaxAge)
            {
                _splats[i].Active = false;
            }
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            if (!_craters[i].Active)
            {
                continue;
            }

            _craters[i].Age += deltaTime;
            if (_craters[i].Age >= _craters[i].MaxAge)
            {
                _craters[i].Active = false;
            }
        }

        for (int i = 0; i < _bossScorches.Length; i++)
        {
            if (!_bossScorches[i].Active)
            {
                continue;
            }

            _bossScorches[i].Age += deltaTime;
            if (_bossScorches[i].Age >= _bossScorches[i].MaxAge)
            {
                _bossScorches[i].Active = false;
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _bossScorches.Length; i++)
        {
            ref BossScorchDecal scorch = ref _bossScorches[i];
            if (!scorch.Active)
            {
                continue;
            }

            DrawBossScorch(ref scorch);
        }

        for (int i = 0; i < _craters.Length; i++)
        {
            ref CraterDecal crater = ref _craters[i];
            if (!crater.Active)
            {
                continue;
            }

            DrawCrater(ref crater);
        }

        for (int i = 0; i < _splats.Length; i++)
        {
            ref SplatDecal splat = ref _splats[i];
            if (!splat.Active)
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((splat.Age - splat.MaxAge * 0.6f) / (splat.MaxAge * 0.4f), 0f, 1f);
            Color drawColor = splat.Color;
            drawColor.A *= 1f - fadeProgress;
            DrawCircle(splat.Position, splat.Radius, drawColor);
        }

        for (int i = 0; i < _tracks.Length; i++)
        {
            ref TrackDecal track = ref _tracks[i];
            if (!track.Active)
            {
                continue;
            }

            float fadeProgress = Mathf.Clamp((track.Age - track.MaxAge * 0.55f) / (track.MaxAge * 0.45f), 0f, 1f);
            Color drawColor = track.Color;
            drawColor.A *= 1f - fadeProgress;
            DrawLine(track.StartPos, track.EndPos, drawColor, track.Width);
        }
    }

    private void DrawCrater(ref CraterDecal crater)
    {
        float fadeProgress = Mathf.Clamp((crater.Age - crater.MaxAge * 0.65f) / (crater.MaxAge * 0.35f), 0f, 1f);
        float alpha = 1f - fadeProgress;
        float r = crater.Radius;

        // 1. 外围不规则焦黑烟熏扩散与放射状焦痕射线
        Color sootColor = new(0.08f, 0.06f, 0.05f, 0.36f * alpha);
        DrawCircle(crater.Position, r * 1.15f, sootColor);

        Color rayColor = new(0.07f, 0.05f, 0.04f, 0.42f * alpha);
        for (int k = 0; k < 7; k++)
        {
            float angle = crater.Seed + k * (Mathf.Tau / 7f) + Mathf.Sin(crater.Seed * 3.1f + k * 2.3f) * 0.24f;
            float rayLen = r * (1.28f + 0.36f * Mathf.Abs(Mathf.Sin(crater.Seed + k * 1.9f)));
            Vector2 dir = Vector2.FromAngle(angle);
            DrawLine(crater.Position + dir * (r * 0.25f), crater.Position + dir * rayLen, rayColor, 2.6f);
        }

        // 2. 翻起沙土边缘高光圈 + 深色弹坑凹槽
        DrawArc(crater.Position, r * 0.66f, 0f, Mathf.Tau, 20, new Color(0.36f, 0.27f, 0.19f, 0.45f * alpha), 2.4f);
        DrawCircle(crater.Position, r * 0.56f, new Color(0.06f, 0.045f, 0.035f, 0.68f * alpha));
        DrawCircle(crater.Position + new Vector2(1.2f, 1.2f), r * 0.34f, new Color(0.03f, 0.025f, 0.02f, 0.72f * alpha));

        // 3. 落地后 1.2s 内中心残留炙热余烬，缓慢冷却变暗
        if (crater.Age < 1.25f)
        {
            float heat = 1f - crater.Age / 1.25f;
            float heatSq = heat * heat;
            DrawCircle(crater.Position, r * 0.36f, new Color(0.95f, 0.34f, 0.08f, 0.48f * heatSq));
            DrawCircle(crater.Position, r * 0.18f, new Color(1f, 0.72f, 0.24f, 0.60f * heatSq));
        }
    }

    private void DrawBossScorch(ref BossScorchDecal scorch)
    {
        float fadeProgress = Mathf.Clamp((scorch.Age - scorch.MaxAge * 0.78f) / (scorch.MaxAge * 0.22f), 0f, 1f);
        float alpha = 1f - fadeProgress;
        float r = scorch.Radius;
        Vector2 pos = scorch.Position;

        // 1. 巨幅外围烟熏扩散区与不规则焦黑瓣片
        DrawCircle(pos, r * 1.24f, new Color(0.06f, 0.045f, 0.038f, 0.24f * alpha));
        DrawCircle(pos, r * 0.98f, new Color(0.05f, 0.038f, 0.032f, 0.46f * alpha));
        for (int lobe = 0; lobe < 8; lobe++)
        {
            float a = scorch.Seed + lobe * (Mathf.Tau / 8f) + Mathf.Sin(scorch.Seed * 2.1f + lobe) * 0.25f;
            float dist = r * (0.44f + 0.22f * Mathf.Abs(Mathf.Cos(scorch.Seed + lobe * 1.7f)));
            float lobeR = r * (0.36f + 0.14f * Mathf.Abs(Mathf.Sin(scorch.Seed * 1.4f + lobe * 2.3f)));
            DrawCircle(pos + Vector2.FromAngle(a) * dist, lobeR, new Color(0.05f, 0.038f, 0.030f, 0.34f * alpha));
        }

        // 2. 14 道尖尾渐变放射状焦灼冲击痕（宽根部向尖端收束，避免生硬等宽细线）
        const int rayCount = 14;
        for (int k = 0; k < rayCount; k++)
        {
            float angle = scorch.Seed + k * (Mathf.Tau / rayCount) + Mathf.Sin(scorch.Seed * 3.3f + k * 2.1f) * 0.18f;
            bool isMajor = (k & 1) == 0;
            float rayLen = r * ((isMajor ? 1.26f : 1.02f) + 0.28f * Mathf.Abs(Mathf.Sin(scorch.Seed + k * 1.6f)));
            float baseHalfW = r * (isMajor ? 0.085f : 0.052f);
            Vector2 dir = Vector2.FromAngle(angle);
            Vector2 side = dir.Orthogonal();
            float bend = Mathf.Sin(scorch.Seed * 2.5f + k * 3.1f) * (r * 0.05f);

            Vector2 root = pos + dir * (r * 0.34f);
            Vector2 tip = pos + dir * rayLen + side * bend;
            _scorchTri[0] = root - side * baseHalfW;
            _scorchTri[1] = root + side * baseHalfW;
            _scorchTri[2] = tip;
            Color rayColor = new(0.045f, 0.032f, 0.026f, (isMajor ? 0.56f : 0.38f) * alpha);
            DrawColoredPolygon(_scorchTri, rayColor);
        }

        // 3. 翻起焦土外唇与深层炸坑凹腔
        DrawArc(pos, r * 0.72f, 0f, Mathf.Tau, 32, new Color(0.38f, 0.26f, 0.17f, 0.50f * alpha), 4.0f);
        DrawArc(pos, r * 0.64f, 0f, Mathf.Tau, 32, new Color(0.14f, 0.09f, 0.06f, 0.68f * alpha), 3.0f);
        DrawCircle(pos, r * 0.58f, new Color(0.042f, 0.032f, 0.026f, 0.80f * alpha));
        DrawCircle(pos + new Vector2(2.5f, 2.5f), r * 0.38f, new Color(0.022f, 0.018f, 0.014f, 0.86f * alpha));

        // 4. 爆炸后 6.5 秒内核心与焦裂纹残留炽热熔红余烬，随时间缓慢冷却
        const float heatDuration = 6.5f;
        if (scorch.Age < heatDuration)
        {
            float heat = 1f - scorch.Age / heatDuration;
            float heatGlow = heat * heat;
            DrawCircle(pos, r * 0.44f, new Color(0.92f, 0.28f, 0.06f, 0.44f * heatGlow));
            DrawCircle(pos, r * 0.25f, new Color(1f, 0.62f, 0.16f, 0.62f * heatGlow));
            DrawCircle(pos, r * 0.12f, new Color(1f, 0.90f, 0.52f, 0.58f * heatGlow * heat));

            for (int c = 0; c < 7; c++)
            {
                float crackAngle = scorch.Seed + c * (Mathf.Tau / 7f);
                Vector2 dir = Vector2.FromAngle(crackAngle);
                Vector2 side = dir.Orthogonal();
                float len = r * (0.44f + 0.18f * (c % 2));
                Vector2 mid = pos + dir * (len * 0.52f) + side * ((c % 2 == 0 ? 1f : -1f) * 6f);
                Vector2 end = pos + dir * len;
                Color crackOuter = new(0.95f, 0.34f, 0.08f, 0.56f * heatGlow);
                Color crackInner = new(1f, 0.78f, 0.28f, 0.64f * heatGlow * heat);
                DrawLine(pos + dir * (r * 0.10f), mid, crackOuter, 3.2f);
                DrawLine(mid, end, crackOuter, 1.8f);
                DrawLine(pos + dir * (r * 0.10f), mid, crackInner, 1.4f);
            }
        }
    }
}
