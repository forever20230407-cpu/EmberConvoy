using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// Wave-End Carriage Shop UI strictly focused on V1's 5 core functions:
/// 1) Buy carriage (4 carriage offers, no passive/perk clutter)
/// 2) Sell carriage (refund Scrap)
/// 3) Reroll shop offers
/// 4) Reorder carriages (◀ / ▶ while Main Tractor #1 stays locked)
/// 5) 3-in-1 Merge upgrade (3 identical carriages of same tier -> next tier)
/// </summary>
public partial class ShopOverlay : CanvasLayer
{
    public bool IsOpen => _root != null && _root.Visible;

    public event Action<int>? OnBuyOfferClicked;
    public event Action<int>? OnSellCarriageClicked;
    public event Action? OnRerollClicked;
    public event Action<int, int>? OnMoveCarriageClicked;
    public event Action<CarriageType, int>? OnMergeClicked;
    public event Action? OnNextWaveClicked;

    private Control _root = null!;
    private Label _headerTitle = null!;
    private Label _scrapLabel = null!;
    private Label _fleetCountLabel = null!;
    private Label _nextWavePreviewLabel = null!;
    private Button _rerollBtn = null!;
    private Button _nextWaveBtn = null!;

    private HBoxContainer _offerRow = null!;
    private PanelContainer _mergePanel = null!;
    private HBoxContainer _mergeRow = null!;
    private HBoxContainer _convoyRow = null!;

    private Label _toastLabel = null!;
    private float _toastTimer;

    private readonly Dictionary<string, Texture2D> _iconCache = new();
    private SpriteAssetLibrary _lib = null!;

    public void Initialize(Font font, SpriteAssetLibrary lib)
    {
        _lib = lib;
        Layer = 25;
        ProcessMode = ProcessModeEnum.Always;

        _root = new Control
        {
            Name = "ShopRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Theme = UiFactory.CreateTheme(font, 14),
            Visible = false
        };
        AddChild(_root);

        var backdrop = new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.03f, 0.04f, 0.84f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _root.AddChild(backdrop);

        var center = new CenterContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        _root.AddChild(center);

        var mainPanel = UiFactory.CreatePanel(
            new Color(0.10f, 0.10f, 0.12f, 0.97f),
            new Color(0.90f, 0.62f, 0.24f, 0.88f),
            10, 2, 18, 14);
        mainPanel.CustomMinimumSize = new Vector2(1140f, 650f);
        center.AddChild(mainPanel);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 10);
        mainPanel.AddChild(rootVBox);

