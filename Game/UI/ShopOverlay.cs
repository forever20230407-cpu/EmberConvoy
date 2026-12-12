using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// 整备阶段的交互层。命中区域和图像使用同一帧的视口坐标，车辆不另做一份 UI 模型。
/// </summary>
public partial class ShopOverlay : CanvasLayer
{
    public event Action<int, int>? OnBuyOfferClicked;
    public event Action<int>? OnToggleLockClicked;
    public event Action? OnRerollClicked;
    public event Action? OnRandomAssembleClicked;
    public event Action? OnNextWaveClicked;
    public event Action<FusionTargetKind, string, int>? OnOrderClicked;
    public event Action<FusionTargetKind, string, int>? OnFuseClicked;
    public event Action<int>? OnEquipSpareTractorPartClicked;
    public event Action<int, int, int>? OnMountSpareModuleClicked;
    public event Action<int, int, int, int>? OnMoveOrSwapMountedModuleClicked;
    public event Action<int, int>? OnUnmountModuleClicked;
    public event Action<int>? OnSellSpareItemClicked;
    public event Action<int, int>? OnSellMountedModuleClicked;
    public event Action<int>? OnSellCarriageClicked;
    public event Action<int, int>? OnMoveCarriageClicked;

    private enum Hit
    {
        None, Buy, Lock, Browse, Reroll, Depart, Random, Vehicle, Socket, Spare, Unmount, Equip,
        Sell, Forward, Backward, Fusions, Fuse, Cancel, Rigs, RigSlot, PreviousPage, NextPage, Order
    }

    private readonly record struct Target(Hit Kind, int Index = 0, int Socket = 0);
    private readonly List<(Target Target, Rect2 Rect)> _hits = new(64);
    private Control _root = null!;
    private Control _canvas = null!;
    private ShaderMaterial _shade = null!;
    private SpriteAssetLibrary _assets = null!;
    private PixelUi _ui = null!;
    private Texture2D _crest = null!;
    private Font _bold = null!;
    private ConvoyController _fleet = null!;
    private ShopModel _shop = null!;
    private int _wave;
    private int _scrap;
    private int _deltaScrap;
    private int _preferredId;
    private float _moneyTime;
    private float _errorTime;
    private string _error = "";
    private Target _errorFor;
    private float _elapsed;
    private float _alpha;
    private Vector2 _pointer;
    private Target _hot;
    private Target _selected;
    private Target _pressed;
    private bool _pressStarted;
    private bool _interactive;
    private bool _choosingFusion;
    private List<FusionCandidate> _fusions = new();
    private readonly float[] _reveal = new float[GameConfig.ShopSlotCount];
    private readonly ShopOffer?[] _lastOffers = new ShopOffer?[GameConfig.ShopSlotCount];

    public bool IsOpen => _root != null && _root.Visible;
    private int Preferred => _fleet.Units.FindIndex(u => u.Id == _preferredId);
    private bool HoldingGun => _selected.Kind == Hit.Spare && _fleet.SpareParts[_selected.Index].TractorPart != null;
    private MountModuleInstance? HeldModule => _selected.Kind switch
    {
        Hit.Spare => _fleet.SpareParts[_selected.Index].MountModule,
        Hit.Socket => _fleet.Units[_selected.Index].MountedModules[_selected.Socket],
        _ => null
    };

    public void Initialize(PixelUi ui, SpriteAssetLibrary library)
    {
        Layer = 20;
        _ui = ui;
        _assets = library;
        _crest = GD.Load<Texture2D>("res://Assets/Sprites/Menu/menu_ember_crest.png");
        _bold = GD.Load<FontFile>("res://Assets/Fonts/Silkscreen-Bold.ttf") ?? _ui.NumericFont;
        _root = PixelUi.AddChildNode(this, ui.CreateRootControl("FieldWorkshop"));
        _shade = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/shop_dusk.gdshader") };
        _root.AddChild(new ColorRect
        {
            Name = "Dusk", AnchorRight = 1, AnchorBottom = 1,
            Material = _shade, MouseFilter = Control.MouseFilterEnum.Ignore
        });
        _canvas = PixelUi.AddChildNode(_root, ui.CreateRootControl("Equipment", visible: true, passInput: true));
        _canvas.Draw += Paint;
        _canvas.Resized += ResizeShade;
        ResizeShade();
    }

    private void ResizeShade()
    {
        _shade.SetShaderParameter("height", _canvas.Size.Y);
        _shade.SetShaderParameter("shelf", Shelf);
        _hits.Clear();
    }

    public void Open(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        Close();
        _root.Show();
        _elapsed = _moneyTime = _errorTime = 0;
        _scrap = convoy.Scrap;
        _rigCount = convoy.Run.Owned.Count;
        _rigFlashUntil = 0;
        _orderFlashUntil = 0;
        _pointer = new(-1, -1);
        _preferredId = -1;
        Array.Clear(_lastOffers);
        _parts.Clear();
        Refresh(clearedWave, shop, convoy);
        SetPresentation(0, false);
    }

