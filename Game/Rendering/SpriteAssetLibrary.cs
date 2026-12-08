using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Rendering;

/// <summary>
/// Loads exclusively the 3D pre-rendered multi-direction pixel-art atlases
/// (vehicles, trailer carriages, zombies, scrap pile) and square arena ground tiles.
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

    public void LoadAll()
    {
        Vehicles.Clear();
        Enemies.Clear();
        ScrapPile = null;

        ArenaFloorTile = LoadTextureOptional("res://Assets/Sprites/Ground/arena_tile.png");
        OuterSandTile = LoadTextureOptional("res://Assets/Sprites/Ground/outer_sand_tile.png");

        string manifestPath = ProjectSettings.GlobalizePath("res://Assets/Sprites/Prerendered/prerender_manifest.json");
        if (!File.Exists(manifestPath))
        {
            GD.PrintErr($"[SpriteAssetLibrary] Missing manifest: {manifestPath}");
            return;
        }

        using var fs = File.OpenRead(manifestPath);
        using var doc = JsonDocument.Parse(fs);
        var root = doc.RootElement;

        if (root.TryGetProperty("vehicles", out var vehicles) && vehicles.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in vehicles.EnumerateObject())
            {
                var asset = ParseEntry(entry.Name, entry.Value);
                if (asset != null)
                {
                    Vehicles[entry.Name] = asset;
                }
            }
        }

        if (root.TryGetProperty("enemies", out var enemies) && enemies.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in enemies.EnumerateObject())
            {
                if (!EnemyKeyMap.TryGetValue(entry.Name, out var kind)) continue;
                var asset = ParseEntry(entry.Name, entry.Value);
                if (asset != null)
                {
                    Enemies[kind] = asset;
                }
            }
        }

        if (root.TryGetProperty("scrap_pile", out var scrap) && scrap.ValueKind == JsonValueKind.Object)
        {
            ScrapPile = ParseEntry("scrap_pile", scrap);
        }
    }

    public Texture2D? BuildVehiclePreviewIcon(string assetKey, int dirIndex = 4)
    {
        if (!Vehicles.TryGetValue(assetKey, out var asset)) return null;

        var chImg = asset.ChassisTexture.GetImage();
        if (chImg == null) return null;
        if (chImg.IsCompressed()) chImg.Decompress();
        if (chImg.GetFormat() != Image.Format.Rgba8) chImg.Convert(Image.Format.Rgba8);

        int d = Mathf.PosMod(dirIndex, Mathf.Max(1, asset.Directions));
        Rect2 chSrc = asset.GetChassisSrcRect(d, 0);

        int outW = asset.ChassisFrameW;
        int outH = asset.ChassisFrameH;
        var canvas = Image.CreateEmpty(outW, outH, false, Image.Format.Rgba8);
        canvas.BlitRect(chImg, new Rect2I((int)chSrc.Position.X, (int)chSrc.Position.Y, outW, outH), Vector2I.Zero);

        if (asset.TurretTexture != null)
        {
            var tuImg = asset.TurretTexture.GetImage();
            if (tuImg != null)
            {
                if (tuImg.IsCompressed()) tuImg.Decompress();
                if (tuImg.GetFormat() != Image.Format.Rgba8) tuImg.Convert(Image.Format.Rgba8);

                Rect2 tuSrc = asset.GetTurretSrcRect(d);
                float bodyAngle = asset.DirIndexToAngle(d);
                // Convert world-scaled turret offset back into raw frame pixels
                Vector2 offsetPx = asset.ComputeTurretOffset(bodyAngle, bodyAngle, 0f, 1f) / Mathf.Max(0.01f, asset.WorldScale);
                int dstX = Mathf.RoundToInt(outW * 0.5f + offsetPx.X - asset.TurretFrameW * 0.5f);
                int dstY = Mathf.RoundToInt(outH * 0.5f + offsetPx.Y - asset.TurretFrameH * 0.5f);
                canvas.BlendRect(
                    tuImg,
                    new Rect2I((int)tuSrc.Position.X, (int)tuSrc.Position.Y, asset.TurretFrameW, asset.TurretFrameH),
                    new Vector2I(dstX, dstY));
            }
        }

        return ImageTexture.CreateFromImage(canvas);
    }

    private static PrerenderSpriteAsset? ParseEntry(string key, JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        if (!el.TryGetProperty("chassis", out var ch) || ch.ValueKind != JsonValueKind.Object) return null;

        string chFile = ch.TryGetProperty("texture", out var chTexEl) ? (chTexEl.GetString() ?? "") : "";
        if (string.IsNullOrEmpty(chFile)) return null;
        var chTex = LoadTextureOptional($"res://Assets/Sprites/Prerendered/{chFile}");
        if (chTex == null) return null;

        int chW = ch.TryGetProperty("frame_w", out var wEl) ? wEl.GetInt32() : 0;
        int chH = ch.TryGetProperty("frame_h", out var hEl) ? hEl.GetInt32() : 0;
        if (chW <= 0 || chH <= 0) return null;

        Texture2D? tuTex = null;
        int tuW = 0, tuH = 0;
        float tuOrtho = 3.875f, pivX = 0f, pivY = 0f, pivZ = 0f;

        if (el.TryGetProperty("turret", out var tu) && tu.ValueKind == JsonValueKind.Object)
        {
            string tuFile = tu.TryGetProperty("texture", out var tuTexEl) ? (tuTexEl.GetString() ?? "") : "";
            if (!string.IsNullOrEmpty(tuFile))
            {
                tuTex = LoadTextureOptional($"res://Assets/Sprites/Prerendered/{tuFile}");
            }
            if (tuTex != null)
            {
                tuW = tu.TryGetProperty("frame_w", out var tw) ? tw.GetInt32() : 0;
                tuH = tu.TryGetProperty("frame_h", out var th) ? th.GetInt32() : 0;
                tuOrtho = tu.TryGetProperty("ortho_scale", out var to) ? to.GetSingle() : 3.875f;
                pivX = tu.TryGetProperty("pivot_x", out var px) ? px.GetSingle() : 0f;
                pivY = tu.TryGetProperty("pivot_y", out var py) ? py.GetSingle() : 0f;
                pivZ = tu.TryGetProperty("pivot_z", out var pz) ? pz.GetSingle() : 0f;
            }
        }

        return new PrerenderSpriteAsset
        {
            Key = key,
            ChassisTexture = chTex,
            ChassisFrameW = chW,
            ChassisFrameH = chH,
            ChassisOrthoScale = ch.TryGetProperty("ortho_scale", out var co) ? co.GetSingle() : 6.2f,
            TurretTexture = tuTex,
            TurretFrameW = tuW,
            TurretFrameH = tuH,
            TurretOrthoScale = tuOrtho,
            TurretPivotX = pivX,
            TurretPivotY = pivY,
            TurretPivotZ = pivZ,
            Directions = el.TryGetProperty("directions", out var d) ? d.GetInt32() : 32,
            AnimFrames = el.TryGetProperty("anim_frames", out var af) ? af.GetInt32() : 1,
            WalkCycleDistance = el.TryGetProperty("walk_cycle_distance", out var wc) ? wc.GetSingle() : 0f,
            Cols = el.TryGetProperty("cols", out var c) ? c.GetInt32() : 8,
            Rows = el.TryGetProperty("rows", out var r) ? r.GetInt32() : 4,
            CameraTiltDeg = el.TryGetProperty("camera_tilt_deg", out var ct) ? ct.GetSingle() : 38f,
            WorldScale = el.TryGetProperty("world_scale", out var ws) ? ws.GetSingle() : 0.528f,
            PixelArt = !el.TryGetProperty("pixel_art", out var pa) || pa.ValueKind != JsonValueKind.False
        };
    }

    private static Texture2D? LoadTextureOptional(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            var loaded = ResourceLoader.Load<Texture2D>(resPath);
            if (loaded != null) return loaded;
        }

        string absPath = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(absPath)) return null;
        var img = Image.LoadFromFile(absPath);
        return img != null ? ImageTexture.CreateFromImage(img) : null;
    }
}
