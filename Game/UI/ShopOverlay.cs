using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// 波次间隙的车库改装与零件商店界面：
/// 支持主车四件套（底盘/车头/车身/炮台）拆装、车厢装载位自由装配（机枪/发电机/辅助）、
/// 备件库存取、一键随机组装、二合一升阶与 5 格分区锁定商店。
/// </summary>
public partial class ShopOverlay : CanvasLayer
{
    private enum SelectionMode
    {
        None = 0,
        SpareItem,
        MountedModule
    }

    public bool IsOpen => _root != null && _root.Visible;

    public event Action<int, int>? OnBuyOfferClicked;
    public event Action<int>? OnToggleLockClicked;
    public event Action? OnRerollClicked;
    public event Action? OnRandomAssembleClicked;
    public event Action? OnNextWaveClicked;
    public event Action<FusionTargetKind, string, int>? OnFuseClicked;

    public event Action<int>? OnEquipSpareTractorPartClicked;
    public event Action<int, int, int>? OnMountSpareModuleClicked;
    public event Action<int, int, int, int>? OnMoveOrSwapMountedModuleClicked;
    public event Action<int, int>? OnUnmountModuleClicked;
    public event Action<int>? OnSellSpareItemClicked;
    public event Action<int, int>? OnSellMountedModuleClicked;
    public event Action<int>? OnSellCarriageClicked;
    public event Action<int, int>? OnMoveCarriageClicked;

    private PixelUi _ui = null!;
    private SpriteAssetLibrary _library = null!;
    private Control _root = null!;

    private Label _waveTitle = null!;
    private Label _waveIntel = null!;
    private Label _scrapLbl = null!;
    private Label _powerLbl = null!;
    private Label _weightLbl = null!;
    private Label _fleetLbl = null!;
    private Label _toastLbl = null!;
    private Label _spareHeaderHint = null!;

    private Button _rerollBtn = null!;
    private Button _nextWaveBtn = null!;
    private Button _randomAssembleBtn = null!;

    private HBoxContainer _fusionRow = null!;
    private VBoxContainer _tractorColumn = null!;
    private HBoxContainer _carriageTrackRow = null!;
    private HBoxContainer _spareRow = null!;
    private HBoxContainer _spareActionsRow = null!;
    private HBoxContainer _supplyRow = null!;

    private readonly Dictionary<string, Texture2D> _previewCache = new(StringComparer.OrdinalIgnoreCase);
    private float _toastTimer;

    // 交互选择状态
    private SelectionMode _selectionMode = SelectionMode.None;
    private int _selectedSpareIndex = -1;
    private int _selectedUnitIndex = -1;
    private int _selectedSocketIndex = -1;
    private int _preferredCarriageIndex = 1;

    private int _lastClearedWave = 1;
    private ShopModel? _lastShop;
    private ConvoyController? _lastConvoy;

