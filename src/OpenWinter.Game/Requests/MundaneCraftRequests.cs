using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The Craft window for ordinary weapons, armor and shields (U line, see <see cref="MundaneCraft"/>). Notifications:
/// <c>mcraft</c> {gold, takesTime, classic, items:[{key, baseItem, name, part, price, dc, skill, skillName, rank}], materials:[{key, name}], jobs:[{name, weeksDone, progress, price, component}]}
/// and <c>mcraft-quote</c> {key, material, masterwork, hurry, price, rawGold, dc, masterworkGold, masterworkDc, rank, weeks, instant, problems}.
/// </summary>
static class MundaneCraftRequests
{
    static readonly (string Key, string Name)[] Materials =
    [
        (ItemMaterials.Mithral, "Mithral"), (ItemMaterials.Adamantine, "Adamantine"), (ItemMaterials.ColdIron, "Cold iron"), (ItemMaterials.Silver, "Alchemical silver"),
    ];

    static string SkillName(int skill) => skill == MundaneCraft.SkillArmor ? "Craft Armor" : skill == MundaneCraft.SkillAlchemy ? "Craft (alchemy)" : "Craft Weapon";

    [ClientRequest("mcraft-open")]
    static void Open(Request r) => Send(r);

    static void Send(Request r)
    {
        var w = r.World;
        var items = MundaneCraft.Options(w)
            .OrderBy(o => o.Part).ThenBy(o => o.Name, StringComparer.Ordinal)
            .Select(o => new
            {
                key = o.Key, baseItem = o.BaseItem, name = o.Name, part = o.Part.ToString().ToLowerInvariant(), price = o.Price, dc = o.Dc, skill = o.Skill, skillName = SkillName(o.Skill),
                rank = Math.Max(0, Rules.CreatureRules.SkillRank(w, r.Player, o.Skill)),
            }).ToArray();
        var jobs = w.System<MundaneCraftJobs>().Of(r.Player).Select(j => new
        {
            name = Describe(w, j.Key), progress = j.ProgressSp, price = j.Component == 0 ? j.PriceSp : j.MasterworkGp * 10, component = j.Component, hurry = j.Hurry,
            weeksDone = Math.Max(0, (int)((w.Clock.TotalMs - j.StartMs) / Math.Max(1, 7 * 24 * w.Clock.HourMs))),
        }).ToArray();
        w.Output?.Notify("mcraft", r.Player, new
        {
            gold = r.Player.Gold, takesTime = ItemCrafting.Current(w).TakesTime, classic = w.ClassicRules, items,
            materials = Materials.Select(m => new { key = m.Key, name = m.Name }).ToArray(), jobs,
        }, r.Player);
    }

    static string Describe(World w, string key) => MundaneCraft.Find(w, key)?.Name ?? "?";

    static string Material(Request r) => ItemMaterials.All.Contains(r.Str("material")) ? r.Str("material") : "";

    [ClientRequest("mcraft-quote")]
    static void Quote(Request r)
    {
        var w = r.World;
        var p = MundaneCraft.Evaluate(w, r.Player, r.Str("key"), Material(r), r.Bool("masterwork"), r.Bool("hurry"));
        w.Output?.Notify("mcraft-quote", r.Player, new
        {
            key = r.Str("key"), material = p.Material, masterwork = p.Masterwork, hurry = p.Hurry, price = p.PriceGp, rawGold = p.RawGp, dc = p.Dc,
            masterworkGold = p.MasterworkGp, masterworkDc = p.MasterworkCheckDc, rank = p.SkillTotal, weeks = p.Weeks, instant = p.Instant, problems = p.Problems,
        }, r.Player);
    }

    [ClientRequest("mcraft-start")]
    static void Start(Request r)
    {
        if (!ActionQueues.Accepts(r.Player)) return;
        MundaneCraft.Begin(r.World, r.Player, r.Str("key"), Material(r), r.Bool("masterwork"), r.Bool("hurry"));
        Send(r);
    }
}
