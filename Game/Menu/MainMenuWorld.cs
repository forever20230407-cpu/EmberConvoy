using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Menu;

/// <summary>
/// 动态主菜单高精细像素世界（High-bit Pixel Art）：
/// 逻辑坐标（基准 640×360）与渲染分辨率（原生 PixelScale = 1f -> 1280×720）完全解耦，
/// 保持原有构图、公路宽度、车队比例与行驶节奏不变，同时以最近邻原生像素呈现精细机械与光影层次。
/// </summary>
public partial class MainMenuWorld : Control
{
    private const float PixelScale = 1f;            // 原生高精细像素渲染（1280x720 -> 1280x720）
    private const float LogicalDesignScale = 2f;    // 逻辑坐标系相对于 1280x720 的基准比例（640x360）
    private const float RoadSpeed = 30f;            // 逻辑像素/秒，速度与原版完全一致
    private const float LogicalRoadWidth = 160f;    // 公路贴图在逻辑空间中的标准宽度
    private const float LogicalRoadPeriod = 256f;   // 公路贴图在逻辑空间中的垂直循环周期
    private const float LogicalSandPeriod = 128f;   // 地表贴图在逻辑空间中的循环周期
    private const float WrapMarginTop = 120f;
    private const float WrapMarginBottom = 120f;

    private static readonly Vector2 DuskShadowStep = new(-0.56f, 0.34f);
    private static readonly Color DuskShadowColor = new(0.028f, 0.030f, 0.044f, 0.145f);
    private static readonly Color WorldSandTint = new(0.35f, 0.30f, 0.25f, 1f);
    private static readonly Color WorldRoadTint = new(0.84f, 0.80f, 0.77f, 1f);
    // 车队作为视觉主体保持清晰结构与微暖暮色受光，路边环境略暗以形成自然主次层次
    private static readonly Color ConvoyTint = new(0.96f, 0.92f, 0.88f, 1f);
    private static readonly Color PropTint = new(0.85f, 0.82f, 0.79f, 1f);

    private sealed class ConvoySlot
    {
        public string AssetKey = "";
        public float BaseOffsetY;
        public float FrontHitchDist;
        public float RearHitchDist;
        public float SwayAmp;
        public float SwayPhase;
        public float SwaySecondaryPhase;
        public Vector2 Position;
        public float Angle;
        public float BounceZ;
    }

    private sealed class RoadsideProp
    {
        public string AssetKey = "";
        public float RelX;
        public float Y;
        public float Angle;
        public float Scale = 1f;
        public bool IsPole;
        public bool IsLarge;
        public bool RightSide;
    }

