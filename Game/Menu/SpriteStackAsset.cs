using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;

namespace ConvoyArena.Menu;

/// <summary>
/// 水平 Z 切片 Sprite Stacking 资产：加载 Blender 预烘焙的切片图集，
/// 自动依据 px_per_meter 与渲染倍率解耦显示尺寸，保证不同精度资产在屏幕上体积比例一致。
/// </summary>
public sealed class SpriteStackAsset
{
    public const float ReferenceLogicalPxPerMeter = 14.5f;

    public Texture2D Texture { get; init; } = null!;
    public int FrameW { get; init; }
    public int FrameH { get; init; }
    public int Slices { get; init; }
    public float LayerStep { get; init; } = 0.72f;
    public float PxPerMeter { get; init; } = ReferenceLogicalPxPerMeter;

    /// <summary>
    /// 按由底到顶顺序绘制所有 Z 切片。
    /// logicalPos 与 logicalBounceZ 均在逻辑坐标系下传入，renderScale 将其映射至当前渲染分辨率。
    /// </summary>
    public void DrawStack(
        CanvasItem canvas,
        Vector2 logicalPos,
        float angleRad,
        Color tint,
        float scale = 1f,
        float logicalBounceZ = 0f,
        float renderScale = 1f)
    {
        float assetToRender = (ReferenceLogicalPxPerMeter / Mathf.Max(1f, PxPerMeter)) * renderScale;
        float drawScale = scale * assetToRender;

        Vector2 size = new(FrameW, FrameH);
        Vector2 half = size * 0.5f;
        var destRect = new Rect2(-half, size);
        var scaleVec = new Vector2(drawScale, drawScale);

        Vector2 basePos = logicalPos * renderScale;
        float bouncePx = logicalBounceZ * renderScale * scale;
        float stepPx = LayerStep * drawScale;

        for (int k = 0; k < Slices; k++)
        {
            float yOffset = -(k * stepPx + bouncePx);
            canvas.DrawSetTransform(basePos + new Vector2(0f, yOffset), angleRad, scaleVec);
            var srcRect = new Rect2(k * FrameW, 0f, FrameW, FrameH);
            canvas.DrawTextureRectRegion(Texture, destRect, srcRect, tint);
        }

        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>
    /// 沿黄昏低角度光线方向绘制柔和斜投影（自动按 LayerStep 与资产精度保持统一投影长度）。
    /// </summary>
    public void DrawShadow(
        CanvasItem canvas,
        Vector2 logicalPos,
        float angleRad,
        Color shadowColor,
        Vector2 logicalShadowPerUnitHeight,
        float scale = 1f,
        float renderScale = 1f)
    {
        float assetToRender = (ReferenceLogicalPxPerMeter / Mathf.Max(1f, PxPerMeter)) * renderScale;
        float drawScale = scale * assetToRender;

        Vector2 size = new(FrameW, FrameH);
        Vector2 half = size * 0.5f;
        var destRect = new Rect2(-half, size);
        var scaleVec = new Vector2(drawScale, drawScale);

        Vector2 basePos = logicalPos * renderScale;
        // 将投影步进绑定到每层实际逻辑高度（LayerStep / PxPerMeter），避免提高切片密度后拉长阴影
        float sliceLogicalHeight = LayerStep * (ReferenceLogicalPxPerMeter / Mathf.Max(1f, PxPerMeter)) / 0.72f;
        Vector2 stepOffset = logicalShadowPerUnitHeight * (sliceLogicalHeight * scale * renderScale);

        int stride = Slices > 44 ? 3 : (Slices > 18 ? 2 : 1);
        Color adjustedColor = stride >= 3
            ? new Color(shadowColor.R, shadowColor.G, shadowColor.B, shadowColor.A * 1.12f)
            : shadowColor;

        for (int k = 0; k < Slices; k += stride)
        {
            canvas.DrawSetTransform(basePos + stepOffset * k, angleRad, scaleVec);
            var srcRect = new Rect2(k * FrameW, 0f, FrameW, FrameH);
            canvas.DrawTextureRectRegion(Texture, destRect, srcRect, adjustedColor);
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
            float pxPerMeter = el.TryGetProperty("px_per_meter", out JsonElement ppmEl)
                ? ppmEl.GetSingle()
                : ReferenceLogicalPxPerMeter;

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
                LayerStep = layerStep,
                PxPerMeter = pxPerMeter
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