    public void Initialize(PixelUi ui, SpriteAssetLibrary library)
    {
        _ui = ui;
        _library = library;
        Layer = 25;
        ProcessMode = ProcessModeEnum.Always;

        _root = PixelUi.AddChildNode(this, ui.CreateRootControl("ShopRoot"));
        _root.AddChild(new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.04f, 0.06f, 0.92f)
        });

        MarginContainer margin = PixelUi.AddChildNode(_root, new MarginContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        });
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_bottom", 8);

        VBoxContainer mainColumn = PixelUi.AddChildNode(margin, PixelUi.CreateVBox(6));

        BuildHeaderBar(mainColumn);

        _fusionRow = PixelUi.AddChildNode(mainColumn, PixelUi.CreateHBox(6));
        _fusionRow.Visible = false;

        BuildGarageSection(mainColumn);
        BuildSpareBaySection(mainColumn);
        BuildSupplySection(mainColumn);
        BuildToastFooter(mainColumn);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsOpen || @event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            return;
        }

        if (keyEvent.Keycode == Key.Escape && _selectionMode != SelectionMode.None)
        {
            ClearSelection();
            RefreshCurrent();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (keyEvent.Keycode == Key.R)
        {
            OnRerollClicked?.Invoke();
            GetViewport().SetInputAsHandled();
        }
        else if (keyEvent.Keycode == Key.Space)
        {
            OnNextWaveClicked?.Invoke();
            GetViewport().SetInputAsHandled();
        }
        else if (keyEvent.Keycode is >= Key.Key1 and <= Key.Key5)
        {
            int offerIndex = (int)(keyEvent.Keycode - Key.Key1);
            OnBuyOfferClicked?.Invoke(offerIndex, _preferredCarriageIndex);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        if (_toastTimer <= 0f)
        {
            return;
        }

        _toastTimer -= (float)delta;
        if (_toastTimer <= 0f)
        {
            _toastLbl.Text = string.Empty;
        }
    }

    public void Open(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        ClearSelection();
        _preferredCarriageIndex = convoy.Units.Count > 1 ? 1 : -1;
        _root.Visible = true;
        Refresh(clearedWave, shop, convoy);
    }

    public void Close()
    {
        ClearSelection();
        _root.Visible = false;
    }

    public void ShowToast(string message, Color color)
    {
        _toastLbl.Text = message;
        _toastLbl.AddThemeColorOverride("font_color", color);
        _toastTimer = 3.2f;
    }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        _lastClearedWave = clearedWave;
        _lastShop = shop;
        _lastConvoy = convoy;

        ValidateSelection(convoy);

        WaveDefinition nextWave = WaveConfig.GetWave(clearedWave + 1);
        _waveTitle.Text = $"第 {clearedWave} 波完成 · 车库改装";
        _waveIntel.Text = $"下波 W-{nextWave.WaveNumber:00} · 刷怪 {nextWave.SpawnRate:0.0}/s · 上限 {nextWave.MaxPopulation} · {nextWave.WaveDuration:0}s";

        _scrapLbl.Text = convoy.Scrap.ToString();

        int pOut = convoy.TotalPowerOutput;
        int pDem = convoy.TotalPowerDemand;
        string powerText = convoy.IsPowerDeficit
            ? $"⚡ {pOut}/{pDem} 欠电"
            : convoy.PowerSurplus > 0
                ? $"⚡ {pOut}/{pDem} 超频+{Mathf.RoundToInt((convoy.GlobalPowerFireRateMul - 1f) * 100f)}%"
                : $"⚡ {pOut}/{pDem} 平衡";
        _powerLbl.Text = powerText;
        _powerLbl.AddThemeColorOverride(
            "font_color",
            convoy.IsPowerDeficit ? PixelUi.AlertSoft : convoy.PowerSurplus > 0 ? PixelUi.FusionGold : PixelUi.AuraMint);

        string weightText = convoy.IsOverweight
            ? $"⚖ {convoy.TotalConvoyWeight}/{convoy.TowCapacity} 超重"
            : $"⚖ {convoy.TotalConvoyWeight}/{convoy.TowCapacity}";
        _weightLbl.Text = weightText;
        _weightLbl.AddThemeColorOverride(
            "font_color",
            convoy.IsOverweight ? PixelUi.AlertSoft : PixelUi.IonBright);

        _fleetLbl.Text = $"车厢 {convoy.CarriageCount}/{convoy.MaxCarriages}";

        _rerollBtn.Text = $"刷新 {shop.CurrentRerollCost}";
        _rerollBtn.Disabled = convoy.Scrap < shop.CurrentRerollCost;
        _nextWaveBtn.Text = $"第 {nextWave.WaveNumber} 波出发";

        List<FusionCandidate> fusions = convoy.GetAvailableFusions();
        RebuildFusionBar(fusions);
        RebuildTractorPanel(convoy);
        RebuildCarriageTrack(convoy);
        RebuildSpareBay(convoy);
        RebuildSupplyCards(shop, convoy);
    }

    private void RefreshCurrent()
    {
        if (_lastShop != null && _lastConvoy != null)
        {
            Refresh(_lastClearedWave, _lastShop, _lastConvoy);
        }
    }

    private void ClearSelection()
    {
        _selectionMode = SelectionMode.None;
        _selectedSpareIndex = -1;
        _selectedUnitIndex = -1;
        _selectedSocketIndex = -1;
    }

    private void ValidateSelection(ConvoyController convoy)
    {
        if (_preferredCarriageIndex >= convoy.Units.Count)
        {
            _preferredCarriageIndex = convoy.Units.Count > 1 ? convoy.Units.Count - 1 : -1;
        }

        if (_selectionMode == SelectionMode.SpareItem &&
            (_selectedSpareIndex < 0 || _selectedSpareIndex >= convoy.SpareParts.Count))
        {
            ClearSelection();
        }
        else if (_selectionMode == SelectionMode.MountedModule)
        {
            if (_selectedUnitIndex <= 0 ||
                _selectedUnitIndex >= convoy.Units.Count ||
                _selectedSocketIndex < 0 ||
                _selectedSocketIndex >= convoy.Units[_selectedUnitIndex].MountedModules.Length ||
                convoy.Units[_selectedUnitIndex].MountedModules[_selectedSocketIndex] == null)
            {
                ClearSelection();
            }
        }
    }

    // ==================== 界面骨架构建 ====================

    private void BuildHeaderBar(VBoxContainer parent)
    {
        PixelUi.AddChildNode(
            parent,
            _ui.CreatePanel("panel_armor_main", 28f, 12f, 7f, out VBoxContainer headerBody, separation: 0));
        HBoxContainer topRow = PixelUi.AddChildNode(headerBody, PixelUi.CreateHBox(8));

        VBoxContainer leftColumn = PixelUi.AddChildNode(topRow, PixelUi.CreateVBox(2, expandHorizontal: true));
        HBoxContainer titleRow = PixelUi.AddChildNode(leftColumn, PixelUi.CreateHBox(6));
        titleRow.AddChild(_ui.CreateIcon("icon_convoy", 18f));
        _waveTitle = PixelUi.AddChildNode(titleRow, _ui.CreateLabel("第 1 波完成 · 车库改装", 16, PixelUi.EmberBright));
        _waveIntel = PixelUi.AddChildNode(leftColumn, _ui.CreateLabel("", 11, PixelUi.TextSecondary, usePixelFont: false));

        PanelContainer resourcePod = PixelUi.AddChildNode(
            topRow,
            _ui.CreatePanel("panel_armor_sub", 20f, 10f, 5f, out VBoxContainer resourceBody, separation: 0));
        resourcePod.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        HBoxContainer resourceRow = PixelUi.AddChildNode(resourceBody, PixelUi.CreateHBox(10, BoxContainer.AlignmentMode.Center));
        resourceRow.AddChild(_ui.CreateIcon("icon_scrap", 16f));
        _scrapLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("0", 16, PixelUi.FusionGold, useNumericFont: true));
        _powerLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("⚡ 4/1", 12, PixelUi.FusionGold, usePixelFont: false));
        _weightLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("⚖ 5/12", 12, PixelUi.IonBright, usePixelFont: false));
        _fleetLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("车厢 1/5", 11, PixelUi.TextSecondary));

        _randomAssembleBtn = PixelUi.AddChildNode(
            topRow,
            _ui.CreateButton("随机组装", UiTone.Fusion, "icon_fusion", 12, 10f, 6f, () =>
            {
                ClearSelection();
                OnRandomAssembleClicked?.Invoke();
            }));
        _randomAssembleBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        _rerollBtn = PixelUi.AddChildNode(
            topRow,
            _ui.CreateButton("刷新 5", UiTone.Ion, "icon_reroll", 12, 10f, 6f, () => OnRerollClicked?.Invoke()));
        _rerollBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        _nextWaveBtn = PixelUi.AddChildNode(
            topRow,
            _ui.CreateButton("下一波", UiTone.Ember, "icon_launch", 13, 12f, 6f, () => OnNextWaveClicked?.Invoke()));
        _nextWaveBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
    }

    private void BuildGarageSection(VBoxContainer parent)
    {
        HBoxContainer garageSplit = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(8));
        garageSplit.CustomMinimumSize = new Vector2(0f, 224f);

        // 左：主车四部位拆装台
        PanelContainer tractorPanel = PixelUi.AddChildNode(
            garageSplit,
            _ui.CreatePanel("panel_slot_tractor", 24f, 10f, 8f, out _tractorColumn, separation: 5));
        tractorPanel.CustomMinimumSize = new Vector2(360f, 224f);

        // 右：挂接车厢与装载位轨道
        PanelContainer trackPanel = PixelUi.AddChildNode(
            garageSplit,
            _ui.CreatePanel("panel_armor_sub", 20f, 10f, 8f, out VBoxContainer trackBody, separation: 5));
        trackPanel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        trackPanel.CustomMinimumSize = new Vector2(0f, 224f);

        HBoxContainer trackHeader = PixelUi.AddChildNode(trackBody, PixelUi.CreateHBox(8));
        trackHeader.AddChild(_ui.CreateLabel("车厢编组", 12, PixelUi.IonBright));

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        trackBody.AddChild(scroll);

        _carriageTrackRow = PixelUi.AddChildNode(scroll, PixelUi.CreateHBox(5));
        _carriageTrackRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private void BuildSpareBaySection(VBoxContainer parent)
    {
        PanelContainer sparePanel = PixelUi.AddChildNode(
            parent,
            _ui.CreatePanel("panel_inspector", 20f, 10f, 6f, out VBoxContainer spareBody, separation: 4));
        sparePanel.CustomMinimumSize = new Vector2(0f, 66f);

        HBoxContainer topRow = PixelUi.AddChildNode(spareBody, PixelUi.CreateHBox(8));
        topRow.AddChild(_ui.CreateLabel("备件仓库", 12, PixelUi.EmberBright));
        _spareHeaderHint = PixelUi.AddChildNode(
            topRow,
            _ui.CreateLabel(string.Empty, 11, PixelUi.TextMuted, usePixelFont: false));
        _spareHeaderHint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        _spareActionsRow = PixelUi.AddChildNode(topRow, PixelUi.CreateHBox(6));

        _spareRow = PixelUi.AddChildNode(spareBody, PixelUi.CreateHBox(5));
    }

    private void BuildSupplySection(VBoxContainer parent)
    {
        HBoxContainer supplyHeader = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(8));
        supplyHeader.AddChild(_ui.CreateLabel("零件与车厢补给站", 12, PixelUi.EmberBright));

        _supplyRow = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(8));
        _supplyRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private void BuildToastFooter(VBoxContainer parent)
    {
        PanelContainer footerStrip = PixelUi.AddChildNode(parent, new PanelContainer
        {
            CustomMinimumSize = new Vector2(0f, 24f)
        });
        footerStrip.AddThemeStyleboxOverride(
            "panel",
            PixelUi.CreateFlatBox(new Color(0.06f, 0.08f, 0.11f, 0.92f), PixelUi.ArmorTrim, 1, 10f, 2f));

        _toastLbl = PixelUi.AddChildNode(
            footerStrip,
            _ui.CreateLabel(string.Empty, 11, PixelUi.TextSecondary, usePixelFont: false));
    }

    // ==================== 动态重建各区块 ====================

    private void RebuildFusionBar(List<FusionCandidate> fusions)
    {
        PixelUi.ClearChildren(_fusionRow);
        _fusionRow.Visible = fusions.Count > 0;
        if (!_fusionRow.Visible)
        {
            return;
        }

        _fusionRow.AddChild(_ui.CreateIcon("icon_fusion", 16f));
        _fusionRow.AddChild(_ui.CreateLabel("可二合一升阶：", 12, PixelUi.FusionGold));

        int shown = Mathf.Min(fusions.Count, 5);
        for (int i = 0; i < shown; i++)
        {
            FusionCandidate candidate = fusions[i];
            string text = $"{candidate.DisplayName}×2 → T{candidate.ToTier}";
            Button btn = _ui.CreateButton(
                text,
                UiTone.Fusion,
                "icon_fusion",
                11,
                10f,
                4f,
                () =>
                {
                    ClearSelection();
                    OnFuseClicked?.Invoke(candidate.Kind, candidate.DefId, candidate.FromTier);
                });
            _fusionRow.AddChild(btn);
        }
    }

    private void RebuildTractorPanel(ConvoyController convoy)
    {
        PixelUi.ClearChildren(_tractorColumn);
        if (convoy.MainTractor is not { TractorTurret: { } turret } unit)
        {
            return;
        }

        // 顶部主车总览（固定整车底板 + 顶置主炮实时预览）
        HBoxContainer summaryRow = PixelUi.AddChildNode(_tractorColumn, PixelUi.CreateHBox(8));
        AddPreviewFrame(
            summaryRow,
            GetCompositePreview(unit.ChassisAssetKey, unit.TractorTurretAssetKey, unit.DisplayTier),
            56f,
            PixelUi.EmberCore);

        VBoxContainer statsCol = PixelUi.AddChildNode(summaryRow, PixelUi.CreateVBox(2, expandHorizontal: true));
        statsCol.AddChild(_ui.CreateLabel("主战车 · 顶置主炮", 12, PixelUi.EmberBright));
        statsCol.AddChild(_ui.CreateLabel(
            $"血 {unit.MaxHp:0} · 盾 {unit.MaxShield:0} · 速 {unit.CruiseSpeed * convoy.WeightSpeedFactor:0} · 撞伤 {unit.RamDamage:0}",
            11,
            PixelUi.TextPrimary,
            usePixelFont: false));
        statsCol.AddChild(_ui.CreateLabel(
            $"左键：{turret.Def.ManualSkillName} (-{unit.TractorManualEnergyCost:0}能)",
            11,
            PixelUi.IonBright,
            usePixelFont: false));

        // 下方单个顶置主炮装备槽
        SpareItem? selectedSpare = GetSelectedSpare(convoy);
        bool isTarget = selectedSpare is { Kind: SpareItemKind.TractorPart };
        bool canFuseHere = isTarget &&
            selectedSpare!.TractorPart!.Def.Id == turret.Def.Id &&
            selectedSpare.TractorPart.Tier == turret.Tier &&
            turret.Tier < 3;

        Color borderColor = canFuseHere ? PixelUi.FusionGold : isTarget ? PixelUi.GunLime : turret.Def.AccentColor;
        Color bgColor = isTarget
            ? new Color(0.14f, 0.22f, 0.16f, 0.95f)
            : new Color(0.08f, 0.10f, 0.14f, 0.92f);

        var btn = new Button
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220f, 92f),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        btn.AddThemeStyleboxOverride("normal", PixelUi.CreateFlatBox(bgColor, borderColor, isTarget ? 2 : 1, 8f, 6f));
        btn.AddThemeStyleboxOverride("hover", PixelUi.CreateFlatBox(bgColor.Lightened(0.12f), Colors.White, 2, 8f, 6f));
        btn.AddThemeStyleboxOverride("pressed", PixelUi.CreateFlatBox(bgColor.Darkened(0.08f), borderColor, 2, 8f, 6f));

        VBoxContainer cell = PixelUi.AddChildNode(btn, PixelUi.CreateVBox(3, expandHorizontal: true, passInput: true));
        cell.AnchorRight = 1f;
        cell.AnchorBottom = 1f;
        cell.OffsetLeft = 8f;
        cell.OffsetRight = -8f;
        cell.OffsetTop = 6f;
        cell.OffsetBottom = -6f;

        HBoxContainer head = PixelUi.AddChildNode(cell, PixelUi.CreateHBox(4, passInput: true));
        head.AddChild(_ui.CreateIcon("icon_role_gun", 13f));
        head.AddChild(_ui.CreateLabel("顶置主炮", 10, PixelUi.GunLime));
        head.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        head.AddChild(_ui.CreateLabel($"T{turret.Tier}", 10, PixelUi.GetTierColor(turret.Tier), useNumericFont: true));

        Label nameLbl = PixelUi.AddChildNode(cell, _ui.CreateLabel(turret.FullDisplayName, 12, PixelUi.TextPrimary));
        nameLbl.ClipText = true;

        string subLine = canFuseHere
            ? "★ 点击立即二合一升阶！"
            : isTarget
                ? "▸ 点击替换顶置主炮"
                : BuildTractorPartMiniStat(turret);
        Color subColor = canFuseHere ? PixelUi.FusionGold : isTarget ? PixelUi.GunLime : PixelUi.IonBright;
        Label subLbl = PixelUi.AddChildNode(cell, _ui.CreateLabel(subLine, 10, subColor, usePixelFont: false));
        subLbl.ClipText = true;

        Label descLbl = PixelUi.AddChildNode(cell, _ui.CreateLabel(turret.Def.Summary, 10, PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        descLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        TractorPartInstance capturedTurret = turret;
        btn.Pressed += () => HandleTractorSlotClicked(capturedTurret);
        _tractorColumn.AddChild(btn);
    }

    private void RebuildCarriageTrack(ConvoyController convoy)
    {
        PixelUi.ClearChildren(_carriageTrackRow);

        SpareItem? selectedSpare = GetSelectedSpare(convoy);
        bool holdingModule = (selectedSpare is { Kind: SpareItemKind.MountModule }) || _selectionMode == SelectionMode.MountedModule;

        for (int i = 1; i < convoy.Units.Count; i++)
        {
            if (i > 1)
            {
                bool hasLink = convoy.Units[i - 1].HasActiveGenerator || convoy.Units[i].HasActiveGenerator ||
                               convoy.Units[i - 1].LocalAuraFireRateBonus > 0f || convoy.Units[i].LocalAuraFireRateBonus > 0f;
                _carriageTrackRow.AddChild(_ui.CreateIcon(hasLink ? "coupler_hitch_aura" : "coupler_hitch_active", 12f, 16f));
            }

            BuildCarriageCard(convoy, i, holdingModule);
        }

        if (convoy.CarriageCount < convoy.MaxCarriages)
        {
            if (convoy.CarriageCount > 0)
            {
                _carriageTrackRow.AddChild(_ui.CreateIcon("coupler_hitch_empty", 12f, 16f));
            }

            PanelContainer emptySlot = PixelUi.AddChildNode(
                _carriageTrackRow,
                _ui.CreatePanel("panel_slot_empty", 20f, 8f, 8f, out VBoxContainer emptyBody, separation: 4));
            emptySlot.CustomMinimumSize = new Vector2(84f, 180f);
            emptySlot.TooltipText = "空车厢挂位\n在下方补给站购买车厢后自动挂接";
            emptyBody.Alignment = BoxContainer.AlignmentMode.Center;
            emptyBody.AddChild(_ui.CreateLabel($"#{convoy.Units.Count + 1}", 10, PixelUi.TextMuted, useNumericFont: true, align: HorizontalAlignment.Center));
            emptyBody.AddChild(_ui.CreateLabel("+", 22, PixelUi.TextMuted, align: HorizontalAlignment.Center));
        }
    }

    private void BuildCarriageCard(ConvoyController convoy, int unitIndex, bool holdingModule)
    {
        ConvoyUnit unit = convoy.Units[unitIndex];
        CarriageHullInstance hull = unit.Hull!;
        bool isPreferred = _preferredCarriageIndex == unitIndex;
        string carriageTooltip = BuildCarriageTooltip(unit, unitIndex);

        string panelTex = isPreferred ? "panel_slot_fusion" : "panel_slot_active";
        PanelContainer card = PixelUi.AddChildNode(
            _carriageTrackRow,
            _ui.CreatePanel(panelTex, 20f, 8f, 8f, out VBoxContainer body, separation: 4));
        card.CustomMinimumSize = new Vector2(154f, 180f);
        card.TooltipText = carriageTooltip;

        // 顶栏：序号 · 简明电力徽标 · 阶级（零冗余文字）
        HBoxContainer topRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(3, passInput: true));
        topRow.AddChild(_ui.CreateLabel($"#{unitIndex + 1}", 10, PixelUi.TextMuted, useNumericFont: true));
        topRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });

        if (unit.HasActiveGenerator || unit.IsPowerLinked || unit.PowerDraw > 0)
        {
            Color pwrColor = unit.HasActiveGenerator
                ? PixelUi.FusionGold
                : unit.IsPowerLinked ? PixelUi.AuraMint : PixelUi.TextSecondary;
            string pwrVal = unit.HasActiveGenerator
                ? $"+{unit.PowerOutput}"
                : unit.IsPowerLinked ? "+15%" : $"-{unit.PowerDraw}";

            HBoxContainer pwrBadge = PixelUi.AddChildNode(topRow, PixelUi.CreateHBox(2, BoxContainer.AlignmentMode.Center, passInput: true));
            TextureRect boltIcon = _ui.CreateIcon("icon_nitro", 11f);
            boltIcon.Modulate = pwrColor;
            pwrBadge.AddChild(boltIcon);
            pwrBadge.AddChild(_ui.CreateLabel(pwrVal, 10, pwrColor, useNumericFont: true));
        }

        topRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        topRow.AddChild(_ui.CreateLabel($"T{hull.Tier}", 10, PixelUi.GetTierColor(hull.Tier), useNumericFont: true));

        // 中部：车厢图标预览（点击设为优先装载目标，悬停看完整属性）
        var previewBtn = new Button
        {
            CustomMinimumSize = new Vector2(66f, 58f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = carriageTooltip
        };
        Color previewBg = new Color(0.05f, 0.07f, 0.10f, 0.90f);
        previewBtn.AddThemeStyleboxOverride("normal", PixelUi.CreateFlatBox(previewBg, hull.Def.AccentColor, 1, 0f, 0f));
        previewBtn.AddThemeStyleboxOverride("hover", PixelUi.CreateFlatBox(previewBg.Lightened(0.10f), Colors.White, 2, 0f, 0f));
        previewBtn.AddThemeStyleboxOverride("pressed", PixelUi.CreateFlatBox(previewBg.Darkened(0.06f), hull.Def.AccentColor, 2, 0f, 0f));

        if (GetChassisPreview(hull.Def.VisualAssetKey, hull.Tier) is { } chassisTex)
        {
            previewBtn.AddChild(new TextureRect
            {
                Texture = chassisTex,
                AnchorRight = 1f,
                AnchorBottom = 1f,
                OffsetLeft = 5f,
                OffsetTop = 3f,
                OffsetRight = -5f,
                OffsetBottom = -3f,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }

        if (hull.Affix != PartAffix.None)
        {
            previewBtn.AddChild(new ColorRect
            {
                Position = new Vector2(4f, 4f),
                Size = new Vector2(4f, 4f),
                Color = PartScaling.GetAffixColor(hull.Affix),
                MouseFilter = Control.MouseFilterEnum.Ignore
            });
        }

        int capturedPreviewUnit = unitIndex;
        previewBtn.Pressed += () =>
        {
            if (_preferredCarriageIndex != capturedPreviewUnit)
            {
                _preferredCarriageIndex = capturedPreviewUnit;
                RefreshCurrent();
            }
        };
        body.AddChild(previewBtn);

        // 装载位：横向纯图标方格（左键装入/选中互换，右键快速卸载，悬停看详情）
        HBoxContainer socketsRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(4, BoxContainer.AlignmentMode.Center));
        socketsRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        MountModuleInstance? heldModule = GetSelectedModule(convoy);
        for (int s = 0; s < unit.MountedModules.Length; s++)
        {
            socketsRow.AddChild(BuildSocketIconSlot(unit, hull, unitIndex, s, holdingModule, heldModule));
        }

        // 底部：纯图标操作条（左移 / 右移 / 拆解）
        HBoxContainer actionRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(4));

        Button leftBtn = PixelUi.AddChildNode(actionRow, _ui.CreateButton("", UiTone.Neutral, "icon_arrow_l", 10, 4f, 2f, () =>
        {
            ClearSelection();
            if (_preferredCarriageIndex == unitIndex)
            {
                _preferredCarriageIndex = unitIndex - 1;
            }
            OnMoveCarriageClicked?.Invoke(unitIndex, -1);
        }));
        leftBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        leftBtn.CustomMinimumSize = new Vector2(0f, 22f);
        leftBtn.Disabled = unitIndex <= 1;
        leftBtn.TooltipText = "左移一位";

        Button rightBtn = PixelUi.AddChildNode(actionRow, _ui.CreateButton("", UiTone.Neutral, "icon_arrow_r", 10, 4f, 2f, () =>
        {
            ClearSelection();
            if (_preferredCarriageIndex == unitIndex)
            {
                _preferredCarriageIndex = unitIndex + 1;
            }
            OnMoveCarriageClicked?.Invoke(unitIndex, +1);
        }));
        rightBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rightBtn.CustomMinimumSize = new Vector2(0f, 22f);
        rightBtn.Disabled = unitIndex >= convoy.Units.Count - 1;
        rightBtn.TooltipText = "右移一位";

        Button sellHullBtn = PixelUi.AddChildNode(actionRow, _ui.CreateButton("", UiTone.Danger, "icon_dismantle", 10, 4f, 2f, () =>
        {
            ClearSelection();
            OnSellCarriageClicked?.Invoke(unitIndex);
        }));
        sellHullBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sellHullBtn.CustomMinimumSize = new Vector2(0f, 22f);
        sellHullBtn.TooltipText = $"拆解车厢（返还 +{hull.SellPrice} 废铁，已装零件自动退回备件库）";
    }

    private Button BuildSocketIconSlot(
        ConvoyUnit unit,
        CarriageHullInstance hull,
        int unitIndex,
        int socketIndex,
        bool holdingModule,
        MountModuleInstance? heldModule)
    {
        MountModuleInstance? mod = unit.MountedModules[socketIndex];
        bool isSelfSelected = _selectionMode == SelectionMode.MountedModule &&
            _selectedUnitIndex == unitIndex && _selectedSocketIndex == socketIndex;
        bool canFuseHere = heldModule != null && mod != null && !isSelfSelected &&
            heldModule.Def.Id == mod.Def.Id && heldModule.Tier == mod.Tier && mod.Tier < 3;

        Color borderColor;
        Color bgColor;
        int borderWidth;

        if (mod == null)
        {
            borderColor = holdingModule ? PixelUi.GunLime : PixelUi.ArmorTrim;
            bgColor = holdingModule
                ? new Color(0.11f, 0.22f, 0.14f, 0.94f)
                : new Color(0.05f, 0.07f, 0.10f, 0.88f);
            borderWidth = holdingModule ? 2 : 1;
        }
        else
        {
            borderColor = isSelfSelected
                ? Colors.White
                : canFuseHere
                    ? PixelUi.FusionGold
                    : holdingModule
                        ? PixelUi.IonCore
                        : PixelUi.GetModuleCategoryColor(mod.Def.Category);
            bgColor = isSelfSelected
                ? new Color(0.20f, 0.26f, 0.36f, 0.96f)
                : canFuseHere
                    ? new Color(0.26f, 0.19f, 0.06f, 0.96f)
                    : new Color(0.08f, 0.11f, 0.15f, 0.94f);
            borderWidth = isSelfSelected || canFuseHere || holdingModule ? 2 : 1;
        }

        var socketBtn = new Button
        {
            CustomMinimumSize = new Vector2(42f, 42f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        socketBtn.AddThemeStyleboxOverride("normal", PixelUi.CreateFlatBox(bgColor, borderColor, borderWidth, 0f, 0f));
        socketBtn.AddThemeStyleboxOverride("hover", PixelUi.CreateFlatBox(bgColor.Lightened(0.14f), Colors.White, 2, 0f, 0f));
        socketBtn.AddThemeStyleboxOverride("pressed", PixelUi.CreateFlatBox(bgColor.Darkened(0.08f), borderColor, 2, 0f, 0f));

        if (mod == null)
        {
            Label plusLbl = _ui.CreateLabel(
                "+",
                18,
                holdingModule ? PixelUi.GunLime : PixelUi.TextMuted,
                align: HorizontalAlignment.Center);
            plusLbl.AnchorRight = 1f;
            plusLbl.AnchorBottom = 1f;
            plusLbl.VerticalAlignment = VerticalAlignment.Center;
            socketBtn.AddChild(plusLbl);

            socketBtn.TooltipText = holdingModule
                ? "空装载位\n左键：装入当前选中零件"
                : "空装载位\n点选备件或已装零件后，点击此处装入";
        }
        else
        {
            if (GetTurretPreview(mod.Def.VisualTurretAssetKey, mod.Tier) is { } modTex)
            {
                socketBtn.AddChild(new TextureRect
                {
                    Texture = modTex,
                    AnchorRight = 1f,
                    AnchorBottom = 1f,
                    OffsetLeft = 4f,
                    OffsetTop = 4f,
                    OffsetRight = -4f,
                    OffsetBottom = -4f,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                });
            }

            if (canFuseHere)
            {
                TextureRect fuseIcon = _ui.CreateIcon("icon_fusion", 12f);
                fuseIcon.Position = new Vector2(2f, 2f);
                fuseIcon.Size = new Vector2(12f, 12f);
                socketBtn.AddChild(fuseIcon);
            }
            else if (mod.Affix != PartAffix.None)
            {
                socketBtn.AddChild(new ColorRect
                {
                    Position = new Vector2(3f, 3f),
                    Size = new Vector2(4f, 4f),
                    Color = PartScaling.GetAffixColor(mod.Affix),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                });
            }

            Label tierLbl = _ui.CreateLabel(
                $"T{mod.Tier}",
                8,
                PixelUi.GetTierColor(mod.Tier),
                useNumericFont: true,
                align: HorizontalAlignment.Right);
            tierLbl.AnchorRight = 1f;
            tierLbl.AnchorBottom = 1f;
            tierLbl.OffsetLeft = 2f;
            tierLbl.OffsetTop = 2f;
            tierLbl.OffsetRight = -2f;
            tierLbl.OffsetBottom = -1f;
            tierLbl.VerticalAlignment = VerticalAlignment.Bottom;
            tierLbl.AddThemeColorOverride("font_outline_color", PixelUi.ArmorOutline);
            tierLbl.AddThemeConstantOverride("outline_size", 3);
            socketBtn.AddChild(tierLbl);

            socketBtn.TooltipText = BuildModuleTooltip(mod, hull, canFuseHere);

            int capturedUnitForUnmount = unitIndex;
            int capturedSocketForUnmount = socketIndex;
            socketBtn.GuiInput += (InputEvent ev) =>
            {
                if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                {
                    _preferredCarriageIndex = capturedUnitForUnmount;
                    ClearSelection();
                    OnUnmountModuleClicked?.Invoke(capturedUnitForUnmount, capturedSocketForUnmount);
                    socketBtn.AcceptEvent();
                }
            };
        }

        int capturedUnit = unitIndex;
        int capturedSocket = socketIndex;
        socketBtn.Pressed += () => HandleCarriageSocketClicked(capturedUnit, capturedSocket);
        return socketBtn;
    }

    private static string BuildCarriageTooltip(ConvoyUnit unit, int unitIndex)
    {
        CarriageHullInstance hull = unit.Hull!;
        string powerLine = unit.HasActiveGenerator
            ? $"电力：产电 +{unit.PowerOutput}⚡"
            : unit.IsPowerLinked
                ? "电力：邻厢直连 +15% 射速"
                : $"电力：耗电 -{unit.PowerDraw}⚡";
        string affixLine = hull.Affix != PartAffix.None
            ? $"\n词条：[{PartScaling.GetAffixTag(hull.Affix)}] {PartScaling.GetAffixSummary(hull.Affix)}"
            : "";

        return $"#{unitIndex + 1} {hull.FullDisplayName} T{hull.Tier}" +
               $"\n耐久 {unit.MaxHp:0} · 护盾 {unit.MaxShield:0} · 重量 {unit.TotalWeight}" +
               $"\n{powerLine}" +
               affixLine +
               $"\n{hull.Def.Summary}" +
               $"\n拆解返还：+{hull.SellPrice} 废铁";
    }

    private static string BuildModuleTooltip(MountModuleInstance mod, CarriageHullInstance hull, bool canFuseHere)
    {
        string fuseHeader = canFuseHere ? $"★ 点击立即二合一升至 T{mod.Tier + 1}！\n" : "";
        string powerTag = mod.Def.PowerDelta > 0
            ? $"发电 +{mod.GetPowerOutput(hull.Def.GeneratorOutputBonus)}⚡"
            : $"耗电 -{mod.EffectivePowerDraw}⚡";
        string statLine = mod.Def.PowerDelta > 0
            ? $"{powerTag} · 重量 {mod.EffectiveWeight}" + (mod.EffectiveScrapGenAmount > 0 ? $" · 产铁 +{mod.EffectiveScrapGenAmount}" : "")
            : $"伤害 {mod.EffectiveDamage:0} · {powerTag} · 重量 {mod.EffectiveWeight}";
        string affixLine = mod.Affix != PartAffix.None
            ? $"\n词条：[{PartScaling.GetAffixTag(mod.Affix)}] {PartScaling.GetAffixSummary(mod.Affix)}"
            : "";

        return $"{fuseHeader}{mod.FullDisplayName} T{mod.Tier} · {PartScaling.GetModuleCategoryLabel(mod.Def.Category)}" +
               $"\n{statLine}" +
               affixLine +
               $"\n{mod.Def.Summary}" +
               "\n左键：选中/互换  |  右键：卸入备件库";
    }

    private void RebuildSpareBay(ConvoyController convoy)
    {
        PixelUi.ClearChildren(_spareRow);
        PixelUi.ClearChildren(_spareActionsRow);

        // 动态提示与选中项快捷操作按钮
        if (_selectionMode == SelectionMode.SpareItem && _selectedSpareIndex >= 0 && _selectedSpareIndex < convoy.SpareParts.Count)
        {
            SpareItem selected = convoy.SpareParts[_selectedSpareIndex];
            _spareHeaderHint.Text = $"已选：{selected.DisplayName}";
            _spareHeaderHint.AddThemeColorOverride("font_color", PixelUi.FusionGold);

            if (selected.Kind == SpareItemKind.TractorPart)
            {
                int idx = _selectedSpareIndex;
                _spareActionsRow.AddChild(_ui.CreateButton("换装主炮", UiTone.Ion, null, 10, 8f, 2f, () =>
                {
                    ClearSelection();
                    OnEquipSpareTractorPartClicked?.Invoke(idx);
                }));
            }

            int sellIdx = _selectedSpareIndex;
            _spareActionsRow.AddChild(_ui.CreateButton($"拆卖 +{selected.SellPrice}", UiTone.Danger, null, 10, 8f, 2f, () =>
            {
                ClearSelection();
                OnSellSpareItemClicked?.Invoke(sellIdx);
            }));
            _spareActionsRow.AddChild(_ui.CreateButton("取消", UiTone.Neutral, null, 10, 6f, 2f, () =>
            {
                ClearSelection();
                RefreshCurrent();
            }));
        }
        else if (_selectionMode == SelectionMode.MountedModule &&
                 _selectedUnitIndex >= 1 && _selectedUnitIndex < convoy.Units.Count &&
                 convoy.Units[_selectedUnitIndex].MountedModules[_selectedSocketIndex] is { } mounted)
        {
            _spareHeaderHint.Text = $"已选：{mounted.FullDisplayName}";
            _spareHeaderHint.AddThemeColorOverride("font_color", PixelUi.IonBright);

            int uIdx = _selectedUnitIndex;
            int sIdx = _selectedSocketIndex;
            _spareActionsRow.AddChild(_ui.CreateButton("卸入备件库", UiTone.Ion, null, 10, 8f, 2f, () =>
            {
                ClearSelection();
                OnUnmountModuleClicked?.Invoke(uIdx, sIdx);
            }));
            _spareActionsRow.AddChild(_ui.CreateButton($"拆卖 +{mounted.SellPrice}", UiTone.Danger, null, 10, 8f, 2f, () =>
            {
                ClearSelection();
                OnSellMountedModuleClicked?.Invoke(uIdx, sIdx);
            }));
            _spareActionsRow.AddChild(_ui.CreateButton("取消", UiTone.Neutral, null, 10, 6f, 2f, () =>
            {
                ClearSelection();
                RefreshCurrent();
            }));
        }
        else
        {
            _spareHeaderHint.Text = $"{convoy.SpareParts.Count}/{GameConfig.MaxSpareItems}";
            _spareHeaderHint.AddThemeColorOverride("font_color", PixelUi.TextMuted);
        }

        if (convoy.SpareParts.Count == 0)
        {
            _spareRow.AddChild(_ui.CreateLabel("暂无备件", 11, PixelUi.TextMuted, usePixelFont: false));
            return;
        }

        for (int i = 0; i < convoy.SpareParts.Count; i++)
        {
            SpareItem item = convoy.SpareParts[i];
            bool isSelected = _selectionMode == SelectionMode.SpareItem && _selectedSpareIndex == i;
            string prefixTag = item.Kind == SpareItemKind.TractorPart
                ? "[主炮]"
                : item.MountModule!.Def.PowerDelta > 0 ? "[⚡电]" : "[模块]";

            var pill = new Button
            {
                Text = $"{prefixTag} {item.DisplayName} T{item.Tier}",
                CustomMinimumSize = new Vector2(138f, 28f),
                ClipText = true,
                FocusMode = Control.FocusModeEnum.None,
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            pill.AddThemeFontOverride("font", _ui.BodyFont);
            pill.AddThemeFontSizeOverride("font_size", 11);
            pill.AddThemeColorOverride("font_color", isSelected ? Colors.White : PixelUi.TextPrimary);

            Color border = isSelected ? PixelUi.FusionGold : item.AccentColor;
            Color bg = isSelected ? new Color(0.24f, 0.20f, 0.10f, 0.96f) : new Color(0.09f, 0.12f, 0.16f, 0.94f);
            pill.AddThemeStyleboxOverride("normal", PixelUi.CreateFlatBox(bg, border, isSelected ? 2 : 1, 7f, 3f));
            pill.AddThemeStyleboxOverride("hover", PixelUi.CreateFlatBox(bg.Lightened(0.14f), Colors.White, 2, 7f, 3f));
            pill.AddThemeStyleboxOverride("pressed", PixelUi.CreateFlatBox(bg.Darkened(0.08f), border, 2, 7f, 3f));

            int capturedIdx = i;
            pill.Pressed += () => HandleSpareItemClicked(capturedIdx);
            _spareRow.AddChild(pill);
        }
    }

    private void RebuildSupplyCards(ShopModel shop, ConvoyController convoy)
    {
        PixelUi.ClearChildren(_supplyRow);
        for (int i = 0; i < shop.Offers.Length; i++)
        {
            if (shop.Offers[i] != null)
            {
                BuildSupplyCard(i, shop.Offers[i], convoy);
            }
        }
    }

    private void BuildSupplyCard(int offerIndex, ShopOffer offer, ConvoyController convoy)
    {
        int ownedSame = convoy.CountOwnedItems(offer.FusionKind, offer.DefId, offer.Tier);
        bool isReadyFuse = !offer.Sold && offer.Tier < 3 && ownedSame >= 1;
        bool canBuy = convoy.CanBuyOffer(offer, out string blockReason);
        Color accent = offer.AccentColor;

        string cardTex = offer.Sold
            ? "panel_slot_empty"
            : isReadyFuse ? "panel_slot_fusion" : "panel_supply_bay";

        PanelContainer card = PixelUi.AddChildNode(
            _supplyRow,
            _ui.CreatePanel(cardTex, 22f, 9f, 8f, out VBoxContainer body, separation: 5));
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        // 顶栏：分类 + 阶级 + 锁定按钮
        HBoxContainer headerRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(4));
        headerRow.AddChild(_ui.CreateIcon(PixelUi.GetOfferIconKey(offer), 13f));
        headerRow.AddChild(_ui.CreateLabel(offer.RoleBadge, 10, accent));
        headerRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        headerRow.AddChild(_ui.CreateLabel($"T{offer.Tier}", 10, PixelUi.GetTierColor(offer.Tier), useNumericFont: true));

        if (!offer.Sold)
        {
            Button lockBtn = PixelUi.AddChildNode(
                headerRow,
                _ui.CreateButton(
                    "",
                    offer.Locked ? UiTone.Fusion : UiTone.Neutral,
                    "icon_lock",
                    10,
                    3f,
                    2f,
                    () => OnToggleLockClicked?.Invoke(offerIndex)));
            lockBtn.CustomMinimumSize = new Vector2(22f, 20f);
        }

        // 中部：预览图 + 名称 + 词条 + 核心数值
        HBoxContainer midRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(7));
        Texture2D? iconTex = offer.IsTurretPreview
            ? GetTurretPreview(offer.VisualAssetKey, offer.Tier)
            : GetChassisPreview(offer.VisualAssetKey, offer.Tier);
        AddPreviewFrame(midRow, iconTex, 48f, offer.Sold ? PixelUi.ArmorTrim : accent, offer.Sold);

        VBoxContainer infoCol = PixelUi.AddChildNode(midRow, PixelUi.CreateVBox(2, expandHorizontal: true));
        Label nameLbl = PixelUi.AddChildNode(infoCol, _ui.CreateLabel(offer.DisplayName, 12, offer.Sold ? PixelUi.TextMuted : PixelUi.TextPrimary));
        nameLbl.ClipText = true;

        if (offer.Affix != PartAffix.None)
        {
            infoCol.AddChild(_ui.CreateLabel(
                $"[{PartScaling.GetAffixTag(offer.Affix)}] {PartScaling.GetAffixSummary(offer.Affix)}",
                10,
                PartScaling.GetAffixColor(offer.Affix),
                usePixelFont: false));
        }
        else if (isReadyFuse)
        {
            infoCol.AddChild(_ui.CreateLabel($"已有同款 · 可二合一升T{offer.Tier + 1}", 10, PixelUi.FusionGold, usePixelFont: false));
        }

        Label statLbl = PixelUi.AddChildNode(
            infoCol,
            _ui.CreateLabel(offer.BuildQuickStatsLine(), 10, PixelUi.IonBright, usePixelFont: false, wrap: true));
        statLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        // 简述
        Label summaryLbl = PixelUi.AddChildNode(
            body,
            _ui.CreateLabel(offer.Summary, 10, offer.Sold ? PixelUi.TextMuted : PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        summaryLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        // 底部购买按钮
        string caption;
        UiTone tone;
        if (offer.Sold)
        {
            caption = "已售出";
            tone = UiTone.Neutral;
        }
        else if (!canBuy)
        {
            caption = $"{offer.Price} · {blockReason}";
            tone = UiTone.Neutral;
        }
        else
        {
            caption = $"购买 {offer.Price}";
            tone = isReadyFuse ? UiTone.Fusion : UiTone.Ion;
        }

        Button buyBtn = PixelUi.AddChildNode(
            body,
            _ui.CreateButton(
                caption,
                tone,
                offer.Sold ? null : isReadyFuse ? "icon_fusion" : "icon_scrap",
                11,
                8f,
                5f,
                () =>
                {
                    ClearSelection();
                    OnBuyOfferClicked?.Invoke(offerIndex, _preferredCarriageIndex);
                }));
        buyBtn.Disabled = !canBuy;
        buyBtn.ClipText = true;
    }

    // ==================== 交互逻辑处理 ====================

    private void HandleTractorSlotClicked(TractorPartInstance currentPart)
    {
        if (_lastConvoy == null) return;

        if (_selectionMode == SelectionMode.SpareItem &&
            _selectedSpareIndex >= 0 && _selectedSpareIndex < _lastConvoy.SpareParts.Count &&
            _lastConvoy.SpareParts[_selectedSpareIndex].Kind == SpareItemKind.TractorPart)
        {
            int idx = _selectedSpareIndex;
            ClearSelection();
            OnEquipSpareTractorPartClicked?.Invoke(idx);
            return;
        }
    }

    private void HandleCarriageSocketClicked(int unitIndex, int socketIndex)
    {
        if (_lastConvoy == null || unitIndex <= 0 || unitIndex >= _lastConvoy.Units.Count)
        {
            return;
        }

        _preferredCarriageIndex = unitIndex;
        ConvoyUnit carriage = _lastConvoy.Units[unitIndex];
        MountModuleInstance? clickedMod = carriage.MountedModules[socketIndex];

        if (_selectionMode == SelectionMode.SpareItem &&
            _selectedSpareIndex >= 0 && _selectedSpareIndex < _lastConvoy.SpareParts.Count &&
            _lastConvoy.SpareParts[_selectedSpareIndex].Kind == SpareItemKind.MountModule)
        {
            int spareIdx = _selectedSpareIndex;
            ClearSelection();
            OnMountSpareModuleClicked?.Invoke(spareIdx, unitIndex, socketIndex);
            return;
        }

        if (_selectionMode == SelectionMode.MountedModule)
        {
            if (_selectedUnitIndex == unitIndex && _selectedSocketIndex == socketIndex)
            {
                ClearSelection();
                RefreshCurrent();
                return;
            }

            int fromU = _selectedUnitIndex;
            int fromS = _selectedSocketIndex;
            ClearSelection();
            OnMoveOrSwapMountedModuleClicked?.Invoke(fromU, fromS, unitIndex, socketIndex);
            return;
        }

        if (clickedMod != null)
        {
            _selectionMode = SelectionMode.MountedModule;
            _selectedUnitIndex = unitIndex;
            _selectedSocketIndex = socketIndex;
            RefreshCurrent();
        }
        else
        {
            RefreshCurrent();
        }
    }

    private void HandleSpareItemClicked(int spareIndex)
    {
        if (_lastConvoy == null || spareIndex < 0 || spareIndex >= _lastConvoy.SpareParts.Count)
        {
            return;
        }

        if (_selectionMode == SelectionMode.SpareItem && _selectedSpareIndex == spareIndex)
        {
            // 二次点击备件库里的主车零件时直接一键换装！
            if (_lastConvoy.SpareParts[spareIndex].Kind == SpareItemKind.TractorPart)
            {
                ClearSelection();
                OnEquipSpareTractorPartClicked?.Invoke(spareIndex);
                return;
            }

            ClearSelection();
            RefreshCurrent();
            return;
        }

        _selectionMode = SelectionMode.SpareItem;
        _selectedSpareIndex = spareIndex;
        RefreshCurrent();
    }

    // ==================== 预览与文本辅助 ====================

    private SpareItem? GetSelectedSpare(ConvoyController convoy)
    {
        if (_selectionMode == SelectionMode.SpareItem &&
            _selectedSpareIndex >= 0 &&
            _selectedSpareIndex < convoy.SpareParts.Count)
        {
            return convoy.SpareParts[_selectedSpareIndex];
        }
        return null;
    }

    private MountModuleInstance? GetSelectedModule(ConvoyController convoy)
    {
        if (GetSelectedSpare(convoy) is { Kind: SpareItemKind.MountModule } spare)
        {
            return spare.MountModule;
        }
        if (_selectionMode == SelectionMode.MountedModule &&
            _selectedUnitIndex >= 1 && _selectedUnitIndex < convoy.Units.Count &&
            _selectedSocketIndex >= 0 && _selectedSocketIndex < convoy.Units[_selectedUnitIndex].MountedModules.Length)
        {
            return convoy.Units[_selectedUnitIndex].MountedModules[_selectedSocketIndex];
        }
        return null;
    }

    private Texture2D? GetCompositePreview(string chassisKey, string? turretKey, int tier)
    {
        string cacheKey = $"{tier}:comp:{chassisKey}:{turretKey ?? "none"}";
        if (!_previewCache.TryGetValue(cacheKey, out Texture2D? tex) &&
            _library.BuildCompositeVehiclePreview(chassisKey, turretKey, 4, tier) is { } built)
        {
            _previewCache[cacheKey] = built;
            tex = built;
        }
        return tex;
    }

    private Texture2D? GetChassisPreview(string chassisKey, int tier)
    {
        string cacheKey = $"{tier}:ch:{chassisKey}";
        if (!_previewCache.TryGetValue(cacheKey, out Texture2D? tex) &&
            _library.BuildChassisOnlyPreview(chassisKey, 4, tier) is { } built)
        {
            _previewCache[cacheKey] = built;
            tex = built;
        }
        return tex;
    }

    private Texture2D? GetTurretPreview(string turretKey, int tier)
    {
        string cacheKey = $"{tier}:tu:{turretKey}";
        if (!_previewCache.TryGetValue(cacheKey, out Texture2D? tex) &&
            _library.BuildTurretOnlyPreview(turretKey, 4, tier) is { } built)
        {
            _previewCache[cacheKey] = built;
            tex = built;
        }
        return tex;
    }

    private static void AddPreviewFrame(Control parent, Texture2D? texture, float size, Color accentColor, bool dimmed = false)
    {
        PanelContainer frame = PixelUi.AddChildNode(parent, new PanelContainer
        {
            CustomMinimumSize = new Vector2(size + 6f, size + 6f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        frame.AddThemeStyleboxOverride(
            "panel",
            PixelUi.CreateFlatBox(new Color(0.05f, 0.07f, 0.10f, 0.88f), accentColor, 1, 2f, 2f));

        if (texture == null)
        {
            return;
        }

        CenterContainer center = PixelUi.AddChildNode(frame, new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        center.AddChild(new TextureRect
        {
            Texture = texture,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Modulate = dimmed ? new Color(0.4f, 0.4f, 0.45f, 0.4f) : Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    private static string BuildTractorPartMiniStat(TractorPartInstance part)
    {
        float mul = PartScaling.GetTierStatMul(part.Tier);
        return $"{part.Def.AutoWeaponName} {part.Def.AutoBaseDamage * mul:0} · 手炮 {part.Def.ManualDamage * mul:0} · 耗{part.EffectivePowerDraw}⚡";
    }
}
