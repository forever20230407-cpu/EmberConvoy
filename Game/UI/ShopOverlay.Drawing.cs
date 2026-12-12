using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

public partial class ShopOverlay
{
    private static readonly Color Bone = new("ebe4d6");
    private static readonly Color Ash = new("bfb5a6");
    private static readonly Color Dust = new("988f84");
    private static readonly Color Ember = new("dd8546");
    private static readonly Color Warm = new("ffc588");
    private static readonly Color Warning = new("f68d70");
    private static readonly Color Ink = new("100e10");
    private static readonly Color Hair = new("514a44");
    private readonly float[] _turn = new float[GameConfig.ShopSlotCount];
    private float Width => _canvas.Size.X;
    private float Height => _canvas.Size.Y;
    private float Margin => Mathf.Max(46, (Width - 1490) * .5f);
    private float Right => Width - Margin;
    private float Shelf => Height - 250 - Mathf.Min(64, (Height - 720) * .18f);
    private float ToolsY => Shelf - 36;
    private float InfoY => Shelf - 105;
    private float _slide;

    private void Paint()
    {
        if (!IsOpen || _alpha <= 0 || _canvas.Size.X <= 0) return;
        _hits.Clear();
        _slide = Mathf.Round(8 * (1 - _alpha));
        UpdateInspection();
        DrawFleet();
        if (_choosingFusion || _viewingRigs) _hits.Clear();
        DrawHeader();
        if (_viewingRigs)
        {
            DrawRigList();
            return;
        }
        DrawTools();
        if (_choosingFusion)
        {
            DrawFusions();
        }
        else
        {
            for (int i = 0; i < _shop.Offers.Length; i++) DrawOffer(i);
        }
        DrawInfo();
    }

    private void Fill(Rect2 rect, Color color) => _canvas.DrawRect(new Rect2(rect.Position.Round(), rect.Size.Round()), color);
    private void Line(float x, float y, float w, Color color, float thickness = 1) => Fill(new(x, y, w, thickness), color);
    private void Register(Target target, Rect2 rect) => _hits.Add((target, rect));
    private void Label(float x, float y, string text, int size, Color color, float max = 1000,
        bool center = false, Font? font = null)
    {
        if (text.Length == 0) return;
        font ??= _ui.PixelFont;
        float Measure() => font.GetStringSize(text, fontSize: size).X;
        float width = Measure();
        while (width > max && size > 12) { size--; width = Measure(); }
        float baseline = y + (font.GetAscent(size) - font.GetDescent(size)) * .5f;
        Vector2 pos = new Vector2(center ? x - width * .5f : x, baseline).Round();
        _canvas.DrawString(font, pos + Vector2.Down * 2, text, fontSize: size, modulate: new Color(Ink, color.A * .87f));
        _canvas.DrawString(font, pos, text, fontSize: size, modulate: color);
    }

    private void Center(float x, float y, string text, int size, Color color, float max = 1000, Font? font = null)
        => Label(x, y, text, size, color, max, true, font);

    private void Button(Target action, Rect2 rect, string text, Color ink, int size = 15)
    {
        Register(action, rect);
        bool over = _hot == action;
        if (over) Fill(rect, new Color(Ember, _pressed == action ? .3f : .15f));
        Line(rect.Position.X, rect.End.Y - 1, rect.Size.X, over ? Ember : new Color(ink, .36f));
        Center(rect.GetCenter().X, rect.GetCenter().Y, text, size, over ? Warm : ink, rect.Size.X - 6);
    }

