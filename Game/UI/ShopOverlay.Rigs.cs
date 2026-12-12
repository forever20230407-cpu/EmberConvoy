using System.Collections.Generic;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

public partial class ShopOverlay
{
    private const int RigColumns = 6;
    private const int RigsPerPage = RigColumns * 2;
    private bool _viewingRigs;
    private int _rigIndex;
    private int _rigCount;
    private float _rigFlashUntil;
    private readonly Dictionary<RigId, string> _rigHints = new();
    private int RigPage => _rigIndex / RigsPerPage;
    private int RigPageCount => Mathf.Max(1, (_rigCount + RigsPerPage - 1) / RigsPerPage);

    private void TurnRigPage(int direction)
    {
        int next = Mathf.Clamp(RigPage + direction, 0, RigPageCount - 1);
        if (next == RigPage) return;
        _rigIndex = next * RigsPerPage;
        _pressStarted = false;
        _hot = _pressed = default;
        _hits.Clear();
    }

    private void DrawRigIcon(RigDef rig, Vector2 center, float scale, Color tint)
    {
        var (atlas, source) = _assets.RigIcon(rig.Id);
        var size = source.Size * scale;
        Rect2 rect = new((center - size * .5f).Round(), size);
        if (scale > 1)
            _canvas.DrawTextureRectRegion(atlas, new Rect2(rect.Position + new Vector2(-4, 5), size), source,
                new Color(.015f, .01f, .01f, .64f * tint.A));
        _canvas.DrawTextureRectRegion(atlas, rect, source, tint);
    }

    // 最近购入的图标先显示。清单与商品悬停共用说明，以免两个入口显示不同的生效条件。
    private void DrawRigButton(float cx, float y)
    {
        var area = new Rect2(cx - 68, y - 26, 136, 52);
        Register(new(Hit.Rigs), area);
        bool hot = _hot.Kind == Hit.Rigs || _viewingRigs;
        float flash = Mathf.Clamp(_rigFlashUntil - _elapsed, 0, 1);
        Fill(area, new Color(Ember, (hot ? .16f : .055f) + flash * .15f));
        Line(area.Position.X, area.End.Y - 1, area.Size.X, hot || flash > 0 ? Warm : Hair);
        Label(cx - 57, y - 10, $"改装  {_rigCount}", 15, hot ? Warm : Bone);
        Label(cx + 21, y - 10, "TAB", 12, hot ? Warm : Ash, font: _ui.NumericFont);
        if (_rigCount == 0)
            Center(cx, y + 11, "查看本局清单", 13, Ash);
        else
            for (int i = 0; i < Mathf.Min(_rigCount, 5); i++)
                DrawRigIcon(_fleet.Run.Owned[_rigCount - 1 - i], new(cx - 48 + i * 24, y + 11), .5f, Colors.White);
    }

    private void DrawRigList()
    {
        float x = Margin, y = ToolsY + _slide;
        var owned = _fleet.Run.Owned;
        int nextWave = 0;
        foreach (var rig in owned) if (rig.Temporary) nextWave++;
        Label(x, y, $"本局改装  {_rigCount - nextWave}", 18, Bone);
        Label(x + 149, y, $"下波物资  {nextWave}", 16, Warm);
        Button(new(Hit.Cancel), new(Right - 159, y - 18, 159, 36), "返回货架  [ESC]", Bone);
        if (_rigCount == 0)
        {
            Center(Width / 2, Shelf + 62, "车队尚未改装", 21, Bone);
            Center(Width / 2, Shelf + 103, "改装随车队保留到本局结束，物资仅用一波，均不占装载位", 16, Ash);
            return;
        }
        if (RigPageCount > 1)
        {
            float cx = Width / 2;
            if (RigPage > 0)
                Button(new(Hit.PreviousPage), new(cx - 178, y - 18, 108, 36), "← 上一页", Bone);
            Center(cx, y, $"{RigPage + 1} / {RigPageCount}", 17, Warm, font: _ui.NumericFont);
            if (RigPage + 1 < RigPageCount)
                Button(new(Hit.NextPage), new(cx + 70, y - 18, 108, 36), "下一页 →", Bone);
        }

        int first = RigPage * RigsPerPage;
        int last = Mathf.Min(first + RigsPerPage, _rigCount);
        if (_hot.Kind == Hit.RigSlot && _hot.Index >= first && _hot.Index < last) _rigIndex = _hot.Index;
        DrawRigDetails(owned[_rigCount - 1 - _rigIndex], owned: true);
        float gap = 14;
        float w = (Right - Margin + gap) / RigColumns - gap;
        float h = (Height - 24 - Shelf - gap) / 2;
        for (int i = first; i < last; i++)
        {
            var rig = owned[_rigCount - 1 - i];
            var pos = new Vector2(Margin + i % RigColumns * (w + gap), Shelf + (i - first) / RigColumns * (h + gap));
            var area = new Rect2(pos, new(w, h));
            Register(new(Hit.RigSlot, i), area);
            bool active = _rigIndex == i;
            Fill(area, new Color(rig.Accent, active ? .115f : .033f));
            Line(pos.X, pos.Y, w, active ? rig.Accent : Hair, active ? 2 : 1);
            float mid = area.GetCenter().Y - 14;
            DrawRigIcon(rig, new(pos.X + 31, mid), 1, Colors.White);
            Label(pos.X + 62, mid - 12, rig.Name, 16, Bone, w - 68);
            Label(pos.X + 62, mid + 12, rig.Family + (rig.Temporary ? " · 下波" : " · 本局"), 14, rig.Accent, w - 68);
            Center(area.GetCenter().X, mid + 42, rig.Brief, 14, rig.Risky ? Warning : Ash, w - 8);
        }
    }

    private void DrawRigDetails(RigDef rig, bool owned)
    {
        float x = Margin, y = InfoY + _slide;
        float rulesX = x + 221, actionsX = Right - 213;
        float room = actionsX - rulesX - 20;
        Fill(new(x, y - 30, Right - x, 69), new Color(Ink, .8f));
        Fill(new(x, y - 30, 2, 69), rig.Accent);
        Label(x + 18, y - 9, rig.Name, 18, Bone, 190);
        Label(x + 18, y + 16, rig.Family + (rig.Temporary ? " · 仅下一波" : " · 整局生效"), 15, rig.Accent, 190);
        Label(rulesX, y - 9, rig.Detail, 16, rig.Risky ? Warning : Bone, room);
        if (!_rigHints.TryGetValue(rig.Id, out string? hint))
            _rigHints[rig.Id] = hint = _fleet.RigHint(rig.Id);
        Label(rulesX, y + 16, hint, 15, Ash, room);
        string status = owned ? (rig.Temporary ? "已备妥" : "已装配") : _route;
        if (_errorTime > 0) status = _error;
        Center(actionsX + 106, y - 9, status, 16, _blocked || _errorTime > 0 ? Warning : Warm, 206);
        Center(actionsX + 106, y + 16, _consequence == "" ? "无需装载位 · 同款限一件" : _consequence, 14, _warning ? Warning : Ash, 206);
    }
}
