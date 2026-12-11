using Godot;
using ConvoyArena.Enemies.Boss;
using static ConvoyArena.Enemies.Boss.BossDefinition;

namespace ConvoyArena.UI;

public partial class BossHud : Control
{
    private const float BannerIn = 0.6f;
    private const float BannerOut = 2.6f;
    private static readonly Color Panel = new("#211e1c");
    private static readonly Color Edge = new("#82513c");
    private static readonly Color Rust = new("#a24e3c");
    private static readonly Color Trail = new("#d18c63");
    private static readonly float[] PhaseMarkers = { PhaseThreeHp, PhaseTwoHp };

    private Font _font = null!;
    private Font _numbers = null!;
    private float _intro;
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
                _trailHp = Mathf.Max(_hp, Mathf.MoveToward(_trailHp, _hp, dt * (boss.DeathProgress > 0f ? 2f : 0.45f)));

            _barAlpha = boss.State == SiegeState.Dead
                ? Mathf.Min(_barAlpha, 1f - Mathf.SmoothStep(0.26f, 0.92f, boss.DeathProgress))
                : Mathf.MoveToward(_barAlpha, 1f, dt * 4f);
        }
        else if (intro < 0f)
        {
            _barAlpha = 0f;
        }

        _flash = Mathf.Max(0f, _flash - dt);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_font == null) return;
        Vector2 screen = GetViewportRect().Size;
        if (_intro >= 0.4f) DrawIntro(screen);
        if (_barAlpha > 0f) DrawHealth(screen);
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
        Vector2 top = new(Mathf.Round(screen.X * slip), Mathf.Round(screen.Y * 0.37f - 63f));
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
