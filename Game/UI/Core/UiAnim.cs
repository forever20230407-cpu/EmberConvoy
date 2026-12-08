using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Unified Wasteland Modularism animation timing specification:
/// - High-frequency feedback strictly 100-240ms, snappy mechanical easing
/// - Upgrade/fusion sequences ~550ms, strictly non-blocking so rapid chaining never stalls
/// </summary>
public static class UiAnim
{
    public const float HoverDuration    = 0.10f;
    public const float PressDuration    = 0.12f;
    public const float SlideDuration    = 0.17f;
    public const float LatchDuration    = 0.21f;
    public const float RerollDuration   = 0.22f;
    public const float RerollStagger    = 0.035f;
    public const float BannerDuration   = 0.18f;
    public const float FusionDuration   = 0.55f;

    public static void PlayHydraulicPunch(Control target, float dropPx = 4f, float duration = LatchDuration)
    {
        if (!GodotObject.IsInstanceValid(target)) return;
        target.PivotOffset = target.Size * 0.5f;
        var tw = target.CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        tw.SetTrans(Tween.TransitionType.Back);
        tw.SetEase(Tween.EaseType.Out);
        target.Scale = new Vector2(1.04f, 0.94f);
        target.Modulate = new Color(1.22f, 1.18f, 1.10f, 1f);
        tw.Parallel().TweenProperty(target, "scale", Vector2.One, duration);
        tw.Parallel().TweenProperty(target, "modulate", Colors.White, duration);
    }

    public static void PlayBayDropIn(Control target, float delaySec, float duration = RerollDuration)
    {
        if (!GodotObject.IsInstanceValid(target)) return;
        target.Modulate = new Color(0.7f, 0.95f, 1.1f, 0f);
        var tw = target.CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        if (delaySec > 0f) tw.TweenInterval(delaySec);
        tw.SetTrans(Tween.TransitionType.Quad);
        tw.SetEase(Tween.EaseType.Out);
        tw.TweenProperty(target, "modulate", Colors.White, duration);
    }

    public static void PlayCounterPop(Control target, Color flashColor, float duration = 0.20f)
    {
        if (!GodotObject.IsInstanceValid(target)) return;
        target.Modulate = flashColor;
        var tw = target.CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        tw.SetTrans(Tween.TransitionType.Quad);
        tw.SetEase(Tween.EaseType.Out);
        tw.TweenProperty(target, "modulate", Colors.White, duration);
    }

    public static void PlayPanelReveal(Control panel, float duration = 0.19f)
    {
        if (!GodotObject.IsInstanceValid(panel)) return;
        panel.Modulate = new Color(1f, 1f, 1f, 0f);
        var tw = panel.CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        tw.SetTrans(Tween.TransitionType.Cubic);
        tw.SetEase(Tween.EaseType.Out);
        tw.TweenProperty(panel, "modulate", Colors.White, duration);
    }
}
