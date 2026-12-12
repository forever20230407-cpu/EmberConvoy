using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

public partial class ShopOverlay
{
    private void DrawFleet()
    {
        Transform2D toScreen = GetViewport().CanvasTransform;
        float zoom = toScreen.X.Length();
        bool placing = HeldModule != null;
        for (int i = 0; i < _fleet.Units.Count; i++)
        {
            var unit = _fleet.Units[i];
            var key = new Target(Hit.Vehicle, i);
            var part = _parts[key];
            Vector2 pos = toScreen * (unit.Position + Vector2.Up * unit.BounceZ);
            bool selected = _selected == key;
            bool highlight = selected || _hot == key || _destination == key;
            float pulse = Pulse(key);
            float half = (i == 0 ? 20 : unit.CollisionRadius) * zoom;
            var body = new Rect2(pos.X - half, pos.Y - 17 * zoom, half * 2, 26 * zoom);
            // 单槽平台在放置模式下整车可点，车轮下的标签仍然选择底板。
            Register(i > 0 && placing && unit.MountedModules.Length == 1 ? new(Hit.Socket, i) : key, body);
            if (highlight || pulse > 0)
                Corners(body.Grow(pulse * 11), selected ? Warm : new Color(Ember, highlight ? 1 : pulse), 11);

            if (pulse > 0) DrawSparks(pos, half, pulse);
            // 底板的独立入口始终留在车轮下方，即使炮塔遮住了整个甲板也能选中。
            float y = pos.Y + 9f * zoom + 20;
            float labelWidth = Mathf.Clamp(half * 2 + 15, 108, i == 0 ? 108 : 174);
            var tag = new Rect2(pos.X - labelWidth / 2, y - 14, labelWidth, 28);
            Register(key, tag);
            Fill(tag, new Color(Ink, highlight ? .91f : .64f));
            if (highlight) Line(tag.Position.X, tag.End.Y - 1, labelWidth, Ember);
            string name = i == 0 ? "主车" : part.Name;
            Label(tag.Position.X + 7, y, i == 0 ? "T" + part.Tier : $"{i:00}", 12,
                highlight ? Warm : Ember, font: _ui.NumericFont);
            Center(pos.X + 6, y, name, 14, highlight ? Bone : Ash, labelWidth - 53);
            if (i > 0)
            {
                for (int tier = 0; tier < part.Tier; tier++)
                    Line(tag.End.X - 13, y + 3 - tier * 4, 6, part.Tier > 1 ? Warm : Dust, 2);
            }
            else if (HoldingGun && _inspected == _selected && _hot.Kind != Hit.Sell)
                Center(pos.X, body.Position.Y - 16, "更换主炮", 15, Warm);

            if (i == _fleet.CarriageCount && _inspected.Kind == Hit.Buy &&
                _shop.Offers[_inspected.Index].Kind == ShopOfferKind.CarriageHull && !_blocked &&
                _fleet.CarriageCount < _fleet.MaxCarriages)
            {
                float tail = body.Position.X - 42;
                float side = Mathf.Min(41, tail - 8);
                if (side > 16)
                {
                    var anchor = new Vector2(tail, pos.Y);
                    var incoming = _preview.Units[^1];
                    var chassis = _assets.Vehicles[incoming.ChassisAssetKey];
                    float span = (incoming.CurrentTrailDist - unit.CurrentTrailDist) * zoom;
                    if (pos.X - span > incoming.CollisionRadius * zoom + 14)
                    {
                        anchor.X = pos.X - span;
                        var size = new Vector2(chassis.ChassisFrameW, chassis.ChassisFrameH) *
                            (chassis.WorldScale * incoming.VisualScale * zoom);
                        _canvas.DrawTextureRectRegion(chassis.ChassisTexture, new Rect2(anchor - size * .5f, size),
                            chassis.GetChassisSrcRect(0, tier: incoming.Hull!.Tier), PreviewTint);
                        if (incoming.Hull.Def.Sockets.Length > 0)
                        {
                            var mount = incoming.Hull.Def.Sockets[0];
                            anchor += toScreen.BasisXform(SpriteAssetLibrary.ProjectLocal(incoming, chassis,
                                mount.LocalX, mount.LocalY, mount.LocalZ));
                        }
                    }
                    Corners(new Rect2(anchor - Vector2.One * side / 2, Vector2.One * side), Ember, 6);
                    Center(anchor.X, anchor.Y, "+", 21, Warm);
                }
            }
            if (unit.Hull == null || !_assets.Vehicles.TryGetValue(unit.ChassisAssetKey, out var hull)) continue;
            for (int j = 0; j < unit.MountedModules.Length; j++)
            {
                var socket = unit.Hull.Def.Sockets[j];
                var offset = SpriteAssetLibrary.ProjectLocal(unit, hull, socket.LocalX, socket.LocalY, socket.LocalZ);
                DrawSocket(new(Hit.Socket, i, j), pos + toScreen.BasisXform(offset), zoom, highlight, pos.Y);
            }
        }
    }

