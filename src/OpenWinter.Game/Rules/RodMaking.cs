using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making a rod (權杖, Craft Rod; DMG 3.5 "制造權杖" and the rods' own entries). Every rod is its own item with its own price,
/// caster level and prerequisite spells, so the rods come from the table <c>fork_rod</c> (Key, Name, Price, CasterLevel, Spells,
/// Props); what a rod does is the engine's (interface request 397), K2 only makes it: a blank rod (base item 44) with the
/// table's item properties and the local int <see cref="Local"/> = the table row. Cost, time and spells as for the other
/// items. No table, no rods.
/// </summary>
public static class RodMaking
{
    public const string Table = "fork_rod", Local = "OW_ROD", Blueprint = "nw_wmgrd002";
    public const int RodBase = 44;

    public sealed record Rod(int Row, string Key, string Name, int Price, int CasterLevel, int[] Spells, string Props, int[] Feats, string Align = "", bool Unavailable = false);

    public static List<Rod> All(World w)
    {
        var list = new List<Rod>();
        try
        {
            var t = w.Resources.TwoDA(Table);
            for (int r = 0; r < t.RowCount; r++)
            {
                if (t.IsEmpty(r, "Key")) continue;
                var asked = t.IsEmpty(r, "Spells") ? [] : t.Get(r, "Spells").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out int n) ? n : -1).ToArray();
                var spells = asked.Where(n => n >= 0).ToArray();
                var feats = t.Get(r, "Feats").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out int n) ? n : -1).Where(n => n >= 0).ToArray();
                string name = t.Get(r, "Name");
                if (int.TryParse(name, out int strref)) name = w.Resources.TlkString(unchecked((uint)strref));
                list.Add(new Rod(r, t.Get(r, "Key"), name, t.GetInt(r, "Price", 0), t.GetInt(r, "CasterLevel", 9), spells, t.IsEmpty(r, "Props") ? "" : t.Get(r, "Props"), feats, t.IsEmpty(r, "Align") ? "" : t.Get(r, "Align"), asked.Any(n => n < 0)));
            }
        }
        catch (Exception) { }   // no table: no rods
        return list;
    }

    /// <summary>
    /// The optional Align column of fork_rod: the alignments the maker must have, as letters (C chaotic, L lawful, G good, E evil, N neutral on either axis);
    /// the letters of one axis are alternatives, an axis with none asked is free. Empty or **** : any. The rod of wonder has C.
    /// </summary>
    public static bool Suits(string wanted, Creature maker)
    {
        if (wanted.Length == 0 || wanted == "****") return true;
        wanted = wanted.ToUpperInvariant();
        bool Axis(int value, char high, char low, char other1, char other2)
        {
            bool asks = wanted.Contains(high) || wanted.Contains(low);
            if (!asks && !wanted.Contains('N')) return true;
            if (!asks && (wanted.Contains(other1) || wanted.Contains(other2))) return true;   // the N is for the other axis
            return wanted.Contains(value >= 70 ? high : value <= 30 ? low : 'N');
        }
        return Axis(maker.LawfulChaotic, 'L', 'C', 'G', 'E') && Axis(maker.GoodEvil, 'G', 'E', 'L', 'C');
    }

    public sealed record Plan(Rod Rod, int Gold, int Xp, int Days, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    public static Plan Evaluate(World w, Creature maker, Rod rod)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(rod.Price, s));
        if (s.NeedFeat && !CreatureRules.HasFeat(w, maker, ItemCrafting.FeatRod)) why.Add("You don't have the feat to make this.");
        if (s.NeedFeat && rod.Feats.Any(f => !CreatureRules.HasFeat(w, maker, f))) why.Add("You don't have the feat to make this.");
        if (rod.Unavailable) why.Add("Something it needs isn't in the game yet.");
        int needCl = Math.Max(ItemCrafting.FeatCasterLevel(CraftKind.Rod), rod.CasterLevel);
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < needCl) why.Add($"This needs caster level {needCl}.");
        if (!ForkMetaMagic.Classic(w) && !Suits(rod.Align, maker)) why.Add("Your alignment doesn't suit making this rod.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var jobs = w.System<ItemCreationJobs>();
        var groups = rod.Spells.Select(sp => new[] { sp }).ToList();
        var missing = groups.Where(g => !jobs.CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell the rod needs isn't at hand.");
        return new Plan(rod, q.Gold, q.Xp, q.Days, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, Rod rod)
    {
        var plan = Evaluate(w, maker, rod);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        string groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (groups.Length > 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the rod needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.Rod, CasterLevel = Math.Max(rod.CasterLevel, ItemCrafting.FeatCasterLevel(CraftKind.Rod)),
            Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs, Resref = Blueprint, Props = rod.Props, Groups = groups, Spell = rod.Row,
        };
        if (plan.Days > 0)
        {
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else Finish(w, maker, job);
        return true;
    }

    /// <summary>
    /// Request 521: a finished rod of the table's row, as <see cref="Finish"/> makes it but not in anyone's pack (the bazaar sells it): the
    /// blueprint's item, the row's name, base item and properties (at the row's caster level), the row in <see cref="Local"/>. Null with no blueprint.
    /// </summary>
    public static Item? Make(World w, Rod rod)
    {
        if (w.Items.FromBlueprint(Blueprint) is not { } made) return null;
        made.Properties.Clear();
        if (rod.Name.Length > 0) made.Name = new OpenWinter.Aurora.Formats.LocString(rod.Name);
        made.Locals.Ints[Local] = rod.Row + 1;
        if (ForkRods.BaseOf(w, rod.Row) is >= 0 and var baseItem) made.BaseItem = baseItem;
        made.Locals.Touch(Local);
        foreach (var text in rod.Props.Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (ItemEnchanting.Parse(text, rod.CasterLevel) is { } p) made.Properties.Add(p);
        return made;
    }

    /// <summary>The rod appears in the maker's pack: blank, with the table's properties and its row in <see cref="Local"/>.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.Clear();
        if (All(w).FirstOrDefault(r => r.Row == j.Spell) is { } rod)
        {
            if (rod.Name.Length > 0) made.Name = new OpenWinter.Aurora.Formats.LocString(rod.Name);
            made.Locals.Ints[Local] = rod.Row + 1;   // 0 = not a made rod
            if (ForkRods.BaseOf(w, rod.Row) is >= 0 and var baseItem) made.BaseItem = baseItem;   // a rod that is a mace (request 397)
            made.Locals.Touch(Local);
        }
        foreach (var text in j.Props.Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (ItemEnchanting.Parse(text, j.CasterLevel) is { } p) made.Properties.Add(p);
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
