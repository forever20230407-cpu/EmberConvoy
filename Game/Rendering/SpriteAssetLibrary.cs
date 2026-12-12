using System;
using System.Collections.Generic;
using ConvoyArena.Convoy;
using System.Text.Json;
using Godot;
using ConvoyArena.Data;
using ConvoyArena.Combat;
using ConvoyArena.Enemies.Boss;

namespace ConvoyArena.Rendering;

/// <summary>
/// 加载并缓存地面贴图、车辆与敌人预渲染图集，并缓存商店展示用的图集裁切区域。
/// </summary>
public sealed class SpriteAssetLibrary
{
    public Dictionary<string, PrerenderSpriteAsset> Vehicles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<EnemyKind, PrerenderSpriteAsset> Enemies { get; } = new();
    public Dictionary<ProjectileKind, Texture2D> BossProjectiles { get; } = new();
    public Texture2D? BossFragment { get; private set; }
    public PrerenderSpriteAsset? BossFlashMask { get; private set; }
    public PrerenderSpriteAsset? ScrapPile { get; private set; }
    public Texture2D? ArenaFloorTile { get; private set; }
    public Texture2D? OuterSandTile { get; private set; }
    private Texture2D _rigIcons = null!;

    public (Texture2D Atlas, Rect2 Region) RigIcon(RigId id) =>
        (_rigIcons, new Rect2((int)id % 5 * 48, (int)id / 5 * 40, 48, 40));