    private static readonly Color PreviewTint = new(1f, .85f, .64f, .52f);

    private void DrawSocket(Target target, Vector2 at, float zoom, bool hullActive, float axleY)
    {
        _parts.TryGetValue(target, out var part);
        bool occupied = part != null;
        bool active = target == _selected || target == _hot || target == _destination;
        bool fitting = HeldModule != null && _selected != target && _inspected == _selected &&
            _hot.Kind is not (Hit.Sell or Hit.Unmount);
        float radius = Mathf.Max(22, zoom * 6.8f);
        Vector2 center = at - Vector2.Down * (occupied ? 2.5f * zoom : 0);
        var rect = new Rect2(center - Vector2.One * radius, Vector2.One * radius * 2);
        float pulse = Pulse(target);
        if (pulse > 0) DrawSparks(center, radius, pulse);
        if (fitting || active || hullActive || pulse > 0)
        {
            Color color = active ? Warm : fitting ? Ember : new Color(Ash, hullActive ? .72f : pulse);
            Corners(rect.Grow(3 + 11 * pulse), color, 7);
        }

        string caption;
        if (fitting)
        {
            var other = _fleet.Units[target.Index].MountedModules[target.Socket];
            var src = HeldModule!;
            bool match = other?.Def.Id == src.Def.Id && other.Tier == src.Tier && src.Tier < 3;
            caption = match ? $"合成 T{src.Tier + 1}" : occupied ? "互换" : "安装";
        }
        else if (!occupied) caption = target == _destination ? "试装" : "空位";
        else caption = $"{part!.Name}  T{part.Tier}";

        if (!occupied && target == _destination)
        {
            // 试装轮廓与实装共用同一挂点、方向图集和层级缩放，只读写试算副本。
            var incoming = _preview.Units[target.Index];
            incoming.MountedModules[target.Socket]!.TurretAngle = ConvoyController.ParkedModuleAngle;
            var hull = _assets.Vehicles[incoming.ChassisAssetKey];
            if (_assets.ResolveMount(incoming, hull, target.Socket) is { } pose)
            {
                var size = pose.Asset.ComputeTurretDrawSize(pose.Scale) * zoom;
                _canvas.DrawTextureRectRegion(pose.Asset.TurretTexture!, new Rect2(at - size * .5f, size),
                    pose.Asset.GetTurretSrcRect(pose.Direction, pose.Tier), PreviewTint);
            }
        }
        else if (!occupied)
        {
            Fill(new(at.X - 12, at.Y - 12, 24, 24), new Color(Ink, .78f));
            Line(at.X - 7, at.Y - 1, 14, Warm, 2);
            Fill(new(at.X - 1, at.Y - 7, 2, 14), Warm);
        }
        float y = Mathf.Max(96, axleY - zoom * 20 - 19);
        float width = Mathf.Min(Mathf.Max(70, caption.Length * 14 + 7), Mathf.Max(117, zoom * 30));
        var tag = new Rect2(at.X - width / 2, y - 13, width, 26);
        Register(target, tag);
        Register(target, rect);
        Color ink = active || fitting || !occupied || pulse > 0 ? Warm : Ash;
        Fill(tag, new Color(Ink, active || fitting ? .93f : .59f));
        Center(at.X, y, caption, 14, ink, width - 10);
        Fill(new(at.X, y + 13, 1, Mathf.Max(5, rect.Position.Y - y - 17)), new Color(ink, .6f));
        Line(at.X - 2, y + 13, 5, ink, 2);
    }

