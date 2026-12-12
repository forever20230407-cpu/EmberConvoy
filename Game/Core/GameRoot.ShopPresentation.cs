using System.Collections.Generic;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    private const float ParkAt = .20f;
    private const float InteractiveAt = .69f;
    private const float FramedAt = .90f;
    private const float DepartAt = .54f;
    private float _shopTime;
    private bool _departing;
    private Vector2 _shopOrigin;
    private Vector2 _shotStart;
    private float _shotZoom;
    private float _shopOpacity;

    private void BeginShopPresentation()
    {
        _manualAttackQueued = false;
        _hitstopTimer = 0f;
        _departing = false;
        _shopTime = 0f;
        _shopOpacity = 0f;
        _sceneFadeAlpha = 0f;
        _sfx.FadeOutCombat();

        // 就近停车。即使临时加挂到满编，车尾也要留在场内，车头留出重新起步的距离。
        float limit = _arena.HalfSize;
        _shopOrigin = new Vector2(
            Mathf.Clamp(_convoy.LeadPosition.X, -limit + 325f, limit - 335f),
            Mathf.Clamp(_convoy.LeadPosition.Y, -limit + 94f, limit - 94f));
        _shotZoom = _camera.CurrentZoomScalar;
    }

    private void StepShopPresentation(float dt)
    {
        float previous = _shopTime;
        _shopTime += dt;
        if (_departing)
        {
            StepDeparture(dt);
            return;
        }

        // 修复、转向和重新连接车钩发生在短暂的暮色遮光最深处，战场贴花保留到下一波。
        if (previous < 1.25f) _decals.Step(dt);
        if (_sceneFadeRect != null && previous < .57f)
        {
            float shade = Mathf.SmoothStep(0f, .18f, _shopTime) * (1f - Mathf.SmoothStep(.23f, .57f, _shopTime));
            _sceneFadeRect.Visible = shade > 0f;
            _sceneFadeRect.Color = new Color(.056f, .044f, .042f, .97f * shade);
        }
        if (_shopTime < ParkAt) return;

        if (previous < ParkAt)
        {
            _convoy.PositionForService(_shopOrigin, 0f);
            _shotStart = _convoy.GetConvoyCentroid();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        }

        float light = Mathf.SmoothStep(ParkAt, .72f, _shopTime);
        _convoy.StepParkedFormation(_shopOrigin, dt, light);
        SetShopLight(light);
        var pose = _camera.ComputeShopPose(_shopOrigin, _convoy.Units[^1].Position);
        if (previous < FramedAt)
        {
            float t = Mathf.SmoothStep(ParkAt, FramedAt, _shopTime);
            BlendShot(pose.Position, pose.Zoom, t);
        }
        else
        {
            // 加挂、拆解和窗口变化都沿用同一个取景函数。位置更新后再投影交互标记。
            float t = 1f - Mathf.Exp(-16f * dt);
            Vector2 center = _camera.BasePosition.Lerp(pose.Position, t);
            float zoom = Mathf.Lerp(_camera.BaseZoom, pose.Zoom, t);
            if (center.DistanceSquaredTo(pose.Position) < .0001f) center = pose.Position;
            if (Mathf.Abs(zoom - pose.Zoom) < .0001f) zoom = pose.Zoom;
            _camera.SnapTo(center, zoom);
        }
        _camera.ForceUpdateScroll();
        _shopOpacity = Mathf.SmoothStep(.44f, .85f, _shopTime);
        _shopUi.SetPresentation(_shopOpacity, _shopTime >= InteractiveAt);
    }

    private void HandleNextWaveClicked()
    {
        if (_phase != GamePhase.Shop || _departing || _shopTime < InteractiveAt) return;
        _departing = true;
        _shotStart = _camera.GlobalPosition;
        _shotZoom = _camera.CurrentZoomScalar;
        _shopTime = 0f;
        _shopUi.SetPresentation(_shopOpacity, false);
        _sfx.Play(SoundCue.UiInteract);
    }

    private void StepDeparture(float dt)
    {
        _shopUi.SetPresentation(_shopOpacity * (1f - Mathf.SmoothStep(0f, .23f, _shopTime)), false);
        float light = 1f - Mathf.SmoothStep(.04f, DepartAt, _shopTime);
        SetShopLight(light);
        _convoy.StepParkedFormation(_shopOrigin, dt, light);
        float cruise = (_convoy.MainTractor?.CruiseSpeed ?? GameConfig.BaseCruiseSpeed) * _convoy.WeightSpeedFactor;
        var combat = _camera.ComputeDesiredPose(_shopOrigin, _convoy.GetConvoyCentroid(),
            Vector2.Right * cruise, _convoy.Units.Count, _convoy.GetHighestTier(), false, _arena.HalfSize);
        BlendShot(combat.Position, combat.Zoom, Mathf.SmoothStep(0f, DepartAt, _shopTime));
        _camera.ForceUpdateScroll();
        if (_shopTime < DepartAt) return;

        _shopUi.Close();
        BeginWave(_currentWave + 1, departing: true);
    }

    private void BlendShot(Vector2 center, float zoom, float t)
    {
        // 等比例推拉，整备镜头不受战斗冲击变焦上限约束。
        _camera.SnapTo(_shotStart.Lerp(center, t), _shotZoom * Mathf.Pow(zoom / _shotZoom, t));
    }

    private void SetShopLight(float light)
    {
        _worldRenderer.ShopLight = light;
        _arenaRenderer.Modulate = Colors.White.Lerp(new Color(.73f, .68f, .64f), light);
        _decals.Modulate = _arenaRenderer.Modulate;
    }

    private static readonly Key[] DriveKeys =
    {
        Key.W, Key.A, Key.S, Key.D, Key.Up, Key.Left, Key.Down, Key.Right, Key.Space, Key.Shift
    };
    private readonly HashSet<Key> _blockedKeys = new();
    private bool _waitForFireRelease;

    // 只拦截过渡结束时仍按住的输入，别的键和放开后重新按下的输入立即生效。
    private void BlockHeldShopInputs()
    {
        _blockedKeys.Clear();
        foreach (Key key in DriveKeys)
            if (Input.IsKeyPressed(key)) _blockedKeys.Add(key);
        _waitForFireRelease = Input.IsMouseButtonPressed(MouseButton.Left);
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventKey { Pressed: false } key) _blockedKeys.Remove(key.Keycode);
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }) _waitForFireRelease = false;
    }

    private bool BattleKeyHeld(Key key)
    {
        if (Input.IsKeyPressed(key)) return !_blockedKeys.Contains(key);
        _blockedKeys.Remove(key); // 窗口失焦可能没有释放事件。
        return false;
    }
}
