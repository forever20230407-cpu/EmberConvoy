using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

public partial class ShopOverlay : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;
    public event Action<int>? OnBuyOfferClicked, OnSellCarriageClicked;
    public event Action? OnRerollClicked, OnNextWaveClicked;
    public event Action<int, int>? OnMoveCarriageClicked;
    public event Action<CarriageType, int>? OnMergeClicked;

    private PixelUi _ui = null!;
    private SpriteAssetLibrary _lib = null!;
    private Control _root = null!;
    private Label _waveTitle = null!, _waveIntel = null!, _scrapLbl = null!, _fleetLbl = null!, _toastLbl = null!;
    private Button _rerollBtn = null!, _nextWaveBtn = null!;
    private HBoxContainer _fusionRow = null!, _trackRow = null!, _supplyRow = null!;
    private readonly Dictionary<string, Texture2D> _iconCache = new();
    private float _toastTimer;

    public void Initialize(PixelUi ui, SpriteAssetLibrary lib)
    {
        _ui = ui; _lib = lib; Layer = 25; ProcessMode = ProcessModeEnum.Always;
        _root = PixelUi.Add(this, ui.Root("ShopRoot"));
        _root.AddChild(new ColorRect { AnchorRight = 1f, AnchorBottom = 1f, Color = new(0.03f, 0.04f, 0.06f, 0.90f) });

        var margin = PixelUi.Add(_root, new MarginContainer { AnchorRight = 1f, AnchorBottom = 1f });
        margin.AddThemeConstantOverride("margin_left", 16); margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_top", 12); margin.AddThemeConstantOverride("margin_bottom", 10);
        var main = PixelUi.Add(margin, PixelUi.VBox(8));

        PixelUi.Add(main, ui.Panel("panel_armor_main", 28f, 16f, 10f, out var barBody, 0));
        var topRow = PixelUi.Add(barBody, PixelUi.HBox(12));
        var leftCol = PixelUi.Add(topRow, PixelUi.VBox(3, true));
        var titleRow = PixelUi.Add(leftCol, PixelUi.HBox(8));
        titleRow.AddChild(ui.Icon("icon_convoy", 20f));
        _waveTitle = PixelUi.Add(titleRow, ui.Lbl("第 1 波完成 · 车队装配", 18, PixelUi.EmberBright));
        _waveIntel = PixelUi.Add(leftCol, ui.Lbl("", 12, PixelUi.TextSecondary, false));

        PixelUi.Add(topRow, ui.Panel("panel_armor_sub", 20f, 12f, 6f, out var mb, 0)).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var mRow = PixelUi.Add(mb, PixelUi.HBox(10, BoxContainer.AlignmentMode.Center));
        mRow.AddChild(ui.Icon("icon_scrap", 18f));
        _scrapLbl = PixelUi.Add(mRow, ui.Lbl("0", 18, PixelUi.FusionGold, numeric: true));
        _fleetLbl = PixelUi.Add(mRow, ui.Lbl("车厢 0/6", 12, PixelUi.IonBright));

        (_rerollBtn = PixelUi.Add(topRow, ui.Btn("刷新 25 [R]", UiTone.Ion, "icon_reroll", 13, 12f, 8f, () => OnRerollClicked?.Invoke()))).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        (_nextWaveBtn = PixelUi.Add(topRow, ui.Btn("出击下波 [SPACE]", UiTone.Ember, "icon_launch", 14, 16f, 8f, () => OnNextWaveClicked?.Invoke()))).SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

        (_fusionRow = PixelUi.Add(main, PixelUi.HBox(8))).Visible = false;

        PixelUi.Add(main, ui.Panel("panel_armor_sub", 20f, 12f, 10f, out var tb, 6));
        var trackHdr = PixelUi.Add(tb, PixelUi.HBox(10));
        trackHdr.AddChild(ui.Lbl("当前车队编组", 13, PixelUi.IonBright));
        trackHdr.AddChild(ui.Lbl("◀/▶ 调整顺序（辅助车强化相邻车厢 · 旋锯放尾位甩尾最强）", 12, PixelUi.TextMuted, false));
        _trackRow = PixelUi.Add(tb, PixelUi.HBox(3, BoxContainer.AlignmentMode.Center));

        var supHdr = PixelUi.Add(main, PixelUi.HBox(10));
        supHdr.AddChild(ui.Lbl("补给商店", 13, PixelUi.EmberBright));
        supHdr.AddChild(ui.Lbl("点击购买或按 [1-4] 快捷接入（凑齐 3 节同阶车厢可聚变升级）", 12, PixelUi.TextMuted, false));
        (_supplyRow = PixelUi.Add(main, PixelUi.HBox(10))).SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        var strip = PixelUi.Add(main, new PanelContainer { CustomMinimumSize = new(0f, 26f) });
        strip.AddThemeStyleboxOverride("panel", PixelUi.FlatBox(new(0.06f, 0.08f, 0.11f, 0.92f), PixelUi.ArmorTrim, 1, 10f, 3f));
        _toastLbl = PixelUi.Add(strip, ui.Lbl("快捷键：[1-4] 购买 · [R] 刷新 · [SPACE] 下一波", 12, PixelUi.TextSecondary, false));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsOpen || @event is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.R) { OnRerollClicked?.Invoke(); GetViewport().SetInputAsHandled(); }
        else if (k.Keycode == Key.Space) { OnNextWaveClicked?.Invoke(); GetViewport().SetInputAsHandled(); }
        else if (k.Keycode is >= Key.Key1 and <= Key.Key4) { OnBuyOfferClicked?.Invoke((int)(k.Keycode - Key.Key1)); GetViewport().SetInputAsHandled(); }
    }

    public override void _Process(double delta)
    {
        if (_toastTimer > 0f && (_toastTimer -= (float)delta) <= 0f)
        {
            _toastLbl.Text = "快捷键：[1-4] 购买 · [R] 刷新 · [SPACE] 下一波";
            _toastLbl.AddThemeColorOverride("font_color", PixelUi.TextMuted);
        }
    }

    public void Open(int clearedWave, ShopModel shop, ConvoyController convoy) { _root.Visible = true; Refresh(clearedWave, shop, convoy); }
    public void Close() => _root.Visible = false;
    public void ShowToast(string msg, Color color) { _toastLbl.Text = msg; _toastLbl.AddThemeColorOverride("font_color", color); _toastTimer = 2.8f; }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        var nw = WaveConfig.GetWave(clearedWave + 1);
        _waveTitle.Text = $"第 {clearedWave} 波完成 · 车队装配";
        _waveIntel.Text = $"下波第 {nw.WaveNumber} 波  |  刷怪 {nw.SpawnRate:0.0}/s · 上限 {nw.MaxPopulation} · 持续 {nw.WaveDuration:0}s";
        _scrapLbl.Text = convoy.Scrap.ToString();
        _fleetLbl.Text = $"车厢 {convoy.CarriageCount}/{GameConfig.MaxCarriages}";
        _rerollBtn.Text = $"刷新 {shop.CurrentRerollCost} [R]"; _rerollBtn.Disabled = convoy.Scrap < shop.CurrentRerollCost;
        _nextWaveBtn.Text = $"出击第 {nw.WaveNumber} 波 [SPACE]";

        var merges = convoy.GetAvailableMerges();
        RebuildFusionBar(merges);
        RebuildConvoyTrack(convoy, merges);
        RebuildSupplyCards(shop, convoy);
    }

    private void RebuildFusionBar(List<MergeCandidate> merges)
    {
        PixelUi.ClearChildren(_fusionRow);
        if (!(_fusionRow.Visible = merges.Count > 0)) return;
        _fusionRow.AddChild(_ui.Icon("icon_fusion", 18f));
        _fusionRow.AddChild(_ui.Lbl("三合一聚变就绪：", 13, PixelUi.FusionGold));
        foreach (var m in merges)
        {
            var cap = m;
            string txt = $"{CarriageCatalog.GetCarriage(m.Type, m.FromTier).DisplayName}×3 → {CarriageCatalog.GetCarriage(m.Type, m.ToTier).DisplayName} (T{m.ToTier})";
            _fusionRow.AddChild(_ui.Btn(txt, UiTone.Fusion, "icon_fusion", 12, 12f, 5f, () => OnMergeClicked?.Invoke(cap.Type, cap.FromTier)));
        }
    }

    private void RebuildConvoyTrack(ConvoyController convoy, List<MergeCandidate> merges)
    {
        PixelUi.ClearChildren(_trackRow);
        var mergeSet = new HashSet<(CarriageType, int)>();
        foreach (var m in merges) mergeSet.Add((m.Type, m.FromTier));

        for (int i = 0; i < 1 + GameConfig.MaxCarriages; i++)
        {
            if (i > 0)
            {
                bool present = i < convoy.Units.Count;
                bool aura = present && (convoy.Units[i - 1].Spec.AuraFireRateBonus > 0f || convoy.Units[i].Spec.AuraFireRateBonus > 0f);
                _trackRow.AddChild(_ui.Icon(!present ? "coupler_hitch_empty" : aura ? "coupler_hitch_aura" : "coupler_hitch_active", 16f, 18f));
            }

            int idx = i;
            if (i >= convoy.Units.Count)
            {
                var empty = PixelUi.Add(_trackRow, _ui.Panel("panel_slot_empty", 24f, 8f, 8f, out var ev, 6));
                empty.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; empty.CustomMinimumSize = new(142f, 190f);
                ev.Alignment = BoxContainer.AlignmentMode.Center;
                ev.AddChild(_ui.Lbl($"#{i + 1}", 11, PixelUi.TextMuted, numeric: true, align: HorizontalAlignment.Center));
                ev.AddChild(_ui.Lbl("空槽位", 12, PixelUi.TextMuted, false, align: HorizontalAlignment.Center));
                continue;
            }

            var u = convoy.Units[i]; var spec = u.Spec;
            bool canMerge = !u.IsMainTractor && mergeSet.Contains((u.CarriageType, u.Tier));
            var slot = PixelUi.Add(_trackRow, _ui.Panel(u.IsMainTractor ? "panel_slot_tractor" : canMerge ? "panel_slot_fusion" : "panel_slot_active", 24f, 8f, 7f, out var vb, 4));
            slot.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; slot.CustomMinimumSize = new(142f, 190f);

            var top = PixelUi.Add(vb, PixelUi.HBox(4));
            top.AddChild(_ui.Lbl($"#{i + 1}", 11, PixelUi.TextMuted, numeric: true));
            top.AddChild(_ui.Icon(PixelUi.RoleIconKey(u.CarriageType, u.IsMainTractor), 14f));
            top.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            top.AddChild(_ui.Lbl(u.IsMainTractor ? "CMD" : $"T{u.Tier}", 11, u.IsMainTractor ? PixelUi.EmberBright : PixelUi.TierColor(u.Tier), numeric: true));

            AddVehiclePreview(vb, spec.AssetKey, 56f, PixelUi.RoleColor(u.CarriageType, u.IsMainTractor));
            PixelUi.Add(vb, _ui.Lbl(spec.DisplayName, 12, PixelUi.TextPrimary, align: HorizontalAlignment.Center)).ClipText = true;
            var (stText, stCol) = UnitStatus(u, i, convoy.Units.Count, canMerge);
            var stLbl = PixelUi.Add(vb, _ui.Lbl(stText, 11, stCol, false, align: HorizontalAlignment.Center));
            stLbl.ClipText = true; stLbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            if (u.IsMainTractor) { vb.AddChild(_ui.Lbl("主车头 · 锁定", 11, PixelUi.EmberBright, align: HorizontalAlignment.Center)); continue; }

            var ctrls = PixelUi.Add(vb, PixelUi.HBox(3));
            var lBtn = PixelUi.Add(ctrls, _ui.Btn("", UiTone.Neutral, "icon_arrow_l", 11, 3f, 2f, () => OnMoveCarriageClicked?.Invoke(idx, -1)));
            lBtn.CustomMinimumSize = new(28f, 26f); lBtn.Disabled = idx <= 1;
            var rBtn = PixelUi.Add(ctrls, _ui.Btn("", UiTone.Neutral, "icon_arrow_r", 11, 3f, 2f, () => OnMoveCarriageClicked?.Invoke(idx, +1)));
            rBtn.CustomMinimumSize = new(28f, 26f); rBtn.Disabled = idx >= convoy.Units.Count - 1;
            var sell = PixelUi.Add(ctrls, _ui.Btn($"+{spec.SellPrice}", UiTone.Danger, "icon_dismantle", 11, 4f, 2f, () => OnSellCarriageClicked?.Invoke(idx)));
            sell.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; sell.CustomMinimumSize = new(0f, 26f);
        }
    }

    private void RebuildSupplyCards(ShopModel shop, ConvoyController convoy)
    {
        PixelUi.ClearChildren(_supplyRow);
        for (int i = 0; i < shop.Offers.Length; i++)
        {
            int offerIdx = i; var offer = shop.Offers[i]; var spec = offer.Spec;
            int owned = convoy.CountCarriages(offer.Type, 1);
            bool readyTriple = !offer.Sold && owned == 2, fullMerge = false;
            bool canBuy = !offer.Sold && convoy.CanBuyCarriage(offer.Type, offer.Price, out fullMerge);
            Color roleCol = PixelUi.RoleColor(offer.Type);

            PixelUi.Add(_supplyRow, _ui.Panel(offer.Sold ? "panel_slot_empty" : readyTriple ? "panel_slot_fusion" : "panel_supply_bay", 24f, 12f, 10f, out var vb, 6)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var hdr = PixelUi.Add(vb, PixelUi.HBox(6));
            hdr.AddChild(_ui.Lbl($"[{i + 1}]", 11, PixelUi.TextMuted, numeric: true));
            hdr.AddChild(_ui.Icon(PixelUi.RoleIconKey(offer.Type), 15f));
            hdr.AddChild(_ui.Lbl(spec.RoleTag, 11, roleCol));
            hdr.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            hdr.AddChild(_ui.Lbl(offer.Sold ? "已售" : readyTriple ? "2/3 聚变!" : $"已有 {owned}", 11, offer.Sold ? PixelUi.TextMuted : readyTriple ? PixelUi.FusionGold : PixelUi.TextSecondary));

            var mid = PixelUi.Add(vb, PixelUi.HBox(10));
            AddVehiclePreview(mid, spec.AssetKey, 66f, offer.Sold ? PixelUi.ArmorTrim : roleCol, offer.Sold);
            var info = PixelUi.Add(mid, PixelUi.VBox(4, true));
            info.AddChild(_ui.Lbl(spec.DisplayName, 14, offer.Sold ? PixelUi.TextMuted : PixelUi.TextPrimary));
            info.AddChild(_ui.Lbl($"装甲 {spec.MaxHp:0} · 护盾 {spec.MaxShield:0}", 12, PixelUi.IonBright, false));
            info.AddChild(_ui.Lbl($"武装：{spec.WeaponName}", 12, PixelUi.TextSecondary, false));

            PixelUi.Add(vb, _ui.Lbl(spec.Summary, 12, offer.Sold ? PixelUi.TextMuted : PixelUi.TextSecondary, false, wrap: true)).SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            bool full = convoy.CarriageCount >= GameConfig.MaxCarriages;
            string cap = offer.Sold ? "已装入车队" : fullMerge ? $"直合升级 {offer.Price}" : full ? $"槽位已满 ({offer.Price})" : $"购买接入 {offer.Price}";
            var tone = offer.Sold ? UiTone.Neutral : (fullMerge || readyTriple) ? UiTone.Fusion : full ? UiTone.Neutral : UiTone.Ion;
            PixelUi.Add(vb, _ui.Btn(cap, tone, offer.Sold ? null : fullMerge ? "icon_fusion" : "icon_scrap", 13, 10f, 7f, () => OnBuyOfferClicked?.Invoke(offerIdx))).Disabled = !canBuy;
        }
    }

    private void AddVehiclePreview(Control parent, string key, float size, Color accent, bool dimmed = false)
    {
        var box = PixelUi.Add(parent, new PanelContainer { CustomMinimumSize = new(size + 8f, size + 8f), MouseFilter = Control.MouseFilterEnum.Ignore });
        box.AddThemeStyleboxOverride("panel", PixelUi.FlatBox(new(0.05f, 0.07f, 0.10f, 0.85f), accent, 1, 2f, 2f));
        if (!_iconCache.TryGetValue(key, out var tex) && _lib.BuildVehiclePreviewIcon(key, 4) is { } built) _iconCache[key] = tex = built;
        if (tex == null) return;
        PixelUi.Add(box, new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore }).AddChild(new TextureRect
        {
            Texture = tex, CustomMinimumSize = new(size, size), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Modulate = dimmed ? new(0.4f, 0.4f, 0.45f, 0.4f) : Colors.White, MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    private static (string, Color) UnitStatus(ConvoyUnit u, int idx, int total, bool canMerge) =>
        u.IsMainTractor ? ("重装牵引主车头", PixelUi.EmberBright) :
        canMerge ? ("可三合一聚变!", PixelUi.FusionGold) :
        u.BuffFireRateMul > 1.01f ? ($"光环射速+{Mathf.RoundToInt((u.BuffFireRateMul - 1f) * 100f)}%{(u.BuffElementLevel >= 2 ? "+雷" : u.BuffElementLevel == 1 ? "+火" : "")}", PixelUi.AuraMint) :
        u.CarriageType == CarriageType.Sup ? ("强化前后相邻车厢", PixelUi.AuraMint) :
        u.CarriageType == CarriageType.Saw && idx == total - 1 ? ("尾位甩尾威力最大", PixelUi.EmberBright) :
        ($"装甲 {u.Spec.MaxHp:0} · {u.Spec.RoleTag}", PixelUi.TextSecondary);
}