    // 火星沿挂点散开，不推进战斗粒子系统，也不使用商品抽取的随机源。
    private void DrawSparks(Vector2 center, float radius, float pulse)
    {
        float t = 1 - pulse;
        for (int k = 0; k < 9; k++)
        {
            float angle = k * 2.4f;
            float reach = radius * .75f + t * (14 + k * 3);
            Vector2 tip = center + new Vector2(Mathf.Cos(angle) * reach,
                Mathf.Sin(angle) * .55f * reach - 32 * t + 42 * t * t);
            Line(tip.X, tip.Y, k % 3 + 2, new Color(k % 2 == 0 ? Warm : Ember, pulse), 2);
        }
    }

    private void Corners(Rect2 rect, Color color, int length)
    {
        for (int i = 0; i < 4; i++)
        {
            bool right = (i & 1) != 0, bottom = (i & 2) != 0;
            float x = right ? rect.End.X : rect.Position.X;
            float y = bottom ? rect.End.Y : rect.Position.Y;
            Line(x - (right ? length : 0), y - (bottom ? 2 : 0), length, color, 2);
            Fill(new(x - (right ? 2 : 0), y - (bottom ? length : 0), 2, length), color);
        }
    }

    private void DrawOrderInfo(float y)
    {
        float x = Margin;
        Fill(new(x, y - 30, Right - x, 69), new Color(Ink, .8f));
        Fill(new(x, y - 30, 2, 69), Ember);
        if (_shop.Order is { } order)
        {
            Label(x + 18, y - 9, $"已委托   {order.DisplayName}   T{order.Tier}", 17, Warm, 310);
            Label(x + 18, y + 16, $"下站另付 {order.Price} 废铁", 15, Bone);
            Label(x + 350, y - 9, "下站在随机未锁定货位上架，无词条，到货后可锁定", 16, Bone);
            Label(x + 350, y + 16, "本站已留一个货位 · 出售或合成原件不影响委托", 15, Ash);
            return;
        }

        if (SelectedOrder() is { } target)
        {
            var item = target.Part;
            int price = PartScaling.GetTierBuyCost(target.BaseCost, item.Tier, PartAffix.None);
            bool ready = _shop.CanOrder(target.Kind, target.Id, item.Tier, out string reason);
            Label(x + 18, y - 9, $"寻件   {item.Name}   T{item.Tier}", 17, Bone, 310);
            Label(x + 18, y + 16, ready ? $"委托 {ShopModel.OrderFee} 铁 · 下站另付 {price} 铁" : reason,
                15, ready ? Warm : Warning, 310);
        }
        else
        {
            Label(x + 18, y - 9, "先点选主炮、车厢、模块或备件", 17, Bone);
            Label(x + 18, y + 16, $"委托 {ShopModel.OrderFee} 铁 · 到货另付原价", 15, Warm);
        }
        Label(x + 350, y - 9, "下站在随机未锁定货位上架同款同阶装备，无词条，到货后可锁定", 16, Bone);
        Label(x + 350, y + 16, "每站限一次 · 仅限 T1 和 T2 · 需留一个未锁定货位", 15, Ash);
    }