    private struct DustParticle
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public float Age;
        public float Lifetime;
        public float Size;
        public Color BaseColor;
        public bool IsEmber;
        public bool IsTireDust;
    }

    private sealed partial class GroundCanvasNode : Node2D
    {
        public MainMenuWorld OwnerWorld = null!;
        public override void _Draw() => OwnerWorld.DrawGroundAndLighting(this);
    }

    private sealed partial class EntityCanvasNode : Node2D
    {
        public MainMenuWorld OwnerWorld = null!;
        public override void _Draw() => OwnerWorld.DrawStackedEntities(this);
    }

    private sealed partial class AtmosphereCanvasNode : Node2D
    {
        public MainMenuWorld OwnerWorld = null!;
        public override void _Draw() => OwnerWorld.DrawAtmosphereAndParticles(this);
    }

    private SubViewport _worldViewport = null!;
    private SubViewport _entityViewport = null!;
    private TextureRect _worldDisplay = null!;
    private TextureRect _entityDisplay = null!;
    private GroundCanvasNode _groundCanvas = null!;
    private EntityCanvasNode _entityCanvas = null!;
    private AtmosphereCanvasNode _atmosphereCanvas = null!;

    private Dictionary<string, SpriteStackAsset> _stacks = new();
    private Texture2D? _sandTile;
    private Texture2D? _highwayStrip;

    private readonly List<ConvoySlot> _convoy = new(4);
    private readonly List<RoadsideProp> _props = new(32);
    private readonly List<RoadsideProp> _poles = new(4);
    private readonly List<RoadsideProp> _drawPropsBuffer = new(32);
    private readonly DustParticle[] _tireDust = new DustParticle[38];
    private readonly DustParticle[] _airParticles = new DustParticle[52];
    private readonly Random _rng = new(20261211);

    private Vector2 _logicalSize = new(640f, 360f);
    private Vector2I _renderSize = new(1280, 720);
    private float _renderScale = LogicalDesignScale / PixelScale; // PixelScale=1 -> 2.0 渲染像素/逻辑单位
    private float _elapsed;
    private float _scrollDist;
    private float _tireDustSpawnTimer;

    private float RoadCenterX => _logicalSize.X * 0.688f;
    private float LeadBaseY => _logicalSize.Y * 0.34f;
    private float LoopSpan => _logicalSize.Y + WrapMarginTop + WrapMarginBottom;

    public override void _Ready()
    {
        AnchorRight = 1f;
        AnchorBottom = 1f;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;

        LoadAssets();
        BuildViewportHierarchy();
        SyncViewportSize();
        InitializeConvoy();
        InitializeRoadsideProps();
        InitializeParticles();

        Resized += OnViewportResized;
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _elapsed += dt;
        _scrollDist += RoadSpeed * dt;

        UpdateConvoyMotion();
        UpdateRoadsideProps(dt);
        UpdateParticles(dt);

        _groundCanvas.QueueRedraw();
        _entityCanvas.QueueRedraw();
        _atmosphereCanvas.QueueRedraw();
    }

    private void LoadAssets()
    {
        _stacks = SpriteStackAsset.LoadManifest(
            "res://Assets/Sprites/Menu/menu_stacks_manifest.json",
            "res://Assets/Sprites/Menu");

        // 优先加载高精细荒土地表，若不存在则无缝回退至现有 outer_sand_tile.png
        _sandTile = SpriteStackAsset.LoadTexture("res://Assets/Sprites/Menu/menu_wasteland_sand_hi.png")
            ?? SpriteStackAsset.LoadTexture("res://Assets/Sprites/Ground/outer_sand_tile.png");
        _highwayStrip = SpriteStackAsset.LoadTexture("res://Assets/Sprites/Menu/menu_highway_strip.png");
    }

    private void BuildViewportHierarchy()
    {
        // 1. 原生高精细像素世界视口（1280x720，严格保持最近邻采样）
        _worldViewport = new SubViewport
        {
            Name = "MenuWorldViewport",
            Size = _renderSize,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            Snap2DTransformsToPixel = false,
            Snap2DVerticesToPixel = false
        };
        AddChild(_worldViewport);

        _groundCanvas = new GroundCanvasNode
        {
            Name = "GroundCanvas",
            OwnerWorld = this,
            TextureFilter = TextureFilterEnum.Nearest,
            TextureRepeat = TextureRepeatEnum.Enabled,
            ZIndex = 0
        };
        _worldViewport.AddChild(_groundCanvas);

        // 2. 透明实体视口（专用于 Sprite Stacking，叠加细腻的 1px 原生外轮廓描边）
        _entityViewport = new SubViewport
        {
            Name = "MenuEntityViewport",
            Size = _renderSize,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest
        };
        AddChild(_entityViewport);

        _entityCanvas = new EntityCanvasNode
        {
            Name = "EntityCanvas",
            OwnerWorld = this,
            TextureFilter = TextureFilterEnum.Nearest,
            ZIndex = 0
        };
        _entityViewport.AddChild(_entityCanvas);

        _entityDisplay = new TextureRect
        {
            Name = "EntityDisplay",
            Texture = _entityViewport.GetTexture(),
            Position = Vector2.Zero,
            Size = _renderSize,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 10
        };

        Shader? outlineShader = ResourceLoader.Load<Shader>("res://Assets/Shaders/menu_stack_outline.gdshader");
        if (outlineShader != null)
        {
            var mat = new ShaderMaterial { Shader = outlineShader };
            mat.SetShaderParameter("outline_color", new Color(0.055f, 0.058f, 0.078f, 0.60f));
            _entityDisplay.Material = mat;
        }
        _worldViewport.AddChild(_entityDisplay);

        _atmosphereCanvas = new AtmosphereCanvasNode
        {
            Name = "AtmosphereCanvas",
            OwnerWorld = this,
            TextureFilter = TextureFilterEnum.Nearest,
            ZIndex = 20
        };
        _worldViewport.AddChild(_atmosphereCanvas);

        _worldDisplay = new TextureRect
        {
            Name = "WorldDisplay",
            Texture = _worldViewport.GetTexture(),
            AnchorRight = 1f,
            AnchorBottom = 1f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_worldDisplay);
    }

    private void OnViewportResized()
    {
        SyncViewportSize();
    }

    private void SyncViewportSize()
    {
        Vector2 vpSize = GetViewportRect().Size;
        if (vpSize.X < 64f || vpSize.Y < 64f)
        {
            vpSize = new Vector2(1280f, 720f);
        }

        // 逻辑尺寸始终按 640x360 比例基准解耦；渲染尺寸按 PixelScale (1.0 -> 原生 1280x720) 精确映射
        var nextRender = new Vector2I(
            Mathf.Max(320, Mathf.CeilToInt(vpSize.X / PixelScale)),
            Mathf.Max(180, Mathf.CeilToInt(vpSize.Y / PixelScale)));

        _renderScale = LogicalDesignScale / PixelScale;
        _logicalSize = new Vector2(nextRender.X / _renderScale, nextRender.Y / _renderScale);

        if (nextRender == _renderSize && _worldViewport.Size == nextRender)
        {
            return;
        }

        _renderSize = nextRender;
        _worldViewport.Size = _renderSize;
        _entityViewport.Size = _renderSize;
        _entityDisplay.Size = _renderSize;
    }

    private void InitializeConvoy()
    {
        _convoy.Clear();
        _convoy.Add(new ConvoySlot
        {
            AssetKey = "menu_offroad_rig",
            BaseOffsetY = 0f,
            FrontHitchDist = 30f,
            RearHitchDist = 32f,
            SwayAmp = 1.4f,
            SwayPhase = 0f,
            SwaySecondaryPhase = 0.7f
        });
        _convoy.Add(new ConvoySlot
        {
            AssetKey = "menu_trailer_crates",
            BaseOffsetY = 60f,
            FrontHitchDist = 27.5f,
            RearHitchDist = 25.5f,
            SwayAmp = 1.2f,
            SwayPhase = -0.85f,
            SwaySecondaryPhase = 1.9f
        });
        _convoy.Add(new ConvoySlot
        {
            AssetKey = "menu_trailer_fuel",
            BaseOffsetY = 113f,
            FrontHitchDist = 27.5f,
            RearHitchDist = 25.5f,
            SwayAmp = 1.8f,
            SwayPhase = -1.70f,
            SwaySecondaryPhase = 3.1f
        });
        _convoy.Add(new ConvoySlot
        {
            AssetKey = "menu_trailer_tarp",
            BaseOffsetY = 166f,
            FrontHitchDist = 27.5f,
            RearHitchDist = 25.5f,
            SwayAmp = 2.45f,
            SwayPhase = -2.55f,
            SwaySecondaryPhase = 4.4f
        });

        UpdateConvoyMotion();
    }

    private void UpdateConvoyMotion()
    {
        float roadX = RoadCenterX;
        float leadY = LeadBaseY;

        ConvoySlot lead = _convoy[0];
        float leadDriftX = Mathf.Sin(_elapsed * 0.34f) * lead.SwayAmp
            + Mathf.Sin(_elapsed * 0.79f + lead.SwaySecondaryPhase) * 0.45f;
        float leadVelX = Mathf.Cos(_elapsed * 0.34f) * lead.SwayAmp * 0.34f
            + Mathf.Cos(_elapsed * 0.79f + lead.SwaySecondaryPhase) * 0.45f * 0.79f;
        lead.Position = new Vector2(roadX + leadDriftX, leadY + Mathf.Sin(_elapsed * 0.55f) * 0.7f);
        lead.Angle = Mathf.Clamp(leadVelX * 0.014f, -0.022f, 0.022f);
        lead.BounceZ = Mathf.Max(0f, Mathf.Sin(_elapsed * 7.2f) * 0.24f + Mathf.Sin(_elapsed * 13.7f) * 0.14f);

        for (int i = 1; i < _convoy.Count; i++)
        {
            ConvoySlot prev = _convoy[i - 1];
            ConvoySlot curr = _convoy[i];

            Vector2 prevRearHitch = GetRearHitchPoint(prev);
            float sway = Mathf.Sin(_elapsed * 0.88f + curr.SwayPhase) * curr.SwayAmp
                + Mathf.Sin(_elapsed * 0.43f + curr.SwaySecondaryPhase) * (curr.SwayAmp * 0.42f);

            float targetX = roadX + leadDriftX * (1f - i * 0.12f) + sway;
            float hitchToCenter = curr.FrontHitchDist + 3.5f;
            float dx = targetX - prevRearHitch.X;
            float clampedDx = Mathf.Clamp(dx, -hitchToCenter * 0.32f, hitchToCenter * 0.32f);
            float dy = Mathf.Sqrt(Mathf.Max(64f, hitchToCenter * hitchToCenter - clampedDx * clampedDx));

            Vector2 center = new(prevRearHitch.X + clampedDx, prevRearHitch.Y + dy);
            float yaw = Mathf.Atan2(prevRearHitch.X - center.X, center.Y - prevRearHitch.Y);

            curr.Position = center;
            curr.Angle = yaw;
            curr.BounceZ = Mathf.Max(
                0f,
                Mathf.Sin(_elapsed * 6.8f - i * 1.35f) * 0.26f + Mathf.Sin(_elapsed * 12.4f + i * 2.1f) * 0.14f);
        }
    }

    private static Vector2 GetRearHitchPoint(ConvoySlot slot)
    {
        Vector2 backward = new(-Mathf.Sin(slot.Angle), Mathf.Cos(slot.Angle));
        return slot.Position + backward * slot.RearHitchDist;
    }

    private static Vector2 GetFrontHitchPoint(ConvoySlot slot)
    {
        Vector2 forward = new(Mathf.Sin(slot.Angle), -Mathf.Cos(slot.Angle));
        return slot.Position + forward * slot.FrontHitchDist;
    }

    private void InitializeRoadsideProps()
    {
        _props.Clear();
        _poles.Clear();

        float span = LoopSpan;

        const int poleCount = 3;
        float poleGap = span / poleCount;
        for (int i = 0; i < poleCount; i++)
        {
            var pole = new RoadsideProp
            {
                AssetKey = "prop_utility_pole",
                RelX = 88f + NextRange(-2f, 3f),
                Y = -WrapMarginTop + i * poleGap + 35f,
                Angle = NextRange(-0.04f, 0.05f),
                Scale = 1f,
                IsPole = true,
                IsLarge = true,
                RightSide = true
            };
            _poles.Add(pole);
            _props.Add(pole);
        }

        const int rightMajorCount = 7;
        for (int i = 0; i < rightMajorCount; i++)
        {
            float baseY = -WrapMarginTop + (i + 0.5f) * (span / rightMajorCount) + NextRange(-22f, 22f);
            var prop = new RoadsideProp { Y = baseY, RightSide = true, IsLarge = true };
            for (int attempt = 0; attempt < 6; attempt++)
            {
                RollMajorProp(prop);
                if (!OverlapsLargeProp(prop)) break;
            }
            _props.Add(prop);
        }

        const int leftMajorCount = 5;
        for (int i = 0; i < leftMajorCount; i++)
        {
            float baseY = -WrapMarginTop + (i + 0.35f) * (span / leftMajorCount) + NextRange(-25f, 25f);
            var prop = new RoadsideProp { Y = baseY, RightSide = false, IsLarge = true };
            for (int attempt = 0; attempt < 6; attempt++)
            {
                RollMajorProp(prop);
                if (!OverlapsLargeProp(prop)) break;
            }
            _props.Add(prop);
        }

        const int scatterCount = 14;
        for (int i = 0; i < scatterCount; i++)
        {
            bool rightSide = i % 3 != 0;
            var prop = new RoadsideProp
            {
                Y = -WrapMarginTop + NextRange(0f, span),
                RightSide = rightSide,
                IsLarge = false
            };
            RollSmallProp(prop);
            _props.Add(prop);
        }
    }

    private void RollMajorProp(RoadsideProp prop)
    {
        float roll = (float)_rng.NextDouble();
        if (roll < 0.34f)
        {
            prop.AssetKey = _rng.NextDouble() < 0.5 ? "prop_dead_tree_a" : "prop_dead_tree_b";
            prop.RelX = prop.RightSide ? NextRange(104f, 178f) : -NextRange(96f, 166f);
            prop.Angle = NextRange(0f, Mathf.Tau);
            prop.Scale = NextRange(0.90f, 1.12f);
        }
        else if (roll < 0.58f)
        {
            prop.AssetKey = "prop_rusted_car_wreck";
            prop.RelX = prop.RightSide ? NextRange(98f, 152f) : -NextRange(98f, 146f);
            prop.Angle = prop.RightSide ? NextRange(-0.55f, 0.72f) : NextRange(2.4f, 3.65f);
            prop.Scale = NextRange(0.94f, 1.04f);
        }
        else if (roll < 0.84f)
        {
            prop.AssetKey = "prop_broken_sign";
            prop.RelX = prop.RightSide ? NextRange(80f, 104f) : -NextRange(80f, 102f);
            prop.Angle = prop.RightSide ? NextRange(-0.18f, 0.22f) : NextRange(Mathf.Pi - 0.22f, Mathf.Pi + 0.18f);
            prop.Scale = NextRange(0.92f, 1.08f);
        }
        else if (roll < 0.94f)
        {
            prop.AssetKey = "prop_highway_sign_gantry";
            prop.RelX = prop.RightSide ? NextRange(108f, 148f) : -NextRange(108f, 142f);
            prop.Angle = prop.RightSide ? NextRange(-0.12f, 0.14f) : NextRange(-0.14f, 0.12f);
            prop.Scale = NextRange(0.92f, 1.04f);
        }
        else
        {
            prop.AssetKey = "prop_barricade";
            prop.RelX = prop.RightSide ? NextRange(80f, 114f) : -NextRange(80f, 110f);
            prop.Angle = NextRange(-0.35f, 0.35f) + (prop.RightSide ? 0.15f : -0.15f);
            prop.Scale = NextRange(0.86f, 0.98f);
        }
    }

    private void RollSmallProp(RoadsideProp prop)
    {
        bool isGrass = _rng.NextDouble() < 0.54;
        if (isGrass)
        {
            prop.AssetKey = _rng.NextDouble() < 0.5 ? "prop_dry_grass_a" : "prop_dry_grass_b";
            prop.Scale = NextRange(0.82f, 1.16f);
        }
        else
        {
            prop.AssetKey = _rng.NextDouble() < 0.5 ? "prop_rubble_a" : "prop_rubble_b";
            prop.Scale = NextRange(0.78f, 1.10f);
        }

        prop.RelX = prop.RightSide ? NextRange(76f, 196f) : -NextRange(76f, 205f);
        prop.Angle = NextRange(0f, Mathf.Tau);
    }

    private void UpdateRoadsideProps(float dt)
    {
        float dy = RoadSpeed * dt;
        float bottomLimit = _logicalSize.Y + WrapMarginBottom;
        float span = LoopSpan;

        for (int i = 0; i < _props.Count; i++)
        {
            RoadsideProp prop = _props[i];
            prop.Y += dy;
            if (prop.Y <= bottomLimit)
            {
                continue;
            }

            prop.Y -= span;
            if (prop.IsPole)
            {
                prop.RelX = 88f + NextRange(-2f, 3f);
                continue;
            }

            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (prop.IsLarge)
                {
                    RollMajorProp(prop);
                }
                else
                {
                    RollSmallProp(prop);
                }

                if (!prop.IsLarge || !OverlapsLargeProp(prop))
                {
                    break;
                }
            }
        }
    }

    private bool OverlapsLargeProp(RoadsideProp candidate)
    {
        for (int i = 0; i < _props.Count; i++)
        {
            RoadsideProp other = _props[i];
            if (ReferenceEquals(other, candidate) || !other.IsLarge)
            {
                continue;
            }

            float dx = candidate.RelX - other.RelX;
            float dy = candidate.Y - other.Y;
            if (dx * dx + dy * dy < 52f * 52f)
            {
                return true;
            }
        }
        return false;
    }

    private void InitializeParticles()
    {
        for (int i = 0; i < _tireDust.Length; i++)
        {
            _tireDust[i].Age = 999f;
            _tireDust[i].Lifetime = 1f;
        }

        for (int i = 0; i < _airParticles.Length; i++)
        {
            bool ember = i < 10;
            _airParticles[i] = SpawnAirParticle(ember, randomAcrossScreen: true);
        }
    }

    private DustParticle SpawnAirParticle(bool isEmber, bool randomAcrossScreen)
    {
        if (isEmber && _convoy.Count >= 4)
        {
            Vector2 brazierOrigin = _convoy[3].Position + new Vector2(NextRange(-4f, 4f), 14f);
            return new DustParticle
            {
                Pos = randomAcrossScreen
                    ? new Vector2(RoadCenterX + NextRange(-130f, 110f), NextRange(20f, _logicalSize.Y - 20f))
                    : brazierOrigin,
                Vel = new Vector2(NextRange(-12f, -4f), NextRange(10f, 24f)),
                Age = randomAcrossScreen ? NextRange(0f, 3.2f) : 0f,
                Lifetime = NextRange(2.8f, 5.2f),
                Size = NextRange(0.75f, 1.35f),
                BaseColor = new Color(0.88f, 0.46f, 0.18f, NextRange(0.34f, 0.60f)),
                IsEmber = true,
                IsTireDust = false
            };
        }

        return new DustParticle
        {
            Pos = randomAcrossScreen
                ? new Vector2(NextRange(0f, _logicalSize.X), NextRange(0f, _logicalSize.Y))
                : new Vector2(NextRange(RoadCenterX - 240f, _logicalSize.X + 20f), NextRange(-10f, _logicalSize.Y * 0.75f)),
            Vel = new Vector2(NextRange(-14f, -5f), NextRange(14f, 26f)),
            Age = randomAcrossScreen ? NextRange(0f, 4f) : 0f,
            Lifetime = NextRange(3.5f, 6.8f),
            Size = NextRange(0.65f, 1.20f),
            BaseColor = new Color(0.66f, 0.61f, 0.55f, NextRange(0.11f, 0.24f)),
            IsEmber = false,
            IsTireDust = false
        };
    }

    private void UpdateParticles(float dt)
    {
        _tireDustSpawnTimer -= dt;
        if (_tireDustSpawnTimer <= 0f && _convoy.Count >= 4)
        {
            _tireDustSpawnTimer = NextRange(0.10f, 0.16f);
            int unitIdx = _rng.NextDouble() < 0.42 ? 0 : _rng.Next(1, _convoy.Count);
            ConvoySlot slot = _convoy[unitIdx];
            float sideSign = _rng.NextDouble() < 0.5 ? -1f : 1f;
            float wheelHalfW = unitIdx == 0 ? 12.5f : 11.5f;
            float wheelRearY = unitIdx == 0 ? 17f : 12f;

            Vector2 right = new(Mathf.Cos(slot.Angle), Mathf.Sin(slot.Angle));
            Vector2 back = new(-Mathf.Sin(slot.Angle), Mathf.Cos(slot.Angle));
            Vector2 spawnPos = slot.Position + right * (sideSign * wheelHalfW) + back * wheelRearY;

            for (int i = 0; i < _tireDust.Length; i++)
            {
                if (_tireDust[i].Age >= _tireDust[i].Lifetime)
                {
                    _tireDust[i] = new DustParticle
                    {
                        Pos = spawnPos + new Vector2(NextRange(-1.5f, 1.5f), NextRange(-1f, 1f)),
                        Vel = new Vector2(NextRange(-6.5f, -1.5f) + sideSign * 1.4f, RoadSpeed * NextRange(0.76f, 0.94f)),
                        Age = 0f,
                        Lifetime = NextRange(1.2f, 2.2f),
                        Size = NextRange(1.6f, 2.8f),
                        BaseColor = new Color(0.36f, 0.31f, 0.27f, NextRange(0.13f, 0.20f)),
                        IsEmber = false,
                        IsTireDust = true
                    };
                    break;
                }
            }
        }

        for (int i = 0; i < _tireDust.Length; i++)
        {
            if (_tireDust[i].Age >= _tireDust[i].Lifetime)
            {
                continue;
            }

            _tireDust[i].Age += dt;
            _tireDust[i].Pos += _tireDust[i].Vel * dt;
            _tireDust[i].Size += dt * 1.9f;
        }

        for (int i = 0; i < _airParticles.Length; i++)
        {
            _airParticles[i].Age += dt;
            float sway = Mathf.Sin(_elapsed * 1.1f + i * 1.7f) * 3.5f;
            _airParticles[i].Pos += (_airParticles[i].Vel + new Vector2(sway, 0f)) * dt;

            if (_airParticles[i].Age >= _airParticles[i].Lifetime
                || _airParticles[i].Pos.X < -16f
                || _airParticles[i].Pos.Y > _logicalSize.Y + 16f)
            {
                _airParticles[i] = SpawnAirParticle(_airParticles[i].IsEmber, randomAcrossScreen: false);
            }
        }
    }

    private void DrawGroundAndLighting(Node2D canvas)
    {
        float s = _renderScale;
        float rw = _renderSize.X;
        float rh = _renderSize.Y;
        float roadX = RoadCenterX;

        // 1. 黄昏荒原沙土地表（自动匹配高精细贴图或回退贴图，保持逻辑滚动速率一致）
        if (_sandTile != null)
        {
            float tileScreenSize = LogicalSandPeriod * s;
            float sandOffsetPx = Mathf.PosMod(_scrollDist * s, tileScreenSize);
            int texW = _sandTile.GetWidth();
            float tileScale = tileScreenSize / Mathf.Max(1f, texW);

            canvas.DrawSetTransform(new Vector2(0f, sandOffsetPx - tileScreenSize), 0f, new Vector2(tileScale, tileScale));
            canvas.DrawTextureRect(
                _sandTile,
                new Rect2(0f, 0f, rw / tileScale, (rh + tileScreenSize * 2f) / tileScale),
                tile: true,
                modulate: WorldSandTint);
            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
        else
        {
            canvas.DrawRect(new Rect2(0f, 0f, rw, rh), new Color(0.12f, 0.10f, 0.09f, 1f));
        }

        // 2. 破旧末日沥青公路循环滚动（自动适配 160x256 或高精度 320x512 贴图）
        if (_highwayStrip != null)
        {
            float stripScreenW = LogicalRoadWidth * s;
            float stripScreenH = LogicalRoadPeriod * s;
            float roadOffsetPx = Mathf.PosMod(_scrollDist * s, stripScreenH);
            float stripX = Mathf.Round(roadX * s - stripScreenW * 0.5f);

            for (float y = roadOffsetPx - stripScreenH; y < rh + stripScreenH; y += stripScreenH)
            {
                canvas.DrawTextureRect(
                    _highwayStrip,
                    new Rect2(stripX, Mathf.Floor(y), stripScreenW, stripScreenH),
                    tile: false,
                    modulate: WorldRoadTint);
            }
        }

        // 3. 车队碾过留下的极淡沙尘胎痕
        DrawSubtleTireTracks(canvas, s);

        // 4. 所有路边物体与车队的黄昏长斜投影
        DrawAllShadows(canvas, roadX, s);

        // 5. 领航车前大灯在公路表面的柔和暖色照明 + 尾车余烬/尾灯地面微弱映光
        DrawGroundHeadlightsAndEmberSpill(canvas, s);

        // 6. 刚性工业拖车连接杆
        DrawConvoyHitches(canvas, s);
    }

    private void DrawSubtleTireTracks(Node2D canvas, float s)
    {
        if (_convoy.Count < 4)
        {
            return;
        }

        var trackColor = new Color(0.05f, 0.048f, 0.055f, 0.20f);
        ConvoySlot tail = _convoy[3];
        for (int side = -1; side <= 1; side += 2)
        {
            float sx = (tail.Position.X + side * 11.5f) * s;
            float sy = (tail.Position.Y + 12f) * s;
            canvas.DrawLine(new Vector2(sx, sy), new Vector2(sx, _renderSize.Y + 10f), trackColor, 2.8f * s);
        }
    }

    private void DrawAllShadows(Node2D canvas, float roadX, float s)
    {
        for (int i = 0; i < _props.Count; i++)
        {
            RoadsideProp prop = _props[i];
            if (!_stacks.TryGetValue(prop.AssetKey, out SpriteStackAsset? asset))
            {
                continue;
            }

            Vector2 worldPos = new(roadX + prop.RelX, prop.Y);
            if (worldPos.Y < -90f || worldPos.Y > _logicalSize.Y + 90f)
            {
                continue;
            }

            asset.DrawShadow(canvas, worldPos, prop.Angle, DuskShadowColor, DuskShadowStep, prop.Scale, s);
        }

        for (int i = 0; i < _convoy.Count; i++)
        {
            ConvoySlot slot = _convoy[i];
            if (!_stacks.TryGetValue(slot.AssetKey, out SpriteStackAsset? asset))
            {
                continue;
            }

            asset.DrawShadow(canvas, slot.Position + new Vector2(-1.5f, 2f), slot.Angle, DuskShadowColor, DuskShadowStep * 0.88f, 1f, s);
        }
    }

    private void DrawGroundHeadlightsAndEmberSpill(Node2D canvas, float s)
    {
        if (_convoy.Count == 0)
        {
            return;
        }

        ConvoySlot lead = _convoy[0];
        Vector2 forward = new(Mathf.Sin(lead.Angle), -Mathf.Cos(lead.Angle));
        Vector2 right = new(Mathf.Cos(lead.Angle), Mathf.Sin(lead.Angle));
        float flicker = 0.96f + 0.04f * Mathf.Sin(_elapsed * 5.3f) * Mathf.Cos(_elapsed * 2.1f);

        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 lampPos = (lead.Position + forward * 29.5f + right * (side * 9.0f)) * s;
            DrawSoftBeamCone(canvas, lampPos, forward, right, 134f * s, 4.5f * s, 36f * s, new Color(0.84f, 0.65f, 0.40f, 0.075f * flicker));
            DrawSoftBeamCone(canvas, lampPos, forward, right, 96f * s, 3.2f * s, 23f * s, new Color(0.90f, 0.72f, 0.46f, 0.095f * flicker));
            DrawSoftBeamCone(canvas, lampPos, forward, right, 46f * s, 2.4f * s, 11.5f * s, new Color(0.95f, 0.80f, 0.56f, 0.115f * flicker));

            canvas.DrawCircle(lampPos + forward * (5f * s), 9f * s, new Color(0.92f, 0.72f, 0.44f, 0.10f * flicker));
        }

        var tailGlow = new Color(0.68f, 0.18f, 0.10f, 0.085f);
        for (int i = 0; i < _convoy.Count; i++)
        {
            ConvoySlot slot = _convoy[i];
            Vector2 back = new(-Mathf.Sin(slot.Angle), Mathf.Cos(slot.Angle));
            Vector2 r = new(Mathf.Cos(slot.Angle), Mathf.Sin(slot.Angle));
            float rearDist = i == 0 ? 30f : 24f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 tPos = (slot.Position + back * rearDist + r * (side * 8.5f)) * s;
                canvas.DrawCircle(tPos + back * (3f * s), 5.5f * s, tailGlow);
            }
        }

        if (_convoy.Count >= 4)
        {
            ConvoySlot last = _convoy[3];
            Vector2 back = new(-Mathf.Sin(last.Angle), Mathf.Cos(last.Angle));
            Vector2 brazierGround = (last.Position + back * 18f) * s;
            float emberPulse = 0.88f + 0.12f * Mathf.Sin(_elapsed * 2.6f) + 0.05f * Mathf.Sin(_elapsed * 6.9f);
            canvas.DrawCircle(brazierGround, 26f * s, new Color(0.78f, 0.34f, 0.12f, 0.075f * emberPulse));
            canvas.DrawCircle(brazierGround, 14f * s, new Color(0.90f, 0.44f, 0.16f, 0.11f * emberPulse));
        }
    }

    private static void DrawSoftBeamCone(
        Node2D canvas,
        Vector2 origin,
        Vector2 forward,
        Vector2 right,
        float length,
        float nearHalfW,
        float farHalfW,
        Color color)
    {
        Vector2 tip = origin + forward * length;
        Vector2[] pts =
        {
            origin - right * nearHalfW,
            tip - right * farHalfW,
            tip + right * farHalfW,
            origin + right * nearHalfW
        };
        Color[] cols =
        {
            color,
            new Color(color.R, color.G, color.B, 0f),
            new Color(color.R, color.G, color.B, 0f),
            color
        };
        canvas.DrawPolygon(pts, cols);
    }

    private void DrawConvoyHitches(Node2D canvas, float s)
    {
        var darkIron = new Color(0.07f, 0.07f, 0.085f, 0.96f);
        var rustSteel = new Color(0.28f, 0.24f, 0.21f, 0.94f);
        var boltHighlight = new Color(0.46f, 0.45f, 0.44f, 0.90f);

        for (int i = 1; i < _convoy.Count; i++)
        {
            Vector2 rear = (GetRearHitchPoint(_convoy[i - 1]) + new Vector2(0f, -4.5f)) * s;
            Vector2 front = (GetFrontHitchPoint(_convoy[i]) + new Vector2(0f, -4.5f)) * s;
            canvas.DrawLine(rear, front, darkIron, 2.8f * s);
            canvas.DrawLine(rear, front, rustSteel, 1.3f * s);
            canvas.DrawCircle(rear, 1.9f * s, darkIron);
            canvas.DrawCircle(rear, 0.95f * s, boltHighlight);
        }
    }

    private void DrawStackedEntities(Node2D canvas)
    {
        float roadX = RoadCenterX;
        float s = _renderScale;

        _drawPropsBuffer.Clear();
        for (int i = 0; i < _props.Count; i++)
        {
            RoadsideProp p = _props[i];
            if (p.Y >= -95f && p.Y <= _logicalSize.Y + 95f)
            {
                _drawPropsBuffer.Add(p);
            }
        }
        _drawPropsBuffer.Sort((a, b) => a.Y.CompareTo(b.Y));

        int propIdx = 0;
        int convoyIdx = 0;

        while (propIdx < _drawPropsBuffer.Count || convoyIdx < _convoy.Count)
        {
            bool drawProp = convoyIdx >= _convoy.Count
                || (propIdx < _drawPropsBuffer.Count && _drawPropsBuffer[propIdx].Y <= _convoy[convoyIdx].Position.Y);

            if (drawProp)
            {
                RoadsideProp prop = _drawPropsBuffer[propIdx++];
                if (_stacks.TryGetValue(prop.AssetKey, out SpriteStackAsset? asset))
                {
                    float worldX = roadX + prop.RelX;
                    float leftFade = Mathf.Clamp((worldX - 180f) / 140f, 0.48f, 1.0f);
                    float propDim = prop.AssetKey == "prop_barricade" ? 0.78f : 1.0f;
                    float m = leftFade * propDim;
                    Color tint = new(
                        PropTint.R * m,
                        PropTint.G * m,
                        PropTint.B * Mathf.Min(1f, m * 1.05f),
                        1f);
                    asset.DrawStack(canvas, new Vector2(worldX, prop.Y), prop.Angle, tint, prop.Scale, 0f, s);
                }
            }
            else
            {
                ConvoySlot slot = _convoy[convoyIdx++];
                if (_stacks.TryGetValue(slot.AssetKey, out SpriteStackAsset? asset))
                {
                    asset.DrawStack(canvas, slot.Position, slot.Angle, ConvoyTint, 1f, slot.BounceZ, s);
                }
            }
        }

        DrawUtilityPoleCables(canvas, roadX, s);
    }

    private void DrawUtilityPoleCables(Node2D canvas, float roadX, float s)
    {
        if (_poles.Count < 2)
        {
            return;
        }

        Span<int> order = stackalloc int[_poles.Count];
        for (int i = 0; i < _poles.Count; i++) order[i] = i;
        for (int i = 0; i < order.Length - 1; i++)
        {
            for (int j = i + 1; j < order.Length; j++)
            {
                if (_poles[order[j]].Y < _poles[order[i]].Y)
                {
                    (order[i], order[j]) = (order[j], order[i]);
                }
            }
        }

        var cableColor = new Color(0.085f, 0.092f, 0.115f, 0.66f);
        float topHeightOffset = 23f;

        for (int idx = 0; idx < order.Length - 1; idx++)
        {
            RoadsideProp a = _poles[order[idx]];
            RoadsideProp b = _poles[order[idx + 1]];
            if (b.Y - a.Y > LoopSpan * 0.55f)
            {
                continue;
            }

            for (int wire = -1; wire <= 1; wire += 2)
            {
                Vector2 p0 = new Vector2(roadX + a.RelX + 1.5f + wire * 8.5f, a.Y - topHeightOffset) * s;
                Vector2 p1 = new Vector2(roadX + b.RelX + 1.5f + wire * 8.5f, b.Y - topHeightOffset) * s;
                Vector2 mid = (p0 + p1) * 0.5f + new Vector2(-3.0f, 4.5f) * s;

                const int segs = 10;
                Vector2 prev = p0;
                for (int step = 1; step <= segs; step++)
                {
                    float t = step / (float)segs;
                    float inv = 1f - t;
                    Vector2 cur = inv * inv * p0 + 2f * inv * t * mid + t * t * p1;
                    canvas.DrawLine(prev, cur, cableColor, 1.25f);
                    prev = cur;
                }
            }
        }
    }

    private void DrawAtmosphereAndParticles(Node2D canvas)
    {
        float s = _renderScale;

        // 1. 细腻克制的车轮沙尘颗粒（原生像素尺寸，避免粗大色块）
        for (int i = 0; i < _tireDust.Length; i++)
        {
            ref readonly DustParticle p = ref _tireDust[i];
            if (p.Age >= p.Lifetime)
            {
                continue;
            }

            float t = p.Age / p.Lifetime;
            float fade = Mathf.Sin(t * Mathf.Pi);
            Color c = new(p.BaseColor.R, p.BaseColor.G, p.BaseColor.B, p.BaseColor.A * fade);
            float sz = Mathf.Round(p.Size * s);
            Vector2 sp = p.Pos * s;
            canvas.DrawRect(new Rect2(Mathf.Round(sp.X - sz * 0.5f), Mathf.Round(sp.Y - sz * 0.5f), sz, sz), c);
        }

        // 2. 极轻柔的空气车灯光雾
        Vector2 leadHeadCenter = Vector2.Zero;
        if (_convoy.Count > 0)
        {
            ConvoySlot lead = _convoy[0];
            Vector2 fwd = new(Mathf.Sin(lead.Angle), -Mathf.Cos(lead.Angle));
            Vector2 right = new(Mathf.Cos(lead.Angle), Mathf.Sin(lead.Angle));
            leadHeadCenter = lead.Position + fwd * 80f;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 lampAir = (lead.Position + fwd * 29f + right * (side * 9.0f) + new Vector2(0f, -9f)) * s;
                DrawSoftBeamCone(canvas, lampAir, fwd, right, 118f * s, 3.0f * s, 29f * s, new Color(0.88f, 0.70f, 0.45f, 0.048f));
            }
        }

        // 3. 尾车余烬火盆的微弱暖雾
        if (_convoy.Count >= 4)
        {
            ConvoySlot last = _convoy[3];
            Vector2 back = new(-Mathf.Sin(last.Angle), Mathf.Cos(last.Angle));
            Vector2 brazierTop = (last.Position + back * 18.5f + new Vector2(0f, -11.5f)) * s;
            float pulse = 0.86f + 0.14f * Mathf.Sin(_elapsed * 2.8f);
            canvas.DrawCircle(brazierTop, 11f * s, new Color(0.92f, 0.44f, 0.14f, 0.072f * pulse));
            canvas.DrawCircle(brazierTop, 5f * s, new Color(0.98f, 0.60f, 0.24f, 0.115f * pulse));
        }

        // 4. 细腻漂浮的空气微尘与余烬火星（1~2px 原生清晰像素点）
        for (int i = 0; i < _airParticles.Length; i++)
        {
            ref readonly DustParticle p = ref _airParticles[i];
            float t = Mathf.Clamp(p.Age / p.Lifetime, 0f, 1f);
            float fade = Mathf.Sin(t * Mathf.Pi);

            float beamBoost = 0f;
            if (!p.IsEmber && leadHeadCenter != Vector2.Zero)
            {
                float distToBeam = p.Pos.DistanceTo(leadHeadCenter);
                beamBoost = Mathf.Clamp(1f - distToBeam / 68f, 0f, 1f) * 0.22f;
            }

            Color col = p.IsEmber
                ? new Color(p.BaseColor.R, p.BaseColor.G, p.BaseColor.B, p.BaseColor.A * fade)
                : new Color(
                    Mathf.Lerp(p.BaseColor.R, 0.90f, beamBoost),
                    Mathf.Lerp(p.BaseColor.G, 0.76f, beamBoost),
                    Mathf.Lerp(p.BaseColor.B, 0.56f, beamBoost),
                    (p.BaseColor.A + beamBoost * 0.55f) * fade);

            float sz = p.Size >= 1.05f ? 2f : 1f;
            Vector2 sp = p.Pos * s;
            canvas.DrawRect(new Rect2(Mathf.Round(sp.X), Mathf.Round(sp.Y), sz, sz), col);
        }
    }

    private float NextRange(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
}
