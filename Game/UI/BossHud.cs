using Godot;
using ConvoyArena.Enemies.Boss;
using static ConvoyArena.Enemies.Boss.BossDefinition;

namespace ConvoyArena.UI;

public partial class BossHud : Control
{
    private const float BannerIn = 0.6f;
    private const float BannerOut = 2.6f;
    private const float KillBannerIn = 0.20f;
    private const float KillBannerHoldEnd = 0.86f;
    private const float KillBannerTotal = 1.32f;
    private static readonly Color Panel = new("#211e1c");
    private static readonly Color Edge = new("#82513c");
    private static readonly Color Rust = new("#a24e3c");
    private static readonly Color Trail = new("#d18c63");
    private static readonly Color VictoryPanel = new("#1a1510");
    private static readonly Color VictoryEdge = PixelUi.FusionGold;
    private static readonly Color VictoryAccent = PixelUi.EmberBright;
    private static readonly float[] PhaseMarkers = { PhaseThreeHp, PhaseTwoHp };

    private Font _font = null!;
    private Font _numbers = null!;
    private float _intro;
    private float _deathTime = -1f;
    private float _killBannerTime = -1f;
    private bool _killBannerTriggered;
    private float _hp;
    private float _trailHp;
    private float _barAlpha;
    private float _holdTrail;
    private float _flash;
    private int _phase;
    private string? _debugText;

    public void Initialize(PixelUi ui)
    {
        _font = ui.PixelFont;
        _numbers = ui.NumericFont;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ResetDisplay();
    }

    public void ResetDisplay()
    {
        _intro = -1f;
        _deathTime = -1f;
        _killBannerTime = -1f;
        _killBannerTriggered = false;
        _hp = _trailHp = _barAlpha = _holdTrail = _flash = 0f;
        _phase = 0;
        _debugText = null;
        QueueRedraw();
    }

