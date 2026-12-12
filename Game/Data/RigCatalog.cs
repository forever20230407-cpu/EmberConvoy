using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

// 顺序也是 Tools/bake_rig_icons.py 中的图集索引。新条目追加在末尾。
public enum RigId
{
    Piston, Siphon, Echo, BloodCell, Flywheel,
    Afterburn, Flashover, Pendulum, Bullbar, Ballast,
    Distributor, Rectifier, Crossfeed, Blackout, Surge,
    Sprint, LongHaul, Rearguard, Freight, Scrapper,
    Reserve, Broker, ColdShot, Coolant, Ceramic,
    Battery, Escort
}

public sealed record RigDef(RigId Id, string Name, string Family, int Price, string Brief, string Detail,
    bool Risky = false, bool Temporary = false, int MinWave = 1)
{
    public Color Accent => Family switch
    {
        "引擎" => new("ffbd70"),
        "火轨" => new("ed8652"),
        "电网" => new("6bcabf"),
        "编队" => new("9eb6ce"),
        "商路" => new("debd79"),
        _ => new("b5cd9e")
    };
}

public static class RigCatalog
{
    public static IReadOnlyList<RigDef> All { get; } = new RigDef[]
    {
        new(RigId.Piston, "压燃活塞", "引擎", 29, "冲刺蓄炮 ×2.2", "累计冲刺 0.65 秒，下一次左键伤害 ×2.2。最多存一发"),
        new(RigId.Siphon, "回气歧管", "引擎", 31, "手动击杀回氮", "左键直接击杀每只回 4 氮，每次开火最多返还本次消耗的 80%"),
        new(RigId.Echo, "尾炮复写器", "火轨", 36, "每三发尾车补射", "左键每开火三次，尾车向瞄点追加 70% 范围伤害，不触发回气"),
        new(RigId.BloodCell, "红线电容", "电网", 33, "燃盾 12 · 手动 ×1.85", "车头护盾足够时，每次左键额外消耗 12 盾，伤害 ×1.85", Risky: true),
        new(RigId.Flywheel, "偏心飞轮", "引擎", 23, "急转回氮翻倍", "转向速度 +20%，急转时每秒额外回 11 氮，冲刺时也生效"),

        new(RigId.Afterburn, "余烬排管", "火轨", 25, "冲刺沿尾迹铺火", "冲刺中尾车每 0.25 秒留下 42 伤害熔渣，敌人靠近引爆，留存 3 秒"),
        new(RigId.Flashover, "沥青喷嘴", "火轨", 34, "急转铺火 · 爆径 +40%", "急转时尾车每 0.45 秒铺熔渣。全部熔渣爆炸半径 +40% 并减速"),
        new(RigId.Pendulum, "摆锤车钩", "火轨", 27, "大幅甩尾 · 尾撞翻倍", "全队甩尾幅度翻倍。最后一节存活车厢冲撞伤害 ×2"),
        new(RigId.Bullbar, "蓄压撞角", "引擎", 30, "冲撞回盾 5", "全队主动撞击时，撞击车回 5 盾。冲刺中撞击额外增伤 45%"),
        new(RigId.Ballast, "配重冲锤", "编队", 25, "越重冲撞越强", "每点载重让全队冲撞伤害 +4%，每点超重再加 8%，减速照常"),

        new(RigId.Distributor, "单向分流阀", "电网", 29, "前车增伤 · 后车回盾", "每台发电机前邻车自动伤害 +40%，后邻车每秒额外回 12 盾"),
        new(RigId.Rectifier, "整流桥", "电网", 37, "余电射速换伤害", "取消余电射速奖励。每点余电让全队自动伤害 +8%，最多 +96%", Risky: true, MinWave: 2),
        new(RigId.Crossfeed, "逆流护盾", "电网", 26, "后车给前车输盾", "每秒从后往前接力。后车保留半盾，最多转移 15 盾补足前车"),
        new(RigId.Blackout, "熔断试验", "电网", 32, "供电 −4 · 欠电增伤", "全队供电 −4。欠电时自动伤害 ×2 并点燃，仍承受欠电射速惩罚", Risky: true, MinWave: 2),
        new(RigId.Surge, "泄压涡轮", "引擎", 28, "冲刺射速 +100% · 费氮", "冲刺时全队射速 +100%，冲刺每秒多耗 8 氮", Risky: true),

        new(RigId.Sprint, "短轴套件", "编队", 34, "至多两厢 · 急行", "挂接不超过两厢时，车速 +12%、全队自动伤害 +45%、每秒回氮 +4"),
        new(RigId.LongHaul, "联运差速器", "编队", 33, "牵引 +6 · 长队护航", "牵引 +6。存活三厢起，每节使全队射速 +7%、车头承伤 −6%"),
        new(RigId.Rearguard, "断后指令", "编队", 27, "尾厢增伤 · 首厢减伤", "末节存活车厢自动伤害 +65%，第一节存活车厢承伤 −30%。可同车"),
        new(RigId.Freight, "超载运单", "商路", 14, "载重 +9 · 送达收 48", "下一波额外载重 9，通关收 48 废铁。新增配重也计入冲撞加成", Risky: true, Temporary: true),
        new(RigId.Scrapper, "拆解棘轮", "商路", 29, "撞杀 +2 废铁", "全队主动冲撞直接击杀每只赚 2 废铁，每波最多 30"),

        new(RigId.Reserve, "荒原存单", "商路", 25, "存铁吃息 · 最高 20", "每次出发时每持有 5 废铁，通关得 1 废铁利息，每波最多 20"),
        new(RigId.Broker, "电台暗号", "商路", 21, "每站免费刷新一次", "从购买本站起，每站送一次免费刷新，免单不抬高后续费用"),
        new(RigId.ColdShot, "冷凝弹链", "备战", 14, "自动四发放电", "每车每四次自动开火，释放半径 80 的减速电场，造成 18 伤害", Temporary: true),
        new(RigId.Coolant, "液冷增压罐", "备战", 13, "巡航回氮 +12/秒", "不冲刺时每秒额外回 12 氮，可与急转回氮叠加", Temporary: true),
        new(RigId.Ceramic, "陶瓷外挂甲", "备战", 16, "全队承伤 −40%", "本次出发全队受到的伤害降低 40%，包括碰撞与撞墙", Temporary: true),
        new(RigId.Battery, "并联电池箱", "备战", 10, "全队供电 +6", "本次出发额外供电 6 点，可用于余电超频和回氮", Temporary: true),
        new(RigId.Escort, "保全押金", "商路", 20, "三厢无损毁收 54", "带至少三节车厢出发，全部存活通关返还 54 废铁，否则押金没收", Risky: true, Temporary: true, MinWave: 2)
    };

    public static RigDef Get(RigId id) => All[(int)id];
}
