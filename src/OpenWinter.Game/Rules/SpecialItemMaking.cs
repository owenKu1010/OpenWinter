using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Special items made by name (特定奇物配方): a wondrous item the book makes in one fixed way, with a fixed price, caster level and spells (the Frostburn iceheart,
/// the Lords of Madness azure sigil). The recipes are the rows of fork_specialitem.2da: Label, Name, Price, CL, Spells (labels of spells.2da, each as
/// <c>label:uses</c>, uses 0 = at will, n = n a day; the maker needs every one of them at hand), Maker (who may make it: <c>race:X</c> and <c>class:X</c> tokens, any one of them
/// is enough; a token the game has no row for is left out, and with none that resolves anyone may), Feat (a feat.2da LABEL; empty = Craft Wondrous Item), Days (empty =
/// a day for each 1,000 gp), Blueprint (a .uti resref for the body, e.g. an amulet; empty = the wand shell), Locals (<c>NAME:value</c> pairs set on the item; a whole number is an integer local, anything else a string). Forms of one power are written <c>a|b:uses</c>. A spell written <c>label:-</c> is needed to make it but not put on it. The maker pays half in gold and 1/25 in XP. The recipe is listed only when every spell of it has a row in the game. The item is made on the
/// wand shell with those spells as its properties (Cast Spell, iprp_chargecost row 7 + uses) and the table's name; <c>OW_SPECIAL</c> holds the label, so a
/// class prerequisite (interface 627: "made an iceheart") can find it. Not done: effects that are not spells (the greater iceheart's cold each round and its
/// winter at dusk), what the book says the item does when carried.
/// A row with Psionic = 1 (XPH psicrown and cognizance crystal) goes by manifester level and powers the maker knows, nothing being cast; a row may carry no
/// power at all when its Locals give it a pool of points (OW_PSI_POOL_MAX, filled when made; request 650), and one that names a script (OW_ON_ACTIVATE) gets a
/// Unique Power to run it with.
/// </summary>
public static class SpecialItemMaking
{
    public const string Table = "fork_specialitem", ItemLocal = "OW_SPECIAL";
    public const int UnlimitedValue = 7, UniquePowerRow = 335;
    public const string PoolLocal = "OW_PSI_POOL", PoolMaxLocal = "OW_PSI_POOL_MAX";

    public sealed record Recipe(string Label, string Name, int Price, int CasterLevel, List<(int Spell, int Uses)> Spells, string Maker, string Feat, int Days, string Blueprint, string Locals, bool Psionic = false, List<int[]>? Needs = null, bool Unavailable = false);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    public static List<Recipe> Recipes(World w)
    {
        var list = new List<Recipe>();
        try
        {
            var t = w.Resources.TwoDA(Table);
            var spells = w.Resources.TwoDA("spells");
            for (int r = 0; r < t.RowCount; r++)
            {
                if (t.Get(r, "Label") is not { Length: > 0 } label || t.GetInt(r, "Price", 0) <= 0) continue;
                var list2 = new List<(int, int)>();
                bool ok = true;
                var needs = new List<int[]>();   // "a|b:uses" = the forms of one power: any of them will do to make it, all go on the item
                foreach (var tok in Cell(t, r, "Spells").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = tok.Split(':');
                    int uses = parts.Length > 1 ? (parts[1] == "-" ? -1 : int.TryParse(parts[1], out var u) ? Math.Clamp(u, 0, 5) : 0) : 0;
                    var forms = parts[0].Split('|', StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out var n) ? n : spells.Find("Label", x)).ToArray();
                    if (forms.Any(row => row < 0)) { ok = false; continue; }
                    needs.Add(forms);
                    foreach (var row in forms) list2.Add((row, uses));
                }
                bool psionic = Array.IndexOf(t.Columns, "Psionic") >= 0 && t.GetInt(r, "Psionic", 0) == 1;
                // a psionic item can be made only when every power it would carry has an item property row, or it would come out empty
                if (psionic && list2.Any(x => x.Item2 >= 0 && ItemCreation.SpellRow(w, x.Item1, t.GetInt(r, "CL", 1)) < 0)) ok = false;
                if (ok && list2.Count == 0 && !Cell(t, r, "Locals").Contains(PoolMaxLocal)) continue;
                list.Add(new Recipe(label, Cell(t, r, "Name") is { Length: > 0 } nm ? nm : label, t.GetInt(r, "Price", 0), t.GetInt(r, "CL", 1), list2,
                    Cell(t, r, "Maker"), Cell(t, r, "Feat"), t.GetInt(r, "Days", -1), Cell(t, r, "Blueprint"), Cell(t, r, "Locals"), psionic, needs, !ok));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string col) => t.Get(row, col) is { } s && s != "****" ? s.Trim() : "";

    /// <summary>Whether the maker is of a kind the recipe lets make it: any token that resolves to a race or class she has; none that resolves = anyone.</summary>
    public static bool MayMake(World w, Creature maker, Recipe rec)
    {
        bool any = false;
        foreach (var tok in rec.Maker.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = tok.Split(':', 2);
            if (kv.Length < 2) continue;
            bool isClass = kv[0].Equals("class", StringComparison.OrdinalIgnoreCase);
            var t = w.Resources.TwoDA(isClass ? "classes" : "racialtypes");
            int row = int.TryParse(kv[1], out var n) ? n : t.Find("Label", kv[1]);
            if (row < 0) continue;
            any = true;
            if (isClass ? CreatureRules.ClassLevel(maker, row) > 0 : maker.IsRace(row)) return true;
        }
        return !any;
    }

    /// <summary>Every feat of the recipe (<c>;</c> between them; numbers or feat.2da labels); none written = Craft Wondrous Item.</summary>
    static bool HasFeat(World w, Creature maker, Recipe rec)
    {
        var feats = rec.Feat.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (feats.Length == 0) return CreatureRules.HasFeat(w, maker, ItemCrafting.FeatWondrous);
        return feats.All(f => (int.TryParse(f, out var n) ? n : w.Resources.TwoDA("feat").Find("LABEL", f)) is >= 0 and var row && CreatureRules.HasFeat(w, maker, row));
    }

    public static Plan Evaluate(World w, Creature maker, string label)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (Recipes(w).FirstOrDefault(r => r.Label == label) is not { } rec) { why.Add("Choose the item to make."); return new Plan(0, 0, 0, 0, 0, none, none, why); }
        var q = ItemCrafting.Cost(rec.Price, s);
        if (s.TakesTime && rec.Days >= 0) q = q with { Days = rec.Days };
        q = ItemCrafting.ForMaker(w, maker, q);
        int cl = rec.Psionic ? ItemEnchanting.MakerManifesterLevel(w, maker) : ItemEnchanting.MakerCasterLevel(w, maker);
        if (rec.Unavailable) why.Add("Something it needs isn't in the game yet.");
        if (s.NeedFeat && !HasFeat(w, maker, rec)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && cl < rec.CasterLevel) why.Add($"This needs caster level {rec.CasterLevel}.");
        // the Craft Psicrown feat itself asks manifester level 12, above the lesser crowns' own level
        if (s.NeedCasterLevel && rec.Feat.Contains("ZH_CraftPsicrown") && cl is < 12 && cl >= rec.CasterLevel) why.Add("This needs caster level 12.");
        if (!MayMake(w, maker, rec)) why.Add("Only those of its own people can make this.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var groups = rec.Needs ?? [];
        var known = rec.Psionic ? PsionicItemMaking.Known(w, maker).Select(p => p.Spell).ToHashSet() : [];
        var missing = groups.Where(g => !g.Any(sp => rec.Psionic ? known.Contains(sp) : w.System<ItemCreationJobs>().CanCast(maker, sp))).ToList();
        if (missing.Count > 0) why.Add(rec.Psionic ? "A power it needs isn't one you know." : "A spell it needs isn't at hand.");
        else if (rec.Psionic && ItemCreationJobs.PowerCost(w, maker, groups) is > 0 and var points && ForkPsionics.PointsLeft(w, maker) < points) why.Add($"You need {points} power points today.");
        return new Plan(rec.Price, q.Gold, q.Xp, q.Days, rec.CasterLevel, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, string label)
    {
        var plan = Evaluate(w, maker, label);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = Recipes(w).Any(r => r.Label == label && r.Psionic) ? ItemCreationJobs.PowerGroups(plan.Groups) : string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (!jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.SpecialItem, Spell = -1, SpellRow = -1, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Props = label, Groups = groups, Resref = Recipes(w).FirstOrDefault(r => r.Label == label) is { Blueprint.Length: > 0 } b2 && w.Resources.Contains(b2.Blueprint, OpenWinter.Aurora.Resources.ResType.Uti) ? b2.Blueprint : ItemCreation.Product(w, CraftKind.Wand),
        };
        if (plan.Days > 0)
        {
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
            w.Output?.SendMessage(maker, $"Item created: {plan.Gold} gold, {plan.Xp} experience.");
        }
        return true;
    }

    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (Recipes(w).FirstOrDefault(r => r.Label == j.Props) is not { } rec) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        made.Properties.Clear();
        foreach (var (spell, uses) in rec.Spells)
        {
            if (uses < 0) continue;   // only needed to make it, not on the item
            int row = ItemCreation.SpellRow(w, spell, rec.CasterLevel);
            if (row < 0) continue;
            made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = row, CostTable = 3, CostTableValue = UnlimitedValue + uses, OnItem = true, CasterLevel = rec.CasterLevel });
        }
        made.Charges = 0;
        made.Locals.Strings[ItemLocal] = rec.Label;
        made.Locals.Touch(ItemLocal);
        foreach (var kv in rec.Locals.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Split(':', 2)).Where(x => x.Length == 2))
        {
            if (int.TryParse(kv[1], out var number)) made.Locals.Ints[kv[0]] = number; else made.Locals.Strings[kv[0]] = kv[1];
            made.Locals.Touch(kv[0]);
        }
        if (made.Locals.Ints.TryGetValue(PoolMaxLocal, out int pool)) { made.Locals.Ints[PoolLocal] = pool; made.Locals.Touch(PoolLocal); }
        if (made.Locals.Strings.ContainsKey(InventorySystem.ActivateLocal))
            made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = UniquePowerRow, CostTable = 3, CostTableValue = UnlimitedValue, OnItem = true, CasterLevel = rec.CasterLevel });
        made.Name = new LocString(rec.Name);
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