    public void Present(float intro, BossController? boss, string? debugText, float dt)
    {
        _intro = intro;
        _debugText = debugText;
        if (boss != null)
        {
            float hp = boss.HpRatio;
            if (_phase == 0)
            {
                _trailHp = hp;
                _flash = 0.35f;
            }
            else if (hp < _hp)
            {
                _holdTrail = 0.23f;
                _flash = Mathf.Max(_flash, 0.18f);
            }
            if (boss.Phase != _phase && _phase != 0)
                _flash = 0.65f;
            _phase = boss.Phase;
            _hp = hp;
            _holdTrail = Mathf.Max(0f, _holdTrail - dt);
            if (_holdTrail <= 0f)
                _trailHp = Mathf.Max(_hp, Mathf.MoveToward(_trailHp, _hp, dt * (boss.State == SiegeState.Dead ? 1.85f : 0.45f)));

            if (boss.State == SiegeState.Dead)
            {
                _deathTime = boss.DeathFinished ? -1f : boss.DeathElapsed;
                _barAlpha = Mathf.Min(_barAlpha, 1f - Mathf.SmoothStep(0.38f, 1.05f, boss.DeathElapsed));
                if (!_killBannerTriggered && boss.DeathElapsed >= Death.BannerStart)
                {
                    _killBannerTriggered = true;
                    _killBannerTime = 0f;
                }
            }
            else
            {
                _deathTime = -1f;
                _barAlpha = Mathf.MoveToward(_barAlpha, 1f, dt * 4f);
            }
        }
        else if (intro < 0f)
        {
            _barAlpha = 0f;
            _deathTime = -1f;
        }

        if (_killBannerTime >= 0f)
        {
            _killBannerTime += dt;
            if (_killBannerTime >= KillBannerTotal)
            {
                _killBannerTime = -1f;
            }
        }

        _flash = Mathf.Max(0f, _flash - dt);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_font == null) return;
        Vector2 screen = GetViewportRect().Size;
        if (_intro >= 0.4f) DrawIntro(screen);
        if (_deathTime >= 0f) DrawDeathEffects(screen);
        if (_barAlpha > 0f) DrawHealth(screen);
        if (_killBannerTime >= 0f) DrawKillBanner(screen);
        if (_debugText != null)
        {
            string[] lines = _debugText.Split('\n');
            Vector2 pos = new(14f, screen.Y - 75f);
            DrawRect(new Rect2(pos - new Vector2(5f, 17f), new Vector2(580f, 39f)), new Color(Panel, 0.93f));
            foreach (string line in lines)
            {
                DrawString(_font, pos, line, fontSize: 12, modulate: PixelUi.TextPrimary);
                pos.Y += 17f;
            }
        }
    }

    private void DrawDeathEffects(Vector2 screen)
    {
        float t = _deathTime;

        // 0.15 ~ 3.55s：柔和电影暗角边框，引导玩家注意力集中在 Boss 身上
        if (t >= Death.HitstopEnd && t < 3.55f)
        {
            float vignetteAlpha = Mathf.SmoothStep(Death.HitstopEnd, 0.58f, t)
                * (1f - Mathf.SmoothStep(2.90f, 3.55f, t));
            if (vignetteAlpha > 0.01f)
            {
                for (int i = 0; i < 8; i++)
                {
                    float inset = i * 6f + 3f;
                    DrawRect(
                        new Rect2(Vector2.One * inset, screen - Vector2.One * inset * 2f),
                        new Color(0.06f, 0.04f, 0.03f, vignetteAlpha * (0.28f - i * 0.030f)),
                        filled: false,
                        width: 6f);
                }
            }
        }

        // 0.00 ~ 0.15s：致命一击瞬间的锐利微白全屏闪光
        if (t < Death.HitstopEnd)
        {
            float hitFlash = 1f - t / Death.HitstopEnd;
            DrawRect(new Rect2(Vector2.Zero, screen), new Color(1f, 0.99f, 0.94f, 0.22f * hitFlash));
        }

        // 2.20 ~ 2.54s：巨型爆炸触发瞬间的强烈炽白冲击全屏闪光
        if (t >= Death.ChainEnd && t < 2.54f)
        {
            float u = (t - Death.ChainEnd) / (2.54f - Death.ChainEnd);
            float blastFlash = Mathf.Pow(1f - Mathf.Clamp(u, 0f, 1f), 2.15f);
            Color flashColor = new Color(1f, 0.97f, 0.88f).Lerp(new Color(1f, 0.76f, 0.36f), u);
            DrawRect(new Rect2(Vector2.Zero, screen), new Color(flashColor.R, flashColor.G, flashColor.B, 0.56f * blastFlash));
        }
    }

    private void DrawKillBanner(Vector2 screen)
    {
        float bt = _killBannerTime;
        float enter = Mathf.SmoothStep(0f, 1f, bt / KillBannerIn);
        float exit = Mathf.SmoothStep(0f, 1f, (bt - KillBannerHoldEnd) / (KillBannerTotal - KillBannerHoldEnd));
        float alpha = enter * (1f - exit);
        if (alpha <= 0.01f) return;

        // 柔和金橙凯旋边缘辉光
        for (int i = 0; i < 6; i++)
        {
            float inset = i * 4f + 2f;
            DrawRect(
                new Rect2(Vector2.One * inset, screen - Vector2.One * inset * 2f),
                new Color(VictoryEdge.R, VictoryEdge.G, VictoryEdge.B, alpha * (0.18f - i * 0.025f)),
                filled: false,
                width: 4f);
        }

        float slideX = (-0.28f * (1f - enter) + 0.32f * exit) * screen.X;
        Vector2 top = new(Mathf.Round(slideX), Mathf.Round(screen.Y * 0.35f - 62f));
        const float bannerHeight = 124f;
        var rect = new Rect2(top, new Vector2(screen.X, bannerHeight));

        DrawRect(rect, new Color(VictoryPanel.R, VictoryPanel.G, VictoryPanel.B, 0.94f * alpha));
        DrawRect(rect, new Color(VictoryEdge, alpha), filled: false, width: 2.5f);
        DrawLine(top + new Vector2(0f, 6f), top + new Vector2(screen.X, 6f), new Color(VictoryAccent, 0.52f * alpha), 1.5f);
        DrawLine(top + new Vector2(0f, bannerHeight - 6f), top + new Vector2(screen.X, bannerHeight - 6f), new Color(VictoryAccent, 0.52f * alpha), 1.5f);

        // 左右两侧凯旋斜纹装饰翼
        float wing = Mathf.Max(0f, (screen.X - 490f) * 0.5f);
        Color stripe = new(VictoryEdge.Darkened(0.45f), 0.72f * alpha);
        for (float i = 20f; i < wing - 14f; i += 14f)
        {
            DrawLine(top + new Vector2(i - 9f, 84f), top + new Vector2(i + 9f, 41f), stripe, 5f);
            DrawLine(top + new Vector2(screen.X - i - 9f, 84f), top + new Vector2(screen.X - i + 9f, 41f), stripe, 5f);
        }

        // 横幅锁定位后的金色高光扫掠（严格裁切在横幅边框内）
        if (bt >= 0.16f && bt <= 0.62f)
        {
            float sweepU = (bt - 0.16f) / 0.46f;
            float sweepX = Mathf.Lerp(-80f, screen.X + 80f, sweepU);
            float sweepAlpha = Mathf.Sin(sweepU * Mathf.Pi) * 0.24f * alpha;
            float topY = top.Y + 3f;
            float botY = top.Y + bannerHeight - 3f;
            Vector2[] sheenQuad =
            {
                new(Mathf.Clamp(sweepX - 18f, top.X, top.X + screen.X), botY),
                new(Mathf.Clamp(sweepX + 26f, top.X, top.X + screen.X), botY),
                new(Mathf.Clamp(sweepX + 74f, top.X, top.X + screen.X), topY),
                new(Mathf.Clamp(sweepX + 30f, top.X, top.X + screen.X), topY)
            };
            DrawColoredPolygon(sheenQuad, new Color(1f, 0.96f, 0.74f, sweepAlpha));
        }

        // 凯旋标题排版（与首领入场警报呼应）
        DrawString(_font, top + Vector2.Down * 30f, "BOSS ELIMINATED — 首领击杀",
            HorizontalAlignment.Center, screen.X, 17, new Color(VictoryEdge, alpha));

        string headline = $"{DisplayName} · 已击杀";
        DrawString(_font, top + new Vector2(2f, 75f), headline,
            HorizontalAlignment.Center, screen.X, 38, new Color(0.05f, 0.03f, 0.02f, 0.90f * alpha));
        DrawString(_font, top + Vector2.Down * 73f, headline,
            HorizontalAlignment.Center, screen.X, 38, new Color(PixelUi.TextPrimary, alpha));

        DrawString(_numbers, top + Vector2.Down * 102f, $"{EnglishName} NEUTRALIZED",
            HorizontalAlignment.Center, screen.X, 15, new Color(VictoryAccent, alpha));
    }

    private void DrawHealth(Vector2 screen)
    {
        float width = Mathf.Min(488f, screen.X - 28f);
        Vector2 origin = new(Mathf.Floor((screen.X - width) * 0.5f), 98f);
        var panel = new Rect2(origin, new Vector2(width, 45f));
        Color border = Edge.Lerp(Trail, Mathf.Clamp(_flash * 1.7f, 0f, 1f));
        DrawRect(panel, new Color(Panel, _barAlpha * 0.96f));
        DrawRect(panel, new Color(border, _barAlpha), filled: false, width: 2f);
        DrawString(_font, origin + new Vector2(11f, 19f), DisplayName,
            fontSize: 16, modulate: new Color(PixelUi.TextPrimary, _barAlpha));
        DrawString(_numbers, origin + new Vector2(10f, 19f), $"{Mathf.CeilToInt(_hp * 100f)}%",
            HorizontalAlignment.Right, width - 20f, 15, new Color(Trail, _barAlpha));
        var bar = new Rect2(origin + new Vector2(10f, 26f), new Vector2(width - 20f, 11f));
        DrawRect(bar, new Color(0.10f, 0.08f, 0.07f, _barAlpha));
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * _trailHp, bar.Size.Y)), new Color(Trail, _barAlpha));
        DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * _hp, bar.Size.Y)),
            new Color(Rust.Lerp(Trail, Mathf.Clamp(_flash, 0f, 0.45f)), _barAlpha));
        foreach (float threshold in PhaseMarkers)
        {
            Vector2 marker = bar.Position + Vector2.Right * Mathf.Round(bar.Size.X * threshold);
            DrawLine(marker - Vector2.Down * 2f, marker + Vector2.Down * 14f, new Color(Panel, _barAlpha), 3f);
            DrawLine(marker, marker + Vector2.Down * 11f, new Color(Trail, _barAlpha * 0.82f), 1f);
        }
    }

    private void DrawIntro(Vector2 screen)
    {
        float edgeAlpha = Mathf.SmoothStep(0f, 1f, (_intro - 0.4f) / 0.22f)
            * (1f - Mathf.SmoothStep(0f, 1f, (_intro - 2.64f) / 0.75f));
        for (int i = 0; i < 9; i++)
        {
            float inset = i * 4f + 2f;
            DrawRect(new Rect2(Vector2.One * inset, screen - Vector2.One * inset * 2f),
                new Color(0.45f, 0.14f, 0.11f, edgeAlpha * (0.34f - i * 0.032f)), false, 4f);
        }
        if (_intro < BannerIn || _intro >= BannerOut + 0.45f) return;

        float slip = -1f + Mathf.SmoothStep(0f, 1f, (_intro - BannerIn) / 0.44f)
            + Mathf.SmoothStep(0f, 1f, (_intro - BannerOut) / 0.45f);
        Vector2 top = new(Mathf.Round(screen.X * slip), Mathf.Round(screen.Y * 0.245f - 63f));
        var rect = new Rect2(top, new Vector2(screen.X, 126f));
        DrawRect(rect, new Color(0.095f, 0.079f, 0.072f, 0.96f));
        DrawRect(rect, Edge, false, 2f);
        DrawLine(top + new Vector2(0f, 6f), top + new Vector2(screen.X, 6f), Edge.Darkened(0.44f), 1f);
        DrawLine(top + new Vector2(0f, 119f), top + new Vector2(screen.X, 119f), Edge.Darkened(0.44f), 1f);

        float wing = Mathf.Max(0f, (screen.X - 440f) * 0.5f);
        for (float i = 20f; i < wing - 14f; i += 14f)
        {
            Color stripe = Edge.Darkened(0.42f);
            DrawLine(top + new Vector2(i - 9f, 86f), top + new Vector2(i + 9f, 43f), stripe, 5f);
            DrawLine(top + new Vector2(screen.X - i - 9f, 86f), top + new Vector2(screen.X - i + 9f, 43f), stripe, 5f);
        }

        DrawString(_font, top + Vector2.Down * 31f, "WARNING — 首领警报", HorizontalAlignment.Center, screen.X, 17, Trail);
        DrawString(_font, top + Vector2.Down * 74f, DisplayName, HorizontalAlignment.Center, screen.X, 39, PixelUi.TextPrimary);
        DrawString(_numbers, top + Vector2.Down * 102f, EnglishName, HorizontalAlignment.Center, screen.X, 16, Trail);
    }
}
