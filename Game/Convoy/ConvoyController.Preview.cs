using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

public sealed partial class ConvoyController
{
    // 仅复制整备阶段的装配数据。预览车队独立持有每件装备，允许复用真实购买、
    // 合成和装配流程试算，避免另写一套分配顺序、回收价格与电网判定。
    internal void CopyLoadoutFrom(ConvoyController source)
    {
        static TractorPartInstance CopyTurret(TractorPartInstance p) => new(p.InstanceId, p.Def, p.Tier, p.Affix);
        static MountModuleInstance CopyModule(MountModuleInstance m) => new(m.InstanceId, m.Def, m.Tier, m.Affix);

        _nextPartInstanceId = source._nextPartInstanceId;
        _nextUnitId = source._nextUnitId;
        Scrap = source.Scrap;
        Run.CopyShoppingList(source.Run);
        Units.Clear();
        SpareParts.Clear();
        foreach (var unit in source.Units)
        {
            if (unit.TractorTurret is { } turret)
            {
                Units.Add(new ConvoyUnit(unit.Id, CopyTurret(turret), unit.Position, unit.Angle));
                continue;
            }
            var h = unit.Hull!;
            var hull = new CarriageHullInstance(h.InstanceId, h.Def, h.Tier, h.Affix);
            var copy = new ConvoyUnit(unit.Id, hull, unit.Position, unit.Angle);
            for (int i = 0; i < unit.MountedModules.Length; i++)
                if (unit.MountedModules[i] is { } mod) copy.MountedModules[i] = CopyModule(mod);
            Units.Add(copy);
        }
        foreach (var spare in source.SpareParts)
            SpareParts.Add(spare.TractorPart is { } gun
                ? new SpareItem(CopyTurret(gun)) : new SpareItem(CopyModule(spare.MountModule!)));
        RefreshFormation(resetVitals: true);
    }
}