    private void DrawInfo()
    {
        float x = Margin, y = InfoY + _slide;
        if (_errorTime > 0 && (_selected == default || _hot.Kind is Hit.Reroll or Hit.Lock or Hit.Order))
        {
            float a = Mathf.Clamp(_errorTime * 5, 0, 1);
            float width = _ui.PixelFont.GetStringSize(_error, fontSize: 17).X + 54;
            var box = new Rect2(Width * .5f - width * .5f, y - 17, width, 41);
            Fill(box, new Color(Ink, .89f * a));
            Line(box.Position.X, box.End.Y, width, new Color(Warning, .77f * a));
            Center(Width * .5f, y + 3, _error, 17, new Color(Warning, a));
            return;
        }
        if (_hot.Kind == Hit.Order)
        {
            DrawOrderInfo(y);
            return;
        }
        if (_hot.Kind is Hit.Random or Hit.Lock or Hit.Rigs or Hit.Reroll)
        {
            string hint = _hot.Kind switch
            {
                Hit.Random => "随机重排车厢，并从车队和备件中重新装配主炮与模块",
                Hit.Rigs => "查看本局改装与下波物资 · 均不占装载位，同款限一件",
                Hit.Reroll when _shop.AllLocked => "已锁定全部商品，右键解锁后再刷新",
                Hit.Reroll => _shop.FreeRerolls > 0 ? "本次免费刷新 · 保留锁定的商品" :
                    $"刷新所有未锁定的商品，每次加收 {GameConfig.RerollCostStep} 废铁，下次进店重置",
                _ => _shop.Offers[_hot.Index].Locked ? "解除锁定" : _shop.Order != null
                    ? "锁定后跨站保留 · 需留一个未锁定货位给寻件委托" : "锁定后，刷新或进入下一波仍会保留"
            };
            Center(Width * .5f, y + 4, hint, 16, Bone);
            return;
        }
        if (_inspected.Kind == Hit.Buy && _shop.Offers[_inspected.Index].Rig is { } rig)
        {
            DrawRigDetails(rig, owned: false);
            return;
        }
        var item = _fittedPart;
        if (item == null && !_parts.TryGetValue(_inspected, out item))
        {
            if (_fleet.Run.Has(RigId.Escort) && _fleet.CarriageCount < 3)
                Center(Width * .5f, y + 4, "押运需要至少三节车厢，现在出发将失去押金", 16, Warning);
            else if (_shop.Order is { } pending)
                Center(Width * .5f, y + 4, $"已委托  {pending.DisplayName}  T{pending.Tier}    ·    下站另付 {pending.Price} 废铁", 16, Warm);
            else if (_shop.VisitNote.Length > 0)
                Center(Width * .5f, y + 4, _shop.VisitNote, 16, Warm);
            else if (_hot == default)
                Center(Width * .5f, y + 4, "1–6  购买    ·    右键锁定    ·    点选车厢调整编队", 14, Ash);
            return;
        }
        float nameW = 300;
        float actionW = 402;
        float statsX = x + nameW + 15;
        float statsW = Right - statsX - actionW - 32;
        Fill(new(x, y - 30, Right - x, 69), new Color(Ink, .76f));
        Fill(new(x, y - 30, 2, 69), Ember);
        float top = y - 9, bottom = y + 16;
        string prefix = _fittedPart == null ? "" : "预览  ";
        Label(x + 18, top, $"{prefix}{item.Name}   T{item.Tier}", 17, Bone, nameW - 22);
        Label(x + 18, bottom, item.Specs.Affix.Length == 0 ? item.Specs.Brief : item.Specs.Affix, 14, Ember, nameW - 22);
        Label(statsX, top, _reorder is { } row ? $"当前   {row.From}" : item.Specs.Stats, 15, Bone, statsW);
        if (_errorTime > 0) Label(statsX, bottom, _error, 15, Warning, statsW);
        else if (_reorder is { } moved) Label(statsX, bottom, $"移后   {moved.To}", 15, Warm, statsW);
        else Label(statsX, bottom, item.Specs.Effect, 15, Ash, statsW);
        float actions = Right - actionW;
        if (_inspected.Kind == Hit.Buy || _choosingFusion)
        {
            Center(actions + actionW / 2, _consequence == "" ? y + 3 : top, _route, 16, _blocked ? Warning : Warm, actionW - 12);
            Center(actions + actionW / 2, bottom, _consequence, 14, _warning ? Warning : Ash);
            return;
        }
        if (_selected == default)
        {
            string hint = _inspected.Kind switch
            {
                Hit.Vehicle when _inspected.Index > 0 => "选择车厢",
                Hit.Vehicle => "当前主炮",
                Hit.Spare => "选择备件",
                _ => "选择模块"
            };
            Center(actions + actionW / 2, y + 3, hint, 16, Ash);
            return;
        }
        float end = Right - 50;
        Button(new(Hit.Cancel), new(end + 9, y - 14, 33, 36), "×", Ash, 20);
        if (_selected == new Target(Hit.Vehicle))
        {
            Center(actions + 130, y + 4, "当前主炮", 15, Ash);
            return;
        }
        Button(new(Hit.Sell), new(end - 93, y - 14, 93, 36), $"出售 +{_salePrice}", Warning);
        if (_selected.Kind == Hit.Vehicle)
        {
            int i = _selected.Index;
            float rowY = y - 25;
            if (i < _fleet.CarriageCount) Button(new(Hit.Backward), new(actions, rowY, 81, 32), "← 后移", Bone);
            if (i > 1) Button(new(Hit.Forward), new(actions + 91, rowY, 81, 32), "前移 →", Bone);
            if (_route != "") Label(actions, y + 23, _route, 14, Ash, 107);
            if (_consequence != "") Label(actions + 112, y + 23, _consequence, 13, _warning ? Warning : Ash, 141);
        }
        else
        {
            bool unmount = _selected.Kind == Hit.Socket;
            if (HoldingGun || unmount)
            {
                Button(new(HoldingGun ? Hit.Equip : Hit.Unmount), new(end - 181, y - 14, 73, 36),
                    HoldingGun ? "换装" : "卸下", Warm);
            }
            float w = unmount || HoldingGun ? 164 : 245;
            if (_consequence != "")
            {
                Center(actions + w / 2, top, _route, 14, Warm, w);
                Center(actions + w / 2, bottom, _consequence, 13, _warning ? Warning : Ash, w);
            }
            else Center(actions + w / 2, y + 3, _route, 14, Ash, w);
        }
    }

