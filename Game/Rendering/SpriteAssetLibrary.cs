using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Rendering;

public sealed class SpriteAssetLibrary
{
    public Dictionary<string, PrerenderSpriteAsset> Vehicles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<EnemyKind, PrerenderSpriteAsset> Enemies { get; } = new();
    public PrerenderSpriteAsset? ScrapPile { get; private set; }
    public Texture2D? ArenaFloorTile { get; private set; }
    public Texture2D? OuterSandTile { get; private set; }

    private static readonly Dictionary<string, EnemyKind> EnemyKeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zombie_walker"] = EnemyKind.Walker, ["zombie_runner"] = EnemyKind.Runner, ["zombie_brute"] = EnemyKind.Brute,
        ["zombie_boomer"] = EnemyKind.Boomer, ["zombie_spitter"] = EnemyKind.Spitter
    };

    public void LoadAll()
    {
        Vehicles.Clear(); Enemies.Clear(); ScrapPile = null;
        ArenaFloorTile = LoadTex("res://Assets/Sprites/Ground/arena_tile.png");
        OuterSandTile = LoadTex("res://Assets/Sprites/Ground/outer_sand_tile.png");

        string path = ProjectSettings.GlobalizePath("res://Assets/Sprites/Prerendered/prerender_manifest.json");
        if (!File.Exists(path)) { GD.PrintErr($"[SpriteAssetLibrary] Missing manifest: {path}"); return; }
        using var fs = File.OpenRead(path);
        using var doc = JsonDocument.Parse(fs);
        var root = doc.RootElement;

        if (Obj(root, "vehicles", out var v)) foreach (var e in v.EnumerateObject()) if (ParseEntry(e.Value) is { } a) Vehicles[e.Name] = a;
        if (Obj(root, "enemies", out var en)) foreach (var e in en.EnumerateObject()) if (EnemyKeyMap.TryGetValue(e.Name, out var k) && ParseEntry(e.Value) is { } a) Enemies[k] = a;
        if (Obj(root, "scrap_pile", out var sp)) ScrapPile = ParseEntry(sp);
    }

    public Texture2D? BuildVehiclePreviewIcon(string assetKey, int dirIndex = 4)
    {
        if (!Vehicles.TryGetValue(assetKey, out var a) || ToRgba8(a.ChassisTexture) is not { } chImg) return null;
        int d = Mathf.PosMod(dirIndex, Mathf.Max(1, a.Directions));
        Rect2 chSrc = a.GetChassisSrcRect(d, 0);
        var canvas = Image.CreateEmpty(a.ChassisFrameW, a.ChassisFrameH, false, Image.Format.Rgba8);
        canvas.BlitRect(chImg, new((int)chSrc.Position.X, (int)chSrc.Position.Y, a.ChassisFrameW, a.ChassisFrameH), Vector2I.Zero);

        if (a.TurretTexture != null && ToRgba8(a.TurretTexture) is { } tuImg)
        {
            Rect2 tuSrc = a.GetTurretSrcRect(d); float ang = a.DirIndexToAngle(d);
            Vector2 off = a.ComputeTurretOffset(ang, ang, 0f, 1f) / Mathf.Max(0.01f, a.WorldScale);
            canvas.BlendRect(tuImg, new((int)tuSrc.Position.X, (int)tuSrc.Position.Y, a.TurretFrameW, a.TurretFrameH),
                new(Mathf.RoundToInt((a.ChassisFrameW - a.TurretFrameW) * 0.5f + off.X), Mathf.RoundToInt((a.ChassisFrameH - a.TurretFrameH) * 0.5f + off.Y)));
        }
        return ImageTexture.CreateFromImage(canvas);
    }

    private static PrerenderSpriteAsset? ParseEntry(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object || !Obj(el, "chassis", out var ch)) return null;
        var chTex = Str(ch, "texture") is { Length: > 0 } cf ? LoadTex($"res://Assets/Sprites/Prerendered/{cf}") : null;
        int chW = Int(ch, "frame_w", 0), chH = Int(ch, "frame_h", 0);
        if (chTex == null || chW <= 0 || chH <= 0) return null;

        Texture2D? tuTex = null; int tuW = 0, tuH = 0; float px = 0f, py = 0f, pz = 0f;
        if (Obj(el, "turret", out var tu) && Str(tu, "texture") is { Length: > 0 } tf && LoadTex($"res://Assets/Sprites/Prerendered/{tf}") is { } tt)
        {
            tuTex = tt; tuW = Int(tu, "frame_w", 0); tuH = Int(tu, "frame_h", 0);
            px = Flt(tu, "pivot_x", 0f); py = Flt(tu, "pivot_y", 0f); pz = Flt(tu, "pivot_z", 0f);
        }

        return new()
        {
            ChassisTexture = chTex, ChassisFrameW = chW, ChassisFrameH = chH, ChassisOrthoScale = Flt(ch, "ortho_scale", 6.2f),
            TurretTexture = tuTex, TurretFrameW = tuW, TurretFrameH = tuH, TurretPivotX = px, TurretPivotY = py, TurretPivotZ = pz,
            Directions = Int(el, "directions", 32), AnimFrames = Int(el, "anim_frames", 1),
            WalkCycleDistance = Flt(el, "walk_cycle_distance", 0f), Cols = Int(el, "cols", 8),
            CameraTiltDeg = Flt(el, "camera_tilt_deg", 38f), WorldScale = Flt(el, "world_scale", 0.528f),
            PixelArt = !el.TryGetProperty("pixel_art", out var pa) || pa.ValueKind != JsonValueKind.False
        };
    }

    private static Image? ToRgba8(Texture2D tex)
    {
        if (tex.GetImage() is not { } img) return null;
        if (img.IsCompressed()) img.Decompress();
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
        return img;
    }

    private static Texture2D? LoadTex(string resPath) =>
        ResourceLoader.Exists(resPath) && ResourceLoader.Load<Texture2D>(resPath) is { } res ? res
        : ProjectSettings.GlobalizePath(resPath) is var abs && File.Exists(abs) && Image.LoadFromFile(abs) is { } img ? ImageTexture.CreateFromImage(img) : null;

    private static bool Obj(JsonElement el, string k, out JsonElement v) => el.TryGetProperty(k, out v) && v.ValueKind == JsonValueKind.Object;
    private static string Str(JsonElement el, string k) => el.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
    private static int Int(JsonElement el, string k, int d) => el.TryGetProperty(k, out var v) ? v.GetInt32() : d;
    private static float Flt(JsonElement el, string k, float d) => el.TryGetProperty(k, out var v) ? v.GetSingle() : d;
}
