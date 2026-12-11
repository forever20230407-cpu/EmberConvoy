using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace ConvoyArena.Menu;

/// <summary>
/// 水平 Z 切片 Sprite Stacking 资产：加载 Blender 预烘焙的切片图集，并支持平滑旋转与方向投影绘制。
/// </summary>
public sealed class SpriteStackAsset
{
    public Texture2D Texture { get; init; } = null!;
    public int FrameW { get; init; }
    public int FrameH { get; init; }
    public int Slices { get; init; }
    public float LayerStep { get; init; } = 0.72f;

    public float TotalVisualHeight => (Slices - 1) * LayerStep;

    /// <summary>
    /// 按由底到顶顺序绘制所有 Z 切片，呈现具有真实体积感的高精细像素 Sprite Stacking 效果。
    /// </summary>
    public void DrawStack(
        CanvasItem canvas,
        Vector2 position,
        float angleRad,
        Color tint,
        float scale = 1f,
        float bounceZ = 0f)
    {
        Vector2 size = new(FrameW, FrameH);
        Vector2 half = size * 0.5f;
        var destRect = new Rect2(-half, size);
        var scaleVec = new Vector2(scale, scale);

        for (int k = 0; k < Slices; k++)
        {
            float yOffset = -(k * LayerStep + bounceZ) * scale;
            canvas.DrawSetTransform(position + new Vector2(0f, yOffset), angleRad, scaleVec);
            var srcRect = new Rect2(k * FrameW, 0f, FrameW, FrameH);
            canvas.DrawTextureRectRegion(Texture, destRect, srcRect, tint);
        }

        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>
    /// 沿黄昏低角度光线方向绘制柔和斜投影（每隔 2 层采样一次以兼顾层次与性能）。
    /// </summary>
    public void DrawShadow(
        CanvasItem canvas,
        Vector2 position,
        float angleRad,
        Color shadowColor,
        Vector2 shadowStepPerSlice,
        float scale = 1f)
    {
        Vector2 size = new(FrameW, FrameH);
        Vector2 half = size * 0.5f;
        var destRect = new Rect2(-half, size);
        var scaleVec = new Vector2(scale, scale);
        int step = Slices > 18 ? 2 : 1;

        for (int k = 0; k < Slices; k += step)
        {
            Vector2 offset = shadowStepPerSlice * (k * scale);
            canvas.DrawSetTransform(position + offset, angleRad, scaleVec);
            var srcRect = new Rect2(k * FrameW, 0f, FrameW, FrameH);
            canvas.DrawTextureRectRegion(Texture, destRect, srcRect, shadowColor);
        }

        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    public static Dictionary<string, SpriteStackAsset> LoadManifest(string manifestResPath, string spriteDirResPath)
    {
        var result = new Dictionary<string, SpriteStackAsset>(StringComparer.OrdinalIgnoreCase);
        string absManifest = ProjectSettings.GlobalizePath(manifestResPath);
        if (!File.Exists(absManifest))
        {
            GD.PrintErr($"[SpriteStackAsset] Missing manifest: {absManifest}");
            return result;
        }

        using FileStream stream = File.OpenRead(absManifest);
        using JsonDocument doc = JsonDocument.Parse(stream);
        foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
        {
            JsonElement el = prop.Value;
            if (el.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string file = el.TryGetProperty("texture", out JsonElement texEl) ? texEl.GetString() ?? "" : "";
            int fw = el.TryGetProperty("frame_w", out JsonElement fwEl) ? fwEl.GetInt32() : 0;
            int fh = el.TryGetProperty("frame_h", out JsonElement fhEl) ? fhEl.GetInt32() : 0;
            int slices = el.TryGetProperty("slices", out JsonElement slEl) ? slEl.GetInt32() : 0;
            float layerStep = el.TryGetProperty("layer_step", out JsonElement lsEl) ? lsEl.GetSingle() : 0.72f;

            if (file.Length == 0 || fw <= 0 || fh <= 0 || slices <= 0)
            {
                continue;
            }

            Texture2D? tex = LoadTexture($"{spriteDirResPath}/{file}");
            if (tex == null)
            {
                continue;
            }

            result[prop.Name] = new SpriteStackAsset
            {
                Texture = tex,
                FrameW = fw,
                FrameH = fh,
                Slices = slices,
                LayerStep = layerStep
            };
        }

        return result;
    }

    public static Texture2D? LoadTexture(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            Texture2D? loaded = ResourceLoader.Load<Texture2D>(resPath);
            if (loaded != null)
            {
                return loaded;
            }
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (File.Exists(abs) && Image.LoadFromFile(abs) is { } img)
        {
            return ImageTexture.CreateFromImage(img);
        }

        return null;
    }
}