    public void SetPresentation(float opacity, bool interactive)
    {
        _alpha = opacity;
        _interactive = interactive;
        _root.Modulate = new Color(1, 1, 1, opacity);
        if (!interactive)
        {
            _pressStarted = false;
            _pressed = _hot = default;
        }
    }

    public void Close()
    {
        CancelSelection();
        _pressStarted = _interactive = false;
        _pressed = _hot = default;
        _hits.Clear();
        _root.Hide();
    }

    public void ShowIncome(int amount)
    {
        _deltaScrap = amount;
        _moneyTime = 1.45f;
    }

    public void ShowError(string reason)
    {
        _error = reason;
        _errorFor = _hot;
        _errorTime = 1.85f;
    }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        // 按住一件商品时用 R 换货，松开鼠标不能买到新商品。
        _pressStarted = false;
        _pressed = default;
        _wave = clearedWave;
        _shop = shop;
        _fleet = convoy;
        _errorTime = 0;
        if (convoy.Run.Owned.Count > _rigCount) _rigFlashUntil = _elapsed + 1.2f;
        _rigCount = convoy.Run.Owned.Count;
        if (_rigIndex >= _rigCount) _rigIndex = 0;
        if (_scrap != convoy.Scrap) ShowIncome(convoy.Scrap - _scrap);
        _scrap = convoy.Scrap;
        for (int i = 0; i < shop.Offers.Length; i++)
        {
            if (shop.Offers[i] != _lastOffers[i])
            {
                _reveal[i] = _elapsed + i * .025f;
                _turn[i] = 0;
            }
            _lastOffers[i] = shop.Offers[i];
        }
        _fusions = convoy.GetAvailableFusions();
        _choosingFusion = false;
        RefreshParts();
        _lastPlan = null;
        _canvas.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen || _alpha <= 0) return;
        float dt = Mathf.Min(.05f, (float)delta);
        _elapsed += dt;
        if (_interactive)
        {
            _moneyTime -= dt;
            _errorTime -= dt;
            _hot = At(_pointer);
        }
        if (_hot != _errorFor && _hot != default) _errorTime = 0;
        for (int i = 0; i < _turn.Length; i++)
        {
            bool browse = _hot.Kind is Hit.Buy or Hit.Browse && _hot.Index == i && !_shop.Offers[i].Sold;
            _turn[i] = Mathf.MoveToward(_turn[i], browse ? 5 : 0, dt * (browse ? 11 : 20));
        }
        _root.MouseDefaultCursorShape = _hot.Kind is Hit.None or Hit.Browse
            ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand;
        _canvas.QueueRedraw();
    }

    private Target At(Vector2 p)
    {
        for (int i = _hits.Count - 1; i >= 0; --i)
            if (_hits[i].Rect.HasPoint(p)) return _hits[i].Target;
        return default;
    }

#if DEBUG
    internal Vector2 ReviewPoint(string kind, int a = 0, int b = 0)
    {
        var target = new Target(Enum.Parse<Hit>(kind), a, b);
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].Target == target && At(_hits[i].Rect.GetCenter()) == target)
                return _hits[i].Rect.GetCenter();
        throw new InvalidOperationException($"Missing shop hit area {target}");
    }