    private void DrawFusions()
    {
        int columns = Mathf.Min(3, _fusions.Count);
        int rows = (_fusions.Count + columns - 1) / columns;
        float width = Mathf.Min(columns == 1 ? 510 : 410, (Right - Margin) / columns - 18);
        float height = (Height - 24 - Shelf) / rows;
        for (int i = 0; i < _fusions.Count; i++)
        {
            var f = _fusions[i];
            var key = new Target(Hit.Fuse, i);
            int row = i / columns;
            int count = Mathf.Min(columns, _fusions.Count - row * columns);
            float x = (Width - count * (width + 18)) * .5f + 9 + i % columns * (width + 18);
            float y = Shelf + row * height;
            var rect = new Rect2(x, y, width, height - 6);
            Register(key, rect);
            bool active = _hot.Kind == Hit.Fuse ? _hot == key : i == 0;
            Fill(rect, new Color(Ember, key == _hot ? .135f : .04f));
            Line(x, y, width, active ? Ember : Hair, active ? 2 : 1);

            string asset = f.Kind switch
            {
                FusionTargetKind.TractorPart => PartCatalog.GetTractorPart(f.DefId).VisualAssetKey,
                FusionTargetKind.CarriageHull => PartCatalog.GetCarriageHull(f.DefId).VisualAssetKey,
                _ => PartCatalog.GetMountModule(f.DefId).VisualTurretAssetKey
            };
            bool hull = f.Kind == FusionTargetKind.CarriageHull;
            float cx = rect.GetCenter().X, cy = rect.GetCenter().Y;
            if (rows == 1)
            {
                Center(cx, y + 25, f.DisplayName, 19, Bone);
                Picture(asset, hull, f.FromTier, new(cx - 91, cy), new(104, 76), Ash);
                Center(cx - 91, rect.End.Y - 28, $"T{f.FromTier} × 2", 16, Ash);
                Chevrons(cx - 4, cy, active ? Warm : Dust);
                Picture(asset, hull, f.ToTier, new(cx + 91, cy), new(156, 114), Colors.White, true);
                Center(cx + 91, rect.End.Y - 28, $"合成  T{f.ToTier}", 17, Warm);
            }
            else
            {
                float h = Mathf.Min(73, height - 15);
                Picture(asset, hull, f.ToTier, new(x + 49, cy), new(84, h), Colors.White);
                Label(x + 105, cy - 11, f.DisplayName, 16, Bone, width - 192);
                Label(x + 105, cy + 11, $"T{f.FromTier} × 2   →   T{f.ToTier}", 14, Ash);
                Label(rect.End.X - 62, cy, "合成", 16, active ? Warm : Ash);
            }
        }
    }
}
