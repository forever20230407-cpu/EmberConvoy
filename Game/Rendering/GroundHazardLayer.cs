using System;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

/// <summary>
/// 统一地面危险域渲染层（ZIndex = -25，位于地砖/弹坑之上、单位阴影与车体之下）：
/// 将全部酸液毒气池、飞行中酸液落点与自爆怪热浪预警打包进 RGBAFloat 数据纹理，
/// 按相交包围盒合并绘制，SDF 融合重叠区域并保留可读的实际危险边界。
/// </summary>
public partial class GroundHazardLayer : Node2D
{
    private const string ShaderPath = "res://Assets/Shaders/ground_hazard_field.gdshader";
    private const int TexWidth = 40;
    private const int TexHeight = 6;
    private const int MaxAcid = 40;
    private const int MaxLanding = 24;
    private const int MaxBoomer = 32;

    private readonly float[] _floatBuffer = new float[TexWidth * TexHeight * 4];
    private readonly byte[] _byteBuffer = new byte[TexWidth * TexHeight * 4 * sizeof(float)];
    private readonly float[] _boomerFuseTimers = new float[MaxBoomer];

    private Image _dataImage = null!;
    private ImageTexture _dataTexture = null!;
    private ShaderMaterial? _shaderMaterial;

    private readonly Rect2[] _regions = new Rect2[MaxAcid + MaxLanding + MaxBoomer];
    private int _regionCount;
    private bool _hasHazards;

    public void Initialize()
    {
        ZIndex = -25;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;

        _dataImage = Image.CreateEmpty(TexWidth, TexHeight, false, Image.Format.Rgbaf);
        _dataTexture = ImageTexture.CreateFromImage(_dataImage);

        Shader? shader = GD.Load<Shader>(ShaderPath);
        if (shader == null)
        {
            GD.PushError($"[GroundHazardLayer] 无法加载着色器: {ShaderPath}");
            return;
        }

        _shaderMaterial = new ShaderMaterial { Shader = shader };
        _shaderMaterial.SetShaderParameter("data_tex", _dataTexture);
        _shaderMaterial.SetShaderParameter("pixel_size", 1.0f);
        _shaderMaterial.SetShaderParameter("acid_count", 0);
        _shaderMaterial.SetShaderParameter("landing_count", 0);
        _shaderMaterial.SetShaderParameter("boomer_count", 0);
        _shaderMaterial.SetShaderParameter("u_time", 0f);
        Material = _shaderMaterial;
    }

    public void RenderFrame(
        AcidPoolEntity[] acidPools,
        ProjectileEntity[] projectiles,
        EnemyEntity[] enemies,
        Vector2 cameraCenter,
        float zoomScalar,
        float elapsedTime)
    {
        if (_shaderMaterial == null)
        {
            return;
        }

        Vector2 cullHalfSize = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, zoomScalar) + new Vector2(120f, 120f);
        var cullRect = new Rect2(cameraCenter - cullHalfSize, cullHalfSize * 2f);

        _regionCount = 0;
        int acidCount = PackAcidPools(acidPools, cullRect);
        int landingCount = PackIncomingAcidLandings(projectiles, cullRect);
        int boomerCount = PackPrimedBoomers(enemies, cullRect);

        if (acidCount == 0 && landingCount == 0 && boomerCount == 0)
        {
            if (_hasHazards)
            {
                _hasHazards = false;
                Visible = false;
                QueueRedraw();
            }
            return;
        }

        Buffer.BlockCopy(_floatBuffer, 0, _byteBuffer, 0, _byteBuffer.Length);
        _dataImage.SetData(TexWidth, TexHeight, false, Image.Format.Rgbaf, _byteBuffer);
        _dataTexture.Update(_dataImage);

        _shaderMaterial.SetShaderParameter("acid_count", acidCount);
        _shaderMaterial.SetShaderParameter("landing_count", landingCount);
        _shaderMaterial.SetShaderParameter("boomer_count", boomerCount);
        _shaderMaterial.SetShaderParameter("u_time", elapsedTime);