    private void DrawHeader()
    {
        float x = Margin, y = 50 - _slide;
        _canvas.DrawTextureRect(_crest, new Rect2(x, y - 23, 46, 46), false);
        Label(x + 58, y - 11, "PIT STOP", 24, Bone, font: _bold);
        Label(x + 58, y + 15, "荒 野 整 备", 16, Ember);
        Line(x + 158, y + 16, 30, Ember, 2);

        int rate = Mathf.RoundToInt((_fleet.GlobalPowerFireRateMul - 1) * 100);
        int speed = Mathf.RoundToInt((_fleet.WeightSpeedFactor - 1) * 100);
        float mid = Width * .5f;
        DrawRigButton((x + 188 + mid - 222) * .5f, y);
        void Status(float offset, string key, string value, string detail, bool warn)
        {
            float left = mid + offset;
            Label(left, y - 10, key, 15, warn ? Warning : Ash);
            Label(left + 41, y - 10, value, 17, warn ? Warning : Bone, font: _ui.NumericFont);
            Label(left, y + 14, detail, 14, warn ? Warning : Dust);
        }
        Status(-222, "车厢", $"{_fleet.CarriageCount}/{_fleet.MaxCarriages}",
            $"空装载位  {_fleet.GetTotalFreeModuleSockets()}", false);
        Color power = _fleet.IsPowerDeficit ? Warning : Ash;
        Label(mid - 90, y - 10, "供电", 15, power);
        Label(mid - 54, y - 10, $"{_fleet.TotalPowerOutput}", 17, _fleet.IsPowerDeficit ? power : Bone, font: _ui.NumericFont);
        Label(mid - 17, y - 10, "耗电", 15, power);
        Label(mid + 19, y - 10, $"{_fleet.TotalPowerDemand}", 17, _fleet.IsPowerDeficit ? power : Bone, font: _ui.NumericFont);
        Label(mid - 90, y + 14, (_fleet.IsPowerDeficit ? "欠电  " : "") + $"射速 {rate:+0;-0;0}%", 14, _fleet.IsPowerDeficit ? Warning : Dust);
        Status(84, "载重", $"{_fleet.TotalConvoyWeight}/{_fleet.TowCapacity}",
            (_fleet.IsOverweight ? "超重  " : "") + $"车速 {speed:+0;-0;0}%", _fleet.IsOverweight);
        Fill(new(mid - 114, y - 15, 1, 31), Hair);
        Fill(new(mid + 62, y - 15, 1, 31), Hair);

        var rect = new Rect2(Right - 213, y - 26, 213, 52);
        Register(new(Hit.Depart), rect);
        bool go = _hot.Kind == Hit.Depart;
        bool forfeit = _fleet.Run.Has(RigId.Escort) && _fleet.CarriageCount < 3;
        Fill(rect, new Color(Ember, go ? .24f : .085f));
        Line(rect.Position.X, rect.End.Y - 1, rect.Size.X, go ? Warm : Ember, 2);
        Center(Right - 152, y, forfeit ? "押金将没收" : $"第 {_wave + 1} 波", 16, forfeit ? Warning : Ash, 88);
        Center(Right - 73, y, "出 发", 20, go ? Warm : Bone);
        Chevrons(Right - 31 + (go ? 4 : 0), y, go ? Warm : Ember);
        Label(Right - 284, y, "SPACE", 12, go ? Ash : Dust, font: _ui.NumericFont);
    }

    private void Chevrons(float x, float y, Color ink)
    {
        for (int i = 0; i < 2; i++)
            for (int j = -3; j <= 3; j++)
                Fill(new(x + i * 9 - Mathf.Abs(j) * 2, y + j * 2 - 1, 4, 2), ink);
    }

    private void DrawTools()
    {
        float x = Margin, y = ToolsY + _slide;
        ScrapMark(x + 12, y, Ember, 2);
        Label(x + 34, y, "废铁", 17, Ash);
        Label(x + 83, y - 1, _scrap.ToString(), 26, Bone, 98, font: _bold);
        if (_moneyTime > 0)
            Center(x + 110, y + 21, $"{_deltaScrap:+0;-0;0}", 13,
                new Color(Warm, Mathf.Min(1, _moneyTime * 2.4f)), 90, font: _ui.NumericFont);

        if (_choosingFusion)
        {
            Label(x + 210, y, "二合一升阶", 18, Ember);
            Button(new(Hit.Cancel), new(Right - 159, y - 18, 159, 36), "返回货架  [ESC]", Bone);
            return;
        }
        float refresh = x + 189;
        var reroll = new Target(Hit.Reroll);
        bool over = _hot == reroll;
        Register(reroll, new(refresh - 10, y - 20, 141, 40));
        if (over) Line(refresh, y + 18, 116, Ember);
        Label(refresh, y, "[R]", 15, over ? Ember : Dust);
        Label(refresh + 36, y, "刷新", 16, over ? Bone : Ash);
        if (_shop.AllLocked)
            Label(refresh + 77, y, "已锁满", 14, Warning);
        else if (_shop.FreeRerolls > 0)
            Label(refresh + 77, y, $"免费 ×{_shop.FreeRerolls}", 14, Warm);
        else
        {
            ScrapMark(refresh + 88, y, _scrap < _shop.CurrentRerollCost ? Warning : Ember, 1);
            Label(refresh + 100, y, _shop.CurrentRerollCost.ToString(), 16, over ? Warm : Bone, font: _ui.NumericFont);
        }

        int count = _fleet.SpareParts.Count;
        float start = Right - 114 - count * 53;
        Label(start, y, $"备件  {count}/{GameConfig.MaxSpareItems}", 16, count > 0 ? Bone : Dust);
        for (int i = 0; i < count; i++)
        {
            var key = new Target(Hit.Spare, i);
            var item = _parts[key];
            var rect = new Rect2(start + 110 + 53 * i, y - 23, 48, 45);
            Register(key, rect);
            bool active = key == _selected || key == _destination || _hot == key;
            float flash = Pulse(key);
            Fill(rect, new Color(active ? Ember : Ash, (active ? .16f : .043f) + .24f * flash));
            Picture(item.Asset, item.Hull, item.Tier, rect.GetCenter() - Vector2.Down * 3, new Vector2(41, 34), Colors.White);
            Line(rect.Position.X, rect.End.Y - 2, rect.Size.X, active ? Ember : Hair, 1);
            TierMarks(rect.Position.X + 4, rect.End.Y - 6, item.Tier, active ? Warm : Ash);
        }

        DrawOrderButton(new(x + 327, y - 18, 96, 36));
        if (_fusions.Count > 0)
            Button(new(Hit.Fusions), new(x + 436, y - 18, 89, 36), $"可合成  {_fusions.Count}", Warm);
        Button(new(Hit.Random), new(start - 110, y - 18, 90, 36), "随机组装", Dust, 14);
    }

