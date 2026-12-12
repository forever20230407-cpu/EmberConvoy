using ConvoyArena.Combat;
using Godot;

namespace ConvoyArena.Rendering;

/// <summary>友方熔渣在履带印上、敌方危险预警下。亮度只取战斗寿命，暂停时保持静止。</summary>
public partial class GroundCinders : Node2D
{
    private CombatSystem _combat = null!;
    private bool _drawn;

    public void Initialize(CombatSystem combat)
    {
        _combat = combat;
        ZIndex = -26;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Process(double delta)
    {
        if (_combat.Cinders.IsEmpty && !_drawn) return;
        _drawn = !_combat.Cinders.IsEmpty;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_drawn) return;
        Rect2 bounds = (GetCanvasTransform().AffineInverse() * GetViewportRect()).Grow(50);
        foreach (ref readonly var c in _combat.Cinders)
        {
            if (!bounds.HasPoint(c.Position)) continue;
            float age = Cinder.Lifetime - c.Remaining;
            float heat = Mathf.Min(1, c.Remaining * 2.8f);
            float phase = c.Position.X * .17f + c.Position.Y * .23f;
            float pulse = Mathf.Sin(age * 10f + phase);
            Color ember = new(1f, .46f, .12f, heat * .84f);
            Color edge = c.Slow ? new Color(.44f, .87f, .81f, heat * .81f) : ember;
            DrawSetTransform(c.Position.Round(), c.Angle);
            // 暗焦痕、橙色熔芯与逸散火星。密集铺设时只画两侧示意，避开敌方危险标记。
            DrawCircle(Vector2.Zero, 14f + pulse * 2, new Color(1f, .32f, .07f, heat * .09f));
            DrawCircle(Vector2.Zero, 10f + pulse, new Color(1f, .38f, .07f, heat * .15f));
            for (int k = -2; k <= 2; k++)
            {
                float r = Mathf.Sin(phase + 4.17f * k);
                Vector2 at = new Vector2(k * 4 - 2, Mathf.Round(3 * r) - 1);
                DrawRect(new Rect2(at - Vector2.One, new Vector2(7, 5)), new Color(.17f, .08f, .065f, heat * .82f));
                DrawRect(new Rect2(at, new Vector2(4, 3)), new Color(.82f, .22f, .06f, heat));
                DrawRect(new Rect2(at, new Vector2(4, 1)), ember);
                if (k == 0 || r > 0)
                    DrawRect(new Rect2(at + Vector2.One, new Vector2(2, 1)), new Color(1f, .88f, .50f, heat));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float t = Mathf.PosMod(phase + age * 1.7f + side * .31f, 1f);
                var spark = new Vector2(4 - t * 18f, side * (4f + 6f * t + pulse)).Round();
                DrawRect(new Rect2(spark, new Vector2(2, 1.4f)), new Color(edge, edge.A * (1 - t)));
                var rim = new Vector2(pulse * 3f, side * c.TriggerRadius).Round();
                DrawRect(new Rect2(rim, new Vector2(3, 1)), new Color(edge, edge.A * .51f));
            }
        }
        DrawSetTransform(Vector2.Zero);
    }
}
