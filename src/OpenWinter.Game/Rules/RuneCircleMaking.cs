using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Craft Rune Circle (制作符文环; Races of Stone p.168 feat text and "符文环" ch.7): the maker cuts a rune circle into the ground where she stands, one of
/// the circles of fork_runecircle.2da that has a Price (the K2 columns Price, CL and MakeSpells; ForkRuneCircle, request 534, gives the effect to whoever
/// stands in it). The book's circles carry their own size, so the circle is cut as the table has it. Cost: a day for each 1,000 gp of the price, 1/25 of it
/// in XP, half in gold (materials). The feat wants caster level 5; the circle's own caster level is the least the maker needs, and every spell of
/// MakeSpells has to be at hand (with "|" between them, any one) and every feat of MakeFeats. Whoever may cut it is the table's Maker (a race). Not done: repairing a broken circle (half the cost again), the
/// gnome charm and goliath message circles (their powers want scripts of their own), the free-action parts of the dwarf home and
/// gnome song circles, the extra earth creature of the deep cavern circle.
/// </summary>
public static class RuneCircleMaking
{
    public const string FeatLabel = "ZH_CraftRuneCircle";
    public const int MinCasterLevel = 5;

    public sealed record Ring(string Label, string Name, int Price, int CasterLevel, int[][] Spells, int Radius, int[] Feats, bool Unavailable = false, int Appearance = ForkRuneCircle.DefaultAppearance);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    public static List<Ring> Rings(World w)
    {
        var list = new List<Ring>();
        try
        {
            var t = w.Resources.TwoDA(ForkRuneCircle.Table);
            for (int r = 0; r < t.RowCount; r++)
            {
                if (t.GetInt(r, "Price", 0) <= 0 || t.Get(r, "Label") is not { Length: > 0 } label) continue;
                // MakeSpells: every part between ";" is needed, "|" inside one means any of them; a spell or feat the game doesn't have keeps the circle listed but not makeable
                var spells = Parts(t, r, "MakeSpells").Select(part => part.Split('|', StringSplitOptions.TrimEntries)
                    .Select(x => int.TryParse(x, out var n) ? n : w.Resources.TwoDA("spells").Find("Label", x)).Where(n => n >= 0).ToArray()).ToArray();
                var feats = Parts(t, r, "MakeFeats").Select(x => int.TryParse(x, out var n) ? n : w.Resources.TwoDA("feat").Find("LABEL", x)).ToArray();
                bool unavailable = spells.Any(g => g.Length == 0) || feats.Any(f => f < 0);
                list.Add(new Ring(label, t.Get(r, "Name") is { Length: > 0 } n2 && n2 != "****" ? n2 : label, t.GetInt(r, "Price", 0), t.GetInt(r, "CL", MinCasterLevel), spells.Where(g => g.Length > 0).ToArray(), t.GetInt(r, "Radius", 10), feats.Where(f => f >= 0).ToArray(), unavailable, t.GetInt(r, "Appearance", ForkRuneCircle.DefaultAppearance)));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    static string[] Parts(OpenWinter.Aurora.Formats.TwoDA t, int row, string column) =>
        Array.IndexOf(t.Columns, column) >= 0 && t.Get(row, column) is { } s && s != "****" ? s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    public static Plan Evaluate(World w, Creature maker, string label)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (Rings(w).FirstOrDefault(r => r.Label == label) is not { } ring) { why.Add("Choose the rune circle to make."); return new Plan(0, 0, 0, 0, 0, none, none, why); }
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(ring.Price, s));
        int cl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (ring.Unavailable) why.Add("Something it needs isn't in the game yet.");
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && cl < Math.Max(MinCasterLevel, ring.CasterLevel)) why.Add($"This needs caster level {Math.Max(MinCasterLevel, ring.CasterLevel)}.");
        if (s.NeedFeat && ring.Feats.Any(f => !CreatureRules.HasFeat(w, maker, f))) why.Add("This rune circle needs another feat of you.");
        if (!ForkRuneCircle.MayCut(w, maker, label)) why.Add("This rune circle can only be cut by those of its people.");
        if (maker.Area == null) why.Add("You have to be somewhere to cut a circle.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var groups = ring.Spells.ToList();
        var missing = groups.Where(g => !g.Any(sp => w.System<ItemCreationJobs>().CanCast(maker, sp))).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(ring.Price, q.Gold, q.Xp, q.Days, ring.CasterLevel, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, string label)
    {
        var plan = Evaluate(w, maker, label);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (plan.Groups.Count > 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var p = maker.Position;
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.RuneCircle, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs,
            Groups = plan.Groups.Count > 0 ? groups : "",
            Props = string.Join('|', label, maker.Area!.Id, p.X.ToString(CultureInfo.InvariantCulture), p.Y.ToString(CultureInfo.InvariantCulture),
                p.Z.ToString(CultureInfo.InvariantCulture), maker.FacingDegrees.ToString(CultureInfo.InvariantCulture)),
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

    /// <summary>The circle is cut where the maker stood when she began.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var f = j.Props.Split('|');
        if (f.Length < 6 || !uint.TryParse(f[1], out var area)
            || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || !float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) || !float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var face)
            || ForkRuneCircle.Create(w, new Location(area, new Vector3(x, y, z), face), f[0], maker) == null)
        { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