    private void DrawOrderButton(Rect2 rect)
    {
        var key = new Target(Hit.Order);
        if (_shop.Order is not { } order)
        {
            Color tint = SelectedOrder() is not { } target ? Ash :
                _shop.CanOrder(target.Kind, target.Id, target.Part.Tier, out _) ? Warm : Dust;
            Button(key, rect, $"寻件  {ShopModel.OrderFee}", tint);
            return;
        }

        Register(key, rect);
        float flash = Mathf.Clamp(_orderFlashUntil - _elapsed, 0f, 1f);
        Fill(rect, new Color(Ember, (_hot == key ? .15f : .045f) + .18f * flash));
        Line(rect.Position.X, rect.End.Y - 1, rect.Size.X, _hot == key ? Warm : Ember);
        Picture(order.VisualAssetKey, order.Kind == ShopOfferKind.CarriageHull, order.Tier,
            rect.Position + new Vector2(23, 16), new(36, 24), Colors.White);
        TierMarks(rect.Position.X + 6, rect.End.Y - 6, order.Tier, Warm);
        Center(rect.End.X - 26, rect.GetCenter().Y, "已订", 15, Warm);
    }

    private void DrawOffer(int index)
    {
        ShopOffer offer = _shop.Offers[index];
        var buy = new Target(Hit.Buy, index);
        var rig = offer.Rig;
        var specs = rig == null ? _parts[buy].Specs : null;
        float gap = 14;
        float width = (Right - Margin + gap) / _shop.Offers.Length - gap;
        float x = Margin + index * (width + gap);
        float cx = x + width * .5f;
        float y = Shelf + _slide;
        float bottom = Height - 24 + _slide;
        var area = new Rect2(x, y, width, bottom - y);
        bool hot = buy == _inspected;
        bool sold = offer.Sold;
        bool canBuy = _unavailable[index].Length == 0;
        float appear = Mathf.SmoothStep(0, .24f, _elapsed - _reveal[index]);
        var accent = sold ? Hair : hot ? Warm : offer.Locked ? Ember : rig?.Accent ?? Dust;
        if (!sold)
        {
            // 跨越卡片间距时保持详情，留白处的点击不会购买。
            Register(new(Hit.Browse, index), area.GrowIndividual(gap / 2, 0, gap / 2, 0));
            Register(buy, area);
        }
        if (hot) Fill(area, new Color(rig?.Accent ?? Ember, _pressed == buy ? .15f : .069f));
        Line(x, y, width, hot || offer.Locked ? Ember : Hair);
        Line(x, y, hot ? width : 26, hot ? Ember : accent, 2);
        Label(x + 10, y + 18, $"0{index + 1}", 13, accent, font: _ui.NumericFont);
        if (!sold)
        {
            if (rig != null)
            {
                Label(x + 41, y + 18, rig.Temporary ? "下波物资" : "本局改装", 14, rig.Accent);
                Label(x + 107, y + 18, rig.Risky ? "危险" : rig.Family, 14, rig.Risky ? Warning : Ash, width - 143);
            }
            else
            {
                Label(x + 42, y + 18, specs!.Role, 14, Ash);
                Label(x + 81, y + 18, $"T{offer.Tier}", 13, offer.Tier > 1 ? Warm : Dust, font: _ui.NumericFont);
                if (offer.Ordered)
                    Label(x + 113, y + 18, "到货", 14, Warm);
                else if (offer.Affix != PartAffix.None)
                    Label(x + 113, y + 18, PartScaling.GetAffixTag(offer.Affix), 14, Ember);
            }
            Register(new(Hit.Lock, index), new(x + width - 42, y, 42, 40));
            DrawLock(x + width - 19, y + 18, offer.Locked, _hot == new Target(Hit.Lock, index));
        }
        float top = y + 31, end = bottom - 100;
        float lift = 4 * (1 - appear);
        var center = new Vector2(cx, (end + top) * .5f + lift);
        Color tint = sold ? new(.61f, .55f, .51f, .55f) : new(1, 1, 1, .18f + .82f * appear);
        if (rig != null)
            DrawRigIcon(rig, center - Vector2.Down * _turn[index], end - top >= 128 ? 3 : 2, tint);
        else
            Picture(offer.VisualAssetKey, offer.Kind == ShopOfferKind.CarriageHull, offer.Tier,
                center, new(width - 36, end - top - 1), tint, shadow: true, turn: Mathf.RoundToInt(_turn[index]));
        Center(cx, bottom - 79, offer.DisplayName, 18, sold ? Dust : Bone, width - 10);
        if (sold)
        {
            Center(cx, bottom - 34, rig == null ? "已 售 出" : rig.Temporary ? "下波已备妥" : "已加入车队", 15, Ash);
            return;
        }
        Center(cx, bottom - 53, rig?.Brief ?? specs!.Brief, 15, rig is { Risky: true } ? Warning : Ash, width - 6);
        if (_pair[index]) Label(x + 6, bottom - 19, "可合成", 13, Warm);
        var price = canBuy ? (hot ? Warm : Ember) : Warning;
        float priceX = _pair[index] ? cx + 16 : cx;
        ScrapMark(priceX - 38, bottom - 19, price, 1);
        Label(priceX - 24, bottom - 19, offer.Price.ToString(), 18, price, font: _ui.NumericFont);
        string state = canBuy ? "购买" : _scrap < offer.Price ? "不足" :
            rig?.Id == RigId.Escort && _fleet.CarriageCount < 3 ? "需三厢" : rig != null ? "已有" : "已满";
        Label(priceX + (offer.Price >= 100 ? 32 : 19), bottom - 19, state, 14,
            canBuy ? hot ? Warm : Ash : price);
        if (hot) Line(x, bottom - 1, width, Ember, 2);
    }

