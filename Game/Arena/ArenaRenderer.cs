using Godot;

namespace ConvoyArena.Arena;

/// <summary>
/// 07 号转运站。整块地景按相机可见外沿留出 120 单位，防撞带对准 ArenaBounds。
/// 固定物全部烘焙到地面，扬沙、烟与路灯单独更新，不参与碰撞或游戏随机序列。
/// </summary>
public partial class ArenaRenderer : Node2D
{
    private const float AuthoredHalfSize = 680f;
    private const float PlateHalfSize = 800f;
    private Texture2D? _floor;
    private Texture2D? _sand;
    private float _scale = 1f;

    public void Initialize(ArenaBounds bounds, Texture2D? floorTile, Texture2D? outerTile)
    {
        _scale = bounds.HalfSize / AuthoredHalfSize;
        _floor = floorTile;
        _sand = outerTile;
        TextureFilter = TextureFilterEnum.Nearest;
        TextureRepeat = TextureRepeatEnum.Enabled;
        ZIndex = -100;

        AddChild(new Atmosphere
        {
            Scale = Vector2.One * _scale,
            TextureRepeat = TextureRepeatEnum.Disabled,
            Wisp = GD.Load<Texture2D>("res://Assets/Sprites/Ground/wind.png")
        });
        QueueRedraw();
    }

    public override void _Draw()
    {
        float radius = PlateHalfSize * _scale;
        if (_sand != null)
        {
            // Leave the centre clear to avoid shading the entire floor twice.
            const float pad = 1300f;
            float edge = radius + pad;
            DrawTextureRect(_sand, new Rect2(-edge, -edge, edge * 2f, pad), true);
            DrawTextureRect(_sand, new Rect2(-edge, radius, edge * 2f, pad), true);
            DrawTextureRect(_sand, new Rect2(-edge, -radius, pad, radius * 2f), true);
            DrawTextureRect(_sand, new Rect2(radius, -radius, pad, radius * 2f), true);
        }
        if (_floor != null)
            DrawTextureRect(_floor, new Rect2(-radius, -radius, radius * 2f, radius * 2f), false);
    }

    private sealed partial class Atmosphere : Node2D
    {
        private static readonly Vector2[] Vents =
        {
            new(-498, -744), new(711, -396), new(754, -297), new(-715, 432), new(622, 714)
        };

        private static readonly Vector2[] Grates =
        {
            new(-159, -330), new(294, -52), new(411, -498), new(-529, 501), new(509, 354)
        };

        // Residual heat on the shoulders. All weather passes stay below decals, warnings and actors.
        private static readonly Vector2[] Smouldering =
        {
            new(164, -118), new(-109, -500), new(313, 366), new(-329, 369), new(-524, 567)
        };

        public Texture2D? Wisp;
        private float _time;
        private int _frame;
        private Rect2 _visible;

        public override void _Process(double delta)
        {
            _time += (float)delta;
            int tick = (int)(_time * 24f);
            if (_frame == tick) return;
            _frame = tick;
            QueueRedraw();
        }

        public override void _Draw()
        {
            Transform2D inverse = GetGlobalTransformWithCanvas().AffineInverse();
            _visible = (inverse * GetViewportRect()).Grow(130f);

            // Coherent wind towards the lower left, like the menu's floating ash.
            for (int i = 0; i < 126; i++)
            {
                float phase = Mathf.PosMod(i * .618034f + _time * (.11f + .014f * (i % 5)), 1f);
                float x = Mathf.PosMod(i * 557f - _time * (16f + i % 23), 1560f) - 780f;
                float y = Mathf.PosMod(i * 273f + _time * (3f + i % 6), 1550f) - 775f;
                Vector2 p = new(x, y + 2f * Mathf.Sin(phase * Mathf.Tau));
                if (!_visible.HasPoint(p)) continue;
                float fade = Mathf.Sin(phase * Mathf.Pi);
                if (i % 4 == 0)
                    Cloud(p, 94f + i % 9 * 14f, 23f + i % 7 * 4f,
                        new Color(.77f, .57f, .37f, .076f * fade));
                else
                    DrawRect(new Rect2(p.Round(), new Vector2(i % 6 == 0 ? 1.8f : .9f, .65f)),
                        new Color(.82f, .65f, .43f, .37f * fade));
            }

            foreach (Vector2 grate in Grates)
            {
                if (!_visible.HasPoint(grate)) continue;
                float heat = .06f + .024f * Mathf.Sin(_time * 2.34f + grate.X);
                Cloud(grate, 96f, 32f, new Color(1f, .38f, .09f, heat));
                float t = Mathf.PosMod(_time * .27f + grate.Y * .07f, 1f);
                Vector2 drift = new(-35f * t * t, -23f * t);
                Cloud(grate + drift, 38f + 27f * t, 12f + 18f * t,
                    new Color(.61f, .56f, .49f, .089f * Mathf.Sin(t * Mathf.Pi)));
            }

            foreach (Vector2 vent in Vents)
                if (_visible.HasPoint(vent)) Smoke(vent, 1f);
            foreach (Vector2 wreck in Smouldering)
            {
                if (!_visible.HasPoint(wreck)) continue;
                Smoke(wreck, .46f);
                Beacon(wreck, .38f + .22f * Mathf.Sin(11f * _time + wreck.X));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = -600; k <= 600; k += 240)
                {
                    float t = _time * 2.76f + k * .007f + side;
                    float brightness = Mathf.Sin(t) > .5f ? .96f : .38f;
                    if (Mathf.Sin(t * .83f) * Mathf.Cos(t * 17f) > .84f) brightness = .14f;
                    Beacon(new Vector2(k, side * 686f - 6f), brightness);
                    Beacon(new Vector2(side * 685f, k), brightness);
                }
            }
        }

        private void Smoke(Vector2 p, float scale)
        {
            for (int i = 0; i < 7; i++)
            {
                float t = Mathf.PosMod(_time * .23f + p.X * .13f + i / 7f, 1f);
                float width = (12f + t * 42f) * scale;
                Vector2 drift = new(-46f * t * t + 4f * Mathf.Sin(8f * t + _time), -57f * t);
                Cloud(p + drift * scale, width, width * .89f, new Color(.082f, .084f, .10f, .41f * (1f - t)));
            }
        }

        private void Beacon(Vector2 p, float brightness)
        {
            if (!_visible.HasPoint(p)) return;
            Cloud(p, 24f, 18f, new Color(1f, .37f, .08f, brightness * .34f));
            DrawRect(new Rect2(p - Vector2.One, 2f * Vector2.One), new Color(1f, .56f, .19f, brightness));
        }

        private void Cloud(Vector2 p, float width, float height, Color tint)
        {
            if (Wisp == null) return;
            Vector2 size = new(width, height);
            DrawTextureRect(Wisp, new Rect2(p - size * .5f, size), false, tint);
        }
    }
}
