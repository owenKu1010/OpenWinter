using OpenWinter.Game.Combat;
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
    /// <summary>
    /// The materials the window offers: the four with their own rules, then every other row of fork_material.2da that an armor, shield or weapon may be made of
    /// (the Armor and Weap columns; Note is the table's own words on what it is for).
    /// </summary>
    static object[] MaterialList(World w)
    {
        var list = new List<object>
        {
            new { key = ItemMaterials.Mithral, name = "Mithral", armor = true, weapon = true, note = "" },
            new { key = ItemMaterials.Adamantine, name = "Adamantine", armor = true, weapon = true, note = "" },
            new { key = ItemMaterials.ColdIron, name = "Cold iron", armor = false, weapon = true, note = "" },
            new { key = ItemMaterials.Silver, name = "Alchemical silver", armor = false, weapon = true, note = "" },
        };
        string[] own = ["mithral", "adamantine", "cold_iron", "alchemical_silver"];
        if (ForkMaterial.Sheet(w) is { } t)
            for (int r = 0; r < t.RowCount; r++)
            {
                string label = t.Get(r, "Label").Trim();
                bool armor = t.Get(r, "Armor").Trim() == "1", weapon = t.Get(r, "Weap").Trim() == "1";
                if (label.Length == 0 || own.Contains(label, StringComparer.OrdinalIgnoreCase) || !(armor || weapon) || MundaneDragoncraft.IsOwnMaterial(label)) continue;
                string name = t.Get(r, "Name").Trim();
                list.Add(new { key = label, name = name.Length > 0 ? name : label, armor, weapon, note = t.Get(r, "Note").Trim().Replace("****", "") });
            }
        return list.ToArray();
    }

    static string SkillName(World w, int skill) => skill == MundaneCraft.SkillArmor ? "Craft Armor" : skill == MundaneCraft.SkillWeapon ? "Craft Weapon"
        : (skill >= 0 ? w.Resources.TwoDA("skills").Get(skill, "Label").ToLowerInvariant() : "") switch { "craftpoison" => "Craft (poison)", "craftgeneral" => "Craft (general)", _ => "Craft (alchemy)" };

    [ClientRequest("mcraft-open")]
    static void Open(Request r) => Send(r);

    /// <summary>The blueprint the display stand shows for an option (a plain one of its base item; the poison's own flask); empty when none.</summary>
    static string ModelOf(World w, MundaneCraft.Option o)
    {
        if (o.Part == MundaneCraft.Part.Race) return "";
        if (o.Part == MundaneCraft.Part.Armor && o.Resref.Length > 0) return o.Resref;
        if (o.Part is MundaneCraft.Part.Alchemical or MundaneCraft.Part.Ammo or MundaneCraft.Part.Dragon or MundaneCraft.Part.Misc) return o.Resref;
        if (o.Part == MundaneCraft.Part.Poison)
        {
            var t = w.Resources.TwoDA("prc_craft_poison");
            return int.TryParse(o.Resref, out int row) && t.GetInt(row, "PoisonType", -1) is int type && type >= 0 ? "prc_it_poist" + type : "";
        }
        return MundaneClone.PlainResref(w, o.BaseItem) ?? "";
    }

    /// <summary>What the stand falls back to when a thing's own blueprint is missing or has no model: a plain one of its base item, else something of its kind.</summary>
    static string StandIn(World w, int baseItem, string key = "")
    {
        if (baseItem >= 0 && MundaneClone.PlainResref(w, baseItem) is { } plain) return plain;
        if (key.Contains("mantle") && MundaneClone.PlainResref(w, 80) is { } cloak) return cloak;   // 80: cloak
        return w.Resources.Contains("nw_it_mpotion001", OpenWinter.Aurora.Resources.ResType.Uti) ? "nw_it_mpotion001" : "";
    }

    static void Send(Request r)
    {
        var w = r.World;
        var items = MundaneCraft.Options(w)
            .OrderBy(o => o.Part).ThenBy(o => o.Name, StringComparer.Ordinal)
            .Select(o => new
            {
                key = o.Key, baseItem = o.BaseItem, preview = MundaneCraft.RacePreview(w, o), need = MundaneCraft.RaceNeed(w, r.Player, o), model = ModelOf(w, o), standIn = StandIn(w, o.BaseItem, o.Key), name = o.Name, part = o.Key.StartsWith("blank:") ? "blank" : o.Part.ToString().ToLowerInvariant(), price = o.Price, dc = o.Dc, skill = o.Skill, skillName = SkillName(w, o.Skill),
                rank = Math.Max(0, Rules.CreatureRules.SkillRank(w, r.Player, MundaneCraft.BestSkill(w, r.Player, o))), takesMighty = MundaneCraft.TakesMighty(o), old = MundaneCraft.IsOld(o),
                dragon = MundaneDragoncraft.Eligible(w, o).Select(e => new { key = e.Label, name = e.Name, note = e.Note, price = e.Price }).ToArray(),
            }).ToArray();
        var jobs = w.System<MundaneCraftJobs>().Of(r.Player).Select(j => new
        {
            name = Describe(w, j.Key), progress = j.ProgressSp, price = j.Component == 0 ? j.PriceSp : j.Component == 1 ? j.MasterworkGp * 10 : j.DragonGp * 10, component = j.Component, hurry = j.Hurry,
            weeksDone = Math.Max(0, (int)((w.Clock.TotalMs - j.StartMs) / Math.Max(1, 7 * 24 * w.Clock.HourMs))),
        }).ToArray();
        w.Output?.Notify("mcraft", r.Player, new
        {
            gold = r.Player.Gold, takesTime = ItemCrafting.Current(w).TakesTime, classic = w.ClassicRules, items,
            materials = MaterialList(w), jobs,
            dragons = MundaneDragoncraft.Dragons.Select(d => new { key = d.Kind, name = d.Name }).ToArray(),
        }, r.Player);
    }

    static string Describe(World w, string key) => MundaneCraft.Find(w, key)?.Name ?? "?";

    /// <summary>A material key: one of the four, or a Label of fork_material.2da.</summary>
    static string Material(Request r)
    {
        string m = r.Str("material");
        if (ItemMaterials.All.Contains(m)) return m;
        if (m.Length > 0 && !MundaneDragoncraft.IsOwnMaterial(m) && ForkMaterial.Sheet(r.World) is { } t)
            for (int row = 0; row < t.RowCount; row++) if (t.Get(row, "Label").Trim() == m) return m;
        return "";
    }

    [ClientRequest("mcraft-quote")]
    static void Quote(Request r)
    {
        var w = r.World;
        var p = MundaneCraft.Evaluate(w, r.Player, r.Str("key"), Material(r), r.Bool("masterwork"), r.Bool("hurry"), r.Int("mighty", 0), r.Str("dragon"), r.Str("dragonKind"));
        w.Output?.Notify("mcraft-quote", r.Player, new
        {
            key = r.Str("key"), material = p.Material, masterwork = p.Masterwork, hurry = p.Hurry, price = p.PriceGp, rawGold = p.RawGp, dc = p.Dc,
            masterworkGold = p.MasterworkGp, masterworkDc = p.MasterworkCheckDc, rank = p.SkillTotal, dragon = p.Dragon, dragonGp = p.DragonGp, dragonDc = p.DragonDc, ownPart = p.OwnPart, tools = MundaneCraft.ToolMod(w, r.Player), toolsRule = w.Pnp(PnpRule.CraftTools), mighty = p.Mighty, weeks = p.Weeks, instant = p.Instant, problems = p.Problems,
        }, r.Player);
    }

    [ClientRequest("mcraft-start")]
    static void Start(Request r)
    {
        if (!ActionQueues.Accepts(r.Player)) return;
        MundaneCraft.Begin(r.World, r.Player, r.Str("key"), Material(r), r.Bool("masterwork"), r.Bool("hurry"), r.Int("mighty", 0), r.Str("dragon"), r.Str("dragonKind"));
        Send(r);
    }

    // ------------------------------------------------------------------ copying a magic item

    static string ItemName(World w, Item item) => item.Name.Resolve(w.Resources.Talk) is { Length: > 0 } n ? n : "?";

    /// <summary>The magic items the player may copy, each with its price and what stands in the way (notification <c>mcraft-clone</c>).</summary>
    [ClientRequest("mcraft-clone-open")]
    static void CloneOpen(Request r)
    {
        var w = r.World;
        var items = MundaneClone.Templates(w, r.Player).Select(i =>
        {
            var q = MundaneClone.Evaluate(w, r.Player, i);
            return new
            {
                id = i.Id, model = MundaneClone.PlainResref(w, i.BaseItem) ?? i.ResRef, standIn = StandIn(w, i.BaseItem), name = ItemName(w, i), gold = q.PlainGold + q.Plan.Quote.Gold, xp = q.Plan.Quote.Xp, days = q.Plan.Quote.Days,
                have = i.Properties.Where(p => p.Valid).Select(p => Examine.PropertyText(w, p)).Where(t => t.Length > 0).ToArray(), problems = q.Problems,
            };
        }).ToArray();
        w.Output?.Notify("mcraft-clone", r.Player, new { gold = r.Player.Gold, items }, r.Player);
    }

    [ClientRequest("mcraft-clone-start")]
    static void CloneStart(Request r)
    {
        if (!ActionQueues.Accepts(r.Player)) return;
        if (r.Obj<Item>("item") is { } template) MundaneClone.Begin(r.World, r.Player, template);
        CloneOpen(r);
    }

    // ------------------------------------------------------------------ repair (the rule is the combat module's ForkSunder.Repair; this is its page)

    /// <summary>The damaged items the player carries or wields, with the cost and the check (notification <c>mcraft-repair</c>).</summary>
    [ClientRequest("mcraft-repair-open")]
    static void RepairOpen(Request r)
    {
        var w = r.World;
        var items = w.Inventory.AllItems(r.Player).Where(i => ForkSunder.Of(w, i) != null && ForkSunder.DamageTaken(i) > 0).Select(i =>
        {
            var (skill, dc) = ForkSunder.RepairCheck(w, i);
            int cost = ForkSunder.RepairCost(w, i), rank = Math.Max(0, Rules.CreatureRules.SkillRank(w, r.Player, skill));
            var problems = new List<string>();
            if (r.Player.InCombat) problems.Add("You can't repair anything in combat.");
            if (!ForkSunder.MayRepair(w, r.Player, i)) problems.Add("Only its owner can repair that.");
            if (r.Player.Gold < cost) problems.Add($"You need {cost} gold.");
            return new
            {
                id = i.Id, model = i.ResRef, standIn = StandIn(w, i.BaseItem), name = ItemName(w, i), gold = cost, dc, skill, skillName = SkillName(w, skill), rank,
                have = new[] { $"{ForkSunder.DamageTaken(i)} / {ForkSunder.Of(w, i)!.Value.HitPoints}" }, problems,
            };
        }).ToArray();
        w.Output?.Notify("mcraft-repair", r.Player, new { gold = r.Player.Gold, items }, r.Player);
    }

    [ClientRequest("mcraft-repair-do")]
    static void RepairDo(Request r)
    {
        if (!ActionQueues.Accepts(r.Player)) return;
        if (r.Obj<Item>("item") is { } item && r.World.Inventory.Owner(item) == r.Player) r.World.Output?.SendMessage(r.Player, ForkSunder.Repair(r.World, r.Player, item));
        RepairOpen(r);
    }
}
