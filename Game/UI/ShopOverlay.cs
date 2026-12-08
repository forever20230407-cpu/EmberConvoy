using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// Wasteland Modularism Convoy Assembly Platform ("车队装配平台"):
/// Replaces the traditional card-shop with a dual-rail industrial assembly rig:
/// 1) Top Master Bus Bar: Wave intel, Scrap & Fleet capacity pods, Reroll (R) & Launch (Space)
/// 2) Central Convoy Assembly Gantry: All 7 physical bays (#1 Tractor + 6 Carriages / Open Sockets)
///    linked by mechanical hitch couplers, live Mint Support aura conduits, overhead Molten Gold
///    3-in-1 Fusion Bus Bar, full Drag-and-Drop reordering + ◀/▶ quick-nudge + dismantle
/// 3) Bottom Dual Zone:
///    - Left: Supply Conveyor Dock (4 mechanical cargo bays, hotkeys 1-4 or drag onto gantry)
///    - Right: Hardware Diagnostics Inspector (full readable BodyFont specs & tactical tips)
/// </summary>
public partial class ShopOverlay : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;

    public event Action<int, int>? OnBuyOfferClicked; // (slotIndex, preferredInsertIndex: -1 = append)
    public event Action<int>? OnSellCarriageClicked;
    public event Action? OnRerollClicked;
    public event Action<int, int>? OnMoveCarriageClicked; // (unitIndex, delta)
    public event Action<int, int>? OnMoveCarriageToClicked; // (fromIndex, toIndex)
    public event Action<CarriageType, int>? OnMergeClicked;
    public event Action? OnNextWaveClicked;

    private UiSystemContext _ui = null!;
    private SpriteAssetLibrary _lib = null!;
    private Control _root = null!;

    // Top Master Bus
    private Label _waveClearTitle = null!;
    private Label _nextWaveIntel = null!;
    private Label _scrapValLabel = null!;
    private HBoxContainer _fleetPipsRow = null!;
    private Label _fleetCountLabel = null!;
    private MechButton _rerollBtn = null!;
    private MechButton _nextWaveBtn = null!;

    // Central Convoy Assembly Gantry
    private GantryOverlayCanvas _gantryCanvas = null!;
    private HBoxContainer _fusionActionRow = null!;
    private HBoxContainer _gantryTrackRow = null!;
    private readonly List<GantryBaySlot> _gantrySlots = new(7);

    // Bottom Left Supply Conveyor
    private HBoxContainer _supplyRow = null!;
    private readonly List<SupplyBayCard> _supplyBays = new(4);

    // Bottom Right Diagnostics Inspector
    private ArmorPanel _inspectorPanel = null!;
    private TextureRect _inspPreview = null!;
    private TextureRect _inspRoleIcon = null!;
    private Label _inspName = null!;
    private Label _inspCode = null!;
    private HBoxContainer _inspPips = null!;
    private Label _inspHpVal = null!;
    private Label _inspShieldVal = null!;
    private Label _inspWeaponVal = null!;
    private Label _inspSpecialVal = null!;
    private Label _inspSummary = null!;
    private Label _inspTip = null!;

    // Bottom System Log
    private TextureRect _logLed = null!;
    private Label _toastLabel = null!;
    private float _toastTimer;

    // State snapshot for hover inspection & fusion VFX source capture
    private readonly Dictionary<string, Texture2D> _iconCache = new();
    private ConvoyController? _lastConvoy;
    private ShopModel? _lastShop;
    private int _inspectedUnitIndex = 0;
    private int _inspectedOfferIndex = -1;

    // =========================================================================
    // CUSTOM DRAG-ENABLED HARDWARE SUB-CONTROLS
    // =========================================================================

    private sealed partial class GantryOverlayCanvas : Control
    {
        public ShopOverlay OwnerShop = null!;
        private float _time;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            _time += Mathf.Min((float)delta, 0.05f);
            QueueRedraw();
        }

        public override void _Draw()
        {
            OwnerShop.DrawGantryConduits(this, _time);
        }
    }

    private sealed partial class GantryBaySlot : PanelContainer
    {
        public ShopOverlay OwnerShop = null!;
        public int SlotIndex;
        public bool IsOccupied;
        public bool IsLockedTractor;
        public bool IsFusionMember;
        public Texture2D? DragIcon;
        public string DragLabel = "";
        public Color RoleColor = WastelandTheme.IonCore;

        private bool _isDropHighlighted;
        private StyleBox _defaultStyle = null!;
        private StyleBox _dropStyle = null!;

        public void ConfigureStyles(StyleBox normalStyle, StyleBox dropStyle)
        {
            _defaultStyle = normalStyle;
            _dropStyle = dropStyle;
            AddThemeStyleboxOverride("panel", _defaultStyle);
        }

        public override Variant _GetDragData(Vector2 atPosition)
        {
            if (!IsOccupied || IsLockedTractor) return default;

            OwnerShop._ui.Fx.EmitSparks(GetGlobalRect().GetCenter(), RoleColor, 6, 120f, 0.20f);
            SetDragPreview(OwnerShop.BuildDragPreview(DragIcon, DragLabel, RoleColor));

            var data = new Godot.Collections.Dictionary
            {
                ["kind"] = "gantry_unit",
                ["unit_index"] = SlotIndex
            };
            return data;
        }

        public override bool _CanDropData(Vector2 atPosition, Variant data)
        {
            if (IsLockedTractor || data.VariantType != Variant.Type.Dictionary) return false;
            var dict = data.AsGodotDictionary();
            if (!dict.ContainsKey("kind")) return false;
            string kind = dict["kind"].AsString();

            bool valid = false;
            if (kind == "gantry_unit" && IsOccupied)
            {
                int fromIdx = dict["unit_index"].AsInt32();
                valid = fromIdx != SlotIndex && fromIdx > 0;
            }
            else if (kind == "supply_offer")
            {
                valid = true; // Drop onto any carriage bay or open socket to buy & dock!
            }

            SetDropHighlight(valid);
            return valid;
        }

        public override void _DropData(Vector2 atPosition, Variant data)
        {
            SetDropHighlight(false);
            if (data.VariantType != Variant.Type.Dictionary) return;
            var dict = data.AsGodotDictionary();
            string kind = dict["kind"].AsString();

            if (kind == "gantry_unit" && IsOccupied)
            {
                int fromIdx = dict["unit_index"].AsInt32();
                OwnerShop.OnMoveCarriageToClicked?.Invoke(fromIdx, SlotIndex);
            }
            else if (kind == "supply_offer")
            {
                int offerSlot = dict["offer_index"].AsInt32();
                int preferredIndex = IsOccupied ? SlotIndex : -1;
                OwnerShop.OnBuyOfferClicked?.Invoke(offerSlot, preferredIndex);
            }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationDragEnd || what == NotificationMouseExit)
            {
                SetDropHighlight(false);
            }
        }

        private void SetDropHighlight(bool active)
        {
            if (_isDropHighlighted == active) return;
            _isDropHighlighted = active;
            AddThemeStyleboxOverride("panel", active ? _dropStyle : _defaultStyle);
        }
    }

    private sealed partial class SupplyBayCard : PanelContainer
    {
        public ShopOverlay OwnerShop = null!;
        public int OfferIndex;
        public bool CanDragBuy;
        public Texture2D? DragIcon;
        public string DragLabel = "";
        public Color RoleColor = WastelandTheme.IonCore;

        public override Variant _GetDragData(Vector2 atPosition)
        {
            if (!CanDragBuy) return default;

            OwnerShop._ui.Fx.EmitSparks(GetGlobalRect().GetCenter(), RoleColor, 6, 130f, 0.20f);
            SetDragPreview(OwnerShop.BuildDragPreview(DragIcon, DragLabel, RoleColor));

            var data = new Godot.Collections.Dictionary
            {
                ["kind"] = "supply_offer",
                ["offer_index"] = OfferIndex
            };
            return data;
        }
    }

    // =========================================================================
    // INITIALIZATION
    // =========================================================================

    public void Initialize(UiSystemContext ui, SpriteAssetLibrary lib)
    {
        _ui = ui;
        _lib = lib;
        Layer = 25;
        ProcessMode = ProcessModeEnum.Always;

        _root = new Control
        {
            Name = "AssemblyRigRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Theme = ui.Theme.BaseTheme,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Visible = false
        };
        AddChild(_root);

        // Dark tactical hangar backdrop with subtle blueprint grid feel
        var backdrop = new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.04f, 0.06f, 0.90f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _root.AddChild(backdrop);

        var outerMargin = new MarginContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        outerMargin.AddThemeConstantOverride("margin_left", 16);
        outerMargin.AddThemeConstantOverride("margin_right", 16);
        outerMargin.AddThemeConstantOverride("margin_top", 12);
        outerMargin.AddThemeConstantOverride("margin_bottom", 10);
        _root.AddChild(outerMargin);

        var mainVBox = new VBoxContainer();
        mainVBox.AddThemeConstantOverride("separation", 8);
        outerMargin.AddChild(mainVBox);

        BuildMasterBusBar(mainVBox);
        BuildConvoyAssemblyGantry(mainVBox);
        BuildBottomDualZone(mainVBox);
        BuildSystemLogStrip(mainVBox);
    }

    private void BuildMasterBusBar(VBoxContainer parent)
    {
        var busPanel = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_main",
            sliceMargin: 28f, padX: 16f, padY: 10f);
        busPanel.CustomMinimumSize = new Vector2(0f, 64f);
        parent.AddChild(busPanel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        busPanel.Body.AddChild(row);

        // Left: Wave Clear Stamp + Next Wave Intel
        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 3);
        row.AddChild(titleCol);

        var titleTop = new HBoxContainer();
        titleTop.AddThemeConstantOverride("separation", 8);
        titleCol.AddChild(titleTop);

        titleTop.AddChild(_ui.Atlas.CreateIcon("icon_convoy", 20f));
        _waveClearTitle = _ui.Theme.CreatePixelLabel("第 1 波完成 · 车队装配平台", 18, WastelandTheme.EmberBright);
        titleTop.AddChild(_waveClearTitle);

        _nextWaveIntel = _ui.Theme.CreateBodyLabel("下一波敌情：第 2 波 · 生成 2.4/秒 · 上限 36 · 持续 32s", 12, WastelandTheme.TextSecondary);
        titleCol.AddChild(_nextWaveIntel);

        // Center: Scrap + Fleet Capacity Hardware Meter Pod
        var meterPod = ArmorPanel.Create(_ui.Atlas, _ui.Theme, "panel_armor_sub", 20f, 12f, 6f);
        meterPod.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(meterPod);

        var meterRow = new HBoxContainer();
        meterRow.AddThemeConstantOverride("separation", 14);
        meterPod.Body.AddChild(meterRow);

        var scrapBox = new HBoxContainer();
        scrapBox.AddThemeConstantOverride("separation", 6);
        meterRow.AddChild(scrapBox);
        scrapBox.AddChild(_ui.Atlas.CreateIcon("icon_scrap", 20f));
        _scrapValLabel = _ui.Theme.CreatePixelLabel("0", 19, WastelandTheme.FusionGold, useNumeric: true);
        scrapBox.AddChild(_scrapValLabel);

        var sep = new ColorRect { Color = WastelandTheme.ArmorTrim, CustomMinimumSize = new Vector2(2f, 24f) };
        meterRow.AddChild(sep);

        var fleetBox = new VBoxContainer();
        fleetBox.AddThemeConstantOverride("separation", 2);
        meterRow.AddChild(fleetBox);

        _fleetCountLabel = _ui.Theme.CreatePixelLabel("编队 0 / 6", 11, WastelandTheme.IonBright);
        fleetBox.AddChild(_fleetCountLabel);

        _fleetPipsRow = new HBoxContainer();
        _fleetPipsRow.AddThemeConstantOverride("separation", 4);
        fleetBox.AddChild(_fleetPipsRow);

        // Right: Reroll & Launch Master Switches
        _rerollBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme,
            "刷新补给 5",
            MechButtonTone.Ion,
            iconKey: "icon_reroll",
            hotkeyTag: "R",
            fontSize: 13, padX: 12f, padY: 8f, showLed: true);
        _rerollBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _rerollBtn.Pressed += () => OnRerollClicked?.Invoke();
        row.AddChild(_rerollBtn);

        _nextWaveBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme,
            "出击第 2 波",
            MechButtonTone.Ember,
            iconKey: "icon_launch",
            hotkeyTag: "SPACE",
            fontSize: 15, padX: 16f, padY: 9f, showLed: true);
        _nextWaveBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _nextWaveBtn.Material = _ui.Atlas.CreateArmorSheenMaterial(new Color(1f, 0.94f, 0.72f, 0.24f), 0.55f, 3.2f);
        _nextWaveBtn.Pressed += () => OnNextWaveClicked?.Invoke();
        row.AddChild(_nextWaveBtn);
    }

    private void BuildConvoyAssemblyGantry(VBoxContainer parent)
    {
        var gantryFrame = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_main",
            sliceMargin: 28f, padX: 14f, padY: 10f);
        gantryFrame.CustomMinimumSize = new Vector2(0f, 298f);
        parent.AddChild(gantryFrame);

        var overlayHost = new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        gantryFrame.Body.AddChild(overlayHost);

        // Background + animated conduits canvas (draws gantry steel rails, fusion bus bar, mint aura arcs!)
        _gantryCanvas = new GantryOverlayCanvas
        {
            OwnerShop = this,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        overlayHost.AddChild(_gantryCanvas);

        var innerV = new VBoxContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        innerV.AddThemeConstantOverride("separation", 8);
        overlayHost.AddChild(innerV);

        // Gantry Header Row: Label + 3-in-1 Fusion Press Dock
        var hdrRow = new HBoxContainer();
        hdrRow.AddThemeConstantOverride("separation", 10);
        hdrRow.CustomMinimumSize = new Vector2(0f, 36f);
        innerV.AddChild(hdrRow);

        var led = new TextureRect
        {
            Texture = _ui.Atlas.GetLed(LedState.Ember),
            CustomMinimumSize = new Vector2(12f, 12f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        hdrRow.AddChild(led);

        var gantryTitle = _ui.Theme.CreatePixelLabel("车队装配龙门轨 · CONVOY GANTRY", 14, WastelandTheme.TextPrimary);
        gantryTitle.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        hdrRow.AddChild(gantryTitle);

        var gantryHint = _ui.Theme.CreateBodyLabel("拖拽车厢换序或拖入下方补给 · 辅助厢点亮前后邻位光缆", 12, WastelandTheme.TextSecondary);
        gantryHint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        gantryHint.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        hdrRow.AddChild(gantryHint);

        _fusionActionRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _fusionActionRow.AddThemeConstantOverride("separation", 8);
        hdrRow.AddChild(_fusionActionRow);

        // Main Horizontal 7-Bay Chain Track (padded top/bottom so overhead fusion bus & bottom aura cables breathe!)
        var trackMargin = new MarginContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        trackMargin.AddThemeConstantOverride("margin_top", 10);
        trackMargin.AddThemeConstantOverride("margin_bottom", 12);
        innerV.AddChild(trackMargin);

        var trackCenter = new CenterContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        trackMargin.AddChild(trackCenter);

        _gantryTrackRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _gantryTrackRow.AddThemeConstantOverride("separation", 0);
        trackCenter.AddChild(_gantryTrackRow);
    }

    private void BuildBottomDualZone(VBoxContainer parent)
    {
        var split = new HBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 290f)
        };
        split.AddThemeConstantOverride("separation", 10);
        parent.AddChild(split);

        // LEFT: Supply Conveyor Dock (4 Cargo Bays)
        var supplyPanel = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_main",
            sliceMargin: 28f, padX: 14f, padY: 10f,
            headerTag: "补给传送坞 // SUPPLY CONVEYOR  ·  点击接入 / 拖拽上轨 / 快捷键 [1]-[4]",
            led: LedState.Ion,
            accentColor: WastelandTheme.IonCore);
        supplyPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        supplyPanel.SizeFlagsStretchRatio = 2.25f;
        split.AddChild(supplyPanel);

        _supplyRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _supplyRow.AddThemeConstantOverride("separation", 10);
        supplyPanel.Body.AddChild(_supplyRow);

        // RIGHT: Hardware Diagnostics Inspector
        _inspectorPanel = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_inspector",
            sliceMargin: 24f, padX: 14f, padY: 10f,
            headerTag: "硬件诊断仪 // DIAGNOSTICS",
            led: LedState.Ion,
            accentColor: WastelandTheme.IonCore);
        _inspectorPanel.CustomMinimumSize = new Vector2(360f, 0f);
        _inspectorPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _inspectorPanel.SizeFlagsStretchRatio = 1.0f;
        split.AddChild(_inspectorPanel);

        var ib = _inspectorPanel.Body;
        ib.AddThemeConstantOverride("separation", 8);

        var topInfo = new HBoxContainer();
        topInfo.AddThemeConstantOverride("separation", 10);
        ib.AddChild(topInfo);

        var previewFrame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(76f, 76f)
        };
        previewFrame.AddThemeStyleboxOverride("panel", _ui.Atlas.MakeNineSlice("panel_armor_sub", 20f, 4f, 4f, 4f, 4f));
        topInfo.AddChild(previewFrame);

        _inspPreview = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        previewFrame.AddChild(_inspPreview);

        var nameCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nameCol.AddThemeConstantOverride("separation", 4);
        topInfo.AddChild(nameCol);

        var codeRow = new HBoxContainer();
        codeRow.AddThemeConstantOverride("separation", 6);
        nameCol.AddChild(codeRow);
        _inspRoleIcon = _ui.Atlas.CreateIcon("icon_convoy", 16f);
        codeRow.AddChild(_inspRoleIcon);
        _inspCode = _ui.Theme.CreatePixelLabel("CMD-01", 11, WastelandTheme.EmberBright, useNumeric: true);
        codeRow.AddChild(_inspCode);

        _inspName = _ui.Theme.CreatePixelLabel("破城战犀·主车头", 15, WastelandTheme.TextPrimary);
        nameCol.AddChild(_inspName);

        _inspPips = new HBoxContainer();
        _inspPips.AddThemeConstantOverride("separation", 4);
        nameCol.AddChild(_inspPips);

        // 2x2 Compact Stat Grid
        var statGrid = new GridContainer { Columns = 2 };
        statGrid.AddThemeConstantOverride("h_separation", 8);
        statGrid.AddThemeConstantOverride("v_separation", 6);
        ib.AddChild(statGrid);

        _inspHpVal = AddInspectorMetric(statGrid, "装甲耐久", "320");
        _inspShieldVal = AddInspectorMetric(statGrid, "离子护盾", "90");
        _inspWeaponVal = AddInspectorMetric(statGrid, "搭载武器", "破城双管霰弹");
        _inspSpecialVal = AddInspectorMetric(statGrid, "定位特性", "主车头");

        ib.AddChild(UiFactory.CreatePixelDivider(WastelandTheme.IonDim));

        _inspSummary = _ui.Theme.CreateBodyLabel("", 12, WastelandTheme.TextPrimary, wrap: true);
        _inspSummary.AddThemeConstantOverride("line_spacing", 3);
        _inspSummary.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        ib.AddChild(_inspSummary);

        _inspTip = _ui.Theme.CreateBodyLabel("", 11, WastelandTheme.AuraMint, wrap: true);
        _inspTip.AddThemeConstantOverride("line_spacing", 3);
        ib.AddChild(_inspTip);
    }

    private Label AddInspectorMetric(GridContainer grid, string caption, string val)
    {
        var box = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.11f, 0.90f),
            BorderColor = WastelandTheme.ArmorTrim,
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4
        });
        grid.AddChild(box);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 1);
        box.AddChild(col);

        col.AddChild(_ui.Theme.CreateBodyLabel(caption, 10, WastelandTheme.TextMuted));
        var v = _ui.Theme.CreatePixelLabel(val, 12, WastelandTheme.TextPrimary);
        v.ClipText = true;
        col.AddChild(v);
        return v;
    }

    private void BuildSystemLogStrip(VBoxContainer parent)
    {
        var strip = new PanelContainer { CustomMinimumSize = new Vector2(0f, 26f) };
        strip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.11f, 0.92f),
            BorderColor = WastelandTheme.ArmorTrim,
            BorderWidthTop = 2,
            ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 3, ContentMarginBottom = 3
        });
        parent.AddChild(strip);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        strip.AddChild(row);

        _logLed = new TextureRect
        {
            Texture = _ui.Atlas.GetLed(LedState.Ion),
            CustomMinimumSize = new Vector2(10f, 10f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        row.AddChild(_logLed);

        row.AddChild(_ui.Theme.CreatePixelLabel("SYS.LOG >>", 11, WastelandTheme.TextMuted, useNumeric: true));

        _toastLabel = _ui.Theme.CreateBodyLabel("车队装配系统就绪。拖拽车厢可自由调序，按 R 刷新补给，Space 启动下一波。", 12, WastelandTheme.TextSecondary);
        _toastLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(_toastLabel);
    }

    // =========================================================================
    // HOTKEYS & LIFECYCLE
    // =========================================================================

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsOpen) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.R:
                    OnRerollClicked?.Invoke();
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.Space:
                    OnNextWaveClicked?.Invoke();
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.Key1:
                    OnBuyOfferClicked?.Invoke(0, -1);
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.Key2:
                    OnBuyOfferClicked?.Invoke(1, -1);
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.Key3:
                    OnBuyOfferClicked?.Invoke(2, -1);
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.Key4:
                    OnBuyOfferClicked?.Invoke(3, -1);
                    GetViewport().SetInputAsHandled();
                    break;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_toastTimer > 0f)
        {
            _toastTimer -= (float)delta;
            if (_toastTimer <= 0f && _toastLabel != null)
            {
                _toastLabel.Text = "装配系统在线 · 快捷键 [1-4] 购买 · [R] 刷新 · [SPACE] 出击";
                _toastLabel.AddThemeColorOverride("font_color", WastelandTheme.TextMuted);
                _logLed.Texture = _ui.Atlas.GetLed(LedState.Off);
            }
        }
    }

    public void Open(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        _inspectedUnitIndex = 0;
        _inspectedOfferIndex = -1;
        _root.Visible = true;
        Refresh(clearedWave, shop, convoy);
        UiAnim.PlayPanelReveal(_root, 0.18f);
    }

    public void Close()
    {
        _root.Visible = false;
    }

    public void ShowToast(string msg, Color color, LedState led = LedState.Ion)
    {
        _toastLabel.Text = msg;
        _toastLabel.AddThemeColorOverride("font_color", color);
        _logLed.Texture = _ui.Atlas.GetLed(led);
        _toastTimer = 2.8f;
    }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        _lastConvoy = convoy;
        _lastShop = shop;

        int nextWaveNum = clearedWave + 1;
        var nextWave = WaveConfig.GetWave(nextWaveNum);

        _waveClearTitle.Text = $"第 {clearedWave} 波完成 · 车队装配平台";
        _nextWaveIntel.Text = $"下波威胁：第 {nextWave.WaveNumber} 波  |  生成速率 {nextWave.SpawnRate:0.0}/秒  ·  上限 {nextWave.MaxPopulation}  ·  时长 {nextWave.WaveDuration:0}s";
        _scrapValLabel.Text = convoy.Scrap.ToString();
        _fleetCountLabel.Text = $"编队槽位 {convoy.CarriageCount}/{GameConfig.MaxCarriages}";

        RebuildFleetPips(convoy.CarriageCount);

        int rerollCost = shop.CurrentRerollCost;
        _rerollBtn.SetCaption($"刷新补给 {rerollCost}");
        _rerollBtn.SetDisabledState(convoy.Scrap < rerollCost);

        _nextWaveBtn.SetCaption($"出击第 {nextWaveNum} 波");

        var merges = convoy.GetAvailableMerges();
        RebuildFusionBar(merges);
        RebuildGantryTrack(convoy, merges);
        RebuildSupplyConveyor(shop, convoy);
        RefreshInspector();
    }

    // =========================================================================
    // NON-BLOCKING ANIMATION & PIXEL SPARK FX HOOKS
    // =========================================================================

    public List<Vector2> CaptureUnitCenters(CarriageType type, int tier)
    {
        var pts = new List<Vector2>(3);
        if (_lastConvoy == null) return pts;
        for (int i = 1; i < _lastConvoy.Units.Count && i < _gantrySlots.Count; i++)
        {
            if (_lastConvoy.Units[i].CarriageType == type && _lastConvoy.Units[i].Tier == tier)
            {
                pts.Add(_gantrySlots[i].GetGlobalRect().GetCenter());
            }
        }
        return pts;
    }

    public Vector2 GetGantrySlotCenter(int unitIndex)
    {
        if (unitIndex >= 0 && unitIndex < _gantrySlots.Count)
        {
            return _gantrySlots[unitIndex].GetGlobalRect().GetCenter();
        }
        return new Vector2(640f, 260f);
    }

    public void PlayBuyDockFx(int targetUnitIndex, bool autoMerged, List<Vector2>? preMergeSources = null)
    {
        if (targetUnitIndex < 0 || targetUnitIndex >= _gantrySlots.Count) return;
        var slot = _gantrySlots[targetUnitIndex];
        UiAnim.PlayHydraulicPunch(slot, 4f, UiAnim.LatchDuration);
        UiAnim.PlayCounterPop(_scrapValLabel, WastelandTheme.EmberBright, 0.20f);

        if (autoMerged)
        {
            var srcs = (preMergeSources != null && preMergeSources.Count > 0)
                ? preMergeSources
                : new List<Vector2> { slot.GetGlobalRect().GetCenter() };
            _ui.Fx.EmitFusionWeld(srcs, slot.GetGlobalRect());
        }
        else
        {
            _ui.Fx.EmitDockLatch(slot.GetGlobalRect(), slot.RoleColor);
        }
    }

    public void PlayReorderFx(int targetUnitIndex)
    {
        if (targetUnitIndex < 0 || targetUnitIndex >= _gantrySlots.Count) return;
        var slot = _gantrySlots[targetUnitIndex];
        UiAnim.PlayHydraulicPunch(slot, 3f, UiAnim.SlideDuration);
        _ui.Fx.EmitDockLatch(slot.GetGlobalRect(), WastelandTheme.IonCore);
    }

    public void PlayRerollFx()
    {
        for (int i = 0; i < _supplyBays.Count; i++)
        {
            UiAnim.PlayBayDropIn(_supplyBays[i], i * UiAnim.RerollStagger, UiAnim.RerollDuration);
        }
        UiAnim.PlayCounterPop(_scrapValLabel, WastelandTheme.IonBright, 0.18f);
    }

    public void PlayDismantleFx(Vector2 burstPos)
    {
        _ui.Fx.EmitDismantleBurst(burstPos);
        UiAnim.PlayCounterPop(_scrapValLabel, WastelandTheme.FusionBright, 0.20f);
    }

    public void PlayFusionFx(List<Vector2> sourceCenters, int targetUnitIndex)
    {
        if (targetUnitIndex < 0 || targetUnitIndex >= _gantrySlots.Count) return;
        var slot = _gantrySlots[targetUnitIndex];
        UiAnim.PlayHydraulicPunch(slot, 6f, 0.28f);
        _ui.Fx.EmitFusionWeld(sourceCenters, slot.GetGlobalRect());
    }

    // =========================================================================
    // REBUILD SECTIONS
    // =========================================================================

    private void RebuildFleetPips(int count)
    {
        ClearChildren(_fleetPipsRow);
        for (int i = 0; i < GameConfig.MaxCarriages; i++)
        {
            bool filled = i < count;
            var pip = new ColorRect
            {
                CustomMinimumSize = new Vector2(12f, 6f),
                Color = filled ? WastelandTheme.IonCore : WastelandTheme.ArmorTrim
            };
            _fleetPipsRow.AddChild(pip);
        }
    }

    private void RebuildFusionBar(List<MergeCandidate> merges)
    {
        ClearChildren(_fusionActionRow);

        if (merges.Count == 0)
        {
            var idlePod = new PanelContainer();
            idlePod.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.07f, 0.09f, 0.12f, 0.88f),
                BorderColor = WastelandTheme.ArmorTrim,
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4
            });
            _fusionActionRow.AddChild(idlePod);

            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 6);
            idlePod.AddChild(r);
            r.AddChild(_ui.Atlas.CreateIcon("icon_fusion", 14f, new Color(0.55f, 0.58f, 0.64f, 0.7f)));
            r.AddChild(_ui.Theme.CreateBodyLabel("三合一聚变待机（集齐 3 节同型同星自动点亮汇流排）", 11, WastelandTheme.TextMuted));
            return;
        }

        for (int i = 0; i < merges.Count; i++)
        {
            var m = merges[i];
            var fromSpec = CarriageCatalog.GetCarriage(m.Type, m.FromTier);
            var toSpec = CarriageCatalog.GetCarriage(m.Type, m.ToTier);
            var btn = MechButton.Create(
                _ui.Atlas, _ui.Theme,
                $"执行聚变 · {toSpec.DisplayName} T{m.ToTier}",
                MechButtonTone.Fusion,
                iconKey: "icon_fusion",
                fontSize: 12, padX: 12f, padY: 5f, showLed: true);
            btn.Material = _ui.Atlas.CreateArmorSheenMaterial(new Color(1f, 0.98f, 0.78f, 0.30f), 0.75f, 2.2f);
            btn.Pressed += () => OnMergeClicked?.Invoke(m.Type, m.FromTier);
            _fusionActionRow.AddChild(btn);
        }
    }

    private void RebuildGantryTrack(ConvoyController convoy, List<MergeCandidate> merges)
    {
        ClearChildren(_gantryTrackRow);
        _gantrySlots.Clear();

        var mergeSet = new HashSet<(CarriageType, int)>();
        for (int i = 0; i < merges.Count; i++)
        {
            mergeSet.Add((merges[i].Type, merges[i].FromTier));
        }

        int totalSlots = 1 + GameConfig.MaxCarriages; // 7 physical bays
        StyleBox dropStyle = _ui.Atlas.MakeNineSlice("panel_slot_drop_target", 24f, 8f, 7f, 8f, 7f);

        for (int i = 0; i < totalSlots; i++)
        {
            if (i > 0)
            {
                // Mechanical Hitch Coupler between bay (i-1) and bay i
                bool bothPresent = i < convoy.Units.Count;
                bool auraActive = false;
                if (bothPresent)
                {
                    var leftU = convoy.Units[i - 1];
                    var rightU = convoy.Units[i];
                    auraActive = leftU.Spec.AuraFireRateBonus > 0f || rightU.Spec.AuraFireRateBonus > 0f;
                }

                string couplerKey = !bothPresent
                    ? "coupler_hitch_empty"
                    : auraActive ? "coupler_hitch_aura" : "coupler_hitch_active";

                var cpl = new TextureRect
                {
                    Texture = _ui.Atlas.Get(couplerKey),
                    CustomMinimumSize = new Vector2(20f, 22f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                _gantryTrackRow.AddChild(cpl);
            }

            int bayIndex = i;
            bool occupied = i < convoy.Units.Count;

            var slot = new GantryBaySlot
            {
                OwnerShop = this,
                SlotIndex = bayIndex,
                IsOccupied = occupied,
                IsLockedTractor = bayIndex == 0,
                CustomMinimumSize = new Vector2(154f, 208f),
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest
            };

            if (!occupied)
            {
                slot.ConfigureStyles(
                    _ui.Atlas.MakeNineSlice("panel_slot_empty", 24f, 8f, 8f, 8f, 8f),
                    dropStyle);
                _gantryTrackRow.AddChild(slot);
                _gantrySlots.Add(slot);

                var ev = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                ev.AddThemeConstantOverride("separation", 8);
                slot.AddChild(ev);

                ev.AddChild(_ui.Theme.CreatePixelLabel($"BAY-0{bayIndex + 1}", 12, WastelandTheme.TextMuted, HorizontalAlignment.Center, useNumeric: true));
                var dockBox = new ColorRect
                {
                    Color = new Color(0.08f, 0.11f, 0.15f, 0.75f),
                    CustomMinimumSize = new Vector2(54f, 54f),
                    SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
                };
                ev.AddChild(dockBox);
                ev.AddChild(_ui.Theme.CreateBodyLabel("待对接空轨", 11, WastelandTheme.TextMuted, HorizontalAlignment.Center));
                continue;
            }

            var u = convoy.Units[i];
            var spec = u.Spec;
            bool highlightMerge = !u.IsMainTractor && mergeSet.Contains((u.CarriageType, u.Tier));
            Color roleCol = WastelandTheme.GetRoleColor(u.CarriageType, u.IsMainTractor);

            slot.IsFusionMember = highlightMerge;
            slot.RoleColor = roleCol;
            slot.DragLabel = spec.DisplayName;
            slot.MouseDefaultCursorShape = u.IsMainTractor ? Control.CursorShape.Arrow : Control.CursorShape.Drag;

            string panelKey = u.IsMainTractor
                ? "panel_slot_tractor"
                : highlightMerge ? "panel_slot_fusion" : "panel_slot_active";

            slot.ConfigureStyles(
                _ui.Atlas.MakeNineSlice(panelKey, 24f, 8f, 7f, 8f, 7f),
                dropStyle);
            slot.MouseEntered += () => SelectInspectUnit(bayIndex);
            slot.GuiInput += (ev) =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                {
                    SelectInspectUnit(bayIndex);
                }
            };

            _gantryTrackRow.AddChild(slot);
            _gantrySlots.Add(slot);

            var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            vb.AddThemeConstantOverride("separation", 4);
            slot.AddChild(vb);

            // Top nameplate row: Slot # + Role Icon + Tier Pips/Lock
            var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topRow.AddThemeConstantOverride("separation", 4);
            vb.AddChild(topRow);

            topRow.AddChild(_ui.Theme.CreatePixelLabel(
                u.IsMainTractor ? "#1" : $"#{i + 1}",
                11,
                u.IsMainTractor ? WastelandTheme.EmberBright : WastelandTheme.TextSecondary,
                useNumeric: true));

            var roleIc = _ui.Atlas.CreateIcon(GetRoleIconKey(u.CarriageType, u.IsMainTractor), 14f);
            roleIc.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            topRow.AddChild(roleIc);

            var topSpacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            topRow.AddChild(topSpacer);

            if (u.IsMainTractor)
            {
                topRow.AddChild(_ui.Atlas.CreateIcon("icon_lock", 14f));
            }
            else
            {
                AddTierPips(topRow, u.Tier, 12f);
            }

            // Center vehicle sprite pedestal
            var pedestal = new PanelContainer
            {
                CustomMinimumSize = new Vector2(0f, 72f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            pedestal.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.10f, 0.85f),
                BorderColor = new Color(roleCol.R, roleCol.G, roleCol.B, highlightMerge ? 0.85f : 0.40f),
                BorderWidthBottom = 2,
                ContentMarginTop = 2, ContentMarginBottom = 2
            });
            vb.AddChild(pedestal);

            var iconTex = GetOrBuildIcon(spec.AssetKey);
            slot.DragIcon = iconTex;
            if (iconTex != null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    CustomMinimumSize = new Vector2(66f, 66f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                var cc = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                cc.AddChild(tr);
                pedestal.AddChild(cc);
            }

            // Vehicle Display Name
            var nameLbl = _ui.Theme.CreatePixelLabel(spec.DisplayName, 12, WastelandTheme.TextPrimary, HorizontalAlignment.Center);
            nameLbl.ClipText = true;
            vb.AddChild(nameLbl);

            // Positional Tactical Status Pill (Aura / Tail Whip / Core / Fusion Ready)
            var (statusText, statusCol) = BuildPositionalStatus(u, i, convoy.Units.Count, highlightMerge);
            var statusLbl = _ui.Theme.CreateBodyLabel(statusText, 11, statusCol, HorizontalAlignment.Center);
            statusLbl.ClipText = true;
            statusLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            vb.AddChild(statusLbl);

            // Bottom Hardware Controls
            if (u.IsMainTractor)
            {
                var lockBar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                lockBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.16f, 0.11f, 0.08f, 0.88f),
                    BorderColor = WastelandTheme.EmberDim,
                    BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
                    ContentMarginTop = 5, ContentMarginBottom = 5
                });
                lockBar.AddChild(_ui.Theme.CreatePixelLabel("牵引主核 · 锁定", 11, WastelandTheme.EmberBright, HorizontalAlignment.Center));
                vb.AddChild(lockBar);
            }
            else
            {
                var ctrlRow = new HBoxContainer();
                ctrlRow.AddThemeConstantOverride("separation", 4);
                vb.AddChild(ctrlRow);

                var leftBtn = MechButton.Create(
                    _ui.Atlas, _ui.Theme, "", MechButtonTone.Neutral,
                    iconKey: "icon_arrow_l", fontSize: 11, padX: 4f, padY: 3f);
                leftBtn.CustomMinimumSize = new Vector2(30f, 26f);
                leftBtn.SetDisabledState(bayIndex <= 1);
                leftBtn.Pressed += () => OnMoveCarriageClicked?.Invoke(bayIndex, -1);
                ctrlRow.AddChild(leftBtn);

                var rightBtn = MechButton.Create(
                    _ui.Atlas, _ui.Theme, "", MechButtonTone.Neutral,
                    iconKey: "icon_arrow_r", fontSize: 11, padX: 4f, padY: 3f);
                rightBtn.CustomMinimumSize = new Vector2(30f, 26f);
                rightBtn.SetDisabledState(bayIndex >= convoy.Units.Count - 1);
                rightBtn.Pressed += () => OnMoveCarriageClicked?.Invoke(bayIndex, +1);
                ctrlRow.AddChild(rightBtn);

                var sellBtn = MechButton.Create(
                    _ui.Atlas, _ui.Theme, $"+{spec.SellPrice}", MechButtonTone.Danger,
                    iconKey: "icon_dismantle", fontSize: 11, padX: 5f, padY: 3f);
                sellBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                sellBtn.CustomMinimumSize = new Vector2(0f, 26f);
                sellBtn.Pressed += () => OnSellCarriageClicked?.Invoke(bayIndex);
                ctrlRow.AddChild(sellBtn);
            }
        }
    }

    private void RebuildSupplyConveyor(ShopModel shop, ConvoyController convoy)
    {
        ClearChildren(_supplyRow);
        _supplyBays.Clear();

        for (int i = 0; i < shop.Offers.Length; i++)
        {
            int offerIndex = i;
            var offer = shop.Offers[i];
            var spec = offer.Spec;
            int ownedT1 = convoy.CountCarriages(offer.Type, 1);
            bool readyToTriple = !offer.Sold && ownedT1 == 2;
            bool fullMerge = false;
            bool canBuy = !offer.Sold && convoy.CanBuyCarriage(offer.Type, offer.Price, out fullMerge);
            Color roleCol = WastelandTheme.GetRoleColor(offer.Type);

            var bay = new SupplyBayCard
            {
                OwnerShop = this,
                OfferIndex = offerIndex,
                CanDragBuy = canBuy,
                DragLabel = spec.DisplayName,
                RoleColor = roleCol,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                MouseDefaultCursorShape = canBuy ? Control.CursorShape.Drag : Control.CursorShape.Arrow
            };

            string bayPanelKey = offer.Sold
                ? "panel_slot_empty"
                : readyToTriple ? "panel_slot_fusion" : "panel_supply_bay";
            bay.AddThemeStyleboxOverride("panel", _ui.Atlas.MakeNineSlice(bayPanelKey, 24f, 10f, 8f, 10f, 8f));
            bay.MouseEntered += () => SelectInspectOffer(offerIndex);
            bay.GuiInput += (ev) =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                {
                    SelectInspectOffer(offerIndex);
                }
            };

            _supplyRow.AddChild(bay);
            _supplyBays.Add(bay);

            var vb = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            vb.AddThemeConstantOverride("separation", 5);
            bay.AddChild(vb);

            // Top bay header: BAY-0X + Role icon + Owned count / 2/3 fusion alert
            var hdr = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            hdr.AddThemeConstantOverride("separation", 5);
            vb.AddChild(hdr);

            hdr.AddChild(_ui.Theme.CreatePixelLabel($"BAY-0{i + 1}", 11, WastelandTheme.TextMuted, useNumeric: true));
            hdr.AddChild(_ui.Atlas.CreateIcon(GetRoleIconKey(offer.Type, false), 14f));

            var sp = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            hdr.AddChild(sp);

            string ownedStr = offer.Sold ? "EMPTY" : (readyToTriple ? "2/3 聚变!" : $"已有 {ownedT1}");
            Color ownedCol = offer.Sold
                ? WastelandTheme.TextMuted
                : readyToTriple ? WastelandTheme.FusionGold : WastelandTheme.TextSecondary;
            hdr.AddChild(_ui.Theme.CreatePixelLabel(ownedStr, 11, ownedCol));

            // Center Cargo Turntable Preview
            var cargoBed = new PanelContainer
            {
                CustomMinimumSize = new Vector2(0f, 76f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            cargoBed.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.10f, 0.85f),
                BorderColor = offer.Sold ? WastelandTheme.ArmorTrim : new Color(roleCol.R, roleCol.G, roleCol.B, 0.65f),
                BorderWidthBottom = 2
            });
            vb.AddChild(cargoBed);

            var iconTex = GetOrBuildIcon(spec.AssetKey);
            bay.DragIcon = iconTex;
            if (iconTex != null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    CustomMinimumSize = new Vector2(68f, 68f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    Modulate = offer.Sold ? new Color(0.38f, 0.40f, 0.44f, 0.35f) : Colors.White,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                var cc = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                cc.AddChild(tr);
                cargoBed.AddChild(cc);
            }

            // Title & Clean 1-line Spec Tag (No clutter — full prose lives in Diagnostics Inspector!)
            var titleLbl = _ui.Theme.CreatePixelLabel(
                spec.DisplayName, 13,
                offer.Sold ? WastelandTheme.TextMuted : WastelandTheme.TextPrimary,
                HorizontalAlignment.Center);
            titleLbl.ClipText = true;
            vb.AddChild(titleLbl);

            var tagLbl = _ui.Theme.CreateBodyLabel(
                $"[{spec.RoleTag}]  装甲 {spec.MaxHp:0} · {spec.WeaponName}",
                11,
                offer.Sold ? WastelandTheme.TextMuted : WastelandTheme.TextSecondary,
                HorizontalAlignment.Center);
            tagLbl.ClipText = true;
            tagLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            vb.AddChild(tagLbl);

            // Install Hardware Switch
            string btnCaption;
            MechButtonTone tone;
            string? btnIcon;
            if (offer.Sold)
            {
                btnCaption = "已装入车队";
                tone = MechButtonTone.Neutral;
                btnIcon = null;
            }
            else if (fullMerge)
            {
                btnCaption = $"直合 {offer.Price}";
                tone = MechButtonTone.Fusion;
                btnIcon = "icon_fusion";
            }
            else if (convoy.CarriageCount >= GameConfig.MaxCarriages)
            {
                btnCaption = $"轨满 {offer.Price}";
                tone = MechButtonTone.Neutral;
                btnIcon = "icon_scrap";
            }
            else
            {
                btnCaption = $"接入 {offer.Price}";
                tone = readyToTriple ? MechButtonTone.Fusion : MechButtonTone.Ion;
                btnIcon = "icon_scrap";
            }

            var buyBtn = MechButton.Create(
                _ui.Atlas, _ui.Theme,
                btnCaption, tone,
                iconKey: btnIcon,
                hotkeyTag: offer.Sold ? null : (i + 1).ToString(),
                fontSize: 12, padX: 8f, padY: 6f, showLed: !offer.Sold);
            buyBtn.SetDisabledState(!canBuy);
            buyBtn.Pressed += () => OnBuyOfferClicked?.Invoke(offerIndex, -1);
            vb.AddChild(buyBtn);
        }
    }

    // =========================================================================
    // DIAGNOSTICS INSPECTOR & GANTRY LIVE CONDUIT DRAWING
    // =========================================================================

    private void SelectInspectUnit(int unitIndex)
    {
        _inspectedUnitIndex = unitIndex;
        _inspectedOfferIndex = -1;
        RefreshInspector();
    }

    private void SelectInspectOffer(int offerIndex)
    {
        _inspectedOfferIndex = offerIndex;
        RefreshInspector();
    }

    private void RefreshInspector()
    {
        UnitSpec? spec = null;
        ConvoyUnit? liveUnit = null;
        string headerBadge = "DIAGNOSTICS";

        if (_inspectedOfferIndex >= 0 && _lastShop != null && _inspectedOfferIndex < _lastShop.Offers.Length)
        {
            var offer = _lastShop.Offers[_inspectedOfferIndex];
            spec = offer.Spec;
            headerBadge = $"SUPPLY BAY-0{_inspectedOfferIndex + 1} // 补给诊断";
        }
        else if (_lastConvoy != null && _lastConvoy.Units.Count > 0)
        {
            int idx = Mathf.Clamp(_inspectedUnitIndex, 0, _lastConvoy.Units.Count - 1);
            liveUnit = _lastConvoy.Units[idx];
            spec = liveUnit.Spec;
            headerBadge = liveUnit.IsMainTractor ? "UNIT #01 // 主车头诊断" : $"BAY-0{idx + 1} // 实装模块诊断";
        }

        if (spec == null) return;

        Color roleCol = WastelandTheme.GetRoleColor(spec.CarriageType, spec.IsMainTractor);
        _inspectorPanel.SetHeaderTag(headerBadge, roleCol);
        _inspectorPanel.SetLed(spec.IsMainTractor ? LedState.Ember : LedState.Ion);

        _inspPreview.Texture = GetOrBuildIcon(spec.AssetKey);
        _inspRoleIcon.Texture = _ui.Atlas.GetRoleIcon(spec.CarriageType, spec.IsMainTractor);
        _inspCode.Text = $"{WastelandTheme.GetRoleCode(spec.CarriageType, spec.IsMainTractor)} · T{spec.Tier}";
        _inspCode.AddThemeColorOverride("font_color", roleCol);
        _inspName.Text = spec.DisplayName;

        ClearChildren(_inspPips);
        if (spec.IsMainTractor)
        {
            _inspPips.AddChild(_ui.Theme.CreatePixelLabel("CORE TRACTOR", 10, WastelandTheme.EmberBright, useNumeric: true));
        }
        else
        {
            AddTierPips(_inspPips, spec.Tier, 14f);
        }

        _inspHpVal.Text = $"{spec.MaxHp:0}";
        _inspShieldVal.Text = $"{spec.MaxShield:0} (+{spec.ShieldRegenPerSec:0}/s)";
        _inspWeaponVal.Text = spec.WeaponName;

        if (liveUnit != null && liveUnit.BuffFireRateMul > 1.01f)
        {
            int pct = Mathf.RoundToInt((liveUnit.BuffFireRateMul - 1f) * 100f);
            string elem = liveUnit.BuffElementLevel >= 2 ? "+雷电" : (liveUnit.BuffElementLevel == 1 ? "+灼烧" : "");
            _inspSpecialVal.Text = $"光环射速+{pct}%{elem}";
            _inspSpecialVal.AddThemeColorOverride("font_color", WastelandTheme.AuraMint);
        }
        else if (spec.ScrapGenAmount > 0)
        {
            _inspSpecialVal.Text = $"+{spec.ScrapGenAmount}废铁/{spec.ScrapGenInterval:0.0}s";
            _inspSpecialVal.AddThemeColorOverride("font_color", WastelandTheme.FusionGold);
        }
        else if (spec.AuraFireRateBonus > 0f)
        {
            _inspSpecialVal.Text = $"邻位射速+{Mathf.RoundToInt(spec.AuraFireRateBonus * 100f)}%";
            _inspSpecialVal.AddThemeColorOverride("font_color", WastelandTheme.AuraMint);
        }
        else
        {
            _inspSpecialVal.Text = $"射程 {spec.WeaponRange:0} · 撞击 {spec.RamDamage:0}";
            _inspSpecialVal.AddThemeColorOverride("font_color", WastelandTheme.TextPrimary);
        }

        _inspSummary.Text = spec.Summary;
        _inspTip.Text = BuildTacticalTip(spec);
    }

    private void DrawGantryConduits(CanvasItem canvas, float time)
    {
        Vector2 sz = _gantryCanvas.Size;
        if (sz.X < 40f || sz.Y < 40f) return;

        // 1. Industrial Steel Gantry Track Back-Rail behind the 7 bays
        float railY = Mathf.Round(sz.Y * 0.57f * 0.5f) * 2f;
        canvas.DrawRect(new Rect2(8f, railY - 12f, sz.X - 16f, 24f), new Color(0.05f, 0.07f, 0.10f, 0.78f));
        canvas.DrawRect(new Rect2(8f, railY - 12f, sz.X - 16f, 2f), WastelandTheme.ArmorTrim);
        canvas.DrawRect(new Rect2(8f, railY + 10f, sz.X - 16f, 2f), WastelandTheme.ArmorTrim);
        // Subtle machined rail tie ticks
        for (float x = 24f; x < sz.X - 24f; x += 28f)
        {
            canvas.DrawRect(new Rect2(x, railY - 8f, 4f, 16f), new Color(0.14f, 0.18f, 0.24f, 0.55f));
        }

        if (_lastConvoy == null || _gantrySlots.Count == 0) return;

        Transform2D invCanvas = _gantryCanvas.GetGlobalTransformWithCanvas().AffineInverse();

        // 2. Overhead Molten Gold Fusion Conduit Bus connecting matching 3-in-1 bays!
        var fusionCenters = new List<Vector2>(6);
        for (int i = 0; i < _gantrySlots.Count; i++)
        {
            var s = _gantrySlots[i];
            if (s.IsOccupied && s.IsFusionMember)
            {
                Rect2 gr = s.GetGlobalRect();
                Vector2 topMid = invCanvas * new Vector2(gr.GetCenter().X, gr.Position.Y);
                fusionCenters.Add(topMid);
            }
        }

        if (fusionCenters.Count >= 2)
        {
            float busY = fusionCenters[0].Y - 8f;
            float minX = fusionCenters[0].X;
            float maxX = fusionCenters[^1].X;
            float pulse = 0.65f + 0.35f * Mathf.Sin(time * 9f);
            Color busCol = new(WastelandTheme.FusionGold.R, WastelandTheme.FusionGold.G, WastelandTheme.FusionGold.B, 0.85f * pulse);

            canvas.DrawLine(new Vector2(minX, busY), new Vector2(maxX, busY), busCol, 4f);
            canvas.DrawLine(new Vector2(minX, busY), new Vector2(maxX, busY), WastelandTheme.FusionBright, 2f);

            for (int i = 0; i < fusionCenters.Count; i++)
            {
                Vector2 pt = fusionCenters[i];
                canvas.DrawLine(pt, new Vector2(pt.X, busY), busCol, 4f);
                canvas.DrawRect(new Rect2(pt.X - 3f, busY - 3f, 6f, 6f), WastelandTheme.FusionBright);
            }

            // Traveling energy spark along fusion bus
            float f = (time * 1.4f) % 1f;
            float px = Mathf.Lerp(minX, maxX, f);
            canvas.DrawRect(new Rect2(Mathf.Round(px * 0.5f) * 2f - 4f, busY - 2f, 8f, 4f), Colors.White);
        }

        // 3. Support Neighbor Mint Aura Conduit Cables arching underneath linked neighbors!
        for (int i = 0; i < _lastConvoy.Units.Count && i < _gantrySlots.Count; i++)
        {
            var u = _lastConvoy.Units[i];
            if (u.Spec.AuraFireRateBonus <= 0f) continue;

            Rect2 supRect = _gantrySlots[i].GetGlobalRect();
            Vector2 supBot = invCanvas * new Vector2(supRect.GetCenter().X, supRect.End.Y - 2f);

            if (i - 1 >= 0)
            {
                Rect2 lRect = _gantrySlots[i - 1].GetGlobalRect();
                Vector2 lBot = invCanvas * new Vector2(lRect.GetCenter().X, lRect.End.Y - 2f);
                DrawAuraCable(canvas, supBot, lBot, time);
            }
            if (i + 1 < _lastConvoy.Units.Count && i + 1 < _gantrySlots.Count)
            {
                Rect2 rRect = _gantrySlots[i + 1].GetGlobalRect();
                Vector2 rBot = invCanvas * new Vector2(rRect.GetCenter().X, rRect.End.Y - 2f);
                DrawAuraCable(canvas, supBot, rBot, time);
            }
        }
    }

    private static void DrawAuraCable(CanvasItem canvas, Vector2 from, Vector2 to, float time)
    {
        float dropY = Mathf.Max(from.Y, to.Y) + 8f;
        Vector2 p1 = new(from.X, dropY);
        Vector2 p2 = new(to.X, dropY);
        Color glow = new(WastelandTheme.AuraMint.R, WastelandTheme.AuraMint.G, WastelandTheme.AuraMint.B, 0.72f);

        canvas.DrawLine(from, p1, glow, 4f);
        canvas.DrawLine(p1, p2, glow, 4f);
        canvas.DrawLine(p2, to, glow, 4f);
        canvas.DrawLine(p1, p2, WastelandTheme.TextPrimary, 2f);

        // Flowing plasma packet from Support -> Neighbor
        float t = (time * 1.8f) % 1f;
        Vector2 pkt = p1.Lerp(p2, t);
        canvas.DrawRect(new Rect2(Mathf.Round(pkt.X * 0.5f) * 2f - 3f, dropY - 2f, 6f, 4f), Colors.White);
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private Control BuildDragPreview(Texture2D? icon, string label, Color roleCol)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(118f, 92f) };
        panel.AddThemeStyleboxOverride("panel", _ui.Atlas.MakeNineSlice("panel_slot_drop_target", 24f, 8f, 6f, 8f, 6f));
        panel.Modulate = new Color(1f, 1f, 1f, 0.92f);

        var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        vb.AddThemeConstantOverride("separation", 2);
        panel.AddChild(vb);

        if (icon != null)
        {
            var tr = new TextureRect
            {
                Texture = icon,
                CustomMinimumSize = new Vector2(54f, 54f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            vb.AddChild(tr);
        }
        vb.AddChild(_ui.Theme.CreatePixelLabel(label, 11, roleCol, HorizontalAlignment.Center));
        return panel;
    }

    private void AddTierPips(HBoxContainer parent, int tier, float size)
    {
        int clamped = Mathf.Clamp(tier, 1, 3);
        for (int p = 0; p < 3; p++)
        {
            bool filled = p < clamped;
            var pip = _ui.Atlas.CreateIcon(filled ? "icon_pip_filled" : "icon_pip_empty", size);
            pip.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            parent.AddChild(pip);
        }
    }

    private static (string Text, Color Color) BuildPositionalStatus(ConvoyUnit u, int idx, int totalUnits, bool highlightMerge)
    {
        if (u.IsMainTractor) return ("前铲重装 · 主车头", WastelandTheme.EmberBright);
        if (highlightMerge) return ("已连入聚变汇流排", WastelandTheme.FusionGold);
        if (u.BuffFireRateMul > 1.01f)
        {
            int pct = Mathf.RoundToInt((u.BuffFireRateMul - 1f) * 100f);
            string elem = u.BuffElementLevel >= 2 ? "+雷" : (u.BuffElementLevel == 1 ? "+火" : "");
            return ($"光环射速+{pct}%{elem}", WastelandTheme.AuraMint);
        }
        if (u.CarriageType == CarriageType.Sup) return ("通电强化前后邻厢", WastelandTheme.AuraMint);
        if (u.CarriageType == CarriageType.Saw && idx == totalUnits - 1) return ("尾位甩尾威力最大", WastelandTheme.EmberBright);
        return ($"装甲 {u.Spec.MaxHp:0} · {u.Spec.RoleTag}", WastelandTheme.TextSecondary);
    }

    private static string BuildTacticalTip(UnitSpec spec)
    {
        if (spec.IsMainTractor) return "战术建议：利用氮气冲撞撕裂尸潮，急转漂移让尾车完成大范围甩尾绞杀。";
        return spec.CarriageType switch
        {
            CarriageType.Sup => "战术建议：拖拽至两节核心输出车厢之间，可同时为前后邻厢通电加速与附魔。",
            CarriageType.Saw => "战术建议：尽量拖拽至车队最末尾，急转漂移时离心甩尾绞杀半径与压制力最强。",
            CarriageType.Gen => "战术建议：提供广域磁吸与周期废铁产出，尽早凑齐三合一可滚起经济雪球。",
            _ => "战术建议：中前排稳定火力核心，配合辅助光环车厢可实现极致倾泻射速。"
        };
    }

    private static string GetRoleIconKey(CarriageType type, bool isMainTractor)
    {
        if (isMainTractor) return "icon_convoy";
        return type switch
        {
            CarriageType.Gun => "icon_role_gun",
            CarriageType.Saw => "icon_role_saw",
            CarriageType.Gen => "icon_role_gen",
            CarriageType.Sup => "icon_role_sup",
            _ => "icon_convoy"
        };
    }

    private Texture2D? GetOrBuildIcon(string assetKey)
    {
        if (_iconCache.TryGetValue(assetKey, out var cached)) return cached;
        var built = _lib.BuildVehiclePreviewIcon(assetKey, dirIndex: 4);
        if (built != null) _iconCache[assetKey] = built;
        return built;
    }

    private static void ClearChildren(Node parent)
    {
        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