    private static readonly Dictionary<string, EnemyKind> EnemyKeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zombie_walker"] = EnemyKind.Walker,
        ["zombie_runner"] = EnemyKind.Runner,
        ["zombie_brute"] = EnemyKind.Brute,
        ["zombie_boomer"] = EnemyKind.Boomer,
        ["zombie_spitter"] = EnemyKind.Spitter,
        ["zombie_charger"] = EnemyKind.Charger,
        [BossDefinition.AssetKey] = EnemyKind.SiegeBeast
    };

    /// <summary>
    /// 读取地面砖块和 prerender_manifest.json 清单，构建全部图集资源索引。
    /// </summary>
    public void LoadAll()
    {
        _previewFrames.Clear();
        _rigIcons = LoadTexture("res://Assets/Sprites/UI/rig_icons.png")
            ?? throw new InvalidOperationException("Missing rig_icons.png");
        Vehicles.Clear();
        Enemies.Clear();
        ScrapPile = null;
        BossProjectiles.Clear();
        BossFlashMask = null;
        LoadBossProjectile(ProjectileKind.SiegeBio, "bio_round");
        LoadBossProjectile(ProjectileKind.SiegeHeavy, "heavy_round");
        LoadBossProjectile(ProjectileKind.SiegeSpore, "spore");
        LoadBossProjectile(ProjectileKind.SiegeMine, "mine");
        BossFragment = LoadBossTexture("fragment");

        ArenaFloorTile = LoadTexture("res://Assets/Sprites/Ground/arena_tile.png");
        OuterSandTile = LoadTexture("res://Assets/Sprites/Ground/outer_sand_tile.png");

        const string manifestPath = "res://Assets/Sprites/Prerendered/prerender_manifest.json";
        if (!FileAccess.FileExists(manifestPath))
        {
            GD.PrintErr($"[SpriteAssetLibrary] Missing manifest: {manifestPath}");
            return;
        }

        using JsonDocument doc = JsonDocument.Parse(FileAccess.GetFileAsBytes(manifestPath));
        JsonElement root = doc.RootElement;

        if (TryGetObject(root, "vehicles", out JsonElement vehiclesNode))
        {
            foreach (JsonProperty entry in vehiclesNode.EnumerateObject())
            {
                if (ParseSpriteAsset(entry.Value) is { } asset)
                {
                    Vehicles[entry.Name] = asset;
                }
            }
        }

        if (TryGetObject(root, "enemies", out JsonElement enemiesNode))
        {
            foreach (JsonProperty entry in enemiesNode.EnumerateObject())
            {
                if (EnemyKeyMap.TryGetValue(entry.Name, out EnemyKind kind) &&
                    ParseSpriteAsset(entry.Value) is { } asset)
                {
                    Enemies[kind] = asset;
                    if (kind == EnemyKind.SiegeBeast)
                    {
                        BossFlashMask = BuildWhiteSilhouetteAsset(asset);
                    }
                }
            }
        }

        if (TryGetObject(root, "scrap_pile", out JsonElement scrapNode))
        {
            ScrapPile = ParseSpriteAsset(scrapNode);
        }
    }

    // 车体先按预渲染朝向投影，再叠加二维甩尾。与 DrawSetTransform 的顺序一致。
    public static Vector2 ProjectLocal(ConvoyUnit unit, PrerenderSpriteAsset hull, float x, float y, float z)
    {
        float body = hull.DirIndexToAngle(hull.AngleToDirIndex(unit.Angle));
        return hull.ComputeSocketOffset(x, y, z, body, 0f, 0f, unit.VisualScale).Rotated(unit.VisualSlipAngle);
    }

    public readonly record struct MountPose(PrerenderSpriteAsset Asset, Vector2 Offset, int Direction, float Scale, int Tier);

    // 由渲染器与发射特效共享同一个挂点。只反投影独立瞄准方向，固定设备随底盘转动。
    public MountPose? ResolveMount(ConvoyUnit unit, PrerenderSpriteAsset hull, int index)
    {
        var mod = index < 0 ? null : unit.MountedModules[index];
        if (index >= 0 && mod == null) return null;
        string? key = mod?.Def.VisualTurretAssetKey ?? unit.TractorTurretAssetKey;
        if (key == null || !Vehicles.TryGetValue(key, out var asset) || !asset.HasTurret) return null;
        var socket = index < 0
            ? new MountSocketDef(hull.TurretPivotX, hull.TurretPivotY, hull.TurretPivotZ, 1f)
            : unit.Hull!.Def.Sockets[index];
        float aim = mod?.TurretAngle ?? unit.TurretAngle;
        float squash = Mathf.Cos(Mathf.DegToRad(hull.CameraTiltDeg));
        bool swivels = mod?.Def.RotatesIndependently ?? true;
        float yaw = swivels ? Mathf.Atan2(Mathf.Sin(aim) / squash, Mathf.Cos(aim)) : unit.Angle + unit.VisualSlipAngle;
        int dir = asset.AngleToDirIndex(yaw);
        float snap = asset.DirIndexToAngle(dir);
        Vector2 offset = ProjectLocal(unit, hull, socket.LocalX, socket.LocalY, socket.LocalZ);
        float recoil = swivels ? mod?.TurretRecoil ?? unit.TurretRecoil : 0f;
        offset -= new Vector2(Mathf.Cos(snap), squash * Mathf.Sin(snap)) * recoil;
        return new MountPose(asset, offset, dir, unit.VisualScale * socket.Scale, mod?.Tier ?? unit.DisplayTier);
    }

    public Vector2 ProjectOutlet(ConvoyUnit unit, int index)
    {
        if (!Vehicles.TryGetValue(unit.ChassisAssetKey, out var hull) ||
            ResolveMount(unit, hull, index) is not { } pose) return unit.Position;
        var top = pose.Asset;
        float angle = top.DirIndexToAngle(pose.Direction);
        return unit.Position + Vector2.Up * unit.BounceZ + pose.Offset +
            top.ComputeSocketOffset(top.OutletX, 0f, top.OutletZ, angle, 0f, 0f, pose.Scale);
    }

    private static Texture2D? LoadBossTexture(string suffix) =>
        LoadTexture($"res://Assets/Sprites/Prerendered/{BossDefinition.AssetKey}_{suffix}.png");

    private static PrerenderSpriteAsset? BuildWhiteSilhouetteAsset(PrerenderSpriteAsset source)
    {
        Texture2D? chassisWhite = BuildWhiteSilhouetteTexture(source.ChassisTexture);
        if (chassisWhite == null)
        {
            return null;
        }

        Texture2D? turretWhite = source.TurretTexture != null
            ? BuildWhiteSilhouetteTexture(source.TurretTexture)
            : null;

        return new PrerenderSpriteAsset
        {
            ChassisTexture = chassisWhite,
            ChassisFrameW = source.ChassisFrameW,
            ChassisFrameH = source.ChassisFrameH,
            ChassisOrthoScale = source.ChassisOrthoScale,
            TurretTexture = turretWhite,
            TurretFrameW = source.TurretFrameW,
            TurretFrameH = source.TurretFrameH,
            TurretPivotX = source.TurretPivotX,
            TurretPivotY = source.TurretPivotY,
            TurretPivotZ = source.TurretPivotZ,
            Directions = source.Directions,
            AnimFrames = source.AnimFrames,
            WalkCycleDistance = source.WalkCycleDistance,
            Cols = source.Cols,
            CameraTiltDeg = source.CameraTiltDeg,
            WorldScale = source.WorldScale,
            PixelArt = source.PixelArt
        };
    }

    private static Texture2D? BuildWhiteSilhouetteTexture(Texture2D source)
    {
        Image? img = ConvertToRgba8(source);
        if (img == null)
        {
            return null;
        }

        byte[] data = img.GetData();
        for (int p = 0; p + 3 < data.Length; p += 4)
        {
            if (data[p + 3] > 0)
            {
                data[p] = 255;
                data[p + 1] = 255;
                data[p + 2] = 255;
            }
        }

        Image whiteImg = Image.CreateFromData(img.GetWidth(), img.GetHeight(), false, Image.Format.Rgba8, data);
        return ImageTexture.CreateFromImage(whiteImg);
    }

    private void LoadBossProjectile(ProjectileKind kind, string suffix)
    {
        if (LoadBossTexture(suffix) is { } texture) BossProjectiles[kind] = texture;
    }

    // 按需读取一次图集，记录展示所用的六个方向的有效像素边界。后续直接画原图集，
    // 不在刷新、悬停和切换等级时反复回读整张贴图或创建新的 GPU 纹理。
    private readonly Dictionary<(string Key, bool Hull), Rect2[,]> _previewFrames = new();

    public (Texture2D Texture, Rect2 Source) PreviewFrame(string key, bool chassis, int tier, int turn)
    {
        var asset = Vehicles[key];
        var texture = chassis ? asset.ChassisTexture : asset.TurretTexture!;
        if (!_previewFrames.TryGetValue((key, chassis), out var frames))
        {
            frames = new Rect2[asset.Tiers, 6];
            using var atlas = ConvertToRgba8(texture);
            for (int t = 0; t < asset.Tiers; t++)
            for (int f = 0; f < frames.GetLength(1); f++)
            {
                int direction = Mathf.PosMod(3 - f, asset.Directions);
                Rect2 tile = chassis ? asset.GetChassisSrcRect(direction, tier: t + 1)
                                     : asset.GetTurretSrcRect(direction, t + 1);
                using var image = atlas?.GetRegion((Rect2I)tile);
                var crop = image?.GetUsedRect() ?? default;
                frames[t, f] = crop.HasArea() ? new Rect2(tile.Position + crop.Position, crop.Size) : tile;
            }
            _previewFrames[(key, chassis)] = frames;
        }
        return (texture, frames[Mathf.Clamp(tier - 1, 0, asset.Tiers - 1), turn]);
    }

    private static PrerenderSpriteAsset? ParseSpriteAsset(JsonElement entryElement)
    {
        if (entryElement.ValueKind != JsonValueKind.Object ||
            !TryGetObject(entryElement, "chassis", out JsonElement chassisEl))
        {
            return null;
        }

        string chassisFile = GetStringOrEmpty(chassisEl, "texture");
        Texture2D? chassisTex = chassisFile.Length > 0
            ? LoadTexture($"res://Assets/Sprites/Prerendered/{chassisFile}")
            : null;

        int chassisW = GetIntOrDefault(chassisEl, "frame_w", 0);
        int chassisH = GetIntOrDefault(chassisEl, "frame_h", 0);
        if (chassisTex == null || chassisW <= 0 || chassisH <= 0)
        {
            return null;
        }

        Texture2D? turretTex = null;
        int turretW = 0;
        int turretH = 0;
        float pivotX = GetFloatOrDefault(entryElement, "pivot_x", 0f);
        float pivotY = GetFloatOrDefault(entryElement, "pivot_y", 0f);
        float pivotZ = GetFloatOrDefault(entryElement, "pivot_z", 0f);
        float outletX = 0f;
        float outletZ = 0f;

        if (TryGetObject(entryElement, "turret", out JsonElement turretEl))
        {
            string turretFile = GetStringOrEmpty(turretEl, "texture");
            if (turretFile.Length > 0 &&
                LoadTexture($"res://Assets/Sprites/Prerendered/{turretFile}") is { } loadedTurret)
            {
                turretTex = loadedTurret;
                turretW = GetIntOrDefault(turretEl, "frame_w", 0);
                turretH = GetIntOrDefault(turretEl, "frame_h", 0);
                outletX = GetFloatOrDefault(turretEl, "outlet_x", 0f);
                outletZ = GetFloatOrDefault(turretEl, "outlet_z", 0f);
                pivotX = GetFloatOrDefault(turretEl, "pivot_x", pivotX);
                pivotY = GetFloatOrDefault(turretEl, "pivot_y", pivotY);
                pivotZ = GetFloatOrDefault(turretEl, "pivot_z", pivotZ);
            }
        }

        bool isPixelArt = !entryElement.TryGetProperty("pixel_art", out JsonElement pixelArtEl)
            || pixelArtEl.ValueKind != JsonValueKind.False;

        return new PrerenderSpriteAsset
        {
            ChassisTexture = chassisTex,
            ChassisFrameW = chassisW,
            ChassisFrameH = chassisH,
            ChassisOrthoScale = GetFloatOrDefault(chassisEl, "ortho_scale", 6.2f),
            TurretTexture = turretTex,
            TurretFrameW = turretW,
            TurretFrameH = turretH,
            TurretPivotX = pivotX,
            TurretPivotY = pivotY,
            TurretPivotZ = pivotZ,
            OutletX = outletX,
            OutletZ = outletZ,
            HitchX = GetFloatOrDefault(entryElement, "hitch_x", 0f),
            HitchZ = GetFloatOrDefault(entryElement, "hitch_z", 0f),
            Tiers = GetIntOrDefault(entryElement, "tiers", 1),
            Directions = GetIntOrDefault(entryElement, "directions", 32),
            AnimFrames = GetIntOrDefault(entryElement, "anim_frames", 1),
            WalkCycleDistance = GetFloatOrDefault(entryElement, "walk_cycle_distance", 0f),
            Cols = GetIntOrDefault(entryElement, "cols", 8),
            CameraTiltDeg = GetFloatOrDefault(entryElement, "camera_tilt_deg", 38f),
            WorldScale = GetFloatOrDefault(entryElement, "world_scale", 0.528f),
            PixelArt = isPixelArt
        };
    }

    private static Image? ConvertToRgba8(Texture2D texture)
    {
        Image? img = texture.GetImage();
        if (img == null)
        {
            return null;
        }

        if (img.IsCompressed())
        {
            img.Decompress();
        }

        if (img.GetFormat() != Image.Format.Rgba8)
        {
            img.Convert(Image.Format.Rgba8);
        }

        return img;
    }

    private static Texture2D? LoadTexture(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            Texture2D? loaded = ResourceLoader.Load<Texture2D>(resPath);
            if (loaded != null)
            {
                return loaded;
            }
        }

        string absolutePath = ProjectSettings.GlobalizePath(resPath);
        if (System.IO.File.Exists(absolutePath) && Image.LoadFromFile(absolutePath) is { } img)
        {
            return ImageTexture.CreateFromImage(img);
        }

        return null;
    }

    private static bool TryGetObject(JsonElement element, string key, out JsonElement value)
    {
        return element.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.Object;
    }

    private static string GetStringOrEmpty(JsonElement element, string key)
    {
        return element.TryGetProperty(key, out JsonElement value) ? value.GetString() ?? "" : "";
    }

    private static int GetIntOrDefault(JsonElement element, string key, int defaultValue)
    {
        return element.TryGetProperty(key, out JsonElement value) ? value.GetInt32() : defaultValue;
    }

    private static float GetFloatOrDefault(JsonElement element, string key, float defaultValue)
    {
        return element.TryGetProperty(key, out JsonElement value) ? value.GetSingle() : defaultValue;
    }
}
