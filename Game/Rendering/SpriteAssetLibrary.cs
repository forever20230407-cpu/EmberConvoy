using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Rendering;

/// <summary>
/// 加载并缓存地面贴图、车辆与敌人预渲染图集，并支持动态合成商店预览缩略图。
/// </summary>
public sealed class SpriteAssetLibrary
{
    public Dictionary<string, PrerenderSpriteAsset> Vehicles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<EnemyKind, PrerenderSpriteAsset> Enemies { get; } = new();
    public PrerenderSpriteAsset? ScrapPile { get; private set; }
    public Texture2D? ArenaFloorTile { get; private set; }
    public Texture2D? OuterSandTile { get; private set; }

    private static readonly Dictionary<string, EnemyKind> EnemyKeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zombie_walker"] = EnemyKind.Walker,
        ["zombie_runner"] = EnemyKind.Runner,
        ["zombie_brute"] = EnemyKind.Brute,
        ["zombie_boomer"] = EnemyKind.Boomer,
        ["zombie_spitter"] = EnemyKind.Spitter
    };

    /// <summary>
    /// 读取地面砖块和 prerender_manifest.json 清单，构建全部图集资源索引。
    /// </summary>
    public void LoadAll()
    {
        Vehicles.Clear();
        Enemies.Clear();
        ScrapPile = null;

        ArenaFloorTile = LoadTexture("res://Assets/Sprites/Ground/arena_tile.png");
        OuterSandTile = LoadTexture("res://Assets/Sprites/Ground/outer_sand_tile.png");

        string manifestPath = ProjectSettings.GlobalizePath("res://Assets/Sprites/Prerendered/prerender_manifest.json");
        if (!File.Exists(manifestPath))
        {
            GD.PrintErr($"[SpriteAssetLibrary] Missing manifest: {manifestPath}");
            return;
        }

        using FileStream stream = File.OpenRead(manifestPath);
        using JsonDocument doc = JsonDocument.Parse(stream);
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
                }
            }
        }

        if (TryGetObject(root, "scrap_pile", out JsonElement scrapNode))
        {
            ScrapPile = ParseSpriteAsset(scrapNode);
        }
    }

    /// <summary>
    /// 将指定朝向的底盘与炮塔叠加合成为一张独立图标，供商店与详情面板显示。
    /// </summary>
    public Texture2D? BuildVehiclePreviewIcon(string assetKey, int dirIndex = 4)
    {
        if (!Vehicles.TryGetValue(assetKey, out PrerenderSpriteAsset? asset))
        {
            return null;
        }

        Image? chassisImg = ConvertToRgba8(asset.ChassisTexture);
        if (chassisImg == null)
        {
            return null;
        }

        int clampedDir = Mathf.PosMod(dirIndex, Mathf.Max(1, asset.Directions));
        Rect2 chassisSrc = asset.GetChassisSrcRect(clampedDir, 0);

        Image canvas = Image.CreateEmpty(asset.ChassisFrameW, asset.ChassisFrameH, false, Image.Format.Rgba8);
        var chassisRegion = new Rect2I(
            (int)chassisSrc.Position.X,
            (int)chassisSrc.Position.Y,
            asset.ChassisFrameW,
            asset.ChassisFrameH);
        canvas.BlitRect(chassisImg, chassisRegion, Vector2I.Zero);

        if (asset.TurretTexture != null && ConvertToRgba8(asset.TurretTexture) is { } turretImg)
        {
            Rect2 turretSrc = asset.GetTurretSrcRect(clampedDir);
            float bodyAngle = asset.DirIndexToAngle(clampedDir);
            Vector2 pixelOffset = asset.ComputeTurretOffset(bodyAngle, bodyAngle, 0f, 1f)
                / Mathf.Max(0.01f, asset.WorldScale);

            int destX = Mathf.RoundToInt((asset.ChassisFrameW - asset.TurretFrameW) * 0.5f + pixelOffset.X);
            int destY = Mathf.RoundToInt((asset.ChassisFrameH - asset.TurretFrameH) * 0.5f + pixelOffset.Y);

            var turretRegion = new Rect2I(
                (int)turretSrc.Position.X,
                (int)turretSrc.Position.Y,
                asset.TurretFrameW,
                asset.TurretFrameH);
            canvas.BlendRect(turretImg, turretRegion, new Vector2I(destX, destY));
        }

        return ImageTexture.CreateFromImage(canvas);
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
        float pivotX = 0f;
        float pivotY = 0f;
        float pivotZ = 0f;

        if (TryGetObject(entryElement, "turret", out JsonElement turretEl))
        {
            string turretFile = GetStringOrEmpty(turretEl, "texture");
            if (turretFile.Length > 0 &&
                LoadTexture($"res://Assets/Sprites/Prerendered/{turretFile}") is { } loadedTurret)
            {
                turretTex = loadedTurret;
                turretW = GetIntOrDefault(turretEl, "frame_w", 0);
                turretH = GetIntOrDefault(turretEl, "frame_h", 0);
                pivotX = GetFloatOrDefault(turretEl, "pivot_x", 0f);
                pivotY = GetFloatOrDefault(turretEl, "pivot_y", 0f);
                pivotZ = GetFloatOrDefault(turretEl, "pivot_z", 0f);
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
        if (File.Exists(absolutePath) && Image.LoadFromFile(absolutePath) is { } img)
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