        // =====================================================================
        // 1. HEADER BAR: Title, Scrap, Fleet Cap, Reroll, Next Wave
        // =====================================================================
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 12);
        rootVBox.AddChild(headerRow);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 2);
        headerRow.AddChild(titleCol);

        _headerTitle = new Label
        {
            Text = "第 1 波完成 · 车厢整备商店",
            Modulate = new Color(1.0f, 0.88f, 0.56f)
        };
        _headerTitle.AddThemeFontSizeOverride("font_size", 21);
        titleCol.AddChild(_headerTitle);

        _nextWavePreviewLabel = new Label
        {
            Text = "下一波：第 2 波 (生成速率 2.4/秒 · 场上上限 36 · 持续 32s)",
            Modulate = new Color(0.76f, 0.82f, 0.88f)
        };
        _nextWavePreviewLabel.AddThemeFontSizeOverride("font_size", 12);
        titleCol.AddChild(_nextWavePreviewLabel);

        var statsBox = UiFactory.CreatePanel(
            new Color(0.14f, 0.13f, 0.12f, 0.96f),
            new Color(0.96f, 0.74f, 0.26f, 0.72f),
            6, 1, 14, 6);
        headerRow.AddChild(statsBox);

        var statsHBox = new HBoxContainer();
        statsHBox.AddThemeConstantOverride("separation", 16);
        statsBox.AddChild(statsHBox);

        _scrapLabel = new Label
        {
            Text = "⚙ 废铁: 0",
            Modulate = new Color(1.0f, 0.88f, 0.36f)
        };
        _scrapLabel.AddThemeFontSizeOverride("font_size", 18);
        statsHBox.AddChild(_scrapLabel);

        _fleetCountLabel = new Label
        {
            Text = "车厢: 0 / 6",
            Modulate = new Color(0.78f, 0.94f, 0.88f)
        };
        _fleetCountLabel.AddThemeFontSizeOverride("font_size", 16);
        statsHBox.AddChild(_fleetCountLabel);

        _rerollBtn = UiFactory.CreateStyledButton(
            "🔄 刷新商店 (⚙ 5)",
            new Color(0.18f, 0.26f, 0.34f),
            new Color(0.45f, 0.74f, 0.96f),
            new Color(0.92f, 0.97f, 1.0f),
            14, 14, 8);
        _rerollBtn.Pressed += () => OnRerollClicked?.Invoke();
        headerRow.AddChild(_rerollBtn);

        _nextWaveBtn = UiFactory.CreateStyledButton(
            "▶ 开始第 2 波",
            new Color(0.20f, 0.44f, 0.24f),
            new Color(0.46f, 0.92f, 0.54f),
            Colors.White,
            15, 18, 8);
        _nextWaveBtn.Pressed += () => OnNextWaveClicked?.Invoke();
        headerRow.AddChild(_nextWaveBtn);

        // =====================================================================
        // 2. SHOP SHELF: 4 Carriage Offer Cards (BUY)
        // =====================================================================
        var shelfHeader = new Label
        {
            Text = "🛒 车厢货架（仅售 1 星车厢 · 凑齐 3 节同款同星即可三合一升阶）",
            Modulate = new Color(0.86f, 0.88f, 0.92f)
        };
        shelfHeader.AddThemeFontSizeOverride("font_size", 13);
        rootVBox.AddChild(shelfHeader);

        _offerRow = new HBoxContainer();
        _offerRow.AddThemeConstantOverride("separation", 12);
        _offerRow.CustomMinimumSize = new Vector2(0f, 224f);
        rootVBox.AddChild(_offerRow);

        // =====================================================================
        // 3. 3-IN-1 MERGE UPGRADE BAR (MERGE)
        // =====================================================================
        _mergePanel = UiFactory.CreatePanel(
            new Color(0.14f, 0.13f, 0.11f, 0.94f),
            new Color(0.45f, 0.42f, 0.34f, 0.72f),
            6, 1, 12, 8);
        rootVBox.AddChild(_mergePanel);

        _mergeRow = new HBoxContainer();
        _mergeRow.AddThemeConstantOverride("separation", 10);
        _mergePanel.AddChild(_mergeRow);

        // =====================================================================
        // 4. CONVOY ROSTER STRIP (REORDER & SELL)
        // =====================================================================
        var rosterHeader = new Label
        {
            Text = "🚂 当前车队编组（#1 主车头锁定最前 · 可用 ◀/▶ 调整车厢顺序，辅助厢强化前后邻厢，旋锯厢放车尾甩尾最强）",
            Modulate = new Color(0.86f, 0.88f, 0.92f)
        };
        rosterHeader.AddThemeFontSizeOverride("font_size", 13);
        rootVBox.AddChild(rosterHeader);

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0f, 226f),
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rootVBox.AddChild(scroll);

        _convoyRow = new HBoxContainer();
        _convoyRow.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_convoyRow);

        // =====================================================================
        // 5. TOAST FEEDBACK FOOTER
        // =====================================================================
        _toastLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0f, 20f)
        };
        _toastLabel.AddThemeFontSizeOverride("font_size", 13);
        rootVBox.AddChild(_toastLabel);
    }

    public override void _Process(double delta)
    {
        if (_toastTimer > 0f)
        {
            _toastTimer -= (float)delta;
            if (_toastTimer <= 0f && _toastLabel != null)
            {
                _toastLabel.Text = "";
            }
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

    public void ShowToast(string msg, Color color)
    {
        _toastLabel.Text = msg;
        _toastLabel.Modulate = color;
        _toastTimer = 2.6f;
    }

    public void Refresh(int clearedWave, ShopModel shop, ConvoyController convoy)
    {
        int nextWaveNum = clearedWave + 1;
        var nextWave = WaveConfig.GetWave(nextWaveNum);

        _headerTitle.Text = $"第 {clearedWave} 波完成 · 车厢整备商店";
        _nextWavePreviewLabel.Text = $"下一波：第 {nextWave.WaveNumber} 波  |  生成速率 {nextWave.SpawnRate:0.0}/秒  ·  场上上限 {nextWave.MaxPopulation}  ·  持续 {nextWave.WaveDuration:0}s";
        _scrapLabel.Text = $"⚙ 废铁: {convoy.Scrap}";
        _fleetCountLabel.Text = $"车厢: {convoy.CarriageCount} / {GameConfig.MaxCarriages}";

        int rerollCost = shop.CurrentRerollCost;
        _rerollBtn.Text = $"🔄 刷新商店 (⚙ {rerollCost})";
        _rerollBtn.Disabled = convoy.Scrap < rerollCost;
        _nextWaveBtn.Text = $"▶ 开始第 {nextWaveNum} 波";

        var merges = convoy.GetAvailableMerges();
        RebuildOffers(shop, convoy);
        RebuildMergeBar(merges);
        RebuildConvoyStrip(convoy, merges);
    }

    private void RebuildOffers(ShopModel shop, ConvoyController convoy)
    {
        ClearChildren(_offerRow);

        for (int i = 0; i < shop.Offers.Length; i++)
        {
            int slotIndex = i;
            var offer = shop.Offers[i];
            var spec = offer.Spec;
            int ownedT1 = convoy.CountCarriages(offer.Type, 1);
            bool readyToCompleteTriple = !offer.Sold && ownedT1 == 2;

            Color borderCol = offer.Sold
                ? new Color(0.28f, 0.28f, 0.30f, 0.6f)
                : readyToCompleteTriple
                    ? new Color(1.0f, 0.84f, 0.26f, 0.96f)
                    : spec.AccentColor.Darkened(0.15f);

            var card = UiFactory.CreatePanel(
                offer.Sold ? new Color(0.10f, 0.10f, 0.11f, 0.65f) : new Color(0.14f, 0.14f, 0.16f, 0.96f),
                borderCol,
                8, readyToCompleteTriple ? 2 : 1, 10, 8);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _offerRow.AddChild(card);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 5);
            card.AddChild(vbox);

            // Top badge row
            var topRow = new HBoxContainer();
            vbox.AddChild(topRow);

            var roleBadge = new Label
            {
                Text = $"[{spec.RoleTag}] ★",
                Modulate = spec.AccentColor,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            roleBadge.AddThemeFontSizeOverride("font_size", 12);
            topRow.AddChild(roleBadge);

            string ownedText = readyToCompleteTriple ? "2/3 可三合一!" : $"已有 {ownedT1}";
            var ownedLbl = new Label
            {
                Text = ownedText,
                Modulate = readyToCompleteTriple ? new Color(1.0f, 0.88f, 0.32f) : new Color(0.68f, 0.72f, 0.76f)
            };
            ownedLbl.AddThemeFontSizeOverride("font_size", 11);
            topRow.AddChild(ownedLbl);

            // Sprite preview + title
            var previewCenter = new CenterContainer { CustomMinimumSize = new Vector2(0f, 64f) };
            vbox.AddChild(previewCenter);

            var iconTex = GetOrBuildIcon(spec.AssetKey);
            if (iconTex != null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    CustomMinimumSize = new Vector2(64f, 64f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    Modulate = offer.Sold ? new Color(0.5f, 0.5f, 0.5f, 0.5f) : Colors.White
                };
                previewCenter.AddChild(tr);
            }

            var nameLbl = new Label
            {
                Text = spec.DisplayName,
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = offer.Sold ? new Color(0.55f, 0.55f, 0.58f) : Colors.White
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 14);
            vbox.AddChild(nameLbl);

            var descLbl = new Label
            {
                Text = $"血量 {spec.MaxHp:0} · 武器 {spec.WeaponName}\n{spec.Summary}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0f, 48f),
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                Modulate = new Color(0.78f, 0.80f, 0.84f)
            };
            descLbl.AddThemeFontSizeOverride("font_size", 11);
            vbox.AddChild(descLbl);

            bool fullMerge = false;
            bool canBuy = !offer.Sold && convoy.CanBuyCarriage(offer.Type, offer.Price, out fullMerge);
            string btnText;
            if (offer.Sold)
            {
                btnText = "已售出";
            }
            else if (fullMerge)
            {
                btnText = $"✨ 满编直合 (⚙ {offer.Price})";
            }
            else if (convoy.CarriageCount >= GameConfig.MaxCarriages)
            {
                btnText = $"车厢已满 (⚙ {offer.Price})";
            }
            else
            {
                btnText = $"购买 (⚙ {offer.Price})";
            }

            var buyBtn = UiFactory.CreateStyledButton(
                btnText,
                readyToCompleteTriple ? new Color(0.46f, 0.34f, 0.10f) : new Color(0.18f, 0.34f, 0.22f),
                readyToCompleteTriple ? new Color(1.0f, 0.84f, 0.28f) : new Color(0.44f, 0.88f, 0.52f),
                Colors.White,
                13, 8, 6);
            buyBtn.Disabled = !canBuy;
            buyBtn.Pressed += () => OnBuyOfferClicked?.Invoke(slotIndex);
            vbox.AddChild(buyBtn);
        }
    }

    private void RebuildMergeBar(List<MergeCandidate> merges)
    {
        ClearChildren(_mergeRow);

        bool hasMerge = merges.Count > 0;
        _mergePanel.AddThemeStyleboxOverride(
            "panel",
            UiFactory.MakeBox(
                hasMerge ? new Color(0.24f, 0.19f, 0.08f, 0.96f) : new Color(0.12f, 0.12f, 0.14f, 0.90f),
                hasMerge ? new Color(1.0f, 0.82f, 0.26f, 0.96f) : new Color(0.32f, 0.32f, 0.36f, 0.70f),
                6, hasMerge ? 2 : 1, 12, 7));

        if (!hasMerge)
        {
            var idle = new Label
            {
                Text = "✨ 三合一升级：集齐 3 节同类型且同星级的车厢后，可在此一键合体升阶（★ → ★★ → ★★★）并腾出 2 个车位",
                Modulate = new Color(0.68f, 0.70f, 0.74f)
            };
            idle.AddThemeFontSizeOverride("font_size", 12);
            _mergeRow.AddChild(idle);
            return;
        }

        var title = new Label
        {
            Text = "✨ 可执行三合一升级：",
            Modulate = new Color(1.0f, 0.90f, 0.42f),
            VerticalAlignment = VerticalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 14);
        _mergeRow.AddChild(title);

        for (int i = 0; i < merges.Count; i++)
        {
            var m = merges[i];
            var fromSpec = CarriageCatalog.GetCarriage(m.Type, m.FromTier);
            var toSpec = CarriageCatalog.GetCarriage(m.Type, m.ToTier);
            string fromStars = CarriageCatalog.GetTierStars(m.FromTier);
            string toStars = CarriageCatalog.GetTierStars(m.ToTier);

            var mergeBtn = UiFactory.CreateStyledButton(
                $"⚡ 3×{fromSpec.DisplayName}({fromStars}) → {toSpec.DisplayName}({toStars})",
                new Color(0.56f, 0.38f, 0.08f),
                new Color(1.0f, 0.86f, 0.30f),
                Colors.White,
                13, 12, 6);
            mergeBtn.Pressed += () => OnMergeClicked?.Invoke(m.Type, m.FromTier);
            _mergeRow.AddChild(mergeBtn);
        }
    }

    private void RebuildConvoyStrip(ConvoyController convoy, List<MergeCandidate> merges)
    {
        ClearChildren(_convoyRow);

        var mergeSet = new HashSet<(CarriageType, int)>();
        for (int i = 0; i < merges.Count; i++)
        {
            mergeSet.Add((merges[i].Type, merges[i].FromTier));
        }

        for (int i = 0; i < convoy.Units.Count; i++)
        {
            if (i > 0)
            {
                var linkLbl = new Label
                {
                    Text = "═",
                    VerticalAlignment = VerticalAlignment.Center,
                    Modulate = new Color(0.70f, 0.72f, 0.76f)
                };
                linkLbl.AddThemeFontSizeOverride("font_size", 18);
                _convoyRow.AddChild(linkLbl);
            }

            int unitIndex = i;
            var u = convoy.Units[i];
            var spec = u.Spec;
            bool highlightMerge = !u.IsMainTractor && mergeSet.Contains((u.CarriageType, u.Tier));

            Color border = u.IsMainTractor
                ? new Color(1.0f, 0.54f, 0.20f, 0.95f)
                : highlightMerge
                    ? new Color(1.0f, 0.86f, 0.28f, 0.98f)
                    : CarriageCatalog.GetTierColor(u.Tier).Darkened(0.15f);

            var card = UiFactory.CreatePanel(
                u.IsMainTractor ? new Color(0.19f, 0.14f, 0.11f, 0.96f) : new Color(0.13f, 0.14f, 0.16f, 0.96f),
                border,
                7, (u.IsMainTractor || highlightMerge) ? 2 : 1, 8, 7);
            card.CustomMinimumSize = new Vector2(148f, 206f);
            _convoyRow.AddChild(card);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 4);
            card.AddChild(vbox);

            var slotLbl = new Label
            {
                Text = u.IsMainTractor
                    ? "#1 主车头 [锁定]"
                    : $"#{i + 1}  {CarriageCatalog.GetTierStars(u.Tier)}",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = u.IsMainTractor ? new Color(1.0f, 0.72f, 0.34f) : CarriageCatalog.GetTierColor(u.Tier)
            };
            slotLbl.AddThemeFontSizeOverride("font_size", 12);
            vbox.AddChild(slotLbl);

            var previewCenter = new CenterContainer { CustomMinimumSize = new Vector2(0f, 56f) };
            vbox.AddChild(previewCenter);

            var iconTex = GetOrBuildIcon(spec.AssetKey);
            if (iconTex != null)
            {
                var tr = new TextureRect
                {
                    Texture = iconTex,
                    CustomMinimumSize = new Vector2(56f, 56f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest
                };
                previewCenter.AddChild(tr);
            }

            var nameLbl = new Label
            {
                Text = spec.DisplayName,
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                Modulate = Colors.White
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 12);
            vbox.AddChild(nameLbl);

            // Concise positional buff / role indicator so Reordering feels immediately meaningful
            string tagText;
            Color tagCol;
            if (u.BuffFireRateMul > 1.01f)
            {
                int pct = Mathf.RoundToInt((u.BuffFireRateMul - 1f) * 100f);
                string elem = u.BuffElementLevel >= 2 ? "+雷电" : (u.BuffElementLevel == 1 ? "+灼烧" : "");
                tagText = $"⚡ 邻位射速+{pct}%{elem}";
                tagCol = new Color(0.45f, 1.0f, 0.80f);
            }
            else if (!u.IsMainTractor && u.CarriageType == CarriageType.Sup)
            {
                tagText = "🟢 增益前后邻厢";
                tagCol = new Color(0.45f, 1.0f, 0.80f);
            }
            else if (!u.IsMainTractor && u.CarriageType == CarriageType.Saw && i == convoy.Units.Count - 1)
            {
                tagText = "🔥 尾位甩尾最强";
                tagCol = new Color(1.0f, 0.68f, 0.30f);
            }
            else
            {
                tagText = $"HP {spec.MaxHp:0} · {spec.RoleTag}";
                tagCol = new Color(0.74f, 0.78f, 0.82f);
            }

            var tagLbl = new Label
            {
                Text = tagText,
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = tagCol,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            tagLbl.AddThemeFontSizeOverride("font_size", 11);
            vbox.AddChild(tagLbl);

            if (u.IsMainTractor)
            {
                var lockNote = new Label
                {
                    Text = "牵引核心 · 不可出售",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Modulate = new Color(0.72f, 0.66f, 0.58f)
                };
                lockNote.AddThemeFontSizeOverride("font_size", 11);
                vbox.AddChild(lockNote);
            }
            else
            {
                // Reorder row (◀ forward / ▶ backward)
                var moveRow = new HBoxContainer();
                moveRow.AddThemeConstantOverride("separation", 4);
                vbox.AddChild(moveRow);

                var leftBtn = UiFactory.CreateStyledButton("◀ 前移",
                    new Color(0.18f, 0.22f, 0.28f), new Color(0.46f, 0.62f, 0.80f), Colors.White, 11, 4, 3);
                leftBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                leftBtn.Disabled = unitIndex <= 1;
                leftBtn.Pressed += () => OnMoveCarriageClicked?.Invoke(unitIndex, -1);
                moveRow.AddChild(leftBtn);

                var rightBtn = UiFactory.CreateStyledButton("后移 ▶",
                    new Color(0.18f, 0.22f, 0.28f), new Color(0.46f, 0.62f, 0.80f), Colors.White, 11, 4, 3);
                rightBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                rightBtn.Disabled = unitIndex >= convoy.Units.Count - 1;
                rightBtn.Pressed += () => OnMoveCarriageClicked?.Invoke(unitIndex, +1);
                moveRow.AddChild(rightBtn);

                // Sell button
                var sellBtn = UiFactory.CreateStyledButton($"出售 (+⚙ {spec.SellPrice})",
                    new Color(0.36f, 0.16f, 0.14f), new Color(0.92f, 0.42f, 0.34f), new Color(1.0f, 0.90f, 0.86f), 11, 6, 4);
                sellBtn.Pressed += () => OnSellCarriageClicked?.Invoke(unitIndex);
                vbox.AddChild(sellBtn);
            }
        }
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
