using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// 波次间隙的车队整备商店界面：提供编队调序、拆解卖车、三合一聚变与商品购买。
/// </summary>
public partial class ShopOverlay : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;

    public event Action<int>? OnBuyOfferClicked;
    public event Action<int>? OnSellCarriageClicked;
    public event Action? OnRerollClicked;
    public event Action? OnNextWaveClicked;
    public event Action<int, int>? OnMoveCarriageClicked;
    public event Action<CarriageType, int>? OnMergeClicked;

    private PixelUi _ui = null!;
    private SpriteAssetLibrary _library = null!;
    private Control _root = null!;

    private Label _waveTitle = null!;
    private Label _waveIntel = null!;
    private Label _scrapLbl = null!;
    private Label _fleetLbl = null!;
    private Label _toastLbl = null!;

    private Button _rerollBtn = null!;
    private Button _nextWaveBtn = null!;
    private HBoxContainer _fusionRow = null!;
    private HBoxContainer _trackRow = null!;
    private HBoxContainer _supplyRow = null!;

    private readonly Dictionary<string, Texture2D> _previewIconCache = new();
    private float _toastTimer;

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
            Color = new Color(0.03f, 0.04f, 0.06f, 0.90f)
        });

        MarginContainer margin = PixelUi.AddChildNode(_root, new MarginContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        });
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 10);

        VBoxContainer mainColumn = PixelUi.AddChildNode(margin, PixelUi.CreateVBox(8));

        BuildHeaderBar(mainColumn);

        _fusionRow = PixelUi.AddChildNode(mainColumn, PixelUi.CreateHBox(8));
        _fusionRow.Visible = false;

        BuildConvoyTrackSection(mainColumn);
        BuildSupplySection(mainColumn);
        BuildToastFooter(mainColumn);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsOpen || @event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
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
        else if (keyEvent.Keycode is >= Key.Key1 and <= Key.Key4)
        {
            int offerIndex = (int)(keyEvent.Keycode - Key.Key1);
            OnBuyOfferClicked?.Invoke(offerIndex);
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
            _toastLbl.Text = "快捷键：[1-4] 购买 · [R] 刷新 · [SPACE] 下一波";
            _toastLbl.AddThemeColorOverride("font_color", PixelUi.TextMuted);
        }
    }

    public void Open(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        _root.Visible = true;
        Refresh(clearedWave, shop, convoy);
    }

    public void Close()
    {
        _root.Visible = false;
    }

    public void ShowToast(string message, Color color)
    {
        _toastLbl.Text = message;
        _toastLbl.AddThemeColorOverride("font_color", color);
        _toastTimer = 2.8f;
    }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        WaveDefinition nextWave = WaveConfig.GetWave(clearedWave + 1);

        _waveTitle.Text = $"第 {clearedWave} 波完成 · 车队装配";
        _waveIntel.Text = $"下波第 {nextWave.WaveNumber} 波  |  刷怪 {nextWave.SpawnRate:0.0}/s · 上限 {nextWave.MaxPopulation} · 持续 {nextWave.WaveDuration:0}s";
        _scrapLbl.Text = convoy.Scrap.ToString();
        _fleetLbl.Text = $"车厢 {convoy.CarriageCount}/{GameConfig.MaxCarriages}";

        _rerollBtn.Text = $"刷新 {shop.CurrentRerollCost} [R]";
        _rerollBtn.Disabled = convoy.Scrap < shop.CurrentRerollCost;
        _nextWaveBtn.Text = $"出击第 {nextWave.WaveNumber} 波 [SPACE]";

        List<MergeCandidate> merges = convoy.GetAvailableMerges();
        RebuildFusionBar(merges);
        RebuildConvoyTrack(convoy, merges);
        RebuildSupplyCards(shop, convoy);
    }

    private void BuildHeaderBar(VBoxContainer parent)
    {
        PixelUi.AddChildNode(
            parent,
            _ui.CreatePanel("panel_armor_main", 28f, 16f, 10f, out VBoxContainer headerBody, separation: 0));
        HBoxContainer topRow = PixelUi.AddChildNode(headerBody, PixelUi.CreateHBox(12));

        VBoxContainer leftColumn = PixelUi.AddChildNode(topRow, PixelUi.CreateVBox(3, expandHorizontal: true));
        HBoxContainer titleRow = PixelUi.AddChildNode(leftColumn, PixelUi.CreateHBox(8));
        titleRow.AddChild(_ui.CreateIcon("icon_convoy", 20f));
        _waveTitle = PixelUi.AddChildNode(titleRow, _ui.CreateLabel("第 1 波完成 · 车队装配", 18, PixelUi.EmberBright));
        _waveIntel = PixelUi.AddChildNode(leftColumn, _ui.CreateLabel("", 12, PixelUi.TextSecondary, usePixelFont: false));

        PanelContainer resourcePod = PixelUi.AddChildNode(
            topRow,
            _ui.CreatePanel("panel_armor_sub", 20f, 12f, 6f, out VBoxContainer resourceBody, separation: 0));
        resourcePod.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        HBoxContainer resourceRow = PixelUi.AddChildNode(resourceBody, PixelUi.CreateHBox(10, BoxContainer.AlignmentMode.Center));
        resourceRow.AddChild(_ui.CreateIcon("icon_scrap", 18f));
        _scrapLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("0", 18, PixelUi.FusionGold, useNumericFont: true));
        _fleetLbl = PixelUi.AddChildNode(resourceRow, _ui.CreateLabel("车厢 0/6", 12, PixelUi.IonBright));

        _rerollBtn = PixelUi.AddChildNode(
            topRow,
            _ui.CreateButton("刷新 25 [R]", UiTone.Ion, "icon_reroll", 13, 12f, 8f, () => OnRerollClicked?.Invoke()));
        _rerollBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        _nextWaveBtn = PixelUi.AddChildNode(
            topRow,
            _ui.CreateButton("出击下波 [SPACE]", UiTone.Ember, "icon_launch", 14, 16f, 8f, () => OnNextWaveClicked?.Invoke()));
        _nextWaveBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
    }

    private void BuildConvoyTrackSection(VBoxContainer parent)
    {
        PixelUi.AddChildNode(
            parent,
            _ui.CreatePanel("panel_armor_sub", 20f, 12f, 10f, out VBoxContainer trackBody, separation: 6));

        HBoxContainer trackHeader = PixelUi.AddChildNode(trackBody, PixelUi.CreateHBox(10));
        trackHeader.AddChild(_ui.CreateLabel("当前车队编组", 13, PixelUi.IonBright));
        trackHeader.AddChild(_ui.CreateLabel(
            "◀/▶ 调整顺序（辅助车强化相邻车厢 · 旋锯放尾位甩尾最强）",
            12,
            PixelUi.TextMuted,
            usePixelFont: false));

        _trackRow = PixelUi.AddChildNode(trackBody, PixelUi.CreateHBox(3, BoxContainer.AlignmentMode.Center));
    }

    private void BuildSupplySection(VBoxContainer parent)
    {
        HBoxContainer supplyHeader = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(10));
        supplyHeader.AddChild(_ui.CreateLabel("补给商店", 13, PixelUi.EmberBright));
        supplyHeader.AddChild(_ui.CreateLabel(
            "点击购买或按 [1-4] 快捷接入（凑齐 3 节同阶车厢可聚变升级）",
            12,
            PixelUi.TextMuted,
            usePixelFont: false));

        _supplyRow = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(10));
        _supplyRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private void BuildToastFooter(VBoxContainer parent)
    {
        PanelContainer footerStrip = PixelUi.AddChildNode(parent, new PanelContainer
        {
            CustomMinimumSize = new Vector2(0f, 26f)
        });
        footerStrip.AddThemeStyleboxOverride(
            "panel",
            PixelUi.CreateFlatBox(new Color(0.06f, 0.08f, 0.11f, 0.92f), PixelUi.ArmorTrim, 1, 10f, 3f));

        _toastLbl = PixelUi.AddChildNode(
            footerStrip,
            _ui.CreateLabel("快捷键：[1-4] 购买 · [R] 刷新 · [SPACE] 下一波", 12, PixelUi.TextSecondary, usePixelFont: false));
    }

    private void RebuildFusionBar(List<MergeCandidate> merges)
    {
        PixelUi.ClearChildren(_fusionRow);
        _fusionRow.Visible = merges.Count > 0;
        if (!_fusionRow.Visible)
        {
            return;
        }

        _fusionRow.AddChild(_ui.CreateIcon("icon_fusion", 18f));
        _fusionRow.AddChild(_ui.CreateLabel("三合一聚变就绪：", 13, PixelUi.FusionGold));

        foreach (MergeCandidate candidate in merges)
        {
            MergeCandidate captured = candidate;
            string fromName = CarriageCatalog.GetCarriage(candidate.Type, candidate.FromTier).DisplayName;
            string toName = CarriageCatalog.GetCarriage(candidate.Type, candidate.ToTier).DisplayName;
            string buttonText = $"{fromName}×3 → {toName} (T{candidate.ToTier})";

            Button mergeBtn = _ui.CreateButton(
                buttonText,
                UiTone.Fusion,
                "icon_fusion",
                12,
                12f,
                5f,
                () => OnMergeClicked?.Invoke(captured.Type, captured.FromTier));
            _fusionRow.AddChild(mergeBtn);
        }
    }

    private void RebuildConvoyTrack(ConvoyController convoy, List<MergeCandidate> merges)
    {
        PixelUi.ClearChildren(_trackRow);

        var mergeSet = new HashSet<(CarriageType, int)>();
        foreach (MergeCandidate candidate in merges)
        {
            mergeSet.Add((candidate.Type, candidate.FromTier));
        }

        int totalSlots = 1 + GameConfig.MaxCarriages;
        for (int i = 0; i < totalSlots; i++)
        {
            if (i > 0)
            {
                bool hasUnitHere = i < convoy.Units.Count;
                bool hasAuraLink = hasUnitHere && (
                    convoy.Units[i - 1].Spec.AuraFireRateBonus > 0f ||
                    convoy.Units[i].Spec.AuraFireRateBonus > 0f);

                string couplerIcon = !hasUnitHere
                    ? "coupler_hitch_empty"
                    : hasAuraLink ? "coupler_hitch_aura" : "coupler_hitch_active";
                _trackRow.AddChild(_ui.CreateIcon(couplerIcon, 16f, 18f));
            }

            if (i >= convoy.Units.Count)
            {
                BuildEmptySlot(i);
            }
            else
            {
                BuildOccupiedSlot(convoy, i, mergeSet);
            }
        }
    }

    private void BuildEmptySlot(int slotIndex)
    {
        PanelContainer slot = PixelUi.AddChildNode(
            _trackRow,
            _ui.CreatePanel("panel_slot_empty", 24f, 8f, 8f, out VBoxContainer body, separation: 6));
        slot.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        slot.CustomMinimumSize = new Vector2(142f, 190f);

        body.Alignment = BoxContainer.AlignmentMode.Center;
        body.AddChild(_ui.CreateLabel($"#{slotIndex + 1}", 11, PixelUi.TextMuted, useNumericFont: true, align: HorizontalAlignment.Center));
        body.AddChild(_ui.CreateLabel("空槽位", 12, PixelUi.TextMuted, usePixelFont: false, align: HorizontalAlignment.Center));
    }

    private void BuildOccupiedSlot(
        ConvoyController convoy,
        int unitIndex,
        HashSet<(CarriageType, int)> mergeSet)
    {
        ConvoyUnit unit = convoy.Units[unitIndex];
        UnitSpec spec = unit.Spec;
        bool canMerge = !unit.IsMainTractor && mergeSet.Contains((unit.CarriageType, unit.Tier));

        string panelTexture = unit.IsMainTractor
            ? "panel_slot_tractor"
            : canMerge ? "panel_slot_fusion" : "panel_slot_active";

        PanelContainer slot = PixelUi.AddChildNode(
            _trackRow,
            _ui.CreatePanel(panelTexture, 24f, 8f, 7f, out VBoxContainer body, separation: 4));
        slot.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        slot.CustomMinimumSize = new Vector2(142f, 190f);

        HBoxContainer topRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(4));
        topRow.AddChild(_ui.CreateLabel($"#{unitIndex + 1}", 11, PixelUi.TextMuted, useNumericFont: true));
        topRow.AddChild(_ui.CreateIcon(PixelUi.GetRoleIconKey(unit.CarriageType, unit.IsMainTractor), 14f));
        topRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        string tierLabel = unit.IsMainTractor ? "CMD" : $"T{unit.Tier}";
        Color tierColor = unit.IsMainTractor ? PixelUi.EmberBright : PixelUi.GetTierColor(unit.Tier);
        topRow.AddChild(_ui.CreateLabel(tierLabel, 11, tierColor, useNumericFont: true));

        AddVehiclePreview(body, spec.AssetKey, 56f, PixelUi.GetRoleColor(unit.CarriageType, unit.IsMainTractor));

        Label nameLabel = PixelUi.AddChildNode(
            body,
            _ui.CreateLabel(spec.DisplayName, 12, PixelUi.TextPrimary, align: HorizontalAlignment.Center));
        nameLabel.ClipText = true;

        (string statusText, Color statusColor) = GetUnitStatusDisplay(unit, unitIndex, convoy.Units.Count, canMerge);
        Label statusLabel = PixelUi.AddChildNode(
            body,
            _ui.CreateLabel(statusText, 11, statusColor, usePixelFont: false, align: HorizontalAlignment.Center));
        statusLabel.ClipText = true;
        statusLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        if (unit.IsMainTractor)
        {
            body.AddChild(_ui.CreateLabel("主车头 · 锁定", 11, PixelUi.EmberBright, align: HorizontalAlignment.Center));
            return;
        }

        HBoxContainer controlsRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(3));

        Button leftBtn = PixelUi.AddChildNode(
            controlsRow,
            _ui.CreateButton("", UiTone.Neutral, "icon_arrow_l", 11, 3f, 2f, () => OnMoveCarriageClicked?.Invoke(unitIndex, -1)));
        leftBtn.CustomMinimumSize = new Vector2(28f, 26f);
        leftBtn.Disabled = unitIndex <= 1;

        Button rightBtn = PixelUi.AddChildNode(
            controlsRow,
            _ui.CreateButton("", UiTone.Neutral, "icon_arrow_r", 11, 3f, 2f, () => OnMoveCarriageClicked?.Invoke(unitIndex, +1)));
        rightBtn.CustomMinimumSize = new Vector2(28f, 26f);
        rightBtn.Disabled = unitIndex >= convoy.Units.Count - 1;

        Button sellBtn = PixelUi.AddChildNode(
            controlsRow,
            _ui.CreateButton($"+{spec.SellPrice}", UiTone.Danger, "icon_dismantle", 11, 4f, 2f, () => OnSellCarriageClicked?.Invoke(unitIndex)));
        sellBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sellBtn.CustomMinimumSize = new Vector2(0f, 26f);
    }

    private void RebuildSupplyCards(ShopModel shop, ConvoyController convoy)
    {
        PixelUi.ClearChildren(_supplyRow);
        for (int i = 0; i < shop.Offers.Length; i++)
        {
            BuildSupplyCard(i, shop.Offers[i], convoy);
        }
    }

    private void BuildSupplyCard(int offerIndex, ShopOffer offer, ConvoyController convoy)
    {
        UnitSpec spec = offer.Spec;
        int ownedCount = convoy.CountCarriages(offer.Type, 1);
        bool isReadyTriple = !offer.Sold && ownedCount == 2;
        bool triggersFullMerge = false;
        bool canBuy = !offer.Sold && convoy.CanBuyCarriage(offer.Type, offer.Price, out triggersFullMerge);
        Color roleColor = PixelUi.GetRoleColor(offer.Type);

        string cardTexture = offer.Sold
            ? "panel_slot_empty"
            : isReadyTriple ? "panel_slot_fusion" : "panel_supply_bay";

        PanelContainer card = PixelUi.AddChildNode(
            _supplyRow,
            _ui.CreatePanel(cardTexture, 24f, 12f, 10f, out VBoxContainer body, separation: 6));
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        HBoxContainer headerRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(6));
        headerRow.AddChild(_ui.CreateLabel($"[{offerIndex + 1}]", 11, PixelUi.TextMuted, useNumericFont: true));
        headerRow.AddChild(_ui.CreateIcon(PixelUi.GetRoleIconKey(offer.Type), 15f));
        headerRow.AddChild(_ui.CreateLabel(spec.RoleTag, 11, roleColor));
        headerRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        string ownedText = offer.Sold ? "已售" : isReadyTriple ? "2/3 聚变!" : $"已有 {ownedCount}";
        Color ownedColor = offer.Sold
            ? PixelUi.TextMuted
            : isReadyTriple ? PixelUi.FusionGold : PixelUi.TextSecondary;
        headerRow.AddChild(_ui.CreateLabel(ownedText, 11, ownedColor));

        HBoxContainer midRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(10));
        AddVehiclePreview(midRow, spec.AssetKey, 66f, offer.Sold ? PixelUi.ArmorTrim : roleColor, offer.Sold);

        VBoxContainer infoCol = PixelUi.AddChildNode(midRow, PixelUi.CreateVBox(4, expandHorizontal: true));
        infoCol.AddChild(_ui.CreateLabel(spec.DisplayName, 14, offer.Sold ? PixelUi.TextMuted : PixelUi.TextPrimary));
        infoCol.AddChild(_ui.CreateLabel($"装甲 {spec.MaxHp:0} · 护盾 {spec.MaxShield:0}", 12, PixelUi.IonBright, usePixelFont: false));
        infoCol.AddChild(_ui.CreateLabel($"武装：{spec.WeaponName}", 12, PixelUi.TextSecondary, usePixelFont: false));

        Label summaryLabel = PixelUi.AddChildNode(
            body,
            _ui.CreateLabel(spec.Summary, 12, offer.Sold ? PixelUi.TextMuted : PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        summaryLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        bool isConvoyFull = convoy.CarriageCount >= GameConfig.MaxCarriages;
        string buttonCaption;
        if (offer.Sold)
        {
            buttonCaption = "已装入车队";
        }
        else if (triggersFullMerge)
        {
            buttonCaption = $"直合升级 {offer.Price}";
        }
        else if (isConvoyFull)
        {
            buttonCaption = $"槽位已满 ({offer.Price})";
        }
        else
        {
            buttonCaption = $"购买接入 {offer.Price}";
        }

        UiTone buttonTone;
        if (offer.Sold)
        {
            buttonTone = UiTone.Neutral;
        }
        else if (triggersFullMerge || isReadyTriple)
        {
            buttonTone = UiTone.Fusion;
        }
        else if (isConvoyFull)
        {
            buttonTone = UiTone.Neutral;
        }
        else
        {
            buttonTone = UiTone.Ion;
        }

        string? buttonIcon = offer.Sold
            ? null
            : triggersFullMerge ? "icon_fusion" : "icon_scrap";

        Button buyButton = PixelUi.AddChildNode(
            body,
            _ui.CreateButton(buttonCaption, buttonTone, buttonIcon, 13, 10f, 7f, () => OnBuyOfferClicked?.Invoke(offerIndex)));
        buyButton.Disabled = !canBuy;
    }

    private void AddVehiclePreview(Control parent, string assetKey, float size, Color accentColor, bool dimmed = false)
    {
        PanelContainer frame = PixelUi.AddChildNode(parent, new PanelContainer
        {
            CustomMinimumSize = new Vector2(size + 8f, size + 8f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        frame.AddThemeStyleboxOverride(
            "panel",
            PixelUi.CreateFlatBox(new Color(0.05f, 0.07f, 0.10f, 0.85f), accentColor, 1, 2f, 2f));

        if (!_previewIconCache.TryGetValue(assetKey, out Texture2D? previewTexture))
        {
            if (_library.BuildVehiclePreviewIcon(assetKey, 4) is { } built)
            {
                _previewIconCache[assetKey] = built;
                previewTexture = built;
            }
        }

        if (previewTexture == null)
        {
            return;
        }

        CenterContainer center = PixelUi.AddChildNode(frame, new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        });

        center.AddChild(new TextureRect
        {
            Texture = previewTexture,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Modulate = dimmed ? new Color(0.4f, 0.4f, 0.45f, 0.4f) : Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    private static (string Text, Color Color) GetUnitStatusDisplay(
        ConvoyUnit unit,
        int unitIndex,
        int totalUnits,
        bool canMerge)
    {
        if (unit.IsMainTractor)
        {
            return ("重装牵引主车头", PixelUi.EmberBright);
        }

        if (canMerge)
        {
            return ("可三合一聚变!", PixelUi.FusionGold);
        }

        if (unit.BuffFireRateMul > 1.01f)
        {
            int bonusPercent = Mathf.RoundToInt((unit.BuffFireRateMul - 1f) * 100f);
            string elementTag = unit.BuffElementLevel >= 2
                ? "+雷"
                : unit.BuffElementLevel == 1 ? "+火" : "";
            return ($"光环射速+{bonusPercent}%{elementTag}", PixelUi.AuraMint);
        }

        if (unit.CarriageType == CarriageType.Sup)
        {
            return ("强化前后相邻车厢", PixelUi.AuraMint);
        }

        if (unit.CarriageType == CarriageType.Saw && unitIndex == totalUnits - 1)
        {
            return ("尾位甩尾威力最大", PixelUi.EmberBright);
        }

        return ($"装甲 {unit.Spec.MaxHp:0} · {unit.Spec.RoleTag}", PixelUi.TextSecondary);
    }
}