#endif

    public override void _Input(InputEvent ev)
    {
        if (!IsOpen) return;
        if (ev is InputEventMouse mouse)
        {
            _pointer = mouse.Position;
            if (!_interactive) return;
            _hot = At(_pointer);
            if (mouse is not InputEventMouseButton button) return;
            GetViewport().SetInputAsHandled();
            if (_viewingRigs && button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                TurnRigPage(button.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
                return;
            }
            if (button.ButtonIndex == MouseButton.Right && button.Pressed)
            {
                if (_hot.Kind is Hit.Buy or Hit.Lock) OnToggleLockClicked?.Invoke(_hot.Index);
                else CancelSelection();
            }
            if (button.ButtonIndex != MouseButton.Left) return;
            if (button.Pressed)
            {
                _pressStarted = true;
                _pressed = _hot;
            }
            else
            {
                bool activate = _pressStarted && _pressed == _hot;
                _pressStarted = false;
                _pressed = default;
                if (activate) Activate(_hot);
            }
        }
        if (!_interactive || ev is not InputEventKey { Echo: false, Pressed: true } key) return;
        Target shortcut = key.Keycode switch
        {
            Key.Tab => new(Hit.Rigs),
            Key.Left or Key.Pageup when _viewingRigs => new(Hit.PreviousPage),
            Key.Right or Key.Pagedown when _viewingRigs => new(Hit.NextPage),
            Key.R => new(Hit.Reroll),
            Key.Space => new(Hit.Depart),
            Key.Escape => new(Hit.Cancel),
            >= Key.Key1 and <= Key.Key6 => new(Hit.Buy, (int)(key.Keycode - Key.Key1)),
            _ => default
        };
        if (shortcut == default) return;
        GetViewport().SetInputAsHandled();
        _pressStarted = false;
        _pressed = default;
        if ((_choosingFusion || _viewingRigs) && shortcut.Kind is (Hit.Buy or Hit.Reroll)) return;
        Activate(shortcut);
    }

    private void CancelSelection()
    {
        _lastPlan = null;
        _selected = default;
        _preferredId = -1;
        _choosingFusion = false;
        _viewingRigs = false;
        _errorTime = 0;
    }

    private void Activate(Target target)
    {
        if (target.Kind == Hit.Rigs)
        {
            bool show = !_viewingRigs;
            CancelSelection();
            _viewingRigs = show;
            _rigIndex = 0;
            _hits.Clear();
            return;
        }
        if (_viewingRigs && target.Kind != Hit.Depart)
        {
            switch (target.Kind)
            {
                case Hit.Cancel: CancelSelection(); break;
                case Hit.PreviousPage: TurnRigPage(-1); break;
                case Hit.NextPage: TurnRigPage(1); break;
                case Hit.RigSlot when target.Index < _rigCount: _rigIndex = target.Index; break;
            }
            return;
        }
        if (_choosingFusion && target.Kind is not (Hit.Fuse or Hit.Depart or Hit.Cancel))
        {
            CancelSelection();
            return;
        }
        int i = target.Index;
        var src = _selected;
        _errorTime = 0;
        switch (target.Kind)
        {
            case Hit.Buy:
                if (!_shop.Offers[i].Sold) OnBuyOfferClicked?.Invoke(i, Preferred);
                break;
            case Hit.Browse: break;
            case Hit.Lock: OnToggleLockClicked?.Invoke(i); break;
            case Hit.Reroll: OnRerollClicked?.Invoke(); break;
            case Hit.Depart: OnNextWaveClicked?.Invoke(); break;
            case Hit.Order:
                if (_shop.Order != null) return;
                if (SelectedOrder() is not { } order)
                {
                    ShowError("请先点选主炮、车厢、模块或备件");
                    return;
                }
                OnOrderClicked?.Invoke(order.Kind, order.Id, order.Part.Tier);
                if (_shop.Order != null) _orderFlashUntil = _elapsed + 1.5f;
                break;
            case Hit.Random:
                CancelSelection();
                OnRandomAssembleClicked?.Invoke();
                break;
            case Hit.Fusions:
                CancelSelection();
                _choosingFusion = _fusions.Count > 0;
                break;
            case Hit.Fuse:
                if (!_choosingFusion || i >= _fusions.Count) return;
                var f = _fusions[i];
                OnFuseClicked?.Invoke(f.Kind, f.DefId, f.FromTier);
                break;
            case Hit.Equip:
                if (HoldingGun) OnEquipSpareTractorPartClicked?.Invoke(src.Index);
                break;
            case Hit.Backward:
            case Hit.Forward:
                if (src.Kind == Hit.Vehicle && src.Index > 0)
                    OnMoveCarriageClicked?.Invoke(src.Index, target.Kind == Hit.Forward ? -1 : 1);
                break;
            case Hit.Sell:
                if (src.Kind == Hit.Vehicle && src.Index > 0) OnSellCarriageClicked?.Invoke(src.Index);
                if (src.Kind == Hit.Spare) OnSellSpareItemClicked?.Invoke(src.Index);
                if (src.Kind == Hit.Socket) OnSellMountedModuleClicked?.Invoke(src.Index, src.Socket);
                break;
            case Hit.Unmount:
                if (src.Kind == Hit.Socket) OnUnmountModuleClicked?.Invoke(src.Index, src.Socket);
                break;
            case Hit.Vehicle:
            case Hit.Socket:
            case Hit.Spare:
                SelectOrFit(target);
                break;
            default: CancelSelection(); break;
        }
    }

    private void SelectOrFit(Target target)
    {
        int i = target.Index;
        if (target.Kind == Hit.Spare && i >= _fleet.SpareParts.Count) return;
        if (target.Kind != Hit.Spare && i >= _fleet.Units.Count) return;
        if (HoldingGun && (target == _selected || target == new Target(Hit.Vehicle, 0)))
        {
            OnEquipSpareTractorPartClicked?.Invoke(_selected.Index);
            return;
        }
        if (target == _selected)
        {
            CancelSelection();
            return;
        }
        if (target.Kind == Hit.Socket && HeldModule != null)
        {
            if (_selected.Kind == Hit.Spare)
                OnMountSpareModuleClicked?.Invoke(_selected.Index, i, target.Socket);
            else
                OnMoveOrSwapMountedModuleClicked?.Invoke(_selected.Index, _selected.Socket, i, target.Socket);
            return;
        }
        if (target.Kind != Hit.Spare && (HoldingGun || (HeldModule != null && i == 0)))
        {
            ShowError(HoldingGun ? "主炮只能装在牵引车上" : "模块需要车厢装载位");
            return;
        }
        if (target.Kind == Hit.Socket && _fleet.Units[i].MountedModules[target.Socket] == null)
            target = new(Hit.Vehicle, i);
        _selected = target;
        _preferredId = target.Kind != Hit.Spare && i > 0 ? _fleet.Units[i].Id : -1;
    }
}