    private void Picture(string asset, bool hull, int tier, Vector2 center, Vector2 bounds, Color color, bool shadow = false, int turn = 0)
    {
        var (atlas, src) = _assets.PreviewFrame(asset, hull, tier, turn);
        var size = src.Size;
        var fit = (size * Mathf.Min(bounds.X / size.X, bounds.Y / size.Y)).Round();
        Rect2 box = new((center - fit * .5f).Round(), fit);
        if (shadow)
            _canvas.DrawTextureRectRegion(atlas, new Rect2(box.Position + new Vector2(-4, 5), fit), src,
                new Color(.015f, .01f, .01f, .64f * color.A));
        _canvas.DrawTextureRectRegion(atlas, box, src, color);
    }

    private void DrawLock(float x, float y, bool closed, bool hot)
    {
        Color tint = closed ? Warm : hot ? Bone : Dust;
        float left = x - (closed ? 5 : 0);
        Line(left, y - 9, 10, tint, 2);
        Fill(new(left, y - 7, 2, 6), tint);
        Fill(new(left + 8, y - 7, 2, closed ? 6 : 3), tint);
        Fill(new(x - 7, y - 2, 14, 10), tint);
        if (!closed) Fill(new(x - 5, y, 10, 6), Ink);
        else Fill(new(x - 1, y + 1, 2, 4), Ink);
    }

    private void ScrapMark(float x, float y, Color color, int scale)
    {
        // 与战斗 HUD 同一废铁图标，压低亮黄。
        if (_ui.LoadTexture("icon_scrap") is { } icon)
            _canvas.DrawTextureRect(icon, new Rect2(x - 9 * scale, y - 9 * scale, 18 * scale, 18 * scale),
                false, new Color(1, .77f, .56f).Lerp(color, .28f));
    }

    private void TierMarks(float x, float y, int tier, Color tint)
    {
        for (int i = 0; i < tier; i++) Line(x + i * 7, y, 5, tint, 2);
    }
}