        _hasHazards = true;
        Visible = true;
        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _regionCount; i++)
            DrawRect(_regions[i], Colors.White);
    }

    private int PackAcidPools(
        AcidPoolEntity[] acidPools,
        Rect2 cullRect)
    {
        int count = 0;
        for (int i = 0; i < acidPools.Length && count < MaxAcid; i++)
        {
            AcidPoolEntity pool = acidPools[i];
            if (!pool.Active)
            {
                continue;
            }

            float pad = pool.Radius + 20f;
            if (!IntersectsCircle(cullRect, pool.Position, pad))
            {
                continue;
            }

            float remaining = Mathf.Max(0f, pool.Duration - pool.Age);
            float fadeIn = Mathf.Clamp(pool.Age / 0.14f, 0f, 1f);
            float fadeOutErode = Mathf.Clamp(remaining / 1.10f, 0f, 1f);
            float lifeAlpha = (.60f + .40f * fadeIn) * (.47f + .53f * Mathf.Clamp(remaining / .28f, 0f, 1f));
            float splashEnergy = Mathf.Clamp(1f - pool.Age / 0.42f, 0f, 1f);

            WriteTexel(count, 0, pool.Position.X, pool.Position.Y, pool.Radius, lifeAlpha);
            WriteTexel(count, 1, pool.Age, fadeOutErode, pool.Seed, splashEnergy);

            IncludeRegion(pool.Position, pool.Radius + 18f);
            count++;
        }

        return count;
    }

    private int PackIncomingAcidLandings(
        ProjectileEntity[] projectiles,
        Rect2 cullRect)
    {
        int count = 0;
        for (int i = 0; i < projectiles.Length && count < MaxLanding; i++)
        {
            ProjectileEntity proj = projectiles[i];
            if (!proj.Active || proj.Kind != ProjectileKind.AcidGlob)
            {
                continue;
            }

            float radius = proj.SplashRadius > 4f ? proj.SplashRadius : 40f;
            if (!IntersectsCircle(cullRect, proj.TargetPos, radius + 16f))
            {
                continue;
            }

            float progress = Mathf.Clamp(proj.Life / Mathf.Max(0.01f, proj.MaxLife), 0f, 1f);
            float seed = proj.StartPos.X * 0.11f + proj.TargetPos.Y * 0.17f + i * 1.37f;
            float heightRatio = Mathf.Sin(progress * Mathf.Pi);

            WriteTexel(count, 2, proj.TargetPos.X, proj.TargetPos.Y, radius, progress);
            WriteTexel(count, 3, seed, heightRatio, 0f, 0f);

            IncludeRegion(proj.TargetPos, radius + 14f);
            count++;
        }

        return count;
    }

    private int PackPrimedBoomers(
        EnemyEntity[] enemies,
        Rect2 cullRect)
    {
        int count = 0;
        for (int i = 0; i < enemies.Length; i++)
        {
            EnemyEntity enemy = enemies[i];
            if (!enemy.Active || enemy.Kind != EnemyKind.Boomer || !enemy.IsPrimed)
            {
                continue;
            }

            float radius = enemy.Spec.SpecialRadius > 1f ? enemy.Spec.SpecialRadius : 70f;
            if (!IntersectsCircle(cullRect, enemy.Position, radius + 20f))
            {
                continue;
            }

            float fuseDuration = enemy.Spec.SpecialCooldown > 0.05f ? enemy.Spec.SpecialCooldown : 0.58f;
            float fuseProgress = 1f - Mathf.Clamp(enemy.FuseTimer / fuseDuration, 0f, 1f);

            int slot = count;
            if (count < MaxBoomer)
            {
                count++;
            }
            else
            {
                // 超出槽位上限时优先保留引信剩余时间最短（最紧急）的自爆怪
                int leastUrgentSlot = -1;
                float longestFuse = enemy.FuseTimer;
                for (int k = 0; k < MaxBoomer; k++)
                {
                    if (_boomerFuseTimers[k] > longestFuse)
                    {
                        longestFuse = _boomerFuseTimers[k];
                        leastUrgentSlot = k;
                    }
                }

                if (leastUrgentSlot < 0)
                {
                    continue;
                }
                slot = leastUrgentSlot;
            }

            _boomerFuseTimers[slot] = enemy.FuseTimer;
            WriteTexel(slot, 4, enemy.Position.X, enemy.Position.Y, radius, fuseProgress);
            WriteTexel(slot, 5, i * 1.618f, enemy.JumpZ, 0f, 0f);
        }

        // 只处理实际保留的槽位，避免被替换的预警扩大可见区。
        for (int i = 0; i < count; i++)
        {
            int offset = (4 * TexWidth + i) * 4;
            IncludeRegion(new Vector2(_floatBuffer[offset], _floatBuffer[offset + 1]), _floatBuffer[offset + 2] + 16f);
        }
        return count;
    }

    private void WriteTexel(int col, int row, float r, float g, float b, float a)
    {
        int offset = (row * TexWidth + col) * 4;
        _floatBuffer[offset] = r;
        _floatBuffer[offset + 1] = g;
        _floatBuffer[offset + 2] = b;
        _floatBuffer[offset + 3] = a;
    }

    private static bool IntersectsCircle(Rect2 rect, Vector2 center, float radius)
    {
        float closestX = Mathf.Clamp(center.X, rect.Position.X, rect.End.X);
        float closestY = Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y);
        float dx = center.X - closestX;
        float dy = center.Y - closestY;
        return dx * dx + dy * dy <= radius * radius;
    }

    private void IncludeRegion(Vector2 center, float radius)
    {
        // 两处相距很远的小滩不必令整屏运行逐像素噪声和距离场。合并相交包围盒，
        // 每次扩大后重新检查，保证最终矩形互不重叠，同一像素只混合一次。
        var half = new Vector2(radius, radius);
        var next = new Rect2(center - half, half * 2f);
        for (int i = 0; i < _regionCount;)
        {
            if (!_regions[i].Intersects(next))
            {
                i++;
                continue;
            }
            next = next.Merge(_regions[i]);
            _regions[i] = _regions[--_regionCount];
            i = 0;
        }
        _regions[_regionCount++] = next;
    }
}
